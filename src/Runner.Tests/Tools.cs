// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json.Nodes;
using ToolRunner;
using ToolRunner.Steps;

namespace ToolRunner.Tests;

// The tools' steps, each through every way it can go
public static partial class Program
{
	// a command whose program path is quoted (a path with spaces) runs as written - cmd's own quoting, not Windows' escaping
	// (a real run's after-run command failed with '\"C:\...python.exe\"' is not recognized)
	static void T_CommandWithAQuotedPathRuns()
	{
		using var f = new FakeMo2();
		StepRegistry.Replace(new FakeStep("landscapefixer", (ctx, s) => { }));
		var s = f.WriteSetup(("landscapefixer", []));
		var flag = Path.Combine(f.Root, "after ran.txt");
		var cmd = Path.Combine(Environment.SystemDirectory, "cmd.exe");
		s.Root["beforeRun"] = new JsonArray($"\"{cmd}\" /c exit 0");
		s.Root["afterRun"] = new JsonArray($"\"{cmd}\" /c echo ok> \"{flag}\"");
		s.Save();
		var r = Runner.Run(new RunRequest(f.SetupFile, f.Data));
		Equal(RunState.Finished, r.State, r.Verdict);
		Check(File.Exists(flag), "the after-run command with quoted paths ran");
	}

