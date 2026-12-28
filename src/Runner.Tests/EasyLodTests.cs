// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
using System.Diagnostics;
using System.IO;
using System.Text.Json.Nodes;
using ToolRunner;
using ToolRunner.Steps;

namespace ToolRunner.Tests;

// EasyLod (lodlite): the step that starts its program, and its Mod Organizer plugin, which looks at the LOD before every start of the
// game. The stand-in program does what the real one was read and seen to do (0.7.2-alpha)
public static partial class Program
{
	// lodlite_cli.exe world ...: it takes only an empty folder or one of its own, goes on from the build that is there, and says how it went
	static int FakeEasyLod(string[] a_args)
	{
		string After(string a_name, string a_else = "") => Array.IndexOf(a_args, a_name) is >= 0 and var i ? a_args[i + 1] : a_else;
		var outDir = After("--out");
		if (!Files.IsUnder(outDir, Environment.GetEnvironmentVariable("ToolRunnerBig") ?? Path.Combine(Path.GetTempPath(), "Tool Runner tests"))) {
			Console.WriteLine("not one of the tests' own folders: " + outDir);
			return 3;
		}
		var own = Path.Combine(outDir, "lodlite");
		if (!Directory.Exists(own) && Directory.EnumerateFileSystemEntries(outDir).Any(e => Path.GetFileName(e) != "meta.ini")) {
			Console.Error.WriteLine($"error: --out {outDir} holds other files and no lodlite output; use an empty or lodlite folder");
			return 2;
		}
		Directory.CreateDirectory(own);
		File.AppendAllText(Path.Combine(own, "output"), "");
		File.WriteAllText(Path.Combine(own, "told.txt"), string.Join("|", a_args));
		// (how the mod list stood while it ran)
		File.Copy(Path.Combine(After("--profile-dir"), "modlist.txt"), Path.Combine(own, "seen.txt"), true);
		if (After("--sleep") is { Length: > 0 } ms) {
			File.WriteAllText(Path.Combine(outDir, "half made.bto"), "half");
			Thread.Sleep(int.Parse(ms, System.Globalization.CultureInfo.InvariantCulture));
		}
		if (After("--says") is { Length: > 0 } how) {
			// (as the real one says what it met: most of it in UTF-8, a path Windows' own functions gave it in the PC's code page)
			using var err = Console.OpenStandardError();
			var said = "error: cannot open D:\\Mödding\\Broken.bsa";
			err.Write([.. how == "utf8" ? System.Text.Encoding.UTF8.GetBytes(said) : System.Text.Encoding.Latin1.GetBytes(said), (byte)'\n']);
			return 2;
		}
		if (After("--fail") is { Length: > 0 } why) {
			File.WriteAllText(Path.Combine(outDir, "half made.bto"), "half");
			Console.Error.WriteLine("error: " + why);
			return 2;
		}
		if (a_args.Contains("--no-worlds")) {
			Console.WriteLine("0 worlds, 0 not found; 0.1 s");
			return 0;
		}
		var built = 0;
		foreach (var world in new[] { "Tamriel", "Sovngarde" }) {
			var chunk = Path.Combine(outDir, "meshes", "terrain", world, world + ".4.0.0.bto");
			if (File.Exists(chunk)) {
				Console.WriteLine($"{world}: up to date, same inputs as the last build (--force 1 builds anyway); 0.0 s");
				continue;
			}
			Console.WriteLine($"--- {world} (no completed build record)");
			Directory.CreateDirectory(Path.GetDirectoryName(chunk)!);
			File.WriteAllText(chunk, "built");
			++built;
		}
		if (built > 0) {
			Console.WriteLine("PBR albedo LOD copies: 3 written, 0 unchanged, 2 failed (0.1 s), e.g. textures\\a.dds");
			Console.WriteLine("tree impostors: 4 baked (0.1 s), 0 from cache, 0 removed by a mod (empty model), 1 failed");
		}
		if (!a_args.Contains("--no-end")) {
			Console.WriteLine("2 worlds, 0 not found; 0.2 s");
		}
		return 0;
	}

