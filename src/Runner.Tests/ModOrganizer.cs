// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json.Nodes;
using ToolRunner;
using ToolRunner.Steps;

namespace ToolRunner.Tests;

// Mod Organizer started, waited for, asked and closed; Steam and the game's own boxes; the data folder
public static partial class Program
{
	// a run that finished stays finished when an after-run command fails: said in its notes, the profile put back once, the
	// command run once
	static void T_AfterRunCommandFailingKeepsTheRunFinished()
	{
		using var f = new FakeMo2();
		StepRegistry.Replace(new FakeStep("landscapefixer", (ctx, s) => WriteOutput(ctx, "landscapefixer", "Output A", "OutA.esp")));
		var s = f.WriteSetup(("landscapefixer", new JsonObject { ["output_mod"] = "Output A" }));
		var marker = Path.Combine(f.Root, "after ran.txt");
		s.Root["afterRun"] = new JsonArray($"echo ran>>\"{marker}\" & exit /b 5", $"echo next>>\"{marker}\"");
		s.Save();
		var r = Runner.Run(new RunRequest(f.SetupFile, f.Data));
		Equal(RunState.Finished, r.State, "finished: " + r.Verdict);
		var j = Journal.All(Runner.RunsDir(f.Data)).First();
		Check(j.Notes.Any(n => n.Contains("exit code 5", StringComparison.Ordinal)), "the failed command is in the run's notes: " + string.Join("; ", j.Notes));
		Equal("ran|next", string.Join("|", File.ReadAllLines(marker).Select(l => l.Trim())), "each command ran once, and the one after the failed one too");
		Check(ProfileOf(f).IsOn("Output A"), "the built output on");
	}

	static void T_BeforeRunCommandMustSucceed()
	{
		using var f = new FakeMo2();
		StepRegistry.Replace(new FakeStep("landscapefixer", (ctx, s) => throw new InvalidOperationException("must not run")));
		var s = f.WriteSetup(("landscapefixer", []));
		s.Root["beforeRun"] = new JsonArray("exit /b 3");
		s.Save();
		var before = f.Text("modlist.txt");
		var r = Runner.Run(new RunRequest(f.SetupFile, f.Data));
		Check(r.State == RunState.Failed && r.Verdict.Contains("exit code 3", StringComparison.Ordinal), "refused when the before-run command fails: " + r.Verdict);
		Equal(before, f.Text("modlist.txt"), "nothing changed");
	}

	// the room a run needs is the forecast's alone: an old setup's flat floor ("minFreeGb") no longer stops a start
	static void T_AnOldFlatDiskFloorStopsNoStart()
	{
		using var f = new FakeMo2();
		StepRegistry.Replace(new FakeStep("landscapefixer", (ctx, s) => { }));
		var s = f.WriteSetup(("landscapefixer", []));
		s.Root["minFreeGb"] = 1_000_000;
		s.Save();
		var notes = Preflight.Run(s, Mo2Instance.Load(f.Exe, f.Instance), ["landscapefixer"]);
		Check(!notes.Any(i => i.Text.Contains("GB free on the disk that holds", StringComparison.Ordinal)), "no flat floor: " + string.Join(" | ", notes.Select(i => i.Text)));
	}

	static void T_MissingProfileRefused()
	{
		using var f = new FakeMo2();
		var s = f.WriteSetup(("landscapefixer", []));
		((JsonObject)s.Root["mo2"]!)["profile"] = "Nope";
		s.Save();
		var r = Runner.Run(new RunRequest(f.SetupFile, f.Data));
		Check(r.Verdict.Contains("no profile", StringComparison.Ordinal), r.Verdict);
	}

	static void T_CloseWaitsForADownloadToEnd()
	{
		using var f = new FakeMo2();
		var mo2 = Mo2Instance.Load(f.Exe, f.Instance);
		Directory.CreateDirectory(mo2.DownloadsDir);
		var dl = Path.Combine(mo2.DownloadsDir, "Some Mod.7z.unfinished");
		File.WriteAllText(dl, "");
		var open = true;
		var c = new Mo2Control(mo2, "Test", RunLog.Null) { RunningProbe = () => open };
		var t = Task.Run(() => {
			Thread.Sleep(1500);
			File.Delete(dl);
			open = false;
		});
		var sw = Stopwatch.StartNew();
		c.Close();
		t.Wait();
		Check(sw.Elapsed >= TimeSpan.FromSeconds(1.4), "it waited for the download instead of closing MO2 under it");
	}

	static void T_CloseGivesUpOnALongDownload()
	{
		using var f = new FakeMo2();
		var mo2 = Mo2Instance.Load(f.Exe, f.Instance);
		Directory.CreateDirectory(mo2.DownloadsDir);
		File.WriteAllText(Path.Combine(mo2.DownloadsDir, "Big.7z.unfinished"), "");
		var keep = Mo2Control.BusyWait;
		Mo2Control.BusyWait = TimeSpan.FromSeconds(1);
		try {
			var c = new Mo2Control(mo2, "Test", RunLog.Null) { RunningProbe = () => true };
			Throws<Mo2BusyException>(() => c.Close(), "a download that never ends");
		} finally {
			Mo2Control.BusyWait = keep;
		}
	}

	// MO2's readiness, timed short; the statics go back after each test
	static void FastReady(Action a_body)
	{
		var (q, l, p) = (Mo2Control.ReadyQuiet, Mo2Control.ReadyLimit, Mo2Control.Poll);
		Mo2Control.ReadyQuiet = TimeSpan.FromSeconds(1);
		Mo2Control.ReadyLimit = TimeSpan.FromMinutes(2);
		Mo2Control.Poll = TimeSpan.FromMilliseconds(100);
		try {
			a_body();
		} finally {
			(Mo2Control.ReadyQuiet, Mo2Control.ReadyLimit, Mo2Control.Poll) = (q, l, p);
		}
	}

	static void T_ReadyWaitsWhileMo2StillLoads() => FastReady(() => {
		using var f = new FakeMo2();
		var sw = Stopwatch.StartNew();
		// a full core busy for 2 s (its plugins loading), then quiet
		var c = new Mo2Control(Mo2Instance.Load(f.Exe, f.Instance), "Test", RunLog.Null) {
			RunningProbe = () => true,
			ReadyProbe = () => new(true, true, sw.Elapsed < TimeSpan.FromSeconds(2) ? sw.Elapsed : TimeSpan.FromSeconds(2), null),
		};
		c.WaitReady(default);
		Check(sw.Elapsed >= TimeSpan.FromSeconds(2.9), $"ready after {sw.Elapsed.TotalSeconds:0.0} s - before MO2 finished loading");
		Check(InTime(sw.Elapsed, TimeSpan.FromSeconds(6)), $"ready only after {sw.Elapsed.TotalSeconds:0.0} s - a quiet MO2 was not taken as ready");
	});

	static void T_ReadyNowWhenMo2IsAlreadyQuiet() => FastReady(() => {
		using var f = new FakeMo2();
		var looks = 0;
		var c = new Mo2Control(Mo2Instance.Load(f.Exe, f.Instance), "Test", RunLog.Null) { ReadyProbe = () => { ++looks; return new(true, true, TimeSpan.FromSeconds(9), null); } };
		c.WaitReady(default);
		// (its looks, not the clock: a busy PC only makes them fewer)
		var most = (int)Math.Ceiling(Mo2Control.ReadyQuiet / Mo2Control.Poll) + 3;
		Check(looks <= most, $"a quiet MO2 was looked at {looks} times, {most} are enough");
	});

	static void T_ReadyGivesUpNamingWhy() => FastReady(() => {
		using var f = new FakeMo2();
		Mo2Control.ReadyLimit = TimeSpan.FromSeconds(1);
		var hung = new Mo2Control(Mo2Instance.Load(f.Exe, f.Instance), "Test", RunLog.Null) { ReadyProbe = () => new(true, false, TimeSpan.Zero, null) };
		try {
			hung.WaitReady(default);
			Check(false, "a hung MO2 was taken as ready");
		} catch (StepFailedException e) {
			Check(e.Message.Contains("does not answer", StringComparison.Ordinal), e.Message);
		}
		var boxed = new Mo2Control(Mo2Instance.Load(f.Exe, f.Instance), "Test", RunLog.Null) { ReadyProbe = () => new(true, true, TimeSpan.Zero, "Some plugins failed to load") };
		try {
			boxed.WaitReady(default);
			Check(false, "an MO2 with a box open was taken as ready");
		} catch (StepFailedException e) {
			Check(e.Message.Contains("plugins failed", StringComparison.Ordinal), e.Message);
		}
	});

	static void T_LostRequestIsAnsweredAndAskedAgain() => FastReady(() => {
		using var f = new FakeMo2();
		int launches = 0, pressed = 0;
		string? box = null;
		var c = new Mo2Control(Mo2Instance.Load(f.Exe, f.Instance), "Test", RunLog.Null) {
			ReadyProbe = () => new(true, true, TimeSpan.Zero, box),
			PressBoxProbe = _ => { ++pressed; box = null; },
			// the first request reaches an MO2 still loading: it shows its box and no tool starts; the second one works
			Launch = (_, _) => { if (++launches == 1) { box = "failed to receive data from secondary process: Unknown error"; } return 1; },
		};
		var pid = c.LaunchTool("run -e Tool", () => launches >= 2 ? 4242 : 0, TimeSpan.FromMinutes(5), default);
		Equal<int?>(4242, pid, "the tool's process");
		Equal(2, launches, "requests sent");
		Equal(1, pressed, "boxes answered");
	});

	static void T_ToolThatNeverStartsIsReported() => FastReady(() => {
		using var f = new FakeMo2();
		var launches = 0;
		var c = new Mo2Control(Mo2Instance.Load(f.Exe, f.Instance), "Test", RunLog.Null) {
			ReadyProbe = () => new(true, true, TimeSpan.Zero, null),
			Launch = (_, _) => ++launches,
		};
		var pid = c.LaunchTool("run -e Tool", () => 0, TimeSpan.FromSeconds(1), default);
		Equal<int?>(null, pid, "no process");
		Equal(1, launches, "a request with no box is not sent again");
	});

	// an add-on's program that is done between two looks started and did its work: Mod Organizer's log of its virtual folder names it,
	// or the file it makes is there; one that never started is still said to have not
	static void T_AProgramDoneBeforeItIsSeenDidStart() => FastReady(() => {
		using var f = new FakeMo2();
		var keep = Mo2Control.QuickToolSettle;
		Mo2Control.QuickToolSettle = TimeSpan.FromSeconds(1);
		try {
			var program = Path.Combine(f.Mods, "Base Mod", "tools", "Quick " + Guid.NewGuid().ToString("N")[..8] + ".exe");
			var logs = Path.Combine(f.Instance, "logs");
			Directory.CreateDirectory(logs);
			var log = Path.Combine(logs, "usvfs-2026-01-01_00-00-00.log");
			string Hook(string a_program) => $"12:00:00.000 [I] inithooks called mod_organizer_instance in process {a_program}:29100 (log level 1, dump type 1, dump path C:/x/crashDumps)\r\n";
			// the same program in an earlier session, and another program now, are not this start
			File.WriteAllText(log, Hook(program));
			Mo2Control Control(Action a_started) => new(Mo2Instance.Load(f.Exe, f.Instance), "Test", RunLog.Null) {
				RunningProbe = () => true,
				ReadyProbe = () => new(true, true, TimeSpan.FromSeconds(9), null),
				Launch = (_, _) => { a_started(); return 1; },
			};
			var image = Path.GetFileName(program);
			var sw = Stopwatch.StartNew();
			Check(Control(() => File.AppendAllText(log, Hook(program))).RunProgram(program, image, null, default) == null, "it started and ended: no process to hold, no failure");
			Check(sw.Elapsed >= TimeSpan.FromSeconds(1) && InTime(sw.Elapsed, TimeSpan.FromSeconds(30)), $"known after the settle, not at the start limit ({sw.Elapsed.TotalSeconds:0.0} s)");
			var made = Path.Combine(f.Overwrite, "MyPatch.esp");
			Check(Control(() => File.WriteAllText(made, "plugin")).RunProgram(program, image, null, default, () => File.Exists(made)) == null, "with no log of it, the file it makes says so");
			var shell = Path.Combine(Environment.SystemDirectory, "cmd.exe");
			sw.Restart();
			Check(Control(() => File.AppendAllText(log, Hook(shell) + Hook(program))).RunProgram(shell, image, "/c run.cmd", default, null, program) == null, "started by a command file: its own path is the one that says so");
			Check(Mo2Control.HookOf(Hook(program).Trim(), program.ToUpperInvariant()) && !Mo2Control.HookOf(Hook(Path.Combine(f.Mods, "Other.exe")).Trim(), program), "only its own path is it");
			Check(!Mo2Control.HookOf("remove from process 28992", program), "a line that names no program is none");
		} finally {
			Mo2Control.QuickToolSettle = keep;
		}
	});

