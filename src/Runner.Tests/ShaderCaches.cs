// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json.Nodes;
using ToolRunner;
using ToolRunner.Steps;

namespace ToolRunner.Tests;

// The shader caches, and the engine's edge cases
public static partial class Program
{
	// ---- the shader step on a profile with several shader mods ----

	// The cache the profile runs comes first, built with every ticked shader mod on; one that is switched off only when the
	// setup asks. The case: Bottled Shaders off, a test layer and Open Shaders both ticked (the layer lower in the pane).
	static void T_TheProfilesOwnShaderCacheComesFirst()
	{
		var bottled = new ShaderStep.Cache("Bottled Shaders", "Cache - Bottled", null);
		var layer = new ShaderStep.Cache("TEST layer", "Cache", null);
		var open = new ShaderStep.Cache("Open Shaders", "Cache - Open", "Open Settings");
		var gone = new ShaderStep.Cache("Not Installed", "Cache - Gone", null);
		List<ShaderStep.Cache> all = [bottled, layer, open, gone];
		var states = new Dictionary<string, char>(StringComparer.OrdinalIgnoreCase) {
			["Bottled Shaders"] = '-', ["TEST layer"] = '+', ["Open Shaders"] = '+', ["Open Settings"] = '+', ["Cache - Bottled"] = '+',
		};
		List<string> order = ["Bottled Shaders", "TEST layer", "Open Shaders", "Open Settings"];
		var (builds, notes) = ShaderStep.Plan(all, states, order, false, ["Extra On"], ["Extra Off"]);
		Equal(1, builds.Count, "one cache: the profile's own");
		var b = builds[0];
		Equal("TEST layer", b.Cache.ShaderMod, "into the cache of the ticked shader mod that wins (the first in modlist.txt)");
		Check(b.Runs, "it is the one the profile runs");
		Check(b.On.Contains("TEST layer") && b.On.Contains("Open Shaders") && b.On.Contains("Open Settings") && b.On.Contains("Extra On"), "every ticked shader mod stays on for it: " + string.Join(", ", b.On));
		Check(b.Off.Contains("Bottled Shaders") && b.Off.Contains("Extra Off") && new[] { "Cache - Bottled", "Cache", "Cache - Open" }.All(b.Off.Contains), "the one that is off, and every cache mod, off for it");
		Check(!b.Off.Contains("Open Shaders") && !b.Off.Contains("TEST layer"), "a ticked shader mod is never switched off under another");
		Check(b.Layers.Contains("Open Shaders") && b.Layers.Contains("Open Settings") && !b.Layers.Contains("TEST layer"), "the other ticked ones are its layers");
		Check(notes.Any(n => n.Contains("Bottled Shaders is switched off", StringComparison.Ordinal)), "the one left out is said: " + string.Join(" | ", notes));
		Check(notes.Any(n => n.Contains("Not Installed is not in this profile", StringComparison.Ordinal)), "and the one that is not installed");

		var (asked, _) = ShaderStep.Plan(all, states, order, true, [], []);
		Equal(2, asked.Count, "the setup asks for the switched-off one too");
		Check(asked[0].Runs && !asked[1].Runs && asked[1].Cache == bottled, "after the profile's own, never before it");
		Check(asked[1].On.SequenceEqual(["Bottled Shaders"]) && asked[1].Off.Contains("TEST layer") && asked[1].Off.Contains("Open Shaders"), "alone, the ticked ones off for it");

		states["TEST layer"] = '-';
		var (single, _) = ShaderStep.Plan(all, states, order, false, [], []);
		Check(single.Count == 1 && single[0].Cache == open && single[0].Layers.Count == 0 && single[0].Off.Contains("TEST layer"), "one ticked shader mod: its own cache, no layers");
		states["Open Shaders"] = '-';
		var (none, why) = ShaderStep.Plan(all, states, order, false, [], []);
		Check(none.Count == 0 && why.Any(n => n.Contains("none of the shader mods this step lists is ticked", StringComparison.Ordinal)), "nothing ticked: nothing built, and said");
	}

	// The end of a compile. In a real run the shader log was never found and, found, its last line read "remaining=549" five minutes
	// before the real end (Bottled Shaders writes that line only for a slow shader) - so the game itself is read.
	static void T_ACompileEndsWhenTheGameGoesQuiet()
	{
		var (min, quiet, idle) = (50, TimeSpan.FromMinutes(5), TimeSpan.FromSeconds(45));
		var slow = "[2026-11-10 12:07:56.657] [info] [46528] [ShaderCache.cpp:3537] [ShaderTiming] Very slow 12370ms | queue_wait=183805ms | remaining=549 | defines=1\n";
		var bottled = "[2026-11-10 12:04:00.425] [info] Loaded CommunityShaders 1-9-0-0\n" + slow + string.Concat(Enumerable.Repeat("[2026-11-10 12:13:38.804] [info] [ReverseZ.cpp:683] ReverseZ: camera\n", 400));
		Equal<int?>(549, InGame.RemainingIn(bottled), "its last count is read however many lines follow it");
		Equal<int?>(null, InGame.RemainingIn("Open Shaders 2.20.0\n"), "a log without such lines");
		Equal<int?>(7, InGame.RemainingIn("[12:00:00] [ShaderTiming] remaining=7\n[12:00:01] [ShaderTiming] remaining=99999999999\n"),
			"a count past what a number holds is no count: the one before it is the newest");
		ShaderStep.Look At(string a_log, int a_files, double a_sinceFile, double? a_cores, double a_peak, double a_low, bool a_sane = true, double a_sinceLog = 400, int? a_new = null) =>
			new(a_log, a_files, a_new ?? a_files, TimeSpan.FromSeconds(a_sinceFile), TimeSpan.FromSeconds(a_sinceLog), a_cores, a_peak, TimeSpan.FromSeconds(a_low), a_sane);

		var done = ShaderStep.Done(At(bottled, 3305, 50, 0.6, 13.2, 50), min, quiet, idle);
		Check(done is { Verified: true } && done.Value.Result.Replace(',', '.').Contains("processor use fell from 13.2 to 0.6", StringComparison.Ordinal), "50 s after the last shader, not five minutes: " + done?.Result);
		Equal(null, ShaderStep.Done(At(bottled, 3305, 176, 12.0, 13.2, 0), min, quiet, idle), "a long gap with the processor busy is a slow shader, never the end");
		Equal(null, ShaderStep.Done(At(bottled, 3305, 50, 0.6, 13.2, 20), min, quiet, idle), "low for less than the idle time: not yet");
		Equal(null, ShaderStep.Done(At(bottled, 3305, 20, 0.6, 13.2, 50), min, quiet, idle), "a shader landed 20 s ago: not yet");
		Equal(null, ShaderStep.Done(At(bottled, 3305, 400, 0.6, 0.9, 400, a_sinceLog: 100), min, quiet, idle), "never seen compiling and the log still moving: no verdict from the processor");
		Equal(null, ShaderStep.Done(At(bottled, 30, 50, 0.6, 13.2, 50), min, quiet, idle), "too few shaders for a cache");
		Equal(null, ShaderStep.Done(At(bottled, 1700, 50, 0.6, 5.0, 50, a_new: 0), min, quiet, idle), "a restart that has only loaded so far (no shader of its own yet) is not a finished compile");
		Check(ShaderStep.Done(At(bottled, 3305, 400, 3.0, 13.2, 0), min, quiet, idle) is { Verified: false }, "a main menu that keeps the processor busy: the quiet fallback still ends it");
		Equal(null, ShaderStep.Done(At(bottled, 3305, 50, 0.6, 13.2, 50, a_sane: false), min, quiet, idle), "the shader mod never showed it runs");

		var zero = ShaderStep.Done(At(slow.Replace("remaining=549", "remaining=0", StringComparison.Ordinal), 3305, 31, 9.0, 13.2, 0), min, quiet, idle);
		Check(zero is { Verified: true } && zero.Value.Result.Contains("remaining=0", StringComparison.Ordinal), "the log's own remaining=0 comes first");
		var open = "[info] Shader compilation started (3169 tasks queued)\n";
		Equal(null, ShaderStep.Done(At(open, 3000, 60, 0.5, 14.0, 60), min, quiet, idle), "Open Shaders has an open compile: only its own line ends it");
		var said = ShaderStep.Done(At(open + "[info] Shader compilation completed: 3169/3169 tasks (0 failed) in 29m\n", 3169, 0, 14.0, 14.0, 0), min, quiet, idle);
		Check(said is { Verified: true } && said.Value.Result == "[info] Shader compilation completed: 3169/3169 tasks (0 failed) in 29m", "and that line ends it at once: " + said?.Result);
		// a first small batch is over, and the next has begun: the first one's end is not the compile's
		var twice = open + "[info] Shader compilation completed: 3/3 tasks (0 failed) in 1s\n" + open;
		Equal(null, ShaderStep.Done(At(twice, 900, 10, 12.0, 14.0, 0), min, quiet, idle), "a batch that began after one that ended is still to end");
		Equal(null, ShaderStep.Done(At(twice, 900, 60, 0.5, 14.0, 60), min, quiet, idle), "and only its own line ends it");
		// ... and an end has to last before the game is closed
		var lasting = new ShaderStep.LastingEnd(TimeSpan.FromSeconds(30));
		Equal(null, lasting.Take(("batch one", true), TimeSpan.FromSeconds(10), out _), "just ended: not yet");
		Equal(null, lasting.Take(null, TimeSpan.FromSeconds(15), out var again), "taken back");
		Check(again && lasting.Seen == null, "and said once");
		Equal(null, lasting.Take(("batch two", true), TimeSpan.FromSeconds(45), out again), "a new end counts from itself, not from the first");
		Check(!again && lasting.Seen?.Result == "batch two", "seen");
		Equal("batch two", lasting.Take(("batch two", true), TimeSpan.FromSeconds(76), out _)?.Result, "lasted: that is the end");

		Equal(null, ShaderStep.Done(At("", 3305, 200, null, 0, 0, a_sinceLog: 1e6), min, quiet, idle), "the processor cannot be read: the old quiet rule, not before its minutes");
		var byQuiet = ShaderStep.Done(At("", 3305, 301, null, 0, 0, a_sinceLog: 301), min, quiet, idle);
		Check(byQuiet is { Verified: false } && byQuiet.Value.Result.Contains("by quiet", StringComparison.Ordinal), "after them it ends unverified (built again next time)");
		Check(ShaderStep.IdleLine(13.2) == 2.0 && Math.Abs(ShaderStep.IdleLine(4.0) - 1.4) < 1e-9 && ShaderStep.IdleLine(1.0) == 0.75, "low = a third of the game's own peak, never above two cores");
	}