	// A small worldspace with land and nothing else, and its LOD settings: enough for the real EasyLod to build terrain LOD from.
	// a_height raises the land, so there is something to build again; a_half: how many cells it reaches to each side (4, or a
	// multiple of 8 for one that takes longer to build)
	static void TinyWorld(string a_dir, float a_height, int a_half = 4)
	{
		static byte[] Join(params byte[][] a_parts) => [.. a_parts.SelectMany(p => p)];
		static byte[] Tag(string a_t) => System.Text.Encoding.ASCII.GetBytes(a_t);
		static byte[] Field(string a_t, params byte[][] a_b) => Join(a_b) is var b ? Join(Tag(a_t), BitConverter.GetBytes((ushort)b.Length), b) : [];
		static byte[] Record(string a_t, uint a_id, uint a_flags, params byte[][] a_b) => Join(a_b) is var b
			? Join(Tag(a_t), BitConverter.GetBytes(b.Length), BitConverter.GetBytes(a_flags), BitConverter.GetBytes(a_id), BitConverter.GetBytes(0), BitConverter.GetBytes((ushort)44), BitConverter.GetBytes((ushort)0), b) : [];
		static byte[] Group(byte[] a_label, int a_type, params byte[][] a_b) => Join(a_b) is var b
			? Join(Tag("GRUP"), BitConverter.GetBytes(24 + b.Length), a_label, BitConverter.GetBytes(a_type), BitConverter.GetBytes(0), BitConverter.GetBytes(0), b) : [];
		static byte[] Place(int a_y, int a_x) => Join(BitConverter.GetBytes((short)a_y), BitConverter.GetBytes((short)a_x));
		const uint world = 0x800;
		var next = world + 1;
		byte[] Cell(int a_x, int a_y)
		{
			var (cell, land) = (next++, next++);
			var heights = new byte[33 * 33 + 3];
			for (var row = 0; row < 33; ++row) {
				var before = 0;
				for (var at = 0; at < 33; ++at) {
					var h = (int)(6 * Math.Sin((a_x * 32 + at) / 9.0) * Math.Cos((a_y * 32 + row) / 11.0));
					heights[row * 33 + at] = unchecked((byte)(sbyte)(at == 0 ? 0 : h - before));
					before = h;
				}
			}
			return Join(Record("CELL", cell, 0, Field("DATA", BitConverter.GetBytes((ushort)2)), Field("XCLC", BitConverter.GetBytes(a_x), BitConverter.GetBytes(a_y), BitConverter.GetBytes(0))),
				Group(BitConverter.GetBytes(cell), 6, Group(BitConverter.GetBytes(cell), 9,
					Record("LAND", land, 0, Field("DATA", BitConverter.GetBytes(1)), Field("VHGT", BitConverter.GetBytes(a_height), heights)))));
		}
		var blocks = new List<byte[]>();
		// (blocks of 32 x 32 cells, each of sub-blocks of 8 x 8)
		var all = Enumerable.Range(-a_half, 2 * a_half).SelectMany(y => Enumerable.Range(-a_half, 2 * a_half).Select(x => (X: x, Y: y))).ToList();
		foreach (var block in all.GroupBy(c => (Y: c.Y >> 5, X: c.X >> 5)).OrderBy(b => b.Key)) {
			blocks.Add(Group(Place(block.Key.Y, block.Key.X), 4, [.. block.GroupBy(c => (Y: c.Y >> 3, X: c.X >> 3)).OrderBy(s => s.Key)
				.Select(s => Group(Place(s.Key.Y, s.Key.X), 5, [.. s.Select(c => Cell(c.X, c.Y))]))]));
		}
		var body = Group(Tag("WRLD"), 0, Record("WRLD", world, 0, Field("EDID", Tag("TinyWorld\0")), Field("DATA", [0]), Field("DNAM", BitConverter.GetBytes(-2048f), BitConverter.GetBytes(-14000f))),
			Group(BitConverter.GetBytes(world), 1, [.. blocks]));
		Directory.CreateDirectory(Path.Combine(a_dir, "lodsettings"));
		File.WriteAllBytes(Path.Combine(a_dir, "TinyWorld.esm"),
			Join(Record("TES4", 0, 1, Field("HEDR", BitConverter.GetBytes(1.7f), BitConverter.GetBytes(200), BitConverter.GetBytes(0x900)), Field("CNAM", Tag("tests\0"))), body));
		File.WriteAllBytes(Path.Combine(a_dir, "lodsettings", "TinyWorld.lod"), Join(Place(-a_half, -a_half), BitConverter.GetBytes(2 * a_half), BitConverter.GetBytes(4), BitConverter.GetBytes(32)));
	}

