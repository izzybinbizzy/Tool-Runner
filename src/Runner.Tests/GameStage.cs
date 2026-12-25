using System.IO;
using System.Text.Json.Nodes;
using ToolRunner;
using ToolRunner.Steps;

namespace ToolRunner.Tests;

// The steps that start the game, whole, against a stand-in: this test program under the game's own name, started by the console that stands in for Mod
// Organizer (ToolStage). "game.txt" beside it says where it writes, and what each of its starts does
public static partial class Program
{
	static int StandInGame()
	{
		var plan = Path.Combine(AppContext.BaseDirectory, "game.txt");
		var lines = File.ReadAllLines(plan).ToList();
		var (log, cache, grass, flag) = (lines[0], lines[1], lines[2], lines[3]);
		var act = lines.Count > 4 ? lines[4] : "nothing";
		File.WriteAllLines(plan, lines.Take(4).Concat(lines.Skip(5)));
		void Said(string a_line)
		{
			File.AppendAllText(log, $"[{DateTime.Now:HH:mm:ss.fff}] [1234] [I] {a_line}\r\n");
		}
		void Files(string a_dir, int a_from, int a_to, string a_kind)
		{
			for (var i = a_from; i < a_to; ++i) {
				var at = Path.Combine(a_dir, $"part {i % 4}", $"{i}{a_kind}");
				Directory.CreateDirectory(Path.GetDirectoryName(at)!);
				File.WriteAllText(at, "made by the game");
				Thread.Sleep(20);
			}
		}
		// (each start writes its log anew, as SKSE does)
		Directory.CreateDirectory(Path.GetDirectoryName(log)!);
		File.Delete(log);
		Thread.Sleep(1500);
		switch (act) {
		case "crash":
			Said("Loading Settings Complete");
			Said("Shader compilation started");
			Files(cache, 0, 20, ".pso");
			return 1;
		case "compile":
			Said("Loading Settings Complete");
			Said("Shader compilation started");
			Files(cache, 20, 80, ".pso");
			Said("Shader compilation completed: 60 shaders compiled, 0 failed");
			break;
		case "refuses":
			Said("Incompatible DLL found: OtherShaders.dll - Remove it to use this mod");
			break;
		case "grass, crash":
			Files(grass, 0, 10, ".cgid");
			return 1;
		case "grass, crash later":
			Files(grass, 0, 10, ".cgid");
			Thread.Sleep(TimeSpan.FromSeconds(62));
			return 1;
		case "grass, whole":
			Files(grass, 10, 25, ".cgid");
			File.Delete(flag);
			// (it closes by itself once the cache is whole)
			Thread.Sleep(1000);
			return 0;
		default:
			break;
		}
		// the main menu, until it is closed
		Thread.Sleep(TimeSpan.FromMinutes(5));
		return 0;
	}

	static void GamePlan(ToolStage a_stage, FakeMo2 a_f, params string[] a_starts) => File.WriteAllLines(Path.Combine(a_stage.Folder, "game.txt"),
		[Path.Combine(a_f.Root, "SKSE logs", "CommunityShaders.log"), Path.Combine(a_f.Overwrite, "ShaderCache"), Path.Combine(a_f.Overwrite, "Grass"), Path.Combine(a_f.Game, "PrecacheGrass.txt"), .. a_starts]);

	static string LastStepLog(FakeMo2 a_f) => File.ReadAllText(new DirectoryInfo(Runner.RunsDir(a_f.Data)).GetDirectories().OrderByDescending(d => d.CreationTimeUtc).First().FullName + @"\log.txt");