	// SKSE's log folder shown elsewhere by a Mod Organizer file-mapper plugin (a path with an apostrophe in a Python raw
	// string): the shader log and the crash logs are read where they really are
	static void T_LogsMappedElsewhereAreFound()
	{
		using var f = new FakeMo2();
		var setup = f.WriteSetup(("shaders", new JsonObject()));
		var mo2 = Mo2Instance.Load(f.Exe, f.Instance);
		var usual = InGame.SkseLogs(setup, mo2);
		Check(InGame.LogFolders(setup, mo2).SequenceEqual([usual]), "no mapper: the usual folder alone");
		var real = Path.Combine(f.Root, "Real Logs");
		Directory.CreateDirectory(real);
		var plugins = Path.Combine(f.Instance, "plugins");
		Directory.CreateDirectory(plugins);
		File.WriteAllText(Path.Combine(plugins, "Other.py"), $"TARGET = r\"{real}\"\nclass X: pass  # SKSE\n");
		Check(InGame.LogFolders(setup, mo2).Count == 1, "a plugin that maps nothing is not read as one");
		File.WriteAllText(Path.Combine(plugins, "SKSELogRedirector.py"),
			$"import mobase\nTARGET = r\"{real}\"\nMISSING = 'C:\\\\no\\\\such folder'\nclass R(mobase.IPluginFileMapper):\n    def mappings(self):\n        return [\"SKSE\", \"Logs\"]\n");
		Check(InGame.LogFolders(setup, mo2).Count == 1, "a folder it names that holds no log is not taken for a log folder");
		File.WriteAllText(Path.Combine(real, "BottledShaders.log"), "x");
		var folders = InGame.LogFolders(setup, mo2);
		Check(folders.Count == 2 && folders[0] == usual && Files.SamePath(folders[1], real), "the folder the mapper names, after the usual one: " + string.Join(" | ", folders));
		File.AppendAllText(Path.Combine(plugins, "SKSELogRedirector.py"), $"ROOT = \"{Path.GetPathRoot(real)!.Replace("\\", "\\\\")}\"\n");
		Check(InGame.LogFolders(setup, mo2).Count == 2, "a drive's root is never one (every such folder is searched for crash logs)");
		Check(InGame.IsCrashReport("crash-2026-11-10-12-03-27.log") && InGame.IsCrashReport("crash_2026.log") && InGame.IsCrashReport("SkyrimDiag_Crash_20261110_120327_711_SkyrimDiagReport.txt") &&
			!InGame.IsCrashReport("SkyrimDiag_Crash_20261110_120327_711.dmp") && !InGame.IsCrashReport("SkyrimDiagHelper.previous.2.log"), "a crash report by its name, never a dump or a helper's own log");
		Equal<string?>(Path.Combine(real, "BottledShaders.log"), InGame.NewestShaderLog(folders), "the shader log is found there");
		var since = DateTime.Now.AddMinutes(-1);
		var crash = Path.Combine(real, "crash-2026-11-10-12-03-27.log");
		File.WriteAllText(crash, "x");
		Check(InGame.CrashNote(folders, [f.Overwrite], since).Contains(crash, StringComparison.Ordinal), "and a crash log written there is named");
		setup.Root["skseLogs"] = Path.Combine(f.Root, "Named");
		Check(InGame.LogFolders(setup, mo2).SequenceEqual([Path.Combine(f.Root, "Named")]), "a folder the setup names is the only one read");
	}

	sealed class FakeGuide(Action<string, CancellationToken> a_ask) : IGuide
	{
		public void Ask(string a_step, string a_text, CancellationToken a_ct) => a_ask(a_text, a_ct);
	}

	// A crash while compiling is named as a crash with its report (Tullius CTD Logger's, in overwrite), and the game is
	// never started again silently: asked (the default, and carried on where nobody answers), restarted or stopped as the setup says
	static void T_ACrashWhileCompilingIsNamedNeverRestartedSilently()
	{
		using var f = new FakeMo2();
		f.WriteSetup(("shaders", new JsonObject()));
		var cache = new ShaderStep.Cache("Shader Mod", "Cache Mod", null);
		var asked = new List<string>();
		var ctx = StepContext(f, "shaders", a_guide: new FakeGuide((t, _) => asked.Add(t)));
		ctx.GameLaunched = DateTime.Now.AddMinutes(-5);
		var dir = Path.Combine(f.Overwrite, "SKSE", "Plugins", "Tullius Ctd Logs");
		Directory.CreateDirectory(dir);
		var old = Path.Combine(dir, "SkyrimDiag_Crash_20261109_010101_001_SkyrimDiagReport.txt");
		File.WriteAllText(old, "an earlier crash");
		File.SetLastWriteTime(old, DateTime.Now.AddHours(-9));
		StepSettings S(string a_how, double a_wait = 30) => new(new JsonObject { ["on_crash"] = a_how, ["crash_wait_min"] = a_wait });

		ShaderStep.GameEnded(ctx, S("restart"), cache, 1, 800);
		Check(ctx.Journal.Notes.Any(n => n.Contains("the game closed while it compiled", StringComparison.Ordinal) && n.Contains("no crash report", StringComparison.Ordinal)), "no report since this start: said as a close, an older report is not this one's");
		var report = Path.Combine(dir, "SkyrimDiag_Crash_20261110_120327_711_SkyrimDiagReport.txt");
		File.WriteAllText(report, "the report");
		File.WriteAllText(Path.Combine(dir, "SkyrimDiag_Crash_20261110_120327_711.dmp"), "dump");
		ShaderStep.GameEnded(ctx, S("restart"), cache, 1, 800);
		Check(ctx.Journal.Notes.Any(n => n.Contains("CRASHED", StringComparison.Ordinal) && n.Contains(report, StringComparison.Ordinal)), "a crash is called a crash, with its report");
		Check(Files.ReadSharedText(ctx.Log.TextPath!).Contains(report, StringComparison.Ordinal), "in the run's log too");
		Equal(0, asked.Count, "\"restart\": carried on without asking");

		ShaderStep.GameEnded(ctx, S("ask"), cache, 2, 900);
		Check(asked.Count == 1 && asked[0].Contains("CRASHED", StringComparison.Ordinal) && asked[0].Contains("Press Done", StringComparison.Ordinal), "the default asks, and Done carries on");
		Check(asked[0].Split('\n')[^1] == Reasons.Of(Asks.CarriesOn, "30"), "and says what happens with no answer: " + asked[0]);
		try {
			ShaderStep.GameEnded(ctx, S("stop"), cache, 1, 800);
			Check(false, "\"stop\" went on");
		} catch (StepFailedException e) {
			Check(e.Message.Contains(report, StringComparison.Ordinal), "\"stop\" ends the step naming the report");
		}
		RunContext? asks = null;
		var nobody = asks = StepContext(f, "shaders", a_guide: new FakeGuide((t, ct) => {
			asks!.Activity("shaders", "WAITING FOR THE PLAYER: " + t);
			ct.WaitHandle.WaitOne(TimeSpan.FromSeconds(20));
			ct.ThrowIfCancellationRequested();
		}));
		nobody.GameLaunched = ctx.GameLaunched;
		var sw = Stopwatch.StartNew();
		ShaderStep.GameEnded(nobody, S("ask", 0.005), cache, 1, 800);
		Check(InTime(sw.Elapsed, TimeSpan.FromSeconds(10)) && Files.ReadSharedText(nobody.Log.TextPath!).Contains("the game starts again (start 2)", StringComparison.Ordinal), "nobody there: a run at night goes on by itself, and its log says so");
		Check(!(nobody.Journal.Step("shaders")!.Activity ?? "").Contains("WAITING", StringComparison.Ordinal), "and the question is not left standing");
		try {
			ShaderStep.GameEnded(nobody, S("ask", 0.005), cache, 4, 900);
			Check(false, "a fourth crash went on with nobody there");
		} catch (StepFailedException e) {
			Check(e.Message.Contains("4 times", StringComparison.Ordinal), "held by the restarts the step allows");
		}
		using var stop = new CancellationTokenSource();
		var stopped = StepContext(f, "shaders", a_guide: new FakeGuide((_, ct) => { stop.Cancel(); ct.ThrowIfCancellationRequested(); }), a_cancel: stop.Token);
		Throws<OperationCanceledException>(() => ShaderStep.GameEnded(stopped, S("ask"), cache, 1, 800), "a Stop while it asks is a Stop");
		try {
			ShaderStep.GameEnded(ctx, new StepSettings(new JsonObject { ["on_crash"] = "restart", ["max_restarts"] = 3 }), cache, 4, 900);
			Check(false, "a fourth crash went on");
		} catch (StepFailedException e) {
			Check(e.Message.Contains("4 times", StringComparison.Ordinal), "more crashes than the step allows end it");
		}
		ctx.Log.Dispose();
		nobody.Log.Dispose();
		stopped.Log.Dispose();
	}

	// A failed step takes out of overwrite only what it made. A path new to overwrite with a date from before the step (a
	// crash logger renaming its own older logs) stays, and a crash report that goes to the backup is named with its new place.
	static void T_AFailedStepTakesOnlyItsOwnFilesOutOfOverwrite()
	{
		var began = new DateTime(2026, 11, 10, 16, 42, 0, DateTimeKind.Utc);
		var before = new Dictionary<string, DateTime> { ["a.ini"] = began.AddHours(-3), ["b.ini"] = began.AddHours(-3) };
		var now = new Dictionary<string, DateTime> {
			["a.ini"] = began.AddHours(-3), ["b.ini"] = began.AddMinutes(5), ["new.dds"] = began.AddMinutes(9), ["previous.2.log"] = began.AddHours(-6), ["copied.nif"] = began.AddDays(-30),
		};
		var (made, older) = Runner.NewInOverwrite(before, now, began, p => p == "copied.nif" ? began.AddMinutes(3) : began.AddDays(-40));
		Check(made.Order().SequenceEqual(["b.ini", "copied.nif", "new.dds"]), "changed, written or created since the step began: " + string.Join(", ", made));
		Check(older.SequenceEqual(["previous.2.log"]), "an older file under a new name is not the step's");

		using var f = new FakeMo2();
		var logs = Path.Combine(f.Overwrite, "SKSE", "Plugins", "Tullius Ctd Logs");
		Directory.CreateDirectory(logs);
		var oldLog = Path.Combine(logs, "Helper.previous.1.log");
		File.WriteAllText(oldLog, "from this morning");
		File.SetCreationTime(oldLog, DateTime.Now.AddHours(-7));
		File.SetLastWriteTime(oldLog, DateTime.Now.AddHours(-7));
		var report = "SkyrimDiag_Crash_20261110_120327_711_SkyrimDiagReport.txt";
		StepRegistry.Replace(new FakeStep("landscapefixer", (ctx, s) => {
			File.Move(oldLog, Path.Combine(logs, "Helper.previous.2.log"));
			File.WriteAllText(Path.Combine(logs, report), "the crash");
			File.WriteAllText(Path.Combine(f.Overwrite, "half.nif"), "half");
			throw new StepFailedException("the game crashed");
		}));
		f.WriteSetup(("landscapefixer", new JsonObject { ["output_mod"] = "Output A" }));
		Runner.Run(new RunRequest(f.SetupFile, f.Data));
		Check(File.Exists(Path.Combine(logs, "Helper.previous.2.log")), "the older log the step only renamed stays in overwrite");
		Check(!File.Exists(Path.Combine(f.Overwrite, "half.nif")) && !File.Exists(Path.Combine(logs, report)), "what the step made left it");
		var moved = Directory.EnumerateFiles(f.Backups, report, SearchOption.AllDirectories).FirstOrDefault();
		Check(moved != null, "the crash report is in the run's backup");
		var j = Journal.All(Runner.RunsDir(f.Data)).First();
		var log = File.ReadAllText(Path.Combine(j.Folder, "log.txt"));
		Check(log.Contains("crash report went with them - it is now at " + moved, StringComparison.Ordinal), "and the log says where it went");
		Check(log.Contains("left where they are (not this run's): Helper.previous.2.log", StringComparison.Ordinal), "and names what it left");
	}