	const string EasyLodPlugin = "def version(self):\n    return mobase.VersionInfo(0, 7, 2, mobase.ReleaseType.ALPHA)\n";

	// EasyLod in the made-up Mod Organizer: its plugin's folder with the stand-in program (its own files beside it), as the player unpacks it
	static string AddEasyLod(FakeMo2 a_f, string a_ini = "")
	{
		var folder = Directory.CreateDirectory(Path.Combine(a_f.Instance, "plugins", "lodlite")).FullName;
		File.WriteAllText(Path.Combine(folder, "__init__.py"), EasyLodPlugin);
		var program = Path.Combine(folder, "lodlite_cli.exe");
		File.WriteAllText(program, "");
		File.AppendAllText(Path.Combine(a_f.Instance, "ModOrganizer.ini"), a_ini);
		return program;
	}

	static void T_EasyLodGoesOnFromItsLastBuild()
	{
		using var f = new FakeMo2();
		AddEasyLod(f, "[Plugins]\r\nlodlite\\terrain_vertex_colors=false\r\n");
		var standIn = Path.Combine(AppContext.BaseDirectory, Path.GetFileNameWithoutExtension(typeof(Program).Assembly.Location) + ".exe");
		var mod = EasyLod.UsualOutput;
		var outDir = Path.Combine(f.Mods, mod);
		f.Mod(mod);
		File.WriteAllText(Path.Combine(f.ProfileDir, "settings.ini"), "[General]\r\nLocalSettings=true\r\n");
		f.Mod("Off Mod");
		File.WriteAllText(Path.Combine(f.ProfileDir, "modlist.txt"), f.Text("modlist.txt").Replace("-Other_separator", "-Off Mod\r\n-Other_separator", StringComparison.Ordinal));
		JsonObject Settings(params string[] a_extra) => new() { ["exe"] = standIn, ["output_mod"] = mod, ["min_files"] = 3, ["replaces"] = new JsonArray("Replaced"), ["enable_during"] = new JsonArray("Off Mod"), ["disable_during"] = new JsonArray("Base Mod"),
			["extra_args"] = new JsonArray([.. a_extra.Select(a => (JsonNode)JsonValue.Create(a)!)]) };
		f.WriteSetup(("easylod", Settings()));
		RunContext Ran(params string[] a_extra)
		{
			var ctx = StepContext(f, "easylod");
			try {
				new EasyLodStep().Run(ctx, new StepSettings(Settings(a_extra)));
			} finally {
				ctx.Log.Dispose();
				ctx.Control.ReleaseOwned();
			}
			return ctx;
		}
		string Chunk(string a_in, string a_world) => Path.Combine(a_in, "meshes", "terrain", a_world, a_world + ".4.0.0.bto");

		var listed = File.ReadAllBytes(Path.Combine(f.ProfileDir, "modlist.txt"));
		var first = Ran();
		Check(listed.SequenceEqual(File.ReadAllBytes(Path.Combine(f.ProfileDir, "modlist.txt"))), "the mod list is as it was, to the letter");
		var seen = File.ReadAllLines(Path.Combine(outDir, "lodlite", "seen.txt"));
		Check(seen.Contains("+Off Mod") && seen.Contains("-Base Mod") && !seen.Contains("+Base Mod"), "while it ran, the mods the step names stood on and off: " + string.Join(" | ", seen));
		Equal(string.Join("|", "world", "--instance", f.Instance, "--profile", "Test", "--out", outDir, "--world", "all", "--mods", f.Mods, "--overwrite", f.Overwrite, "--profile-dir", f.ProfileDir,
			"--game", f.Game, "--data", Path.Combine(f.Game, "Data"), "--skyrim-ini", Path.Combine(f.ProfileDir, "Skyrim.ini"), "--terrain-vertex-colors", "0"),
			File.ReadAllText(Path.Combine(outDir, "lodlite", "told.txt")), "told what its own plugin tells it, the plugin's setting too");
		Check(first.PendingEnable.Contains(mod), "its output goes on");
		Check(first.Journal.Notes.Any(n => n.Contains("2 of 2 world(s) built", StringComparison.Ordinal)), "how much it built is said: " + string.Join(" | ", first.Journal.Notes));
		var log = File.ReadAllText(Path.Combine(first.Journal.Folder, "log.txt"));
		Check(log.Contains("could not make 3 texture(s) or tree picture(s)", StringComparison.Ordinal), "what it could not make is no silent success: " + log);

		// one world's file gone: that world alone is built again, the other's file is the very one from before
		var at = DateTime.UtcNow.AddHours(-3);
		File.SetLastWriteTimeUtc(Chunk(outDir, "Tamriel"), at);
		File.Delete(Chunk(outDir, "Sovngarde"));
		var second = Ran();
		Check(second.Journal.Notes.Any(n => n.Contains("1 of 2 world(s) built", StringComparison.Ordinal)), "only what changed: " + string.Join(" | ", second.Journal.Notes));
		Check(Math.Abs((File.GetLastWriteTimeUtc(Chunk(outDir, "Tamriel")) - at).TotalSeconds) < 3, "the rest is as it was, its time too");
		var kept = second.Journal.Parked.Single();
		Check(File.Exists(Chunk(kept.To, "Tamriel")) && !File.Exists(Chunk(kept.To, "Sovngarde")), "and the old output is whole in the backup, as it was before the step");
		var third = Ran();
		Check(third.Journal.Notes.Any(n => n.Contains("nothing had changed", StringComparison.Ordinal)), "nothing to build is no failure: " + string.Join(" | ", third.Journal.Notes));

		// an output that is not its own is never handed to it: it would refuse the folder
		Directory.Delete(outDir, true);
		f.Mod(mod);
		File.WriteAllText(Path.Combine(outDir, "someone's.nif"), "x");
		var clean = Ran();
		Check(File.Exists(Chunk(outDir, "Tamriel")) && !File.Exists(Path.Combine(outDir, "someone's.nif")) && File.Exists(Path.Combine(clean.Journal.Parked.Single().To, "someone's.nif")), "it starts in an empty mod, the old files in the backup");
	}