	// The shader cache built in the game from start to end: a crash among the shaders is carried on from, the end is taken from the shader mod's own
	// word, the cache lands in its mod; built once, it is not built again; a shader mod that stands down says why and takes nothing
	static void T_TheShaderCacheIsBuiltInTheGame()
	{
		using var stage = new ToolStage("SkyrimSE.exe");
		using var f = new FakeMo2();
		f.Mod("Community Shaders");
		Directory.CreateDirectory(Path.Combine(f.Mods, "Community Shaders", "SKSE", "Plugins"));
		File.WriteAllText(Path.Combine(f.Mods, "Community Shaders", "SKSE", "Plugins", "CommunityShaders.dll"), "one");
		var list = Path.Combine(f.ProfileDir, "modlist.txt");
		File.WriteAllText(list, File.ReadAllText(list).Replace("+Output A", "+Community Shaders\r\n+Output A", StringComparison.Ordinal));
		f.WriteSetup(("shaders", new JsonObject { ["caches"] = new JsonArray(new JsonObject { ["shader_mod"] = "Community Shaders", ["output_mod"] = "Shader Cache" }), ["on_crash"] = "restart", ["settle_s"] = 5 }));
		var setup = JsonNode.Parse(File.ReadAllText(f.SetupFile))!;
		setup["skseLogs"] = Path.Combine(f.Root, "SKSE logs");
		File.WriteAllText(f.SetupFile, setup.ToJsonString());
		stage.Listed(f, "SkyrimSE", "");
		// (one that stood in the overwrite before is no part of the new one)
		Directory.CreateDirectory(Path.Combine(f.Overwrite, "ShaderCache"));
		File.WriteAllText(Path.Combine(f.Overwrite, "ShaderCache", "old.pso"), "old");

		GamePlan(stage, f, "crash", "compile");
		var why = stage.Run(f, new ShaderStep());
		var log = LastStepLog(f);
		Check(why == null, $"built: {why}\n{log}");
		var made = Path.Combine(f.Mods, "Shader Cache", "ShaderCache");
		Equal(80, Directory.GetFiles(made, "*.pso", SearchOption.AllDirectories).Length, "every shader of both starts, and not the old one");
		Check(!Directory.Exists(Path.Combine(f.Overwrite, "ShaderCache")), "nothing left in the overwrite");
		Check(log.Contains("the game closed while it compiled", StringComparison.Ordinal) && log.Contains("start 2", StringComparison.Ordinal), "the crash is told: " + log);
		Check(log.Contains("Shader compilation completed: 60", StringComparison.Ordinal), "the end is the shader mod's own word: " + log);
		Equal(0, Procs.Pids("SkyrimSE.exe").Count, "the game is closed");

		// nothing changed: nothing is started
		GamePlan(stage, f, "compile");
		Check(stage.Run(f, new ShaderStep()) == null && LastStepLog(f).Contains("cache is current", StringComparison.Ordinal), "a cache that is current is left: " + LastStepLog(f));
		Equal(5, File.ReadAllLines(Path.Combine(stage.Folder, "game.txt")).Length, "no game was started for it");

		// the shader mod updated, and it will not run beside another one's file
		File.WriteAllText(Path.Combine(f.Mods, "Community Shaders", "SKSE", "Plugins", "CommunityShaders.dll"), "two, an update");
		GamePlan(stage, f, "refuses");
		why = stage.Run(f, new ShaderStep());
		Check(why?.Contains("stood down at start", StringComparison.Ordinal) == true && why.Contains("OtherShaders.dll", StringComparison.Ordinal), "it says which file: " + why);
		Equal(80, Directory.GetFiles(made, "*.pso", SearchOption.AllDirectories).Length, "and the cache from before stands");
		Equal(0, Procs.Pids("SkyrimSE.exe").Count, "the game is closed");
	}

	// the grass cache by the game's own way: started again after a crash until the flag in the game folder is gone. A first start that goes down at
	// once is a broken setup, and what stood before it stays
	static void T_TheGrassCacheIsBuiltInTheGame()
	{
		using var stage = new ToolStage("SkyrimSE.exe");
		using var f = new FakeMo2();
		f.WriteSetup(("grass", new JsonObject { ["by"] = "game", ["output_mod"] = "Output A", ["first_start_min"] = 1, ["min_files"] = 1 }));
		stage.Listed(f, "SkyrimSE", "");
		var flag = Path.Combine(f.Game, "PrecacheGrass.txt");
		var before = Directory.GetFiles(Path.Combine(f.Mods, "Output A")).Length;
		GamePlan(stage, f, "grass, crash");
		var why = stage.Run(f, new GrassStep());
		Check(why?.Contains("the first start crashed", StringComparison.Ordinal) == true, "told as what it is: " + why);
		Check(!File.Exists(flag) && Directory.GetFiles(Path.Combine(f.Mods, "Output A")).Length == before, "no flag left, and the old output stands");

		GamePlan(stage, f, "grass, crash later", "grass, whole");
		why = stage.Run(f, new GrassStep());
		var log = LastStepLog(f);
		Check(why == null, $"built: {why}\n{log}");
		Equal(25, Directory.GetFiles(Path.Combine(f.Mods, "Output A", "grass"), "*.cgid", SearchOption.AllDirectories).Length, "every file of both starts, and none of the start that failed: " + log);
		Check(!File.Exists(flag), "no flag left in the game folder");
		Check(!Directory.Exists(Path.Combine(f.Overwrite, "Grass")), "nor a cache in the overwrite");
		Equal(0, Procs.Pids("SkyrimSE.exe").Count, "the game is closed");
	}