	// A step that makes several outputs keeps the finished one on when a later part fails (the first cache's fate hung on
	// the second's)
	static void T_AFinishedPartStaysOnWhenTheStepFailsLater()
	{
		using var f = new FakeMo2();
		StepRegistry.Replace(new FakeStep("landscapefixer", (ctx, s) => {
			StepKit.EnsureOutput(ctx, "Part One");
			File.WriteAllText(Path.Combine(f.Mods, "Part One", "made.txt"), "whole");
			ctx.Finished("Part One");
			StepKit.EnsureOutput(ctx, "Part Two");
			throw new StepFailedException("the second part failed");
		}));
		f.WriteSetup(("landscapefixer", new JsonObject { ["output_mod"] = "Output A" }));
		var r = Runner.Run(new RunRequest(f.SetupFile, f.Data));
		Equal(RunState.Failed, r.State, "the run failed at that step");
		var list = f.Text("modlist.txt");
		Check(list.Contains("+Part One", StringComparison.Ordinal), "the finished part is in the list and ON");
		Check(!list.Contains("Part Two", StringComparison.Ordinal), "the part nothing was built into is taken out");
		var j = Journal.All(Runner.RunsDir(f.Data)).First();
		Check(j.Built.Contains("Part One"), "on record as built (a put-back after a crash keeps it too)");
		Check(File.Exists(Path.Combine(f.Mods, "Part One", "made.txt")), "its files stay");

		// ... and an output settled where it stands (ACMOS, an add-on, Synthesis): its old output, parked for the step, is replaced
		// in the same write - a failure after it never lays the old output back into a mod on record as built
		using var g = new FakeMo2();
		StepRegistry.Replace(new FakeStep("landscapefixer", (ctx, s) => {
			StepKit.ParkMod(ctx, "landscapefixer", "Output A");
			File.WriteAllText(Path.Combine(g.Mods, "Output A", "Painted.esp"), "new");
			StepKit.Settled(ctx, "Output A", []);
			throw new StepFailedException("the scratch folder could not be removed");
		}));
		g.WriteSetup(("landscapefixer", new JsonObject { ["output_mod"] = "Output A" }));
		var settled = Runner.Run(new RunRequest(g.SetupFile, g.Data));
		Equal(RunState.Failed, settled.State, "the run failed after the output was settled");
		Check(File.Exists(Path.Combine(g.Mods, "Output A", "Painted.esp")) && !File.Exists(Path.Combine(g.Mods, "Output A", "OutA.esp")), "the settled output stays, its old one is not laid back over it");
		var gj = Journal.Load(settled.Folder!);
		Check(gj.Built.Contains("Output A") && gj.Parked.Single(p => p.Mod == "Output A").Replaced, "on record as built, its old output replaced");
	}

	// Stop is seen by every wait of a put-back: a close with no cancellation of its own, under a pressed Stop, is not held, and a
	// put-back that met a fresh Mod Organizer read the step FAILED "Mod Organizer is open".
	static void T_StopIsSeenByAPutBacksWaits()
	{
		using var f = new FakeMo2();
		f.WriteSetup(("landscapefixer", new JsonObject()));
		var keep = (Mo2Control.StartingGrace, Mo2Control.ReadyQuiet);
		try {
			using var stop = new CancellationTokenSource();
			var t = Stopwatch.StartNew();
			stop.Cancel();

			// a put-back's close (no token of its own) under a pressed Stop
			// (its log is let go however this block ends: left open after a check that failed, it held the test's folder)
			var ctx = StepContext(f, "landscapefixer");
			using var ctxLog = ctx.Log;
			var looks = 0;
			var control = new Mo2Control(ctx.Mo2, "Test", ctx.Log) { RunningProbe = () => ++looks < 2, ForeignProbe = () => [], StopAsked = stop.Token };
			t.Restart();
			control.Close();
			Check(InTime(t.Elapsed, TimeSpan.FromSeconds(10)), $"closed in {t.Elapsed.TotalSeconds:0.0} s");

			// a Stop already asked for: no switch is written and nothing starts
			var before = f.Text("modlist.txt");
			var cancelled = StepContext(f, "landscapefixer", a_cancel: stop.Token);
			using var cancelledLog = cancelled.Log;
			Throws<OperationCanceledException>(() => new Toggle(cancelled, [], ["Base Mod"], "a test", stop.Token).Dispose(), "a switch under a pressed Stop");
			Equal(before, f.Text("modlist.txt"), "the mod list was not touched");
			var started = 0;
			var never = new Mo2Control(ctx.Mo2, "Test", RunLog.Null) { RunningProbe = () => false, Launch = (_, _) => ++started };
			Throws<OperationCanceledException>(() => never.Start(stop.Token), "Mod Organizer asked to start under a pressed Stop");
			Equal(0, started, "it was not started");

			// a Mod Organizer the run started a moment ago counts as running before Windows lists it by name
			Mo2Control.StartingGrace = TimeSpan.FromMinutes(5);
			Mo2Control.ReadyQuiet = TimeSpan.Zero;
			var fresh = new Mo2Control(ctx.Mo2, "Test", RunLog.Null) { Launch = (_, _) => Environment.ProcessId, ReadyProbe = () => new(true, true, TimeSpan.Zero, null) };
			fresh.Start(CancellationToken.None);
			Check(fresh.Running, "running, though no ModOrganizer.exe of this instance is listed yet");
			Mo2Control.StartingGrace = TimeSpan.FromMilliseconds(100);
			Thread.Sleep(200);
			Check(!fresh.Running, "only for its first seconds");

			// the put-back meets a Mod Organizer that came up after its close: it closes it and puts the mods back, no failure
			var open = 0;
			var mo2 = ctx.Mo2;
			var late = new RunContext { Setup = ctx.Setup, Mo2 = mo2, Profile = new Profile(mo2, "Test", () => open-- > 0), Control = new Mo2Control(mo2, "Test", RunLog.Null) { RunningProbe = () => false },
				Log = ctx.Log, Journal = ctx.Journal, Cancel = CancellationToken.None, BackupFolder = ctx.BackupFolder };
			var toggle = new Toggle(late, [], ["Base Mod"], "a test");
			Check(f.Text("modlist.txt").Contains("-Base Mod", StringComparison.Ordinal), "switched off for the step");
			open = 1;
			toggle.Dispose();
			Equal(before, f.Text("modlist.txt"), "put back all the same");

			// ... and that Mod Organizer saved a change of the player's before it was closed again: looked at again, and kept
			var comesUp = false;
			var listFile = Path.Combine(f.ProfileDir, "modlist.txt");
			var watched = new Profile(mo2, "Test", () => {
				if (!comesUp) {
					return false;
				}
				comesUp = false;
				File.WriteAllText(listFile, File.ReadAllText(listFile).Replace("+Replaced", "-Replaced", StringComparison.Ordinal));
				return true;
			});
			watched.WatchForOthers();
			var changed = new RunContext { Setup = ctx.Setup, Mo2 = mo2, Profile = watched, Control = new Mo2Control(mo2, "Test", RunLog.Null) { RunningProbe = () => false },
				Log = ctx.Log, Journal = ctx.Journal, Cancel = CancellationToken.None, BackupFolder = ctx.BackupFolder };
			var countedBefore = ctx.Journal.FilesChanged;
			var second = new Toggle(changed, [], ["Base Mod"], "a test");
			comesUp = true;
			second.Dispose();
			Check(f.Text("modlist.txt").Contains("-Replaced", StringComparison.Ordinal) && f.Text("modlist.txt").Contains("+Base Mod", StringComparison.Ordinal),
				"what the player changed in the Mod Organizer that came up is kept, and the step's own switch is back: " + f.Text("modlist.txt").Replace("\r\n", " "));
			// the step's own switch is taken back and counts for nothing; the mod the player switched stands otherwise than
			// before the step, so the game finds other files than its list names
			Equal(countedBefore + 1, ctx.Journal.FilesChanged, "what the player switched during the step counts as a change to the game's files");
			// the same switch, still standing at the next step, was counted: it is not counted at every step again
			var third = new Toggle(changed, [], ["Base Mod"], "a test");
			third.Dispose();
			Equal(countedBefore + 1, ctx.Journal.FilesChanged, "a switch of theirs that was counted is not counted a second time at the next step");
			// A step that starts the game with a new list of its files and switches no mod itself; the player switches one
			// while it runs. The finished step calls that list current (the count goes to nothing) - and the player's switch
			// is counted after that, not wiped with it: the list is older than what they switched
			changed.FreshList = true;
			var fourth = new Toggle(changed, [], [], "a game step");
			File.WriteAllText(listFile, File.ReadAllText(listFile).Replace("+Master Mod", "-Master Mod", StringComparison.Ordinal));
			fourth.Dispose();
			Check(f.Text("modlist.txt").Contains("-Master Mod", StringComparison.Ordinal), "(what they switched is kept)");
			Crdw.StepEnded(changed, true, false);
			Equal(1, ctx.Journal.FilesChanged, "a mod the player switched after the game made its list leaves that list old: counted once, after the step called it current");
			// The player takes that switch back, and no step's own switching ends before the next game start: the look
			// right before the start knows it as taken back (the game makes its list with the mod on). The same switch made
			// again after that start counts again - against the state the list was made from
			File.WriteAllText(listFile, File.ReadAllText(listFile).Replace("-Master Mod", "+Master Mod", StringComparison.Ordinal));
			Crdw.Apply(changed);
			Equal(2, ctx.Journal.FilesChanged, "a switch taken back before a game start is seen right before that start");
			changed.FreshList = true;
			Crdw.StepEnded(changed, true, false);
			Equal(0, ctx.Journal.FilesChanged, "(the game made its list with that mod on: the list is current)");
			File.WriteAllText(listFile, File.ReadAllText(listFile).Replace("+Master Mod", "-Master Mod", StringComparison.Ordinal));
			var fifth = new Toggle(changed, [], [], "a later step");
			fifth.Dispose();
			Equal(1, ctx.Journal.FilesChanged, "made again after that start, the switch counts again: the game's list was made without it");
		} finally {
			(Mo2Control.StartingGrace, Mo2Control.ReadyQuiet) = keep;
		}
	}