	// a whole run of the step alone, whatever goes wrong in it: the old output is back file for file, and an undo brings it back too
	static void T_EasyLodsOldOutputComesBackWhole()
	{
		using var f = new FakeMo2();
		AddEasyLod(f);
		var standIn = Path.Combine(AppContext.BaseDirectory, Path.GetFileNameWithoutExtension(typeof(Program).Assembly.Location) + ".exe");
		var mod = EasyLod.UsualOutput;
		var outDir = Path.Combine(f.Mods, mod);
		void Settings(params string[] a_extra) => f.WriteSetup(("easylod", new JsonObject { ["exe"] = standIn, ["output_mod"] = mod, ["min_files"] = 3,
			["extra_args"] = new JsonArray([.. a_extra.Select(a => (JsonNode)JsonValue.Create(a)!)]) }));
		RunOutcome Go(params string[] a_extra)
		{
			Settings(a_extra);
			return Runner.Run(new RunRequest(f.SetupFile, f.Data));
		}
		SortedDictionary<string, string> Whole() => new(new DirectoryInfo(outDir).EnumerateFiles("*", SearchOption.AllDirectories)
			.ToDictionary(x => Path.GetRelativePath(outDir, x.FullName), x => $"{File.ReadAllText(x.FullName)} {x.LastWriteTimeUtc:O} {x.IsReadOnly}"), StringComparer.Ordinal);
		void Same(SortedDictionary<string, string> a_was, string a_when)
		{
			var now = Whole();
			var off = a_was.Keys.Union(now.Keys).Where(k => a_was.GetValueOrDefault(k) != now.GetValueOrDefault(k)).Take(5).Select(k => $"{k}: {a_was.GetValueOrDefault(k)} -> {now.GetValueOrDefault(k)}");
			Equal("", string.Join("; ", off), a_when);
		}
		var first = Go();
		Check(first.State == RunState.Finished && ProfileOf(f).IsOn(mod), "a run into a mod that was not there: " + first.Verdict);

		// what a player's folder can hold: read-only files (its own marker among them), an empty file, a deep and a long name
		File.SetAttributes(Path.Combine(outDir, "lodlite", "output"), FileAttributes.ReadOnly);
		var deep = Path.Combine([outDir, "textures", .. Enumerable.Repeat("a folder with a long name of its own", 7)]);
		Directory.CreateDirectory(deep);
		File.WriteAllText(Path.Combine(deep, "Größe – ж.dds"), "far down");
		File.WriteAllText(Path.Combine(outDir, "empty.bin"), "");
		for (var n = 0; n < 600; ++n) {
			File.WriteAllText(Path.Combine(Directory.CreateDirectory(Path.Combine(outDir, "textures", "terrain", (n / 50).ToString(System.Globalization.CultureInfo.InvariantCulture))).FullName, n + ".dds"), "tile " + n);
		}
		var was = Whole();
		Check(deep.Length > 260, "(a path longer than Windows' old limit)");

		var failed = Go("--fail", "cannot read archive Broken.bsa");
		Check(failed.State == RunState.Failed && failed.Verdict.Contains("Broken.bsa", StringComparison.Ordinal), "it failed: " + failed.Verdict);
		Same(was, "after a failure");
		Check(ProfileOf(f).IsOn(mod), "and on as before");

		// a Stop while the old output is copied, and one while the program works
		foreach (var (when, extra) in new[] { ("copied", Array.Empty<string>()), ("built on", ["--sleep", "20000"]) }) {
			using var over = new CancellationTokenSource();
			var stopper = Task.Run(() => {
				var before = Directory.Exists(Runner.RunsDir(f.Data)) ? Directory.GetDirectories(Runner.RunsDir(f.Data)).Length : 0;
				while (!over.IsCancellationRequested) {
					if (Directory.GetDirectories(Runner.RunsDir(f.Data)) is var runs && runs.Length > before && Directory.Exists(outDir) &&
					    (when == "copied" ? Directory.Exists(Path.Combine(outDir, "textures")) : File.Exists(Path.Combine(outDir, "half made.bto")))) {
						Commands.Send(runs.Order(StringComparer.Ordinal).Last(), "stop");
						return;
					}
					Thread.Sleep(2);
				}
			});
			var stopped = Go(extra);
			over.Cancel();
			stopper.Wait();
			// (a small copy can be over, and the program with it, before the Stop is heard)
			Check(stopped.State == RunState.Stopped || when == "copied" && stopped.State == RunState.Finished, $"stopped while it is {when}: {stopped.State} {stopped.Verdict}");
			if (stopped.State == RunState.Stopped) {
				Same(was, "after a Stop while it is " + when);
			} else {
				Check(Runner.Undo(Journal.Load(stopped.Folder!)).State != RunState.Failed, "(undone)");
				Same(was, "after an undo");
			}
			Check(!Directory.GetDirectories(f.Mods).Any(d => Path.GetFileName(d).Contains("going back", StringComparison.Ordinal)), "no folder of the put-back's own left");
		}

		// a run that finishes over read-only files, then undone
		var again = Go();
		Check(again.State == RunState.Finished, "a read-only file in the old output stops nothing: " + again.Verdict);
		Check(File.Exists(Path.Combine(deep, "Größe – ж.dds")) && File.Exists(Path.Combine(outDir, "empty.bin")), "all of it is there to go on from");
		var undone = Runner.Undo(Journal.Load(again.Folder!));
		Check(undone.State != RunState.Failed, "undone: " + undone.Verdict);
		Same(was, "after an undo");

		// the mod's folder taken away by hand, its line still in the list
		foreach (var x in new DirectoryInfo(outDir).EnumerateFiles("*", SearchOption.AllDirectories)) {
			x.IsReadOnly = false;
		}
		Directory.Delete(outDir, true);
		var fresh = Go();
		Check(fresh.State == RunState.Finished && File.Exists(Path.Combine(outDir, "lodlite", "output")), "a mod whose folder is gone is built from nothing: " + fresh.Verdict);

		foreach (var how in new[] { "utf8", "own code page" }) {
			var said = Go("--says", how);
			Check(said.Verdict.Contains(@"D:\Mödding\Broken.bsa", StringComparison.Ordinal), $"what it says in {how} is read as it is meant: {said.Verdict}");
		}
	}