	// FasterNGIO as a run starts it: a program of the command line, inside the small command file. (Handed "/c <file>" it stands in for the command
	// processor Mod Organizer starts, and carries the file out)
	static int FakeFasterNgio(string[] a_args)
	{
		if (a_args.Length > 1 && a_args[0] == "/c") {
			using var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"), "/d /c \"" + a_args[1] + "\"") { UseShellExecute = false, CreateNoWindow = true })!;
			p.WaitForExit();
			return 0;
		}
		var lines = File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "ngio.txt"));
		Console.WriteLine("FasterNGIO " + string.Join(" ", a_args));
		Console.WriteLine("exit code 7 of a worker of its own");
		for (var i = 0; i < int.Parse(lines[1], System.Globalization.CultureInfo.InvariantCulture); ++i) {
			Directory.CreateDirectory(lines[0]);
			File.WriteAllText(Path.Combine(lines[0], $"Tamriel.{i}.cgid"), "grass");
			Thread.Sleep(5);
		}
		Console.WriteLine("warning: a mesh was passed over");
		Console.Write("done");
		return int.Parse(lines[2], System.Globalization.CultureInfo.InvariantCulture);
	}

	// the grass cache by FasterNGIO, through its command file: what it prints is kept, its own end code is the one that counts, its files go into the
	// output mod - and a failure or an empty cache leaves the old one
	static void T_TheGrassCacheIsBuiltByFasterNgio()
	{
		using var stage = new ToolStage("FasterNGIO.exe");
		using var f = new FakeMo2();
		f.WriteSetup(("grass", new JsonObject { ["output_mod"] = "Output A", ["fasterngio_exe"] = stage.Exe, ["fasterngio_args"] = "--world Tamriel --note \"100% ä\"" }));
		stage.Listed(f, "FasterNGIO", "");
		var grass = Path.Combine(f.Overwrite, "grass");
		Directory.CreateDirectory(grass);
		File.WriteAllText(Path.Combine(grass, "old.cgid"), "old");
		// (no blank in its path, as ProgramData has none)
		var work = Path.Combine(Path.GetPathRoot(AppContext.BaseDirectory)!, OnWine() ? "tmp" : "", "ToolRunnerTests-" + Guid.NewGuid().ToString("N")[..8]);
		string? Step(int a_files, int a_exit)
		{
			File.WriteAllLines(Path.Combine(stage.Folder, "ngio.txt"), [grass, a_files.ToString(System.Globalization.CultureInfo.InvariantCulture), a_exit.ToString(System.Globalization.CultureInfo.InvariantCulture)]);
			Brand.WorkRootForTests = work;
			try {
				return stage.Run(f, new GrassStep());
			} finally {
				Brand.WorkRootForTests = null;
				Directory.Delete(work, true);
			}
		}
		var made = Path.Combine(f.Mods, "Output A", "grass");
		var why = Step(120, 0);
		var log = LastStepLog(f);
		Check(why == null, $"built: {why}\n{log}");
		Equal(120, Directory.GetFiles(made, "*.cgid").Length, "its files, and not the old one that lay in the overwrite");
		Check(log.Contains("| FasterNGIO --world Tamriel --note 100% ä", StringComparison.Ordinal) || log.Contains("warning: a mesh was passed over", StringComparison.Ordinal), "what it said is in the log: " + log);
		Check(!Directory.Exists(grass), "nothing left in the overwrite");
		why = Step(130, 3);
		Check(why?.Contains("ended with exit code", StringComparison.Ordinal) == true, "its failure is told: " + why);
		Equal(120, Directory.GetFiles(made, "*.cgid").Length, "and the cache from before stands");
		why = Step(4, 0);
		Check(why?.Contains("looks empty (4 files)", StringComparison.Ordinal) == true, "a cache that is none is told: " + why);
		Equal(120, Directory.GetFiles(made, "*.cgid").Length, "and the cache from before stands");
	}
}