	// a tool driven through its window whose window never changes is idle, whatever CPU its window uses drawing itself - the
	// step fails naming what the window shows (Synthesis sat on its main screen 4 min, its window using CPU)
	static void T_AWindowThatNeverChangesIsIdle()
	{
		using var f = new FakeMo2();
		Waits.IdleForTests = TimeSpan.FromSeconds(8);
		try {
			StepRegistry.Replace(new FakeStep("landscapefixer", (ctx, s) => {
				using var p = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "ping.exe"), "-n 60 127.0.0.1") { CreateNoWindow = true, UseShellExecute = false })!;
				try {
					Waits.Tool(ctx, "landscapefixer", p, TimeSpan.FromMinutes(2), () => Waits.Poll.Wait, a_progress: () => "SYNTHESIS  Run");
				} finally {
					p.Kill();
				}
			}));
			f.WriteSetup(("landscapefixer", []));
			var sw = Stopwatch.StartNew();
			var r = Runner.Run(new RunRequest(f.SetupFile, f.Data));
			Equal(RunState.Failed, r.State, r.Verdict);
			Check(r.Verdict.Contains("sat idle", StringComparison.Ordinal) && r.Verdict.Contains("SYNTHESIS  Run", StringComparison.Ordinal), "named, with the window's text: " + r.Verdict);
			// (late, the run's own log says where the time went)
			Check(InTime(sw.Elapsed, TimeSpan.FromSeconds(40)), $"within the idle limit, not the deadline: {sw.Elapsed}, {(r.Folder == null ? "no log" : File.ReadAllText(Path.Combine(r.Folder, "log.txt")).ReplaceLineEndings(" | "))}");
		} finally {
			Waits.IdleForTests = null;
		}
	}

	// a Synthesis patcher that failed is named off Synthesis's own log once its run ends (a patcher
	// could not write a compressed record, no Synthesis.esp, and the step only said "sat idle")
	static void T_SynthesisPatcherFailureIsNamed()
	{
		const string head = """
			2026-10-27 16:04:36.640 -04:00 [INF] [T16] ================= Starting Patcher Example Patcher Run =================
			2026-10-27 16:04:44.387 -04:00 [INF] [T34] Writing to output: C:\Temp\Synthesis.esp
			2026-10-27 16:04:45.899 -04:00 [ERR] [T35] System.NotImplementedException: Writing with compression enabled is not currently supported.
			2026-10-27 16:04:45.907 -04:00 [ERR] [T35] Error while running:
			""";
		Equal<string?>(null, SynthesisStep.Failure(head), "still running: not judged yet");
		var why = SynthesisStep.Failure(head + "2026-10-27 16:04:45.911 -04:00 [INF] [T2] Finished patcher run\n");
		Check(why != null && why.Contains("\"Example Patcher\"", StringComparison.Ordinal) && why.Contains("compression", StringComparison.Ordinal), "patcher and reason named: " + why);
		Equal<string?>(null, SynthesisStep.Failure("[INF] [T2] Starting Patcher A Run\n[INF] [T2] Finished patcher run\n"), "a clean run is no failure");
		// an error of its start-up is none of the run's (0.37.1's own words): not told of a run that went well, never in the place
		// of the one that ended it - and all there is to tell of a run that started nothing
		const string startUp = "2026-12-24 07:36:55.640 +00:00 [ERR] [T2] Could not locate data folder: Could not automatically locate Data folder.  Run game once to properly register things.\n";
		const string end = "2026-12-24 07:37:11.911 +00:00 [INF] [T2] Finished patcher run\n";
		Equal<string?>(null, SynthesisStep.Failure(startUp + "[INF] [T9] ================= Starting Group Run: Synthesis =================\n[INF] [T9] ================= Starting Patcher A Run =================\n" + end), "a run that went well after it");
		Check(SynthesisStep.Failure(startUp + head + end) is { } real && real.Contains("compression", StringComparison.Ordinal), "the run's own error");
		Check(SynthesisStep.Failure(startUp + end) is { } early && early.Contains("Could not locate data folder", StringComparison.Ordinal), "a run that started nothing");
	}

	// Synthesis's log is judged by what each look added to it, as its whole text would be: it grows to megabytes in a long
	// run, and was read and searched whole every two seconds
	static void T_ASynthesisLogIsJudgedAsItGrows()
	{
		var noise = string.Concat(Enumerable.Range(0, 3000).Select(i => $"2026-10-27 16:04:{i % 60:00}.000 -04:00 [INF] [T{i % 9}] Patched record {i}\r\n"));
		const string first = "2026-10-27 16:04:36.640 -04:00 [INF] [T16] ================= Starting Patcher First Run =================\r\n";
		const string second = "2026-10-27 16:05:36.640 -04:00 [INF] [T16] ================= Starting Patcher Second Patcher Run =================\r\n";
		const string third = "2026-10-27 16:06:36.640 -04:00 [INF] [T16] ================= Starting Patcher Third Run =================\r\n";
		const string finished = "2026-10-27 16:07:45.911 -04:00 [INF] [T2] Finished patcher run\r\n";
		var failed = first + noise + second + noise +
			"2026-10-27 16:05:45.899 -04:00 [ERR] [T35] System.NotImplementedException: Writing with compression enabled is not currently supported.\r\n" +
			"2026-10-27 16:05:45.907 -04:00 [ERR] [T35] Error while running:\r\n" + third + noise +
			"2026-10-27 16:06:45.899 -04:00 [ERR] [T35] a later error\r\n" + finished;
		var clean = first + noise + second + noise + finished;
		foreach (var (name, log) in new[] { ("a patcher that failed", failed), ("a clean run", clean), ("a run still going", first + noise + second), ("a log's last line without its end", failed.TrimEnd()) }) {
			// fed as it grows: in pieces that end anywhere, the last line not yet whole at some looks
			var digest = new SynthesisStep.LogDigest();
			var whole = "";
			for (var at = 0; at < log.Length; at += 7919) {
				var piece = log[at..Math.Min(log.Length, at + 7919)];
				var before = whole.Length - (whole.LastIndexOf('\n') + 1);
				whole += piece;
				var from = whole.Length - piece.Length - before;
				var end = whole.LastIndexOf('\n') + 1;
				if (end > from) {
					digest.Take(whole[from..end]);
				}
				Equal(SynthesisStep.Failure(whole), digest.FailureWith(whole[end..]), $"{name}, {whole.Length} letters in: judged by what was added as by the whole log");
			}
			digest.Restart();
			Equal<string?>(null, digest.Failure, $"{name}: a log begun anew is judged anew");
		}
		var why = SynthesisStep.Failure(failed);
		Check(why != null && why.Contains("\"Second Patcher\"", StringComparison.Ordinal) && why.Contains("compression", StringComparison.Ordinal) && !why.Contains("later", StringComparison.Ordinal),
			"the first error, and the patcher that had started when it came: " + why);
		Equal(why, SynthesisStep.Failure(failed.TrimEnd()), "the same of a log whose last line has no end yet");
		Equal<string?>(null, SynthesisStep.Failure(clean), "a clean run is no failure");
		Equal<string?>(null, SynthesisStep.Failure(first + noise + second), "a run still going is not judged");
	}

	// seen in a real run: a window being destroyed answers UI Automation with a raw COM error - a "gone" element, never
	// a failed step
	static void T_AWindowGoingAwayIsNotAFailure()
	{
		Check(Uia.Gone(new System.Runtime.InteropServices.COMException("Catastrophic failure", unchecked((int)0x8000FFFF))), "E_UNEXPECTED = gone");
		Check(Uia.Gone(new System.Runtime.InteropServices.COMException("RPC call failed and did not execute.", unchecked((int)0x800706BF))), "RPC_S_CALL_FAILED_DNE (seen under Wine) = gone");
		Check(Uia.Gone(new System.Windows.Automation.ElementNotAvailableException()), "not available = gone");
		Check(Uia.Gone(new System.Runtime.InteropServices.COMException("Operation timed out.", unchecked((int)0x80131505))) && Uia.Gone(new TimeoutException()), "no answer in time: nothing learned, asked again");
		// (a button of a tool that has no time to answer is not grey: a job read as begun by that was called over at the next look)
		Equal<bool?>(null, Uia.Answered(() => throw new TimeoutException()), "no answer");
		Equal<bool?>(false, Uia.Answered(() => throw new System.Windows.Automation.ElementNotAvailableException()), "gone: nothing to press");
		Check(Uia.Answered(() => true) == true && Uia.Answered(() => false) == false, "and what it says, when it says something");
		Check(!Uia.Gone(new System.Runtime.InteropServices.COMException("Unspecified error", unchecked((int)0x80004005))), "E_FAIL is a real fault");
		Check(!Uia.Gone(new InvalidOperationException()), "anything else is a real fault");
	}

	// seen in a real run: xLODGen wrote where MO2's entry for it said (-o:), not into the step's output folder
	static void T_XLodGenWritesWhereTheStepSays()
	{
		var mo2Args = Mo2Instance.Unescape(@"-o:\""E:\\Tools\\Old Scratch\\Terrain LOD\"" -sse");
		Equal(@"-o:""E:\Tools\Old Scratch\Terrain LOD"" -sse", mo2Args, "MO2's ini escaping undone");
		Equal(@"-o:""C:\New\Terrain LOD"" -sse", XLodGenStep.WithOutput(mo2Args, @"C:\New\Terrain LOD\"), "an -o: there is replaced");
		Equal(@"-sse -o:""C:\New""", XLodGenStep.WithOutput("-sse -o:C:\\Old", @"C:\New"), "an unquoted one too");
		Equal(@"-o:""C:\New"" -sse", XLodGenStep.WithOutput("-sse", @"C:\New"), "none there: put first");
		// (each as Windows parts a command line, and the tool's own reading of its switches: read in xEdit's source)
		foreach (var theirs in new[] { @"""-o:C:\My Output\x""", @"-o:""C:\My Output\""", @"/O:""C:\My Output""", @"-o:C:\""My Output""\x", @"-o:", @"""-o:C:\My Output" }) {
			Equal(@"-sse -o:""C:\New One""", XLodGenStep.WithOutput("-sse " + theirs, @"C:\New One"), "one written like " + theirs);
		}
		Equal(@"-o:""C:\New"" -script:""C:\my -o:x.pas""", XLodGenStep.WithOutput(@"-script:""C:\my -o:x.pas""", @"C:\New"), "none that only stands in another's name");
		Equal(@"""-d:E:\My Game\Data"" ""-sse""", XLodGenStep.WithData(@"""-d:E:\My Game\Data"" ""-sse""", @"C:\Game"), "a data folder and a game in quotes as a whole stay");
		Equal(@"-o:""C:\New""", XLodGenStep.WithOutput("", @"C:\New"), "no arguments at all");
		Equal(@"-sse -d:""C:\Game Copy\Data""", XLodGenStep.WithData("-sse", @"C:\Game Copy"), "the game Mod Organizer runs named");
		Equal(@"-sse -d:""E:\Mine""", XLodGenStep.WithData(@"-sse -d:""E:\Mine""", @"C:\Game Copy"), "a data folder the player set stays");
		Equal(@"-o:""C:\New"" -sse -d:""C:\Game\Data""", XLodGenStep.Arguments("-sse", @"-o:""E:\Old"" -tes5", @"C:\New", @"C:\Game"), "the setup's own arguments in place of the entry's, with the step's output folder");
		Equal(@"-o:""C:\New"" -tes5 -d:""C:\Game\Data""", XLodGenStep.Arguments(null, @"-o:""E:\Old"" -tes5", @"C:\New", @"C:\Game"), "none of its own: the entry's, its -o: replaced");
		Equal(@"-o:""C:\New"" -sse -d:""C:\Game\Data""", XLodGenStep.Arguments(null, null, @"C:\New", @"C:\Game"), "no arguments anywhere: Skyrim Special Edition named, or the tool starts for Fallout 4");
		Equal(@"-d:""E:\Mine -sse"" -sse", XLodGenStep.WithData(@"-d:""E:\Mine -sse""", @"C:\Game"), "a folder's name is no game");
		Equal(@"/TES5VR -d:""C:\Game\Data""", XLodGenStep.WithData("/TES5VR", @"C:\Game"), "a game the player named stays, however it is written");
		// (as measured: a load that failed at once, its log of 688 letters beside a hidden help page of 11,210)
		Check(XLodGenStep.IsLog(true, 688, false, 11210) && !XLodGenStep.IsLog(false, 11210, true, 688), "the shown box is the log, however long a hidden help page is");
		Check(XLodGenStep.IsLog(false, 11210, false, 688) && XLodGenStep.IsLog(false, 1, false, 0), "with none shown, the fullest");
		Check(!XLodGenStep.IsLog(true, 0, false, 11210) && !XLodGenStep.IsLog(true, 688, true, 688), "never an empty one, and the first of two alike");
	}

	// seen in a real run: xLODGen had moved its output into its own mod, so ACMOS read an empty scratch folder
	// ("Invalid Path to LOD") - ACMOS paints the terrain LOD wherever it is
	static void T_AcmosFindsTheTerrainLodWhereItIs()
	{
		var dir = Path.Combine(Path.GetTempPath(), "Tool Runner test acmos " + Guid.NewGuid().ToString("N"));
		var scratch = Path.Combine(dir, "Terrain LOD");
		var mod = Path.Combine(dir, "mods", "SSELODGen_Output - X");
		try {
			Equal(null, AcmosStep.LodFolder(scratch, mod), "neither holds terrain LOD");
			Directory.CreateDirectory(Path.Combine(mod, "textures", "terrain", "tamriel"));
			File.WriteAllText(Path.Combine(mod, "textures", "terrain", "tamriel", "a.dds"), "x");
			Directory.CreateDirectory(scratch);
			Equal(mod, AcmosStep.LodFolder(scratch + "\\", mod + "\\"), "an empty scratch: the mod xLODGen moved it into");
			Directory.CreateDirectory(Path.Combine(scratch, "textures", "terrain"));
			File.WriteAllText(Path.Combine(scratch, "textures", "terrain", "readme.txt"), "x");
			Equal(mod, AcmosStep.LodFolder(scratch, mod), "a stray file in the scratch is no terrain LOD");
			File.WriteAllText(Path.Combine(scratch, "textures", "terrain", "b.dds"), "x");
			Equal(scratch, AcmosStep.LodFolder(scratch, mod), "the scratch folder first when it holds the LOD");
			// what stands between quote marks on ACMOS's command line holds none itself
			Equal<string?>(null, AcmosStep.QuoteIn("Paths Only", scratch, null), "a road set and a folder as they are");
			Check(AcmosStep.QuoteIn("Paths Only", "Roads\" -o:\"C:\\Somewhere else") is { } quoted && RunnerErrors.Find(quoted)?.Code == "TR-318",
				"a setting that would end its quote early and pass ACMOS arguments of its own is refused, with what to do");
			// a folder a run empties into its backup is never a whole drive, nor a folder the player or Windows keeps other things in
			var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
			if (home != "") {
				Equal<string?>("a drive as a whole", StepKit.KeptFolder(Path.GetPathRoot(home)!), "a drive's own root");
				Equal<string?>("the user folder", StepKit.KeptFolder(home + "\\"), "the player's own folder");
				Check(StepKit.KeptFolder(Path.GetDirectoryName(home)!) != null, "a folder that holds it");
				Equal<string?>("the Downloads folder", StepKit.KeptFolder(Path.Combine(home, "downloads")), "their downloads, however it is spelled");
				Equal<string?>(null, StepKit.KeptFolder(Path.Combine(home, "Downloads", "Modding", "xLODGen Output")), "a folder of its own inside one of them is fine");
			}
			Equal<string?>(null, StepKit.KeptFolder(scratch), "and so is the tool's own scratch folder");
		} finally {
			Directory.Delete(dir, true);
		}
	}

	// ACMOS itself, with this test program standing in for it (Main's -autorun): the LOD already in the mod is painted THERE
	// (never moved into itself), a move that fails half way puts the plain textures back, and a "reads" in MO2's folders is refused
	static void T_AcmosPaintsTheLodInTheModItIsIn()
	{
		using var f = new FakeMo2();
		var keepDesktop = HiddenDesktop.OnPlayersDesktop;
		HiddenDesktop.OnPlayersDesktop = _ => [];
		var logs = Path.Combine(AppContext.BaseDirectory, "logs");
		var hadLogs = Directory.Exists(logs);
		try {
			var scratch = Path.Combine(f.Root, "Terrain LOD");
			Directory.CreateDirectory(scratch);
			f.Mod("Terrain LOD Mod");
			var tex = Path.Combine(f.Mods, "Terrain LOD Mod", "textures", "terrain", "tamriel");
			Directory.CreateDirectory(tex);
			foreach (var n in new[] { "a.dds", "c.dds" }) {
				File.WriteAllText(Path.Combine(tex, n), "plain");
			}
			// this test program itself (its apphost beside it, however the tests are started)
			var standIn = Path.Combine(AppContext.BaseDirectory, Path.GetFileNameWithoutExtension(typeof(Program).Assembly.Location) + ".exe");
			var settings = new JsonObject { ["exe"] = standIn, ["output_mod"] = "Terrain LOD Mod", ["reads"] = scratch, ["min_files"] = 1, ["roads"] = "Paths Only" };
			f.WriteSetup(("acmos", settings));
			var ctx = StepContext(f, "acmos");
			new AcmosStep().Run(ctx, new StepSettings(settings));
			Equal("painted", File.ReadAllText(Path.Combine(tex, "a.dds")), "painted in the mod");
			Equal(0, Directory.GetFileSystemEntries(scratch).Length, "the empty scratch was never moved into the mod");
			var told = Directory.GetDirectories(logs).Order(StringComparer.Ordinal).Select(d => Path.Combine(d, "log.log")).Where(File.Exists).Select(File.ReadAllText).Last();
			Check(told.Contains(Path.Combine(f.Mods, "Terrain LOD Mod"), StringComparison.OrdinalIgnoreCase), "ACMOS was given the mod's LOD: " + told);
			Check(ctx.Journal.Kept.All(k => k.Done), "the plain textures are never put back over the painted ones");
			Check(ctx.PendingEnable.Contains("Terrain LOD Mod"), "the mod goes on after the step");
			ctx.Log.Dispose();

			// the move fails half way (c.dds held open): the plain textures come back where they could
			foreach (var n in new[] { "a.dds", "c.dds" }) {
				File.WriteAllText(Path.Combine(tex, n), "plain");
			}
			var ctx2 = StepContext(f, "acmos");
			using (new FileStream(Path.Combine(tex, "c.dds"), FileMode.Open, FileAccess.Read, FileShare.Read)) {
				Throws<StepFailedException>(() => new AcmosStep().Run(ctx2, new StepSettings(settings)), "a failed move fails the step");
			}
			Equal("plain", File.ReadAllText(Path.Combine(tex, "a.dds")), "a texture already replaced is put back");
			Equal("plain", File.ReadAllText(Path.Combine(tex, "c.dds")), "the one that could not be replaced stays plain");
			ctx2.Log.Dispose();

			// "hidden" switched off for the step (a setting lets players turn it off): the tool is started in the open - no
			// hidden desktop, and so no guard that looks over the player's screen for it
			var looks = 0;
			HiddenDesktop.OnPlayersDesktop = _ => {
				Interlocked.Increment(ref looks);
				return [];
			};
			var open = (JsonObject)settings.DeepClone();
			open["hidden"] = false;
			var ctx3 = StepContext(f, "acmos");
			new AcmosStep().Run(ctx3, new StepSettings(open));
			Equal("painted", File.ReadAllText(Path.Combine(tex, "a.dds")), "painted with the tool in the open");
			Equal(0, looks, "no hidden desktop was made for it");
			ctx3.Log.Dispose();

			// an ACMOS set to German is done as well
			File.WriteAllText(Path.Combine(tex, "a.dds"), "plain");
			var german = (JsonObject)settings.DeepClone();
			german["roads"] = "Deutsch";
			var ctx4 = StepContext(f, "acmos");
			new AcmosStep().Run(ctx4, new StepSettings(german));
			Equal("painted", File.ReadAllText(Path.Combine(tex, "a.dds")), "painted by one whose window is German");
			ctx4.Log.Dispose();

			// nothing in the terrain LOD its road set has a road for: it is done, and says so all the same
			File.WriteAllText(Path.Combine(tex, "a.dds"), "plain");
			var elsewhere = (JsonObject)settings.DeepClone();
			elsewhere["roads"] = "Elsewhere";
			var ctxNone = StepContext(f, "acmos");
			new AcmosStep().Run(ctxNone, new StepSettings(elsewhere));
			Equal("plain", File.ReadAllText(Path.Combine(tex, "a.dds")), "left as it is");
			Check(ctxNone.Journal.Notes.Any(n => n.StartsWith("ACMOS painted no roads", StringComparison.Ordinal) && n.Contains("(blackreach, tamriel)", StringComparison.Ordinal)), "and the player hears of it: " + string.Join(" | ", ctxNone.Journal.Notes));
			Check(ctxNone.PendingEnable.Contains("Terrain LOD Mod"), "the terrain LOD goes on");
			Check(!Directory.Exists(scratch + " roads"), "no empty folder is left");
			ctxNone.Log.Dispose();

			// an error it shows in a box: told at once in its own words, not when its time is over
			var broken = (JsonObject)settings.DeepClone();
			broken["roads"] = "Broken";
			var ctx5 = StepContext(f, "acmos");
			var clock = Stopwatch.StartNew();
			var said = "";
			try {
				new AcmosStep().Run(ctx5, new StepSettings(broken));
			} catch (StepFailedException e) {
				said = e.Message;
			}
			Equal("ACMOS: Error: FileNotFoundError processing tamriel at 0.0. No such file", said, "its own words");
			Check(InTime(clock.Elapsed, TimeSpan.FromSeconds(60)), $"at once: {clock.Elapsed.TotalSeconds:0} s");
			ctx5.Log.Dispose();

			// "reads" inside MO2's mods folder: refused before a run
			var bad = new JsonObject { ["exe"] = standIn, ["output_mod"] = "Terrain LOD Mod", ["reads"] = Path.Combine(f.Mods, "Terrain LOD Mod") };
			var mo2 = Mo2Instance.Load(f.Exe, f.Instance);
			var c = new CheckContext { Setup = Setup.Load(f.SetupFile), Mo2 = mo2, Profile = ProfileOf(f) };
			Check(new AcmosStep().Check(c, new StepSettings(bad)).Any(i => i.Blocking && i.Text.Contains("mods folder", StringComparison.Ordinal)), "the mod as its own source is refused");
		} finally {
			HiddenDesktop.OnPlayersDesktop = keepDesktop;
			if (!hadLogs && Directory.Exists(logs)) {
				Directory.Delete(logs, true);
			}
		}
	}

	// a step run on its own, as a run would (its record, log, backup folder and MO2 control)
	static RunContext StepContext(FakeMo2 a_f, string a_step, DevBench? a_devBench = null, CancellationToken a_cancel = default, IGuide? a_guide = null)
	{
		var s = Setup.Load(a_f.SetupFile);
		var mo2 = Mo2Instance.Load(s.Mo2Exe, s.Mo2Instance);
		var id = Guid.NewGuid().ToString("N")[..8];
		var j = new Journal { Id = id, Folder = Path.Combine(Runner.RunsDir(a_f.Data), id), SetupFile = Path.GetFullPath(a_f.SetupFile), SetupName = "Test", Profile = "Test",
			Mo2Exe = s.Mo2Exe, Mo2Instance = s.Mo2Instance, BackupDir = Path.Combine(a_f.Backups, id), Started = DateTime.Now, State = RunState.Running,
			Steps = [new StepRecord { Key = a_step, State = StepState.Running }] };
		Directory.CreateDirectory(j.Folder);
		j.Save();
		var log = new RunLog(j.Folder);
		return new RunContext { Setup = s, Mo2 = mo2, Profile = new Profile(mo2, "Test", () => false), Control = new Mo2Control(mo2, "Test", log), Log = log,
			Journal = j, Cancel = a_cancel, BackupFolder = j.BackupDir, DevBench = a_devBench ?? new(), Guide = a_guide ?? new NoGuide() };
	}

	// Every step that comes with the program taken through every way a run can go, a stand-in in its tool's place; a line is printed
	// for each way, so the log shows which step went through which. Four steps as a rule, all of them when asked for
	// (the environment names ToolRunnerEveryStep): the whole list takes minutes
	static void T_EveryStepThroughEveryWayOfARun()
	{
		var all = Environment.GetEnvironmentVariable("ToolRunnerEveryStep") != null;
		var wrong = new List<string>();
		foreach (var key in StepCatalog.DefaultOrder.Where(k => all || k is "shaders" or "cleansave" or "dyndolod" or "playsave")) {
			try {
				ThroughEveryWay(key);
			} catch (Exception e) {
				// (every step has its turn: one that fails hides none after it)
				wrong.Add(key + ": " + e.Message);
			} finally {
				StepRegistry.PutBackOwn();
			}
		}
		Check(wrong.Count == 0, string.Join(" || ", wrong));
	}

	static void ThroughEveryWay(string a_key)
	{
		void Said(string a_way) => Console.WriteLine($"      {a_key}: {a_way}");
		var makes = OldOutput.MakesOutput(a_key);
		var first = a_key == "landscapefixer" ? "synthesis" : "landscapefixer";
		var last = a_key is "pandora" or "nemesis" ? "texgen" : "pandora";
		string[] order = a_key == "shaders" ? [a_key, first, last] : [first, a_key, last];
		JsonObject Of(string a_step) => a_step == first ? new JsonObject { ["output_mod"] = "Output A" } : a_step == last ? new JsonObject { ["output_mod"] = "Output C" } :
			makes ? new JsonObject { ["output_mod"] = "Output B" } : [];
		var ran = new List<string>();
		Action<RunContext>? inside = null;
		bool? firstOn = null, ownOffBefore = null;
		string Own(FakeMo2 a_f, string a_file) => Path.Combine(a_f.Mods, "Output B", a_file);

		// one run of the three steps in a Mod Organizer of its own; a_change alters the setup's own step first
		(RunOutcome Out, Setup Setup) Go(FakeMo2 a_f, string? a_only = null, string? a_from = null, string? a_until = null, Action<JsonObject, Setup>? a_change = null)
		{
			StepRegistry.Replace(new FakeStep(first, (ctx, s) => {
				ran.Add(first);
				ownOffBefore = !ctx.Profile.IsOn("Output B");
				WriteOutput(ctx, first, "Output A", "OutA.esp");
			}));
			StepRegistry.Replace(new FakeStep(last, (ctx, s) => {
				ran.Add(last);
				WriteOutput(ctx, last, "Output C", "OutC.esp");
			}));
			StepRegistry.Replace(new FakeStep(a_key, (ctx, s) => {
				ran.Add(a_key);
				firstOn = ctx.Profile.IsOn("Output A");
				if (inside != null) {
					inside(ctx);
				} else if (makes) {
					WriteOutput(ctx, a_key, s.OutputMod!, "OutB.esp");
				}
			}));
			// (this profile keeps its saves itself: a run's forecast of the room the saves take never reads this PC's own)
			if (!File.Exists(Path.Combine(a_f.ProfileDir, "settings.ini"))) {
				File.WriteAllText(Path.Combine(a_f.ProfileDir, "settings.ini"), "[General]\r\nLocalSaves=true\r\n");
				Directory.CreateDirectory(Path.Combine(a_f.ProfileDir, "saves"));
				File.WriteAllText(Path.Combine(a_f.ProfileDir, "saves", "Save 1.ess"), "save");
			}
			var setup = a_f.WriteSetup([.. order.Select(k => (k, Of(k)))]);
			a_change?.Invoke(setup.Root["steps"]!.AsArray().OfType<JsonObject>().First(o => Setup.Str(o, "step") == a_key), setup);
			setup.Save();
			ran.Clear();
			return (Runner.Run(new RunRequest(a_f.SetupFile, a_f.Data, a_only, a_from, a_until)), setup);
		}
		string Ran() => string.Join(",", ran);
		// (the final save comes after every tool, wherever the setup has it)
		string InTurn(IEnumerable<string> a_steps) => string.Join(",", a_steps.OrderBy(k => k == "playsave"));
		var mo2 = (FakeMo2 a_f) => Mo2Instance.Load(a_f.Exe, a_f.Instance);

		var rules = StepCatalog.MustPrecede.Where(r => r.Before == a_key || r.After == a_key).ToList();
		foreach (var r in rules) {
			Check(StepCatalog.OrderWarnings([r.After, r.Before]).Count == 1 && StepCatalog.OrderWarnings([r.Before, r.After]).Count == 0, $"{a_key}: {r.Before} before {r.After} is warned about the wrong way round");
		}
		Said($"moved: {rules.Count} order rule(s) warn when broken");
		Check(ToolRunner.App.SettingsPanel.OfferedKeys(a_key).Count > 0, a_key + " has settings on its page");
		Said($"settings page: {ToolRunner.App.SettingsPanel.OfferedKeys(a_key).Count} option(s)");
		using (var f = new FakeMo2()) {
			// the step's own check with nothing set: what is missing is named, and the start is refused with what to do
			// (a save of this profile: the clean save asks for one, and this PC's own saves are not this test's business)
			File.WriteAllText(Path.Combine(f.ProfileDir, "settings.ini"), "[General]\r\nLocalSaves=true\r\n");
			Directory.CreateDirectory(Path.Combine(f.ProfileDir, "saves"));
			File.WriteAllText(Path.Combine(f.ProfileDir, "saves", "Save 1.ess"), "save");
			var s = f.WriteSetup((a_key, []));
			var context = new CheckContext { Setup = s, Mo2 = mo2(f), Profile = ProfileOf(f), States = ProfileOf(f).States() };
			var found = StepRegistry.For(a_key)!.Check(context, new StepSettings([])).Where(i => i.Blocking).ToList();
			if (a_key is "cleansave" or "playsave") {
				Check(StepRegistry.For(a_key)!.Check(context, new StepSettings([])).Any(i => !i.Blocking && i.Text.Contains("by hand", StringComparison.Ordinal)), $"{a_key}: without DevBench the save is the player's, step by step");
				Equal("TR-303", RunnerErrors.Find(found.Single().Text)?.Code, "the run starts the game for them all the same: its starter gone is said before the run");
				File.WriteAllText(Path.Combine(f.Game, "skse64_loader.exe"), "");
				Check(StepRegistry.For(a_key)!.Check(context, new StepSettings([])).All(i => !i.Blocking), "and with the starter there nothing holds it back");
				File.Delete(Path.Combine(f.Game, "skse64_loader.exe"));
				f.Mod("DevBench");
				Directory.CreateDirectory(Path.Combine(f.Mods, "DevBench", "SKSE", "Plugins"));
				File.WriteAllText(Path.Combine(f.Mods, "DevBench", "SKSE", "Plugins", "DevBench.dll"), "");
				var list = Path.Combine(f.ProfileDir, "modlist.txt");
				File.WriteAllText(list, File.ReadAllText(list).Replace("+Base Mod", "+DevBench\r\n+Base Mod", StringComparison.Ordinal));
				context = new CheckContext { Setup = s, Mo2 = mo2(f), Profile = ProfileOf(f), States = ProfileOf(f).States() };
				found = StepRegistry.For(a_key)!.Check(context, new StepSettings(new JsonObject { ["launch_executable"] = "No such entry" })).Where(i => i.Blocking).ToList();
				// (a loader that comes out of a mod's Root folder when the game starts is there in time)
				List<Issue> Loader() => [.. StepRegistry.For(a_key)!.Check(context, new StepSettings([])).Where(i => i.Blocking)];
				Equal("TR-303", RunnerErrors.Find(Loader().Single().Text)?.Code, "the game's starter is gone: said before the run");
				Directory.CreateDirectory(Path.Combine(f.Mods, "Base Mod", "Root"));
				File.WriteAllText(Path.Combine(f.Mods, "Base Mod", "Root", "skse64_loader.exe"), "");
				Equal("TR-344", RunnerErrors.Find(Loader().Single().Text)?.Code, "in a ticked mod's Root folder with nothing to put it in the game folder (no Root Builder): told where it is");
				// Root Builder in Mod Organizer puts it there as Mod Organizer starts the game (the check reads Mod Organizer again)
				var rootBuilder = Path.Combine(f.Instance, "plugins", "rootbuilder");
				Directory.CreateDirectory(rootBuilder);
				context = new CheckContext { Setup = s, Mo2 = mo2(f), Profile = ProfileOf(f), States = ProfileOf(f).States() };
				Equal(0, Loader().Count, "in a ticked mod's Root folder with Root Builder on: nothing to say");
				var ini = Path.Combine(f.Instance, "ModOrganizer.ini");
				var plainIni = File.ReadAllText(ini);
				File.WriteAllText(ini, plainIni + "\r\n[Plugins]\r\nRootBuilder\\copyfiles=\r\nRootBuilder\\usvfsfiles=**\r\n");
				context = new CheckContext { Setup = s, Mo2 = mo2(f), Profile = ProfileOf(f), States = ProfileOf(f).States() };
				Equal("TR-344", RunnerErrors.Find(Loader().Single().Text)?.Code, "only mapped by it: Mod Organizer cannot start what is not on the disk");
				File.WriteAllText(ini, plainIni);
				context = new CheckContext { Setup = s, Mo2 = mo2(f), Profile = ProfileOf(f), States = ProfileOf(f).States() };
				File.Delete(Path.Combine(f.Mods, "Base Mod", "Root", "skse64_loader.exe"));
				Directory.CreateDirectory(Path.Combine(f.Overwrite, "Root"));
				File.WriteAllText(Path.Combine(f.Overwrite, "Root", "skse64_loader.exe"), "");
				Equal(0, Loader().Count, "in overwrite's Root folder with Root Builder on: nothing to say either");
				File.Delete(Path.Combine(f.Overwrite, "Root", "skse64_loader.exe"));
				Directory.CreateDirectory(Path.Combine(f.Overwrite, "Root", "elsewhere"));
				File.WriteAllText(Path.Combine(f.Overwrite, "Root", "elsewhere", "skse64_loader.exe"), "");
				Equal("TR-303", RunnerErrors.Find(Loader().Single().Text)?.Code, "a file of that name that would land in another folder is not the starter");
				Directory.Delete(rootBuilder);
				s.Root["steps"]![0]!["settings"]!["launch_executable"] = "No such entry";
				s.Save();
			}
			Check(found.Count > 0 && found.All(i => RunnerErrors.Find(i.Text) != null), $"{a_key} with no tool set: " + string.Join(" | ", found.Select(i => i.Text)));
			var refused = Runner.CheckStart(new RunRequest(f.SetupFile, f.Data));
			Check(!refused.Starts && RunnerErrors.Find(refused.Why) != null, a_key + " does not start without its tool: " + refused.Why);
			Said("tool missing: " + string.Join(", ", found.Select(i => RunnerErrors.Find(i.Text)!.Code).Distinct()));
		}
		if (a_key == "cleansave") {
			// (its first half is the game's own work before any step: the game runs show the rest)
			Check(OldOutput.WhyNot(a_key, new StepSettings([])) != null, "it has no old output to use");
			return;
		}

		using (var f = new FakeMo2()) {
			var (r, setup) = Go(f);
			Equal(RunState.Finished, r.State, $"{a_key} in a whole run: {r.Verdict}");
			Equal(InTurn(order), Ran(), a_key + " runs in its turn");
			if (makes) {
				Check(ownOffBefore == true && File.Exists(Own(f, "new.txt")) && ProfileOf(f).IsOn("Output B"), a_key + ": its output off before the first tool, made new, on after it");
			}
			Said("whole run");
			var section = LastRuns.Build(setup, mo2(f), Journal.All(Runner.RunsDir(f.Data)), f.Data).Single(x => x.Key == a_key);
			Check(section.Latest?.State == StepState.Done && section.LastDone != null && LastRuns.Line(section) != "never run", a_key + ": its last run is told: " + LastRuns.Line(section));
			Said("last run: " + LastRuns.Line(section));
			var undone = Runner.Undo(Journal.Load(r.Folder!));
			Equal(RunState.Restored, undone.State, a_key + " undone: " + undone.Verdict);
			Check(!makes || (!File.Exists(Own(f, "new.txt")) && File.Exists(Own(f, "OutB.esp"))), a_key + ": the output from before the run is back");
			Said("undone");
		}
		foreach (var way in new[] { "only", "from", "until" }) {
			using var f = new FakeMo2();
			var (r, setup) = Go(f, way == "only" ? a_key : null, way == "from" ? a_key : null, way == "until" ? a_key : null);
			Equal(RunState.Finished, r.State, $"{a_key}, {way}: {r.Verdict}");
			var at = Array.IndexOf(order, a_key);
			Equal(InTurn(way == "only" ? [a_key] : way == "from" ? order[at..] : order[..(at + 1)]), Ran(), $"{a_key}, {way}: those steps and no other");
			Check(way != "from" || !makes || firstOn == true, a_key + ": the outputs before it stay on for it");
			Said("run " + way);
		}
		if (makes) {
			using var f = new FakeMo2();
			var (r, _) = Go(f, a_from: a_key, a_change: (o, s) => s.Root[Runner.KeepEarlierSetting] = false);
			Check(r.State == RunState.Finished && firstOn == false && ProfileOf(f).IsOn("Output A"), a_key + ": with that switched off they are off for it, and on again after the run");
			Said("run from, earlier outputs off");
		}
		foreach (var way in new[] { "off", "hidden" }) {
			using var f = new FakeMo2();
			var (r, setup) = Go(f, a_change: (o, s) => o[way == "off" ? "on" : Setup.HiddenKey] = way != "off");
			Equal(RunState.Finished, r.State, $"{a_key} {way}: {r.Verdict}");
			var again = Setup.Load(f.SetupFile);
			Check(!ran.Contains(a_key) && again.Steps.Any(x => x.Key == a_key) && Runner.Plan(again, null, null, null).All(x => x.Key != a_key), $"{a_key} {way}: not run, not planned, still in the setup");
			Check(RunPreview.Build(again, mo2(f), Runner.Plan(again, null, null, null)).Steps.All(x => x.Key != a_key), $"{a_key} {way}: not in the preview");
			Throws<ArgumentException>(() => Runner.Plan(again, a_key, null, null), $"{a_key} {way}: a run of it alone is refused");
			Said("switched " + way);
		}
		if (makes) {
			using var f = new FakeMo2();
			var (r, setup) = Go(f, a_change: (o, s) => o[OldOutput.Key] = true);
			var j = Journal.Load(r.Folder!);
			Check(r.State == RunState.Finished && !ran.Contains(a_key) && ProfileOf(f).IsOn("Output B") && !File.Exists(Own(f, "new.txt")) && j.UsedOld.Any(u => u.Step == a_key && u.Done),
				$"{a_key}: its old output used in its place: {r.Verdict}");
			var look = OldOutput.LookAt(setup, mo2(f), ProfileOf(f).States(), Runner.Plan(setup, null, null, null)).Single();
			Check(OldOutput.Warning(look, "Test").Any(l => l.Contains(OldOutput.Of(a_key).WhenOld, StringComparison.Ordinal)), a_key + ": the words say what its old output means in the game");
			FakeMo2.Plugin(Own(f, "OutB.esp"), false, "Gone.esm");
			Equal("TR-321", RunnerErrors.Find(Runner.CheckStart(new RunRequest(f.SetupFile, f.Data)).Why)?.Code, a_key + ": an old output whose master is gone is refused");
			File.Delete(Own(f, "OutB.esp"));
			Equal("TR-320", RunnerErrors.Find(Runner.CheckStart(new RunRequest(f.SetupFile, f.Data)).Why)?.Code, a_key + ": and so is one that is not there");
			Said("old output used, refused with a master gone, refused with none there");
		} else {
			Check(OldOutput.WhyNot(a_key, new StepSettings([])) is { Length: > 20 }, a_key + ": no old output to use, said why");
			Said("no old output to use, said why");
		}
		using (var f = new FakeMo2()) {
			void Park(RunContext a_ctx)
			{
				if (makes) {
					StepKit.ParkMod(a_ctx, a_key, "Output B");
				}
			}
			inside = ctx => {
				Park(ctx);
				throw new StepFailedException("the stand-in said no");
			};
			var (r, _) = Go(f);
			var j = Journal.Load(r.Folder!);
			Check(r.State == RunState.Failed && r.Verdict.Contains("said no", StringComparison.Ordinal), $"{a_key} failed: {r.Verdict}");
			Check(ProfileOf(f).IsOn("Output A") && ProfileOf(f).IsOn("Output B") && File.Exists(Own(f, "OutB.esp")) && !File.Exists(Own(f, "new.txt")), a_key + ": its old output and the profile are back");
			Said("failed: old output and profile back");
			Equal(a_key, Retry.FromStep(j), a_key + ": the run goes on from it");
			inside = null;
			ran.Clear();
			var more = Runner.Run(Retry.Request(j, f.Data)!);
			Check(more.State == RunState.Finished && ran.Contains(a_key) && (a_key == "shaders" || !ran.Contains(first)), $"{a_key} run again: {more.Verdict}, {Ran()}");
			Said("run again from it");
		}
		using (var f = new FakeMo2()) {
			inside = ctx => {
				if (makes) {
					StepKit.ParkMod(ctx, a_key, "Output B");
				}
				Commands.Send(ctx.Journal.Folder, "stop");
				ctx.Cancel.WaitHandle.WaitOne(TimeSpan.FromMinutes(5));
				ctx.Cancel.ThrowIfCancellationRequested();
				throw new StepFailedException("the stop was not seen");
			};
			var (r, _) = Go(f);
			Check(r.State != RunState.Finished && !r.Verdict.Contains("not seen", StringComparison.Ordinal) && File.Exists(Own(f, "OutB.esp")) && ProfileOf(f).IsOn("Output B"), $"{a_key} stopped: {r.Verdict}");
			Said("stop now");
		}
		using (var f = new FakeMo2()) {
			var taken = false;
			inside = ctx => {
				Commands.Send(ctx.Journal.Folder, "stop after");
				for (var w = Stopwatch.StartNew(); w.Elapsed < TimeSpan.FromMinutes(5) && !ctx.Journal.StopAfterStep;) {
					Thread.Sleep(50);
				}
				taken = ctx.Journal.StopAfterStep;
				if (makes) {
					WriteOutput(ctx, a_key, "Output B", "OutB.esp");
				}
			};
			var (r, _) = Go(f);
			Check(taken, $"{a_key}: the run took the stop-after while its step went");
			Check(a_key == "playsave" ? r.State == RunState.Finished : r.State == RunState.Stopped && !ran.Contains(last) && (!makes || File.Exists(Own(f, "new.txt"))), $"{a_key}, stop after it: {r.Verdict}");
			Said("stop after it");
			inside = null;
		}
		if (makes) {
			using (var f = new FakeMo2()) {
				var (r, _) = Go(f, a_change: (o, s) => o["settings"]!["output_mod"] = "Output a");
				Check(r.Folder == null && RunnerErrors.Find(r.Verdict)?.Code == "TR-324" && ran.Count == 0, $"{a_key} with another step's output mod is refused: {r.Verdict}");
			}
			using (var f = new FakeMo2()) {
				var (r, _) = Go(f, a_change: (o, s) => o["settings"]!["output_mod"] = "Renamed Output");
				Check(r.State == RunState.Finished && ProfileOf(f).IsOn("Renamed Output") && File.Exists(Path.Combine(f.Mods, "Renamed Output", "new.txt")), $"{a_key}: a mod that is not there is made: {r.Verdict}");
			}
			using (var f = new FakeMo2()) {
				ProfileOf(f).SetMods([], ["Output B", "Needs B"]);
				var (r, _) = Go(f);
				Check(r.State == RunState.Finished && ProfileOf(f).IsOn("Output B"), $"{a_key}: an unticked output is on once it was made anew: {r.Verdict}");
			}
			Said("output mod shared (refused), missing (made), unticked (on after)");
		}
	}

	// The run, the put-back and the undo each in a process of their own, ended from outside at moments spread over the whole of
	// them (a power cut, Task Manager): whatever had been done, pressing the button again brings the order files back byte for
	// byte and leaves every output whole, the old one or the new one. A few moments as a rule, many when asked for
	// (the environment names ToolRunnerEveryStep)
	static void T_AProcessEndedAtAnyMomentIsPutRight()
	{
		var many = Environment.GetEnvironmentVariable("ToolRunnerEveryStep") != null ? 60 : 6;
		using (var f = CutOffSetup()) {
			s_cutOld = CutOffFiles(f);
			var (whole, ended) = CutOff(f, "run", TimeSpan.FromMinutes(2));
			Check(!ended && Journal.All(Runner.RunsDir(f.Data)).Single().State == RunState.Finished, "left alone, the run finishes");
			s_cutWhole = whole;
			s_cutNew = CutOffFiles(f);
		}
		var met = new Dictionary<string, int>(StringComparer.Ordinal);
		var inside = 0;
		// (the moments are shares of a whole run's time; where the PC has grown quicker since that was measured, a run that was over first
		// says how long one takes now, and the moments are gone through again)
		for (var n = 0; n < many || inside == 0 && n < many * 4; ++n) {
			var i = n % many + 1;
			using var f = CutOffSetup();
			var order = CutOffOrder(f);
			var at = s_cutWhole * ((double)i / (many + 1));
			var (took, cut) = CutOff(f, "run", at);
			if (!cut && took < s_cutWhole) {
				s_cutWhole = took;
			}
			var j = Journal.All(Runner.RunsDir(f.Data)).FirstOrDefault();
			inside += cut && j?.Unfinished == true ? 1 : 0;
			var during = !cut ? "by itself, the run done" : j == null ? "before the run had a record" : !j.Unfinished ? "after the run had finished"
				: j.Steps.FirstOrDefault(s => s.State == StepState.Running) is { } step ? "during " + step.Name
				: j.Steps.All(s => s.State == StepState.Pending) ? "before the first step" : j.Steps.All(s => s.State == StepState.Done) ? "in the put-back at the run's end" : "between two steps";
			met[during] = met.GetValueOrDefault(during) + 1;
			// What may be new after the put-back, by the record as the cut-off left it (read before anything puts it right): only
			// an output the record calls finished - its step done, or its new output kept (Replaced: the step's end had written
			// that, and died before it wrote the step done). Every other one is as it was before, even when its tool had written
			// every new file by the time it was ended. No record: nothing was touched; a finished run may leave every output new
			IReadOnlyCollection<string>? mayBeNew = j == null ? [] : !j.Unfinished ? null
				: [.. j.Steps.Where(s => s.State == StepState.Done).Select(s => CutOffMods[s.Key]).Concat(j.Parked.Where(p => p.Replaced).Select(p => p.Mod))];
			if (j?.Unfinished == true) {
				Check(!Runner.CheckStart(new RunRequest(f.SetupFile, f.Data)).Starts, "nothing new starts over it");
				// (the put-back is cut off too, then pressed again)
				CutOff(f, "restore", s_cutWhole * (0.15 + 0.5 * i / (many + 1)));
				j = Journal.Load(j.Folder);
				if (j.Unfinished) {
					var back = Runner.Restore(j);
					Equal(RunState.Restored, back.State, $"ended {during}: {back.Verdict}");
				}
			}
			CutOffWhole(f, order, "ended " + during, false, mayBeNew);
			Console.WriteLine($"      ended {at.TotalMilliseconds:0} ms in, {during}: put right");
			if (j is { State: RunState.Finished }) {
				CutOff(f, "undo", s_cutWhole * 0.5);
				var undone = Runner.Undo(Journal.Load(j.Folder));
				Check(undone.State == RunState.Restored || undone.Verdict.Contains("undone already", StringComparison.Ordinal), "an undo cut off and pressed again: " + undone.Verdict);
				CutOffWhole(f, order, "an undo cut off", true);
				Console.WriteLine("      an undo ended part way: put right");
			}
		}
		Console.WriteLine("      " + string.Join(", ", met.Select(m => $"{m.Value} {m.Key}")));
		Check(inside > 0, "some of them ended inside the run");
		// an undo ended at moments spread over it, after a run that finished
		for (var i = 1; i <= Math.Max(2, many / 6); ++i) {
			using var f = CutOffSetup();
			var order = CutOffOrder(f);
			CutOffSteps();
			var done = Runner.Run(new RunRequest(f.SetupFile, f.Data));
			Equal(RunState.Finished, done.State, done.Verdict);
			CutOff(f, "undo", s_cutWhole * (0.1 + 0.8 * i / (Math.Max(2, many / 6) + 1)));
			var r = Runner.Undo(Journal.Load(done.Folder!));
			Check(r.State == RunState.Restored || r.Verdict.Contains("undone already", StringComparison.Ordinal), "pressed again: " + r.Verdict);
			CutOffWhole(f, order, "an undo cut off", true);
			Console.WriteLine($"      undo ended, moment {i}: put right");
		}
	}

	static TimeSpan s_cutWhole;
	// every file of the three outputs before the run and after it, by its bytes
	static Dictionary<string, string> s_cutOld = [], s_cutNew = [];

	static Dictionary<string, string> CutOffFiles(FakeMo2 a_f) => new[] { "Output A", "Output B", "Output C" }
		.SelectMany(m => Directory.GetFiles(Path.Combine(a_f.Mods, m), "*", SearchOption.AllDirectories))
		.ToDictionary(p => Path.GetRelativePath(a_f.Mods, p), p => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(p))), StringComparer.OrdinalIgnoreCase);

	static FakeMo2 CutOffSetup()
	{
		var f = new FakeMo2();
		try {
			return CutOffFill(f);
		} catch {
			f.Dispose();
			throw;
		}
	}

	static FakeMo2 CutOffFill(FakeMo2 f)
	{
		// (a third output the lists know already, so a run adds no line to them)
		f.Mod("Output C", ("OutC.esp", false, []));
		foreach (var (file, line, with) in new[] { ("modlist.txt", "+Output A", "+Output C\r\n+Output A"), ("plugins.txt", "*OutA.esp", "*OutC.esp\r\n*OutA.esp"), ("loadorder.txt", "OutA.esp", "OutC.esp\r\nOutA.esp") }) {
			var p = Path.Combine(f.ProfileDir, file);
			File.WriteAllText(p, File.ReadAllText(p).Replace(line, with, StringComparison.Ordinal));
		}
		foreach (var mod in new[] { "Output A", "Output B", "Output C" }) {
			for (var i = 0; i < 40; ++i) {
				File.WriteAllText(Path.Combine(f.Mods, mod, $"old {i}.txt"), "old");
			}
		}
		f.WriteSetup(("landscapefixer", new JsonObject { ["output_mod"] = "Output A" }), ("pgpatcher", new JsonObject { ["output_mod"] = "Output B" }), ("texgen", new JsonObject { ["output_mod"] = "Output C" }));
		return f;
	}

	static List<string> CutOffOrder(FakeMo2 a_f) => [.. new[] { "modlist.txt", "plugins.txt", "loadorder.txt" }.Select(n => Convert.ToHexString(File.ReadAllBytes(Path.Combine(a_f.ProfileDir, n))))];

	// each step of the cut-off runs and the output mod it makes
	static readonly Dictionary<string, string> CutOffMods = new(StringComparer.Ordinal) { ["landscapefixer"] = "Output A", ["pgpatcher"] = "Output B", ["texgen"] = "Output C" };

	// every order file as before, every output mod whole, byte for byte: all it held before the run or all the run makes of it
	// (a_old: what it held before, every one of them; a_mayBeNew: the mods that may hold what the run made - the others what they held before)
	static void CutOffWhole(FakeMo2 a_f, List<string> a_order, string a_when, bool a_old = false, IReadOnlyCollection<string>? a_mayBeNew = null)
	{
		Check(CutOffOrder(a_f).SequenceEqual(a_order), a_when + ": the order files byte for byte as before: " + string.Join(" / ", new[] { "modlist.txt", "plugins.txt", "loadorder.txt" }.Select(a_f.Text)));
		var now = CutOffFiles(a_f);
		foreach (var mod in new[] { "Output A", "Output B", "Output C" }) {
			Dictionary<string, string> Of(Dictionary<string, string> a_all) => a_all.Where(p => p.Key.StartsWith(mod + "\\", StringComparison.OrdinalIgnoreCase)).ToDictionary(p => p.Key, p => p.Value);
			List<string> Off(Dictionary<string, string> a_want) => [.. Of(now).Where(p => Of(a_want).GetValueOrDefault(p.Key) != p.Value).Select(p => p.Key).Concat(Of(a_want).Keys.Except(Of(now).Keys))];
			var (old, made) = (Off(s_cutOld), Off(s_cutNew));
			var newAllowed = !a_old && (a_mayBeNew == null || a_mayBeNew.Contains(mod));
			Check(old.Count == 0 || (newAllowed && made.Count == 0), $"{a_when}: {mod} is whole{(newAllowed ? "" : " and as before")} (not as before: {string.Join(", ", old.Take(3))}; not as made: {string.Join(", ", made.Take(3))})");
		}
	}

	static void CutOffSteps()
	{
		foreach (var (key, mod, plugin) in new[] { ("landscapefixer", "Output A", "OutA.esp"), ("pgpatcher", "Output B", "OutB.esp"), ("texgen", "Output C", "OutC.esp") }) {
			StepRegistry.Replace(new FakeStep(key, (ctx, s) => {
				WriteOutput(ctx, key, mod, plugin);
				File.Delete(Path.Combine(ctx.Mo2.ModDir(mod), "new.txt"));
				for (var i = 0; i < 40; ++i) {
					File.WriteAllText(Path.Combine(ctx.Mo2.ModDir(mod), $"new {i}.txt"), "new");
					Thread.Sleep(2);
				}
			}));
		}
	}

	static Process CutOffStart(FakeMo2 a_f, string a_what, string? a_by = null)
	{
		var exe = a_by ?? Path.Combine(AppContext.BaseDirectory, Path.GetFileNameWithoutExtension(typeof(Program).Assembly.Location) + ".exe");
		var psi = new ProcessStartInfo(exe) { UseShellExecute = false, CreateNoWindow = true };
		foreach (var a in new[] { CutOffWord, a_what, a_f.SetupFile, a_f.Data }) {
			psi.ArgumentList.Add(a);
		}
		return Process.Start(psi)!;
	}

	// a_after is counted from where the other process begins its work (it says so in a file); how long it worked, and whether it
	// was ended from here. One that ended by itself did what it was started for
	static (TimeSpan Took, bool Ended) CutOff(FakeMo2 a_f, string a_what, TimeSpan a_after)
	{
		var begins = Path.Combine(a_f.Root, a_what + " begins");
		File.Delete(begins);
		using var p = CutOffStart(a_f, a_what);
		var ended = false;
		var sw = Stopwatch.StartNew();
		try {
			while (!File.Exists(begins) && !p.WaitForExit(2)) {
				Check(InTime(sw.Elapsed, TimeSpan.FromMinutes(2)), "the other process begins its " + a_what);
			}
			sw.Restart();
			ended = !p.WaitForExit(a_after);
		} finally {
			if (!p.HasExited) {
				Procs.KillWhole(p);
			}
			p.WaitForExit();
		}
		Check(ended || p.ExitCode == 0, $"the other process's {a_what} was refused or failed (exit code {p.ExitCode})");
		return (sw.Elapsed, ended);
	}

	const string CutOffWord = "-cut-off";

	// the other process: the one thing it was started for, until it ends or is ended
	static int CutOffChild(string a_what, string a_setup, string a_data)
	{
		// (a made-up Mod Organizer of these tests and nothing else, whatever the command line names)
		var scratch = Path.Combine(Path.GetTempPath(), "Tool Runner tests");
		if (!Files.IsUnder(a_setup, scratch) || !Files.IsUnder(a_data, scratch)) {
			Console.WriteLine("not one of the tests' own folders");
			return 3;
		}
		// (and of this very test's: the made-up Mod Organizer beside its data, every folder it reads or writes inside it - a
		// settings file that sends its profiles or mods elsewhere is refused)
		var fixture = Path.GetDirectoryName(Path.GetFullPath(a_data))!;
		bool Ours(string a_exe, string? a_instance)
		{
			if (!Files.IsUnder(a_exe, fixture) || a_instance is { Length: > 0 } && !Files.IsUnder(a_instance, fixture)) {
				return false;
			}
			var mo2 = Mo2Instance.Load(a_exe, a_instance);
			return new[] { mo2.BaseDir, mo2.ModsDir, mo2.ProfilesDir, mo2.OverwriteDir, mo2.DownloadsDir, mo2.GameDir }.All(d => Files.IsUnder(d, fixture));
		}
		var setup = Setup.Load(a_setup);
		if (!Files.IsUnder(fixture, scratch) || !Ours(setup.Mo2Exe, setup.Mo2Instance)) {
			Console.WriteLine("the setup names a Mod Organizer that is not this test's");
			return 3;
		}
		// (a command before or after the run reaches whatever it names - this test's setup has none, so one is never run here)
		if (setup.BeforeRun.Count > 0 || setup.AfterRun.Count > 0) {
			Console.WriteLine("the setup runs commands of its own");
			return 3;
		}
		CutOffSteps();
		var j = a_what == "run" ? null : Journal.All(Runner.RunsDir(a_data)).First();
		if (j != null && !Ours(j.Mo2Exe, j.Mo2Instance)) {
			Console.WriteLine("the run's record names a Mod Organizer that is not this test's");
			return 3;
		}
		// (several at once write it in a race: one that finds it held has no need to)
		try {
			File.WriteAllText(Path.Combine(Path.GetDirectoryName(a_data)!, a_what + " begins"), "");
		} catch (IOException) {
		}
		var outcome = j == null ? Runner.Run(new RunRequest(a_setup, a_data)) : a_what == "undo" ? Runner.Undo(j) : Runner.Restore(j);
		Console.WriteLine($"{outcome.State}|{outcome.Verdict}");
		var state = outcome.State;
		return state is RunState.Finished or RunState.Restored ? 0 : 1;
	}

	// the stand-in for ACMOS Road Generator: every terrain texture of -l: painted into -o:, and the log ACMOS writes beside itself
	// (naming the folder it was given)
	static int FakeAcmos(string[] a_args)
	{
		string Arg(string a_p) => a_args.First(a => a.StartsWith(a_p, StringComparison.Ordinal))[a_p.Length..];
		var lod = Arg("-l:");
		var outDir = Arg("-o:");
		var none = Arg("-t:") == "Elsewhere";
		foreach (var t in none ? [] : Directory.EnumerateFiles(Path.Combine(lod, "textures", "terrain"), "*.dds", SearchOption.AllDirectories)) {
			var dst = Path.Combine(outDir, Path.GetRelativePath(lod, t));
			Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
			File.WriteAllText(dst, "painted");
		}
		var log = Path.Combine(AppContext.BaseDirectory, "logs", DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss-fffffff", System.Globalization.CultureInfo.InvariantCulture));
		Directory.CreateDirectory(log);
		// (its log as the real one writes it, in the language picked in its window; the road set's name says which here)
		var (roads, at) = (Arg("-t:"), "2026-12-25 08:00:00,123 - INFO - ");
		if (roads == "Broken") {
			File.WriteAllText(Path.Combine(log, "log.log"), $"{at}read {lod}\n{at}Road normal texture does not exist for x.\n{at}Error: FileNotFoundError processing tamriel at 0.0. No such file\n");
			// (its box, that nobody can press away)
			Thread.Sleep(TimeSpan.FromMinutes(3));
			return 0;
		}
		File.WriteAllText(Path.Combine(log, "log.log"), $"{at}read {lod}\n{at}road_worldspaces: ['blackreach', 'tamriel']\n{at}Removing temporary files...\n{at}Error: OSError removing x.png: in use\n{at}{(roads == "Deutsch" ? "Kompresse?" : "Zip?")}\n" +
			$"{at}{(roads == "Deutsch" ? "Alles erledigt!" : "All Done!")}\n");
		return 0;
	}

	// the stand-in for AnvilLOD and TreeLODGen: what it was told, kept beside the files it makes (--files, --exit and --quiet come
	// from the step's extra arguments)
	static int FakeLodTool(string[] a_args)
	{
		string After(string a_name, string a_else) => Array.IndexOf(a_args, a_name) is >= 0 and var i ? a_args[i + 1] : a_else;
		var outDir = After("--output", "");
		if (!Files.IsUnder(outDir, Path.Combine(Path.GetTempPath(), "Tool Runner tests"))) {
			Console.WriteLine("not one of the tests' own folders: " + outDir);
			return 3;
		}
		Directory.CreateDirectory(outDir);
		for (var i = 0; i < int.Parse(After("--files", "3"), System.Globalization.CultureInfo.InvariantCulture); ++i) {
			File.WriteAllText(Path.Combine(outDir, $"tree {i}.nif"), "made");
		}
		File.WriteAllText(Path.Combine(outDir, "told.txt"), string.Join("|", a_args));
		if (!a_args.Contains("--quiet")) {
			File.WriteAllText(Path.Combine(outDir, "TreeLODGen_report.csv"), "tree,model");
		}
		Console.WriteLine("Done in 1 s");
		return int.Parse(After("--exit", "0"), System.Globalization.CultureInfo.InvariantCulture);
	}

	// the two LOD tools that run as a command: what the setup says reaches them, what they make is judged, the rest stays off
	static void T_TheCommandLineLodToolsGetWhatTheSetupSays()
	{
		using var f = new FakeMo2();
		var standIn = Path.Combine(AppContext.BaseDirectory, Path.GetFileNameWithoutExtension(typeof(Program).Assembly.Location) + ".exe");
		f.Mod("LOD Output");
		var outDir = Path.Combine(f.Mods, "LOD Output");
		string Told() => File.ReadAllText(Path.Combine(outDir, "told.txt"));
		JsonObject Settings(params (string Key, JsonNode Value)[] a_more)
		{
			var o = new JsonObject { ["exe"] = standIn, ["output_mod"] = "LOD Output", ["dyndolod"] = Path.Combine(f.Root, "DynDOLOD"), ["min_files"] = 3 };
			foreach (var (k, v) in a_more) {
				o[k] = v;
			}
			return o;
		}
		f.WriteSetup(("anvillod", Settings()), ("treelodgen", Settings()));
		RunContext Ran(IStep a_step, JsonObject a_settings)
		{
			var ctx = StepContext(f, a_step.Key);
			try {
				a_step.Run(ctx, new StepSettings(a_settings));
			} finally {
				ctx.Log.Dispose();
				// (the step alone: no run's end lets go of the programs it started)
				ctx.Control.ReleaseOwned();
			}
			return ctx;
		}
		var anvil = Ran(new AnvilLodStep(), Settings(("replaces", new JsonArray("Replaced"))));
		Check(Told().StartsWith("generate|--mo2|" + f.Instance, StringComparison.OrdinalIgnoreCase) && Told().Contains("|--profile|Test|--dyndolod|" + Path.Combine(f.Root, "DynDOLOD") + "|--preset|high|", StringComparison.Ordinal),
			"AnvilLOD is told the instance, the profile, the rules and its own usual preset: " + Told());
		Check(!Told().Contains("--skse-dll", StringComparison.Ordinal), "which of its SKSE plugins goes in is AnvilLOD's to read off the game");
		Check(anvil.PendingEnable.Contains("LOD Output"), "its output goes on");
		Ran(new AnvilLodStep(), Settings(("skse_dll", "17"), ("preset", "low"), ("extra_args", new JsonArray("--candles"))));
		Check(Told().Contains("|--preset|low|", StringComparison.Ordinal) && Told().Contains("|--skse-dll|17|--candles", StringComparison.Ordinal), "what the player set goes along, the extra arguments last: " + Told());
		Check(Thrown<StepFailedException>(() => Ran(new AnvilLodStep(), Settings(("min_files", 50))), "too few files").Message.Contains("came out with", StringComparison.Ordinal), "fewer files than the step wants is a failure");
		Check(Thrown<StepFailedException>(() => Ran(new AnvilLodStep(), Settings(("extra_args", new JsonArray("--exit", "2")))), "an error").Message.Contains("exit code 2", StringComparison.Ordinal), "and so is an exit code");

		var trees = Ran(new TreeLodGenStep(), Settings(("extra_args", new JsonArray("--only", "pine"))));
		Check(Told().StartsWith("--data|" + Path.Combine(f.Game, "Data") + "|--output|" + outDir + "|--no-pause|--mo2|" + f.Instance + "|--profile|Test|--dyndolod|", StringComparison.OrdinalIgnoreCase) && Told().EndsWith("|--only|pine", StringComparison.Ordinal),
			"TreeLODGen is told the same, and never waits for a key: " + Told());
		Check(trees.PendingEnable.Contains("LOD Output"), "its output goes on");
		Check(Thrown<StepFailedException>(() => Ran(new TreeLodGenStep(), Settings(("extra_args", new JsonArray("--exit", "1")))), "an error").Message.Contains("exit code 1", StringComparison.Ordinal), "an exit code fails it");
		Check(Thrown<StepFailedException>(() => Ran(new TreeLodGenStep(), Settings(("extra_args", new JsonArray("--quiet")))), "no report").Message.Contains("no new report", StringComparison.Ordinal), "no report of this run fails it");
	}

	// TexGen and DynDOLOD write where their preset says, and a preset carried over to a new folder still names the old one: a step that looks in another
	// folder is refused before hours of LOD are built, by its check and again as it starts, before anything is moved away
	static void T_ALodToolThatWritesElsewhereIsRefused()
	{
		using var f = new FakeMo2();
		var root = Path.Combine(f.Root, "Tools", "DynDOLOD");
		var presets = Path.Combine(root, "Edit Scripts", "DynDOLOD", "Presets");
		Directory.CreateDirectory(presets);
		foreach (var exe in new[] { "TexGenx64.exe", "DynDOLODx64.exe" }) {
			File.WriteAllText(Path.Combine(root, exe), "");
		}
		ToolFinder.AddFound(Mo2Instance.Load(f.Exe, f.Instance), ToolFinder.Find(Mo2Instance.Load(f.Exe, f.Instance), [Path.Combine(f.Root, "Tools")]));
		var (texPreset, dynPreset) = (Path.Combine(presets, "DynDOLOD_SSE_TexGen.ini"), Path.Combine(presets, "DynDOLOD_SSE_Default.ini"));
		var (texHere, dynHere, old) = (Path.Combine(root, "TexGen_Output"), Path.Combine(root, "DynDOLOD_Output"), Path.Combine(f.Root, "Old DynDOLOD"));
		JsonObject Of(string a_step, string a_from, string? a_args = null) => new() { ["executable"] = a_step == "texgen" ? "TexGen" : "DynDOLOD", ["output_mod"] = "Output A", ["output_dir"] = a_from, ["args"] = a_args };
		string Said(string a_step, JsonObject a_settings)
		{
			f.WriteSetup((a_step, a_settings));
			return string.Join(" | ", StepRegistry.For(a_step)!.Check(new CheckContext { Setup = Setup.Load(f.SetupFile), Mo2 = Mo2Instance.Load(f.Exe, f.Instance), Profile = ProfileOf(f) },
				new StepSettings(a_settings)).Where(i => i.Blocking && RunnerErrors.Find(i.Text)?.Code == "TR-346").Select(i => i.Text));
		}
		Equal("", Said("texgen", Of("texgen", texHere)) + Said("dyndolod", Of("dyndolod", dynHere)), "no preset: the folders beside the program");
		var away = Said("texgen", Of("texgen", old));
		Check(away.Contains(texHere, StringComparison.Ordinal) && away.Contains(old, StringComparison.Ordinal), "another folder is refused, both of them named: " + away);

		// (each tool's section in its preset: TexGen's holds one of DynDOLOD's below its own)
		File.WriteAllText(texPreset, $"[TexGen]\r\nOutputPath={Path.Combine(old, "TexGen_Output")}\\\r\n[DynDOLOD]\r\nOutputPath={dynHere}\\\r\n");
		File.WriteAllText(dynPreset, $"[Other]\r\nOutputPath=X:\\nowhere\r\n[DynDOLOD]\r\nOutputPath={Path.Combine(old, "DynDOLOD_Output")}\\\r\n");
		Check(Said("texgen", Of("texgen", texHere)).Contains(Path.Combine(old, "TexGen_Output"), StringComparison.Ordinal), "TexGen's preset names the old folder");
		Check(Said("dyndolod", Of("dyndolod", dynHere)).Contains(Path.Combine(old, "DynDOLOD_Output"), StringComparison.Ordinal), "and DynDOLOD's");
		Equal("", Said("texgen", Of("texgen", Path.Combine(old, "TexGen_Output"))) + Said("dyndolod", Of("dyndolod", Path.Combine(old, "dyndolod_output"))), "a step that looks there is right (the ending separator and the letters' case are nothing)");
		File.WriteAllText(dynPreset, "[DynDOLOD]\r\nOutputPath=somewhere\r\n");
		Equal("", Said("dyndolod", Of("dyndolod", dynHere)), "a path that is not whole tells nothing");

		// an -o: beside a preset that names another folder: which of the two counts is not known, and nothing is held up by a guess
		Equal("", Said("texgen", Of("texgen", texHere, $"-sse -o:\"{texHere}\\\"")) + Said("texgen", Of("texgen", Path.Combine(old, "TexGen_Output"), $"-sse \"-o:{texHere}\"")), "two folders named, neither refused");
		// both name one folder, or the preset names none: that is where it writes
		File.WriteAllText(texPreset, $"[TexGen]\r\nOutputPath={texHere}\\\r\n");
		Equal("", Said("texgen", Of("texgen", texHere, $"-sse -o:\"{texHere}\\\"")), "the folder both name is the step's");
		Check(Said("texgen", Of("texgen", old, $"-sse \"-o:{texHere}\"")).Contains(texHere, StringComparison.Ordinal), "and refused where it is not");
		File.Delete(texPreset);
		Equal("", Said("texgen", Of("texgen", texHere, $"-sse -o:\"{texHere}\\\"")), "the folder on the command line is the step's");
		Check(Said("texgen", Of("texgen", old, $"-sse \"-o:{texHere}\"")).Contains(texHere, StringComparison.Ordinal), "and refused where it is not");

		// the copy kept from the tool's window is what a run puts in place: it counts before the file that stands there
		var setup = Setup.Load(f.SetupFile);
		File.WriteAllText(texPreset, $"[TexGen]\r\nOutputPath={texHere}\r\n");
		ToolSettings.Keep(setup, "texgen", "TexGen", [texPreset]);
		File.WriteAllText(texPreset, $"[TexGen]\r\nOutputPath={old}\r\n");
		Equal("", Said("texgen", Of("texgen", texHere)), "the kept copy names the step's folder");
		Check(Said("texgen", Of("texgen", old)).Contains(texHere, StringComparison.Ordinal), "never the file of today");

		// asked again as the step starts, before the folder it empties is touched
		Directory.CreateDirectory(old);
		File.WriteAllText(Path.Combine(old, "mine.txt"), "x");
		f.WriteSetup(("texgen", Of("texgen", old)));
		var ctx = StepContext(f, "texgen");
		using (ctx.Log) {
			var why = Thrown<StepFailedException>(() => new TexGenStep().Run(ctx, new StepSettings(Of("texgen", old))), "it starts all the same").Message;
			Equal("TR-346", RunnerErrors.Find(why)?.Code, why);
			Check(File.Exists(Path.Combine(old, "mine.txt")), "nothing was moved away");
		}

		// a new setup looks where the preset says
		File.WriteAllText(texPreset, $"[TexGen]\r\nOutputPath={Path.Combine(old, "TexGen_Output")}\\\r\n");
		var made = SetupMaker.Make(f.Exe, f.Instance, "Test", "New", f.Data);
		Equal(Path.Combine(old, "TexGen_Output"), Setup.Str(made.StepSettings("texgen")!, "output_dir"), "TexGen's");
		Equal(dynHere, Setup.Str(made.StepSettings("dyndolod")!, "output_dir"), "DynDOLOD's, whose preset tells nothing");
	}

	// what the DynDOLOD family can be told before a run: its window's mode, an old folder underneath, the preset
	static void T_DynDolodsFolderAndPresetAreReadBeforeARun()
	{
		using var f = new FakeMo2();
		var root = Path.Combine(f.Root, "DynDOLOD");
		var ini = Path.Combine(root, "Edit Scripts", "DynDOLOD", "DynDOLOD_SSE.ini");
		var exe = Path.Combine(root, "DynDOLODx64.exe");
		var preset = Path.Combine(root, "My preset.ini");
		Directory.CreateDirectory(Path.GetDirectoryName(ini)!);
		File.WriteAllText(exe, "");
		File.WriteAllText(ini, "[DynDOLOD]\r\nExpert=0\r\n");
		var mo2Ini = Path.Combine(f.Instance, "ModOrganizer.ini");
		File.WriteAllText(mo2Ini, File.ReadAllText(mo2Ini).Replace("size=1\r\n", "size=2\r\n2\\title=DynDOLOD\r\n2\\binary=" + exe.Replace('\\', '/') + "\r\n2\\arguments=\r\n", StringComparison.Ordinal));
		var settings = new JsonObject { ["executable"] = "DynDOLOD", ["output_dir"] = Path.Combine(root, "DynDOLOD_Output"), ["output_mod"] = "Output A", ["no_terrain_underside"] = true, ["preset"] = preset };
		f.WriteSetup(("dyndolod", settings));
		string Found(IStep a_step, JsonObject a_settings) => string.Join(" | ", a_step.Check(new CheckContext { Setup = Setup.Load(f.SetupFile), Mo2 = Mo2Instance.Load(f.Exe, f.Instance), Profile = ProfileOf(f) },
			new StepSettings(a_settings)).Where(i => i.Blocking).Select(i => RunnerErrors.Find(i.Text)?.Code + " " + i.Text));
		var first = Found(new DynDolodStep(), settings);
		Check(first.Contains("TR-309", StringComparison.Ordinal) && first.Contains("TR-315", StringComparison.Ordinal) && !first.Contains("TR-313", StringComparison.Ordinal), "its wizard, and a preset that is not there: " + first);
		File.WriteAllText(ini, "[DynDOLOD]\r\nExpert=1\r\n");
		File.WriteAllBytes(preset, Encoding.Latin1.GetBytes("[Preset]\r\nName=Forêt\r\nDoTerrainUnderside= 1 \r\nUltraTreeLOD=0\r\n"));
		Equal("", Found(new DynDolodStep(), settings), "Expert mode and the preset there: nothing to say");
		var unnamed = (JsonObject)settings.DeepClone();
		unnamed.Remove("preset");
		var none = Found(new DynDolodStep(), unnamed);
		Check(none.StartsWith("TR-315 ", StringComparison.Ordinal) && none.Contains("no DynDOLOD preset file is set", StringComparison.Ordinal), "never an underside, and no file to say so in: " + none);
		unnamed["no_terrain_underside"] = false;
		Equal("", Found(new DynDolodStep(), unnamed), "nothing asked, no file needed");
		Check(ToolRunner.App.SettingsPanel.LabelOf("preset", "dyndolod").Contains(ToolRunner.App.SettingsPanel.LabelOf("no_terrain_underside", "dyndolod"), StringComparison.Ordinal), "its label says what the file is for");
		var logs = Path.Combine(root, "Logs");
		Directory.CreateDirectory(logs);
		File.WriteAllText(Path.Combine(logs, "DynDOLOD_SSE_log.txt"), "an older version's");
		File.SetLastWriteTimeUtc(Path.Combine(logs, "DynDOLOD_SSE_log.txt"), DateTime.UtcNow.AddDays(-30));
		Check(Found(new DynDolodStep(), settings).StartsWith("TR-313", StringComparison.Ordinal), "a program newer than every log beside it was unpacked over an older one");
		File.SetLastWriteTimeUtc(exe, DateTime.UtcNow.AddDays(-60));
		Equal("", Found(new DynDolodStep(), settings), "a log of its own since: the folder is right");

		var tree = new JsonObject { ["exe"] = exe, ["output_mod"] = "Output A", ["preset"] = preset };
		Check(Found(new TreeLodGenStep(), tree).StartsWith("TR-314", StringComparison.Ordinal), "a preset without Ultra tree LOD would leave TreeLODGen's models unused");

		// the terrain underside: off in the preset for the run, its accented letters and line ends as they were, and back after it
		var ctx = StepContext(f, "dyndolod");
		using var log = ctx.Log;
		DynDolodStep.UndersideOff(ctx, preset);
		Equal("[Preset]\r\nName=Forêt\r\nDoTerrainUnderside=0\r\nUltraTreeLOD=0\r\n", Encoding.Latin1.GetString(File.ReadAllBytes(preset)), "only that one value changed");
		Equal(0, StepKit.PutFilesBack(ctx).Count, "the player's preset goes back");
		Check(Encoding.Latin1.GetString(File.ReadAllBytes(preset)).Contains("DoTerrainUnderside= 1 ", StringComparison.Ordinal), "as it was");
		File.WriteAllText(preset, "[Preset]\r\nUltraTreeLOD=1\r\n");
		Equal("TR-423", RunnerErrors.Find(Thrown<StepFailedException>(() => DynDolodStep.UndersideOff(ctx, preset), "a preset that never says").Message)?.Code, "a preset that does not say stops the step");
		Equal("", Found(new TreeLodGenStep(), tree), "Ultra tree LOD in the preset: nothing to say");
	}

	// real runs ticked xLODGen's LOD levels, the first list in its options, instead of its worldspaces
	static void T_TheWorldspaceListIsTheOneWithNames()
	{
		IReadOnlyList<string> levels = ["", "4", "8", "16", "32"];
		IReadOnlyList<string> worlds = ["Tamriel [WRLD:0000003C]", "DLC2SolstheimWorld [WRLD:04000800]", "MarkarthWorld [WRLD:00016BB4]"];
		Equal<int?>(1, XLodGenStep.PickWorldspaces([levels, worlds]), "the named rows, not the LOD levels before them");
		Equal<int?>(0, XLodGenStep.PickWorldspaces([worlds, levels]), "whichever comes first");
		Equal<int?>(null, XLodGenStep.PickWorldspaces([levels]), "numbers only: no worldspace list yet");
		Equal<int?>(null, XLodGenStep.PickWorldspaces([]), "no list at all");
		Equal("Tamreil, Gone", string.Join(", ", CheckList.NotOffered(["Tamreil", "markarthworld", "Gone"], worlds)), "a name the tool does not offer is found, whatever its letters' case");
		Equal(0, CheckList.NotOffered(["Gone", "All"], worlds).Count, "all asks for no name");
		Equal(0, CheckList.NotOffered([], worlds).Count, "nor does an empty setting");
		Equal("TR-437", RunnerErrors.Find("xLODGen offers none of the worldspaces this step is set to: Gone")?.Code, "with what to do about it");
	}

	// xLODGen's log as it is written for two worldspaces: the numbers behind a mesh are what is in it, no share of the work
	static void T_XLodGenSaysWhichWorldspaceItIsAt()
	{
		var at = new XLodGenStep.WorldsBuilt(2);
		Equal<(string, int)?>(null, at.Look("[00:13] Background Loader: [Update.esm] Processing completed\r\n[00:14] Data from -3,-4 to 2,2\r\n"), "still reading");
		Equal<(string, int)?>(("Tamriel", 1), at.Look("[14:51] Finished LOD level Tamriel.4.-3.-1.btr [4131/28]\r\n[14:52] Finished LOD level Tamriel.32.-7.-1.btr [13204/2044]\r\n"), "the first");
		Equal<(string, int)?>(("Tamriel", 1), at.Look("[14:53] d:\\mods\\xlodgen output\\textures\\terrain\\tamriel\\tamriel.4.-3.-29_n.dds\r\n"), "its textures are the same one");
		Equal<(string, int)?>(("MarkarthWorld", 2), at.Look("[03:38] [MarkarthWorld] Building terrain LOD textures [-48,-3] to [-17,28] 8/4\r\n"), "the second");
		Equal(2, at.All, "of two");
		Equal<(string, int)?>(("Blackreach", 3), at.Look("[03:56] Finished LOD level Blackreach.4.1.1.btr [9905/0]\r\n"), "one more than was counted");
		Equal(3, at.All, "never a third of two");

		using var f = new FakeMo2();
		f.WriteSetup(("xlodgen", new JsonObject()));
		var ctx = StepContext(f, "xlodgen");
		using var log = ctx.Log;
		foreach (var (said, shown) in new (double, double?)[] { (147.5, 1), (-1, 0), (0.25, 0.25), (double.NaN, null), (double.PositiveInfinity, null) }) {
			ctx.Activity("xlodgen", "at work", said);
			Equal(shown, ctx.Journal.Step("xlodgen")!.Progress, "a share is a share: " + said);
		}
	}

	// lines of real logs of xLODGen, TexGen and DynDOLOD whose runs went on to a good end, and one whose did not: a record that xEdit
	// finds fault with has the time before it, what stops the tool stands at the line's start
	static void T_AFaultInARecordIsNoFaultOfTheTool()
	{
		foreach (var fine in new[] {
			"[04:10] Error: record NAVM contains unexpected (or out of order) subrecord  00000000",
			"[04:10] Errors were found in: [NAVM:000BBC06] (in [CELL:00009147] (in Tamriel \"Skyrim\" [WRLD:0000003C] at 31,3))",
			"[01:47] <Error: File not found textures\\landscape\\grass\\VolcanicAshGrass02_n.dds. Used by Meshes\\landscape\\grass\\dlc02volcanicashgrass01.nif>",
		}) {
			Equal<string?>(null, XLodGenStep.LoadError("[00:01] Loading\r\n" + fine + "\r\n[04:11] Generating\r\n"), fine);
			Check(!XLodGenStep.Stopped("[00:01] Loading\r\n" + fine + "\r\n[04:11] Generating\r\n"), fine);
		}
		// (the end of a log that is cut right before the word)
		var long_ = string.Concat(Enumerable.Repeat("[04:09] Processing\r\n", 200)) + "[04:10] Error: record NAVM contains unexpected subrecord\r\n[04:11] Generating\r\n";
		for (var most = 20; most < 120; ++most) {
			var end = XLodGenStep.WholeLines(long_, most);
			Check(!XLodGenStep.Stopped(end) && (end == "" || end.StartsWith('[')), $"the last {most} letters: {end}");
		}
		Equal("a\nb", XLodGenStep.WholeLines("a\nb", 3), "a log that fits is whole");
		const string stops = "Error: Wrong papyrus scripts found for DynDOLOD.DLL Make sure to install the papyrus scripts for DynDOLOD.DLL";
		Equal(stops, XLodGenStep.LoadError("Loading SKSE\\Plugins\\x.json\r\n" + stops + "\r\n"), "what stops it is");
		Check(XLodGenStep.Stopped("Loading SKSE\\Plugins\\x.json\r\n" + stops + "\r\n"), "at any time");
	}

	static void T_SynthesisLoadingErrorIsNotAFailure()
	{
		var t = new DateTime(2026, 10, 27, 23, 29, 20, DateTimeKind.Utc);
		DateTime? since = null;
		Check(!SynthesisStep.StillBlocked(ref since, true, t), "a blocking error just seen is not judged yet");
		Check(!SynthesisStep.StillBlocked(ref since, false, t.AddSeconds(5)), "gone 5 s later (its settings loaded)");
		Check(!SynthesisStep.StillBlocked(ref since, true, t.AddSeconds(40)), "seen again: its clock starts over");
		Check(!SynthesisStep.StillBlocked(ref since, true, t.AddSeconds(69)), "29 s later still not judged");
		Check(SynthesisStep.StillBlocked(ref since, true, t.AddSeconds(70)), "30 s without a break: the step fails");
	}
}