	// ------------------------------------------------------------------ the engine's edge cases
	// A file another program holds for a moment (an antivirus, the indexer) is tried again, a write over a read-only file keeps
	// it read-only, a write that fails leaves no temp file, and text that is not UTF-8 is read in the PC's own code page
	static void T_AFileHeldForAMomentIsTriedAgain()
	{
		var dir = Path.Combine(Path.GetTempPath(), "Tool Runner tests", "held " + Guid.NewGuid().ToString("N")[..8]);
		Directory.CreateDirectory(dir);
		try {
			var path = Path.Combine(dir, "record.json");
			File.WriteAllText(path, "old");
			using (var held = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None)) {
				var letGo = Task.Run(() => {
					Thread.Sleep(300);
					held.Dispose();
				});
				Files.WriteAtomic(path, "new");
				letGo.Wait();
			}
			Equal("new", File.ReadAllText(path), "written once the other program let go");
			var moved = Path.Combine(dir, "moved.json");
			using (var held = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None)) {
				var letGo = Task.Run(() => {
					Thread.Sleep(300);
					held.Dispose();
				});
				Files.Move(path, moved);
				letGo.Wait();
			}
			Check(File.Exists(moved) && !File.Exists(path), "moved once it was free");
			using (new FileStream(moved, FileMode.Open, FileAccess.Read, FileShare.None)) {
				// Windows refuses a file held open as a sharing violation or as "access denied", by how it is asked
				var refused = false;
				try {
					Files.WriteAtomic(moved, "never");
				} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
					refused = true;
				}
				Check(refused, "a file that stays held fails in the end");
			}
			Equal("new", File.ReadAllText(moved), "and is as it was");
			Check(Directory.GetFiles(dir).Length == 1, "no temp file is left beside it: " + string.Join(", ", Directory.GetFiles(dir).Select(Path.GetFileName)));
			File.SetAttributes(moved, FileAttributes.ReadOnly);
			Files.WriteAtomic(moved, "again");
			Check(File.ReadAllText(moved) == "again" && File.GetAttributes(moved).HasFlag(FileAttributes.ReadOnly), "a read-only file is written and stays read-only");
			File.SetAttributes(moved, FileAttributes.Normal);
			// "caf" and an e with an accent as a western PC writes it: not UTF-8
			byte[] ansi = [0x63, 0x61, 0x66, 0xE9];
			var text = Files.DecodeText(ansi, out var how);
			Check(text.Length == 4 && !text.Contains('�', StringComparison.Ordinal), "read in the PC's own code page, no letter lost: " + text);
			Check(Files.EncodeText(text, how).SequenceEqual(ansi), "and written back as the same bytes");
		} finally {
			Directory.Delete(dir, true);
		}
	}

	// a log line the disk will not take never throws (lines stand in front of the work on every put-back path) and is owed
	static void T_ALogLineTheDiskRefusesIsOwedNeverThrown()
	{
		var dir = Path.Combine(Path.GetTempPath(), "Tool Runner tests", "log " + Guid.NewGuid().ToString("N")[..8]);
		try {
			var log = new RunLog(dir);
			log.Say("written");
			log.Dispose();
			log.Say("after the file was let go");
			log.Simple("and a simple one");
			Equal(2, log.Owed, "both lines are owed, neither threw");
			Check(File.ReadAllText(Path.Combine(dir, "log.txt")).Contains("written", StringComparison.Ordinal), "what was written before stays");
		} finally {
			Directory.Delete(dir, true);
		}
	}

	// the newest run's record must read before "no run was interrupted" is believed; a check that cannot look refuses in words
	static void T_ARunIsRefusedInWordsWhenItCannotBeSureOrCannotLook()
	{
		using var f = new FakeMo2();
		StepRegistry.Replace(new FakeStep("landscapefixer", (ctx, s) => throw new InvalidOperationException("must not run")));
		f.WriteSetup(("landscapefixer", []));
		var before = f.Text("modlist.txt");
		Preflight.GameCheck = () => throw new IOException("the drive is not ready");
		try {
			var blind = Runner.Run(new RunRequest(f.SetupFile, f.Data));
			Check(blind.State == RunState.Failed && blind.Verdict.Contains("could not finish", StringComparison.Ordinal) && blind.Verdict.Contains("the drive is not ready", StringComparison.Ordinal),
				"a check that cannot look refuses the run in words: " + blind.Verdict);
		} finally {
			Preflight.GameCheck = () => [];
		}
		var bad = Path.Combine(Runner.RunsDir(f.Data), "9999-12-31 damaged");
		Directory.CreateDirectory(bad);
		File.WriteAllText(Path.Combine(bad, "journal.json"), "{ \"Id\": ");
		var r = Runner.Run(new RunRequest(f.SetupFile, f.Data));
		Check(r.State == RunState.Failed && r.Verdict.Contains("is damaged", StringComparison.Ordinal), "refused over a newest record that does not read: " + r.Verdict);
		Equal(before, f.Text("modlist.txt"), "nothing changed");
	}

	// "stop after this step" pressed during the last tool holds before the final save too (it once started the game all the same)
	static void T_StopAfterHoldsBeforeTheSaveToPlay()
	{
		using var f = new FakeMo2();
		StepRegistry.Replace(new FakeStep("landscapefixer", (ctx, s) => {
			Commands.Send(ctx.Journal.Folder, "stop after");
			Thread.Sleep(1200);
			WriteOutput(ctx, "landscapefixer", "Output A", "OutA.esp");
		}));
		var played = false;
		StepRegistry.Replace(new FakeStep("playsave", (ctx, s) => played = true));
		f.WriteSetup(("landscapefixer", new JsonObject { ["output_mod"] = "Output A" }), ("playsave", []));
		var r = Runner.Run(new RunRequest(f.SetupFile, f.Data));
		Equal(RunState.Stopped, r.State, "stopped: " + r.Verdict);
		Check(!played, "the game was not started for the final save");
		Check(r.Verdict.Contains("carry on from Final save", StringComparison.Ordinal), "and it says where to carry on: " + r.Verdict);
		Check(ProfileOf(f).IsOn("Output A"), "the finished output on");
	}

	// the setup's after-run commands run once whatever the run did: after one that failed, and after one that finished
	static void T_AfterRunCommandsRunOnceWhateverHappens()
	{
		using var f = new FakeMo2();
		var marker = Path.Combine(f.Root, "after ran.txt");
		StepRegistry.Replace(new FakeStep("landscapefixer", (ctx, s) => throw new StepFailedException("the tool crashed")));
		var s = f.WriteSetup(("landscapefixer", new JsonObject { ["output_mod"] = "Output A" }));
		s.Root["afterRun"] = new JsonArray($"echo ran>>\"{marker}\"");
		s.Save();
		Equal(RunState.Failed, Runner.Run(new RunRequest(f.SetupFile, f.Data)).State, "the run that failed");
		Equal(1, File.ReadAllLines(marker).Length, "after a failed run: once");
		StepRegistry.Replace(new FakeStep("landscapefixer", (ctx, s) => WriteOutput(ctx, "landscapefixer", "Output A", "OutA.esp")));
		Thread.Sleep(1100);
		var r = Runner.Run(new RunRequest(f.SetupFile, f.Data));
		Equal(RunState.Finished, r.State, "the run that finished: " + r.Verdict);
		Equal(2, File.ReadAllLines(marker).Length, "after a finished run: once more, not twice");
		var j = Journal.Load(r.Folder!);
		Check(!j.FinishingUp && j.Doing == "" && j.Pid == 0, "and the record is let go: no chore, no owner");
	}

	// A Stop pressed while a finished run is at its after-run commands never skips one (they give back what the before-run
	// commands took): the one running is waited for a short while more and then ended, the next one still runs, the run stays
	// finished
	static void T_AStopNeverSkipsAnAfterRunCommand()
	{
		using var f = new FakeMo2();
		var ping = Path.Combine(Environment.SystemDirectory, "ping.exe");
		var marker = Path.Combine(f.Root, "after ran.txt");
		StepRegistry.Replace(new FakeStep("landscapefixer", (ctx, s) => WriteOutput(ctx, "landscapefixer", "Output A", "OutA.esp")));
		var s = f.WriteSetup(("landscapefixer", new JsonObject { ["output_mod"] = "Output A" }));
		s.Root["afterRun"] = new JsonArray($"\"{ping}\" -n 40 127.0.0.1", $"echo second>>\"{marker}\"");
		s.Root["zipBackups"] = false;
		s.Save();
		var keep = Runner.HookHurry;
		// the hurry each command gets once Stop is pressed: long enough for the second command (an echo) to start and end on a
		// PC busy with other work - at 2 s it was itself cut off there - and well short of the first one's 39 s
		Runner.HookHurry = TimeSpan.FromSeconds(8);
		try {
			var runs = Runner.RunsDir(f.Data);
			// (from the Stop on: what the run does before it takes its time on a busy PC)
			var sw = new Stopwatch();
			var stopper = Task.Run(() => {
				for (var w = Stopwatch.StartNew(); w.Elapsed < TimeSpan.FromMinutes(5);) {
					var d = Directory.Exists(runs) ? Directory.GetDirectories(runs).FirstOrDefault() : null;
					try {
						if (d != null && File.Exists(Path.Combine(d, "journal.json")) && Journal.Load(d) is { FinishingUp: true, Doing: "the setup's command after the run" }) {
							Thread.Sleep(500);
							sw.Start();
							Commands.Send(d, "stop");
							return true;
						}
					} catch (Exception e) when (e is IOException or System.Text.Json.JsonException) {
					}
					Thread.Sleep(50);
				}
				return false;
			});
			var r = Runner.Run(new RunRequest(f.SetupFile, f.Data));
			Check(stopper.Result, "(the Stop was sent while the first command ran)");
			Equal(RunState.Finished, r.State, "the run stays finished: " + r.Verdict);
			Check(InTime(sw.Elapsed, TimeSpan.FromSeconds(25)), $"the command was not waited for to its own end (39 s): {sw.Elapsed.TotalSeconds:0.0} s");
			Check(File.Exists(marker) && File.ReadAllLines(marker).Length == 1, "the command after it still ran, once");
			var j = Journal.Load(r.Folder!);
			Check(j.Notes.Any(n => n.Contains("of Stop", StringComparison.Ordinal)), "the one that was ended is in the run's notes: " + string.Join("; ", j.Notes));
		} finally {
			Runner.HookHurry = keep;
		}
	}

	// A setup's own command is ended by Stop at once and by its limit, and one that leaves a program running behind it (which
	// holds the command's output open) never keeps the run waiting for that program
	static void T_ACommandIsEndedByStopAndByItsLimit()
	{
		var ping = Path.Combine(Environment.SystemDirectory, "ping.exe");
		using (var f = new FakeMo2()) {
			StepRegistry.Replace(new FakeStep("landscapefixer", (ctx, s) => throw new InvalidOperationException("must not run")));
			var s = f.WriteSetup(("landscapefixer", []));
			s.Root["beforeRun"] = new JsonArray($"\"{ping}\" -n 40 127.0.0.1");
			s.Save();
			var before = f.Text("modlist.txt");
			var runs = Runner.RunsDir(f.Data);
			var sw = new Stopwatch();
			var stopper = Task.Run(() => {
				for (var w = Stopwatch.StartNew(); w.Elapsed < TimeSpan.FromMinutes(5);) {
					var d = Directory.Exists(runs) ? Directory.GetDirectories(runs).FirstOrDefault() : null;
					if (d != null && File.Exists(Path.Combine(d, "log.txt"))) {
						Thread.Sleep(800);
						sw.Start();
						Commands.Send(d, "stop");
						return;
					}
					Thread.Sleep(50);
				}
			});
			var r = Runner.Run(new RunRequest(f.SetupFile, f.Data));
			stopper.Wait();
			Check(InTime(sw.Elapsed, TimeSpan.FromSeconds(20)), $"Stop ended the command after {sw.Elapsed.TotalSeconds:0.0} s, not after its 40");
			Check(r.State == RunState.Stopped && r.Verdict.Contains("Stop was pressed", StringComparison.Ordinal), "the run reads as stopped: " + r.Verdict);
			Equal(before, f.Text("modlist.txt"), "nothing changed");
		}
		using (var f = new FakeMo2()) {
			StepRegistry.Replace(new FakeStep("landscapefixer", (ctx, s) => throw new InvalidOperationException("must not run")));
			var s = f.WriteSetup(("landscapefixer", []));
			s.Root["beforeRun"] = new JsonArray($"\"{ping}\" -n 40 127.0.0.1");
			s.Save();
			var keep = Runner.HookLimit;
			Runner.HookLimit = TimeSpan.FromSeconds(2);
			try {
				var sw = Stopwatch.StartNew();
				var r = Runner.Run(new RunRequest(f.SetupFile, f.Data));
				Check(r.State == RunState.Failed && r.Verdict.Contains("did not end within 2 s", StringComparison.Ordinal), "the limit ends it, named: " + r.Verdict);
				Check(InTime(sw.Elapsed, TimeSpan.FromSeconds(38)), $"after {sw.Elapsed.TotalSeconds:0.0} s, not at its own end after 39");
			} finally {
				Runner.HookLimit = keep;
			}
		}
		using (var f = new FakeMo2()) {
			// (ping under a name of this test's own, so the copy left behind is ended by that name once the test is over)
			var leftDir = Path.Combine(Path.GetTempPath(), "Tool Runner tests", "left behind " + Guid.NewGuid().ToString("N")[..8]);
			var leftName = "left behind " + Guid.NewGuid().ToString("N")[..8] + ".exe";
			// (inside the try: a copy that fails half way still has its folder taken away)
			try {
				Directory.CreateDirectory(leftDir);
				File.Copy(ping, Path.Combine(leftDir, leftName));
				var sw = Stopwatch.StartNew();
				var stepAt = TimeSpan.Zero;
				// (told by the program itself, not by a clock: on a PC busy with a build beside the tests the run's own start took
				// 20 s, and a bound of 15 s failed it though the step never waited)
				var leftStillThere = false;
				StepRegistry.Replace(new FakeStep("landscapefixer", (ctx, s) => {
					stepAt = sw.Elapsed;
					leftStillThere = Procs.Pids(leftName).Count > 0;
				}));
				var s = f.WriteSetup(("landscapefixer", []));
				s.Root["beforeRun"] = new JsonArray($"start \"\" /b \"{Path.Combine(leftDir, leftName)}\" -n 30 127.0.0.1");
				s.Save();
				var r = Runner.Run(new RunRequest(f.SetupFile, f.Data));
				Equal(RunState.Finished, r.State, r.Verdict);
				Check(stepAt > TimeSpan.Zero && leftStillThere, $"the first step began ({stepAt.TotalSeconds:0.0} s in) while the program the command left behind still ran - never once it had ended");
			} finally {
				// each one held open first, then known by the name read through that very handle (this test's own, unique): a number
				// that went to another program after it was listed is never ended
				foreach (var pid in Procs.Pids(leftName)) {
					try {
						using var p = Process.GetProcessById(pid);
						_ = p.SafeHandle;
						if (!p.HasExited && p.ProcessName.Equals(Path.GetFileNameWithoutExtension(leftName), StringComparison.OrdinalIgnoreCase)) {
							Procs.KillWhole(p);
							p.WaitForExit(10_000);
						}
					} catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception or AggregateException) {
						// (gone already, or a child of it would not go)
					}
				}
				try {
					if (Directory.Exists(leftDir)) {
						Directory.Delete(leftDir, true);
					}
				} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
				}
			}
		}
	}

	// Packing the old outputs can be stopped (the folder whole, no half-made zip), is not begun without the room for it, says
	// what it is doing, and keeps empty folders and the files' times
	static void T_PackingCanBeStoppedAndSaysWhatItDoes()
	{
		using var f = new FakeMo2();
		var dir = Path.Combine(f.Root, "pack stop");
		var mod = Path.Combine(dir, RunUndo.OutputsFolder, "Mod");
		Directory.CreateDirectory(Path.Combine(mod, "Empty"));
		var file = Path.Combine(mod, "a.txt");
		File.WriteAllText(file, "a");
		var written = new DateTime(2020, 5, 5, 10, 20, 30, DateTimeKind.Local);
		File.SetLastWriteTime(file, written);
		var zip = Path.Combine(dir, RunUndo.OutputsZip);
		using (var stop = new CancellationTokenSource()) {
			stop.Cancel();
			Throws<OperationCanceledException>(() => RunUndo.Pack(dir, RunLog.Null, null, stop.Token), "a Stop ends the packing");
		}
		Check(!File.Exists(zip) && !File.Exists(zip + ".part") && File.ReadAllText(file) == "a", "stopped: the folder whole, no zip and no half-made one");
		var room = InGame.FreeBytes;
		InGame.FreeBytes = _ => 0;
		try {
			RunUndo.Pack(dir, RunLog.Null);
			Check(!File.Exists(zip) && File.Exists(file), "no room for the zip beside the folder: not begun");
		} finally {
			InGame.FreeBytes = room;
		}
		var said = new List<string>();
		RunUndo.Pack(dir, RunLog.Null, said.Add);
		Check(said.Count > 0 && said[0].Contains("packing the old outputs", StringComparison.Ordinal), "it says what it is doing: " + string.Join(" | ", said));
		Check(File.Exists(zip) && !Directory.Exists(Path.Combine(dir, RunUndo.OutputsFolder)), "packed, the folder gone");
		RunUndo.Unpack(dir);
		Check(Directory.Exists(Path.Combine(mod, "Empty")), "an empty folder comes back");
		Equal(written, File.GetLastWriteTime(file), "a file comes back with its time");
	}

	// A Stop in the seconds a step has just ended (Mod Organizer is being closed to tick its output): the step is on record as
	// done - never left "running" for good - the next step never starts, and the put-back ticks what was built
	static void T_AStopAsAStepEndsLeavesNoStepRunning()
	{
		using var f = new FakeMo2();
		StepRegistry.Replace(new FakeStep("landscapefixer", (ctx, s) => {
			WriteOutput(ctx, "landscapefixer", "Output A", "OutA.esp");
			Commands.Send(ctx.Journal.Folder, "stop");
			ctx.Cancel.WaitHandle.WaitOne(TimeSpan.FromMinutes(5));
			// a Mod Organizer is up at the moment the step ends (the player opened one): gone again at the next look
			var looks = 0;
			ctx.Control.RunningProbe = () => looks++ < 1;
		}));
		StepRegistry.Replace(new FakeStep("synthesis", (ctx, s) => throw new InvalidOperationException("must not run")));
		f.WriteSetup(("landscapefixer", new JsonObject { ["output_mod"] = "Output A" }), ("synthesis", []));
		var r = Runner.Run(new RunRequest(f.SetupFile, f.Data));
		Equal(RunState.Stopped, r.State, "stopped: " + r.Verdict);
		var j = Journal.Load(r.Folder!);
		Equal(StepState.Done, j.Step("landscapefixer")!.State, "the step that finished is on record as done");
		Equal(StepState.Skipped, j.Step("synthesis")!.State, "the Stop was met while its output was being ticked: the next step never began");
		Check(j.Steps.All(s => s.State != StepState.Running), "no step is left running");
		Check(ProfileOf(f).IsOn("Output A") && File.Exists(Path.Combine(f.Mods, "Output A", "new.txt")), "the put-back ticked what it built");
	}

	// the put-back after a Stop still ticks what was built when a Mod Organizer came up in between (its close there is never
	// ended by the Stop that asked for the put-back)
	static void T_ThePutBackTicksWhatWasBuiltUnderAStop()
	{
		using var f = new FakeMo2();
		f.WriteSetup(("landscapefixer", new JsonObject { ["output_mod"] = "Output A" }));
		using var stop = new CancellationTokenSource();
		stop.Cancel();
		var ctx = StepContext(f, "landscapefixer", a_cancel: stop.Token);
		try {
			ctx.Profile.SetMods([], ["Needs B", "Output B", "Output A"]);
			var snap = ctx.Profile.Snapshot();
			ctx.Journal.Built.Add("Output A");
			// closed at the put-back's first look, up when the built output is to be ticked, closed once asked to
			var looks = 0;
			ctx.Control.RunningProbe = () => ++looks == 2;
			Runner.PutBack(ctx, snap);
			Check(ProfileOf(f).IsOn("Output A"), "the built output is on");
			Check(looks >= 2, "(a Mod Organizer was met on the way)");
		} finally {
			ctx.Log.Dispose();
		}
	}

	// An old output that is no longer in the run's backup when its step fails (the backup cleared by hand): said, the mod kept
	// off and never ticked holding nothing, and the run is not held up for a put-back that can never happen
	static void T_AnOldOutputGoneFromTheBackupIsSaidAndKeptOff()
	{
		using var f = new FakeMo2();
		StepRegistry.Replace(new FakeStep("landscapefixer", (ctx, s) => {
			StepKit.ParkMod(ctx, "landscapefixer", "Output A");
			Directory.Delete(ctx.Journal.Parked.Last(p => p.Mod == "Output A").To, true);
			throw new StepFailedException("the tool crashed");
		}));
		f.WriteSetup(("landscapefixer", new JsonObject { ["output_mod"] = "Output A" }));
		var r = Runner.Run(new RunRequest(f.SetupFile, f.Data));
		Equal(RunState.Failed, r.State, "failed");
		Check(r.Verdict.Contains("except Output A", StringComparison.Ordinal) && r.Verdict.Contains("no longer in the backup", StringComparison.Ordinal), "the verdict names it: " + r.Verdict);
		Check(!ProfileOf(f).IsOn("Output A"), "the mod is off, never on holding nothing");
		var j = Journal.Load(r.Folder!);
		Check(j.Parked.Single().Lost && !j.Parked.Single().PutBack, "on record as lost, not as put back");
		Check(j.Notes.Any(n => n.Contains("could not be put back", StringComparison.Ordinal)), "and in the run's notes");
		Check(Journal.Interrupted(Runner.RunsDir(f.Data)) == null, "nothing waits for a put-back that cannot happen");
	}

	// Restore ends a cut-off step when its run died - the record's last write before the put-back - not when Restore was pressed;
	// a Mod Organizer that is gone is said in words by Restore and by Undo, never thrown
	static void T_RestoreKnowsWhenTheRunDiedAndSaysWhatIsMissing()
	{
		using var f = new FakeMo2();
		StepRegistry.Replace(new FakeStep("landscapefixer", (ctx, s) => {
			StepKit.ParkMod(ctx, "landscapefixer", "Output A");
			ctx.Journal.Pid = 999999;
			ctx.Journal.Save();
			throw new CrashForTest();
		}));
		f.WriteSetup(("landscapefixer", new JsonObject { ["output_mod"] = "Output A" }));
		try {
			RunUntilCrash(f);
		} catch (CrashForTest) {
		}
		var j = Journal.Interrupted(Runner.RunsDir(f.Data))!;
		var died = DateTime.Now.AddHours(-3);
		File.SetLastWriteTime(j.File, died);
		File.Move(f.Exe, f.Exe + ".gone");
		var missing = Runner.Restore(Journal.Load(j.Folder));
		Check(missing.State == RunState.Failed && missing.Verdict.Contains("no longer where its record says", StringComparison.Ordinal), "a Mod Organizer that is gone is said: " + missing.Verdict);
		File.Move(f.Exe + ".gone", f.Exe);
		File.SetLastWriteTime(j.File, died);
		Equal(RunState.Restored, Runner.Restore(Journal.Load(j.Folder)).State, "restored once it is back");
		var ended = Journal.Load(j.Folder).Steps.Single().Ended!.Value;
		Check(Math.Abs((ended - died).TotalMinutes) < 1, $"the cut-off step ended when the run died ({died:HH:mm}), not when Restore was pressed: {ended:HH:mm}");

		StepRegistry.Replace(new FakeStep("landscapefixer", (ctx, s) => WriteOutput(ctx, "landscapefixer", "Output A", "OutA.esp")));
		Thread.Sleep(1100);
		var done = Runner.Run(new RunRequest(f.SetupFile, f.Data));
		Equal(RunState.Finished, done.State, done.Verdict);
		File.Move(f.Exe, f.Exe + ".gone");
		try {
			var undo = Runner.Undo(Journal.Load(done.Folder!));
			Check(undo.Verdict.Contains("nothing was undone", StringComparison.Ordinal) && undo.Verdict.Contains("no longer where its record says", StringComparison.Ordinal), "Undo says it too: " + undo.Verdict);
		} finally {
			File.Move(f.Exe + ".gone", f.Exe);
		}
	}

	// one file of a failed step that will not move out of overwrite (still held by its tool) never keeps the others there
	static void T_OneHeldFileNeverKeepsTheRestInOverwrite()
	{
		using var f = new FakeMo2();
		FileStream? held = null;
		StepRegistry.Replace(new FakeStep("landscapefixer", (ctx, s) => {
			File.WriteAllText(Path.Combine(f.Overwrite, "a held.log"), "the tool's log");
			File.WriteAllText(Path.Combine(f.Overwrite, "half.nif"), "half");
			held = new FileStream(Path.Combine(f.Overwrite, "a held.log"), FileMode.Open, FileAccess.Read, FileShare.None);
			throw new StepFailedException("the tool crashed");
		}));
		f.WriteSetup(("landscapefixer", new JsonObject { ["output_mod"] = "Output A" }));
		try {
			var r = Runner.Run(new RunRequest(f.SetupFile, f.Data));
			Check(!File.Exists(Path.Combine(f.Overwrite, "half.nif")), "the file that could move left overwrite");
			Check(File.Exists(Path.Combine(f.Overwrite, "a held.log")), "(the held one is still there)");
			var j = Journal.Load(r.Folder!);
			Check(j.Notes.Any(n => n.Contains("could not be moved out", StringComparison.Ordinal) && n.Contains("a held.log", StringComparison.Ordinal)), "and the run's notes name it: " + string.Join("; ", j.Notes));
		} finally {
			held?.Dispose();
		}
	}

	// a run that has finished and is at its last chores (the setup's commands, packing the old outputs) is still the run going
	// to the window while its engine lives - Stop and the close guard reach it - and nothing to put back
	static void T_ARunAtItsLastChoresIsStillTheRunGoing()
	{
		var j = new Journal { State = RunState.Finished, FinishingUp = true, Pid = Environment.ProcessId, PidStarted = StartedUtc() };
		Check(j.Live && !j.Unfinished, "live, and nothing to put back");
		Check(ToolRunner.App.Engine.Active([j]) == j, "the window follows it as the run going");
		j.FinishingUp = false;
		Check(ToolRunner.App.Engine.Active([j]) == null, "not once its chores are done");
		j.FinishingUp = true;
		j.Pid = 999999;
		Check(ToolRunner.App.Engine.Active([j]) == null && ToolRunner.App.Engine.Interrupted([j]) == null, "an engine that died at its chores left a finished run: neither going nor to put back");
	}

	[System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)]
	static extern nint CreateWindowExW(uint a_ex, string a_class, string a_title, uint a_style, int a_x, int a_y, int a_w, int a_h, nint a_parent, nint a_menu, nint a_instance, nint a_param);

	[System.Runtime.InteropServices.DllImport("user32.dll")]
	[return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
	static extern bool DestroyWindow(nint a_hwnd);

	// a window that takes messages only: never on anyone's screen
	static nint MessageWindow(string a_text) => CreateWindowExW(0, "STATIC", a_text, 0, 0, 0, 0, 0, -3, 0, 0, 0);

	// Mod Organizer is started through Windows' management service, so it is that service's child and none of the run's (a
	// child of a job-limited process makes it fail to start the script extender). The start itself, with a command that
	// shows nothing and ends by itself: where it runs, under whom, and what a program that is not there comes to
	static void T_ADetachedStartIsNoChildOfTheProgram()
	{
		var dir = Path.Combine(Path.GetTempPath(), "Tool Runner tests", "detached " + Guid.NewGuid().ToString("N")[..8]);
		Directory.CreateDirectory(dir);
		var pid = 0;
		DateTime? startedAt = null;
		try {
			var file = Path.Combine(dir, "ran in.txt");
			var cmd = Path.Combine(Environment.SystemDirectory, "cmd.exe");
			// (it waits ten minutes: alive for as long as it is looked at, whatever this test's thread is given, and ended below by
			// the identity read the moment it started - while it lives its number is nobody else's)
			pid = Mo2Control.StartDetached($"\"{cmd}\" /c cd > \"{file}\" & ping -n 600 127.0.0.1 > nul", Environment.SystemDirectory, 0);
			startedAt = Procs.StartTime(pid);
			Check(pid > 0 && pid != Environment.ProcessId && startedAt != null, $"Windows gave the process's number: {pid}");
			var parent = Procs.Snapshot().FirstOrDefault(r => r.Pid == pid).Parent;
			// (under Wine it is started directly, see Wine.Start)
			Check(parent != 0 && parent != Environment.ProcessId || OnWine(), $"it is no child of this process (its parent: {parent})");
			using (var host = Process.GetProcessById(parent)) {
				Check(OnWine() || host.ProcessName.StartsWith("WmiPrvSE", StringComparison.OrdinalIgnoreCase), "its parent is Windows' own management host: " + host.ProcessName);
			}
			var sw = Stopwatch.StartNew();
			while (sw.Elapsed < TimeSpan.FromMinutes(5) && !(File.Exists(file) && new FileInfo(file).Length > 0)) {
				Thread.Sleep(100);
			}
			Check(File.Exists(file) && string.Equals(File.ReadAllText(file).Trim(), Environment.SystemDirectory, StringComparison.OrdinalIgnoreCase),
				"it ran in the folder it was given, with its command line whole");
			var gone = Path.Combine(dir, "no such folder", "none.exe");
			try {
				Mo2Control.StartDetached($"\"{gone}\"", dir, 0);
				Check(false, "a program that is not there is not started");
			} catch (InvalidOperationException e) {
				Check(e.Message.StartsWith("Windows could not start \"" + gone, StringComparison.Ordinal) && e.Message.Contains("(code ", StringComparison.Ordinal),
					"a program that is not there is said, with Windows' own code: " + e.Message);
			}
		} finally {
			// the command this test started, ended by its number and the start time read when it began (and its ping with it) -
			// never a program that took its number later - and waited for, then its folder
			if (pid > 0 && startedAt is { } at) {
				Procs.KillTree(pid, at);
			}
			Directory.Delete(dir, true);
		}
	}

	// A tool whose window thread hangs never holds the step that reads it: a message to it has a time limit, no answer reads as
	// no text, and the step's own clock goes on (a plain send once sat there for as long as the tool hung)
	static void T_AHungWindowNeverHoldsAStep()
	{
		var mine = MessageWindow("its log says done");
		Check(mine != 0, "(a window to ask)");
		nint hung = 0;
		using var made = new ManualResetEventSlim();
		using var letGo = new ManualResetEventSlim();
		// its own thread makes it and then never looks at a message again
		var owner = new Thread(() => {
			hung = MessageWindow("never read");
			made.Set();
			letGo.Wait();
			DestroyWindow(hung);
		}) { IsBackground = true };
		var keep = Native.SendLimitMs;
		Native.SendLimitMs = 300;
		try {
			owner.Start();
			made.Wait();
			Check(hung != 0, "(a hung window to ask)");
			var buf = Array.Empty<char>();
			Equal((17, "its log says done"), Native.ControlTail(mine, 4000, ref buf), "a window that answers is read whole");
			Equal((17, "done"), Native.ControlTail(mine, 4, ref buf), "or by its end alone");
			Check(buf.Length >= 18, "into the buffer its caller keeps");
			var sw = Stopwatch.StartNew();
			Check(!Native.TrySend(hung, Native.WM_GETTEXTLENGTH, 0, 0, out _), "a hung window gives no answer");
			Equal((0, ""), Native.ControlTail(hung, 4000, ref buf), "and reads as no text");
			Check(InTime(sw.Elapsed, TimeSpan.FromSeconds(5)), $"within the limit, not for as long as it hangs: {sw.Elapsed.TotalSeconds:0.0} s");
		} finally {
			Native.SendLimitMs = keep;
			letGo.Set();
			owner.Join(5000);
			DestroyWindow(mine);
		}
	}

	// A tool that closed (or crashed) before it showed it was done is given a short while and then said - never waited for to
	// the end of its hour; the tool clock counts the time the PC was awake
	static void T_AToolThatClosedIsNotWaitedForToItsLimit()
	{
		using var f = new FakeMo2();
		var keep = Waits.GoneGrace;
		Waits.GoneGrace = TimeSpan.FromSeconds(2);
		try {
			StepRegistry.Replace(new FakeStep("landscapefixer", (ctx, s) => {
				using var p = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"), "/c exit 0") { CreateNoWindow = true, UseShellExecute = false })!;
				p.WaitForExit(10000);
				Waits.Tool(ctx, "landscapefixer", p, TimeSpan.FromMinutes(10), () => Waits.Poll.Wait);
			}));
			f.WriteSetup(("landscapefixer", []));
			var sw = Stopwatch.StartNew();
			var r = Runner.Run(new RunRequest(f.SetupFile, f.Data));
			Check(r.State == RunState.Failed && r.Verdict.Contains("closed before it finished", StringComparison.Ordinal), "said as closed: " + r.Verdict);
			Check(InTime(sw.Elapsed, TimeSpan.FromSeconds(60)), $"after {sw.Elapsed.TotalSeconds:0.0} s, not at its ten-minute limit");
		} finally {
			Waits.GoneGrace = keep;
		}
		var awake = AwakeClock.Begin();
		Thread.Sleep(300);
		Check(awake.Elapsed > TimeSpan.FromMilliseconds(200) && InTime(awake.Elapsed, TimeSpan.FromSeconds(10)), "the awake clock runs while the PC is awake: " + awake.Elapsed);
	}

	// A tool that has finished and is slow to close never fails its step; DynDOLOD's plugins are waited for until they are
	// saved and quiet before it may be closed
	static void T_AFinishedToolSlowToCloseNeverFailsItsStep()
	{
		using var f = new FakeMo2();
		StepRegistry.Replace(new FakeStep("landscapefixer", (ctx, s) => {
			using var p = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "ping.exe"), "-n 40 127.0.0.1") { CreateNoWindow = true, UseShellExecute = false })!;
			try {
				StepKit.LetClose(ctx, "landscapefixer", p, TimeSpan.FromSeconds(3), "The tool");
			} finally {
				p.Kill();
			}
		}));
		f.WriteSetup(("landscapefixer", []));
		var r = Runner.Run(new RunRequest(f.SetupFile, f.Data));
		Equal(RunState.Finished, r.State, "the step that had finished stays finished: " + r.Verdict);
		Check(File.ReadAllText(Path.Combine(r.Folder!, "log.txt")).Contains("did not close by itself", StringComparison.Ordinal), "and the log says the tool was closed");

		var (quiet, limit) = (DynDolodStep.SaveQuiet, DynDolodStep.SaveLimit);
		DynDolodStep.SaveQuiet = TimeSpan.FromSeconds(2);
		DynDolodStep.SaveLimit = TimeSpan.FromSeconds(4);
		var ctx = StepContext(f, "landscapefixer");
		try {
			var outDir = Path.Combine(f.Root, "DynDOLOD_Output");
			Directory.CreateDirectory(outDir);
			var since = DateTime.UtcNow.AddSeconds(-1);
			Throws<StepFailedException>(() => DynDolodStep.WaitSaved(ctx, outDir, since), "plugins that never come");
			DynDolodStep.SaveLimit = TimeSpan.FromSeconds(30);
			// (on a PC busy with a build this writer itself may pause longer than the wait's quiet time: such a round says nothing)
			for (var round = 1; ; ++round) {
				foreach (var old in Directory.GetFiles(outDir)) {
					File.Delete(old);
				}
				var sw = Stopwatch.StartNew();
				List<TimeSpan> writes = [];
				var saving = Task.Run(() => {
					foreach (var (pause, name) in new[] { (300, "DynDOLOD.esm"), (500, "DynDOLOD.esp"), (1200, "Occlusion.esp") }) {
						Thread.Sleep(pause);
						File.WriteAllText(Path.Combine(outDir, name), name);
						writes.Add(sw.Elapsed);
					}
				});
				DynDolodStep.WaitSaved(ctx, outDir, since);
				var saved = sw.Elapsed;
				saving.Wait();
				if (writes[2] - writes[1] > TimeSpan.FromSeconds(1.5) && round < 6) {
					continue;
				}
				Check(saved - writes[2] >= TimeSpan.FromSeconds(1.5), $"the last plugin was waited for, and they stood unchanged first: saved at {saved.TotalSeconds:0.0} s, writes at {string.Join(", ", writes.Select(w => $"{w.TotalSeconds:0.0}"))} s");
				break;
			}
		} finally {
			(DynDolodStep.SaveQuiet, DynDolodStep.SaveLimit) = (quiet, limit);
			ctx.Log.Dispose();
		}
	}

	// a command-line tool is one of the run's own processes (Stop's sweep), and its last line is read
	// before its output is judged (a finished tool's "Done" line was once missed in the moment it ended)
	static void T_ACommandLineToolIsTheRunsOwnAndItsLastLineIsRead()
	{
		using var f = new FakeMo2();
		f.WriteSetup(("landscapefixer", []));
		var ctx = StepContext(f, "landscapefixer");
		try {
			var cmd = Path.Combine(Environment.SystemDirectory, "cmd.exe");
			for (var i = 0; i < 3; ++i) {
				var outFile = Path.Combine(f.Root, $"tool output {i}.txt");
				var (code, text) = ToolRunner.Steps.Cli.Run(ctx, "landscapefixer", cmd, ["/c", "echo working& echo Done in 2.3 min"], TimeSpan.FromMinutes(1), outFile);
				Equal(0, code, "its exit code");
				Check(text.Contains("Done in 2.3 min", StringComparison.Ordinal), $"round {i}: its last line is in what it said: {text}");
				Check(File.ReadAllText(outFile).Contains("working", StringComparison.Ordinal), "and its output is kept in the run's folder");
			}
			Equal(3, ctx.Control.Started.Count, "each start is on record as the run's own");
		} finally {
			ctx.Log.Dispose();
		}
	}

	// one that goes on past its step's limit is ended with what it started, the step says so, and what it printed until then is kept;
	// a Stop in the middle of it ends both as well
	static void T_ACommandLineToolPastItsLimitEndsWithWhatItStarted()
	{
		using var f = new FakeMo2();
		f.WriteSetup(("landscapefixer", []));
		var under = "under it " + Guid.NewGuid().ToString("N")[..8] + ".exe";
		File.Copy(Path.Combine(Environment.SystemDirectory, "ping.exe"), Path.Combine(f.Root, under));
		var file = Path.Combine(f.Root, "run.cmd");
		File.WriteAllLines(file, ["@echo begun", $"@\"%~dp0{under}\" -n 600 127.0.0.1"]);
		foreach (var stop in new[] { false, true }) {
			using var cancel = new CancellationTokenSource();
			using var over = new CancellationTokenSource();
			var ctx = StepContext(f, "landscapefixer", a_cancel: cancel.Token);
			var outFile = Path.Combine(f.Root, $"output {stop}.txt");
			var limit = TimeSpan.FromSeconds(stop ? 300 : 15);
			var seen = 0;
			var watch = Task.Run(() => {
				for (; !over.IsCancellationRequested; Thread.Sleep(50)) {
					if (Procs.Pids(under).Count > 0 && Interlocked.Exchange(ref seen, 1) == 0 && stop) {
						cancel.Cancel();
					}
				}
			});
			try {
				void Go() => ToolRunner.Steps.Cli.Run(ctx, "landscapefixer", Path.Combine(Environment.SystemDirectory, "cmd.exe"), ["/d", "/c", file], limit, outFile);
				var sw = Stopwatch.StartNew();
				if (stop) {
					Thrown<OperationCanceledException>(Go, "a Stop ends it");
				} else {
					var said = Thrown<StepFailedException>(Go, "its limit ends it").Message;
					Check(said.Contains("minute limit", StringComparison.Ordinal) && said.Contains(StepCatalog.Name("landscapefixer"), StringComparison.Ordinal), "the step and its limit are named: " + said);
					Check(sw.Elapsed >= limit, $"not before its limit: {sw.Elapsed.TotalSeconds:0.0} s");
				}
				Check(InTime(sw.Elapsed, TimeSpan.FromSeconds(120)), $"long before it would have ended by itself: {sw.Elapsed.TotalSeconds:0.0} s");
				Equal(1, Volatile.Read(ref seen), "(the program it started was at work)");
				Check(ctx.Control.Started.Count > 0 && !ctx.Control.Started.Any(Procs.Alive), "the tool is gone");
				Equal(0, Procs.Pids(under).Count, "and the program it had started");
				Check(Files.ReadSharedText(outFile).Contains("begun", StringComparison.Ordinal), "what it printed until then is kept");
			} finally {
				over.Cancel();
				watch.Wait();
				ctx.Control.ReleaseOwned();
				ctx.Log.Dispose();
			}
		}
	}

	// Mod Organizer keeps plugins.txt in the PC's own code page and loadorder.txt as UTF-8: a plugin whose name has an accent is
	// read by its real name and keeps its line byte for byte when the file is written again (written as UTF-8 its line named no
	// file any more, and Mod Organizer listed the plugin as new: unticked, at the end of the load order)
	static void T_PluginNamesWithAnAccentKeepTheirLines()
	{
		using var f = new FakeMo2();
		var ansi = Files.AnsiEncoding;
		const string Name = "Übersetzung - Größe.esp";
		if (ansi.GetString(ansi.GetBytes(Name)) != Name) {
			throw new NotNowException("this PC's own code page cannot write the name");
		}
		var pluginsTxt = Path.Combine(f.ProfileDir, "plugins.txt");
		var loadOrder = Path.Combine(f.ProfileDir, "loadorder.txt");
		File.WriteAllBytes(pluginsTxt, [.. File.ReadAllBytes(pluginsTxt), .. ansi.GetBytes("*" + Name + "\r\n")]);
		File.WriteAllBytes(loadOrder, [.. File.ReadAllBytes(loadOrder), .. new UTF8Encoding(false).GetBytes(Name + "\r\n")]);
		var before = File.ReadAllBytes(pluginsTxt);
		var p = ProfileOf(f);
		Check(p.ActivePlugins().Contains(Name), "read by its real name: " + string.Join(", ", p.ActivePlugins()));
		p.DeactivatePlugins(["Output A"]);
		Check(!p.ActivePlugins().Contains("OutA.esp") && p.ActivePlugins().Contains(Name), "(the file was written again, another plugin unticked)");
		Check(File.ReadAllBytes(pluginsTxt).AsSpan().IndexOf(ansi.GetBytes("*" + Name + "\r\n")) >= 0, "its line is as Mod Organizer wrote it, byte for byte");
		p.ActivatePlugins(["Output A"]);
		Check(File.ReadAllBytes(pluginsTxt).AsSpan().SequenceEqual(before), "ticked again, the whole file is as it was, byte for byte");
		// a copy of the file kept for a put-back is read as the file itself: the same names, the same ticks, blanks round a line
		// taken off in both
		File.WriteAllBytes(pluginsTxt, [.. before, .. ansi.GetBytes("  *Spaced.esp \r\n")]);
		var live = p.PluginMarks();
		var kept = Profile.MarksOf(p.Snapshot());
		Check(live.Count == kept.Count && live.All(kv => kept.TryGetValue(kv.Key, out var on) && on == kv.Value),
			"the kept copy gives the same ticks as the file: " + string.Join(", ", kept.Select(kv => kv.Key + "=" + kv.Value)));
		Check(kept.TryGetValue(Name, out var accented) && accented && kept.TryGetValue("Spaced.esp", out var spaced) && spaced && p.ActivePlugins().Contains("Spaced.esp"),
			"by their real names, the accented one and the one with blanks round it");
		File.WriteAllBytes(pluginsTxt, before);
		// a plugin new to both files: both are written again, each in its own way
		f.Mod("Fresh", ("Fresh.esp", false, []));
		p.ActivatePlugins(["Fresh"]);
		var plugins = File.ReadAllBytes(pluginsTxt);
		Check(plugins.AsSpan().IndexOf(ansi.GetBytes("*" + Name + "\r\n")) >= 0 && plugins.AsSpan().IndexOf("*Fresh.esp"u8) >= 0, "plugins.txt: the new plugin ticked, the accented one as it was");
		var order = File.ReadAllBytes(loadOrder);
		Check(order.AsSpan().IndexOf(new UTF8Encoding(false).GetBytes(Name + "\r\n")) >= 0 && order.AsSpan().IndexOf("Fresh.esp"u8) >= 0, "loadorder.txt: the new plugin listed, the accented one still UTF-8");
	}

	// Mod Organizer's settings file as Qt writes it: a character it will not write plainly is \x and its number, as many hex
	// digits as follow; the game's folder is UTF-8 bytes in a byte array. Read that way, and written that way when a tool is added
	static void T_QtEscapesAreReadAndWrittenAsQtDoes()
	{
		var ini = Mo2Instance.ReadQtIni("""
			[General]
			gamePath=@ByteArray(D:\\Jeux\\Skyrim \xc3\x89\x64ition)
			[customExecutables]
			1\binary=D:/Outils/Mod\xe9s/x.exe
			1\title=\x436\x43e\x434 tool
			1\arguments=-o:\"D:\\LOD\\\" a\tb
			""");
		Equal(@"D:\Jeux\Skyrim Édition", ini["General"]["gamePath"], "the game's folder with an accent (UTF-8 bytes, the letter after them escaped too)");
		Equal("D:/Outils/Modés/x.exe", ini["customExecutables"]["1\\binary"], "a tool's path with an accent");
		Equal("жод tool", ini["customExecutables"]["1\\title"], "letters outside Latin");
		Equal("-o:\"D:\\LOD\\\" a\tb", ini["customExecutables"]["1\\arguments"], "quotes, backslashes and a tab");
		foreach (var value in new[] { "D:/Outils/Modés/décor.exe", "D:/ж/a b.exe", "a\"b\\c", "x,y; z=1", "plain" }) {
			var written = ToolFinder.QtText(value);
			Check(written.All(c => c is >= ' ' and <= '~'), "written in plain ASCII: " + written);
			Equal(value, Mo2Instance.ReadQtIni("[s]\nk=" + written)["s"]["k"], "and read back as it was");
		}
		Equal(@"D:/Outils/Mod\xe9s/d\xe9\x63or.exe", ToolFinder.QtText("D:/Outils/Modés/décor.exe"), "the letter after an escape is escaped when it is a hex digit");
	}

	// the GOG copy is known by what it ships, never by the word in a folder's name
	static void T_AGogGameIsKnownByItsFilesNotItsFolder()
	{
		using var f = new FakeMo2(a_deeper: "GOG Games");
		var setup = f.WriteSetup(("landscapefixer", []));
		var mo2 = Mo2Instance.Load(f.Exe, f.Instance);
		Check(mo2.GameDir.Contains("GOG", StringComparison.Ordinal), "(the game stands in a folder named GOG)");
		Check(!InGame.SkseLogs(setup, mo2).Contains("Special Edition GOG", StringComparison.Ordinal), "its SKSE logs are not looked for in the GOG folder");
		Check(!InGame.SavesDir(ProfileOf(f)).Contains("Special Edition GOG", StringComparison.Ordinal), "nor its saves");
		File.WriteAllText(Path.Combine(f.Game, "Galaxy64.dll"), "");
		Check(InGame.SavesDir(ProfileOf(f)).Contains("Special Edition GOG", StringComparison.Ordinal), "a copy that ships GOG's own library reads the GOG folder");
	}

	// FasterNGIO's wrapper reaches a program in a folder with an accent and a non-Latin letter, and only its own last line is
	// the end of the run
	static void T_TheGrassWrapperReadsAnyPathAndItsOwnLastLine()
	{
		using var f = new FakeMo2();
		var work = Path.Combine(Path.GetTempPath(), "trwrap" + Guid.NewGuid().ToString("N")[..8]);
		Directory.CreateDirectory(work);
		try {
			// a stand-in program in the odd folder: Windows' own command processor under another name
			var exe = Path.Combine(f.Root, "outil modé ж.exe");
			File.Copy(Path.Combine(Environment.SystemDirectory, "cmd.exe"), exe);
			var outFile = Path.Combine(work, "output.txt");
			var wrapper = Path.Combine(work, "run.cmd");
			Files.WriteAtomic(wrapper, GrassStep.WrapperText(exe, "/c echo it ran", outFile), new UTF8Encoding(false));
			using (var p = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"), "/c \"" + wrapper + "\"") { CreateNoWindow = true, UseShellExecute = false })!) {
				Check(p.WaitForExit(300_000), "(the wrapper ended)");
			}
			var said = Files.ReadSharedText(outFile);
			Equal("0", GrassStep.WrapperExit(said), "the program in the odd folder was found and ran: " + said);
			Check(said.Contains("it ran", StringComparison.Ordinal), "and what it printed is kept");
		} finally {
			Directory.Delete(work, true);
		}
		Equal<string?>(null, GrassStep.WrapperExit("started\r\nworker 3 ended with exit code 0, going on\r\n"), "the words in a line of the tool's own are not the end");
		Equal("-1073741819", GrassStep.WrapperExit("started\r\nworking\r\nexit code -1073741819 \r\n"), "the wrapper's own last line is, with its number");
	}

	// the stage's tabs and the log's boxes stand on one line while both fit with a gap, else the boxes go under the tabs
	static void T_TheTabsLineBreaksOnlyWhenItMust()
	{
		Check(ToolRunner.App.TabsLine.OneLine(200, 190, 398), "both fit exactly, the gap between them");
		Check(!ToolRunner.App.TabsLine.OneLine(200, 190, 397), "a hair too little: two lines, nothing over the other");
		Check(ToolRunner.App.TabsLine.OneLine(500, 0, 397), "no boxes: one line however wide the tabs are");
	}

	// a command typed in a command prompt with its answer sent to a file, or on to another program: the console the program joins
	// takes nothing of it
	static void T_ACommandsAnswerGoesWhereItIsSent()
	{
		var exe = Path.Combine(AppContext.BaseDirectory, "Tool Runner.exe");
		Check(File.Exists(exe), "the program stands beside its tests");
		// (Wine's cmd keeps what goes through a "|" in a file in the temporary folder and loses it where that has a space in its path)
		var dir = Path.Combine(Path.GetTempPath(), OnWine() ? "ToolRunnerTests" : "Tool Runner tests", "answers-" + Guid.NewGuid().ToString("N")[..8]);
		Directory.CreateDirectory(dir);
		// The program started here takes the tests' own data folder beside it, never the player's in Windows' app-data folder:
		// a program that stands in the temporary folder keeps its data there instead, so the temporary folder it is given is
		// one of this test's (the tests run from a build in the temporary folder too). Proven after: that folder is as it was
		var appData = new DirectoryInfo(ToolRunner.App.AppPaths.AppDataFolder);
		string AppDataNow() => appData.Exists ? string.Join("|", appData.EnumerateFileSystemInfos("*", SearchOption.AllDirectories).Select(i => i.FullName + "@" + i.LastWriteTimeUtc.Ticks).Order(StringComparer.Ordinal)) : "none";
		var appDataBefore = AppDataNow();
		try {
			string At(string a_name) => Path.Combine(dir, a_name);
			Directory.CreateDirectory(At("temp"));
			void Typed(string a_line)
			{
				File.WriteAllText(At("typed.cmd"), "@echo off\r\n" + a_line + "\r\n", new System.Text.UTF8Encoding(false));
				var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"), $"/d /c \"\"{At("typed.cmd")}\"\"") { UseShellExecute = false, CreateNoWindow = true };
				psi.Environment["TEMP"] = psi.Environment["TMP"] = At("temp");
				using var p = Process.Start(psi)!;
				if (!p.WaitForExit(300_000)) {
					// (what it started holds the files it was sent to: ended and waited for, or the folder could not go)
					Procs.KillWhole(p);
					p.WaitForExit(10000);
					Check(false, "the command ends");
				}
			}
			Typed($"\"{exe}\" --help > \"{At("help.txt")}\"");
			Check(File.ReadAllText(At("help.txt")).Contains("dryrun", StringComparison.Ordinal), "the answer is in the file");
			Typed($"\"{exe}\" nosuchcommand > \"{At("out.txt")}\" 2> \"{At("err.txt")}\"");
			Check(File.ReadAllText(At("out.txt")).Contains("nosuchcommand", StringComparison.Ordinal) && File.ReadAllText(At("err.txt")) == "", "a slip is said there too, with the errors sent elsewhere");
			Typed($"\"{exe}\" --help | %SystemRoot%\\System32\\find.exe \"dryrun\" > \"{At("piped.txt")}\"");
			Check(File.ReadAllText(At("piped.txt")).Contains("dryrun", StringComparison.Ordinal), "another program reads the answer");
			File.WriteAllText(At("asked.txt"), "{\"jsonrpc\":\"2.0\",\"id\":7,\"method\":\"ping\"}\n", new System.Text.UTF8Encoding(false));
			Typed($"\"{exe}\" mcp < \"{At("asked.txt")}\" > \"{At("answered.txt")}\"");
			Check(File.ReadAllText(At("answered.txt")).Contains("\"id\":7", StringComparison.Ordinal), "and what is sent to it is read: " + File.ReadAllText(At("answered.txt")));
			appData.Refresh();
			Check(AppDataNow() == appDataBefore, "the player's own data in Windows' app-data folder is untouched by the program started here");
		} finally {
			Directory.Delete(dir, true);
		}
	}

	// one beat of the run's watch for boxes while no box is there: it comes every three seconds for as long as a run goes
	static void T_ABeatOfTheBoxWatchIsCheap()
	{
		using var f = new FakeMo2();
		using var log = new RunLog(Path.Combine(f.Data, "beat log"));
		var control = new Mo2Control(Mo2Instance.Load(f.Exe, f.Instance), "Test", log);
		using var tool = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "ping.exe"), "-n 60 127.0.0.1") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true })!;
		try {
			control.Started.Add(tool.Id);
			var family = new RunWindows.Family();
			var reader = new RunWindows.Reader();
			var took = new List<double>();
			// what a beat costs is the processor time it takes, not how long it waited for a turn on a PC busy with other work (a
			// game and a build beside these tests made the same beat take three times as long by the clock)
			var me = Process.GetCurrentProcess();
			var cpu0 = me.TotalProcessorTime;
			for (var i = 0; i < 60; ++i) {
				var sw = Stopwatch.StartNew();
				control.Started.Sweep();
				var open = reader.Boxes(family.Now(control.RunProcesses(), control.Started.Contains, control.Started.Owned()));
				took.Add(sw.Elapsed.TotalMilliseconds);
				Equal(0, open.Count, "no box is there");
			}
			var middle = took.Order().ElementAt(took.Count / 2);
			me.Refresh();
			var spent = (me.TotalProcessorTime - cpu0).TotalMilliseconds / took.Count;
			Console.WriteLine($"      a beat with one program of the run and no box: {middle:0.0} ms (the middle of {took.Count}; the first {took[0]:0.0} ms)");
			Console.WriteLine($"      the processor time a beat takes: {spent:0.0} ms");
			Check(spent < 100, $"a beat is a small part of its three seconds ({spent:0.0} ms of processor time; {middle:0.0} ms by the clock)");
		} finally {
			Procs.End(tool);
			control.ReleaseOwned();
		}
	}
}
