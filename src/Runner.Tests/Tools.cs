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
			Check(sw.Elapsed < TimeSpan.FromSeconds(40), "within the idle limit, not the deadline: " + sw.Elapsed);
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
			Check(clock.Elapsed < TimeSpan.FromSeconds(60), $"at once: {clock.Elapsed.TotalSeconds:0} s");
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
				for (var i = 0; i < 80; ++i) {
					ctx.Cancel.ThrowIfCancellationRequested();
					Thread.Sleep(100);
				}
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
				for (var i = 0; i < 80 && !ctx.Journal.StopAfterStep; ++i) {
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
				Check(sw.Elapsed < TimeSpan.FromMinutes(2), "the other process begins its " + a_what);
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

	// ------------------------------------------------------------------ Vortex
	// Vortex as this program meets it: its data folder, its record of the last deploy, and its extension's answers, off a folder of
	// the test's own. Asked holds each question; Boxes what Vortex would have asked the player (a file changed outside it)
	sealed class FakeVortex : IDisposable
	{
		readonly FakeMo2 _f;
		readonly Thread _answers;
		readonly Func<bool> _open = Vortex.OpenProbe;
		volatile bool _end;
		public readonly List<(string Id, bool On)> Mods = [];
		public string Game = "skyrimse";
		public readonly List<(string Name, bool On)> Plugins = [];
		public readonly List<string> Asked = [], Boxes = [];
		public string Method = "hardlink_activator";
		// this program under another name: one started as a tool is told from the tests themselves
		public string Tool { get; } = Path.Combine(AppContext.BaseDirectory, $"Vortex test tool {Environment.ProcessId}.exe");
		public string Refuses = "", Active = "Test";
		public string? ToolAt;
		public string ToolArgs = "";
		// further tools on its dashboard
		public readonly List<(string Name, string Path)> More = [];
		public string DataDir => Path.Combine(_f.Root, "Vortex data");
		public string Folder => Path.Combine(DataDir, "tool runner");
		public string Exe => Path.Combine(_f.Root, "Vortex.exe");
		public string GameData => Path.Combine(_f.Game, "Data");
		public string PluginsTxt => Path.Combine(_f.Root, "Local", "plugins.txt");
		public string ProfileDir => Path.Combine(Folder, "profiles", "Test");

		public FakeVortex(FakeMo2 a_f)
		{
			_f = a_f;
			Directory.CreateDirectory(Folder);
			Directory.CreateDirectory(Path.GetDirectoryName(PluginsTxt)!);
			File.WriteAllText(Exe, "");
			File.Copy(Path.Combine(AppContext.BaseDirectory, Path.GetFileNameWithoutExtension(typeof(Program).Assembly.Location) + ".exe"), Tool, true);
			Vortex.Extension.Add(DataDir, null);
			Vortex.OpenProbe = () => true;
			foreach (var m in new[] { "Master Mod", "Base Mod", "Replaced", "Output A", "Output B", "Needs B" }) {
				Mods.Add((m, true));
			}
			foreach (var p in new[] { "MasterMod.esm", "BaseMod.esp", "Old.esp", "OutA.esp", "OutB.esp", "NeedsB.esp" }) {
				Plugins.Add((p, true));
			}
			Deploy();
			Write();
			_answers = new Thread(() => {
				while (!_end) {
					foreach (var ask in Directory.GetFiles(Folder, "ask *.txt")) {
						try {
							var q = File.ReadAllText(ask);
							File.Delete(ask);
							string said;
							if (q == "deploy" && Question != "") {
								var waits = Path.Combine(Folder, "wait" + Path.GetFileName(ask)[3..]);
								Files.WriteAtomic(waits, "asks " + Question);
								for (var sw = Stopwatch.StartNew(); Question != "" && !_end; Thread.Sleep(20)) {
								}
								File.Delete(waits);
							}
							lock (Asked) {
								Asked.Add(q);
								said = Refuses != "" && q.StartsWith(Refuses, StringComparison.Ordinal) ? "not done: a test says so" : Answer(q);
							}
							Write();
							Files.WriteAtomic(Path.Combine(Folder, "done" + Path.GetFileName(ask)[3..]), said);
						} catch (IOException) {
							// (still being written: the next look finds it)
						}
					}
					Thread.Sleep(20);
				}
			}) { IsBackground = true };
			_answers.Start();
		}

		string Answer(string a_q)
		{
			var w = a_q.Split(' ', 3);
			switch (w[0]) {
			case "deploy":
				Deploy();
				return "deployed";
			case "rules":
				foreach (var o in JsonNode.Parse(a_q[6..])!.AsArray()) {
					var mod = (string)o!["mod"]!;
					Rules.RemoveAll(r => r.Ours && r.Mod == mod);
					Rules.AddRange(o["over"]!.AsArray().Select(x => (mod, (string)x!, true)).Where(r => !Rules.Any(p => !p.Ours && (p.Mod, p.Over) == (r.Item2, r.mod))));
				}
				return "ok";
			case "drop":
				if (!Made.Contains(a_q[5..]) || Directory.Exists(Path.Combine(_f.Mods, a_q[5..]))) {
					return "not taken out";
				}
				Mods.RemoveAll(m => m.Id == a_q[5..]);
				return "ok";
			case "order":
				Orders.Clear();
				foreach (var o in JsonNode.Parse(a_q[6..])!.AsArray()) {
					var (late, early) = ((string)o!["plugin"]!, (string)o["after"]!);
					Orders.Add(late + " after " + early);
					if (Plugins.FindIndex(p => p.Name == late) is var at && at < Plugins.FindIndex(p => p.Name == early)) {
						Plugins.Insert(Plugins.FindIndex(p => p.Name == early) + 1, Plugins[at]);
						Plugins.RemoveAt(at);
					}
				}
				File.WriteAllText(Path.Combine(Folder, "plugin rules.json"), a_q[6..]);
				return "ok";
			case "add":
				Mods.Add((a_q[4..], false));
				Made.Add(a_q[4..]);
				return "added " + a_q[4..];
			case "mod":
				Mods[Mods.FindIndex(m => m.Id == w[2])] = (w[2], w[1] == "1");
				return "ok";
			case "plugin":
				Plugins.RemoveAll(p => p.Name.Equals(w[2], StringComparison.OrdinalIgnoreCase));
				Plugins.Add((w[2], w[1] == "1"));
				return "ok";
			default:
				return "unknown question";
			}
		}

		public void Write()
		{
			File.WriteAllLines(PluginsTxt, ["# made by Vortex", .. Plugins.Select(p => (p.On ? "*" : "") + p.Name)]);
			// (another game managed: its name is all the extension tells)
			if (Game != "skyrimse") {
				Files.WriteAtomic(Path.Combine(Folder, "state.json"), new JsonObject { ["game"] = Game }.ToJsonString());
				return;
			}
			Files.WriteAtomic(Path.Combine(Folder, "state.json"), new JsonObject {
				["speaks"] = Vortex.Speaks, ["game"] = "skyrimse", ["gameDir"] = _f.Game, ["profile"] = Active, ["staging"] = _f.Mods, ["downloads"] = Path.Combine(_f.Root, "Downloads"), ["downloading"] = 0, ["pluginsTxt"] = PluginsTxt,
				["mods"] = new JsonArray([.. Mods.Select(m => (JsonNode)new JsonObject { ["id"] = m.Id, ["folder"] = m.Id, ["name"] = m.Id, ["on"] = m.On, ["made"] = Made.Contains(m.Id) })]),
				["tools"] = new JsonArray([.. More.Prepend(("The tool", ToolAt ?? Tool)).Select(t => (JsonNode)new JsonObject { ["name"] = t.Item1, ["path"] = t.Item2, ["args"] = ToolArgs })]),
			}.ToJsonString());
		}

		string Manifest => Path.Combine(GameData, "vortex.deployment.json");

		// "Mod after Over", the player's and Tool Runner's
		public readonly List<(string Mod, string Over, bool Ours)> Rules = [];

		// The order it deploys in (mod_management/util/sort.ts): the mods as its database lists them - by their names, once it was started
		// anew - and each behind the ones a rule puts before it
		List<string> InOrder()
		{
			var on = Mods.Where(m => m.On && Directory.Exists(Path.Combine(_f.Mods, m.Id))).Select(m => m.Id).ToList();
			if (Restarted) {
				on.Sort(StringComparer.Ordinal);
			}
			var order = new List<string>();
			void Visit(string a_id)
			{
				if (!order.Contains(a_id)) {
					foreach (var r in Rules.Where(r => r.Mod == a_id && on.Contains(r.Over))) {
						Visit(r.Over);
					}
					order.Add(a_id);
				}
			}
			on.ForEach(Visit);
			return order;
		}

		public bool Restarted;
		// a question of its own stands open: it deploys only once that is answered ("")
		public volatile string Question = "";
		public readonly List<string> Orders = [], Made = [];

		// the mods it asks about at its next start, "Mods changed on disk" (mod_management/util/refreshMods.ts)
		public List<string> ChangedOnDisk() => [.. Mods.Select(m => m.Id).Where(m => !Directory.Exists(Path.Combine(_f.Mods, m))),
			.. Directory.GetDirectories(_f.Mods).Select(d => Path.GetFileName(d)!).Where(d => !Mods.Any(m => m.Id.Equals(d, StringComparison.OrdinalIgnoreCase)))];

		// the pairs it refuses to start the game for (mod-dependency-manager/src/unsolvedConflictsCheck.ts): a file in both, no rule on it
		public List<string> Unresolved()
		{
			var held = InOrder().ToDictionary(m => m, m => Files.Under(Path.Combine(_f.Mods, m)).Where(f => f.Name != "meta.ini")
				.Select(f => Path.GetRelativePath(Path.Combine(_f.Mods, m), f.FullName)).ToHashSet(StringComparer.OrdinalIgnoreCase));
			return [.. from a in held.Keys from b in held.Keys where string.CompareOrdinal(a, b) < 0 && held[a].Overlaps(held[b]) &&
				!Rules.Any(r => (r.Mod, r.Over) == (a, b) || (r.Mod, r.Over) == (b, a)) select a + " / " + b];
		}

		// its deploy: what changed outside it since the last one is a question first, then the old links go and the ticked mods' files
		// are linked, the later mod's over the earlier's
		void Deploy()
		{
			var last = File.Exists(Manifest) ? JsonNode.Parse(File.ReadAllText(Manifest))!["files"]!.AsArray().Select(f => ((string)f!["relPath"]!, (string)f["source"]!)).ToList() : [];
			foreach (var (rel, source) in last) {
				var (own, there) = (Path.Combine(_f.Mods, source, rel), Path.Combine(GameData, rel));
				if (File.Exists(own) != File.Exists(there) || (File.Exists(own) && !Linked(own, there))) {
					Boxes.Add(rel);
				}
			}
			last.ForEach(l => File.Delete(Path.Combine(GameData, l.Item1)));
			var now = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
			foreach (var id in InOrder()) {
				foreach (var f in Files.Under(Path.Combine(_f.Mods, id)).Where(f => f.Name != "meta.ini")) {
					now[Path.GetRelativePath(Path.Combine(_f.Mods, id), f.FullName)] = id;
				}
			}
			foreach (var (rel, id) in now) {
				var there = Path.Combine(GameData, rel);
				Directory.CreateDirectory(Path.GetDirectoryName(there)!);
				// (a file of nobody's in the way is set aside, and comes back when the mod's goes: LinkingDeployment.ts, BACKUP_TAG)
				if (File.Exists(there)) {
					File.Move(there, there + ".vortex_backup");
				}
				Link(there, Path.Combine(_f.Mods, id, rel));
			}
			foreach (var aside in last.Select(l => l.Item1).Where(r => !now.ContainsKey(r) && File.Exists(Path.Combine(GameData, r + ".vortex_backup")))) {
				File.Move(Path.Combine(GameData, aside + ".vortex_backup"), Path.Combine(GameData, aside));
			}
			foreach (var gone in Plugins.Where(p => !File.Exists(Path.Combine(GameData, p.Name))).ToList()) {
				Plugins.Remove(gone);
			}
			foreach (var made in now.Keys.Where(r => Path.GetExtension(r) is ".esp" or ".esm" && !Plugins.Any(p => p.Name.Equals(r, StringComparison.OrdinalIgnoreCase)))) {
				Plugins.Add((made, false));
			}
			File.WriteAllText(Manifest, new JsonObject { ["version"] = 1, ["deploymentMethod"] = Method,
				["files"] = new JsonArray([.. now.Select(n => (JsonNode)new JsonObject { ["relPath"] = n.Key, ["source"] = n.Value, ["target"] = "",
					["time"] = new DateTimeOffset(File.GetLastWriteTimeUtc(Path.Combine(GameData, n.Key))).ToUnixTimeMilliseconds() })]) }.ToJsonString());
		}

		public void Link(string a_there, string a_own)
		{
			using var p = Process.Start(new ProcessStartInfo("cmd.exe", $"/d /c mklink /H \"{a_there}\" \"{a_own}\"") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true })!;
			p.WaitForExit();
		}

		// one file under two names: what is written through one is read through the other
		static bool Linked(string a_a, string a_b)
		{
			var at = File.GetLastWriteTimeUtc(a_a);
			try {
				File.SetLastWriteTimeUtc(a_a, new DateTime(2001, 2, 3, 4, 5, 6, DateTimeKind.Utc));
				return File.GetLastWriteTimeUtc(a_b) == new DateTime(2001, 2, 3, 4, 5, 6, DateTimeKind.Utc);
			} finally {
				File.SetLastWriteTimeUtc(a_a, at);
			}
		}

		public Setup SetupFor(params (string Step, JsonObject Settings)[] a_steps)
		{
			var setup = _f.WriteSetup(a_steps);
			setup.Root["mo2"] = new JsonObject { ["exe"] = Exe, ["instance"] = DataDir, ["profile"] = "Test" };
			setup.Save();
			return Setup.Load(_f.SetupFile);
		}

		public string List(string a_name) => File.ReadAllText(Path.Combine(ProfileDir, a_name)).ReplaceLineEndings(" ").Trim();
		public string OnNow => string.Join(" ", Mods.Where(m => m.On).Select(m => m.Id));

		public void Dispose()
		{
			_end = true;
			_answers.Join();
			// (a test that failed half way leaves one running, and every test after it would find its file in use)
			EndFrom(Path.GetFileName(Tool), AppContext.BaseDirectory);
			File.Delete(Tool);
			Vortex.OpenProbe = _open;
		}
	}

	// Each output wins over the mods it shares a file with and over the outputs of earlier steps, whatever order Vortex lists them in; a
	// rule of the player's stays, a mod without such a file gets none, and Vortex has no conflict left to refuse a start for
	static void T_AnOutputWinsInVortex()
	{
		using var f = new FakeMo2();
		using var v = new FakeVortex(f);
		void Mesh(string a_mod, string a_rel)
		{
			Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(f.Mods, a_mod, a_rel))!);
			File.WriteAllText(Path.Combine(f.Mods, a_mod, a_rel), a_mod);
		}
		foreach (var m in new[] { "Zebra meshes", "Zebra sounds", "The player's last word" }) {
			v.Mods.Add((m, true));
		}
		Mesh("Zebra meshes", @"meshes\rocks\a.nif");
		Mesh("Zebra meshes", @"meshes\rocks\b.nif");
		Mesh("Zebra sounds", @"sound\a.wav");
		Mesh("The player's last word", @"Meshes\Rocks\C.nif");
		Mesh("Output A", @"meshes\rocks\a.nif");
		Mesh("Output A", @"meshes\rocks\c.nif");
		Mesh("Output B", @"meshes\rocks\a.nif");
		Mesh("Output B", @"meshes\rocks\b.nif");
		v.Rules.Add(("The player's last word", "Output A", false));
		v.Restarted = true;
		v.Write();
		// (the step of B is the earlier one)
		var setup = v.SetupFor(("xlodgen", new JsonObject { ["output_mod"] = "Output B" }), ("pgpatcher", new JsonObject { ["output_mod"] = "Output A" }));
		var mo2 = Mo2Instance.Load(v.Exe, v.DataDir).Making(setup);
		Check(v.Unresolved().Count > 0, "without a rule Vortex would refuse to start the game");
		mo2.Vortex!.Push("Test", RunLog.Null, CancellationToken.None);
		string Now(string a_file) => File.ReadAllText(Path.Combine(v.GameData, "meshes", "rocks", a_file));
		Equal("Output A|Output B|The player's last word", $"{Now("a.nif")}|{Now("b.nif")}|{Now("c.nif")}", "the later step's file, the output's over the mod's, the player's rule");
		Equal("", string.Join(", ", v.Unresolved()), "nothing left to ask");
		// (the sorting had the later step's plugin first: OutA.esp, OutB.esp)
		Equal("OutA.esp after OutB.esp", string.Join(", ", v.Orders), "a plugin rule, only where the sorting has them the wrong way round");
		var asked = v.Asked.Count(q => q.StartsWith("order", StringComparison.Ordinal));
		mo2.Vortex.Push("Test", RunLog.Null, CancellationToken.None);
		Equal(asked, v.Asked.Count(q => q.StartsWith("order", StringComparison.Ordinal)), "and it is not asked for again");
		Equal("Output A>Output B, Output A>Zebra meshes, Output B>Zebra meshes", string.Join(", ", v.Rules.Where(r => r.Ours).Select(r => r.Mod + ">" + r.Over).Order(StringComparer.Ordinal)),
			"a rule for each mod that shares a file, no other");
		// the next build holds another file: its rules go with it
		File.Delete(Path.Combine(f.Mods, "Output B", "meshes", "rocks", "a.nif"));
		File.Delete(Path.Combine(f.Mods, "Output B", "meshes", "rocks", "b.nif"));
		Mesh("Output B", @"sound\a.wav");
		Mo2Instance.Load(v.Exe, v.DataDir).Making(setup).Vortex!.Push("Test", RunLog.Null, CancellationToken.None);
		Equal("Output A>Zebra meshes, Output B>Zebra sounds", string.Join(", ", v.Rules.Where(r => r.Ours).Select(r => r.Mod + ">" + r.Over).Order(StringComparer.Ordinal)), "another build, other rules");
	}

	// Vortex's mods, plugins and tools read as an instance's; what the player switched there comes in, what a run switched stays
	static void T_VortexReadsAsAnInstance()
	{
		using var f = new FakeMo2();
		using var v = new FakeVortex(f);
		var mo2 = Mo2Instance.Load(v.Exe, v.DataDir);
		Check(mo2.Vortex != null, "it is Vortex's");
		Equal("Test", mo2.SelectedProfile, "its active profile");
		Check(Files.SamePath(f.Game, mo2.GameDir) && Files.SamePath(f.Mods, mo2.ModsDir) && mo2.Executable("The tool") != null, "the game, the staging folder and the tools: " + mo2.GameDir + " " + mo2.ModsDir);
		var profile = new Profile(mo2, "Test", () => false);
		Equal(6, profile.States().Count(s => s.Value == '+'), "the ticked mods");
		Equal("*MasterMod.esm *BaseMod.esp *Old.esp *OutA.esp *OutB.esp *NeedsB.esp", v.List("plugins.txt"), "the plugins in Vortex's order");
		// a switch of a run's not yet in Vortex, and one of the player's in Vortex: both stand after the next look
		profile.SetMods([], ["Replaced"], RunLog.Null);
		v.Mods[v.Mods.FindIndex(m => m.Id == "Base Mod")] = ("Base Mod", false);
		v.Mods.Add(("New Mod", true));
		v.Mods.RemoveAll(m => m.Id == "Needs B");
		v.Write();
		_ = Mo2Instance.Load(v.Exe, v.DataDir);
		var list = v.List("modlist.txt");
		Check(list.StartsWith("+New Mod +Output B +Output A -Replaced", StringComparison.Ordinal) && list.Contains("-Replaced", StringComparison.Ordinal) && list.Contains("-Base Mod", StringComparison.Ordinal) && !list.Contains("Needs B", StringComparison.Ordinal), "both changes: " + list);
		// a tool set up here stays in the ini when Vortex's are read again
		File.WriteAllText(Path.Combine(f.Root, "Other.exe"), "");
		var ini = Path.Combine(v.Folder, "ModOrganizer.ini");
		File.WriteAllText(ini, ToolFinder.WithExecutable(File.ReadAllText(ini), "Other", Path.Combine(f.Root, "Other.exe"), ""));
		Check(Mo2Instance.Load(v.Exe, v.DataDir) is var again && again.Executable("Other") != null && again.Executable("The tool") != null, "each tool stays");
		// a plugin another program wrote into the list a second time is one plugin
		v.Plugins.Add(("OLD.esp", false));
		v.Write();
		_ = Mo2Instance.Load(v.Exe, v.DataDir);
		Equal(1, v.List("plugins.txt").Split(' ').Count(p => p.Contains("old.esp", StringComparison.OrdinalIgnoreCase)), "listed twice, it stands once: " + v.List("plugins.txt"));
	}

	// the sentences that are not true of Vortex with its name put in have their own, in every language the program comes with
	static void T_VortexHasItsOwnSentences()
	{
		var own = new Dictionary<string, string>(ToolRunner.App.WindowWords.OnVortex, StringComparer.Ordinal);
		// (what to do about a problem and what the engine says, where it is something else on Vortex)
		foreach (var todo in RunnerErrors.All.Select(e => e.Todo).Concat(ToolErrors.Advice).Concat(Verdicts.Forms).Concat(Verdicts.Tails).Concat(Reasons.Forms).Concat(Doings.Forms).Concat(Shares.Forms).Where(Vortex.SaysElse)) {
			own[todo] = Vortex.Words(todo);
			Equal(own[todo], ToolRunner.App.WindowWords.Word(todo, true), "said its own way");
		}
		Check(own.Count > ToolRunner.App.WindowWords.OnVortex.Count + 5, "the advice was looked at");
		foreach (var lang in ToolRunner.App.WindowWords.Shipped()) {
			var words = JsonNode.Parse(ToolRunner.App.WindowWords.ShippedText(lang)!)!.AsObject();
			foreach (var (mo2, vortex) in own) {
				Check(words.ContainsKey(mo2), $"{lang}: it still says {mo2}");
				var said = (string?)words[vortex] ?? "";
				Check(said != "" && !said.Contains("Mod Organizer", StringComparison.Ordinal) && !said.Contains("MO2", StringComparison.Ordinal), $"{lang}: {vortex}");
				Equal(vortex.Count(c => c == '{'), said.Count(c => c == '{'), $"{lang}: the places in {vortex}");
			}
		}
		const string undo = "Each output goes back to what it was before this run, and the mod and plugin lists too. Mod Organizer closes for it. Mods ticked, unticked or installed since stay as they are; a change of order goes back with the lists. This run's outputs stay in its backup.";
		Check(ToolRunner.App.WindowWords.Word(undo, true).Contains("Vortex stays open", StringComparison.Ordinal), "the undo's question on Vortex");
		Equal(undo, ToolRunner.App.WindowWords.Word(undo, false), "and on Mod Organizer");
		Equal("Vortex open", ToolRunner.App.WindowWords.Word("Mod Organizer open", true), "a text of no sentence of its own has the name put in");
		// a language that bends the name says the other one bent as well: no text of any language is left with a piece of the first
		try {
			foreach (var lang in ToolRunner.App.WindowWords.Shipped()) {
				var words = ToolRunner.App.WindowWords.Read(ToolRunner.App.WindowWords.ShippedText(lang)!, out _)!;
				ToolRunner.App.WindowWords.Use(words, lang);
				foreach (var key in words.Keys.Where(k => k.Contains("Mod Organizer", StringComparison.Ordinal) && !k.Contains('\\', StringComparison.Ordinal))) {
					// (the file of that name is there with Vortex too: this program's own)
					var said = ToolRunner.App.WindowWords.Word(key, true).Replace("ModOrganizer.ini", "", StringComparison.Ordinal);
					Check(!said.Contains("Organizer", StringComparison.Ordinal) && !said.Contains("Vortex'ı", StringComparison.Ordinal) && !said.Contains("Vortex'd", StringComparison.Ordinal), $"{lang}: {said}");
				}
			}
		} finally {
			ToolRunner.App.WindowWords.Use(new Dictionary<string, string>());
		}
	}

	// what a check finds or a run stops with reaches the window in Vortex's words: each is found again and said in its language, of Vortex
	static void T_WhatVortexIsToldIsInTheWindowsLanguage()
	{
		var spoken = Vortex.Spoken;
		try {
			foreach (var lang in ToolRunner.App.WindowWords.Shipped()) {
				var words = ToolRunner.App.WindowWords.Read(ToolRunner.App.WindowWords.ShippedText(lang)!, out _)!;
				ToolRunner.App.WindowWords.Use(words, lang);
				Vortex.Spoken = true;
				var seen = 0;
				foreach (var key in words.Keys.Where(k => k.Length > 14 && !k.Contains('\n', StringComparison.Ordinal) && !k.Contains("{0}", StringComparison.Ordinal) && Vortex.Words(k) != k)) {
					// (what only the window itself says has its own words there: OnVortex)
					if (ToolRunner.App.WindowWords.OnVortex.ContainsKey(key) || words.ContainsKey(Vortex.Words(key))) {
						continue;
					}
					++seen;
					var said = ToolRunner.App.WindowWords.Reason(Vortex.Words(key));
					Equal(ToolRunner.App.WindowWords.Word(key), said, $"{lang}: {key}");
					Check(said != Vortex.Words(key) && !said.Contains("Mod Organizer", StringComparison.Ordinal), $"{lang}: {said}");
				}
				Check(seen > 40, $"{lang}: {seen} looked at");
			}
			ToolRunner.App.WindowWords.Use(ToolRunner.App.WindowWords.Read(ToolRunner.App.WindowWords.ShippedText("Deutsch")!, out _)!, "Deutsch");
			foreach (var (mo2, german) in new[] {
				("Mod Organizer's executable \"xLODGen\" points at C:\\Vortex\\x.exe, which does not exist", "das Tool „xLODGen“ in Vortex zeigt auf C:\\Vortex\\x.exe, das es nicht gibt"),
				("Mod Organizer has no profile \"MO2 one\"", "Vortex hat kein Profil „MO2 one“"),
			}) {
				Equal(german.Replace("MO2 one", Vortex.Words("MO2 one"), StringComparison.Ordinal), ToolRunner.App.WindowWords.Reason(Vortex.Words(mo2)), "with values in it");
			}
			// what the extension answers (AddOn\vortex\index.js) stands in the refusal, and is said in the language too
			using (var js = new StreamReader(typeof(Vortex).Assembly.GetManifestResourceStream("VortexIndex")!)) {
				var answers = System.Text.RegularExpressions.Regex.Matches(js.ReadToEnd(), @"return (['`])((?:not deployed|Vortex )(?:\\.|[^\n\\])*?)\1(?:\s*\+ '([^']*)')?").Select(m => (m.Groups[2].Value + m.Groups[3].Value)
					.Replace("\\'", "'", StringComparison.Ordinal).Replace("${left.join(', ')}", "a.exe, b.exe", StringComparison.Ordinal)).Select(a => a.EndsWith(": ", StringComparison.Ordinal) ? a + "EBUSY" : a).ToList();
				Check(answers.Count == 6 && answers.Contains("not deployed: Vortex still takes a.exe, b.exe for running") && answers.Contains("not deployed: EBUSY"), "each answer found in it: " + string.Join(" | ", answers));
				foreach (var lang in ToolRunner.App.WindowWords.Shipped()) {
					ToolRunner.App.WindowWords.Use(ToolRunner.App.WindowWords.Read(ToolRunner.App.WindowWords.ShippedText(lang)!, out _)!, lang);
					foreach (var a in answers) {
						var (said, why) = (ToolRunner.App.WindowWords.Reason($"Vortex refused \"deploy\": {a}"), ToolRunner.App.WindowWords.Reason(a));
						Check(why != a && !said.Contains(a, StringComparison.Ordinal) && said.EndsWith(why, StringComparison.Ordinal), $"{lang}: {said}");
					}
				}
			}
			ToolRunner.App.WindowWords.Use(ToolRunner.App.WindowWords.Read(ToolRunner.App.WindowWords.ShippedText("Deutsch")!, out _)!, "Deutsch");
			Equal("Vortex ist nicht offen –", ToolRunner.App.WindowWords.Reason("Vortex is not open - open it on Skyrim Special Edition: a run switches mods and deploys through it")[..24], "what only Vortex is told");
			Equal("Vortex fragt etwas („A, b“) – antworte dort, der Lauf geht danach weiter", ToolRunner.App.WindowWords.Asked("Vortex asks something (\"A, b\") - answer it there, the run goes on after it"), "what a run waits for");
		} finally {
			Vortex.Spoken = spoken;
			ToolRunner.App.WindowWords.Use(new Dictionary<string, string>());
		}
	}

	// the engine's own messages: what is not true of Vortex is said another way, and each still finds its advice
	static void T_VortexMessagesKeepTheirAdvice()
	{
		foreach (var (mo2, vortex) in new[] {
			("Mod Organizer has no executable called \"xLODGen\" (Executables list)", "Vortex's dashboard has no tool called \"xLODGen\""),
			("Faster Archives' window is left open - choose Cancel in it, or let it finish; Mod Organizer closes once that window has", "Faster Archives' window is left open - choose Cancel in it, or let it finish; the run goes on once that window has closed"),
			("Synthesis still wants a build inside Mod Organizer: 1 error", "Synthesis still wants a build: 1 error"),
		}) {
			Equal(vortex, Vortex.Words(mo2), "said of Vortex");
		}
		// (but the one of a Mod Organizer that does not start: this program never starts Vortex, so nobody is told that of it)
		foreach (var part in RunnerErrors.All.SelectMany(e => e.Any).Where(p => p != "could not start Mod Organizer: ")) {
			var said = Vortex.Words(part);
			Equal(RunnerErrors.Find(part)?.Code, RunnerErrors.Find(said)?.Code, $"the advice for \"{said}\"");
		}
		foreach (var text in RunnerErrors.All.SelectMany(e => new[] { e.What, e.Todo }).Select(Vortex.Words)) {
			Check(!new[] { "Vortex's Executables", "gears button", "left pane", "last row of the mod list", "F5 in Vortex", "Vortex's overwrite" }.Any(w => text.Contains(w, StringComparison.Ordinal)), text);
		}
	}

	// a text about the mod manager in a Vortex player's words, a path in it as it is
	static void T_VortexWordsLeavePathsAlone()
	{
		Equal("close Vortex first (Vortex's list, Vortex.exe)", Vortex.Words("close Mod Organizer first (MO2's list, ModOrganizer.exe)"), "the words");
		Equal("the program (ModOrganizer.exe or Vortex.exe)", Vortex.Words("the program (ModOrganizer.exe or Vortex.exe)"), "one that names both");
		Equal("(or run it from Vortex) or Vortex, whichever", Vortex.Words("(or run it from Mod Organizer 2) or Mod Organizer 2, whichever"), "its full name");
		Equal("it is not in Vortex's dashboard", Vortex.Words("it is not in Mod Organizer's Executables list"), "where Vortex keeps its tools");
		Equal("Vortex를 닫으세요, 关闭Vortex后", Vortex.Words("Mod Organizer를 닫으세요, 关闭Mod Organizer后"), "with a letter that is not Latin right beside it");
		foreach (var path in new[] { @"C:\Games\MO2\mods\A", @"C:\Mod Organizer 2\ModOrganizer.exe", @"D:\Mod Organizer\x.txt", "D:/MO2/x", "SOMO2 MO2x" }) {
			Equal(path, Vortex.Words(path), "a path");
		}
		Equal("no Mod Organizer here", Vortex.Own("no Mod Organizer here"), "said only for a Vortex setup");
		// what the command line prints is said through this one: the warnings about old outputs, the plan, the check
		var spoken = Vortex.Spoken;
		try {
			Vortex.Spoken = true;
			var (mod, path) = ("Old Mod", @"C:\MO2\mods\A");
			Equal(@"Old Mod is switched off in Vortex now (C:\MO2\mods\A)", Reasons.English($"{mod} is switched off in Mod Organizer now ({path})"), "on the command line");
		} finally {
			Vortex.Spoken = spoken;
		}
	}

	// what stops a start with Vortex, in its own words, each with its entry
	static void T_VortexIsCheckedBeforeARun()
	{
		using var f = new FakeMo2();
		using var v = new FakeVortex(f);
		var setup = v.SetupFor(("shaders", new JsonObject()));
		List<Issue> Found(string a_profile = "Test") => [.. Mo2Instance.Load(v.Exe, v.DataDir).Vortex!.Check(a_profile, ["shaders"])];
		Equal(0, Found().Count, "all as it should be: " + string.Join(" | ", Found().Select(i => i.Text)));
		void Says(string a_part, string a_code, string a_profile = "Test")
		{
			var i = Found(a_profile).Find(x => x.Text.Contains(a_part, StringComparison.Ordinal));
			Check(i is { Blocking: true }, a_part + ": " + string.Join(" | ", Found(a_profile).Select(x => x.Text)));
			Equal(a_code, RunnerErrors.Find(i!.Text)?.Code, a_part);
		}
		Vortex.OpenProbe = () => false;
		Says("Vortex is not open", "TR-454");
		Vortex.OpenProbe = () => true;
		Says("has the profile", "TR-454", "Another");
		Directory.CreateDirectory(Path.Combine(v.GameData, "ShaderCache"));
		Equal(0, Found().Count, "an empty folder is no cache");
		File.WriteAllText(Path.Combine(v.GameData, "ShaderCache", "a.bin"), "x");
		Says("loose ShaderCache", "TR-454");
		Directory.Delete(Path.Combine(v.GameData, "ShaderCache"), true);
		File.WriteAllText(Path.Combine(v.GameData, "vortex.deployment.json"), "{\"deploymentMethod\":\"move_activator\",\"files\":[]}");
		Says("moving files", "TR-454");
		// just started, Vortex has written no plugin list yet: that is waited for, no plugin is lost by it and nothing is called damaged
		var (written, lists) = (File.ReadAllBytes(v.PluginsTxt), v.List("plugins.txt"));
		foreach (var there in new[] { true, false }) {
			if (there) {
				File.WriteAllText(v.PluginsTxt, "");
			} else {
				File.Delete(v.PluginsTxt);
			}
			Says("not written its plugin list yet", "TR-454");
			Equal(lists, v.List("plugins.txt"), "the list here stays as it was");
		}
		// ... and one with no plugin in it, or no mod, is no damaged one either
		var mods = v.Mods.ToList();
		v.Mods.Clear();
		v.Write();
		File.WriteAllText(v.PluginsTxt, "# Automatically generated by Vortex\r\n");
		Check(!Found().Any(i => i.Text.Contains("plugin list", StringComparison.Ordinal)) && !Mo2Instance.Load(v.Exe, v.DataDir).DamagedLists("Test").Any(), "empty lists: " + string.Join(" | ", Mo2Instance.Load(v.Exe, v.DataDir).DamagedLists("Test")));
		v.Mods.AddRange(mods);
		v.Write();
		File.WriteAllBytes(v.PluginsTxt, written);
		Equal(lists, (Found(), v.List("plugins.txt")).Item2, "and all of them are back");
		// the whole check says Vortex, never Mod Organizer
		var all = Preflight.Run(setup, Mo2Instance.Load(v.Exe, v.DataDir), ["shaders"]);
		Check(!all.Any(i => i.Text.Contains("Mod Organizer", StringComparison.Ordinal) || i.Text.Contains("MO2", StringComparison.Ordinal)), string.Join(" | ", all.Select(i => i.Text)));
		// no list yet, and no extension
		File.Delete(Path.Combine(v.Folder, "state.json"));
		Equal("TR-454", RunnerErrors.Find(Thrown<FileNotFoundException>(() => Mo2Instance.Load(v.Exe, v.DataDir), "no list").Message)?.Code, "no list yet");
		Directory.Delete(Path.Combine(v.DataDir, "plugins"), true);
		Check(Thrown<FileNotFoundException>(() => Mo2Instance.Load(v.Exe, v.DataDir), "no extension").Message.Contains("Add to Vortex", StringComparison.Ordinal), "it says how to add it");
		Check(!Vortex.Extension.Present(v.DataDir), "nothing was added by itself");
	}

	// a whole run with Vortex: a tool writes into Data, its files reach the output mod, Vortex holds the mod and its plugin at the end
	// and never had to ask the player about a changed file; then the run undone, and Vortex holds what it held
	static void T_AWholeRunWithVortex()
	{
		using var f = new FakeMo2();
		using var v = new FakeVortex(f);
		// a file of the player's own, loose in Data, and one Vortex deployed that the tool writes over
		File.WriteAllText(Path.Combine(v.GameData, "mine.txt"), "mine");
		var before = v.OnNow;
		var setup = v.SetupFor(("landscapefixer", new JsonObject { ["output_mod"] = "Output A" }), ("synthesis", new JsonObject { ["output_mod"] = "Made Here" }));
		var image = Path.GetFileName(v.Tool);
		string? inData = null;
		var firstSeen = false;
		void Tool(RunContext a_ctx, string a_mod, string a_plugin)
		{
			StepKit.ParkMod(a_ctx, "landscapefixer", a_mod);
			StepKit.EnsureOutput(a_ctx, a_mod);
			using (var p = a_ctx.Control.RunExecutable("The tool", image, $"generate --output \"{Path.Combine(v.GameData, "textures", a_mod)}\"", a_ctx.Cancel)) {
				p.WaitForExit();
				firstSeen = File.Exists(Path.Combine(v.GameData, "textures", "Output A", "tree 0.nif"));
				// (what it writes over a deployed file: a new one in its place, as programs that save safely do)
				File.Delete(Path.Combine(v.GameData, "Old.esp"));
				FakeMo2.Plugin(Path.Combine(v.GameData, "Old.esp"), false, "MasterMod.esm");
				FakeMo2.Plugin(Path.Combine(v.GameData, a_plugin), false);
			}
			StepKit.CloseTool(a_ctx, image);
			var ow = a_ctx.Mo2.OverwriteDir;
			inData = string.Join(" ", Files.Under(ow).Select(x => Path.GetRelativePath(ow, x.FullName)).Order(StringComparer.Ordinal));
			Files.Move(Path.Combine(ow, a_plugin), Path.Combine(a_ctx.Mo2.ModDir(a_mod), a_plugin), true);
			Directory.Move(Path.Combine(ow, "textures"), Path.Combine(a_ctx.Mo2.ModDir(a_mod), "textures"));
			File.Delete(Path.Combine(ow, "Old.esp"));
			a_ctx.SetAfter(a_mod);
		}
		StepRegistry.Replace(new FakeStep("landscapefixer", (ctx, s) => Tool(ctx, "Output A", "OutA.esp")));
		StepRegistry.Replace(new FakeStep("synthesis", (ctx, s) => Tool(ctx, "Made Here", "Made.esp")));
		var r = Runner.Run(new RunRequest(f.SetupFile, f.Data));
		Equal(RunState.Finished, r.State, r.Verdict);
		var log = File.ReadAllText(Path.Combine(r.Folder!, "log.txt"));
		Check(inData == @"Made.esp Old.esp textures\Made Here\TreeLODGen_report.csv textures\Made Here\told.txt textures\Made Here\tree 0.nif textures\Made Here\tree 1.nif textures\Made Here\tree 2.nif", "what a tool wrote into Data was collected: " + inData);
		Check(firstSeen, "the second tool saw the first one's output in the game folder");
		Equal(0, v.Boxes.Count, "Vortex never had to ask: " + string.Join(" ", v.Boxes));
		Check(v.Mods.Contains(("Made Here", true)) && v.Mods.Contains(("Output A", true)), "the outputs are mods of Vortex's, on: " + v.OnNow);
		Check(v.Plugins.Contains(("Made.esp", true)) && v.Plugins.Contains(("OutA.esp", true)), "and their plugins: " + string.Join(" ", v.Plugins));
		Equal("BaseMod.esp Made.esp MasterMod.esm NeedsB.esp Old.esp OutA.esp OutB.esp", string.Join(" ", v.Plugins.Where(p => p.On).Select(p => p.Name).Order(StringComparer.Ordinal)), "every plugin is on, those of the mods switched off for a while too");
		Equal("mine", File.ReadAllText(Path.Combine(v.GameData, "mine.txt")), "the player's own file");
		Check(File.Exists(Path.Combine(v.GameData, "textures", "Made Here", "tree 1.nif")), "the output stands in the game folder");
		Check(File.ReadAllBytes(Path.Combine(v.GameData, "Old.esp")).SequenceEqual(File.ReadAllBytes(Path.Combine(f.Mods, "Replaced", "Old.esp"))), "a deployed file a tool replaced is the mod's own again");
		Check(!log.Contains("Mod Organizer", StringComparison.Ordinal), "the log speaks of Vortex: " + string.Join(" | ", log.Split('\n').Where(l => l.Contains("Mod Organizer", StringComparison.Ordinal)).Take(5)));
		Check(!File.Exists(Path.Combine(v.Folder, "changed before the run.json")), "nothing of the run is left beside it");

		// undone: Vortex holds what it held
		Check(Runner.Undo(Journal.Load(r.Folder!)) is var undone && Journal.Load(r.Folder!).Undone, "undone: " + undone.Verdict);
		Equal(before, string.Join(" ", v.Mods.Where(m => m.On && m.Id != "Made Here").Select(m => m.Id)), "the mods on");
		Equal("", string.Join(", ", v.ChangedOnDisk()), "Vortex has nothing to ask about its mods at its next start");
		Check(!v.Mods.Exists(m => m.Id == "Made Here"), "the mod the run made is out of its list");
		Equal("BaseMod.esp MasterMod.esm NeedsB.esp Old.esp OutA.esp OutB.esp", string.Join(" ", v.Plugins.Where(p => p.On).Select(p => p.Name).Order(StringComparer.Ordinal)), "the plugins on");
		Equal(0, v.Boxes.Count, "and never asked: " + string.Join(" ", v.Boxes));
	}

	// the player deploys while a tool runs: what Vortex itself puts into Data then is no work of the tool's. A tool that writes into a
	// deployed file changes the mod's own, which is said
	static void T_VortexsOwnFilesInDataAreLeftAlone()
	{
		using var f = new FakeMo2();
		using var v = new FakeVortex(f);
		var vortex = Mo2Instance.Load(v.Exe, v.DataDir).Vortex!;
		vortex.Look();
		Equal(0, vortex.Collect() + vortex.WrittenInto.Count, "a tool that did nothing");
		vortex.Look();
		var made = Path.Combine(v.GameData, "meshes", "new");
		Directory.CreateDirectory(made);
		File.WriteAllText(Path.Combine(made, "__folder_managed_by_vortex"), "");
		File.WriteAllText(Path.Combine(v.GameData, "game.ini.vortex_backup"), "the player's");
		File.WriteAllText(Path.Combine(made, "a.nif"), "the tool's");
		File.AppendAllText(Path.Combine(v.GameData, "BaseMod.esp"), "more");
		Equal(1, vortex.Collect(), "only the tool's file");
		Equal("the player's", File.ReadAllText(Path.Combine(v.GameData, "game.ini.vortex_backup")), "the file Vortex set aside is there for it to put back");
		Check(File.Exists(Path.Combine(made, "__folder_managed_by_vortex")), "and its mark in the folder it made");
		Equal("BaseMod.esp", string.Join(", ", vortex.WrittenInto), "the mod's file the tool wrote into");
		Equal(0, vortex.Collect() + vortex.WrittenInto.Count, "told once, not again after every step");
	}

	// a tool that is a mod is listed by its mod and started from Data, where Vortex deployed it, with the settings it finds there
	static void T_AToolThatIsAModStartsFromData()
	{
		using var f = new FakeMo2();
		using var v = new FakeVortex(f);
		var own = Path.Combine(f.Mods, "Base Mod", "Nemesis_Engine", "The engine.exe");
		Directory.CreateDirectory(Path.GetDirectoryName(own)!);
		File.WriteAllText(own, "");
		// the player added it to Vortex's dashboard from the game folder, where it stands deployed
		var there = Path.Combine(v.GameData, "Nemesis_Engine", "The engine.exe");
		Mo2Instance.Load(v.Exe, v.DataDir).Vortex!.Push("Test", RunLog.Null, CancellationToken.None);
		v.ToolAt = there;
		v.Write();
		var mo2 = Mo2Instance.Load(v.Exe, v.DataDir);
		Equal(own, mo2.Executable("The tool")!.Binary, "it is listed by its mod, where its settings are");
		string Started()
		{
			var said = "";
			var control = new Mo2Control(mo2, "Test", RunLog.Null) { Launch = (line, cwd) => { said = line + " in " + cwd; throw new StepFailedException("enough"); } };
			Throws<StepFailedException>(() => control.RunExecutable("The tool", "The engine.exe", "-a", CancellationToken.None), "started");
			return said;
		}
		Equal($"\"{there}\" -a in {Path.GetDirectoryName(there)}", Started(), "and started where Vortex deployed it");
		Equal(Path.Combine(mo2.OverwriteDir, "Nemesis_Engine", "Settings.json"), PandoraStep.SettingsOf(mo2, "The tool"), "what is beside it there comes from the overwrite folder");
		// ... but a tool the player ran by hand left it in Data, in no mod: that is the one it reads
		var (byHand, cfg) = (Path.Combine(v.GameData, "Nemesis_Engine", "Settings.json"), Path.Combine(v.GameData, "Nemesis_Engine", "cfg", "settings.json"));
		Directory.CreateDirectory(Path.GetDirectoryName(cfg)!);
		File.WriteAllText(byHand, "{}");
		File.WriteAllText(cfg, "{}");
		Equal(byHand, PandoraStep.SettingsOf(mo2, "The tool"), "one the player's own start left there");
		Equal(cfg, PgPatcherStep.LiveSettings(mo2, new Profile(mo2, "Test", () => false), new StepSettings(new JsonObject { ["executable"] = "The tool" })), "PGPatcher's too");
		File.WriteAllText(Path.Combine(f.Mods, "Base Mod", "Nemesis_Engine", "in the mod.json"), "{}");
		mo2.Vortex!.Push("Test", RunLog.Null, CancellationToken.None);
		Equal(Path.Combine(mo2.OverwriteDir, "Nemesis_Engine", "in the mod.json"), mo2.Kept(@"Nemesis_Engine\in the mod.json"), "never a mod's own file");
		// one that is no mod stays where it is
		var tools = Path.Combine(f.Root, "Tools", "Pandora.exe");
		Directory.CreateDirectory(Path.GetDirectoryName(tools)!);
		File.WriteAllText(tools, "");
		v.ToolAt = tools;
		v.Write();
		mo2 = Mo2Instance.Load(v.Exe, v.DataDir);
		Equal($"\"{tools}\" -a in {Path.GetDirectoryName(tools)}", Started(), "a tool outside the mods");
		Equal(Path.Combine(f.Root, "Tools", "Settings.json"), PandoraStep.SettingsOf(mo2, "The tool"), "and its settings beside it");
	}

	// SKSE and its like: Vortex deploys them beside the game's program, their files under Data included, and keeps a record of its own there.
	// Such a file is that mod's like any other
	static void T_AFileOfSkseInDataIsItsMods()
	{
		using var f = new FakeMo2();
		using var v = new FakeVortex(f);
		var own = Path.Combine(f.Mods, "Base Mod", "Data", "Scripts", "Actor.pex");
		var there = Path.Combine(v.GameData, "Scripts", "Actor.pex");
		foreach (var p in new[] { own, there }) {
			Directory.CreateDirectory(Path.GetDirectoryName(p)!);
		}
		File.WriteAllText(own, "SKSE's");
		v.Link(there, own);
		File.WriteAllText(Path.Combine(f.Game, "vortex.deployment.dinput.json"), new JsonObject { ["files"] = new JsonArray(
			new JsonObject { ["relPath"] = @"Data\Scripts\Actor.pex", ["source"] = "Base Mod", ["target"] = "", ["time"] = new DateTimeOffset(File.GetLastWriteTimeUtc(own)).ToUnixTimeMilliseconds() },
			new JsonObject { ["relPath"] = "skse64_loader.exe", ["source"] = "Base Mod", ["target"] = "" }) }.ToJsonString());
		var vortex = Mo2Instance.Load(v.Exe, v.DataDir).Vortex!;
		Equal(own, vortex.Winning(@"Scripts\Actor.pex"), "whose it is");
		Equal(null, vortex.Winning("skse64_loader.exe"), "what stands beside the game is none of Data's");
		vortex.Look();
		File.Delete(there);
		File.WriteAllText(there, "a tool's");
		Equal(1, vortex.Collect(), "a tool that replaces it: the new one is collected");
		Equal("SKSE's|SKSE's|a tool's", File.ReadAllText(there) + "|" + File.ReadAllText(own) + "|" + File.ReadAllText(Path.Combine(vortex.Overwrite, "Scripts", "Actor.pex")), "and SKSE's own is back in its place");
	}

	// a tool that runs as administrator only: the check says it before a run, a start that meets one says it too, and this program's own start as
	// administrator is noted with Vortex as with Mod Organizer
	static void T_AToolThatRunsAsAdministratorOnlyIsSaid()
	{
		using var f = new FakeMo2();
		using var v = new FakeVortex(f);
		_ = v.SetupFor(("texgen", new JsonObject()));
		File.WriteAllText(Path.Combine(f.Game, "skse64_loader.exe"), "");
		Directory.CreateDirectory(Path.Combine(f.Mods, "Base Mod", "SKSE", "Plugins"));
		File.WriteAllText(Path.Combine(f.Mods, "Base Mod", "SKSE", "Plugins", "devbench.dll"), "");
		var game = Path.Combine(f.Game, "SkyrimSE.exe");
		var (self, flagged) = (SystemChecks.SelfAdmin, SystemChecks.AdminFlagged);
		try {
			foreach (var vortex in new[] { true, false }) {
				var mo2 = vortex ? Mo2Instance.Load(v.Exe, v.DataDir) : Mo2Instance.Load(f.Exe, f.Instance);
				var entry = mo2.Executables.First(e => File.Exists(e.Binary));
				CheckContext Context() => new() { Setup = Setup.Load(f.SetupFile), Mo2 = mo2, Profile = new Profile(mo2, "Test", () => false) };
				List<Issue> Found() => [.. StepKit.CheckExecutable(Context(), "texgen", entry.Title)];
				// a step that starts the game: its starter, and the game's own program behind it
				List<string> Held(string a_launcher) => [.. StepRegistry.For("playsave")!.Check(Context(), new StepSettings(new JsonObject { ["launch_executable"] = a_launcher })).Where(i => i.Blocking).Select(i => i.Text)];
				(SystemChecks.SelfAdmin, SystemChecks.AdminFlagged) = (() => false, exe => Files.SamePath(exe, game));
				Equal(SystemChecks.AdminOnly(game), string.Join(" | ", Held("SKSE")), $"{vortex}: the game's own program, which the starter starts");
				SystemChecks.SelfAdmin = () => true;
				Equal("", string.Join(" | ", Held("SKSE")), $"{vortex}: started as administrator too, nothing holds it back");
				(SystemChecks.SelfAdmin, SystemChecks.AdminFlagged) = (() => false, _ => false);
				Equal(0, Found().Count, $"{vortex}: nothing to say of {entry.Binary}");
				SystemChecks.AdminFlagged = exe => Files.SamePath(exe, entry.Binary);
				Check(Found() is [{ Blocking: true } i] && i.Text == SystemChecks.AdminOnly(entry.Binary) && RunnerErrors.Find(i.Text)?.Code == "TR-210", $"{vortex}: " + string.Join(" | ", Found().Select(x => x.Text)));
				SystemChecks.SelfAdmin = () => true;
				Equal(0, Found().Count, $"{vortex}: started as administrator too, it can start it");
				var notes = SystemChecks.Run(mo2, new Profile(mo2, "Test", () => false), []);
				Equal(1, notes.Count(i => i.Text.Contains("was started as administrator", StringComparison.Ordinal)), $"{vortex}: and that is noted: " + string.Join(" | ", notes.Select(x => x.Text)));
			}
		} finally {
			(SystemChecks.SelfAdmin, SystemChecks.AdminFlagged) = (self, flagged);
		}
		Equal(SystemChecks.AdminOnly("xEdit.exe"), HiddenDesktop.NotStarted("\"C:\\My tools\\xEdit.exe\" -sse", 740).Message, "a start Windows refuses for it");
		Equal("Windows could not start C:\\x.exe -a (error 2)", HiddenDesktop.NotStarted("C:\\x.exe -a", 2).Message, "any other reason by its number");
	}

	// a question of Vortex's own is told to the player and waited out, a Stop ends that wait, and so does a Vortex that was closed
	static void T_VortexsOwnQuestionIsWaitedFor()
	{
		using var f = new FakeMo2();
		using var v = new FakeVortex(f);
		var mo2 = Mo2Instance.Load(v.Exe, v.DataDir);
		var told = new List<string>();
		mo2.Vortex!.WaitsForPlayer = told.Add;
		var (deploy, closed, open) = (Vortex.DeployWait, Vortex.ClosedWait, Vortex.OpenProbe);
		// (the question stands longer than an answer is waited for; both long enough for a PC that works at its limit)
		(Vortex.DeployWait, Vortex.ClosedWait) = (TimeSpan.FromSeconds(20), TimeSpan.FromMilliseconds(100));
		try {
			v.Question = "External Changes";
			using (new Timer(_ => v.Question = "", null, 25000, Timeout.Infinite)) {
				mo2.Vortex.Push("Test", RunLog.Null, CancellationToken.None);
			}
			Check(told.Count == 2 && told[0].Contains("\"External Changes\"", StringComparison.Ordinal) && told[1] == "", "the player is told what Vortex asks, and when it is over: " + string.Join(" | ", told));
			// Stop ends the wait
			v.Question = "External Changes";
			using (var stop = new CancellationTokenSource(2500)) {
				Throws<OperationCanceledException>(() => mo2.Vortex.Push("Test", RunLog.Null, stop.Token), "Stop while Vortex asks");
			}
			// closed in the middle of it: said at once, not after the whole wait
			Vortex.DeployWait = TimeSpan.FromMinutes(5);
			Vortex.OpenProbe = () => false;
			var sw = Stopwatch.StartNew();
			var why = Thrown<StepFailedException>(() => mo2.Vortex.Push("Test", RunLog.Null, CancellationToken.None), "Vortex closed").Message;
			Check(sw.Elapsed < TimeSpan.FromSeconds(20) && why.Contains("Vortex was closed", StringComparison.Ordinal) && RunnerErrors.Find(why)?.Code == "TR-455", $"{sw.Elapsed.TotalSeconds:0} s: {why}");
		} finally {
			v.Question = "";
			(Vortex.DeployWait, Vortex.ClosedWait, Vortex.OpenProbe) = (deploy, closed, open);
		}
	}

	// a deploy Vortex refuses, and an answer that never comes: the step ends with the words, all put back
	static void T_VortexRefusingStopsTheStep()
	{
		using var f = new FakeMo2();
		using var v = new FakeVortex(f);
		_ = v.SetupFor(("landscapefixer", new JsonObject { ["output_mod"] = "Output A" }));
		var before = v.OnNow;
		StepRegistry.Replace(new FakeStep("landscapefixer", (ctx, s) => {
			StepKit.ParkMod(ctx, "landscapefixer", "Output A");
			lock (v.Asked) {
				v.Refuses = "deploy";
			}
			try {
				ctx.Control.Start(ctx.Cancel);
			} finally {
				lock (v.Asked) {
					v.Refuses = "";
				}
			}
		}));
		var r = Runner.Run(new RunRequest(f.SetupFile, f.Data));
		Equal(RunState.Failed, r.State, r.Verdict);
		var j = Journal.Load(r.Folder!);
		var why = j.Steps[0].Note ?? "";
		Check((r.Verdict + why).Contains("Vortex refused", StringComparison.Ordinal), "its words: " + r.Verdict + " | " + why);
		Check(!j.NeedsRestore, "nothing left to put back");
		Equal(before, v.OnNow, "Vortex holds what it held");
		Check(File.Exists(Path.Combine(f.Mods, "Output A", "OutA.esp")) && File.Exists(Path.Combine(v.GameData, "OutA.esp")), "and the output stands as before, deployed");
		Equal(0, v.Boxes.Count, "it never had to ask: " + string.Join(" ", v.Boxes));
		// no answer in time
		var wait = Vortex.AnswerWait;
		Vortex.AnswerWait = TimeSpan.FromMilliseconds(300);
		try {
			var mo2 = Mo2Instance.Load(v.Exe, v.DataDir);
			v.Dispose();
			new Profile(mo2, "Test", () => false).SetMods([], ["Replaced"], RunLog.Null);
			Equal("TR-455", RunnerErrors.Find(Thrown<StepFailedException>(() => mo2.Vortex!.Push("Test", RunLog.Null, CancellationToken.None), "no answer").Message)?.Code, "an answer that never comes ends the wait");
		} finally {
			Vortex.AnswerWait = wait;
		}
		Check(!Directory.GetFiles(v.Folder, "ask *.txt").Any(), "a question nobody answered is taken back");
	}

	// Vortex refuses during the put-back too: the next one still takes the output nothing was built into out of both lists
	static void T_ASecondPutBackTakesTheEmptyOutputOut()
	{
		using var f = new FakeMo2();
		using var v = new FakeVortex(f);
		_ = v.SetupFor(("landscapefixer", new JsonObject { ["output_mod"] = "Made Here" }));
		StepRegistry.Replace(new FakeStep("landscapefixer", (ctx, s) => {
			StepKit.EnsureOutput(ctx, "Made Here");
			ctx.Control.Start(ctx.Cancel);
			lock (v.Asked) {
				v.Refuses = "deploy";
			}
			throw new StepFailedException("nothing came of it");
		}));
		var r = Runner.Run(new RunRequest(f.SetupFile, f.Data));
		Check(Journal.Load(r.Folder!).NeedsRestore, "(the first put-back could not end: " + r.Verdict + ")");
		lock (v.Asked) {
			v.Refuses = "";
		}
		Equal(RunState.Restored, Runner.Restore(Journal.Load(r.Folder!)).State, "the second one does");
		Check(!v.List("modlist.txt").Contains("Made Here", StringComparison.Ordinal), "out of the mod list: " + v.List("modlist.txt"));
		Equal("", string.Join(", ", v.ChangedOnDisk()), "and out of Vortex's");
	}

	// the player picks another game or profile in Vortex while a tool works: the run ends in words, the put-back stays on offer and works
	// once Vortex is back on it
	static void T_TheRunsProfileLeftMeanwhileIsSaid()
	{
		foreach (var game in new[] { true, false }) {
			using var f = new FakeMo2();
			using var v = new FakeVortex(f);
			_ = v.SetupFor(("landscapefixer", new JsonObject { ["output_mod"] = "Made Here" }));
			var before = v.OnNow;
			StepRegistry.Replace(new FakeStep("landscapefixer", (ctx, s) => {
				StepKit.EnsureOutput(ctx, "Made Here");
				ctx.Control.Start(ctx.Cancel);
				(v.Game, v.Active) = game ? ("fallout4", v.Active) : (v.Game, "Another");
				v.Write();
				StepKit.CloseTool(ctx, "no such tool.exe");
				ctx.Control.Start(ctx.Cancel);
			}));
			var r = Runner.Run(new RunRequest(f.SetupFile, f.Data));
			var j = Journal.Load(r.Folder!);
			Check(r.State == RunState.Failed && j.NeedsRestore && r.Verdict.Contains("Vortex", StringComparison.Ordinal) && Explain.For("", r.Verdict) != null, $"{game}: said, with advice, and still on offer: {r.State} {j.NeedsRestore} {r.Verdict}");
			(v.Game, v.Active) = ("skyrimse", "Test");
			v.Write();
			Equal(RunState.Restored, Runner.Restore(Journal.Load(r.Folder!)).State, "put back once Vortex is on it again");
			Equal(before, v.OnNow, "as it was");
			Equal("", string.Join(", ", v.ChangedOnDisk()), "and nothing left over");
		}
	}

	// each profile of Vortex's keeps its own record of how both stood, and a run of one never reaches into another
	static void T_VortexProfilesAreKeptApart()
	{
		using var f = new FakeMo2();
		using var v = new FakeVortex(f);
		void Is(string a_mod, bool a_on) => v.Mods[v.Mods.FindIndex(m => m.Id == a_mod)] = (a_mod, a_on);
		_ = Mo2Instance.Load(v.Exe, v.DataDir);
		v.Active = "Second";
		Is("Replaced", false);
		v.Write();
		_ = Mo2Instance.Load(v.Exe, v.DataDir);
		v.Active = "Test";
		Is("Replaced", true);
		v.Write();
		_ = Mo2Instance.Load(v.Exe, v.DataDir);
		v.Active = "Second";
		v.Write();
		var mo2 = Mo2Instance.Load(v.Exe, v.DataDir);
		Check(File.ReadAllText(Path.Combine(v.Folder, "profiles", "Second", "modlist.txt")).Contains("+Replaced", StringComparison.Ordinal), "a mod switched on in the second profile is on here");
		Check(Thrown<StepFailedException>(() => mo2.Vortex!.Push("Test", RunLog.Null, CancellationToken.None), "the other profile").Message.Contains("switch to it", StringComparison.Ordinal), "a run of one never writes into another");
	}

	// Vortex shared by all users of the PC keeps its data, and its extensions, in ProgramData
	static void T_TheVortexInUseIsFound()
	{
		using var f = new FakeMo2();
		var (own, shared) = (Path.Combine(f.Root, "own"), Path.Combine(f.Root, "shared"));
		Equal(own, Vortex.InUse([own, shared]), "neither there: this user's");
		foreach (var (dir, days) in new[] { (own, 9), (shared, 1) }) {
			Directory.CreateDirectory(Path.Combine(dir, "state.v2"));
			File.WriteAllText(Path.Combine(dir, "state.v2", "000005.log"), "x");
			File.SetLastWriteTimeUtc(Path.Combine(dir, "state.v2", "000005.log"), DateTime.UtcNow.AddDays(-days));
		}
		Equal(shared, Vortex.InUse([own, shared]), "the shared one, written last");
		File.SetLastWriteTimeUtc(Path.Combine(own, "state.v2", "000005.log"), DateTime.UtcNow);
		Equal(own, Vortex.InUse([own, shared]), "set back to this user's own");
	}

	// Vortex on another game, or its record cut off: a start, a put-back and an undo say so, and none ends in an error of its own
	static void T_VortexOnAnotherGameIsSaidInWords()
	{
		using var f = new FakeMo2();
		using var v = new FakeVortex(f);
		_ = v.SetupFor(("landscapefixer", new JsonObject { ["output_mod"] = "Output A" }));
		StepRegistry.Replace(new FakeStep("landscapefixer", (ctx, s) => {
			StepKit.ParkMod(ctx, "landscapefixer", "Output A");
			StepKit.EnsureOutput(ctx, "Output A");
			FakeMo2.Plugin(Path.Combine(ctx.Mo2.ModDir("Output A"), "OutA.esp"), false);
			ctx.SetAfter("Output A");
		}));
		var r = Runner.Run(new RunRequest(f.SetupFile, f.Data));
		Equal(RunState.Finished, r.State, r.Verdict);
		File.WriteAllText(Path.Combine(v.Folder, "state.json"), "{\"game\":\"fallout4\"}");
		foreach (var (what, o) in new[] { ("an undo", Runner.Undo(Journal.Load(r.Folder!))), ("a put-back", Runner.Restore(Journal.Load(r.Folder!))), ("a start", Runner.Run(new RunRequest(f.SetupFile, f.Data))) }) {
			Check(o.State != RunState.Finished && o.State != RunState.Restored && o.Verdict.Contains("Vortex manages no", StringComparison.Ordinal), what + ": " + o.Verdict);
		}
		v.Write();
		var vortex = Mo2Instance.Load(v.Exe, v.DataDir).Vortex!;
		File.WriteAllText(Path.Combine(v.GameData, "vortex.deployment.json"), "{\"files\":[{");
		Equal("TR-454", RunnerErrors.Find(Thrown<InvalidDataException>(() => vortex.Check("Test", []).ToList(), "a cut-off record").Message)?.Code, "its record of the deploy");
	}

	// a deployed file that is read-only or held by another program, and a crash between a start and its end
	static void T_VortexFilesSurviveACrash()
	{
		using var f = new FakeMo2();
		using var v = new FakeVortex(f);
		var vortex = Mo2Instance.Load(v.Exe, v.DataDir).Vortex!;
		vortex.Pull("Test");
		// the mod's file is replaced by another one, and the deployed copy is read-only
		var (own, there) = (Path.Combine(f.Mods, "Replaced", "Old.esp"), Path.Combine(v.GameData, "Old.esp"));
		File.Move(own, own + ".was");
		FakeMo2.Plugin(own, false, "MasterMod.esm");
		File.SetAttributes(there, FileAttributes.ReadOnly);
		using (new FileStream(Path.Combine(v.GameData, "BaseMod.esp"), FileMode.Open, FileAccess.Read, FileShare.Delete)) {
			using var held = new FileStream(Path.Combine(f.Mods, "Master Mod", "MasterMod.esm"), FileMode.Open, FileAccess.ReadWrite, FileShare.None);
			// (looked at only: a deploy of the stand-in's needs its files)
			vortex.Ended();
			vortex.Pull("Test");
		}
		File.Delete(Path.Combine(v.Folder, "changed before the run.json"));
		File.WriteAllText(Path.Combine(v.Folder, "changed before the run.json"), "[]");
		vortex.Push("Test", RunLog.Null, CancellationToken.None);
		Equal(0, v.Boxes.Count, "a read-only file is brought level: " + string.Join(" ", v.Boxes));
		Check(File.ReadAllBytes(own).SequenceEqual(File.ReadAllBytes(there)), "by the mod's own copy");
		// the overwrite holds a newer copy of a deployed file, given to a start; the program is gone before the start's end
		Directory.CreateDirectory(vortex.Overwrite);
		File.WriteAllText(Path.Combine(vortex.Overwrite, "BaseMod.esp"), "newer");
		vortex.Look();
		Equal("newer", File.ReadAllText(Path.Combine(v.GameData, "BaseMod.esp")), "the overwrite wins for the start");
		File.WriteAllText(Path.Combine(v.GameData, "half made.nif"), "x");
		vortex = Mo2Instance.Load(v.Exe, v.DataDir).Vortex!;
		vortex.Collect();
		Equal("newer", File.ReadAllText(Path.Combine(vortex.Overwrite, "BaseMod.esp")), "after a crash the given file is back");
		Check(!File.Exists(Path.Combine(v.GameData, "half made.nif")) && File.Exists(Path.Combine(vortex.Overwrite, "half made.nif")), "and what the tool wrote is collected");
		vortex.Push("Test", RunLog.Null, CancellationToken.None);
		Equal(0, v.Boxes.Count, "nothing for Vortex to ask");
	}

	// the PC goes down while a tool writes into Data: put back, neither its half-made files nor its new output stay in the game
	static void T_ACutOffRunLeavesNothingInVortex()
	{
		using var f = new FakeMo2();
		using var v = new FakeVortex(f);
		File.WriteAllText(Path.Combine(v.GameData, "mine.txt"), "mine");
		var built = Path.Combine(f.Mods, "Built Before");
		Directory.CreateDirectory(built);
		v.Mods.Add(("Built Before", false));
		v.Write();
		var (before, inData) = (v.OnNow, InData(v));
		v.SetupFor(("landscapefixer", new JsonObject { ["output_mod"] = "Made Here" }));
		StepRegistry.Replace(new FakeStep("landscapefixer", (ctx, s) => {
			StepKit.EnsureOutput(ctx, "Made Here");
			using (var p = ctx.Control.RunExecutable("The tool", Path.GetFileName(v.Tool), $"generate --output \"{Path.Combine(v.GameData, "textures", "cut")}\"", ctx.Cancel)) {
				p.WaitForExit();
			}
			File.WriteAllText(Path.Combine(v.GameData, "half made.nif"), "x");
			// (an output the run had finished: the put-back switches it on, and takes Vortex's list anew for it)
			FakeMo2.Plugin(Path.Combine(built, "Before.esp"), false);
			ctx.Journal.Built.Add("Built Before");
			ctx.Journal.Pid = 999999;
			ctx.Journal.Save();
			throw new CrashForTest();
		}));
		try {
			RunUntilCrash(f);
		} catch (CrashForTest) {
		}
		var j = Journal.Interrupted(Runner.RunsDir(f.Data))!;
		Check(v.Mods.Exists(m => m.Id == "Made Here"), "(Vortex holds the new output)");
		Equal(RunState.Restored, Runner.Restore(j).State, "put back");
		Equal(inData.Replace(" MasterMod", " Before.esp MasterMod"), InData(v), "the game's Data folder is as it was");
		Equal("half made.nif", string.Join(" ", Files.Under(Path.Combine(j.BackupDir, "unfinished", "overwrite")).Select(x => x.Name).Where(n => n == "half made.nif")), "what was half made is in the backup");
		Equal(before + " Built Before", v.OnNow, "the mods on");
		Check(!v.Mods.Exists(m => m.Id == "Made Here"), "the output nothing was built into is out of Vortex's list");
		Equal("", string.Join(", ", v.ChangedOnDisk()), "Vortex has nothing to ask about its mods at its next start");
		static string InData(FakeVortex a_v) => string.Join(" ", Files.Under(a_v.GameData).Select(x => Path.GetRelativePath(a_v.GameData, x.FullName)).Order(StringComparer.Ordinal));
	}

	// the overwrite wins over a mod's file for a start, never over one the player put into Data
	static void T_AStartNeverReplacesAPlayersLooseFile()
	{
		using var f = new FakeMo2();
		using var v = new FakeVortex(f);
		var vortex = Mo2Instance.Load(v.Exe, v.DataDir).Vortex!;
		var (mine, edited) = (Path.Combine(v.GameData, "mine.ini"), Path.Combine(v.GameData, "BaseMod.esp"));
		File.WriteAllText(mine, "the player's");
		File.Delete(edited);
		File.WriteAllText(edited, "edited in Data");
		Directory.CreateDirectory(vortex.Overwrite);
		Directory.CreateDirectory(Path.Combine(vortex.Overwrite, "a tool's", "deeper"));
		foreach (var n in new[] { "mine.ini", "BaseMod.esp", "OutA.esp", @"a tool's\deeper\x.txt" }) {
			File.WriteAllText(Path.Combine(vortex.Overwrite, n), "a tool's");
		}
		vortex.Look();
		Equal("a tool's", File.ReadAllText(Path.Combine(v.GameData, "a tool's", "deeper", "x.txt")), "a file with folders of its own");
		Equal("the player's", File.ReadAllText(mine), "a file no mod holds, for the start");
		Equal("a tool's", File.ReadAllText(Path.Combine(v.GameData, "OutA.esp")), "a mod's file gives way");
		vortex.Collect();
		Equal("the player's", File.ReadAllText(mine), "and after it");
		Equal("edited in Data", File.ReadAllText(edited), "a deployed file the player changed stays Vortex's question");
		Check(File.ReadAllBytes(Path.Combine(v.GameData, "OutA.esp")).SequenceEqual(File.ReadAllBytes(Path.Combine(f.Mods, "Output A", "OutA.esp"))), "the mod's own is back");
		Equal(4, Files.Under(vortex.Overwrite).Count(x => File.ReadAllText(x.FullName) == "a tool's"), "the overwrite holds what it held");
		Check(!Directory.Exists(Path.Combine(v.GameData, "a tool's")), "and the folders made in Data for it are gone with it");
	}

	// a tool Vortex starts from a new folder, one told a single folder, one started by a small command file, another game
	static void T_VortexToolsAreFoundAndStarted()
	{
		using var f = new FakeMo2();
		using var v = new FakeVortex(f);
		_ = v.SetupFor(("treelodgen", new JsonObject()));
		var newer = Path.Combine(f.Root, "New folder", Path.GetFileName(v.Tool));
		Directory.CreateDirectory(Path.GetDirectoryName(newer)!);
		File.WriteAllText(newer, "");
		_ = Mo2Instance.Load(v.Exe, v.DataDir);
		v.ToolAt = newer;
		v.Write();
		var mo2 = Mo2Instance.Load(v.Exe, v.DataDir);
		var entry = mo2.Executable("The tool")!;
		Check(Files.SamePath(newer, entry.Binary) && mo2.Executables.Count(e => e.Title == "The tool") == 1 && Files.SamePath(Path.GetDirectoryName(newer)!, entry.WorkingDirectory), "a tool's new place is taken over: " + entry.Binary);
		// two of one name on the dashboard: the first is the tool at every look, never the one and then the other
		v.More.Add(("the tool", v.Tool));
		v.Write();
		for (var i = 0; i < 3; ++i) {
			Equal(newer, Mo2Instance.Load(v.Exe, v.DataDir).Executable("The tool")!.Binary, "look " + i);
		}
		v.More.Clear();
		v.Write();
		// a program is started with this one's own surroundings, never through Windows' management service
		var said = Path.Combine(f.Root, "surroundings.txt");
		Environment.SetEnvironmentVariable("ToolRunnerTestWord", "heard");
		try {
			var pid = HiddenDesktop.StartBeside($"\"{Path.Combine(Environment.SystemDirectory, "cmd.exe")}\" /c echo %ToolRunnerTestWord%> \"{said}\"", f.Root);
			for (var sw = Stopwatch.StartNew(); sw.Elapsed < TimeSpan.FromSeconds(10) && Procs.StartTime(pid) != null;) {
				Thread.Sleep(50);
			}
			Equal("heard", File.ReadAllText(said).Trim(), "what this program was given");
		} finally {
			Environment.SetEnvironmentVariable("ToolRunnerTestWord", null);
		}
		// TreeLODGen and AnvilLOD: told the game's Data folder and plugin list, the mods of the step deployed there before they start
		f.Mod("LOD Output");
		v.Mods.Add(("LOD Output", false));
		v.Write();
		var settings = new JsonObject { ["exe"] = v.Tool, ["output_mod"] = "LOD Output", ["enable_during"] = new JsonArray("Needs B") };
		Equal(0, new TreeLodGenStep().Check(new CheckContext { Setup = Setup.Load(f.SetupFile), Mo2 = mo2, Profile = new Profile(mo2, "Test", () => false) }, new StepSettings(settings)).Count(i => i.Blocking), "TreeLODGen is not refused");
		var ctx = StepContext(f, "treelodgen");
		try {
			lock (v.Asked) {
				v.Asked.Clear();
			}
			new TreeLodGenStep().Run(ctx, new StepSettings(settings));
			var told = File.ReadAllText(Path.Combine(f.Mods, "LOD Output", "told.txt")).Split('|');
			Equal($"--data|{v.GameData}|--output|{Path.Combine(f.Mods, "LOD Output")}|--no-pause|--plugins|{v.PluginsTxt}", string.Join("|", told[..7]), "TreeLODGen is told");
			Check(v.Asked.Contains("deploy"), "the game folder was deployed for it");
			new AnvilLodStep().Run(ctx, new StepSettings(new JsonObject { ["exe"] = v.Tool, ["output_mod"] = "LOD Output", ["dyndolod"] = f.Root, ["min_files"] = 1 }));
			told = File.ReadAllText(Path.Combine(f.Mods, "LOD Output", "told.txt")).Split('|');
			Equal($"generate|--data|{v.GameData}|--plugins|{v.PluginsTxt}|--dyndolod", string.Join("|", told[..6]), "AnvilLOD is told");
			// a program behind a command file, done before it was seen
			var keep = Mo2Control.QuickToolSettle;
			Mo2Control.QuickToolSettle = TimeSpan.FromSeconds(1);
			try {
				Equal(null, ctx.Control.RunInside(Path.Combine(Environment.SystemDirectory, "cmd.exe"), "/c exit 1", "no such tool.exe", CancellationToken.None), "never seen: no process, and no wait of a minute");
			} finally {
				Mo2Control.QuickToolSettle = keep;
			}
		} finally {
			ctx.Log.Dispose();
			ctx.Control.ReleaseOwned();
		}
		File.WriteAllText(Path.Combine(v.Folder, "state.json"), "{\"game\":\"fallout4\"}");
		Equal("TR-454", RunnerErrors.Find(Thrown<InvalidDataException>(() => Mo2Instance.Load(v.Exe, v.DataDir), "another game").Message)?.Code, "another game stops it before anything is changed");
	}

	// a plugin the player edited in Data, while a record of an earlier start still stood there, is never lost
	static void T_APlayersEditOfADeployedFileIsSetAside()
	{
		using var f = new FakeMo2();
		using var v = new FakeVortex(f);
		var vortex = Mo2Instance.Load(v.Exe, v.DataDir).Vortex!;
		vortex.Pull("Test");
		// (as an editor saves: a new file in the old one's place)
		var there = Path.Combine(v.GameData, "BaseMod.esp");
		File.Delete(there);
		File.WriteAllText(there, "hours of work");
		File.SetLastWriteTimeUtc(there, DateTime.UtcNow.AddMinutes(1));
		vortex.Push("Test", RunLog.Null, CancellationToken.None);
		Equal(0, v.Boxes.Count, "Vortex never had to ask: " + string.Join(" ", v.Boxes));
		Check(File.ReadAllBytes(there).SequenceEqual(File.ReadAllBytes(Path.Combine(f.Mods, "Base Mod", "BaseMod.esp"))), "the mod's own file is deployed");
		Equal("hours of work", File.ReadAllText(Path.Combine(v.Folder, "set aside", "BaseMod.esp")), "the edited one is kept");
		// (a file copied into Data keeps the date it had, which can be older than the deploy)
		File.Delete(there);
		File.WriteAllText(there, "an older version");
		File.SetLastWriteTimeUtc(there, new DateTime(2020, 1, 2, 3, 4, 5, DateTimeKind.Utc));
		vortex.Push("Test", RunLog.Null, CancellationToken.None);
		Equal("an older version", File.ReadAllText(Path.Combine(v.Folder, "set aside", "BaseMod (2).esp")), "and so is one older than the deploy");
		// (a mod built anew leaves the old deployed file in Data, as it was deployed: nothing of the player's)
		var own = Path.Combine(f.Mods, "Base Mod", "BaseMod.esp");
		var built = File.ReadAllBytes(own);
		File.Delete(own);
		File.WriteAllBytes(own, [.. built, 0]);
		vortex.Push("Test", RunLog.Null, CancellationToken.None);
		Equal(built.Length + 1, File.ReadAllBytes(there).Length, "the mod's new file is deployed");
		Equal(2, Files.Under(Path.Combine(v.Folder, "set aside")).Count(), "and the old deployed one is not kept");
		Equal(0, v.Boxes.Count, "nothing for Vortex to ask in all of it");
	}

	// a tool set up in its own window: an earlier step's output is on while it is open, and Vortex holds what it held after it
	static void T_VortexIsLevelAfterAToolsSetUp()
	{
		using var f = new FakeMo2();
		using var v = new FakeVortex(f);
		f.Mod("LOD Output");
		File.WriteAllText(Path.Combine(f.Mods, "LOD Output", "lod.nif"), "x");
		v.Mods.Add(("LOD Output", false));
		v.ToolArgs = $"generate --output \"{Path.Combine(v.GameData, "made")}\"";
		v.Write();
		var before = v.OnNow;
		var setup = v.SetupFor(("treelodgen", new JsonObject { ["exe"] = v.Tool, ["output_mod"] = "LOD Output" }),
			("dyndolod", new JsonObject { ["executable"] = "The tool", ["image"] = Path.GetFileName(v.Tool), ["output_mod"] = "Output A", ["output_dir"] = Path.Combine(f.Root, "DynDOLOD_Output") }));
		using var log = new RunLog(Directory.CreateDirectory(Path.Combine(f.Root, "log")).FullName);
		try {
			_ = ToolSettings.Learn(setup, "dyndolod", log, CancellationToken.None);
		} catch (StepFailedException) {
			// (this stand-in saves no settings)
		}
		lock (v.Asked) {
			Check(v.Asked.Contains("mod 1 LOD Output"), "on while the tool was open: " + string.Join(" | ", v.Asked));
		}
		Equal(before, v.OnNow, "off again in Vortex");
		Check(File.Exists(Path.Combine(v.GameData, "made", "told.txt")) && !File.Exists(Path.Combine(v.GameData, "lod.nif")), "the game folder as the tool left it, the output out of it");
		Check(!File.Exists(Path.Combine(v.Folder, "changed before the run.json")), "nothing of it is left beside the lists");
		Equal(0, v.Boxes.Count, "nothing for Vortex to ask: " + string.Join(" ", v.Boxes));
	}

	// FasterNGIO as its command line works (apps/FasterNGIO/CommandLine.cpp): the later of two options counts, and with no Mod Organizer
	// around it the game and the output folder must be named
	static int FakeNgioByItself(string[] a_args)
	{
		string? Of(string a_name) => Array.LastIndexOf(a_args, a_name) is >= 0 and var i ? a_args[i + 1] : null;
		if (Of("--data") is not { } data || Of("--out") is not { } to) {
			Console.Error.WriteLine((Of("--data") == null ? "--data" : "--out") + " is required (or run FasterNGIO from Mod Organizer 2)");
			return 1;
		}
		var on = File.ReadLines(Of("--plugins") ?? throw new InvalidOperationException("no plugin list")).Count(l => l.StartsWith('*') && File.Exists(Path.Combine(data, l[1..])));
		Directory.CreateDirectory(to);
		for (var i = 0; i < 120; ++i) {
			File.WriteAllText(Path.Combine(to, $"Tamriel x{i}y1.cgid"), $"{on} plugins");
		}
		Console.WriteLine("done");
		return 0;
	}

	// a player who has used Nemesis on Vortex has its files in Data, in no mod: its ticked patches are read there, its new files
	// all go into the output mod, and the old ones come back with the undo
	static void T_NemesisFindsWhatItLeftInDataOnVortex()
	{
		using var f = new FakeMo2();
		using var v = new FakeVortex(f);
		var (engine, behaviors) = (Path.Combine(v.GameData, "Nemesis_Engine"), Path.Combine(v.GameData, "meshes", "actors", "character", "behaviors"));
		foreach (var (file, text) in new[] { (Path.Combine(engine, "cache", "mod settings"), "tkuc\r\nzcbe\r\n"), (Path.Combine(engine, "cache", "order list"), "zcbe\r\ntkuc\r\n"),
			         (Path.Combine(engine, "PatchLog.txt"), "an older run"), (Path.Combine(behaviors, "0_master.hkx"), "old") }) {
			Directory.CreateDirectory(Path.GetDirectoryName(file)!);
			File.WriteAllText(file, text);
			File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddDays(-3));
		}
		using var stage = new ToolStage("Nemesis Unlimited Behavior Engine.exe");
		File.WriteAllLines(Path.Combine(stage.Folder, "stand-in.txt"), ["overwrite " + v.GameData]);
		v.ToolAt = stage.Exe;
		v.Write();
		v.SetupFor(("nemesis", new JsonObject { ["output_mod"] = "Made Here", ["executable"] = "The tool", ["image"] = Path.GetFileName(stage.Exe) }));
		var r = Runner.Run(new RunRequest(f.SetupFile, f.Data));
		Equal(RunState.Finished, r.State, r.Verdict);
		Equal("update,launch", string.Join(",", File.ReadAllLines(Path.Combine(stage.Folder, "did.txt"))), "both of its buttons, in their order");
		var made = Path.Combine(f.Mods, "Made Here", "meshes", "actors", "character", "behaviors");
		Equal("0_master.hkx built", string.Join(", ", Files.Under(made).Select(x => x.Name + " " + File.ReadAllText(x.FullName))), "its file in the output mod");
		Equal("built", File.ReadAllText(Path.Combine(behaviors, "0_master.hkx")), "the game reads the new one");
		Check(Runner.Undo(Journal.Load(r.Folder!)) is var undone && Journal.Load(r.Folder!).Undone, "undone: " + undone.Verdict);
		Equal("0_master.hkx old", string.Join(", ", Files.Under(behaviors).Select(x => x.Name + " " + File.ReadAllText(x.FullName))), "what stood in Data before is there again");
	}

	static void T_FasterNgioIsToldTheGameOnVortex()
	{
		// (a folder of plain letters: Wine's command line reads no others from a command file. T_TheGrassWrapperReadsAnyPathAndItsOwnLastLine has them)
		using var f = new FakeMo2(a_folder: "A player's game & mods");
		using var v = new FakeVortex(f);
		v.SetupFor(("grass", new JsonObject { ["output_mod"] = "Made Here", ["fasterngio_exe"] = v.Tool }));
		var r = Runner.Run(new RunRequest(f.SetupFile, f.Data));
		Equal(RunState.Finished, r.State, r.Verdict + " | " + string.Join(" ", File.ReadLines(Path.Combine(r.Folder!, "log.txt")).Where(l => l.Contains("| ", StringComparison.Ordinal))));
		Equal("6 plugins", File.ReadAllText(Path.Combine(f.Mods, "Made Here", "Grass", "Tamriel x7y1.cgid")), "built from the plugins the game has on, into the output mod");
		Check(File.Exists(Path.Combine(v.GameData, "Grass", "Tamriel x7y1.cgid")), "and deployed");
	}

	// Landscape Fixer's kind, told to work alone: its code and its output's folder come first in the setting, its log lies beside its settings
	static int FakeLauncher(string[] a_args, string a_told)
	{
		var (code, folder) = (int.Parse(a_told[..1], System.Globalization.CultureInfo.InvariantCulture), a_told[1..]);
		Thread.Sleep(2500);
		if (code == 0) {
			var into = JsonNode.Parse(File.ReadAllText(Path.Combine(folder, "settings.json")))!["OutputLocation"]!.ToString();
			File.WriteAllText(Path.Combine(into, "mesh.nif"), "made");
			File.WriteAllText(Path.Combine(into, "LandscapeFixer.esp"), "made");
		}
		File.WriteAllText(Path.Combine(folder, "autostart.log"), $"2026-12-24T10:00:00 exit code {code}\r\n{(code == 0 ? "Done" : "No game folder")}\r\n\r\n{string.Join(' ', a_args)}");
		return code;
	}

	// one that can do its run by itself (Landscape Fixer 2.0.4 and newer) is asked to, and judged by its exit code and its log
	static void T_OnVortexALauncherThatWorksAloneIsLeftTo()
	{
		foreach (var (version, alone) in new[] { ("2.0.3.0", false), ("2.0.4.0", true), ("2.0.7.0", true), ("", false), (null, false) }) {
			Equal(alone, LandscapeFixerStep.KnowsAutostart(version), "version " + version);
		}
		foreach (var code in new[] { 0, 1, 2 }) {
			using var f = new FakeMo2();
			using var v = new FakeVortex(f);
			v.SetupFor(("landscapefixer", new JsonObject { ["executable"] = "The tool", ["output_mod"] = "Made Here", ["min_files"] = 2, ["deadline_min"] = 1 }));
			var ctx = StepContext(f, "landscapefixer");
			Environment.SetEnvironmentVariable("ToolRunnerFakeLauncher", code + f.Root);
			try {
				string? failed = null;
				try {
					new PaperLauncher(Path.Combine(f.Root, "settings.json"), true).Run(ctx, new StepSettings(ctx.Setup.StepSettings("landscapefixer")!));
				} catch (StepFailedException e) {
					failed = e.Message;
				}
				if (code == 0) {
					Check(failed == null, failed ?? "");
					Check(File.Exists(Path.Combine(f.Mods, "Made Here", "LandscapeFixer.esp")), "its output");
				} else {
					Check(failed != null && failed.Contains(code == 2 ? "did not start its run" : "stopped on an error", StringComparison.Ordinal) && failed.Contains("No game folder", StringComparison.Ordinal), "its code and its words: " + failed);
					Equal("TR-417", RunnerErrors.Find(failed!)?.Code, "and what to do about it is known");
				}
				Check(File.ReadAllText(Path.Combine(ctx.Journal.Folder, "Landscape Fixer output.txt")).Contains("--autostart", StringComparison.Ordinal), "what it said is kept with the run");
			} finally {
				Environment.SetEnvironmentVariable("ToolRunnerFakeLauncher", null);
				ctx.Log.Dispose();
			}
		}
	}

	// a mod of the player's that holds a cache keeps the folder in Data from being joined: what the game adds beside it still counts
	static void T_VortexCountsACacheBesideAModsOwn()
	{
		using var f = new FakeMo2();
		using var v = new FakeVortex(f);
		Directory.CreateDirectory(Path.Combine(f.Mods, "His Cache", "ShaderCache"));
		File.WriteAllText(Path.Combine(f.Mods, "His Cache", "ShaderCache", "old.bin"), "1");
		v.Mods.Add(("His Cache", true));
		v.Write();
		var mo2 = Mo2Instance.Load(v.Exe, v.DataDir);
		var (vortex, there) = (mo2.Vortex!, Path.Combine(v.GameData, "ShaderCache"));
		vortex.Pull("Test");
		vortex.Push("Test", RunLog.Null, CancellationToken.None);
		vortex.Look();
		Equal(0, mo2.CountWritten("ShaderCache"), "a mod's own file is none of the game's");
		File.WriteAllText(Path.Combine(there, "new.bin"), "2");
		var report = Path.Combine(v.GameData, "NetScriptFramework", "Crash", "Crash_2026_12_24_01-02-03.txt");
		Directory.CreateDirectory(Path.GetDirectoryName(report)!);
		File.WriteAllText(report, "it crashed");
		Equal(1, mo2.CountWritten("ShaderCache"), "one the game wrote, while it runs");
		Check(InGame.CrashNote([], [.. mo2.ToolWrites("")], DateTime.Now.AddMinutes(-1)).Contains(report, StringComparison.Ordinal), "a crash report the game has just left in Data is named");
		vortex.Collect();
		Equal(1, mo2.CountWritten("ShaderCache"), "and after it");
		Equal("old.bin", string.Join(" ", Files.Under(there).Select(x => x.Name)), "the mod's own stays in Data");
	}

	// the folder a shader mod writes its cache into is watched in the overwrite while the game runs, also across a second start
	static void T_VortexJoinsTheCacheFolderForAStart()
	{
		using var f = new FakeMo2();
		using var v = new FakeVortex(f);
		var vortex = Mo2Instance.Load(v.Exe, v.DataDir).Vortex!;
		var (there, own) = (Path.Combine(v.GameData, "ShaderCache"), Path.Combine(vortex.Overwrite, "ShaderCache"));
		vortex.Look();
		File.WriteAllText(Path.Combine(there, "a.bin"), "1");
		Check(File.Exists(Path.Combine(own, "a.bin")), "seen in the overwrite while it runs");
		vortex.Collect();
		Check(!Directory.Exists(there) && File.Exists(Path.Combine(own, "a.bin")), "the join goes, the cache stays");
		vortex.Look();
		Check(File.Exists(Path.Combine(there, "a.bin")), "a second start finds what the first made");
		vortex.Collect();
		File.Delete(Path.Combine(own, "a.bin"));
		vortex.Look();
		vortex.Collect();
		Check(!Directory.Exists(there) && !Directory.Exists(own), "an empty one leaves nothing");
	}

	// two names of one file are told from two files, also while another program holds it, and from a folder's list as from the file itself
	static void T_OneFileIsKnownByBothItsNames()
	{
		using var f = new FakeMo2();
		var deep = Directory.CreateDirectory(Path.Combine(f.Root, new string('d', 120), new string('e', 120))).FullName;
		foreach (var dir in new[] { f.Root, deep }) {
			var (one, two, copy) = (Path.Combine(dir, "one.txt"), Path.Combine(dir, "two.txt"), Path.Combine(dir, "copy.txt"));
			File.WriteAllText(one, "x");
			Check(CreateHardLink(AnyLength(two), AnyLength(one), 0), "a second name for it");
			File.Copy(one, copy);
			File.SetLastWriteTimeUtc(copy, File.GetLastWriteTimeUtc(one));
			using (new FileStream(one, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) {
				Check(Files.Id(one) is { } id && id == Files.Id(two) && id != Files.Id(copy) && Files.Id(copy) != null, $"one file: {Files.Id(one)} {Files.Id(two)}, another: {Files.Id(copy)}");
			}
			var list = Files.Numbers(dir);
			foreach (var file in new[] { one, two, copy }) {
				Equal(Files.Id(file)!.Value, list[Path.GetFileName(file)], "by its folder's list: " + Path.GetFileName(file));
			}
		}
		Equal(null, Files.Id(Path.Combine(f.Root, "gone.txt")), "one that is not there");
		static string AnyLength(string a_path) => a_path.Length < 248 ? a_path : @"\\?\" + a_path;
	}

	[System.Runtime.InteropServices.DllImport("kernel32.dll", EntryPoint = "CreateHardLinkW", CharSet = System.Runtime.InteropServices.CharSet.Unicode, ExactSpelling = true)]
	[return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
	static extern bool CreateHardLink(string a_new, string a_there, nint a_none);

	// a link is made whatever its path holds, and none is left where it leads nowhere
	static void T_AJunctionTakesAnyPath()
	{
		using var f = new FakeMo2();
		var odd = Directory.CreateDirectory(Path.Combine(f.Root, "a %TEMP% & b")).FullName;
		var (to, link, none) = (Directory.CreateDirectory(Path.Combine(odd, "to")).FullName, Path.Combine(odd, "link"), Path.Combine(odd, "none"));
		File.WriteAllText(Path.Combine(to, "x.txt"), "x");
		Check(Files.Junction(link, to) && Files.IsLink(link), "the link is made");
		Check(File.ReadAllText(Path.Combine(link, "x.txt")) == "x" && Files.SamePath(new DirectoryInfo(link).LinkTarget!, to), "and leads there");
		Directory.Delete(link);
		Check(File.Exists(Path.Combine(to, "x.txt")), "taken off, it leaves what it led to");
		Check(!Files.Junction(none, Path.Combine(odd, "gone")) && !Directory.Exists(none), "one that leads nowhere is no link, and none is left");
		Check(!Files.Junction(to, odd) && File.Exists(Path.Combine(to, "x.txt")) && !Files.IsLink(to), "a folder that holds something is never made one");
	}

	// a cache folder the player keeps on another disk through a link in Data stays that link, whatever a run starts
	static void T_APlayersOwnLinkInDataStays()
	{
		using var f = new FakeMo2();
		using var v = new FakeVortex(f);
		var vortex = Mo2Instance.Load(v.Exe, v.DataDir).Vortex!;
		var (there, disk) = (Path.Combine(v.GameData, "Grass"), Directory.CreateDirectory(Path.Combine(f.Root, "Other disk")).FullName);
		Junction(there, disk);
		Check(vortex.Check("Test", ["grass"]).Any(i => i.Blocking && i.Text.Contains("loose Grass", StringComparison.Ordinal)), "the grass step says it");
		Check(!vortex.Check("Test", ["texgen"]).Any(i => i.Text.Contains("Grass", StringComparison.Ordinal)), "another step has nothing to say");
		vortex.Look();
		Check(Files.IsLink(there), "it stands for a start");
		vortex.Collect();
		File.WriteAllText(Path.Combine(disk, "a.cgid"), "x");
		vortex.Look();
		vortex.Collect();
		vortex.GiveBack();
		Check(Files.IsLink(there) && File.Exists(Path.Combine(there, "a.cgid")), "and after it, with what it holds");
	}

	// What Vortex costs a start on a big setup: ToolRunnerBigVortex = a folder with "game" and "mods", deployed (skipped when unset).
	// Vortex's own deploy is not in it; its answers come at once
	static void T_ABigVortexSetupIsQuick()
	{
		if (Environment.GetEnvironmentVariable("ToolRunnerBigVortex") is not { Length: > 0 } big) {
			throw new NotNowException("ToolRunnerBigVortex not set");
		}
		using var f = new FakeMo2();
		var data = Path.Combine(f.Root, "Vortex data");
		var folder = Path.Combine(data, "tool runner");
		Directory.CreateDirectory(folder);
		var exe = Path.Combine(f.Root, "Vortex.exe");
		File.WriteAllText(exe, "");
		var plugins = Path.Combine(f.Root, "plugins.txt");
		File.WriteAllText(plugins, "");
		var mods = Directory.GetDirectories(Path.Combine(big, "mods")).Select(m => Path.GetFileName(m)!).Order(StringComparer.Ordinal).ToList();
		File.WriteAllText(Path.Combine(folder, "state.json"), new JsonObject {
			["game"] = "skyrimse", ["gameDir"] = Path.Combine(big, "game"), ["profile"] = "Test", ["staging"] = Path.Combine(big, "mods"), ["downloads"] = f.Root, ["pluginsTxt"] = plugins,
			["mods"] = new JsonArray([.. mods.Select(m => (JsonNode)new JsonObject { ["id"] = m, ["folder"] = m, ["name"] = m, ["on"] = true })]), ["tools"] = new JsonArray(),
		}.ToJsonString());
		var end = false;
		var answers = new Thread(() => {
			for (; !Volatile.Read(ref end); Thread.Sleep(5)) {
				foreach (var ask in Directory.GetFiles(folder, "ask *.txt")) {
					try {
						var said = File.ReadAllText(ask).StartsWith("deploy", StringComparison.Ordinal) ? "deployed" : "ok";
						File.Delete(ask);
						Files.WriteAtomic(Path.Combine(folder, "done" + Path.GetFileName(ask)[3..]), said);
					} catch (IOException) {
					}
				}
			}
		}) { IsBackground = true };
		answers.Start();
		try {
			T Took<T>(string a_what, Func<T> a_do)
			{
				var (sw, held) = (Stopwatch.StartNew(), GC.GetTotalAllocatedBytes());
				var got = a_do();
				Console.WriteLine($"      {a_what}: {sw.Elapsed.TotalSeconds:0.0} s, {(GC.GetTotalAllocatedBytes() - held) / 1048576} MB");
				return got;
			}
			var setup = f.WriteSetup(("pgpatcher", new JsonObject { ["output_mod"] = mods[^1] }), ("xlodgen", new JsonObject { ["output_mod"] = mods[^2] }));
			var v = Took("opened", () => Mo2Instance.Load(exe, data).Making(setup).Vortex!);
			Took("the first look (Pull)", () => { v.Pull("Test"); return 0; });
			for (var i = 0; i < 2; ++i) {
				Took("before a start: Push", () => { v.Push("Test", RunLog.Null, CancellationToken.None); return 0; });
				Took("before a start: Look", () => { v.Look(); return 0; });
				var made = Path.Combine(big, "game", "Data", "textures", "made by the tool.dds");
				File.WriteAllText(made, "x");
				Equal(1, Took("after it: Collect", v.Collect), "the one new file");
				File.Delete(Path.Combine(v.Overwrite, "textures", "made by the tool.dds"));
			}
			v.Ended();
		} finally {
			Volatile.Write(ref end, true);
			answers.Join();
		}
	}

	// the real Vortex on a made-up game, in a data folder and a Windows user folder of the test's own, on a desktop nobody sees:
	// ToolRunnerRealVortex = its Vortex.exe (skipped when unset). A state file sets it up (--merge), its extension answers a whole
	// run and the undo
	static void T_ARealVortexCarriesARun()
	{
		if (Environment.GetEnvironmentVariable("ToolRunnerRealVortex") is not { Length: > 0 } exe || !File.Exists(exe)) {
			throw new NotNowException("ToolRunnerRealVortex not set");
		}
		using var f = new FakeMo2();
		var user = Path.Combine(f.Root, "User");
		var roaming = Path.Combine(user, "AppData", "Roaming");
		var data = Path.Combine(roaming, "vortex");
		var was = new Dictionary<string, string?>();
		void Env(string a_name, string a_value)
		{
			was[a_name] = Environment.GetEnvironmentVariable(a_name);
			Environment.SetEnvironmentVariable(a_name, a_value);
		}
		var ids = new List<int>();
		using var desk = new HiddenDesktop("Tool-Runner-test-vortex");
		try {
			foreach (var d in new[] { data, Path.Combine(user, "AppData", "Local"), Path.Combine(user, "Documents"), Path.Combine(user, "Desktop") }) {
				Directory.CreateDirectory(d);
			}
			Env("USERPROFILE", user);
			Env("APPDATA", roaming);
			Env("LOCALAPPDATA", Path.Combine(user, "AppData", "Local"));
			Env("VORTEX_E2E", "1");
			Env("ELECTRON_USERDATA", data);
			Env("ELECTRON_APPDATA", roaming);
			// the user's own folders are never reached: Windows itself answers a program started like this with the test's
			// (arguments of the test's own: Wine has no PowerShell to ask, and shows Vortex only without its window)
			var more = Environment.GetEnvironmentVariable("ToolRunnerRealVortexArgs") ?? "";
			if (more == "") {
				using var p = Process.Start(new ProcessStartInfo("powershell.exe", "-NoProfile -Command [Console]::OutputEncoding=[Text.Encoding]::UTF8;[Environment]::GetFolderPath('MyDocuments')") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, StandardOutputEncoding = Encoding.UTF8 })!;
				Equal(Path.Combine(user, "Documents"), p.StandardOutput.ReadToEnd().Trim(), "the documents folder of a program started here");
			}

			var head = new byte[512];
			"MZ"u8.CopyTo(head);
			head[0x3C] = 0x40;
			"PE\0\0"u8.CopyTo(head.AsSpan(0x40));
			head[0x44] = 0x64;
			head[0x45] = 0x86;
			foreach (var name in new[] { "SkyrimSE.exe", "SkyrimSELauncher.exe" }) {
				File.WriteAllBytes(Path.Combine(f.Game, name), head);
			}
			foreach (var name in new[] { "binkw64.dll", "steam_api64.dll" }) {
				File.WriteAllText(Path.Combine(f.Game, name), "");
			}
			File.WriteAllText(Path.Combine(f.Mods, "__vortex_staging_folder"), "{\"instance\":\"toolrunner\",\"game\":\"skyrimse\"}");
			JsonObject Of(params (string Key, JsonNode? Value)[] a_values) => new(a_values.Select(v => KeyValuePair.Create(v.Key, v.Value)));
			string[] mods = ["Master Mod", "Base Mod", "Replaced", "Output A", "Output B", "Needs B"];
			var had = Path.Combine(user, "state.json");
			File.WriteAllText(had, Of(
				("app", Of(("instanceId", "toolrunner"))),
				("settings", Of(
					("nexus", Of(("associateNXM", false))), ("update", Of(("channel", "none"))), ("automation", Of(("deploy", false))), ("plugins", Of(("autoSort", false))),
					("profiles", Of(("activeProfileId", "p1"), ("nextProfileId", "p1"), ("lastActiveProfile", Of(("skyrimse", "p1"))))),
					("gameMode", Of(("discovered", Of(("skyrimse", Of(("path", f.Game), ("pathSetManually", true), ("store", "steam"), ("tools", Of()))))))),
					("mods", Of(("installPath", Of(("skyrimse", f.Mods))), ("activator", Of(("skyrimse", "hardlink_activator"))))))),
				("persistent", Of(
					("profiles", Of(("p1", Of(("id", "p1"), ("gameId", "skyrimse"), ("name", "Test"), ("lastActivated", 1),
						("modState", Of([.. mods.Select(m => (m, (JsonNode?)Of(("enabled", true), ("enabledTime", 1))))])))))),
					("mods", Of(("skyrimse", Of([.. mods.Select(m => (m, (JsonNode?)Of(("id", m), ("state", "installed"), ("type", ""), ("installationPath", m), ("attributes", Of(("name", m))))))]))))))).ToJsonString());
			// a mod of the player's with the files the outputs will hold too, behind them in Vortex's own list
			foreach (var name in new[] { "Output A", "Made Here" }) {
				Directory.CreateDirectory(Path.Combine(f.Mods, "Replaced", "textures"));
				File.WriteAllText(Path.Combine(f.Mods, "Replaced", "textures", name + ".dds"), "the mod's own");
			}
			Process Start(string a_args)
			{
				var p = desk.Start(Mo2Control.Quote(exe) + " " + a_args, Path.GetDirectoryName(exe)!);
				ids.Add(p.Id);
				return p;
			}
			Vortex.Extension.Add(data, null);
			var state = Path.Combine(data, "tool runner", "state.json");
			using var vortex = Start(more + " --merge " + Mo2Control.Quote(had));
			for (var sw = Stopwatch.StartNew(); !File.Exists(state); Thread.Sleep(250)) {
				Check(!vortex.HasExited && sw.Elapsed < TimeSpan.FromMinutes(3), $"Vortex wrote its state ({(vortex.HasExited ? "it ended with " + vortex.ExitCode : "still open")}); its windows: " +
					string.Join(" | ", desk.Windows().Where(Native.IsWindowVisible).Select(Native.WindowText)));
			}
			Console.WriteLine($"      its state after {(DateTime.Now - vortex.StartTime).TotalSeconds:0} s: {File.ReadAllText(state).ReplaceLineEndings(" ")[..400]}");
			Vortex.PluginsWait = TimeSpan.FromMinutes(1);
			var mo2 = Mo2Instance.Load(exe, data);
			mo2.Vortex!.Push("Test", RunLog.Null, CancellationToken.None);
			Check(File.Exists(Path.Combine(f.Game, "Data", "OutA.esp")), "its first deploy");
			// (Vortex lists a new plugin unticked: the player's ticks, set as a player's click there would)
			mo2.Vortex.Pull("Test");
			new Profile(mo2, "Test", () => false).ActivatePlugins(mods);
			mo2.Vortex.Push("Test", RunLog.Null, CancellationToken.None);
			mo2.Vortex.Ended();
			Equal(6, File.ReadAllLines(mo2.Vortex.Read().PluginsTxt).Count(l => l.StartsWith('*')), "every plugin ticked");

			void Tool(RunContext a_ctx, string a_mod, string a_plugin)
			{
				StepKit.ParkMod(a_ctx, a_ctx.Journal.Steps.Find(s => s.State == StepState.Running)!.Key, a_mod);
				StepKit.EnsureOutput(a_ctx, a_mod);
				a_ctx.Control.Start(a_ctx.Cancel);
				FakeMo2.Plugin(Path.Combine(f.Game, "Data", a_plugin), false);
				Directory.CreateDirectory(Path.Combine(f.Game, "Data", "textures"));
				// (as the tools write: a new file in the place of the one there)
				File.Delete(Path.Combine(f.Game, "Data", "textures", a_mod + ".dds"));
				File.WriteAllText(Path.Combine(f.Game, "Data", "textures", a_mod + ".dds"), a_mod);
				a_ctx.Control.ToolEnded();
				var ow = a_ctx.Mo2.OverwriteDir;
				Files.Move(Path.Combine(ow, a_plugin), Path.Combine(a_ctx.Mo2.ModDir(a_mod), a_plugin), true);
				Directory.CreateDirectory(Path.Combine(a_ctx.Mo2.ModDir(a_mod), "textures"));
				Files.Move(Path.Combine(ow, "textures", a_mod + ".dds"), Path.Combine(a_ctx.Mo2.ModDir(a_mod), "textures", a_mod + ".dds"), true);
				a_ctx.SetAfter(a_mod);
			}
			StepRegistry.Replace(new FakeStep("landscapefixer", (ctx, s) => Tool(ctx, "Output A", "OutA.esp")));
			StepRegistry.Replace(new FakeStep("synthesis", (ctx, s) => Tool(ctx, "Made Here", "Made.esp")));
			var setup = f.WriteSetup(("landscapefixer", new JsonObject { ["output_mod"] = "Output A" }), ("synthesis", new JsonObject { ["output_mod"] = "Made Here" }));
			setup.Root["mo2"] = new JsonObject { ["exe"] = exe, ["instance"] = data, ["profile"] = "Test" };
			setup.Save();
			var r = Runner.Run(new RunRequest(f.SetupFile, f.Data));
			Console.WriteLine("      " + string.Join("\n      ", File.ReadAllLines(Path.Combine(r.Folder!, "log.txt")).Where(l => l.Contains("Vortex", StringComparison.Ordinal))));
			Equal(RunState.Finished, r.State, r.Verdict);
			var now = mo2.Vortex.Read();
			Check(now.Mods.Exists(m => m is { Folder: "Made Here", On: true }) && now.Mods.Exists(m => m is { Folder: "Output A", On: true }), "the outputs are mods of Vortex's, on");
			var ticks = File.ReadAllText(now.PluginsTxt);
			foreach (var p in new[] { "MasterMod.esm", "BaseMod.esp", "Old.esp", "OutA.esp", "OutB.esp", "NeedsB.esp", "Made.esp" }) {
				Check(ticks.Contains("*" + p, StringComparison.OrdinalIgnoreCase) && File.Exists(Path.Combine(f.Game, "Data", p)), p + " is on, in its place: " + ticks.ReplaceLineEndings(" "));
			}
			foreach (var name in new[] { "Output A", "Made Here" }) {
				Equal(name, File.ReadAllText(Path.Combine(f.Game, "Data", "textures", name + ".dds")), "the output wins over the mod it was built from");
			}
			var undone = Runner.Undo(Journal.Load(r.Folder!));
			Check(Journal.Load(r.Folder!).Undone, "undone: " + undone.Verdict);
			now = mo2.Vortex.Read();
			Check(!now.Mods.Exists(m => m is { Folder: "Made Here", On: true }) && now.Mods.Count(m => m.On) == 6, "Vortex holds what it held: " + string.Join(" ", now.Mods.Select(m => m.Folder + (m.On ? "+" : "-"))));
			Check(!File.Exists(Path.Combine(f.Game, "Data", "Made.esp")) && File.Exists(Path.Combine(f.Game, "Data", "OutA.esp")), "and so does the game folder");
			Equal("the mod's own", File.ReadAllText(Path.Combine(f.Game, "Data", "textures", "Made Here.dds")), "the mod's own file is back");
			Check(desk.Leak == null, "it showed on the player's screen: " + desk.Leak);
		} catch (Exception) {
			foreach (var log in Directory.GetFiles(data, "vortex*.log")) {
				Console.WriteLine("      " + string.Join("\n      ", Files.ReadSharedText(log).Split('\n').TakeLast(40)));
			}
			throw;
		} finally {
			ids.ForEach(Procs.KillTree);
			foreach (var (name, value) in was) {
				Environment.SetEnvironmentVariable(name, value);
			}
			Thread.Sleep(1000);
			Files.DeleteDir(user);
		}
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