	static void T_EasyLodsFailuresAreSaid()
	{
		using var f = new FakeMo2();
		AddEasyLod(f);
		var standIn = Path.Combine(AppContext.BaseDirectory, Path.GetFileNameWithoutExtension(typeof(Program).Assembly.Location) + ".exe");
		f.Mod(EasyLod.UsualOutput);
		string Failed(string a_what, params string[] a_extra)
		{
			var o = new JsonObject { ["exe"] = standIn, ["output_mod"] = EasyLod.UsualOutput, ["min_files"] = 3, ["deadline_min"] = a_extra.Contains("--sleep") ? 1 : 30, ["extra_args"] = new JsonArray([.. a_extra.Select(a => (JsonNode)JsonValue.Create(a)!)]) };
			f.WriteSetup(("easylod", o));
			var ctx = StepContext(f, "easylod");
			try {
				var said = Thrown<StepFailedException>(() => new EasyLodStep().Run(ctx, new StepSettings(o)), a_what).Message;
				Check(!ctx.PendingEnable.Contains(EasyLod.UsualOutput), a_what + ": its output is not switched on");
				return said;
			} finally {
				ctx.Log.Dispose();
				ctx.Control.ReleaseOwned();
			}
		}
		var card = Failed("no graphics card", "--fail", "D3D11CreateDevice failed (0x887A0004)");
		Check(card.Contains("D3D11CreateDevice failed (0x887A0004)", StringComparison.Ordinal), "in its own words: " + card);
		Check(Explain.For("easylod", card)?.Todo.Contains("graphics card's driver", StringComparison.Ordinal) == true, "with what to do about it");
		Equal(RunnerErrors.ToolsOwnWords, Explain.For("easylod", Failed("another error", "--fail", "cannot read archive Broken.bsa"))?.Code, "any other error of its own");
		Equal("TR-450", Explain.For("easylod", Failed("no world", "--no-worlds"))?.Code, "it ends with 0 although it built nothing");
		Equal("TR-450", Explain.For("easylod", Failed("no last line", "--no-end"))?.Code, "an end without its last line");
		var began = Stopwatch.StartNew();
		var late = Failed("its time limit", "--sleep", "600000");
		Check(late.Contains("EasyLod passed its 1 minute limit", StringComparison.Ordinal) && InTime(began.Elapsed, TimeSpan.FromMinutes(3)), $"ended at the step's limit, after {began.Elapsed.TotalSeconds:0} s: {late}");
		Equal("TR-408", Explain.For("easylod", late)?.Code, "with what to do about it");
		Check(Explain.For("easylod", "EasyLod reported an error: --out X holds other files and no lodlite output; use an empty or lodlite folder")?.Todo.Contains("name a separate mod as the output mod", StringComparison.Ordinal) == true, "a mod that is not its own");
	}

