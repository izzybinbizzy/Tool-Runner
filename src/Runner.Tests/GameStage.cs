// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
using System.Diagnostics;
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
		case var play when play.StartsWith("play", StringComparison.Ordinal):
			return Playing(play);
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
		Check(GameLetGo(), "the game is closed");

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
		Check(GameLetGo(), "the game is closed");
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
		Check(GameLetGo(), "the game is closed");
	}

	// A game that stands still while it makes the cache is ended and started again: never told as a crash of a broken setup, however soon after its
	// start, and a start that added nothing counts as one. And how many starts are too many is the step's setting
	static void T_AGrassCacheThatStandsStillIsStartedAgain()
	{
		using var stage = new ToolStage("SkyrimSE.exe");
		using var f = new FakeMo2();
		stage.Listed(f, "SkyrimSE", "");
		string? Went(JsonObject a_settings, params string[] a_starts)
		{
			(a_settings["by"], a_settings["output_mod"], a_settings["min_files"]) = ("game", "Output A", 1);
			f.WriteSetup(("grass", a_settings));
			GamePlan(stage, f, a_starts);
			var why = stage.Run(f, new GrassStep());
			Check(!File.Exists(Path.Combine(f.Game, "PrecacheGrass.txt")) && GameLetGo(), "no flag left, and the game is closed");
			return why;
		}
		var still = Went(new JsonObject { ["stuck_min"] = 1, ["first_start_min"] = 5, ["max_idle_restarts"] = 1 }, "nothing", "grass, whole");
		Check(still?.Contains("1 restarts in a row built no new grass file", StringComparison.Ordinal) == true, "it stood still, and nothing came of it: " + still);
		Check(LastStepLog(f).Contains("the game is stuck", StringComparison.Ordinal), "said in the log: " + LastStepLog(f));
		Equal(5, File.ReadAllLines(Path.Combine(stage.Folder, "game.txt")).Length, "one start alone: the second was left");
		var again = Went(new JsonObject { ["stuck_min"] = 1, ["first_start_min"] = 5, ["max_idle_restarts"] = 2 }, "nothing", "grass, whole");
		Check(again == null, $"started again, it makes the cache: {again}\n{LastStepLog(f)}");
		var often = Went(new JsonObject { ["first_start_min"] = 1, ["max_restarts"] = 0 }, "grass, crash later", "grass, whole");
		Check(often?.Contains("the game was started 1 times and the grass cache is still not whole", StringComparison.Ordinal) == true, "no start more than the setting allows: " + often);
		Equal("TR-419", RunnerErrors.Find(often!)?.Code, "with what to do about it");
	}

	// a game in which no shader mod shows a sign of life is waited for as long as the step's setting says, not longer
	static void T_AShaderModThatSaysNothingIsTold()
	{
		using var stage = new ToolStage("SkyrimSE.exe");
		using var f = new FakeMo2();
		f.Mod("Community Shaders");
		var list = Path.Combine(f.ProfileDir, "modlist.txt");
		File.WriteAllText(list, File.ReadAllText(list).Replace("+Output A", "+Community Shaders\r\n+Output A", StringComparison.Ordinal));
		f.WriteSetup(("shaders", new JsonObject { ["caches"] = new JsonArray(new JsonObject { ["shader_mod"] = "Community Shaders", ["output_mod"] = "Shader Cache" }), ["sanity_min"] = 1 }));
		stage.Listed(f, "SkyrimSE", "");
		GamePlan(stage, f, "nothing");
		var why = stage.Run(f, new ShaderStep());
		Check(why?.Contains("gave no sign of running in 1 minutes", StringComparison.Ordinal) == true, $"told after the minute the setting gives: {why}\n{LastStepLog(f)}");
		Check(GameLetGo(), "the game is closed");
	}

	// FasterNGIO as a run starts it: a program of the command line, inside the small command file. (Handed "/c <file>" it stands in for the command
	// processor Mod Organizer starts, and carries the file out)
	static int FakeFasterNgio(string[] a_args)
	{
		if (a_args.Length > 1 && a_args[0] == "/c") {
			using var p = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"), "/d /c \"" + a_args[1] + "\"") { UseShellExecute = false, CreateNoWindow = true })!;
			p.WaitForExit();
			return 0;
		}
		var lines = File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "ngio.txt"));
		Console.WriteLine("FasterNGIO " + string.Join(" ", a_args));
		Console.WriteLine("exit code 7 of a worker of its own");
		File.Copy(lines[3], Path.Combine(AppContext.BaseDirectory, "seen.txt"), true);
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
		// (Wine's command processor reads a command file in its old code page, whatever the file says: only plain letters reach a program there)
		var letter = OnWine() ? "a" : "ä";
		using var stage = new ToolStage("FasterNGIO.exe");
		using var f = new FakeMo2();
		f.WriteSetup(("grass", new JsonObject { ["output_mod"] = "Output A", ["fasterngio_exe"] = stage.Exe, ["enable_during"] = new JsonArray("Off Mod"), ["disable_during"] = new JsonArray("Base Mod"), ["fasterngio_args"] = $"--world Tamriel --note \"100% {letter}\"" }));
		stage.Listed(f, "FasterNGIO", "");
		var grass = Path.Combine(f.Overwrite, "grass");
		Directory.CreateDirectory(grass);
		File.WriteAllText(Path.Combine(grass, "old.cgid"), "old");
		// (one mod on and one off while it runs)
		f.Mod("Off Mod");
		File.WriteAllText(Path.Combine(f.ProfileDir, "modlist.txt"), f.Text("modlist.txt").Replace("-Other_separator", "-Off Mod\r\n-Other_separator", StringComparison.Ordinal));
		// (no blank in its path, as ProgramData has none)
		var work = Path.Combine(Path.GetPathRoot(AppContext.BaseDirectory)!, OnWine() ? "tmp" : "", "ToolRunnerTests-" + Guid.NewGuid().ToString("N")[..8]);
		string? Step(int a_files, int a_exit)
		{
			File.WriteAllLines(Path.Combine(stage.Folder, "ngio.txt"), [grass, a_files.ToString(System.Globalization.CultureInfo.InvariantCulture), a_exit.ToString(System.Globalization.CultureInfo.InvariantCulture), Path.Combine(f.ProfileDir, "modlist.txt")]);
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
		var seen = File.ReadAllLines(Path.Combine(stage.Folder, "seen.txt"));
		Check(seen.Contains("+Off Mod") && seen.Contains("-Base Mod") && seen.Contains("-Output A"), "while it ran, the mods the step names stood on and off: " + string.Join(" | ", seen));
		Check(f.Text("modlist.txt").Contains("-Off Mod", StringComparison.Ordinal) && f.Text("modlist.txt").Contains("+Base Mod", StringComparison.Ordinal), "and as before after it: " + f.Text("modlist.txt"));
		Check(log.Contains("| warning: a mesh was passed over", StringComparison.Ordinal), "its warning is in the log: " + log);
		var printed = File.ReadAllText(Path.Combine(new DirectoryInfo(Runner.RunsDir(f.Data)).GetDirectories().OrderByDescending(d => d.CreationTimeUtc).First().FullName, "FasterNGIO output.txt"));
		Check(printed.Contains("FasterNGIO --world Tamriel --note 100% " + letter, StringComparison.Ordinal), "a percent sign and a letter outside plain English reach it as they were set, and all it printed is kept: " + printed);
		Check(!Directory.Exists(grass), "nothing left in the overwrite");
		why = Step(130, 3);
		Check(why?.Contains("ended with exit code", StringComparison.Ordinal) == true, "its failure is told: " + why);
		Equal(120, Directory.GetFiles(made, "*.cgid").Length, "and the cache from before stands");
		why = Step(4, 0);
		Check(why?.Contains("looks empty (4 files)", StringComparison.Ordinal) == true, "a cache that is none is told: " + why);
		Equal(120, Directory.GetFiles(made, "*.cgid").Length, "and the cache from before stands");
	}

	// A FasterNGIO asked of Mod Organizer that does not come: which of three it was - none came, it was over at once, or the one that is open is
	// somebody else's - and no command file is left that would start it later
	static void T_AFasterNgioThatDoesNotComeIsToldAsWhatItIs()
	{
		using var stage = new ToolStage("FasterNGIO.exe");
		using var f = new FakeMo2();
		f.WriteSetup(("grass", new JsonObject { ["output_mod"] = "Output A", ["fasterngio_exe"] = stage.Exe }));
		stage.Listed(f, "FasterNGIO", "");
		var work = Path.Combine(Path.GetPathRoot(AppContext.BaseDirectory)!, OnWine() ? "tmp" : "", "ToolRunnerTests-" + Guid.NewGuid().ToString("N")[..8]);
		string[] Left() => Directory.GetFiles(Path.Combine(work, "fasterngio"), "*.cmd");
		// Mod Organizer, which starts nothing it is asked for: a_asked is told the command file it was handed
		(Func<Mo2Control.ReadySignals> Ready, Func<string, string, int> Launch) Hand(Action<string> a_asked)
		{
			var (ready, launch) = stage.Hand(f);
			var mo2 = 0;
			return (ready, (cmd, folder) => {
				if (!cmd.Contains(" run ", StringComparison.Ordinal)) {
					return mo2 = launch(cmd, folder);
				}
				var file = System.Text.RegularExpressions.Regex.Match(cmd, @"[^\s""]+-[0-9a-f]{12}\.cmd").Value;
				Check(File.Exists(file), "handed a command file that is there: " + cmd);
				a_asked(file);
				return mo2;
			});
		}
		string SetUp(Action<string> a_asked, CancellationToken a_ct = default)
		{
			Mo2Control.StandIn = Hand(a_asked);
			try {
				ToolSettings.Learn(Setup.Load(f.SetupFile), "grass", RunLog.Null, a_ct);
				return "";
			} catch (Exception e) when (e is StepFailedException or OperationCanceledException) {
				return e.Message;
			} finally {
				Mo2Control.StandIn = null;
				stage.EndAll();
			}
		}
		// a FasterNGIO that has nothing to do with this start
		Process Theirs()
		{
			var exe = Path.Combine(f.Root, "theirs", "FasterNGIO.exe");
			Directory.CreateDirectory(Path.GetDirectoryName(exe)!);
			File.Copy(Path.Combine(Environment.SystemDirectory, "PING.EXE"), exe, true);
			return Started(exe, "-n 60 127.0.0.1");
		}
		void Over(string a_cmd) => File.WriteAllText(Path.ChangeExtension(a_cmd, ".txt"), "over");

		var was = (Mo2Control.ToolStart, Mo2Control.LateTool);
		(Mo2Control.ToolStart, Mo2Control.LateTool) = (TimeSpan.FromSeconds(4), TimeSpan.FromMilliseconds(300));
		Brand.WorkRootForTests = work;
		try {
			var why = SetUp(_ => { });
			Check(why.Contains("did not start FasterNGIO's window within", StringComparison.Ordinal), "none came: " + why);
			Equal(0, Left().Length, "given up: no command file left");
			using (var stop = new CancellationTokenSource()) {
				SetUp(_ => stop.Cancel(), stop.Token);
				Check(stop.IsCancellationRequested, "stopped while it was awaited");
				Equal(0, Left().Length, "stopped: no command file left");
			}
			using (var theirs = Theirs()) {
				using var end = new StandIn(theirs);
				why = SetUp(Over);
				Check(why.Contains("started and ended at once", StringComparison.Ordinal), "over at once, beside one that was open before: " + why);
				Check(!theirs.HasExited, "which stays open");
			}
			Process? late = null;
			try {
				why = SetUp(cmd => {
					late = Theirs();
					Over(cmd);
				});
				Check(why.Contains("was not started through this Mod Organizer", StringComparison.Ordinal) && RunnerErrors.Find(why)?.Code == "TR-405", "one that came meanwhile, by another hand: " + why);
			} finally {
				if (late != null) {
					new StandIn(late).Dispose();
					late.Dispose();
				}
			}

			// the step of a run: a Stop before Mod Organizer comes to it
			using (var stop = new CancellationTokenSource()) {
				var ctx = StepContext(f, "grass", a_cancel: stop.Token);
				(ctx.Control.ReadyProbe, ctx.Control.Launch) = Hand(_ => {
					// (what stands in for Mod Organizer has no window to close)
					stage.EndAll();
					stop.Cancel();
				});
				using (ctx.Log) {
					try {
						Thrown<OperationCanceledException>(() => new GrassStep().Run(ctx, new StepSettings(ctx.Setup.StepSettings("grass")!)), "a Stop while it is awaited");
					} finally {
						stage.EndAll();
					}
				}
				Equal(0, Left().Length, "stopped in a run: no command file left");
			}
		} finally {
			Brand.WorkRootForTests = null;
			(Mo2Control.ToolStart, Mo2Control.LateTool) = was;
			Files.DeleteDir(work);
		}
	}

	// What one start of FasterNGIO writes is never read as another's: names of its own, and what is left of earlier ones goes where it can
	static void T_EachStartOfFasterNgioHasItsOwnFiles()
	{
		var work = Path.Combine(Path.GetPathRoot(AppContext.BaseDirectory)!, OnWine() ? "tmp" : "", "ToolRunnerTests-" + Guid.NewGuid().ToString("N")[..8]);
		Brand.WorkRootForTests = work;
		try {
			var folder = GrassStep.WrapperFolder();
			var (command, written, other) = (Path.Combine(folder, "run-old.cmd"), Path.Combine(folder, "run-old.txt"), Path.Combine(folder, "window-old.cmd"));
			foreach (var file in new[] { command, written, other }) {
				File.WriteAllText(file, "exit code 0");
			}
			(string Command, string Written) first, second;
			// (an earlier FasterNGIO still writes)
			using (new FileStream(written, FileMode.Open, FileAccess.ReadWrite, FileShare.Read)) {
				(first, second) = (GrassStep.StartFiles("run"), GrassStep.StartFiles("run"));
				Check(!File.Exists(command) && File.Exists(written), "a command file left behind goes, a file still written to is passed over");
			}
			Check(File.Exists(other), "the window's files are not the run's");
			Equal(4, new[] { first.Command, first.Written, second.Command, second.Written }.Except([command, written], StringComparer.OrdinalIgnoreCase).Count(), "four names, none used before");
			Check(first.Command.EndsWith(".cmd", StringComparison.Ordinal) && Files.IsUnder(first.Command, folder) && !File.Exists(first.Written), "in that folder, nothing written yet");
		} finally {
			Brand.WorkRootForTests = null;
			Files.DeleteDir(work);
		}
	}

	// a tool whose window the player sets up: open for a while, it writes what "saves.txt" beside it says ("file|text"; "wait": it stays open) and
	// how the mod list stood meanwhile
	static int ToolToSetUp()
	{
		var here = AppContext.BaseDirectory;
		var saves = File.ReadAllLines(Path.Combine(here, "saves.txt"));
		File.Copy(saves[0], Path.Combine(Path.GetDirectoryName(saves[0])!, "seen by the tool.txt"), true);
		Thread.Sleep(2500);
		foreach (var save in saves.Skip(1)) {
			if (save == "wait") {
				Thread.Sleep(TimeSpan.FromMinutes(3));
				continue;
			}
			var at = Path.Combine(here, save.Split('|')[0]);
			Directory.CreateDirectory(Path.GetDirectoryName(at)!);
			File.WriteAllText(at, save.Split('|')[1]);
		}
		return 0;
	}

	// "Set it up" from start to end: the tool opened through Mod Organizer, an earlier tool's output on for as long as it is open, what it saved kept
	// for the runs - nothing new saved keeps what there was, and a Stop while it is open leaves no tick behind for good
	static void T_AToolIsSetUpInItsWindow()
	{
		using var stage = new ToolStage("Set Me Up.exe");
		using var f = new FakeMo2();
		f.Mod("Terrain LOD");
		File.WriteAllText(Path.Combine(f.Mods, "Terrain LOD", "a.dds"), "terrain");
		var list = Path.Combine(f.ProfileDir, "modlist.txt");
		File.WriteAllText(list, File.ReadAllText(list).Replace("+Output A", "-Terrain LOD\r\n+Output A", StringComparison.Ordinal));
		var before = File.ReadAllText(list);
		f.WriteSetup(("xlodgen", new JsonObject { ["output_mod"] = "Terrain LOD" }), ("texgen", new JsonObject { ["executable"] = "TexGen", ["output_mod"] = "Output A" }));
		stage.Listed(f, "TexGen", "");
		var said = new List<string>();
		(ToolSettings.Learned? Kept, string? Why) SetUp(CancellationToken a_ct = default, params string[] a_saves)
		{
			File.WriteAllLines(Path.Combine(stage.Folder, "saves.txt"), [list, .. a_saves]);
			said.Clear();
			Mo2Control.StandIn = stage.Hand(f);
			try {
				return (ToolSettings.Learn(Setup.Load(f.SetupFile), "texgen", RunLog.Listening((t, _) => said.Add(t)), a_ct, m => said.Add("still on: " + m), () => said.Add("opened")), null);
			} catch (Exception e) when (e is StepFailedException or OperationCanceledException) {
				return (null, e.GetType().Name + ": " + e.Message);
			} finally {
				Mo2Control.StandIn = null;
				stage.EndAll();
			}
		}
		string All() => string.Join(" | ", said);

		var none = SetUp();
		Check(said.IndexOf("opened") is >= 0 and var up && up < said.FindIndex(l => l.Contains("is open - set it up", StringComparison.Ordinal)), "known to be open when that is said: " + All());
		Check(none.Why?.Contains("saved", StringComparison.Ordinal) == true && RunnerErrors.Find(none.Why) != null, "a tool that saved nothing yet is told: " + none.Why);
		var first = SetUp(default, @"Settings\mine.ini|quality=high");
		Check(first.Kept?.Files is [var one] && one.Live.EndsWith(@"Settings\mine.ini", StringComparison.OrdinalIgnoreCase), $"what it saved is kept: {first.Why} {All()}");
		Check(said.Contains("opened") && said.Any(l => l.Contains("switched on while", StringComparison.Ordinal) && l.Contains("Terrain LOD", StringComparison.Ordinal)), "told: " + All());
		Check(File.ReadAllText(Path.Combine(f.ProfileDir, "seen by the tool.txt")).Contains("+Terrain LOD", StringComparison.Ordinal), "the terrain LOD was on while the tool was open");
		Equal(before, File.ReadAllText(list), "and the mod list is byte for byte as it was");
		var stored = Path.Combine(ToolSettings.Folder(Setup.Load(f.SetupFile), "texgen"), first.Kept!.Files[0].Stored);
		Equal("quality=high", File.ReadAllText(stored), "a copy of its own");

		// opened again and closed with nothing saved
		var again = SetUp();
		Check(again.Kept?.Files.Count == 1 && All().Contains("nothing new was saved", StringComparison.Ordinal), $"kept as it was: {again.Why} {All()}");

		// a Stop while it is open: the tool stays the player's, the mod stays on for it - on record, and off again at the next one
		using var early = new CancellationTokenSource(TimeSpan.FromMilliseconds(700));
		var called = SetUp(early.Token, "wait");
		// (what stands in for Mod Organizer has no window to close: a mod it still holds is named and left to the next one)
		Check(called.Kept == null && (File.ReadAllText(list) == before || said.Contains("still on: Terrain LOD")), $"a Stop before the tool is open: {called.Why} {All()}");
		using var stop = new CancellationTokenSource();
		said.Clear();
		var waiting = Task.Run(() => SetUp(stop.Token, "wait"));
		for (var i = 0; i < 600 && !waiting.IsCompleted; ++i) {
			if (said.ToArray().Contains("opened")) {
				break;
			}
			Thread.Sleep(50);
		}
		stop.Cancel();
		var stopped = waiting.Result;
		Check(stopped.Why?.StartsWith("OperationCanceled", StringComparison.Ordinal) == true && said.Contains("still on: Terrain LOD"), $"stopped, and the mod still on is named: {stopped.Why} {All()}");
		var next = SetUp(default, @"Settings\mine.ini|quality=low");
		Check(next.Kept != null, $"the next one: {next.Why} {All()}");
		Equal(before, File.ReadAllText(list), "and the mod list is byte for byte as it was, the mod left on by the Stop too");
		Equal("quality=low", File.ReadAllText(Path.Combine(ToolSettings.Folder(Setup.Load(f.SetupFile), "texgen"), next.Kept!.Files[0].Stored)), "with what it saved last");

		// a run that was cut off still waits for its put-back: refused as a start is, nothing opened and nothing switched
		var cut = new Journal { Id = "cut off", Folder = Path.Combine(Runner.RunsDir(f.Data), "cut off"), SetupFile = f.SetupFile, SetupName = "Test", Started = new DateTime(2026, 1, 1), State = RunState.Running, Pid = 0 };
		Directory.CreateDirectory(cut.Folder);
		cut.Save();
		var refused = SetUp(default, @"Settings\mine.ini|quality=none");
		Check(refused.Why?.Contains("did not finish - put the profile back first", StringComparison.Ordinal) == true && RunnerErrors.Find(refused.Why)?.Code == "TR-105" && !said.Contains("opened"), $"refused: {refused.Why} {All()}");
		Equal(before, File.ReadAllText(list), "and nothing was switched");
	}

	// The game with DevBench in it, as its source answers (1.43), for a world of one character, one follower and DynDOLOD's switch: a save is that
	// world as it stands. "devbench.txt" beside it: where it writes its port, the saves folder, a list of the calls it got
	static int Playing(string a_act)
	{
		var set = File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "devbench.txt"));
		var (portFile, saves, calls) = (set[0], set[1], set[2]);
		var world = new JsonObject();
		var gate = new Lock();
		var up = Stopwatch.StartNew();
		TimeSpan? there = null;
		var boxes = new Queue<(string Body, string[] Buttons)>();
		JsonObject Ok(params (string Key, JsonNode? Value)[] a_values)
		{
			var o = new JsonObject();
			foreach (var (k, v) in a_values) {
				o[k] = v;
			}
			return new JsonObject { ["result"] = o };
		}
		void Did(string a_what) => File.AppendAllText(calls, a_what + "\n");
		(int, string) Reply(string a_path, string a_body)
		{
			lock (gate) {
				var ask = (JsonObject)JsonNode.Parse(a_body)!;
				var tool = a_path[(a_path.LastIndexOf('/') + 1)..];
				string Word(string a_key) => ask[a_key]?.ToString() ?? "";
				var loaded = there is { } at && up.Elapsed >= at && boxes.Count == 0;
				JsonObject? said = (tool, Word("kind") + Word("action")) switch {
					("inspect", "health") => Ok(("frame", (long)(up.Elapsed.TotalMilliseconds / 16)), ("pid", Environment.ProcessId)),
					("inspect", "state") => Ok(("playerLoaded", loaded)),
					("inspect", "shadercache") => Shaders(),
					("inspect", "refs") => Ok(("refs", new JsonArray(new JsonObject { ["formId"] = "0x00000014", ["actor"] = new JsonObject { ["playerTeammate"] = false, ["alive"] = true } },
						new JsonObject { ["formId"] = "0x000A2C94", ["actor"] = new JsonObject { ["playerTeammate"] = true, ["alive"] = true } }))),
					("menu", "list") => Ok(("openMenus", new JsonArray(loaded || there == null ? "HUD Menu" : "Loading Menu")), ("messageBoxOpen", boxes.Count > 0)),
					("menu", "describe") => boxes.TryPeek(out var box) ? Ok(("messageBoxOpen", true), ("bodyText", box.Body), ("buttons", new JsonArray([.. box.Buttons.Select(b => (JsonNode)b)]))) : Ok(("messageBoxOpen", false)),
					("menu", "accept") => Accept(ask["index"]!.GetValue<int>()),
					("game", "setAlwaysActive") => Ok(("ok", true)),
					("game", "load") => Load(Word("name")),
					("game", "save") => Save(Word("name")),
					("console", "exec") => Command(Word("command")),
					("papyrus", "call") => Script(Word("function"), (ask["self"] as JsonObject)?["form"]?.ToString() ?? "", ask["args"]!.AsArray()),
					_ => null,
				};
				return said == null ? (400, "{\"error\":\"nothing of that name\"}") : (200, said.ToJsonString());
			}
		}
		// what a shader mod says of its start-up pass: fifty shaders, ten of them in its cache (or all), done within eight seconds (or never)
		JsonObject? Shaders()
		{
			if (!a_act.StartsWith("play, shaders", StringComparison.Ordinal)) {
				return null;
			}
			if (a_act.Contains("gone", StringComparison.Ordinal) && up.Elapsed.TotalSeconds > 6) {
				Environment.Exit(3);
			}
			var cached = a_act.Contains("cached", StringComparison.Ordinal);
			var done = cached ? 50 : (int)Math.Min(a_act.Contains("never", StringComparison.Ordinal) ? 49 : 50, up.Elapsed.TotalSeconds / 8 * 50);
			return Ok(("compiling", done < 50), ("totalTasks", 50), ("completedTasks", done), ("diskHitTasks", Math.Min(done, cached ? 50 : 10)));
		}
		JsonObject Accept(int a_at)
		{
			var (body, buttons) = boxes.Dequeue();
			Did($"box: {body} -> {buttons[a_at]}");
			there = up.Elapsed + TimeSpan.FromMilliseconds(300);
			return Ok(("ok", true));
		}
		JsonObject Load(string a_name)
		{
			world = (JsonObject)JsonNode.Parse(File.ReadAllText(Path.Combine(saves, a_name + ".ess")))!;
			Did($"load {a_name}" + (Shaders()?["result"]?["compiling"]?.GetValue<bool>() == true ? " (while shaders compile)" : ""));
			if (a_act == "play, compiles under the load") {
				var cache = File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "game.txt"))[1];
				Directory.CreateDirectory(cache);
				// (one shader after another, for as long as it is open)
				_ = Task.Run(() => {
					for (; ; Thread.Sleep(TimeSpan.FromSeconds(20))) {
						File.WriteAllText(Path.Combine(cache, "one.pso"), "made by the game");
					}
				});
				return Ok(("ok", true));
			}
			boxes.Enqueue(("This save relies on content that is no longer present. Some of it may be lost. Continue loading?", ["Yes", "No"]));
			boxes.Enqueue(("Start the survival mod now? It can be started later in its menu.", ["Start", "Not now"]));
			there = up.Elapsed + TimeSpan.FromMilliseconds(800);
			return Ok(("ok", true));
		}
		JsonObject Save(string a_name)
		{
			Did($"save {a_name}");
			if (a_act == "play, gone at the save") {
				Environment.Exit(3);
			}
			var now = world.ToJsonString();
			_ = Task.Run(() => {
				Thread.Sleep(700);
				File.WriteAllText(Path.Combine(saves, a_name + ".ess"), now);
				File.WriteAllText(Path.Combine(saves, a_name + ".skse"), "co-save");
			});
			return Ok(("ok", true));
		}
		JsonObject Command(string a_line)
		{
			Did(a_line);
			if (a_line.StartsWith("coc ", StringComparison.Ordinal)) {
				world["place"] = a_line[4..];
				there = up.Elapsed + TimeSpan.FromMilliseconds(500);
			}
			return Ok(("ok", true));
		}
		JsonObject Script(string a_function, string a_self, JsonArray a_args)
		{
			if (a_function is "SetMyActive" or "PlaceAtMe" or "MoveTo" or "Delete" or "SetAngle") {
				Did($"{a_self}.{a_function}({string.Join(", ", a_args.Select(x => x?.ToJsonString()))})".TrimStart('.'));
			}
			JsonNode? back = null;
			switch (a_function) {
			case "GetMyActive":
				back = world["dyndolod"]!.GetValue<bool>();
				break;
			case "SetMyActive":
				world["dyndolod"] = a_act != "play, DynDOLOD stays on" && a_args[0]!.GetValue<bool>();
				if (a_act == "play, DynDOLOD stays on") {
					world["dyndolod"] = true;
				}
				break;
			case "PlaceAtMe":
				world["marker"] = world["place"]!.ToString();
				back = new JsonObject { ["formId"] = "0xFF000801" };
				break;
			case "GetAngleZ":
				back = 90.5;
				break;
			case "MoveTo" when a_self == "0x00000014":
				world["place"] = world["marker"]!.ToString();
				there = up.Elapsed + TimeSpan.FromMilliseconds(500);
				break;
			case "MoveTo":
				world["follower"] = world["place"]!.ToString();
				break;
			case "Delete":
				world.Remove("marker");
				break;
			case "GetRace":
				back = new JsonObject { ["formId"] = "0x00013746" };
				break;
			case "GetFormFromFile":
				back = new JsonObject { ["formId"] = "0x0200283A" };
				break;
			case "IsMovementControlsEnabled":
				back = true;
				break;
			case "IsOnMount" or "IsInKillMove" or "IsBleedingOut" or "IsInMenuMode":
				back = false;
				break;
			default:
				break;
			}
			return Ok(("called", true), ("returned", back));
		}
		using var server = new SmallServer();
		var serving = server.Serve(Reply);
		Directory.CreateDirectory(Path.GetDirectoryName(portFile)!);
		File.WriteAllText(portFile, new JsonObject { ["port"] = server.Port }.ToJsonString());
		serving.Wait(TimeSpan.FromMinutes(5));
		return 0;
	}

	// (Windows lists a program for a moment after it has ended)
	static bool GameLetGo()
	{
		for (var sw = Stopwatch.StartNew(); Procs.Pids("SkyrimSE.exe").Count > 0; Thread.Sleep(100)) {
			if (sw.Elapsed > TimeSpan.FromSeconds(10)) {
				return false;
			}
		}
		return true;
	}

	// The clean save and the final save, all of it in the game: from the player's newest save DynDOLOD is off and the character put aside, the clean save
	// made with the old outputs off, and at the end the character stands where it stood, its follower beside it, DynDOLOD on
	static void T_TheCleanSaveAndTheFinalSaveAreMadeInTheGame()
	{
		var was = InGame.PlacePoll;
		InGame.PlacePoll = TimeSpan.FromMilliseconds(150);
		try {
			using var stage = new ToolStage("SkyrimSE.exe");
			using var f = new FakeMo2();
			foreach (var (mod, dll) in new[] { ("DevBench", "devbench.dll"), ("DynDOLOD DLL", "DynDOLOD.dll") }) {
				f.Mod(mod);
				Directory.CreateDirectory(Path.Combine(f.Mods, mod, "SKSE", "Plugins"));
				File.WriteAllText(Path.Combine(f.Mods, mod, "SKSE", "Plugins", dll), "");
			}
			var list = Path.Combine(f.ProfileDir, "modlist.txt");
			File.WriteAllText(list, File.ReadAllText(list).Replace("+Output A", "+DevBench\r\n+DynDOLOD DLL\r\n+Output A", StringComparison.Ordinal));
			File.WriteAllText(Path.Combine(f.ProfileDir, "settings.ini"), "[General]\r\nLocalSaves=true\r\n");
			var saves = Path.Combine(f.ProfileDir, "saves");
			Directory.CreateDirectory(saves);
			void Player(string a_name, string a_place, DateTime a_at)
			{
				var file = Path.Combine(saves, a_name + ".ess");
				File.WriteAllText(file, new JsonObject { ["place"] = a_place, ["dyndolod"] = true, ["follower"] = a_place }.ToJsonString());
				File.SetLastWriteTimeUtc(file, a_at);
			}
			Player("Save 1 - Riverwood", "Riverwood", DateTime.UtcNow.AddDays(-2));
			Player("Save 2 - Whiterun", "Whiterun", DateTime.UtcNow.AddDays(-1));
			var short_ = new JsonObject { ["wait_s"] = 1, ["dyndolod_wait_s"] = 1, ["settle_s"] = 1 };
			f.WriteSetup(("cleansave", short_), ("playsave", (JsonObject)short_.DeepClone()));
			stage.Listed(f, "SkyrimSE", "");
			var (portFile, calls) = (Path.Combine(f.Root, "devbench", "runtime.json"), Path.Combine(f.Root, "calls.txt"));
			File.WriteAllLines(Path.Combine(stage.Folder, "devbench.txt"), [portFile, saves, calls]);
			RunContext Begin()
			{
				File.WriteAllText(calls, "");
				var c = StepContext(f, "cleansave", new DevBench("http://127.0.0.1:1/api/tool/", portFile));
				(c.Control.ReadyProbe, c.Control.Launch) = stage.Hand(f);
				return c;
			}
			JsonObject World(string a_save) => (JsonObject)JsonNode.Parse(File.ReadAllText(Path.Combine(saves, a_save + ".ess")))!;

			GamePlan(stage, f, "play", "play", "play");
			var ctx = Begin();
			var s = new StepSettings(short_);
			using (ctx.Log) {
				try {
					InGame.Deactivate(ctx, s);
					var off = World(InGame.SaveOff);
					Check(off["place"]!.ToString() == "QASmoke" && !off["dyndolod"]!.GetValue<bool>() && off["marker"]!.ToString() == "Whiterun", "off, out of the way, the place kept: " + off.ToJsonString());
					InGame.CleanSaves(ctx, s);
					Equal(off.ToJsonString(), World(InGame.SaveClean).ToJsonString(), "the clean save is that one, loaded and saved with the old outputs off");
					InGame.PlaySave(ctx, s);
				} catch (StepFailedException e) {
					stage.EndAll();
					throw new InvalidOperationException($"{e.Message}\ncalls:\n{File.ReadAllText(calls)}\nlog:\n{LastStepLog(f)}");
				}
			}
			var end = World(InGame.SaveReady);
			var did = File.ReadAllText(calls);
			Console.WriteLine("      " + did.TrimEnd().Replace("\n", "\n      ", StringComparison.Ordinal));
			Check(end["place"]!.ToString() == "Whiterun" && end["follower"]!.ToString() == "Whiterun" && end["dyndolod"]!.GetValue<bool>() && end["marker"] == null, $"where it stood, the follower too, DynDOLOD on, the marker gone: {end.ToJsonString()}\n{did}");
			Check(did.StartsWith("load Save 2 - Whiterun\nbox: This save relies on content that is no longer present. Some of it may be lost. Continue loading? -> Yes\nbox: Start the survival mod now?", StringComparison.Ordinal) &&
				did.Contains("in its menu. -> Not now", StringComparison.Ordinal), "the newest save, its warning passed, a mod's question declined: " + did);
			Equal("Whiterun Riverwood", $"{World("Save 2 - Whiterun")["place"]} {World("Save 1 - Riverwood")["place"]}", "the player's own saves are as they were");
			Check(Directory.GetFiles(Path.Combine(ctx.BackupFolder, InGame.SavesCopyFolder), "*.ess").Length >= 2, "and copied first");
			Check(GameLetGo(), "the game is closed");

			// a setup that leaves DynDOLOD on for its clean save
			GamePlan(stage, f, "play");
			var left = Begin();
			using (left.Log) {
				try {
					InGame.Deactivate(left, new StepSettings(new JsonObject { ["wait_s"] = 1, ["settle_s"] = 1, ["dyndolod_off"] = false }));
				} finally {
					stage.EndAll();
				}
			}
			Check(World(InGame.SaveOff)["dyndolod"]!.GetValue<bool>() && !File.ReadAllText(calls).Contains("SetMyActive", StringComparison.Ordinal), "left on, and never asked: " + File.ReadAllText(calls));
			Check(GameLetGo(), "the game is closed");

			// the game goes down as it is asked to save, and a DynDOLOD that will not switch off
			foreach (var (act, words) in new[] { ("play, gone at the save", "while it was saving"), ("play, DynDOLOD stays on", "DynDOLOD did not switch off") }) {
				File.Delete(Path.Combine(saves, InGame.SaveOff + ".ess"));
				GamePlan(stage, f, act);
				var c = Begin();
				using (c.Log) {
					var why = "";
					try {
						InGame.Deactivate(c, s);
					} catch (StepFailedException e) {
						why = e.Message;
					}
					stage.EndAll();
					Check(why.Contains(words, StringComparison.Ordinal), $"{act}: told as what it is: {why}\n{File.ReadAllText(calls)}");
					Check(!File.Exists(Path.Combine(saves, InGame.SaveOff + ".ess")), "and no save of it");
				}
				Check(GameLetGo(), "the game is closed");
			}
		} finally {
			InGame.PlacePoll = was;
		}
	}

	// Mod Organizer as far as closing it goes: its main window, and what it says when it is asked to close. "closing.txt" beside it says what: the box's
	// kind and its words; what was pressed goes to "answers.txt"
	static int StandInMo2()
	{
		var said = File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "closing.txt"));
		using var form = new System.Windows.Forms.Form { Text = "Mod Organizer v2.5.2 - a stand-in", Width = 420, Height = 260 };
		var asking = false;
		form.FormClosing += (_, e) => {
			// (asked to close again while its box is open, a real one's window is off: nothing comes of it)
			if (asking) {
				e.Cancel = true;
				return;
			}
			asking = true;
			if (said[0] == "stays") {
				form.Hide();
				e.Cancel = true;
				return;
			}
			if (said[0].StartsWith("starts ", StringComparison.Ordinal)) {
				var program = Path.Combine(AppContext.BaseDirectory, said[0][7..]);
				File.Copy(Path.Combine(Environment.SystemDirectory, "PING.EXE"), program, true);
				Process.Start(new ProcessStartInfo(program, "-n 30 127.0.0.1") { UseShellExecute = false, CreateNoWindow = true })?.Dispose();
			}
			const uint ok = 0, okCancel = 1, yesNo = 4;
			var answer = said[1] == "" ? 6 : MessageBoxW(form.Handle, said[1], "Mod Organizer", said[0] switch { "notice" => ok, "ok or cancel" => okCancel, _ => yesNo });
			File.AppendAllText(Path.Combine(AppContext.BaseDirectory, "answers.txt"), answer + " ");
			e.Cancel = answer is 7 or 2;
			asking = false;
		};
		System.Windows.Forms.Application.Run(form);
		return 0;
	}

	// What Mod Organizer asks as it closes: its own quit question and its notices are answered, a download and the player's own programs are never ended,
	// and a question about files is left to the player. One that only hides its window, and does nothing more, is ended
	static void T_ModOrganizersOwnBoxesAreAnsweredAsItCloses()
	{
		var was = (Mo2Control.PlayerQuiet, Mo2Control.LeftoverGrace);
		(Mo2Control.PlayerQuiet, Mo2Control.LeftoverGrace) = (TimeSpan.Zero, TimeSpan.FromSeconds(3));
		using var f = new FakeMo2();
		try {
			foreach (var file in Directory.GetFiles(AppContext.BaseDirectory)) {
				File.Copy(file, Path.Combine(f.Instance, Path.GetFileName(file)));
			}
			File.Copy(Environment.ProcessPath!, f.Exe, true);
			var answers = Path.Combine(f.Instance, "answers.txt");
			foreach (var (kind, words, pressed, why, log) in new[] {
				("nothing", "", "6", "", "Mod Organizer closed after"),
				("question", "Are you sure you want to quit?", "6", "", "Mod Organizer asked on close: "),
				("notice", "Fehler beim Speichern der Fenstergr\u00F6\u00DFe", "1", "", "Mod Organizer asked on close: "),
				("ok or cancel", "There are still downloads in progress, do you really want to quit?", "2", "asked about downloads in progress - answered Cancel, left open", ""),
				("question", "Programs are still running under Mod Organizer. Close it all the same?", "6", "", "Mod Organizer asked on close: "),
				("starts VBCSCompiler.exe", "Programs are still running under Mod Organizer. Close it all the same?", "6", "", "Mod Organizer asked on close: "),
				("starts Player.exe", "Programs are still running under Mod Organizer. Close it all the same?", "7", "among them the player's (Player.exe)", ""),
				("question", "Old.esp is a leftover. Move the file to the Recycle Bin before Mod Organizer closes?", "", "it shows a box only the player can answer: ", "a box this run does not answer"),
				("stays", "", "", "", "closed its window but did not end"),
			}) {
				File.WriteAllLines(Path.Combine(f.Instance, "closing.txt"), [kind, words]);
				f.WriteSetup(("texgen", new JsonObject()));
				File.WriteAllText(answers, "");
				var what = $"{kind}: \"{words}\"";
				using var mo2 = Process.Start(new ProcessStartInfo(f.Exe) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = f.Instance })!;
				try {
					var up = Stopwatch.StartNew();
					while (Native.TopWindowsOf([mo2.Id]).Count == 0 && up.Elapsed < TimeSpan.FromSeconds(30)) {
						Thread.Sleep(100);
					}
					var ctx = StepContext(f, "texgen");
					var got = "";
					using (ctx.Log) {
						ctx.Control.AllowCloseTheirs = true;
						try {
							ctx.Control.Close(TimeSpan.FromSeconds(kind == "stays" ? 60 : 15));
						} catch (Exception e) when (e is StepFailedException or Mo2BusyException) {
							got = e.Message;
						}
					}
					var said = LastStepLog(f);
					Check(why == "" ? got == "" : got.Contains(why, StringComparison.OrdinalIgnoreCase), $"{what} - {got}\n{said}\nwhat it shows: " +
						string.Join(" | ", Native.TopWindowsOf([mo2.Id]).Select(h => $"{Native.ClassName(h)} \"{Native.WindowText(h)}\"")) + $"; worked {Procs.Cpu(mo2.Id).TotalSeconds:0.0} s");
					Check(log == "" || said.Contains(log, StringComparison.Ordinal), $"{what}, its log: {said}");
					// (its own answer is on the disk a moment after the box has gone)
					for (var i = 0; i < 40 && pressed != "" && File.ReadAllText(answers) == ""; ++i) {
						Thread.Sleep(100);
					}
					Equal(pressed, File.ReadAllText(answers).Trim(), what + ", pressed");
					Equal(why == "", mo2.WaitForExit(why == "" ? 5000 : 0), what + ", closed");
				} finally {
					if (!mo2.HasExited) {
						mo2.Kill(true);
						mo2.WaitForExit(10_000);
					}
				}
			}
		} finally {
			(Mo2Control.PlayerQuiet, Mo2Control.LeftoverGrace) = was;
		}
	}

	// A game start with a shader mod in it: the save is loaded once the mod says its shaders are ready, what was compiled is told from what came out of
	// the cache, and a pass that never ends or a game that goes down in it ends the step with that
	static void T_ASaveWaitsForTheShadersOfTheStart()
	{
		using var stage = new ToolStage("SkyrimSE.exe");
		using var f = new FakeMo2();
		foreach (var (mod, dll) in new[] { ("DevBench", "devbench.dll"), ("Open Shaders", "OpenShaders.dll") }) {
			f.Mod(mod);
			Directory.CreateDirectory(Path.Combine(f.Mods, mod, "SKSE", "Plugins"));
			File.WriteAllText(Path.Combine(f.Mods, mod, "SKSE", "Plugins", dll), "");
		}
		var list = Path.Combine(f.ProfileDir, "modlist.txt");
		File.WriteAllText(list, File.ReadAllText(list).Replace("+Output A", "+DevBench\r\n+Open Shaders\r\n+Output A", StringComparison.Ordinal));
		File.WriteAllText(Path.Combine(f.ProfileDir, "settings.ini"), "[General]\r\nLocalSaves=true\r\n");
		var saves = Path.Combine(f.ProfileDir, "saves");
		Directory.CreateDirectory(saves);
		File.WriteAllText(Path.Combine(saves, "Save 1.ess"), new JsonObject { ["place"] = "Riverwood", ["dyndolod"] = true }.ToJsonString());
		f.WriteSetup(("playsave", new JsonObject()));
		stage.Listed(f, "SkyrimSE", "");
		var (portFile, calls) = (Path.Combine(f.Root, "devbench", "runtime.json"), Path.Combine(f.Root, "calls.txt"));
		File.WriteAllLines(Path.Combine(stage.Folder, "devbench.txt"), [portFile, saves, calls]);
		foreach (var (act, compiled, words) in new[] {
			("play, shaders", true, "40 of 50 compiled at this start, the rest taken from its cache"),
			("play, shaders cached", false, "all 50 taken from its cache, none compiled"),
			("play, shaders never", false, "still compiling after 1 minutes"),
			("play, shaders, gone", false, "while its shaders compiled"),
			// (it says nothing of its shaders at all: watched for as long as the setting says)
			("play, no word", false, ""),
			// (a game DevBench never answers in)
			("nothing", false, "did not answer within 1 minutes"),
			// (a compile that begins once the save loads, and a load that never ends; the last of them: what it leaves in the cache reads as a compile for two minutes)
			("play, compiles under the load", false, "still compiling after 1 minutes"),
		}) {
			GamePlan(stage, f, act);
			File.WriteAllText(calls, "");
			Files.TryDelete(portFile);
			var ctx = StepContext(f, "playsave", new DevBench("http://127.0.0.1:1/api/tool/", portFile));
			(ctx.Control.ReadyProbe, ctx.Control.Launch) = stage.Hand(f);
			// (this run made its shader cache already: a compile is one too many)
			ctx.Journal.Steps.Add(new StepRecord { Key = "shaders", State = StepState.Done });
			var (got, why) = (false, "");
			using (ctx.Log) {
				try {
					var settings = new JsonObject { ["compile_max_min"] = 1 };
					if (act is "play, no word" or "play, compiles under the load") {
						settings["compile_watch_s"] = 5;
					}
					if (act is "nothing" or "play, compiles under the load") {
						// (two for the load: the compile is first seen a minute into it, and has its own minute from there)
						settings["start_min"] = act == "nothing" ? 1 : 2;
					}
					got = InGame.StartAndLoad(ctx, "playsave", new StepSettings(settings), "Save 1");
				} catch (StepFailedException e) {
					why = e.Message;
				} finally {
					stage.EndAll();
					InGame.CloseGame(ctx);
				}
			}
			var log = LastStepLog(f);
			var fails = act is "play, shaders never" or "play, shaders, gone" or "play, compiles under the load" or "nothing";
			Check((why + log).Contains(words, StringComparison.Ordinal), $"{act}: {why}\n{log}");
			Equal(fails, why != "", act + ": " + why);
			Equal(act == "play, compiles under the load", log.Contains("shaders still compiling under the load - waiting for them", StringComparison.Ordinal), act + ", waited for before it is given up: " + log);
			Equal(compiled, got, act + ", compiled");
			Equal(fails && act != "play, compiles under the load" ? "" : "load Save 1", File.ReadAllLines(calls).FirstOrDefault() ?? "", act + ", loaded once they are ready");
			Equal(compiled, ctx.Journal.Notes.Any(n => n.Contains("although this run's shader step had made the cache ready", StringComparison.Ordinal)), act + ", said in the run's notes");
			Check(GameLetGo(), act + ": the game is closed");
		}
	}

	// A whole run with the game in it, by the engine itself: the clean save before the outputs go off and after, a tool, the final save. And one whose game
	// goes down in the middle: the profile as it was, the run said as what it is, and run again from there it ends well
	static void T_AWholeRunWithTheGameInIt()
	{
		var was = InGame.PlacePoll;
		InGame.PlacePoll = TimeSpan.FromMilliseconds(150);
		// (the engine asks DevBench where a real one says it is: what stands there is put back)
		var portFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "devbench", "se", "runtime.json");
		var theirs = File.Exists(portFile) ? File.ReadAllBytes(portFile) : null;
		using var stage = new ToolStage("SkyrimSE.exe");
		using var f = new FakeMo2();
		try {
			foreach (var (mod, dll) in new[] { ("DevBench", "devbench.dll"), ("DynDOLOD DLL", "DynDOLOD.dll") }) {
				f.Mod(mod);
				Directory.CreateDirectory(Path.Combine(f.Mods, mod, "SKSE", "Plugins"));
				File.WriteAllText(Path.Combine(f.Mods, mod, "SKSE", "Plugins", dll), "");
			}
			var list = Path.Combine(f.ProfileDir, "modlist.txt");
			File.WriteAllText(list, File.ReadAllText(list).Replace("+Output A", "+DevBench\r\n+DynDOLOD DLL\r\n+Output A", StringComparison.Ordinal));
			File.WriteAllText(Path.Combine(f.ProfileDir, "settings.ini"), "[General]\r\nLocalSaves=true\r\n");
			var saves = Path.Combine(f.ProfileDir, "saves");
			Directory.CreateDirectory(saves);
			File.WriteAllText(Path.Combine(saves, "Save 2 - Whiterun.ess"), new JsonObject { ["place"] = "Whiterun", ["dyndolod"] = true, ["follower"] = "Whiterun" }.ToJsonString());
			File.SetLastWriteTimeUtc(Path.Combine(saves, "Save 2 - Whiterun.ess"), DateTime.UtcNow.AddDays(-1));
			File.WriteAllText(Path.Combine(f.Game, "skse64_loader.exe"), "");
			JsonObject Waits() => new() { ["launch_executable"] = "SkyrimSE", ["wait_s"] = 1, ["dyndolod_wait_s"] = 1, ["settle_s"] = 1 };
			f.WriteSetup(("cleansave", Waits()), ("texgen", new JsonObject { ["output_mod"] = "Output A" }), ("playsave", Waits()));
			stage.Listed(f, "SkyrimSE", "");
			var calls = Path.Combine(f.Root, "calls.txt");
			File.WriteAllLines(Path.Combine(stage.Folder, "devbench.txt"), [portFile, saves, calls]);
			var seen = new List<string>();
			void Steps() => StepRegistry.Replace(new FakeStep("texgen", (ctx, s) => {
				seen.Add($"Output A {ctx.Profile.States()["Output A"]}, clean save {File.Exists(Path.Combine(saves, InGame.SaveClean + ".ess"))}, final save {File.Exists(Path.Combine(saves, InGame.SaveReady + ".ess"))}");
				WriteOutput(ctx, "texgen", "Output A", "OutA.esp");
			}));
			Steps();
			var before = File.ReadAllText(list);
			RunOutcome Go(string? a_from = null)
			{
				File.WriteAllText(calls, "");
				Mo2Control.StandIn = stage.Hand(f);
				try {
					return Runner.Run(new RunRequest(f.SetupFile, f.Data, From: a_from));
				} finally {
					Mo2Control.StandIn = null;
					stage.EndAll();
				}
			}
			JsonObject World(string a_save) => (JsonObject)JsonNode.Parse(File.ReadAllText(Path.Combine(saves, a_save + ".ess")))!;

			GamePlan(stage, f, "play", "play", "play");
			var done = Go();
			var log = done.Folder == null ? "" : File.ReadAllText(Path.Combine(done.Folder, "log.txt"));
			Check(done.State == RunState.Finished, $"{done.Verdict}\ncalls:\n{File.ReadAllText(calls)}\n{log}");
			Equal("Output A -, clean save True, final save False", string.Join(" / ", seen), "the tool ran between the two, its old output off");
			var end = World(InGame.SaveReady);
			Check(end["place"]!.ToString() == "Whiterun" && end["dyndolod"]!.GetValue<bool>() && end["marker"] == null, "the final save: " + end.ToJsonString());
			Equal(before, File.ReadAllText(list), "the mod list as it was");
			Check(File.Exists(Path.Combine(f.Mods, "Output A", "new.txt")), "with the new output in it");
			var j = Journal.Load(done.Folder!);
			Check(j.Steps.All(s => s.State == StepState.Done) && j.Steps.Count == 3, "every step done: " + string.Join(", ", j.Steps.Select(s => $"{s.Key} {s.State}")));

			// the game goes down as the clean save itself is loaded (the outputs are off by then)
			seen.Clear();
			foreach (var made in Directory.GetFiles(saves, Brand.Name + "*")) {
				File.Delete(made);
			}
			GamePlan(stage, f, "play", "play, gone at the save");
			var cut = Go();
			Check(cut.State == RunState.Failed && cut.Verdict.Contains("Clean save", StringComparison.Ordinal) && cut.Verdict.Contains("while it was saving", StringComparison.Ordinal), "said: " + cut.Verdict);
			Equal(before, File.ReadAllText(list), "the mod list as it was, after that too");
			Check(seen.Count == 0 && !File.Exists(Path.Combine(saves, InGame.SaveClean + ".ess")), "no tool ran on, and there is no clean save");
			Check(RunnerErrors.Find(cut.Verdict) != null, "with what to do: " + cut.Verdict);
			GamePlan(stage, f, "play", "play", "play");
			var again = Go("cleansave");
			Check(again.State == RunState.Finished && World(InGame.SaveReady)["place"]!.ToString() == "Whiterun", "run again from there: " + again.Verdict);
		} finally {
			InGame.PlacePoll = was;
			if (theirs != null) {
				File.WriteAllBytes(portFile, theirs);
			} else {
				Files.TryDelete(portFile);
			}
		}
	}

	// what the player does when the run waits for them
	sealed class Player(Action<string, string> a_do) : IGuide
	{
		public void Ask(string a_step, string a_text, CancellationToken a_ct) => a_do(a_step, a_text);
	}

	// The same run where the player does the part in the game (no DevBench in the profile): each time told what to do, their new save taken from there on.
	// Done pressed with no save made ends the step with that, and nothing of the player's is touched
	static void T_AWholeRunGuidedByHand()
	{
		using var stage = new ToolStage("SkyrimSE.exe");
		using var f = new FakeMo2();
		File.WriteAllText(Path.Combine(f.ProfileDir, "settings.ini"), "[General]\r\nLocalSaves=true\r\n");
		var saves = Path.Combine(f.ProfileDir, "saves");
		Directory.CreateDirectory(saves);
		File.WriteAllText(Path.Combine(saves, "Save 1.ess"), "the player's");
		File.SetLastWriteTimeUtc(Path.Combine(saves, "Save 1.ess"), DateTime.UtcNow.AddDays(-1));
		File.WriteAllText(Path.Combine(f.Game, "skse64_loader.exe"), "");
		JsonObject Step() => new() { ["launch_executable"] = "SkyrimSE" };
		f.WriteSetup(("cleansave", Step()), ("texgen", new JsonObject { ["output_mod"] = "Output A" }), ("playsave", Step()));
		stage.Listed(f, "SkyrimSE", "");
		StepRegistry.Replace(new FakeStep("texgen", (ctx, s) => WriteOutput(ctx, "texgen", "Output A", "OutA.esp")));
		var list = Path.Combine(f.ProfileDir, "modlist.txt");
		var before = File.ReadAllText(list);
		var told = new List<string>();
		RunOutcome Go(int a_savesMade)
		{
			told.Clear();
			GamePlan(stage, f, "nothing", "nothing", "nothing");
			Mo2Control.StandIn = stage.Hand(f);
			try {
				return Runner.Run(new RunRequest(f.SetupFile, f.Data), _ => new Player((step, text) => {
					told.Add($"{step}: {text}");
					for (var i = 0; i < 100 && Procs.Pids("SkyrimSE.exe").Count == 0; ++i) {
						Thread.Sleep(100);
					}
					Check(Procs.Pids("SkyrimSE.exe").Count == 1, "the game is up as the player is asked");
					if (told.Count <= a_savesMade) {
						Thread.Sleep(1100);
						File.WriteAllText(Path.Combine(saves, $"By hand {told.Count}.ess"), step);
					}
					EndFrom("SkyrimSE.exe", stage.Folder);
				}));
			} finally {
				Mo2Control.StandIn = null;
				stage.EndAll();
			}
		}
		var done = Go(3);
		var log = File.ReadAllText(Path.Combine(done.Folder!, "log.txt"));
		Check(done.State == RunState.Finished, done.Verdict + "\n" + log);
		Check(told.Count == 3 && told[0].Contains("coc QASmoke", StringComparison.Ordinal) && told[1].Contains("\"By hand 1\"", StringComparison.Ordinal) && told[2].Contains("\"By hand 2\"", StringComparison.Ordinal) &&
			told.All(t => t.EndsWith("\n" + Asks.QuitAndDone, StringComparison.Ordinal)), "each time what to do, from the save made before: " + string.Join("\n", told));
		Equal(before, File.ReadAllText(list), "the mod list as it was");
		Equal("the player's", File.ReadAllText(Path.Combine(saves, "Save 1.ess")), "their own save as it was");
		// Done, and no save
		foreach (var made in Directory.GetFiles(saves, "By hand*")) {
			File.Delete(made);
		}
		var none = Go(1);
		Check(none.State == RunState.Failed && none.Verdict.Contains("no new save was made", StringComparison.Ordinal) && RunnerErrors.Find(none.Verdict) != null, "told: " + none.Verdict);
		Equal(before, File.ReadAllText(list), "and the mod list as it was");
	}

	// "Set it up" with Mod Organizer open and its companion in it: Mod Organizer itself switches the mod the tool needs, and back, and is never closed. A
	// tick of the player's it holds and has not written yet stays theirs; a companion that does not switch leaves the plain way
	static void T_AToolIsSetUpWithModOrganizerOpen()
	{
		var was = (Mo2Control.LeftoverGrace, Mo2Control.ComingUp, Mo2Control.PlayerQuiet);
		(Mo2Control.LeftoverGrace, Mo2Control.ComingUp, Mo2Control.PlayerQuiet) = (TimeSpan.FromSeconds(1), TimeSpan.Zero, TimeSpan.Zero);
		using var stage = new ToolStage("Set Me Up.exe") { Stays = true };
		using var f = new FakeMo2();
		using var over = new CancellationTokenSource();
		var asked = new System.Collections.Concurrent.ConcurrentQueue<string>();
		var (switches, held) = (true, false);
		Task? companion = null;
		try {
			f.Mod("Terrain LOD");
			File.WriteAllText(Path.Combine(f.Mods, "Terrain LOD", "a.dds"), "terrain");
			var list = Path.Combine(f.ProfileDir, "modlist.txt");
			File.WriteAllText(list, File.ReadAllText(list).Replace("+Output A", "-Terrain LOD\r\n+Output A", StringComparison.Ordinal));
			var before = File.ReadAllText(list);
			f.WriteSetup(("xlodgen", new JsonObject { ["output_mod"] = "Terrain LOD" }), ("texgen", new JsonObject { ["executable"] = "TexGen", ["output_mod"] = "Output A" }));
			stage.Listed(f, "TexGen", "");
			var setup = Setup.Load(f.SetupFile);
			setup.Root["keepMo2Open"] = true;
			setup.Save();
			var mo2 = Mo2Instance.Load(f.Exe, f.Instance);
			Mo2MenuEntry.Add(mo2, @"D:\Tools\Tool Runner.exe");
			var folder = Companion.Folder(mo2);
			Directory.CreateDirectory(folder);
			companion = Task.Run(() => {
				while (!over.IsCancellationRequested) {
					foreach (var ask in Directory.GetFiles(folder, "ask *.txt")) {
						var what = File.ReadAllLines(ask)[0];
						asked.Enqueue(what);
						File.Delete(ask);
						var answer = "ok";
						if (what.StartsWith("set ", StringComparison.Ordinal) && switches) {
							var (to, mod) = (what[4], what[6..]);
							answer = $"set {to} was {(held || File.ReadAllText(list).Contains("+" + mod, StringComparison.Ordinal) ? 1 : 0)}";
							// (its own writer, a moment later)
							_ = Task.Delay(300).ContinueWith(_ => File.WriteAllText(list, File.ReadAllText(list).Replace((to == '1' ? "-" : "+") + mod, (to == '1' ? "+" : "-") + mod, StringComparison.Ordinal)), TaskScheduler.Default);
						}
						File.WriteAllText(Path.Combine(folder, "done " + Path.GetFileName(ask)[4..]), answer);
					}
					Thread.Sleep(20);
				}
			});
			var said = new List<string>();
			ToolSettings.Learned? SetUp(string a_save)
			{
				File.WriteAllLines(Path.Combine(stage.Folder, "saves.txt"), [list, a_save]);
				said.Clear();
				asked.Clear();
				var hand = stage.Hand(f);
				Mo2Control.StandIn = hand;
				if (!stage.Open) {
					hand.Launch("", "");
				}
				try {
					return ToolSettings.Learn(Setup.Load(f.SetupFile), "texgen", RunLog.Listening((t, _) => said.Add(t)), default, m => said.Add("still on: " + m), () => said.Add("opened"));
				} finally {
					Mo2Control.StandIn = null;
				}
			}
			string All() => string.Join(" | ", said) + " // " + string.Join(" | ", asked);
			string Seen() => File.ReadAllText(Path.Combine(f.ProfileDir, "seen by the tool.txt"));

			var kept = SetUp(@"Settings\mine.ini|quality=high");
			Check(kept?.Files.Count == 1 && asked.SequenceEqual(["ping", "set 1 Terrain LOD", "set 0 Terrain LOD"]), "switched on and off by Mod Organizer: " + All());
			Check(Seen().Contains("+Terrain LOD", StringComparison.Ordinal) && File.ReadAllText(list) == before && stage.Open, "on while the tool was open, off after it, and Mod Organizer never closed: " + All());

			held = true;
			SetUp(@"Settings\mine.ini|quality=low");
			Check(asked.SequenceEqual(["ping", "set 1 Terrain LOD"]) && said.Any(l => l.Contains("was switched on in Mod Organizer already", StringComparison.Ordinal)) && File.ReadAllText(list).Contains("+Terrain LOD", StringComparison.Ordinal),
				"the player's own tick stays: " + All());

			(held, switches) = (false, false);
			File.WriteAllText(list, before);
			var plain = SetUp(@"Settings\mine.ini|quality=none");
			Check(plain != null && Seen().Contains("+Terrain LOD", StringComparison.Ordinal) && File.ReadAllText(list) == before && said.Any(l => l.Contains("did not switch \"Terrain LOD\"", StringComparison.Ordinal)), "without it, Mod Organizer closes for the switch: " + All());
		} finally {
			over.Cancel();
			companion?.Wait();
			stage.EndAll();
			(Mo2Control.LeftoverGrace, Mo2Control.ComingUp, Mo2Control.PlayerQuiet) = was;
		}
	}
}