	// an add-on's program that is done before it is seen is judged by the end code its command file wrote down, and is started once: a
	// file it wrote and then an error is no output, and what it printed is kept with the run
	static void T_AQuickAddOnIsJudgedByItsEndCode() => FastReady(() => {
		using var f = new FakeMo2();
		var keep = Mo2Control.QuickToolSettle;
		var keepWork = AddOnStep.WorkDir;
		Mo2Control.QuickToolSettle = TimeSpan.FromSeconds(1);
		// (beside the program's own: the user's temp folder can hold a space, which the command file's path may not)
		var work = AddOnStep.WorkDir = Path.Combine(Path.GetDirectoryName(Brand.WorkRoot)!, "ToolRunnerTests-" + Guid.NewGuid().ToString("N"));
		var starts = 0;
		var (printed, late) = ("", "");
		CancellationTokenSource? stop = null;
		try {
			f.Mod("Patcher");
			f.Mod("Patch Output");
			var program = Path.Combine(f.Mods, "Patcher", "Quick " + Guid.NewGuid().ToString("N")[..8] + ".exe");
			File.Copy(Path.Combine(Environment.SystemDirectory, "cmd.exe"), program);
			var made = Path.Combine(f.Overwrite, "MyPatch.esp");
			void Run(string a_args)
			{
				var addOn = new JsonObject { ["schema"] = 1, ["author"] = "a modder", ["name"] = "My patcher", ["program"] = Path.GetFileName(program), ["arguments"] = a_args, ["output"] = "Patch Output", ["makes"] = "MyPatch.esp", ["minutes"] = 1 };
				var file = Directory.CreateDirectory(Path.Combine(f.Mods, "Patcher", Brand.Compact)).FullName + "\\my patcher.json";
				File.WriteAllText(file, addOn.ToJsonString());
				var read = AddOns.Read(file, Path.Combine(f.Mods, "Patcher")) ?? throw new InvalidOperationException("the add-on does not read: " + string.Join("; ", AddOns.Problems(File.ReadAllText(file), Path.Combine(f.Mods, "Patcher"))));
				var settings = new JsonObject { ["file"] = file, ["sha"] = read.Hash, ["output_mod"] = "Patch Output" };
				f.WriteSetup((read.Key, settings));
				var ctx = StepContext(f, read.Key, null, stop?.Token ?? default);
				ctx.Control.RunningProbe = () => true;
				ctx.Control.ReadyProbe = () => new(true, true, TimeSpan.FromSeconds(9), null);
				// (Mod Organizer's part: it starts what it is asked to; the patcher writes its file before it ends)
				ctx.Control.Launch = (a_cmd, _) => {
					var file = System.Text.RegularExpressions.Regex.Match(a_cmd, "/c ([^\"]+\\.cmd)").Groups[1].Value;
					if (stop != null) {
						late = file;
						stop.Cancel();
						return a_cmd.IndexOf(" run ", StringComparison.Ordinal);
					}
					File.WriteAllText(made, "plugin");
					++starts;
					using var p = Process.Start(new ProcessStartInfo("cmd.exe", "/c " + file) { UseShellExecute = false, CreateNoWindow = true })!;
					p.WaitForExit();
					return a_cmd.IndexOf(" run ", StringComparison.Ordinal);
				};
				try {
					new AddOnStep(read.Key).Run(ctx, new StepSettings(settings));
				} finally {
					var kept = Path.Combine(ctx.Journal.Folder, "My patcher output.txt");
					printed = File.Exists(kept) ? File.ReadAllText(kept) : "";
					ctx.Log.Dispose();
					ctx.Control.ReleaseOwned();
				}
			}
			var said = Thrown<StepFailedException>(() => Run("/d /c exit 1"), "an error").Message;
			Check(said.Contains("ended with the code 1", StringComparison.Ordinal), "a file written before an error is no output: " + said);
			Check(!File.Exists(Path.Combine(f.Mods, "Patch Output", "MyPatch.esp")), "and never reaches the output mod");
			Check(starts == 1 && printed.Contains("exit code 1", StringComparison.Ordinal), $"started once, what it printed kept with the run: {starts}, {printed}");
			File.Delete(made);
			Run("/d /c echo all is well");
			Check(File.Exists(Path.Combine(f.Mods, "Patch Output", "MyPatch.esp")), "one that ended well is taken");
			Check(starts == 2 && printed.Contains("all is well", StringComparison.Ordinal), "and started once too");
			Equal(0, Directory.GetFiles(AddOnStep.WorkDir).Length, "nothing of either start is left behind");
			// a Stop before Mod Organizer came to start it: the command file is gone, so a start that comes after starts nothing
			File.Delete(made);
			stop = new CancellationTokenSource();
			Thrown<OperationCanceledException>(() => Run("/d /c echo all is well"), "a Stop while the start was on its way");
			Check(late != "" && !File.Exists(late), "the command file is gone: " + late);
			using (var p = Process.Start(new ProcessStartInfo("cmd.exe", "/c " + late) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true })!) {
				p.WaitForExit();
				Check(p.ExitCode != 0 && Directory.GetFiles(AddOnStep.WorkDir).Length == 0, "started late, it starts nothing");
			}
			Check(GrassStep.WrapperText("a", "", "said", null, "ended").EndsWith(">\"ended\" echo %TRCODE%\r\n", StringComparison.Ordinal), "the end code stands alone in its file, after everything else");
		} finally {
			Mo2Control.QuickToolSettle = keep;
			AddOnStep.WorkDir = keepWork;
			stop?.Dispose();
			if (Directory.Exists(work)) {
				Directory.Delete(work, true);
			}
		}
	});

	// two MO2 starts in the same second: the loser's "already running" box is answered OK, and MO2 is then ready
	// only within a minute of a start this run sent; a box of a copy the player started is left alone (and named on time-out)
	static void T_AlreadyRunningBoxIsAnswered() => FastReady(() => {
		using var f = new FakeMo2();
		var pressed = 0;
		string? box = "An instance of Mod Organizer is already running";
		var c = new Mo2Control(Mo2Instance.Load(f.Exe, f.Instance), "Test", RunLog.Null) {
			RunningProbe = () => false,
			LeftoverProbe = () => [],
			Launch = (_, _) => 1,
			ReadyProbe = () => new(true, true, TimeSpan.Zero, box),
			PressBoxProbe = _ => { ++pressed; box = null; },
		};
		c.Start(default);
		Equal(1, pressed, "boxes answered after our own start");
		Mo2Control.ReadyLimit = TimeSpan.FromSeconds(1);
		var notOurs = 0;
		var theirs = new Mo2Control(Mo2Instance.Load(f.Exe, f.Instance), "Test", RunLog.Null) {
			ReadyProbe = () => new(true, true, TimeSpan.Zero, "An instance of Mod Organizer is already running"),
			PressBoxProbe = _ => ++notOurs,
		};
		Throws<StepFailedException>(() => theirs.WaitReady(default), "a box we did not cause keeps MO2 not ready");
		Equal(0, notOurs, "a box of a copy the player started was pressed");
	});

	// a box that stays open after OK cannot hold the ready wait past its limit
	static void T_ABoxThatStaysOpenEndsTheWait() => FastReady(() => {
		using var f = new FakeMo2();
		Mo2Control.ReadyLimit = TimeSpan.FromSeconds(1);
		var c = new Mo2Control(Mo2Instance.Load(f.Exe, f.Instance), "Test", RunLog.Null) {
			ReadyProbe = () => new(true, true, TimeSpan.Zero, "failed to receive data from secondary process"),
			PressBoxProbe = _ => { },
		};
		var sw = Stopwatch.StartNew();
		Throws<StepFailedException>(() => c.WaitReady(default), "an endless box");
		Check(InTime(sw.Elapsed, TimeSpan.FromSeconds(4)), $"the wait ran {sw.Elapsed.TotalSeconds:0.0} s past a 1 s limit");
	});

	// Start itself waits for the leftover before it launches MO2
	static void T_StartWaitsForTheLeftoverFirst() => FastReady(() => {
		using var f = new FakeMo2();
		var keep = Mo2Control.LeftoverWait;
		Mo2Control.LeftoverWait = TimeSpan.FromSeconds(3);
		try {
			int probes = 0, probesAtLaunch = -1;
			var c = new Mo2Control(Mo2Instance.Load(f.Exe, f.Instance), "Test", RunLog.Null) {
				RunningProbe = () => false,
				LeftoverProbe = () => ++probes < 3 ? [(99003, "TheWatcherDump.exe")] : [],
				Launch = (_, _) => { probesAtLaunch = probes; return 1; },
				ReadyProbe = () => new(true, true, TimeSpan.Zero, null),
			};
			c.Start(default);
			Equal(3, probesAtLaunch, "probe calls when MO2 was launched (only after the leftover was gone)");
		} finally {
			Mo2Control.LeftoverWait = keep;
		}
	});

	// a finished download MO2 left as "<file>.unfinished" beside the same bytes is no download in progress; a real one still is
	static void T_StaleUnfinishedDownloadIsNotInProgress()
	{
		var d = Path.Combine(Path.GetTempPath(), "Tool Runner tests", "dl " + Guid.NewGuid().ToString("N")[..8]);
		Directory.CreateDirectory(d);
		try {
			File.WriteAllText(Path.Combine(d, "Done.zip"), "same bytes");
			File.WriteAllText(Path.Combine(d, "Done.zip.unfinished"), "same bytes");
			File.WriteAllText(Path.Combine(d, "Going.zip.unfinished"), "part");
			File.WriteAllText(Path.Combine(d, "Diff.zip"), "the whole file");
			File.WriteAllText(Path.Combine(d, "Diff.zip.unfinished"), "the whole fil?");
			var (active, stale) = Mo2Control.Downloads(d);
			Equal("Diff.zip.unfinished, Going.zip.unfinished", string.Join(", ", active.Order()), "still downloading");
			Equal("Done.zip.unfinished", string.Join(", ", stale), "finished, left behind");
		} finally {
			Directory.Delete(d, true);
		}
	}

	// what the check only tells: none of it stops a start
	static void T_TheChecksNotesSayWhatTheyFound()
	{
		using var f = new FakeMo2();
		var tool = Path.Combine(f.Root, "Tools", "SomeTool");
		Directory.CreateDirectory(tool);
		var exe = Path.Combine(tool, "SomeTool.exe");
		File.WriteAllText(exe, "x");
		File.WriteAllText(Path.Combine(tool, "settings.json"), "{}");
		var ini = Path.Combine(f.Instance, "ModOrganizer.ini");
		File.WriteAllText(ini, File.ReadAllText(ini).Replace("[customExecutables]\r\nsize=1\r\n", "[customExecutables]\r\nsize=2\r\n" +
			$"2\\title=SomeTool\r\n2\\binary={exe.Replace('\\', '/')}\r\n2\\arguments=\r\n", StringComparison.Ordinal));
		var setup = f.WriteSetup(("pgpatcher", []), ("landscapefixer", new JsonObject { ["output_mod"] = "Output A", ["executable"] = "SomeTool" }), ("ourownidea", []));
		var mo2 = Mo2Instance.Load(f.Exe, f.Instance);
		ToolSettings.Keep(setup, "landscapefixer", "SomeTool", [Path.Combine(tool, "settings.json")]);
		Directory.CreateDirectory(mo2.DownloadsDir);
		File.WriteAllText(Path.Combine(mo2.DownloadsDir, "Done.zip"), "same bytes");
		File.WriteAllText(Path.Combine(mo2.DownloadsDir, "Done.zip.unfinished"), "same bytes");
		List<Issue> Look() => Preflight.Run(setup, mo2, ["pgpatcher", "landscapefixer"]);
		const string Updated = "the tool was updated after its settings were kept";
		Check(!Look().Any(i => i.Text.StartsWith(Updated, StringComparison.Ordinal)), "a tool as old as its settings is not told as updated");
		File.SetLastWriteTimeUtc(exe, DateTime.UtcNow.AddHours(1));
		var found = Look();
		foreach (var said in new[] { "this setup names step(s) this version does not have, left out of the run: ourownidea", "Mod Organizer keeps 1 download(s) that already finished as \"unfinished\" (Done.zip.unfinished)",
			"out of the recommended order: Landscape Fixer runs after PGPatcher", Updated }) {
			Check(found.Any(i => !i.Blocking && i.Text.StartsWith(said, StringComparison.Ordinal)), said + ": " + string.Join(" | ", found.Select(i => i.Text)));
		}
		// an open Mod Organizer: closed by the run, or left open when the setup says so and the companion is there for it
		const string Closes = "Mod Organizer is open - the run will close it", Stays = "Mod Organizer is open - it stays open during the run";
		Equal(Closes, Preflight.OpenNote(setup, mo2).Text, "as every setup has it");
		setup.Root["keepMo2Open"] = true;
		Equal(Closes, Preflight.OpenNote(setup, mo2).Text, "asked to stay open, without the companion");
		Mo2MenuEntry.Add(mo2, @"D:\Tools\Tool Runner.exe");
		Equal(Stays, Preflight.OpenNote(setup, mo2).Text, "and with it");
		setup.Root["keepMo2Open"] = false;
		Equal(Closes, Preflight.OpenNote(setup, mo2).Text, "the companion alone keeps nothing open");
	}

	// a program still running from MO2's folders (a dead game's crash dumper) holds MO2's start: waited for, then named
	static void T_LeftoverFromMo2FoldersHoldsTheStart()
	{
		using var f = new FakeMo2();
		var keep = Mo2Control.LeftoverWait;
		Mo2Control.LeftoverWait = TimeSpan.FromMilliseconds(400);
		try {
			var calls = 0;
			var ends = new Mo2Control(Mo2Instance.Load(f.Exe, f.Instance), "Test", RunLog.Null) {
				LeftoverProbe = () => ++calls < 3 ? [(99001, "TheWatcherDump.exe")] : [],
			};
			ends.WaitForLeftovers(default);
			Check(calls >= 3, "the start went on while the leftover still ran");
			var stays = new Mo2Control(Mo2Instance.Load(f.Exe, f.Instance), "Test", RunLog.Null) {
				LeftoverProbe = () => [(99002, "SkyrimDiagHelper.exe")],
			};
			try {
				stays.WaitForLeftovers(default);
				Check(false, "MO2 would start beside a leftover program");
			} catch (StepFailedException e) {
				Check(e.Message.Contains("SkyrimDiagHelper.exe (process 99002)", StringComparison.Ordinal), e.Message);
			}
		} finally {
			Mo2Control.LeftoverWait = keep;
		}
	}

	// a Steam copy of the game: Steam started first when it is not running; a GOG copy, or Steam already up, starts nothing
	static void T_SteamStartedBeforeTheGame() => FastReady(() => {
		using var f = new FakeMo2();
		var keep = Mo2Control.SteamSettle;
		Mo2Control.SteamSettle = TimeSpan.Zero;
		try {
			const string steamGame = @"E:\Games\SteamLibrary\steamapps\common\Skyrim Special Edition";
			Check(Mo2Control.IsSteamGame(steamGame), "a Steam library path");
			Check(!Mo2Control.IsSteamGame(@"C:\GOG Games\Skyrim Anniversary Edition"), "a GOG path");
			Check(!Mo2Control.IsSteamGame(f.Game), "a copied game folder with no Steam library");
			File.WriteAllText(Path.Combine(f.Game, "steam_api64.dll"), "");
			Check(Mo2Control.IsSteamGame(f.Game), "a Steam copy moved out of steamapps (a modlist's Stock Game)");
			var up = false;
			var cmds = new List<string>();
			var c = new Mo2Control(Mo2Instance.Load(f.Exe, f.Instance), "Test", RunLog.Null) {
				SteamRunningProbe = () => up,
				SteamExeProbe = () => @"C:\Program Files (x86)\Steam\steam.exe",
				Launch = (cmd, _) => { cmds.Add(cmd); up = true; return 1; },
			};
			c.EnsureSteam(@"C:\GOG Games\Skyrim Anniversary Edition", default);
			Equal(0, cmds.Count, "nothing started for a GOG game");
			c.EnsureSteam(steamGame, default);
			Equal(1, cmds.Count, "Steam started once");
			Check(cmds[0].Contains("steam.exe\" -silent", StringComparison.OrdinalIgnoreCase), cmds[0]);
			c.EnsureSteam(steamGame, default);
			Equal(1, cmds.Count, "Steam already up - not started again");
			var none = new Mo2Control(Mo2Instance.Load(f.Exe, f.Instance), "Test", RunLog.Null) { SteamRunningProbe = () => false, SteamExeProbe = () => null };
			Throws<StepFailedException>(() => none.EnsureSteam(steamGame, default), "no Steam to start");
		} finally {
			Mo2Control.SteamSettle = keep;
		}
	});

	// a Steam another Windows user was given in this session is not the player's: told by whose it is, else by the one Steam has on record
	static void T_ASteamOfAnotherUserIsNotThePlayers()
	{
		Check(Mo2Control.ServesThisUser(7, true, 0), "it runs as the player, whatever Steam has on record");
		Check(!Mo2Control.ServesThisUser(7, false, 7), "it runs as somebody else");
		Check(Mo2Control.ServesThisUser(7, null, 7), "Windows does not say (started as administrator), and it is the one on record");
		Check(!Mo2Control.ServesThisUser(7, null, 0) && !Mo2Control.ServesThisUser(7, null, 8), "Windows does not say, and none or another one is on record");
		Equal<bool?>(true, Procs.Mine(Environment.ProcessId), "this very program runs as the player");
		Check(Procs.Mine(int.MaxValue - 3) == null, "one that is not there: not known");
	}

	// the boxes of a loader the player starts in the minutes of the run's own start are the player's
	static void T_ALoaderThePlayerStartsIsTheirs()
	{
		var launched = DateTime.UtcNow;
		var began = new Dictionary<int, DateTime?> { [1] = launched.AddSeconds(3), [2] = launched.AddSeconds(4), [3] = launched.AddMinutes(-9), [4] = null };
		Equal("1", string.Join(" ", InGame.OwnLoaders([1, 2, 3, 4], launched.ToLocalTime(), p => began[p], p => p != 2)),
			"the run's own; not the player's (2), one of an earlier start (3) or one Windows says nothing of (4)");
	}

	// LaunchGame starts Steam BEFORE it asks MO2 for the game
	static void T_LaunchGameStartsSteamFirst() => FastReady(() => {
		using var f = new FakeMo2();
		var keep = Mo2Control.SteamSettle;
		Mo2Control.SteamSettle = TimeSpan.Zero;
		try {
			File.WriteAllText(Path.Combine(f.Game, "steam_api64.dll"), "");
			bool steam = false, mo2 = false;
			var cmds = new List<string>();
			var c = new Mo2Control(Mo2Instance.Load(f.Exe, f.Instance), "Test", RunLog.Null) {
				RunningProbe = () => mo2,
				LeftoverProbe = () => [],
				SteamRunningProbe = () => steam,
				SteamExeProbe = () => @"C:\Program Files (x86)\Steam\steam.exe",
				ReadyProbe = () => new(true, true, TimeSpan.Zero, null),
				Launch = (cmd, _) => {
					cmds.Add(cmd);
					steam |= cmd.Contains("steam.exe", StringComparison.OrdinalIgnoreCase);
					mo2 |= cmd.Contains("ModOrganizer.exe", StringComparison.OrdinalIgnoreCase);
					return 1;
				},
			};
			var pid = c.LaunchGame("SKSE", () => cmds.Any(x => x.Contains("run -e", StringComparison.Ordinal)) ? 4243 : 0, default);
			Equal(4243, pid, "the game's process");
			var s = cmds.FindIndex(x => x.Contains("steam.exe\" -silent", StringComparison.OrdinalIgnoreCase));
			var g = cmds.FindIndex(x => x.Contains("run -e", StringComparison.Ordinal));
			Check(s >= 0 && g > s, $"Steam at {s}, the game start at {g}: " + string.Join(" | ", cmds));
			Check(cmds.All(x => x.Contains("steam.exe", StringComparison.OrdinalIgnoreCase) || x.Contains(f.Exe, StringComparison.OrdinalIgnoreCase)),
				"a start outside the fake MO2: " + string.Join(" | ", cmds));
		} finally {
			Mo2Control.SteamSettle = keep;
		}
	});

	// the start wait answers each box through its own press: the plugin error's No, a notice's button; an unknown one stops it
	static void T_NativeBoxesArePressedByTheirVerdict()
	{
		var pressed = new List<string>();
		InGame.AnswerNativeBoxes([
			new InGame.NativeBox("Plugin error", "SKSE plugin X.dll failed to load. Continue running?", ["Yes", "No"], l => pressed.Add("1:" + l)),
			new InGame.NativeBox("Notice", "Settings reset.", ["OK"], l => pressed.Add("2:" + l)),
		], RunLog.Null);
		Equal("1:No, 2:OK", string.Join(", ", pressed), "buttons pressed");
		pressed.Clear();
		Throws<StepFailedException>(() => InGame.AnswerNativeBoxes([
			new InGame.NativeBox("Question", "Overwrite your settings?", ["Yes", "No"], l => pressed.Add("3:" + l))], RunLog.Null), "an unknown box");
		Equal(0, pressed.Count, "an unknown box was pressed");
	}

	// a Windows box of the game before DevBench answers: SKSE's plugin error -> No, a notice -> its button, anything else stops
	static void T_GameWindowsBoxesBeforeDevBench()
	{
		var (press, note) = InGame.NativeBoxVerdict("Plugin error",
			"SKSE plugin ENBWorldspaceWeatherlists.dll failed to load. Continue running the game?", ["&Yes", "&No"]);
		Equal("No", press, "SKSE's plugin error");
		Check(note.Contains("ENBWorldspaceWeatherlists.dll", StringComparison.Ordinal), note);
		Equal("OK", InGame.NativeBoxVerdict("Notice", "Your settings were reset.", ["OK"]).Press, "a one-button notice");
		Equal<string?>(null, InGame.NativeBoxVerdict("Question", "Overwrite your settings?", ["Yes", "No"]).Press, "an unknown question");
		// a box whose one button is Cancel shows something going on: pressing it would call that off
		var (cancel, why) = InGame.NativeBoxVerdict("Working", "Rebuilding the cache, please wait.", ["Cancel"]);
		Check(cancel == null && why.StartsWith("the game shows a Windows box this step does not answer", StringComparison.Ordinal) && why.Contains("Rebuilding the cache", StringComparison.Ordinal),
			"a lone Cancel is never pressed, and the box is named: " + why);
		// Windows gives a plain notice's lone OK the control id of Cancel: only the button's own words tell the two apart
		Equal("OK", string.Join(",", Uia.BoxNames([("Cancel", "OK")], "Abbrechen")), "a notice's lone OK is named by its words");
		Equal("Aceptar", string.Join(",", Uia.BoxNames([("Cancel", "Aceptar")], "Cancelar", ["Aceptar", "Cerrar"])), "in Windows' own language too");
		Equal("Cancel", string.Join(",", Uia.BoxNames([("Cancel", "Aceptar")], "Cancel", [])), "words nobody here knows under Cancel's id stay a Cancel");
		Equal("Cancel", string.Join(",", Uia.BoxNames([("Cancel", "Abbrechen")], "Cancel", ["OK", "Close"])), "a program's own language need not be Windows': its Cancel is never taken for a notice's button");
		Equal("Close", string.Join(",", Uia.BoxNames([("Cancel", "Close")], "Abbrechen")), "a lone Close under Cancel's id acknowledges");
		Equal("Cancel", string.Join(",", Uia.BoxNames([("Cancel", "Cancel")], "")), "a lone Cancel is a Cancel");
		Equal("Cancel", string.Join(",", Uia.BoxNames([("Cancel", "abbrechen")], "Abbrechen")), "in Windows' own language too");
		// Windows' own words for its buttons on a German Windows
		static string German(string a_standard) => a_standard switch { "Yes" => "Ja", "No" => "Nein", "Cancel" => "Abbrechen", "Close" => "Schliessen", "OK" => "OK", _ => "" };
		Equal("Yes,No", string.Join(",", Uia.BoxNames([("Yes", "Ja"), ("No", "Nein")], "Abbrechen", null, German)), "two buttons: each by what it is, in Windows' own words");
		Equal("OK,Cancel", string.Join(",", Uia.BoxNames([("OK", "OK"), ("Cancel", "Abbrechen")], "Abbrechen")), "a Cancel beside an OK keeps its name");
		Equal("Repack now", string.Join(",", Uia.BoxNames([(null, "Repack now")], "")), "a button of the program's own by its words");
		Equal("Cancel", string.Join(",", Uia.BoxNames([(null, "Abbrechen")], "Abbrechen")), "a lone Cancel by its words alone, whatever its id");
		Equal("OK", string.Join(",", Uia.BoxNames([("OK", "OK")], "Abbrechen")), "a lone OK under its own id");
		Equal("Close", string.Join(",", Uia.BoxNames([("Close", "Schliessen")], "Abbrechen", null, German)), "a lone Close stays a notice's button");
		// A program's own buttons under the ids of standard ones keep their own words (TexGen's last question, as a real run met it: read
		// by the ids alone it was a question with a No, and the run stopped on a TexGen that had finished)
		Equal("Exit TexGen,Zip and Exit,Check log,Restart", string.Join(",", Uia.BoxNames([("OK", "Exit TexGen"), ("Cancel", "Zip and Exit"), ("Yes", "Check log"), ("No", "Restart")], "Cancel", null, German)),
			"a program's own words under standard ids are never a Yes, a No or an OK");
		Equal("Zip and Exit", string.Join(",", Uia.BoxNames([("OK", "Zip and Exit")], "Cancel")), "nor is a lone button of its own an OK to acknowledge");
		Equal("Ja,Nein", string.Join(",", Uia.BoxNames([("Yes", "Ja"), ("No", "Nein")], "Cancel")), "words Windows does not use here stay the program's own");
	}

	// a mod's box that promises a second one (perks being reset) keeps the settle going; an ordinary notice does not
	static void T_BoxThatPromisesAnotherIsWaitedFor()
	{
		Check(InGame.PromisesBox("Ordinator: perk reset in progress. A message box will appear when the process is complete."), "the promise");
		Check(!InGame.PromisesBox("Sacrosanct: scripts modified by another mod were found."), "a plain notice");
		Check(!InGame.PromisesBox("Your new settings will appear after you reload."), "'will appear' about something else");
		var t0 = new DateTime(2026, 11, 2, 20, 0, 0, DateTimeKind.Utc);
		var plain = t0.AddSeconds(60);
		Equal(t0.AddMinutes(10), InGame.SettleUntil(plain, t0, "A message box will appear when the process is complete."), "the promise holds 10 minutes");
		Equal(t0.AddSeconds(80), InGame.SettleUntil(plain, t0.AddSeconds(70), "Perks reset."), "the promised box ends the hold (10 s more)");
		Equal(plain, InGame.SettleUntil(plain, t0.AddSeconds(5), "A notice."), "an early notice keeps the plain minute");
	}

	// Bottled Shaders' "[DDC]" line ends the compile watch on a warm start - unless a compile ("remaining=N" > 0) follows it
	static void T_BootPassOverEndsTheCompileWatch()
	{
		Check(InGame.BootPassOver(["[2026-10-28 19:33:10.000] [info] [ShaderTiming] x remaining=0", "[2026-10-28 19:33:54.000] [info] [DDC] 6651 entries, 0 trimmed"]),
			"warm start: the trim line stands");
		Check(!InGame.BootPassOver(["[19:33:54.000] [info] [DDC] 6651 entries", "[19:34:10.000] [info] [ShaderTiming] Very slow y remaining=41"]),
			"a compile after the trim line");
		Check(!InGame.BootPassOver(["[19:33:10.000] [info] [ShaderTiming] x remaining=12"]), "no trim line yet");
		Check(!InGame.BootPassOver(["Open Shaders 2.19.0 loaded"]), "a shader mod that writes no trim line");
		var start = new DateTime(2026, 11, 2, 19, 30, 0);
		Check(!InGame.BootPassOver(["[2026-11-01 22:10:00.000] [info] [DDC] 6651 entries"], start), "an earlier session's trim line");
		Check(InGame.BootPassOver(["[2026-11-02 19:30:40.000] [info] [DDC] 6651 entries"], start), "this start's trim line");
	}

	// the leak guard, both ways, with a harmless program (no window of any kind - the "player's screen" is the fake below)
	static void T_LeakGuardEndsAToolThatShowsOnThePlayersScreen()
	{
		var keep = HiddenDesktop.OnPlayersDesktop;
		var end = HiddenDesktop.End;
		HiddenDesktop.GuardPoll = TimeSpan.FromMilliseconds(100);
		try {
			// Windows' own ping, which opens no window of any kind: HiddenDesktop.Start gives a console program no console at
			// all (CREATE_NO_WINDOW)
			var ping = $"\"{Path.Combine(Environment.SystemDirectory, "PING.EXE")}\" -n 31 127.0.0.1";
			HiddenDesktop.OnPlayersDesktop = _ => [];
			using (var quiet = new HiddenDesktop("Tool-Runner-test-a")) {
				using var p = quiet.Start(ping, Path.GetTempPath());
				Thread.Sleep(800);
				Check(quiet.Leak == null && !p.HasExited, "a tool that stays hidden was ended");
				Procs.KillTree(p.Id);
			}
			HiddenDesktop.OnPlayersDesktop = pids => pids.Count > 0 ? [(nint)1] : [];
			using (var leaky = new HiddenDesktop("Tool-Runner-test-b")) {
				using var p = leaky.Start(ping, Path.GetTempPath());
				// (up to 20 s: the suite may run on a PC busy with other builds, where the guard's look can be late; the tool
				// itself would run 30 s, so an end inside 20 s is still the guard's)
				var sw = Stopwatch.StartNew();
				while (!p.HasExited && sw.Elapsed < TimeSpan.FromSeconds(20)) {
					Thread.Sleep(100);
				}
				Check(p.HasExited, "a tool that showed on the player's screen was not ended");
				Check(leaky.Leak?.Contains("player's screen", StringComparison.Ordinal) == true, "no reason given: " + leaky.Leak);
			}
			// an end that does not take is tried again
			var tries = 0;
			HiddenDesktop.End = (pid, at) => {
				if (++tries > 2) {
					end(pid, at);
				}
			};
			using (var stubborn = new HiddenDesktop("Tool-Runner-test-c")) {
				using var p = stubborn.Start(ping, Path.GetTempPath());
				Check(p.WaitForExit(20_000), $"one that did not end at once was left on the player's screen ({tries} tries)");
			}
		} finally {
			HiddenDesktop.End = end;
			HiddenDesktop.OnPlayersDesktop = keep;
			HiddenDesktop.GuardPoll = TimeSpan.FromMilliseconds(500);
		}
	}

	static void T_BlockedPutBackKeepsTheRestoreButton()
	{
		using var f = new FakeMo2();
		var plugins = Path.Combine(f.ProfileDir, "plugins.txt");
		// held open by another program for the whole put-back (it may be read, not replaced); a read-only mark alone no longer
		// blocks a write - the file is written and stays read-only
		FileStream? held = null;
		StepRegistry.Replace(new FakeStep("landscapefixer", (ctx, s) => {
			File.AppendAllText(plugins, "Stray.esp\r\n");
			held = new FileStream(plugins, FileMode.Open, FileAccess.Read, FileShare.Read);
		}));
		f.WriteSetup(("landscapefixer", []));
		try {
			var r = Runner.Run(new RunRequest(f.SetupFile, f.Data));
			Check(r.Verdict.Contains("could NOT be put back", StringComparison.Ordinal), "the failed put-back is said: " + r.Verdict);
			var j = Journal.Interrupted(Runner.RunsDir(f.Data));
			Check(j is { NeedsRestore: true }, "the run is offered for Restore");
			held!.Dispose();
			held = null;
			Equal(RunState.Restored, Runner.Restore(j!).State, "Restore works once the file is free");
			Check(!f.Text("plugins.txt").Contains("Stray.esp", StringComparison.Ordinal), "plugins.txt as before");
			Check(Journal.Interrupted(Runner.RunsDir(f.Data)) == null, "nothing left to restore");
		} finally {
			held?.Dispose();
		}
	}

	// what a setup names as replaced by a step stays off, whichever step it is: the setup's to say, no step's to remember
	static void T_RetiredModsStayOffAfterTheRun()
	{
		foreach (var step in new[] { "synthesis", "landscapefixer", "pgpatcher", "xlodgen", "acmos", "grass", "treelodgen", "texgen", "dyndolod", "anvillod", "easylod", "pandora", "nemesis" }) {
			using var f = new FakeMo2();
			StepRegistry.Replace(new FakeStep(step, (ctx, s) => WriteOutput(ctx, step, "Output A", "OutA.esp")));
			// (its own output named among them stays on)
			f.WriteSetup((step, new JsonObject { ["output_mod"] = "Output A", ["replaces"] = new JsonArray("Replaced", "output a") }));
			var r = Runner.Run(new RunRequest(f.SetupFile, f.Data));
			Equal(RunState.Finished, r.State, step + ": " + r.Verdict);
			var p = ProfileOf(f);
			Check(!p.IsOn("Replaced") && p.IsOn("Output A"), step + ": the replaced mod stays off, the output is on");
			Check(!f.Text("plugins.txt").Contains("*Old.esp", StringComparison.Ordinal), step + ": its plugin unticked");
		}
	}

	// an old output and the one that replaces it hold plugins of the same names: the new one's stays ticked, run after run
	static void T_ARepeatedRunKeepsAPluginAReplacedModHoldsToo()
	{
		using var f = new FakeMo2();
		f.Mod("Older Output", ("OutA.esp", false, []));
		var list = Path.Combine(f.ProfileDir, "modlist.txt");
		File.WriteAllText(list, File.ReadAllText(list).Replace("+Output A", "+Output A\r\n+Older Output", StringComparison.Ordinal));
		StepRegistry.Replace(new FakeStep("landscapefixer", (ctx, s) => WriteOutput(ctx, "landscapefixer", "Output A", "OutA.esp")));
		f.WriteSetup(("landscapefixer", new JsonObject { ["output_mod"] = "Output A", ["replaces"] = new JsonArray("Older Output") }));
		foreach (var time in new[] { "first", "second" }) {
			var r = Runner.Run(new RunRequest(f.SetupFile, f.Data));
			Equal(RunState.Finished, r.State, time + ": " + r.Verdict);
			Check(ProfileOf(f).IsOn("Output A") && !ProfileOf(f).IsOn("Older Output"), time + " run: the mods");
			Check(f.Text("plugins.txt").Contains("*OutA.esp", StringComparison.Ordinal), time + " run: the plugin is ticked");
		}
	}

	// ... but where the step built nothing, or a later step has built that very mod
	static void T_AModIsReplacedOnlyByWhatWasBuilt()
	{
		using var f = new FakeMo2();
		StepRegistry.Replace(new FakeStep("xlodgen", (ctx, s) => ctx.NotBuiltInto.Add("Output A")));
		f.WriteSetup(("xlodgen", new JsonObject { ["output_mod"] = "Output A", ["replaces"] = new JsonArray("Replaced") }));
		var r = Runner.Run(new RunRequest(f.SetupFile, f.Data));
		Equal(RunState.Finished, r.State, r.Verdict);
		Check(ProfileOf(f).IsOn("Replaced"), "a tool that left its output in its folder replaces nothing");
		StepRegistry.Replace(new FakeStep("landscapefixer", (ctx, s) => WriteOutput(ctx, "landscapefixer", "Output A", "OutA.esp")));
		StepRegistry.Replace(new FakeStep("pgpatcher", (ctx, s) => WriteOutput(ctx, "pgpatcher", "Replaced", "Old.esp")));
		f.WriteSetup(("landscapefixer", new JsonObject { ["output_mod"] = "Output A", ["replaces"] = new JsonArray("Replaced") }), ("pgpatcher", new JsonObject { ["output_mod"] = "Replaced" }));
		r = Runner.Run(new RunRequest(f.SetupFile, f.Data));
		Equal(RunState.Finished, r.State, r.Verdict);
		Check(ProfileOf(f).IsOn("Replaced") && ProfileOf(f).IsOn("Output A"), "one a later step builds is on");
	}

	// a mod of the player's needs a plugin of the replaced one: on, the game would not start. It stays off and is named, and the undo brings both back
	static void T_AModThatNeedsAReplacedOneStaysOffAndIsNamed()
	{
		using var f = new FakeMo2();
		f.Mod("Needs Old", ("NeedsOld.esp", false, ["Old.esp"]));
		foreach (var (file, line) in new[] { ("modlist.txt", "+Needs Old"), ("plugins.txt", "*NeedsOld.esp"), ("loadorder.txt", "NeedsOld.esp") }) {
			var path = Path.Combine(f.ProfileDir, file);
			var was = File.ReadAllText(path);
			File.WriteAllText(path, file == "modlist.txt" ? was.Replace("+Needs B", line + "\r\n+Needs B", StringComparison.Ordinal) : was + line + "\r\n");
		}
		StepRegistry.Replace(new FakeStep("landscapefixer", (ctx, s) => WriteOutput(ctx, "landscapefixer", "Output A", "OutA.esp")));
		f.WriteSetup(("landscapefixer", new JsonObject { ["output_mod"] = "Output A", ["replaces"] = new JsonArray("Replaced") }));
		var r = Runner.Run(new RunRequest(f.SetupFile, f.Data));
		Equal(RunState.Finished, r.State, r.Verdict);
		var p = ProfileOf(f);
		Check(!p.IsOn("Needs Old") && !f.Text("plugins.txt").Contains("*NeedsOld.esp", StringComparison.Ordinal), "off, its plugin with it");
		Check(p.IsOn("Needs B") && p.IsOn("Base Mod"), "nothing else is");
		var note = Journal.Load(r.Folder!).Notes.Single(n => n.StartsWith("\"Needs Old\" is left switched off", StringComparison.Ordinal));
		Check(note.Contains("Old.esp", StringComparison.Ordinal), "said why: " + note);
		var back = Runner.Undo(Journal.Load(r.Folder!));
		p = ProfileOf(f);
		Check(p.IsOn("Needs Old") && p.IsOn("Replaced") && f.Text("plugins.txt").Contains("*NeedsOld.esp", StringComparison.Ordinal), "both on again after the undo: " + back.Verdict);
	}

	// an old output that cannot come back (a file of it locked): the run says so (never "back as it was"), the mod stays off while
	// it is out - and once Restore puts it back, it is on again (it was never "replaced for good")
	static void T_OutputStillOutIsOffUntilItComesBack()
	{
		using var f = new FakeMo2();
		FileStream? held = null;
		StepRegistry.Replace(new FakeStep("landscapefixer", (ctx, s) => {
			StepKit.ParkMod(ctx, "landscapefixer", "Output A");
			var parked = ctx.Journal.Parked.Last(p => p.Mod == "Output A");
			held = new FileStream(Path.Combine(parked.To, "OutA.esp"), FileMode.Open, FileAccess.Read, FileShare.None);
			throw new StepFailedException("the tool crashed");
		}));
		f.WriteSetup(("landscapefixer", new JsonObject { ["output_mod"] = "Output A" }));
		try {
			var r = Runner.Run(new RunRequest(f.SetupFile, f.Data));
			Equal(RunState.Failed, r.State, "failed");
			Check(r.Verdict.Contains("except Output A", StringComparison.Ordinal), "the verdict names what is still out: " + r.Verdict);
			Check(!ProfileOf(f).IsOn("Output A"), "kept off while its old output is out");
			var j = Journal.Interrupted(Runner.RunsDir(f.Data));
			Check(j is { NeedsRestore: true }, "Restore is offered");
			Check(!j!.Retire.Contains("Output A"), "never marked replaced for good");
			held!.Dispose();
			held = null;
			Equal(RunState.Restored, Runner.Restore(Journal.Load(j.Folder)).State, "Restore once the file is free");
			Check(File.Exists(Path.Combine(f.Mods, "Output A", "OutA.esp")), "its old output is back");
			var p = ProfileOf(f);
			Check(p.IsOn("Output A") && p.IsOn("Output B") && p.IsOn("Needs B"), "the profile as it was, Output A on again");
		} finally {
			held?.Dispose();
		}
	}

	// a learned-settings record that names a file outside its own folder (damaged or edited by hand) is refused, nothing read
	static void T_LearnedSettingsStayInTheirFolder()
	{
		using var f = new FakeMo2();
		var live = Path.Combine(f.Root, "tool.ini");
		File.WriteAllText(live, "mine=1");
		f.WriteSetup(("landscapefixer", new JsonObject { ["output_mod"] = "Output A", ["executable"] = "SomeTool" }));
		var setup = Setup.Load(f.SetupFile);
		ToolSettings.Keep(setup, "landscapefixer", "SomeTool", [live]);
		var rec = Path.Combine(ToolSettings.Folder(setup, "landscapefixer"), "learned.json");
		var o = JsonNode.Parse(File.ReadAllText(rec))!.AsObject();
		o["Files"]![0]!["Stored"] = @"..\..\..\..\Setups\Test.json";
		File.WriteAllText(rec, o.ToJsonString());
		StepRegistry.Replace(new FakeStep("landscapefixer", (ctx, s) => throw new InvalidOperationException("must not run")));
		var r = Runner.Run(new RunRequest(f.SetupFile, f.Data));
		Equal(RunState.Failed, r.State, "refused");
		Check(r.Verdict.Contains("outside their folder", StringComparison.Ordinal), "said why: " + r.Verdict);
		Equal("mine=1", File.ReadAllText(live), "the player's file untouched");
	}

	// the preview names the tools, what goes off and why, and what is replaced for good - and changes nothing
	static void T_PreviewSaysWhatARunDoes()
	{
		using var f = new FakeMo2();
		f.WriteSetup(("landscapefixer", new JsonObject { ["output_mod"] = "Output A" }),
			("synthesis", new JsonObject { ["output_mod"] = "Output B", ["replaces"] = new JsonArray("Replaced") }));
		var before = Profile.OrderFiles.Select(n => Path.Combine(f.ProfileDir, n)).Where(File.Exists).Select(File.ReadAllBytes).ToList();
		var setup = Setup.Load(f.SetupFile);
		var p = RunPreview.Build(setup, Mo2Instance.Load(f.Exe, f.Instance), Runner.Plan(setup, null, null, null));
		Equal(2, p.Steps.Count, "two tools");
		var off = p.OffForTheRun.ToDictionary(o => o.Mod, o => o.Why);
		Check(off.TryGetValue("Output A", out var a) && a.Contains("Landscape Fixer", StringComparison.Ordinal), "Output A off, made by Landscape Fixer");
		Check(off.ContainsKey("Output B") && off.ContainsKey("Replaced"), "Output B and the replaced mod off");
		Check(off.TryGetValue("Needs B", out var nb) && nb.Contains("OutB.esp", StringComparison.Ordinal), "a mod needing Output B's plugin off with it, said why");
		Check(!off.ContainsKey("Base Mod"), "nothing else");
		Equal("Replaced", p.ReplacedForGood.Single(), "the replaced mod is kept off after");
		var lines = p.Lines(k => k == "landscapefixer" ? TimeSpan.FromMinutes(3) : null);
		Check(lines.Any(l => l.Contains("usually 3 min", StringComparison.Ordinal)) && lines.Any(l => l.Contains("never timed", StringComparison.Ordinal)),
			"the usual times and the untimed step: " + string.Join(" | ", lines));
		var after = Profile.OrderFiles.Select(n => Path.Combine(f.ProfileDir, n)).Where(File.Exists).Select(File.ReadAllBytes).ToList();
		Check(before.Zip(after).All(x => x.First.SequenceEqual(x.Second)) && before.Count == after.Count, "the profile byte for byte as before");
		Check(!Directory.Exists(Runner.RunsDir(f.Data)) || Directory.GetDirectories(Runner.RunsDir(f.Data)).Length == 0, "no run record made");
	}

	// only the last few runs' backups stay - this setup's oldest go, another setup's never
	static void T_OnlyTheLastBackupsAreKept()
	{
		using var f = new FakeMo2();
		StepRegistry.Replace(new FakeStep("landscapefixer", (ctx, s) => WriteOutput(ctx, "landscapefixer", "Output A", "OutA.esp")));
		var setup = f.WriteSetup(("landscapefixer", new JsonObject { ["output_mod"] = "Output A" }));
		setup.Root["keepBackups"] = 2;
		setup.Save();
		for (var d = 1; d <= 4; ++d) {
			var old = Path.Combine(f.Backups, $"2026-01-0{d} 00-00-00 Test");
			Directory.CreateDirectory(old);
			var ro = Path.Combine(old, "old.txt");
			File.WriteAllText(ro, "x");
			File.SetAttributes(ro, FileAttributes.ReadOnly);
		}
		Directory.CreateDirectory(Path.Combine(f.Backups, "2026-01-01 00-00-00 Other"));
		Directory.CreateDirectory(Path.Combine(f.Backups, "my own folder"));
		var r = Runner.Run(new RunRequest(f.SetupFile, f.Data));
		Equal(RunState.Finished, r.State, r.Verdict);
		var left = Directory.GetDirectories(f.Backups).Select(Path.GetFileName).Order(StringComparer.Ordinal).ToList();
		Equal(4, left.Count, "this run's, the newest old one, the other setup's, the player's own folder: " + string.Join(" | ", left));
		Check(left.Contains("2026-01-04 00-00-00 Test") && !left.Contains("2026-01-03 00-00-00 Test"), "the newest old one stays, older ones go");
		Check(left.Contains("2026-01-01 00-00-00 Other") && left.Contains("my own folder"), "another setup's and a folder not of a run stay");
	}

	// the rename: saves, tasks and stamps made under the old name are still the runner's own
	static void T_OldNameIsStillOurs()
	{
		Check(Brand.Made(InGame.SaveClean), "a new save of ours");
		Check(Brand.Made("MO2 Tool Runner - clean save"), "a save made under the old name");
		Check(!Brand.Made("Save9 - Lydia"), "a player's save");
		Check(!Brand.Made(Brand.Name + "clean save"), "only the name followed by \" - \"");
		Check(Brand.AllNames.First() == Brand.Name && Brand.AllNames.Contains("MO2 Tool Runner"), "both names known, the new one first");
	}

	// The data kept in Windows' app-data folder - copied whole, its paths repointed, the old folder gone; never
	// over a folder that holds anything, and a copy that fails leaves the data where it was
	static void T_TheDataMovesWholeToTheAppDataFolder()
	{
		var root = Path.Combine(Path.GetTempPath(), "Tool Runner tests", "data move " + Guid.NewGuid().ToString("N")[..8]);
		var from = Path.Combine(root, "beside", Brand.Name + " Data");
		var to = Path.Combine(root, "appdata", Brand.Name);
		try {
			Directory.CreateDirectory(Path.Combine(from, "Setups"));
			Directory.CreateDirectory(Path.Combine(from, "Runs", "2026-01-01 00-00-00 Test"));
			Directory.CreateDirectory(Path.Combine(from, "empty folder"));
			File.WriteAllText(Path.Combine(from, "Setups", "Test.json"), "{ \"name\": \"Test\" }");
			var record = new JsonObject { ["SetupFile"] = Path.Combine(from, "Setups", "Test.json"), ["Other"] = @"D:\elsewhere\x.json" };
			File.WriteAllText(Path.Combine(from, "Runs", "2026-01-01 00-00-00 Test", "journal.json"), record.ToJsonString());
			// a folder that holds anything is never moved into
			Directory.CreateDirectory(to);
			File.WriteAllText(Path.Combine(to, "something.txt"), "x");
			Throws<InvalidOperationException>(() => DataFolder.MoveTo(from, to), "a folder that holds files is refused");
			Check(File.Exists(Path.Combine(from, "Setups", "Test.json")), "and the data stays where it was");
			File.Delete(Path.Combine(to, "something.txt"));
			// a folder inside the data, or one that holds it, would be copied into itself and removed with it
			Throws<InvalidOperationException>(() => DataFolder.MoveTo(from, Path.Combine(from, "inside")), "a folder inside the data is refused");
			Throws<InvalidOperationException>(() => DataFolder.MoveTo(from, Path.GetDirectoryName(from)!), "a folder that holds the data is refused");
			Check(File.Exists(Path.Combine(from, "Setups", "Test.json")) && !Directory.Exists(Path.Combine(from, "inside")), "and nothing moved");
			Equal<string?>(null, DataFolder.MoveTo(from, to), "nothing is left to do by hand");
			Check(!Directory.Exists(from), "the old folder is gone");
			Check(!File.Exists(Path.Combine(to, ".renamed from.txt")), "every path was repointed: the copy carries no mark of a move to finish");
			Check(File.ReadAllText(Path.Combine(to, "Setups", "Test.json")).Contains("Test", StringComparison.Ordinal) && Directory.Exists(Path.Combine(to, "empty folder")), "every file and folder is in the new place");
			var moved = (JsonObject)JsonNode.Parse(File.ReadAllText(Path.Combine(to, "Runs", "2026-01-01 00-00-00 Test", "journal.json")))!;
			Check(Files.SamePath(moved["SetupFile"]!.GetValue<string>(), Path.Combine(to, "Setups", "Test.json")) && moved["Other"]!.GetValue<string>() == @"D:\elsewhere\x.json",
				"a path into the data folder follows it, any other path stays");
			Check(DataFolder.Chosen(to) && !DataFolder.StandsIn(Path.GetDirectoryName(from)!, " Data"), "the next start finds no data beside the program and the new place marked as the player's choice");
			// an app-data folder that only holds data (a copy that could not write beside itself kept it there) is no choice of the
			// player's: a new copy elsewhere keeps its own folder beside it
			var other = Path.Combine(root, "other appdata");
			Directory.CreateDirectory(Path.Combine(other, "Runs"));
			Check(DataFolder.HasData(other) && !DataFolder.Chosen(other), "data alone is not the player's choice");
			// a copy of a move that was cut off before it counted (its mark names the folder it came from) is made again
			var from2 = Path.Combine(root, "beside 2", Brand.Name + " Data");
			var to2 = Path.Combine(root, "appdata 2", Brand.Name);
			Directory.CreateDirectory(Path.Combine(from2, "Setups"));
			File.WriteAllText(Path.Combine(from2, "Setups", "Two.json"), "{ \"name\": \"Two\" }");
			Directory.CreateDirectory(to2);
			File.WriteAllText(Path.Combine(to2, ".renamed from.txt"), from2);
			// (half of the data's own file, as a copy cut off in the middle of it leaves it)
			Directory.CreateDirectory(Path.Combine(to2, "Setups"));
			File.WriteAllText(Path.Combine(to2, "Setups", "Two.json"), "{ \"na");
			File.WriteAllText(Path.Combine(to2, ".copied.txt"), "Setups\\Two.json\n");
			Check(DataFolder.MoveTo(from2, to2) == null && File.ReadAllText(Path.Combine(to2, "Setups", "Two.json")).Contains("\"Two\"", StringComparison.Ordinal),
				"a half copy of the same move is replaced by the whole one");
			// a move that counted (the old folder's mark) is finished by the next start, whatever was left of it
			var old3 = Path.Combine(root, "beside 3", Brand.Name + " Data");
			var to3 = Path.Combine(root, "appdata 3", Brand.Name);
			Directory.CreateDirectory(old3);
			Directory.CreateDirectory(to3);
			File.WriteAllText(Path.Combine(old3, DataFolder.MovedMark), to3);
			Check(DataFolder.MovedTo(old3) is { } where && Files.SamePath(where, to3), "the mark names where the data went");
			DataFolder.FinishMove(old3, to3);
			Check(DataFolder.Chosen(to3) && !Directory.Exists(old3), "the new folder is the player's choice and the old one is gone");
			// the old folder's mark goes last: while a file of it is held, the mark stays for the next start to finish the move
			var old4 = Path.Combine(root, "beside 4", Brand.Name + " Data");
			var to4 = Path.Combine(root, "appdata 4", Brand.Name);
			Directory.CreateDirectory(old4);
			Directory.CreateDirectory(to4);
			File.WriteAllText(Path.Combine(old4, DataFolder.MovedMark), to4);
			File.WriteAllText(Path.Combine(old4, "held.json"), "{}");
			using (new FileStream(Path.Combine(old4, "held.json"), FileMode.Open, FileAccess.Read, FileShare.None)) {
				DataFolder.FinishMove(old4, to4);
				Check(File.Exists(Path.Combine(old4, DataFolder.MovedMark)), "a file that will not go keeps the mark beside it");
			}
			DataFolder.FinishMove(old4, to4);
			Check(!Directory.Exists(old4) && !Directory.EnumerateDirectories(Path.GetDirectoryName(old4)!).Any(), "and the next start removes the rest, the mark last, nothing left beside it");
			// the old folder leaves its data-folder name before its mark goes: what a stop at that moment leaves is no data folder
			var beside8 = Path.Combine(root, "beside 8");
			Directory.CreateDirectory(Path.Combine(beside8, Brand.Name + " Data (being removed 1a2b3c4d)"));
			Check(!DataFolder.StandsIn(beside8, " Data"), "a folder left half way through its removal is never taken for the data");
			// the copy is made beside the new place and takes its name when whole: one left by a cut-off move is this move's and
			// goes; a path that only looks as if it lies in the data ("../") is left as it was
			var from7 = Path.Combine(root, "beside 7", Brand.Name + " Data");
			var to7 = Path.Combine(root, "appdata 7", Brand.Name);
			Directory.CreateDirectory(Path.Combine(from7, "Setups"));
			File.WriteAllText(Path.Combine(from7, "Setups", "Up.json"), "{ \"mo2\": \"" + (from7 + "/../MO2").Replace("\\", "\\\\", StringComparison.Ordinal) + "\" }");
			Directory.CreateDirectory(to7 + " (being copied)");
			// (as a cut-off move leaves it: its mark names the data folder it came from first, then part of the copy)
			File.WriteAllText(Path.Combine(to7 + " (being copied)", ".renamed from.txt"), from7);
			Directory.CreateDirectory(Path.Combine(to7 + " (being copied)", "Setups"));
			File.WriteAllText(Path.Combine(to7 + " (being copied)", "Setups", "Up.json"), "{ \"mo");
			// (and its own list, which names each file before it is copied)
			File.WriteAllText(Path.Combine(to7 + " (being copied)", ".copied.txt"), "Setups\\Up.json\n");
			Check(DataFolder.MoveTo(from7, to7) == null && File.Exists(Path.Combine(to7, "Setups", "Up.json")) && !Directory.Exists(to7 + " (being copied)"),
				"a copy left by a cut-off move is replaced, and the whole copy takes the new place's name");
			Equal((from7 + "/../MO2").Replace("\\", "/", StringComparison.Ordinal),
				JsonNode.Parse(File.ReadAllText(Path.Combine(to7, "Setups", "Up.json")))!["mo2"]!.GetValue<string>().Replace("\\", "/", StringComparison.Ordinal), "a path that leaves the data folder by \"..\" stays as it was");
			// a copy of a move that never counted (its source still holds the data) is never taken for the data folder
			var parent9 = Path.Combine(root, "appdata 9");
			var source9 = Path.Combine(root, "beside 9", Brand.Name + " Data");
			Directory.CreateDirectory(Path.Combine(source9, "Setups"));
			Directory.CreateDirectory(Path.Combine(parent9, Brand.Name));
			File.WriteAllText(Path.Combine(parent9, Brand.Name, ".renamed from.txt"), source9);
			Check(Files.SamePath(DataFolder.Adopt(parent9, "", () => false), source9) && File.Exists(Path.Combine(parent9, Brand.Name, ".renamed from.txt")),
				"the data stays where it came from, and the copy keeps its mark for the move to be made again");
			// a cut-off move retried: its own staged copy goes, a file another program put in it meanwhile stays (and the move waits)
			var from13 = Path.Combine(root, "beside 13", Brand.Name + " Data");
			var to13 = Path.Combine(root, "appdata 13", Brand.Name);
			Directory.CreateDirectory(Path.Combine(from13, "Setups"));
			File.WriteAllText(Path.Combine(from13, "Setups", "S.json"), "{}");
			File.WriteAllText(Path.Combine(from13, "Setups", "T.json"), "{}");
			Directory.CreateDirectory(Path.Combine(to13 + " (being copied)", "Setups"));
			File.WriteAllText(Path.Combine(to13 + " (being copied)", ".renamed from.txt"), from13);
			File.WriteAllText(Path.Combine(to13 + " (being copied)", ".copied.txt"), "Setups\\S.json\n");
			File.WriteAllText(Path.Combine(to13 + " (being copied)", "Setups", "S.json"), "{}");
			// (another program's file, where a data file not copied yet would have gone)
			File.WriteAllText(Path.Combine(to13 + " (being copied)", "Setups", "T.json"), "theirs");
			Throws<InvalidOperationException>(() => DataFolder.MoveTo(from13, to13), "a staged copy that also holds another's file");
			Check(File.ReadAllText(Path.Combine(to13 + " (being copied)", "Setups", "T.json")) == "theirs" && !File.Exists(Path.Combine(to13 + " (being copied)", "Setups", "S.json")),
				"its own copy is gone; the other file stays, though a data file of that name was still to come");
			// a move that fails while it copies: what it copied by its own list goes, a file another program put there stays
			var from15 = Path.Combine(root, "beside 15", Brand.Name + " Data");
			var to15 = Path.Combine(root, "appdata 15", Brand.Name);
			Directory.CreateDirectory(Path.Combine(from15, "Setups"));
			File.WriteAllText(Path.Combine(from15, "Setups", "A.json"), "{ \"a\": 1 }");
			DataFolder.AfterCopy = a_staging => {
				File.WriteAllText(Path.Combine(a_staging, "theirs.txt"), "x");
				// (and a copy that will not read back whole: the move fails)
				File.WriteAllText(Path.Combine(a_staging, "Setups", "A.json"), "{ \"a\": 2 }");
			};
			try {
				Throws<IOException>(() => DataFolder.MoveTo(from15, to15), "a copy that does not read back whole");
			} finally {
				DataFolder.AfterCopy = null;
			}
			Check(File.Exists(Path.Combine(to15 + " (being copied)", "theirs.txt")) && !File.Exists(Path.Combine(to15 + " (being copied)", "Setups", "A.json")) &&
				File.Exists(Path.Combine(from15, "Setups", "A.json")), "takes back only what it copied; another's file stays, and the data is where it was");
			// another program's file at a data file's name, made the moment before that file is copied: the copy fails, and the
			// file - never on the copy's list - stays
			var from17 = Path.Combine(root, "beside 17", Brand.Name + " Data");
			var to17 = Path.Combine(root, "appdata 17", Brand.Name);
			Directory.CreateDirectory(Path.Combine(from17, "Setups"));
			File.WriteAllText(Path.Combine(from17, "Setups", "B.json"), "{}");
			DataFolder.BeforeCopy = a_target => File.WriteAllText(a_target, "theirs");
			try {
				Throws<IOException>(() => DataFolder.MoveTo(from17, to17), "a file put where a copy goes, the moment before");
			} finally {
				DataFolder.BeforeCopy = null;
			}
			Check(File.ReadAllText(Path.Combine(to17 + " (being copied)", "Setups", "B.json")) == "theirs", "that file stays as it was");
			// a cut-off move whose last copy is not on its list yet (stopped between the copy and the list): that file stays, and
			// the move waits for it - no file the list does not name is taken away
			var from18 = Path.Combine(root, "beside 18", Brand.Name + " Data");
			var to18 = Path.Combine(root, "appdata 18", Brand.Name);
			Directory.CreateDirectory(Path.Combine(from18, "Setups"));
			File.WriteAllText(Path.Combine(from18, "Setups", "C.json"), "{}");
			Directory.CreateDirectory(Path.Combine(to18 + " (being copied)", "Setups"));
			File.WriteAllText(Path.Combine(to18 + " (being copied)", ".renamed from.txt"), from18);
			File.WriteAllText(Path.Combine(to18 + " (being copied)", ".copied.txt"), "");
			File.WriteAllText(Path.Combine(to18 + " (being copied)", "Setups", "C.json"), "{}");
			Throws<InvalidOperationException>(() => DataFolder.MoveTo(from18, to18), "a cut-off copy holding a file its list does not name");
			Check(File.Exists(Path.Combine(to18 + " (being copied)", "Setups", "C.json")), "that file stays");
			// the save itself, after a move removed the old folder: refused, and the folder is not made again
			var saveData = Path.Combine(root, "beside 19", Brand.Name + " Data");
			var saveFile = Path.Combine(saveData, "Setups", "Saved.json");
			Directory.CreateDirectory(Path.GetDirectoryName(saveFile)!);
			Equal<string?>(null, ToolRunner.App.MainViewModel.WriteSetup(saveData, saveFile, "{ \"name\": \"Saved\" }", Path.Combine(saveData, "Setup backups")), "a save where the data is writes");
			Check(File.ReadAllText(saveFile).Contains("Saved", StringComparison.Ordinal), "and the file holds it");
			Directory.Delete(saveData, true);
			Check(ToolRunner.App.MainViewModel.WriteSetup(saveData, saveFile, "{ \"name\": \"Saved\" }", Path.Combine(saveData, "Setup backups"))?.Contains("no longer in", StringComparison.Ordinal) == true &&
				!Directory.Exists(saveData), "a save after the old folder is gone is refused and makes nothing again");
			// ... and one cut off after its copy took its place: the copy goes, another's file in the new place stays
			var from14 = Path.Combine(root, "beside 14", Brand.Name + " Data");
			var to14 = Path.Combine(root, "appdata 14", Brand.Name);
			Directory.CreateDirectory(Path.Combine(from14, "Setups"));
			File.WriteAllText(Path.Combine(from14, "Setups", "S.json"), "{}");
			Directory.CreateDirectory(Path.Combine(to14, "Setups"));
			File.WriteAllText(Path.Combine(to14, ".renamed from.txt"), from14);
			File.WriteAllText(Path.Combine(to14, "Setups", "S.json"), "{}");
			File.WriteAllText(Path.Combine(to14, ".copied.txt"), "Setups\\S.json\n");
			File.WriteAllText(Path.Combine(to14, "theirs.txt"), "x");
			Throws<InvalidOperationException>(() => DataFolder.MoveTo(from14, to14), "a published copy that also holds another's file");
			Check(File.Exists(Path.Combine(to14, "theirs.txt")) && !File.Exists(Path.Combine(to14, "Setups", "S.json")) && File.Exists(Path.Combine(from14, "Setups", "S.json")),
				"its own copy is gone, the other file stays, the data is where it was");
			// the same copy, its mark held by another program at the start: the folder the move started from still holds the data
			var appHeld = Path.Combine(root, "appdata held");
			var fromHeld = Path.Combine(root, "beside held", Brand.Name + " Data");
			var toHeld = Path.Combine(appHeld, Brand.Name);
			Directory.CreateDirectory(Path.Combine(fromHeld, "Setups"));
			File.WriteAllText(Path.Combine(fromHeld, "Setups", "S.json"), "{}");
			Directory.CreateDirectory(Path.Combine(toHeld, "Setups"));
			File.WriteAllText(Path.Combine(toHeld, "Setups", "S.json"), "{}");
			File.WriteAllText(Path.Combine(toHeld, ".renamed from.txt"), fromHeld);
			using (new FileStream(Path.Combine(toHeld, ".renamed from.txt"), FileMode.Open, FileAccess.Read, FileShare.None)) {
				Equal(toHeld, DataFolder.Adopt(appHeld, ""), "with no list of a move, the one there is the data (an old name's rename)");
				// ... one that still carries the move's list may be a copy that never counted, and nothing says from where
				File.WriteAllText(Path.Combine(toHeld, ".copied.txt"), "Setups\\S.json\n");
				Equal("TR-222", RunnerErrors.Find(Thrown<DataHeldException>(() => DataFolder.Adopt(appHeld, ""), "a copy whose mark cannot be read").Message)?.Code, "it is not used on a guess");
				File.Delete(Path.Combine(toHeld, ".copied.txt"));
			}
			Equal(fromHeld, DataFolder.Adopt(appHeld, ""), "read, the mark says the same");
			// the folder the data moved out of, its mark held: a move all the same - it is not used again, and nothing is saved in it
			File.WriteAllText(Path.Combine(fromHeld, ".moved to.txt"), toHeld);
			using (new FileStream(Path.Combine(fromHeld, ".moved to.txt"), FileMode.Open, FileAccess.Read, FileShare.None)) {
				Equal("TR-222", RunnerErrors.Find(Thrown<DataHeldException>(() => DataFolder.MovedTo(fromHeld), "a move mark that cannot be read").Message)?.Code, "never taken for no mark");
				Thrown<DataHeldException>(() => DataFolder.Adopt(appHeld, ""), "nor by a start that finds the copy");
				Check(DataFolder.WhyNotWritable(fromHeld)?.Contains("has moved out of", StringComparison.Ordinal) == true, "and a save there is refused");
			}
			File.Delete(Path.Combine(fromHeld, ".moved to.txt"));
			// a "(being copied)" folder that holds someone else's files is not this move's: the move waits for it, the files stay
			var from11 = Path.Combine(root, "beside 11", Brand.Name + " Data");
			var to11 = Path.Combine(root, "appdata 11", Brand.Name);
			Directory.CreateDirectory(Path.Combine(from11, "Setups"));
			Directory.CreateDirectory(to11 + " (being copied)");
			File.WriteAllText(Path.Combine(to11 + " (being copied)", "theirs.txt"), "x");
			Throws<InvalidOperationException>(() => DataFolder.MoveTo(from11, to11), "a staging folder holding another's file is refused");
			Check(File.Exists(Path.Combine(to11 + " (being copied)", "theirs.txt")), "and that file stays");
			// the old folder that cannot be marked after the copy took its place: the copy goes again, but only what the move put
			// there - a file another program put in the new place meanwhile stays
			var from12 = Path.Combine(root, "beside 12", Brand.Name + " Data");
			var to12 = Path.Combine(root, "appdata 12", Brand.Name);
			Directory.CreateDirectory(Path.Combine(from12, "Setups"));
			File.WriteAllText(Path.Combine(from12, "Setups", "S.json"), "{}");
			DataFolder.AfterPublish = a_to => {
				File.WriteAllText(Path.Combine(a_to, "theirs.txt"), "x");
				// (the old folder's mark cannot be written: a folder stands where it would go)
				Directory.CreateDirectory(Path.Combine(from12, DataFolder.MovedMark));
			};
			try {
				Throws<IOException>(() => DataFolder.MoveTo(from12, to12), "a move whose old folder cannot be marked");
			} finally {
				DataFolder.AfterPublish = null;
			}
			Check(File.Exists(Path.Combine(to12, "theirs.txt")) && !File.Exists(Path.Combine(to12, "Setups", "S.json")) && !Directory.Exists(Path.Combine(to12, "Setups")),
				"takes back only its own copy: another's file in the new place stays");
			Check(File.Exists(Path.Combine(from12, "Setups", "S.json")), "and the data is still where it was");
			Directory.Delete(Path.Combine(from12, DataFolder.MovedMark));
			// a folder inside the data that is a link to another folder stops the move: it would be copied as what it leads to
			var from10 = Path.Combine(root, "beside 10", Brand.Name + " Data");
			var elsewhere10 = Path.Combine(root, "backups elsewhere");
			Directory.CreateDirectory(from10);
			Directory.CreateDirectory(elsewhere10);
			Junction(Path.Combine(from10, "Backups"), elsewhere10);
			Check(Directory.Exists(Path.Combine(from10, "Backups")), "the test's junction inside the data was made");
			Check(Thrown<InvalidOperationException>(() => DataFolder.MoveTo(from10, Path.Combine(root, "appdata 10", Brand.Name)), "a link inside the data").Message.Contains("is a link to another folder", StringComparison.Ordinal),
				"a link inside the data stops the move, named");
			Directory.Delete(Path.Combine(from10, "Backups"));
			// one writer of the data at a time, across copies of the program: a second hold waits for the first, then goes on
			Task second;
			using (DataFolder.HoldWrites()) {
				second = Task.Run(() => {
					using var h = DataFolder.HoldWrites();
				});
				Check(!second.Wait(300), "a second writer waits while the first holds the data");
			}
			Check(second.Wait(TimeSpan.FromMinutes(5)), "and goes on once the first lets go");
			// a save that waited for a move finds where the data stands once it may write: a move that removed the old folder whole
			// (its mark with it) leaves nothing to write into, and the save is refused rather than making the old folder again
			var waitedData = Path.Combine(root, "beside 16", Brand.Name + " Data");
			Directory.CreateDirectory(Path.Combine(waitedData, "Setups"));
			Equal<string?>(null, DataFolder.WhyNotWritable(waitedData), "the data where it is may be written");
			Task<string?> waitingSave;
			using (DataFolder.HoldWrites()) {
				waitingSave = Task.Run(() => {
					using var h = DataFolder.HoldWrites();
					return DataFolder.WhyNotWritable(waitedData);
				});
				Check(!waitingSave.Wait(300), "the save waits for the move");
				Directory.Delete(waitedData, true);
			}
			Check(waitingSave.Wait(TimeSpan.FromMinutes(5)) && waitingSave.Result?.Contains("no longer in", StringComparison.Ordinal) == true && !Directory.Exists(waitedData),
				"and, the old folder gone, is refused without making it again: " + waitingSave.Result);
			Directory.CreateDirectory(waitedData);
			File.WriteAllText(Path.Combine(waitedData, DataFolder.MovedMark), to);
			Check(DataFolder.WhyNotWritable(waitedData)?.Contains("has moved to", StringComparison.Ordinal) == true, "a folder that still holds the move mark is refused too, naming where the data went");
			// a setup written by hand (a comment, a comma after its last value, a path with forward slashes) is repointed too
			var from5 = Path.Combine(root, "beside 5", Brand.Name + " Data");
			var to5 = Path.Combine(root, "appdata 5", Brand.Name);
			Directory.CreateDirectory(Path.Combine(from5, "Setups"));
			File.WriteAllText(Path.Combine(from5, "Setups", "Hand.json"), "{\n  // written by hand\n  \"backups\": \"" + from5.Replace('\\', '/') + "/Backups\",\n}");
			Check(DataFolder.MoveTo(from5, to5) == null, "a setup written by hand moves");
			var hand = JsonNode.Parse(File.ReadAllText(Path.Combine(to5, "Setups", "Hand.json")), documentOptions: new System.Text.Json.JsonDocumentOptions { CommentHandling = System.Text.Json.JsonCommentHandling.Skip, AllowTrailingCommas = true })!;
			Check(Files.SamePath(hand["backups"]!.GetValue<string>(), Path.Combine(to5, "Backups")), "and its path into the data, written with forward slashes, follows it: " + hand["backups"]);
			// a file that does not read as JSON but names the old folder stops the move: it would go on naming it after
			var from6 = Path.Combine(root, "beside 6", Brand.Name + " Data");
			var to6 = Path.Combine(root, "appdata 6", Brand.Name);
			Directory.CreateDirectory(Path.Combine(from6, "Setups"));
			File.WriteAllText(Path.Combine(from6, "Setups", "Broken.json"), "{ \"backups\": \"" + from6.Replace("\\", "\\\\", StringComparison.Ordinal) + "\\\\Backups\", ");
			Throws<IOException>(() => DataFolder.MoveTo(from6, to6), "a file naming the data folder that cannot be repointed stops the move");
			Check(File.Exists(Path.Combine(from6, "Setups", "Broken.json")) && !Directory.Exists(to6), "and the data stays where it was, nothing of the copy left");
			// a link that leads into the data folder is that folder, whatever its own path says
			var link = Path.Combine(root, "link into the data");
			Directory.CreateDirectory(Path.Combine(from5 + " again", "inside"));
			Junction(link, Path.Combine(from5 + " again", "inside"));
			// (both paths taken literally: a "%" that a command processor would read as a variable is only a letter here)
			var percent = Path.Combine(root, "100%PATH% here");
			Directory.CreateDirectory(Path.Combine(percent, "target"));
			Junction(Path.Combine(percent, "link"), Path.Combine(percent, "target"));
			Check(Files.FinalPath(Path.Combine(percent, "link")) is { } leads && Files.SamePath(leads, Path.Combine(percent, "target")), "a junction in a folder whose name holds %...% leads where it was made to");
			Files.DeleteDir(Path.Combine(percent, "link"));
			Check(Directory.Exists(link), "the test's junction was made");
			Throws<InvalidOperationException>(() => DataFolder.MoveTo(from5 + " again", link), "a link is refused as the new place");
			Throws<InvalidOperationException>(() => DataFolder.MoveTo(from5 + " again", Path.Combine(link, "deeper")), "a folder reached through a link into the data is refused");
			Files.DeleteDir(link);
			// a SUBST drive letter that stands for a folder inside the data is that folder too
			var letter = Enumerable.Range('G', 19).Select(c => (char)c).FirstOrDefault(c => !Directory.Exists(c + @":\"));
			Check(letter != default, "a free drive letter for the test");
			bool Subst(string a_args)
			{
				if (OnWine()) {
					// (a drive letter there is a link to a folder, beside the prefix's own C:)
					Wine.Sh(a_args.EndsWith("/d", StringComparison.Ordinal) ? $"rm -- \"$(dirname \"$1\")/{char.ToLowerInvariant(letter)}:\"" : $"ln -s -- \"$2\" \"$(dirname \"$1\")/{char.ToLowerInvariant(letter)}:\"",
						@"C:\", Path.Combine(from5 + " again", "inside"));
					return true;
				}
				using var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("subst.exe", a_args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true })!;
				p.WaitForExit();
				return p.ExitCode == 0;
			}
			// (taken back only when this run made it: a letter another run took meanwhile stays that run's)
			Check(Subst($"{letter}: \"{Path.Combine(from5 + " again", "inside")}\""), "the test's drive letter was made");
			try {
				// (Wine looks which letters there are once in a while)
				for (var i = 0; i < 100 && OnWine() && !Directory.Exists(letter + @":\"); ++i) {
					Thread.Sleep(100);
				}
				Check(Directory.Exists(letter + @":\"), "the test's drive letter stands");
				Throws<InvalidOperationException>(() => DataFolder.MoveTo(from5 + " again", $@"{letter}:\deeper"), "a folder on a drive letter that stands for one inside the data is refused");
			} finally {
				Subst($"{letter}: /d");
			}
			// data reached by a network path - which may be this very PC's own folder (\\localhost\C$\...) - is never moved: how it
			// stands to the new place cannot be told (where Windows will not open that path, it is refused all the same)
			var local = Path.GetFullPath(from5 + " again");
			var viaNetwork = @"\\localhost\" + local[0] + "$" + local[2..];
			Throws<InvalidOperationException>(() => DataFolder.MoveTo(viaNetwork, Path.Combine(local, "inside", "deeper")), "data reached by a network path is not moved");
			Check(Directory.Exists(Path.Combine(local, "inside")) && !Directory.Exists(Path.Combine(local, "inside", "deeper")), "and nothing was copied");
			// Windows' own names, as GetFinalPathNameByHandle gives them, read as plain paths: a share's is a network path, which the
			// move refuses (no share opens for a test here - this PC's only shares are Windows' admin ones, refused without rights)
			Equal(@"\\server\share\Tool Runner Data", Files.PlainFinalName(@"\\?\UNC\server\share\Tool Runner Data"), "a share's final name is its network path");
			Equal(@"C:\Users\x\Tool Runner", Files.PlainFinalName(@"\\?\C:\Users\x\Tool Runner"), "a local folder's final name is its plain path");
			Equal(@"D:\plain", Files.PlainFinalName(@"D:\plain"), "a name without the prefix stays as it is");
			// the same with Windows answering for the share (no share of this PC opens for certain): the refusal is the network one
			var realName = DataFolder.FinalPathOf;
			var elsewhere = Path.Combine(root, "appdata net", Brand.Name);
			try {
				DataFolder.FinalPathOf = a_dir => Files.SamePath(a_dir, local) ? @"\\localhost\share\Tool Runner Data" : realName(a_dir);
				var fromNet = Thrown<InvalidOperationException>(() => DataFolder.MoveTo(local, elsewhere), "data whose folder Windows names on the network");
				Check(fromNet.Message.Contains("the data is in a network folder", StringComparison.Ordinal), "is refused for that: " + fromNet.Message);
				DataFolder.FinalPathOf = a_dir => Files.SamePath(a_dir, Path.GetDirectoryName(Path.GetDirectoryName(elsewhere)!)!) ? @"\\server\share" : realName(a_dir);
				var toNet = Thrown<InvalidOperationException>(() => DataFolder.MoveTo(local, elsewhere), "a new place Windows names on the network");
				Check(toNet.Message.Contains("is a network folder", StringComparison.Ordinal), "is refused for that: " + toNet.Message);
			} finally {
				DataFolder.FinalPathOf = realName;
			}
			Check(Directory.Exists(local) && !Directory.Exists(elsewhere), "and nothing was copied either way");
		} finally {
			if (Directory.Exists(root)) {
				Directory.Delete(root, true);
			}
		}
	}

	// the rename: the takeover's own check for an old copy, as the program runs it (no stand-in): a running program file under
	// the old name keeps the old folder where it is; once it ends, the folder is taken over
	static void T_DataFolderWaitsForARunningOldCopy()
	{
		var parent = Path.Combine(Path.GetTempPath(), "Tool Runner test old copy " + Guid.NewGuid().ToString("N"));
		var fake = Path.Combine(parent, "bin", Brand.OldNames[0] + ".exe");
		Directory.CreateDirectory(Path.Combine(parent, Brand.OldNames[0] + " Data", "Setups"));
		Directory.CreateDirectory(Path.GetDirectoryName(fake)!);
		File.Copy(Path.Combine(Environment.SystemDirectory, "PING.EXE"), fake);
		using var p = Process.Start(new ProcessStartInfo(fake, "-n 30 127.0.0.1") { UseShellExecute = false, CreateNoWindow = true })!;
		try {
			Equal(Path.Combine(parent, Brand.OldNames[0] + " Data"), DataFolder.Adopt(parent, " Data"), "an old copy runs: its folder is used");
			Check(!Directory.Exists(Path.Combine(parent, Brand.Name + " Data")), "nothing moved");
			p.Kill();
			p.WaitForExit();
			// the check looks at the whole PC: another old-name program may run for a moment (a second test run beside this one)
			// - waited for up to 10 s
			var now = Path.Combine(parent, Brand.Name + " Data");
			var got = DataFolder.Adopt(parent, " Data");
			for (var i = 0; i < 20 && got != now; i++) {
				Thread.Sleep(500);
				got = DataFolder.Adopt(parent, " Data");
			}
			Equal(now, got, "it ended: the folder is taken over");
		} finally {
			if (!p.HasExited) {
				p.Kill();
			}
			p.WaitForExit();
			Directory.Delete(parent, true);
		}
	}

	// the rename: an old data folder is taken over and every path inside it repointed - escaping, letters outside English and
	// an apostrophe in the path never matter, a sibling folder sharing the name is left, a cut-off repoint is finished
	static void T_DataFolderTakenOverUnderTheNewName()
	{
		var parent = Path.Combine(Path.GetTempPath(), "Tool Runner test adopt " + Guid.NewGuid().ToString("N"), "Bob's José");
		try {
			string Old(string a_rest = "") => Path.Combine(parent, Brand.OldNames[0] + " Data") + a_rest;
			string New(string a_rest = "") => Path.Combine(parent, Brand.Name + " Data") + a_rest;
			void Write(string a_file, string a_json)
			{
				Directory.CreateDirectory(Path.GetDirectoryName(a_file)!);
				File.WriteAllText(a_file, a_json);
			}
			var sibling = Path.Combine(parent, Brand.OldNames[0] + " Data2", "x");
			var relaxed = new System.Text.Json.JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
			Write(Old(@"\Setups\A.json"), new JsonObject { ["backups"] = Old(@"\Backups"), ["scratch"] = Old(), ["other"] = sibling,
				["list"] = new JsonArray(Old(@"\Runs\1")) }.ToJsonString(relaxed));
			Write(Old(@"\Runs\1\journal.json"), new JsonObject { ["folder"] = Old(@"\Runs\1") }.ToJsonString());
			Equal(Old(), DataFolder.Adopt(parent, " Data", () => true), "an old copy running: the old folder is used, nothing moved");
			Check(Directory.Exists(Old()) && !Directory.Exists(New()), "left where it was");
			Directory.CreateDirectory(New());
			Equal(New(), DataFolder.Adopt(parent, " Data", () => false), "an empty new folder does not hide the old one");
			Check(!Directory.Exists(Old()), "the old folder moved");
			var a = JsonNode.Parse(File.ReadAllText(New(@"\Setups\A.json")))!;
			Equal(New(@"\Backups"), a["backups"]!.ToString(), "a path inside (written with literal letters)");
			Equal(New(), a["scratch"]!.ToString(), "the folder itself");
			Equal(sibling, a["other"]!.ToString(), "a sibling folder sharing the name is left");
			Equal(New(@"\Runs\1"), a["list"]![0]!.ToString(), "a path in a list");
			Equal(New(@"\Runs\1"), JsonNode.Parse(File.ReadAllText(New(@"\Runs\1\journal.json")))!["folder"]!.ToString(), "a path written escaped");
			Check(!File.Exists(New(@"\.renamed from.txt")), "the repoint finished, its mark gone");
			// a repoint cut off half way: the mark makes the next start finish it
			Write(New(@"\Setups\B.json"), new JsonObject { ["backups"] = Old(@"\Backups") }.ToJsonString());
			File.WriteAllText(New(@"\.renamed from.txt"), Old());
			Equal(New(), DataFolder.Adopt(parent, " Data", () => false), "the new folder in use");
			Equal(New(@"\Backups"), JsonNode.Parse(File.ReadAllText(New(@"\Setups\B.json")))!["backups"]!.ToString(), "the cut-off repoint finished");
			// a new folder in use is never replaced by an old one that turns up beside it
			Write(Old(@"\Setups\C.json"), "{}");
			Equal(New(), DataFolder.Adopt(parent, " Data", () => false), "a new folder with files is kept");
			Check(File.Exists(Old(@"\Setups\C.json")), "the old one left alone");
		} finally {
			Directory.Delete(Path.GetDirectoryName(parent)!, true);
		}
	}

	// the rename: the run lock is held under the old name too, so an old copy of the program never runs beside this one
	static void T_RunLockCoversTheOldName()
	{
		// (the second: the one every session of this user sees - a run over SSH, or by the Task Scheduler)
		foreach (var oldLock in new[] { "Local\\" + Brand.OldNames[0] + " run" + Runner.LockScope, Runner.EverySession }) {
			LockIsKept(oldLock);
		}
		Check(Runner.EverySession.StartsWith("Global\\", StringComparison.Ordinal), "seen in every session");
	}

	static void LockIsKept(string oldLock)
	{
		using (var hold = Runner.HoldIfFree()) {
			Check(hold != null, "free: taken");
			var open = Mutex.TryOpenExisting(oldLock, out var m);
			m?.Dispose();
			Check(open, "the old name's lock is held too");
		}
		using var taken = new ManualResetEventSlim();
		using var done = new ManualResetEventSlim();
		var t = new Thread(() => {
			using var m = new Mutex(true, oldLock);
			taken.Set();
			done.Wait();
			m.ReleaseMutex();
		});
		t.Start();
		taken.Wait();
		try {
			using var hold = Runner.HoldIfFree();
			Check(hold == null, "an old copy holding its lock: no run");
			Check(Runner.HoldIfFree() is null, "still none");
		} finally {
			done.Set();
			t.Join();
		}
		using var after = Runner.HoldIfFree();
		Check(after != null, "free again once the old copy let go");
	}

	// the mods a LOD step builds from are found off their plugins' record groups, each with
	// its own page; the setup's own outputs (made from them) are left out
	static void T_LodGuideFindsTheModsItBuildsFrom()
	{
		using var f = new FakeMo2();
		static void WithGroups(string a_path, params string[] a_groups)
		{
			FakeMo2.Plugin(a_path, false);
			using var fs = new FileStream(a_path, FileMode.Append);
			foreach (var g in a_groups) {
				var h = new byte[24 + 8];
				Encoding.ASCII.GetBytes("GRUP").CopyTo(h, 0);
				BitConverter.GetBytes((uint)h.Length).CopyTo(h, 4);
				Encoding.ASCII.GetBytes(g).CopyTo(h, 8);
				fs.Write(h);
			}
		}
		// a top-level group holding one record (a_nested: inside one more group, as a worldspace's cells are)
		static void WithRecord(string a_path, string a_group, string a_record, uint a_flags, bool a_nested)
		{
			FakeMo2.Plugin(a_path, false);
			var rec = new byte[24 + 4];
			Encoding.ASCII.GetBytes(a_record).CopyTo(rec, 0);
			BitConverter.GetBytes(4u).CopyTo(rec, 4);
			BitConverter.GetBytes(a_flags).CopyTo(rec, 8);
			var inner = rec;
			if (a_nested) {
				inner = new byte[24 + rec.Length];
				Encoding.ASCII.GetBytes("GRUP").CopyTo(inner, 0);
				BitConverter.GetBytes((uint)inner.Length).CopyTo(inner, 4);
				Encoding.ASCII.GetBytes("CELL").CopyTo(inner, 8);
				rec.CopyTo(inner, 24);
			}
			var top = new byte[24 + inner.Length];
			Encoding.ASCII.GetBytes("GRUP").CopyTo(top, 0);
			BitConverter.GetBytes((uint)top.Length).CopyTo(top, 4);
			Encoding.ASCII.GetBytes(a_group).CopyTo(top, 8);
			inner.CopyTo(top, 24);
			using var fs = new FileStream(a_path, FileMode.Append);
			fs.Write(top);
		}
		f.Mod("Grass Mod");
		WithGroups(Path.Combine(f.Mods, "Grass Mod", "Grass.esp"), "WEAP", "GRAS");
		File.WriteAllText(Path.Combine(f.Mods, "Grass Mod", "meta.ini"), "[General]\r\ngameName=SkyrimSE\r\nmodid=12345\r\n");
		f.Mod("Tree Mod");
		WithGroups(Path.Combine(f.Mods, "Tree Mod", "Trees.esp"), "TREE");
		WithGroups(Path.Combine(f.Mods, "Output A", "OutA.esp"), "GRAS");
		f.Mod("Static Trees");
		WithRecord(Path.Combine(f.Mods, "Static Trees", "StaticTrees.esp"), "STAT", "STAT", 0x40, false);
		f.Mod("Plain Statics");
		WithRecord(Path.Combine(f.Mods, "Plain Statics", "PlainStatics.esp"), "STAT", "STAT", 0, false);
		f.Mod("Land Mod");
		WithRecord(Path.Combine(f.Mods, "Land Mod", "Land.esp"), "WRLD", "LAND", 0, true);
		f.Mod("Unticked Plugin");
		WithGroups(Path.Combine(f.Mods, "Unticked Plugin", "Off.esp"), "GRAS");
		var ml = Path.Combine(f.ProfileDir, "modlist.txt");
		File.WriteAllText(ml, File.ReadAllText(ml).Replace("+Needs B", "+Grass Mod\r\n+Tree Mod\r\n+Static Trees\r\n+Plain Statics\r\n+Land Mod\r\n+Unticked Plugin\r\n+Needs B", StringComparison.Ordinal));
		// only plugins switched on count (Off.esp is installed but not ticked in plugins.txt)
		File.AppendAllText(Path.Combine(f.ProfileDir, "plugins.txt"), "*Grass.esp\r\n*Trees.esp\r\n*StaticTrees.esp\r\n*PlainStatics.esp\r\n*Land.esp\r\nOff.esp\r\n");
		Equal(new HashSet<string> { "WEAP", "GRAS" }.SetEquals(Plugins.TopGroups(Path.Combine(f.Mods, "Grass Mod", "Grass.esp"))), true, "its record groups read off their headers");
		f.WriteSetup(("grass", new JsonObject { ["output_mod"] = "Output A" }));
		var setup = Setup.Load(f.SetupFile);
		var mo2 = Mo2Instance.Load(f.Exe, f.Instance);
		var grass = LodGuide.Find(setup, mo2, "grass");
		Equal("Grass Mod", grass.Single().Mod, "the grass mod, not the setup's own output: " + string.Join(", ", grass.Select(h => h.Mod)));
		Equal("https://www.nexusmods.com/skyrimspecialedition/mods/12345", grass.Single().Page, "its own page");
		var dyn = LodGuide.Find(setup, mo2, "dyndolod");
		Check(dyn.Any(h => h.Mod == "Tree Mod" && h.Page == null) && dyn.Any(h => h.Mod == "Grass Mod"), "DynDOLOD: grass and trees, a mod with no page said so");
		Check(dyn.Any(h => h.Mod == "Static Trees") && dyn.All(h => h.Mod != "Plain Statics"), "a static flagged Has Tree LOD counts as a tree, a plain static does not");
		Check(grass.All(h => h.Mod != "Unticked Plugin"), "a plugin not switched on is not counted");
		Equal("Land Mod", LodGuide.Find(setup, mo2, "xlodgen").Single().Mod, "xLODGen: a landscape record inside a worldspace");
		Equal(0, LodGuide.Find(setup, mo2, "landscapefixer").Count, "not a LOD step");
	}

	// TexGen / DynDOLOD keep their window's values in no file, but write them into their debug log: learned from there, and a
	// later run that used other values is named in the run's notes
	static void T_ToolWindowValuesReadOffItsLog()
	{
		using var f = new FakeMo2();
		var exe = Path.Combine(f.Root, "Tools", "DynDOLOD", "TexGenx64.exe");
		Directory.CreateDirectory(Path.Combine(Path.GetDirectoryName(exe)!, "Logs"));
		File.WriteAllText(exe, "");
		var log = Path.Combine(Path.GetDirectoryName(exe)!, "Logs", "TexGen_SSE_Debug_log.txt");
		File.WriteAllText(log, "[00:01] [81BC] [ListVars] <Debug: GrassHDBillboardsAmbient: 80>\r\n[00:01] [81BC] [Other] <Debug: x: y>\r\n" +
			"[00:15] [81BC] [ListVars] <Debug: GrassHDBillboardsAmbient: 100>\r\n[00:15] [81BC] [ListVars] <Debug: GrassHDBillboards: True>\r\n");
		var vars = ToolSettings.ReadVars(log);
		Equal("100", vars["GrassHDBillboardsAmbient"], "the last run's value wins");
		Equal(2, vars.Count, "only ListVars lines");
		Equal(log, ToolSettings.VarsLog(exe, "texgen"), "its debug log is found beside the tool");
		Equal(null, ToolSettings.VarsLog(exe, "landscapefixer"), "a tool without one has none");
		StepRegistry.Replace(new FakeStep("texgen", (ctx, s) => {
			Thread.Sleep(50);
			File.WriteAllText(log, "[00:01] [81BC] [ListVars] <Debug: GrassHDBillboardsAmbient: 60>\r\n[00:01] [81BC] [ListVars] <Debug: GrassHDBillboards: True>\r\n");
		}));
		f.WriteSetup(("texgen", new JsonObject { ["exe"] = exe }));
		var setup = Setup.Load(f.SetupFile);
		ToolSettings.Keep(setup, "texgen", "TexGen", [], vars);
		var r = Runner.Run(new RunRequest(f.SetupFile, f.Data));
		Equal(RunState.Finished, r.State, "a different value never fails the run: " + r.Verdict);
		var j = Journal.All(Runner.RunsDir(f.Data)).First();
		Check(j.Notes.Any(n => n.Contains("GrassHDBillboardsAmbient 60 (learned 100)", StringComparison.Ordinal)), "the difference is named: " + string.Join(" | ", j.Notes));
		Check(j.Notes.All(n => !n.Contains("GrassHDBillboards True", StringComparison.Ordinal)), "an equal value is not");
	}

	// the window looks every second: a run record is read again only when its file changed, a removed run drops out, a broken
	// record is skipped (not the whole list)
	static void T_RunRecordsAreReadAgainOnlyWhenChanged()
	{
		using var f = new FakeMo2();
		var runs = Path.Combine(f.Root, "Runs");
		Journal Make(string a_id, RunState a_state)
		{
			var j = new Journal { Id = a_id, Folder = Path.Combine(runs, a_id), State = a_state, Verdict = a_id };
			Directory.CreateDirectory(j.Folder);
			j.Save();
			return j;
		}
		Make("2026-10-01 10-00-00", RunState.Finished);
		var second = Make("2026-10-02 10-00-00", RunState.Failed);
		var cache = new JournalCache(runs);
		var a = cache.Read();
		Equal(2, a.Count, "both runs");
		Equal("2026-10-02 10-00-00", a[0].Id, "newest first");
		var b = cache.Read();
		Check(ReferenceEquals(a[0], b[0]) && ReferenceEquals(a[1], b[1]), "an unchanged record is not read again");
		second.Verdict = "changed and longer";
		second.Save();
		var c = cache.Read();
		Equal("changed and longer", c[0].Verdict, "a changed record is read again");
		Check(ReferenceEquals(a[1], c[1]), "the other one still not");
		File.WriteAllText(Path.Combine(Make("2026-10-03 10-00-00", RunState.Running).Folder, "journal.json"), "{ broken");
		Equal(2, cache.Read().Count, "a broken record is skipped, the rest kept");
		Directory.Delete(second.Folder, true);
		var d = cache.Read();
		Equal(1, d.Count, "a removed run drops out");
		Equal("2026-10-01 10-00-00", d[0].Id, "the one left");
	}
}