	static void T_EasyLodIsHeldToWhatItsPluginDoes()
	{
		using var f = new FakeMo2();
		f.Mod("My LOD");
		List<Issue> Said(JsonObject a_settings, params string[] a_others)
		{
			var s = f.WriteSetup([("easylod", a_settings), .. a_others.Select(o => (o, new JsonObject()))]);
			var mo2 = Mo2Instance.Load(f.Exe, f.Instance);
			return [.. Preflight.Run(s, mo2, ["easylod", .. a_others]).Where(i => i.Text.Contains("EasyLod", StringComparison.Ordinal))];
		}
		string Codes(IEnumerable<Issue> a_issues) => string.Join(",", a_issues.Where(i => i.Blocking).Select(i => RunnerErrors.Find(i.Text)?.Code ?? i.Text));
		Equal("TR-338", Codes(Said(new JsonObject { ["exe"] = @"X:\gone\lodlite_cli.exe", ["output_mod"] = EasyLod.UsualOutput })), "a program that is not there");
		var program = AddEasyLod(f);
		JsonObject Into(string a_mod, params string[] a_extra) => new() { ["exe"] = program, ["output_mod"] = a_mod, ["extra_args"] = new JsonArray([.. a_extra.Select(a => (JsonNode)JsonValue.Create(a)!)]) };
		Equal("", Codes(Said(Into(EasyLod.UsualOutput))), "the mod its plugin uses");
		Equal("TR-339", Codes(Said(Into("My LOD"))), "another mod: its plugin would build all of it again in its own");
		Check(Said(Into(EasyLod.UsualOutput, "--trees", "0")).Any(i => !i.Blocking && i.Text.Contains("extra arguments", StringComparison.Ordinal)), "arguments the plugin does not give are told of");
		Check(Said(Into(EasyLod.UsualOutput)).Any(i => !i.Blocking && i.Text.Contains("lodlite.dll", StringComparison.Ordinal)), "so is its mod for the game, when it is not ticked");
		Directory.CreateDirectory(Path.Combine(f.Mods, "Base Mod", "SKSE", "Plugins"));
		File.WriteAllText(Path.Combine(f.Mods, "Base Mod", "SKSE", "Plugins", "lodlite.dll"), "");
		Equal(0, Said(Into(EasyLod.UsualOutput)).Count, "nothing to say once it is");
		Equal("TR-337,TR-337", Codes(Said(Into(EasyLod.UsualOutput), "dyndolod", "anvillod")), "never beside a tool that makes the same LOD");
		Check(Said(Into(EasyLod.UsualOutput), "xlodgen", "texgen") is var two && Codes(two) == "" && two.Any(i => i.Text.Contains("xLODGen and TexGen", StringComparison.Ordinal)), "a tool whose work it covers is told of");

		// a program that is no longer where the setup has it (Mod Organizer moved, its drive has another letter, a setup from another PC):
		// the one in this Mod Organizer's plugin is the same program
		foreach (var stale in new[] { @"X:\old place\plugins\lodlite\lodlite_cli.exe", "", null }) {
			var o = new JsonObject { ["output_mod"] = EasyLod.UsualOutput };
			if (stale != null) {
				o["exe"] = stale;
			}
			Equal("", Codes(Said(o)), "the plugin's own program stands in for " + (stale ?? "none"));
		}

		// the plugin's own settings, and the plugin switched off
		var ini = Path.Combine(f.Instance, "ModOrganizer.ini");
		var plain = File.ReadAllText(ini);
		File.WriteAllText(ini, plain + "[Plugins]\r\nlodlite\\output_mod=My LOD\r\n");
		Equal("", Codes(Said(Into("My LOD"))), "the mod named in its plugin's settings");
		Equal("TR-339", Codes(Said(Into(EasyLod.UsualOutput))), "and only that one");
		File.WriteAllText(ini, plain + "[PluginPersistance]\r\nlodlite\\enabled=false\r\n");
		Equal("", Codes(Said(Into("My LOD"))), "a plugin that is switched off builds nothing");
		File.WriteAllText(ini, plain);
		Equal("0.7.2", ToolInfo.Yours(Mo2Instance.Load(f.Exe, f.Instance), new StepSettings(Into(EasyLod.UsualOutput))).Version, "its version, as its plugin says it");
	}

	static void T_ANewSetupFindsEasyLod()
	{
		using var f = new FakeMo2();
		Check(SetupMaker.Make(f.Exe, f.Instance, "Test", "None", f.Data).Steps.All(s => s.Key != "easylod"), "not installed: no step");
		var program = AddEasyLod(f, "[Plugins]\r\nlodlite\\output_mod=Far LOD\r\n");
		var alone = SetupMaker.Make(f.Exe, f.Instance, "Test", "Alone", f.Data);
		var step = alone.Steps.Single(s => s.Key == "easylod");
		Check(step.On && Setup.Str(step.Settings, "exe") == program && Setup.Str(step.Settings, "output_mod") == "Far LOD", "the only LOD tool there: on, into its plugin's mod: " + step.Settings.ToJsonString());
		Check(alone.LodOutputs.Contains("Far LOD"), "and off with the LOD outputs while the tools before it work");
		var ini = Path.Combine(f.Instance, "ModOrganizer.ini");
		File.WriteAllText(ini, File.ReadAllText(ini).Replace("size=1\r\n", "size=2\r\n2\\title=DynDOLOD\r\n2\\binary=" + f.Game.Replace('\\', '/') + "/DynDOLODx64.exe\r\n", StringComparison.Ordinal));
		var both = SetupMaker.Make(f.Exe, f.Instance, "Test", "Both", f.Data);
		var (easy, dyn) = (both.Steps.Single(s => s.Key == "easylod"), both.Steps.Single(s => s.Key == "dyndolod"));
		Check(!easy.On && dyn.On, "beside DynDOLOD it waits to be picked");
		Equal("DynDOLOD Output - Test", string.Join(",", new StepSettings(easy.Settings).List("replaces")), "each keeps the other's output off");
		Equal("Far LOD", string.Join(",", new StepSettings(dyn.Settings).List("replaces")), "both ways");
		Equal(0, StepCatalog.OrderBreaks([.. both.Steps.Select(s => s.Key)]).Count, "in an order that breaks no rule");
	}

	// EasyLod's plugin holds the game's start back while it builds: that time is not the game's, and a game that never comes is still told
	static void T_AGameStartWaitsForEasyLod()
	{
		using var f = new FakeMo2();
		var (quiet, poll, most) = (Mo2Control.ReadyQuiet, Mo2Control.Poll, Mo2Control.EasyLodWait);
		try {
			(Mo2Control.ReadyQuiet, Mo2Control.Poll) = (TimeSpan.Zero, TimeSpan.FromMilliseconds(50));
			var clock = Stopwatch.StartNew();
			var (busyFor, comesAt, doing) = (TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(3.5), new List<string>());
			var c = new Mo2Control(Mo2Instance.Load(f.Exe, f.Instance), "Test", RunLog.Null) {
				RunningProbe = () => true, ReadyProbe = () => new(true, true, TimeSpan.FromSeconds(9), null), Launch = (_, _) => { clock.Restart(); return Environment.ProcessId; },
				EasyLodProbe = () => clock.Elapsed < busyFor, NowDoing = doing.Add,
			};
			Equal<int?>(4242, c.LaunchTool("x", () => clock.Elapsed > comesAt ? 4242 : 0, TimeSpan.FromSeconds(1.5), default), "the game came after EasyLod was done, long past its own limit");
			Equal(EasyLod.Busy + "|", string.Join("|", doing), "shown while it lasts, and no longer");
			doing.Clear();
			comesAt = TimeSpan.FromSeconds(1);
			Equal<int?>(4242, c.LaunchTool("x", () => clock.Elapsed > comesAt ? 4242 : 0, TimeSpan.FromSeconds(1.5), default), "a game that comes in the very look in which EasyLod ended");
			Equal(EasyLod.Busy + "|", string.Join("|", doing), "no longer shown there either");
			comesAt = TimeSpan.FromHours(1);
			var none = Stopwatch.StartNew();
			Equal<int?>(null, c.LaunchTool("x", () => 0, TimeSpan.FromSeconds(1.5), default), "a game that never comes");
			Check(none.Elapsed > TimeSpan.FromSeconds(4) && InTime(none.Elapsed, TimeSpan.FromSeconds(12)), $"its limit counts from EasyLod's end: {none.Elapsed.TotalSeconds:0.0} s");
			(Mo2Control.EasyLodWait, busyFor) = (TimeSpan.FromSeconds(1), TimeSpan.FromHours(1));
			none.Restart();
			Equal<int?>(null, c.LaunchTool("x", () => 0, TimeSpan.FromSeconds(1.5), default), "an EasyLod that never ends");
			Check(InTime(none.Elapsed, TimeSpan.FromSeconds(12)), $"holds no run for good: {none.Elapsed.TotalSeconds:0.0} s");
		} finally {
			(Mo2Control.ReadyQuiet, Mo2Control.Poll, Mo2Control.EasyLodWait) = (quiet, poll, most);
		}
		Equal("OK", EasyLod.Answer("lodlite preflight", "- Runtime SKSE plugin ..."), "what it only tells is acknowledged");
		Equal("Yes", EasyLod.Answer("lodlite", "The LOD update failed (exit 2).\n\nerror: x\n\nStart the game anyway?"), "the game the run starts goes on");
		Equal("No", EasyLod.Answer("lodlite", "The LOD update failed (exit 1).\n\nStart the game anyway?", true), "but none after a Stop");
		Equal<string?>(null, EasyLod.Answer("Mod Organizer", "Start the game anyway?"), "no other box is answered by it");
	}
}
