// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
using System.Diagnostics;
using ToolRunner.Steps;

namespace ToolRunner;

// Echo: every line of the run's detailed log as it is written (the command line shows a run while it goes)
public sealed record RunRequest(string SetupFile, string DataDir, string? Only = null, string? From = null, string? Until = null, Action<string>? Echo = null);

public sealed record RunOutcome(RunState State, string Verdict, string? Folder);

// One run, start to end: refuse what is not safe, keep the run record on disk, switch the outputs off, run each step inside
// its own put-back, put back a step that did not finish, and leave the profile as it was with this run's outputs on.
public static class Runner
{
	public const string MutexName = "Local\\" + Brand.Name + " run";

	// the run lock under every name the program had: a copy of the old version never runs beside this one
	// (and one for every session of this Windows user: a "Local" name is seen in one alone, so a run started over SSH or by the
	// Task Scheduler and one started in the window would each find the lock free. Another user's runs work in their own Mod
	// Organizer)
	static IEnumerable<string> MutexNames => Brand.AllNames.Select(n => "Local\\" + n + " run" + LockScope).Append(EverySession);

	public static string EverySession => $"Global\\{Brand.Name} run {Files.UserNumber}{LockScope}";

	// the offline tests take a lock of their own, so a real run on the same PC never meets them (and they never block it)
	public static string LockScope { get; set; } = "";

	public static string RunsDir(string a_dataDir) => Path.Combine(a_dataDir, "Runs");

	// an earlier run that was cut off and still waits for its put-back (null: none does)
	public static string? NotPutBack(string a_dataDir) => Journal.Interrupted(RunsDir(a_dataDir)) is { } open
		? $"the run of {open.Started.ToString("MMM d HH:mm", InvariantCulture)} ({open.SetupName}) did not finish - put the profile back first" : null;

	// A step as the command line or an AI assistant names it: by its key ("texgen"), or by the name the window shows ("Clean save")
	static string? KeyOf(Setup a_setup, string? a_named) => a_named == null || a_setup.Steps.Any(s => s.Key == a_named) ? a_named :
		a_setup.Steps.Select(s => s.Key).FirstOrDefault(k => k.Equals(a_named, StringComparison.OrdinalIgnoreCase)) ??
		a_setup.Steps.Select(s => s.Key).FirstOrDefault(k => StepCatalog.Name(k).Equals(a_named, StringComparison.OrdinalIgnoreCase)) ?? a_named;

	// the steps a request runs, in the setup's order
	public static List<Setup.StepEntry> Plan(Setup a_setup, string? a_only, string? a_from, string? a_until)
	{
		if (a_setup.Twice is { } twice) {
			throw new ArgumentException(twice);
		}
		(a_only, a_from, a_until) = (KeyOf(a_setup, a_only), KeyOf(a_setup, a_from), KeyOf(a_setup, a_until));
		var order = a_setup.EnabledSteps;
		foreach (var k in new[] { a_only, a_from, a_until }.OfType<string>()) {
			if (order.Any(s => s.Key == k)) {
				continue;
			}
			if (a_setup.LeftOutForNewGame(k) && a_setup.Steps.Any(s => s.Key == k && s.On)) {
				throw new ArgumentException($"{StepCatalog.Name(k)} is left out: this setup is set to a new game (untick \"New game\" to run it)");
			}
			if (a_setup.Steps.Any(s => s.Key == k && s.Hidden)) {
				throw new ArgumentException($"{StepCatalog.Name(k)} is hidden in this setup, so it does not run (show it again in the step list to run it)");
			}
			if (a_setup.KeptSteps.Any(s => s.Key == k)) {
				throw new ArgumentException($"{StepCatalog.Name(k)} is set to use its old output in this setup, so it does not run (press \"Build it again\" for it to run it)");
			}
			throw new ArgumentException($"\"{k}\" is not a step of this setup - its steps: {string.Join(", ", order.Select(s => s.Key))}");
		}
		if (a_only != null) {
			return order.Where(s => s.Key == a_only).ToList();
		}
		var i = a_from == null ? 0 : order.FindIndex(s => s.Key == a_from);
		var j = a_until == null ? order.Count - 1 : order.FindIndex(s => s.Key == a_until);
		if (i > j) {
			throw new ArgumentException("the first step comes after the last one");
		}
		return order.Skip(i).Take(j - i + 1).ToList();
	}

	// the PC's clock (the offline tests set one of their own back)
	public static Func<DateTime> Clock { get; set; } = () => DateTime.Now;

	public static RunOutcome Run(RunRequest a_req, Func<Journal, IGuide>? a_guide = null)
	{
		using var hold = HoldSoon(a_req.DataDir);
		return hold == null ? new RunOutcome(RunState.Failed, "another run is going - wait for it, or stop it in the window", null) : RunLocked(a_req, a_guide);
	}

	// the run lock, for a run, a put-back, or a moment's work that must not overlap one (a look at what MO2 changed); null while
	// another holds it. Released by the thread that took it.
	public static IDisposable? HoldIfFree()
	{
		var held = new List<Mutex>();
		try {
			foreach (var name in MutexNames) {
				var m = new Mutex(false, name, out _);
				bool got;
				try {
					got = m.WaitOne(0);
				} catch (AbandonedMutexException) {
					got = true;
				}
				if (!got) {
					m.Dispose();
					new Held(held).Dispose();
					return null;
				}
				held.Add(m);
			}
		} catch (UnauthorizedAccessException) {
			// a lock made by a copy started as administrator cannot be opened from here: that copy holds it, and the lock is not
			// free - said as for any run that is going, never an error out of every caller
			new Held(held).Dispose();
			return null;
		} catch {
			// a lock that would not open (access, a bad name) never leaves the ones already taken held
			new Held(held).Dispose();
			throw;
		}
		return new Held(held);
	}

	// how long a run that has ended is waited for at its last chores
	public static TimeSpan LastChores { get; set; } = TimeSpan.FromMinutes(1);

	// The run lock for what the player asks for right after a run. One that was stopped or failed is on record as ended while it still
	// holds the lock: the setup's commands after the run, a look at what changed in Mod Organizer. No window shows a run then, so it is
	// waited for, never named as a run to stop. A run that does go is not waited for
	public static IDisposable? HoldSoon(string a_dataDir, CancellationToken a_ct = default)
	{
		for (var sw = AwakeClock.Begin();; Thread.Sleep(200)) {
			a_ct.ThrowIfCancellationRequested();
			if (HoldIfFree() is { } hold) {
				return hold;
			}
			if (sw.Elapsed >= LastChores || !JustEnded(a_dataDir)) {
				return null;
			}
		}
	}

	static bool JustEnded(string a_dataDir)
	{
		try {
			return Journal.All(RunsDir(a_dataDir)).FirstOrDefault() is { Ended: { } at } last && !(last.Live && last.OwnerAlive) &&
				Times.Between(at, DateTime.Now).Duration() < TimeSpan.FromMinutes(10);
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			return false;
		}
	}

	static string DataOf(Journal a_j) => Path.GetDirectoryName(Path.GetDirectoryName(Path.GetFullPath(a_j.Folder)))!;

	sealed class Held(List<Mutex> a_m) : IDisposable
	{
		public void Dispose()
		{
			for (var i = a_m.Count - 1; i >= 0; i--) {
				a_m[i].ReleaseMutex();
				a_m[i].Dispose();
			}
		}
	}

	static RunOutcome Refuse(string a_why) => new(RunState.Failed, "not started: " + a_why, null);

	// how a step's activity (and the run's own "doing") begins while the run waits for the player: the window shows what follows
	// in its band for that
	public const string WaitingPrefix = "WAITING FOR THE PLAYER: ";

	// a run folder's log opened; null with why (a_why) when the folder cannot be written - said in words by the caller, never a crash
	static RunLog? OpenLog(string a_folder, out string a_why)
	{
		a_why = "";
		try {
			return new RunLog(a_folder);
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			a_why = e.Message;
			return null;
		}
	}

	// Everything a start goes through before anything is touched, in the order a run meets it: the setup, an earlier run that did
	// not finish, the steps asked for, Mod Organizer, the check. A run and a dry run both go through this one place, so a dry
	// run says exactly what Start would. Refusals empty = it starts; every refusal carries the step it is about ("" = the run).
	public sealed class StartCheck
	{
		public Setup? Setup { get; set; }
		public Mo2Instance? Mo2 { get; set; }
		public List<Setup.StepEntry> Todo { get; set; } = [];
		// everything the check found, the stopping ones and the notes
		public List<Issue> Check { get; set; } = [];
		public List<(string Step, string Text)> Refusals { get; } = [];
		public bool Starts => Refusals.Count == 0;
		// the refusals as one line, as a refused start says them
		public string Why => string.Join("; ", Refusals.Select(r => r.Step == "" ? r.Text : $"{StepCatalog.Name(r.Step)}: {r.Text}"));

		public StartCheck No(string a_why, string a_step = "")
		{
			Refusals.Add((a_step, a_why));
			return this;
		}
	}

	// a_keep false = the dry run: a change the PG Lite rule makes is planned with, never written
	// a start's refusal of a setup that does not read (its file not there, held, or not a setup)
	public static string SetupUnread(Exception a_e) => "the setup does not read: " + a_e.Message;

	public static StartCheck CheckStart(RunRequest a_req, bool a_keep = true)
	{
		var c = new StartCheck();
		Setup setup;
		try {
			setup = c.Setup = Setup.Load(a_req.SetupFile);
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidDataException) {
			return c.No(SetupUnread(e));
		}
		var problems = setup.Problems();
		if (problems.Count > 0) {
			problems.ForEach(p => c.No(p));
			return c;
		}
		var runs = RunsDir(a_req.DataDir);
		// the newest run's record must read before "no run was interrupted" can be believed
		if (Journal.NewestUnreadable(runs) is { } dim) {
			return c.No(dim.Why is System.Text.Json.JsonException or InvalidDataException
				? $"the record of the last run ({Path.GetFileName(dim.Folder)}) is damaged, so it cannot be told whether that run finished - look at the profile in Mod Organizer, then move that run's folder out of {runs} to go on"
				: $"the record of the last run ({Path.GetFileName(dim.Folder)}) cannot be read right now ({dim.Why.Message}) - try again in a moment");
		}
		// any setup's interrupted run (two setups can share a profile, and the window refuses the same way)
		if (NotPutBack(a_req.DataDir) is { } open) {
			return c.No(open);
		}
		try {
			c.Todo = Plan(setup, a_req.Only, a_req.From, a_req.Until);
		} catch (ArgumentException e) {
			return c.No(e.Message);
		}
		Mo2Instance mo2;
		try {
			mo2 = c.Mo2 = Mo2Instance.Load(setup.Mo2Exe, setup.Mo2Instance).Making(setup);
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or InvalidDataException) {
			// (ArgumentException: a folder in Mod Organizer's settings file that is no path Windows takes)
			return c.No(e.Message);
		}
		string? pgNote = null;
		try {
			pgNote = setup.ApplyPgLiteRule(PgLiteTicked(new Profile(mo2, setup.Profile, () => false)));
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			// a profile that does not read is refused by the check below, in words
		}
		if (pgNote != null) {
			if (a_keep) {
				try {
					setup.Save();
				} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
					// the PGPatcher step's switch would hold for this run only and come back at the next: refused, in words
					return c.No("the setup could not be saved after PGLite switched the PGPatcher step: " + e.Message);
				}
			}
			try {
				c.Todo = Plan(setup, a_req.Only, a_req.From, a_req.Until);
			} catch (ArgumentException e) {
				return c.No(e.Message);
			}
		}
		try {
			c.Check = Preflight.Run(setup, mo2, c.Todo.Select(s => s.Key).ToList());
			if (pgNote is { Length: > 0 }) {
				c.Check.Add(new Issue("pgpatcher", false, pgNote));
			}
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or InvalidDataException or InvalidOperationException) {
			// a check that cannot look (a drive that is not there, a folder it may not read) refuses the run in words - nothing has
			// been touched, and it never ends as a crash
			return c.No("the check before the run could not finish: " + e.Message);
		}
		foreach (var i in c.Check.Where(i => i.Blocking)) {
			c.No(i.Text, i.Step);
		}
		return c;
	}

	static RunOutcome RunLocked(RunRequest a_req, Func<Journal, IGuide>? a_guide)
	{
		var gate = CheckStart(a_req);
		if (!gate.Starts) {
			return Refuse(gate.Why);
		}
		var (setup, mo2, todo, check) = (gate.Setup!, gate.Mo2!, gate.Todo, gate.Check);
		var runs = RunsDir(a_req.DataDir);

		// A run is named by the second it began, and never like an earlier one: a second run of the same setup begun within that second (a
		// script that starts the next the moment one ends, a run that failed at once and is started again) would take the first one's
		// folder and write over its record and its copy of the order files - the very files an undo of the first run puts back
		var id = Journal.NameNow(runs, setup.Name, Clock());
		// (a folder that Windows did not list)
		if (Directory.Exists(Path.Combine(runs, id))) {
			return Refuse($"a run of this setup is already on record under this very time ({id}) - was the PC's clock set back? Start again in a moment");
		}
		var journal = new Journal {
			Id = id, Folder = Path.Combine(runs, id), SetupFile = Path.GetFullPath(a_req.SetupFile), SetupName = setup.Name, Profile = setup.Profile,
			Mo2Exe = setup.Mo2Exe, Mo2Instance = setup.Mo2Instance, BackupDir = Path.Combine(setup.BackupDir, id), Pid = Environment.ProcessId,
			PidStarted = Procs.StartTime(Environment.ProcessId),
			Started = Clock(), State = RunState.Running,
			Steps = todo.Select(s => new StepRecord { Key = s.Key, Name = StepCatalog.Name(s.Key), State = StepState.Pending, Output = new StepSettings(s.Settings).OutputMod }).ToList(),
		};
		try {
			Directory.CreateDirectory(journal.Folder);
			journal.Save();
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			// a full disk, a data folder that takes no write: refused in words like any other start, never ended by it - and what
			// was made of the run's folder goes again
			Files.TryDelete(journal.File);
			try {
				Directory.Delete(journal.Folder);
			} catch (Exception again) when (again is IOException or UnauthorizedAccessException) {
			}
			return Refuse("the run's folder could not be written (" + e.Message + ") - is the disk full?");
		}
		using var opened = OpenLog(journal.Folder, out var noLog);
		if (opened == null) {
			// the record says "running" already: closed again, or once this program has ended the window would offer to put back
			// a run that never touched the profile
			journal.State = RunState.Failed;
			journal.Verdict = Reasons.Of(Verdicts.NoLog, noLog);
			journal.Ended = DateTime.Now;
			journal.Pid = 0;
			journal.TrySave();
			return new RunOutcome(RunState.Failed, journal.Verdict, journal.Folder);
		}
		RunLog log = opened;
		log.Mirror(Path.Combine(runs, "current log.txt"));
		log.EchoTo(a_req.Echo);
		using var cts = new CancellationTokenSource();
		var commands = new Commands(journal, cts.Cancel);
		Mo2Control? forThisRun = null;
		// one view of "is Mod Organizer open" for the run and for its order files: the run's own control, which also knows the copy
		// it started a moment ago (two views can disagree inside a second)
		var profile = new Profile(mo2, setup.Profile, () => forThisRun?.Running ?? new Mo2Control(mo2, setup.Profile, RunLog.Null).Running);
		var control = new Mo2Control(mo2, setup.Profile, log) {
			CompanionOn = Setup.Bool(setup.Root, "keepMo2Open") == true && Mo2MenuEntry.Present(mo2),
		};
		forThisRun = control;
		control.BeforeStart = () => profile.Mend(log, a_starting: true);
		control.StopAsked = cts.Token;
		// a start of Mod Organizer is in the run's record from before it is asked until Windows answers it - a put-back after a
		// crash waits for it; one that cannot be recorded is not asked
		control.UnansweredChanged = a_at => {
			journal.UnansweredStartAt = a_at;
			return journal.TrySave() || journal.TrySave();
		};
		// every program the run starts, and what runs under it, goes into the record: a run ended from outside leaves them going,
		// and its put-back ends them by this record (EndCutOffPrograms) instead of waiting on them as the player's
		control.Started.Recorded = journal.AddProgram;
		journal.Mo2KeptOpen = control.CompanionOn;
		control.CompanionGaveUp = () => {
			journal.Mo2KeptOpen = false;
			journal.Save();
		};
		control.KeepAsked = a_id => {
			// (a new list each time: the record may be written by another thread meanwhile)
			journal.KeepsAsked = a_id == null ? [] : [.. journal.KeepsAsked, a_id];
			_ = journal.TrySave() || journal.TrySave();
		};
		// what the run waits on the player for goes into the record, where the window reads it
		// (what the run was at is said again once the wait is over)
		var doing = "";
		void WaitsFor(string a_what)
		{
			(journal.Doing, doing) = a_what == "" ? (doing, "") : (a_what, journal.Doing);
			journal.TrySave();
		}
		control.WaitingForPlayer = a_what => WaitsFor(a_what == "" ? "" : WaitingPrefix + a_what);
		control.NowDoing = WaitsFor;
		// every box of every process the run starts, from its first step to its last (BoxWatch)
		var family = new RunWindows.Family();
		var reader = new RunWindows.Reader();
		// (set once the run's context stands: the watch looks into the run's own game with it)
		RunContext? watched = null;
		using var boxes = new BoxWatch(() => {
				// the same beat keeps the record of what the run's processes started themselves (StartedSet.Sweep)
				control.Started.Sweep();
				OverwriteRecord.Beat(journal.Folder);
				var open = reader.Boxes(family.Now(control.RunProcesses(), control.Started.Contains, control.Started.Owned()));
				// and the game's own message boxes, which are no windows of Windows': answered or closed at this beat, whatever the
				// step in hand is doing - one that is left to the player joins the boxes the watch names
				if (watched is { } inRun && InGame.WatchGameBox(inRun) is { } left) {
					open.Add(left);
				}
				return open;
			}, log,
			a_open => {
				journal.Box = a_open;
				// the run's own thread may change the record under this save: tried again, so the window gets the line now
				for (var again = 0; again < 3; ++again) {
					try {
						journal.TrySave();
						break;
					} catch (InvalidOperationException) {
						Thread.Sleep(50);
					}
				}
			},
			() => {
				// (each by its number AND the start time on its record: this can still be at work when the run lets its
				// processes go, and a number that changed hands by then is never taken for the game)
				foreach (var (pid, at) in control.Started.LiveAt().Where(p => Procs.Image(p.Key).Equals(InGame.GameImage, StringComparison.OrdinalIgnoreCase))) {
					log.Warn($"ending the game (process {pid}): nobody here can answer its box");
					EndGameAlone(control, pid, at, log);
				}
			}) { Wait = TimeSpan.FromSeconds(Setup.Int(setup.Root, "boxWaitSeconds") is >= 0 and var wait ? wait : 60), CloseUnknown = InGame.ClosesUnknown(setup) };
		var ctx = new RunContext {
			Setup = setup, Mo2 = mo2, Profile = profile, Control = control, Log = log, Journal = journal, Cancel = cts.Token,
			BackupFolder = journal.BackupDir, Guide = a_guide?.Invoke(journal) ?? new FileGuide(journal, commands.TakeContinue, commands.ClearContinue),
			Boxes = boxes,
		};
		watched = ctx;
		log.Say($"Tool Runner - {setup.Name} (profile {setup.Profile}), steps: {string.Join(", ", todo.Select(s => StepCatalog.Name(s.Key)))}");
		log.Simple($"{setup.Name} started: {RunSummary.Steps(todo.Count)} - {string.Join(", ", todo.Select(s => StepCatalog.Name(s.Key)))}");
		foreach (var w in check) {
			// a finding about the run itself has no step to name
			var whose = w.Step == "" ? "" : StepCatalog.Name(w.Step) + ": ";
			log.Warn(whose + w.Text);
			log.Simple("Note: " + whose + w.Text, Level.Warn);
		}
		// Stop ends this run's own game and tools at once - only a process it started, still the same process (started after
		// this run began - a PID can be reused), and never Mod Organizer itself (the put-back closes that the normal way)
		commands.OnStop = () => {
			// what the run started and what those started (a launcher that has ended leaves its child on record), each still the
			// very process that was recorded - never one that got its PID since
			control.Started.Sweep();
			foreach (var (pid, at) in control.Started.OwnedAt()) {
				if (at < journal.Started.ToUniversalTime().AddSeconds(-2)) {
					continue;
				}
				var image = Procs.Image(pid);
				// Faster Archives' own program is the waiting step's to end or leave: one that is repacking is never cut off
				if (image.Equals("ModOrganizer.exe", StringComparison.OrdinalIgnoreCase) || FasterArchives.IsTool(image)) {
					continue;
				}
				// a child on record is ended only as the tool itself under another number, never as something a tool opened
				if (!control.Started.Contains(pid) && !control.Started.StartedImage(image)) {
					continue;
				}
				// (by its number and the start time on record, through one handle: never a program that got the number since)
				if (Procs.KillTree(pid, at)) {
					log.Warn($"Stop: ended {image} (process {pid}), started by this run");
				}
			}
		};
		Dictionary<string, byte[]>? snap0 = null;
		var total = Stopwatch.StartNew();
		// true once a finished run's profile is back: from there nothing may put it back a second time, and what goes wrong is a
		// note on a finished run. afterRan: the setup's after-run commands were reached (they never run twice, and never not at all)
		var finished = false;
		var afterRan = false;
		try {
			if (Native.KeepAwake(true) is { } sleeps) {
				log.Warn($"automatic sleep could not be held off for the run ({sleeps}) - switch it off in the desktop's power settings, or the PC may go to sleep in the middle of the run");
			}
			commands.Start();
			boxes.Start();
			// what changed outside the runner is looked at before the setup's own before-run commands can change anything (Mod
			// Organizer may still be open: its files as saved); what those commands change, and Mod Organizer's last save as it
			// closes, is the run's (MO2 is closed only after them - one may be the claim that makes closing it safe)
			NoteChanges(mo2, a_req.DataDir, Mo2Changes.Outside, log);
			if (setup.BeforeRun.Count > 0 && setup.AfterRun.Count > 0) {
				journal.CommandsOwed = [.. setup.AfterRun];
				journal.Save();
			}
			foreach (var cmd in setup.BeforeRun) {
				Hook(ctx, cmd, "before the run", cts.Token);
			}
			// the one close of an MO2 the player opened that the player asked for: pressing Start (the preview says MO2 closes);
			// from here on an MO2 the player opens is waited for, never closed (Mo2Control.WaitForTheirs)
			control.AllowCloseTheirs = true;
			// (what a run or a tool's set-up that ended early had noted of the files: with it, a mod's file the player has edited since reads as
			// changed by this run. A run that still needs that note is put back before another starts)
			mo2.Vortex?.Ended();
			try {
				// a Stop pressed while Mod Organizer is still closing ends the wait (nothing is changed yet)
				control.Close(null, cts.Token);
			} finally {
				control.AllowCloseTheirs = false;
			}
			NoteChanges(mo2, a_req.DataDir, RunWho(journal), log);
			// a Mod Organizer held open (Keep MO2 open) reads the mod switched off again back in before its record goes, and is
			// held again for the run
			ToolSettings.UndoLeftSwitch(setup, profile, log, () => {
				control.ReadBackInIfHeld(cts.Token);
				// (the same Mod Organizer Start was allowed to close: a companion that stopped answering closes it as above)
				control.AllowCloseTheirs = true;
				try {
					control.Close(null, cts.Token);
				} finally {
					control.AllowCloseTheirs = false;
				}
			});
			BackupProfile(ctx);
			// the output mods this run is about to make go on record BEFORE the first is made: a failure or a crash from here
			// on finds them there and takes the empty ones out again (a failed run leaves no empty output in Mod Organizer)
			var outputs = todo.Select(s => new StepSettings(s.Settings).OutputMod).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase).ToList();
			var listed = profile.States();
			journal.Added = outputs.Where(m => !listed.ContainsKey(m)).ToList();
			journal.SaveNotCleaned = todo.FirstOrDefault(s => s.Key == "dyndolod") is { } dyn && DynDolodStep.LeavesTheSave(setup, mo2, listed, new StepSettings(dyn.Settings), todo.Any(s => s.Key == "cleansave")) &&
				!LastRuns.SaveIsClean(Journal.All(RunsDir(a_req.DataDir)), journal.SetupFile);
			// (the ones that are there as folders already and only lack their line: the player's, with whatever they hold)
			journal.Listed = journal.Added.Where(m => Directory.Exists(mo2.ModDir(m))).ToList();
			journal.Save();
			foreach (var om in outputs) {
				profile.EnsureMod(om, log);
			}
			// (an old output that is used and has no line in the mod list gets its line where it is switched on, at its step's
			// place and after the run's record names it - UseOldOutput: nothing is written here that no record knows of)
			var usedOld = OldOutput.Places(setup, todo);
			journal.Added = [.. profile.Added];
			snap0 = profile.Snapshot();
			profile.OursFile = Path.Combine(journal.Folder, Profile.WatchFileName);
			profile.WatchForOthers();
			journal.SaveSnapshot(snap0);
			journal.Save();

			var keys = todo.Select(s => s.Key).ToList();
			var lead = keys.TakeWhile(k => k == "shaders").ToList();
			var playsave = keys.Contains("playsave");
			var outputsOff = false;
			// Each old output that is used comes back on at its own step's place, once the outputs have gone off: before the
			// first step of this run that stands after it (a_before), the rest after the last tool. Never while the outputs
			// are still on - it would only be switched off again a moment later, for good
			void UseOldDue(int a_before)
			{
				// the ones due at this place come on together, each one that another of them needs first: no tool works
				// between them, so a master that the next one brings is there before the next tool reads the plugin that needs it
				var due = OldOutput.InMasterOrder(mo2, usedOld.Where(u => u.At <= a_before).Select(u => u.Step).ToList());
				usedOld.RemoveAll(u => u.At <= a_before);
				if (due.Count == 0) {
					return;
				}
				// the profile the run's end leaves: what the run found, with what the player switched in Mod Organizer since
				// laid over it (the put-back keeps that: a master's mod they unticked meanwhile is off at the end)
				var before = new Dictionary<string, char>(Profile.StatesOf(snap0), StringComparer.OrdinalIgnoreCase);
				foreach (var (m, state) in profile.ChangedByOthers()) {
					before[m] = state;
				}
				UseOldOutputs(ctx, due, todo, a_before, before);
			}
			for (var n = 0; n < todo.Count; ++n) {
				var s = todo[n];
				if (s.Key == "playsave") {
					continue;
				}
				if (!outputsOff && !lead.Contains(s.Key)) {
					if (keys.Contains("cleansave")) {
						RunPhase(ctx, "cleansave", "the clean save, first half: to QASmoke with the profile as it is", () => InGame.Deactivate(ctx, new StepSettings(s.Key == "cleansave" ? s.Settings : setup.StepSettings("cleansave")!)));
						// a Stop ends this wait too (a download can hold Mod Organizer open for half an hour)
						control.Close(null, cts.Token);
					}
					OutputsOff(ctx, todo);
					outputsOff = true;
				}
				if (outputsOff) {
					UseOldDue(n);
				}
				if (!RunStep(ctx, s)) {
					return Finish(ctx, snap0, commands.Stopped ? RunState.Stopped : RunState.Failed);
				}
				// "stop after this step" holds while anything is still to come - a later tool, or the final save, which starts the
				// game
				if (Commands.StopAfterAsked(journal) && journal.Steps.FirstOrDefault(r => r.State == StepState.Pending) is { } next) {
					log.Say("stopped after this step, as asked");
					foreach (var r in journal.Steps.Where(r => r.State == StepState.Pending)) {
						r.State = StepState.Skipped;
					}
					return Finish(ctx, snap0, RunState.Stopped, $"stopped after {StepCatalog.Name(s.Key)}, as asked - carry on from {next.Name}");
				}
			}
			if (outputsOff) {
				UseOldDue(todo.Count);
			}
			var outcome = Finish(ctx, snap0, RunState.Finished);
			if (outcome.State != RunState.Finished) {
				return outcome;
			}
			finished = true;
			// still the run going, to the window, until the last chore is done (Stop ends the chores; the profile is back already)
			journal.FinishingUp = true;
			journal.TrySave();
			if (playsave) {
				var ps = todo.First(t => t.Key == "playsave");
				// still the running run to the window while its game is up (the profile is already back - nothing to restore)
				journal.InGameAfter = true;
				// (with Vortex the game folder holds the mods' files as this save had them changed, and lacks what the game wrote, until one more
				// deploy after it: owed from here on, so a cut-off on the way is offered as a put-back)
				journal.NeedsRestore |= mo2.Vortex != null;
				journal.Save();
				string? HandedBack()
				{
					try {
						control.HandBack();
						journal.NeedsRestore = journal.Kept.Any(k => !k.Done);
						journal.TrySave();
						return null;
					} catch (Exception e) when (e is not OutOfMemoryException) {
						return Reasons.Of(Verdicts.NotBack, Plain(e, log));
					}
				}
				var made = false;
				try {
					made = RunStep(ctx, ps);
				} finally {
					journal.InGameAfter = false;
					journal.NeedsRestore = mo2.Vortex != null || journal.Kept.Any(k => !k.Done);
					journal.Save();
				}
				if (!made) {
					// failed on record BEFORE Mod Organizer is asked to close: a close that throws (a box only the player can
					// answer, a download still going) never leaves this run reading "finished"
					journal.State = RunState.Failed;
					journal.Verdict = Reasons.Of(Verdicts.NoFinalSave, journal.Step("playsave")?.Note ?? "");
					journal.TrySave();
					if (mo2.Vortex != null) {
						if (HandedBack() is { } notBack) {
							log.Error(notBack);
							journal.Notes.Add(notBack);
						}
					} else {
						try {
							control.Close();
						} catch (Exception e) when (e is not OperationCanceledException) {
							log.Warn("Mod Organizer could not be closed after the final save failed: " + Plain(e, log));
						}
					}
					SaySummary(ctx);
					log.Simple("Done, except the final save: " + journal.Verdict, Level.Error);
					SaySaves(ctx);
					journal.Ended = DateTime.Now;
					journal.TrySave();
					PruneBackups(ctx);
					return new RunOutcome(journal.State, journal.Verdict, journal.Folder);
				}
				if (mo2.Vortex != null) {
					if (HandedBack() is { } notBack) {
						journal.State = RunState.Failed;
						journal.Verdict = notBack;
						journal.Ended = DateTime.Now;
						journal.TrySave();
						log.Error(journal.Verdict);
						log.Simple("Stopped: " + journal.Verdict, Level.Error);
						return new RunOutcome(journal.State, journal.Verdict, journal.Folder);
					}
				} else {
					// the run is finished and the profile back: a Stop ends this wait (a download can hold Mod Organizer open for
					// half an hour), and Mod Organizer is then left open
					try {
						control.Close(null, cts.Token);
					} catch (OperationCanceledException) {
						log.Warn("Stop: Mod Organizer is left open - the run had finished and the profile is back");
					}
				}
			}
			// The run has finished and the profile is back. Each chore from here stands on its own: one that fails is a note on a
			// finished run - never a second put-back, never the after-run commands twice
			void Chore(string a_what, Action a_do)
			{
				try {
					a_do();
				} catch (OperationCanceledException) {
					log.Warn($"{a_what}: left out, Stop was pressed");
				} catch (Exception e) {
					log.Warn($"{a_what} did not work: {Plain(e, log)}");
					journal.Notes.Add($"{a_what} did not work: {Plain(e)}");
				}
			}
			Chore("clearing the scratch folder", () => RecycleScratch(ctx, todo));
			afterRan = true;
			// each one runs, whatever the one before it did and whether or not Stop is pressed: they give back what the before-run
			// commands took. A Stop only shortens how long each is waited for
			// the game's own list of its files as of the run's last game start: current when nothing changed since
			var listCurrent = journal.FilesChanged == 0;
			foreach (var cmd in setup.AfterRun) {
				journal.Doing = Doings.CommandAfter;
				// A command of the setup may add, move or take away game files, also when it then fails, and nobody can tell
				// from here: it counts as a change BEFORE it runs, so the note below never calls the game's list current
				// after it
				++journal.FilesChanged;
				journal.TrySave();
				Chore("the command after the run", () => Hook(ctx, cmd, "after the run", CancellationToken.None, cts.Token));
				journal.CommandsOwed.Remove(cmd);
			}
			Chore("the look at Mod Organizer's overwrite", () => ReportOverwrite(ctx));
			Chore("tidying old backups", () => PruneBackups(ctx));
			Chore("noting the tools' versions for the next run", () => ToolVersions.Remember(setup, mo2, journal.Steps.Where(r => r.State == StepState.Done).Select(r => r.Key)));
			// said at the end too - a run's own placement may have just moved them; a look that fails changes nothing
			Chore("the look at the output plugins' places", () => {
				foreach (var i in PluginPlaces.Check(profile.ActivePlugins())) {
					log.Warn(i.Text);
					log.Simple("Note: " + i.Text, Level.Warn);
				}
			});
			// a mod that keeps its own list of the game's files must make it again after what this run built (GameMods.cs)
			Chore("the note for Cached Recursive Directory Walk", () => {
				if (Crdw.AfterRun(Crdw.Read(profile), journal.Built.Count > 0 || journal.SwitchedOff || !listCurrent, journal.FilesChanged == 0, playsave,
					    listCurrent && setup.AfterRun.Count > 0) is { } note) {
					journal.Notes.Add(note);
					log.Warn(note);
					log.Simple("Note: " + note, Level.Warn);
				}
			});
			journal.Verdict = Verdicts.Finished(todo.Count, total.Elapsed);
			journal.Ended = DateTime.Now;
			journal.TrySave();
			SaySummary(ctx);
			log.Say("ALL DONE: " + journal.Verdict);
			log.Simple("ALL DONE: " + journal.Verdict);
			// the old outputs packed into one zip, as the very last thing and only after a run that finished -
			// it can take minutes, the window says so, and Stop ends it at once (the run stays finished)
			if (Setup.Bool(setup.Root, "zipBackups") != false && !journal.Parked.Any(p => !p.Replaced && !p.PutBack)) {
				Chore("packing the old outputs", () => RunUndo.Pack(ctx.BackupFolder, log, a_doing => {
					journal.Doing = a_doing;
					journal.TrySave();
				}, cts.Token));
			}
			return new RunOutcome(RunState.Finished, journal.Verdict, journal.Folder);
		} catch (Exception e) when (snap0 == null) {
			// nothing was switched yet: the run stops with the profile untouched (a Stop pressed this early reads as stopped)
			var state = commands.Stopped ? RunState.Stopped : RunState.Failed;
			journal.State = state;
			var why = commands.Stopped ? Verdicts.StopPressed : PlainStep(e, log);
			journal.Verdict = Reasons.Of(Verdicts.Early, why);
			// an output mod made a moment ago is still empty: out of the mod list again (Mod Organizer is closed by now) - and
			// one that was there already, and only got its line, loses that line again
			// (a line that could not be taken out is still in the list: named with the rest below, and kept on offer there)
			_ = UnlistWhatTheRunOnlyListed(profile, journal, log);
			var left = new List<string>();
			foreach (var a in journal.Added.ToList()) {
				try {
					// (a folder that was there before the run is never moved away, empty or not: only its new line goes - above)
					if (!WasThere(journal, a) && profile.TakeOutEmptyOutput(a, journal.BackupDir, log)) {
						journal.Added.Remove(a);
					} else if (profile.States().ContainsKey(a)) {
						left.Add(a);
					}
				} catch (Exception e2) when (e2 is IOException or UnauthorizedAccessException or Mo2BusyException or InvalidOperationException) {
					left.Add(a);
				}
			}
			// A line the run wrote that could not be taken out again (the mod list held by another program a moment after the
			// run wrote it) is not "nothing changed": the put-back stays on offer - "Put the profile back" takes it out once the
			// list is free (the record names it: Added, Listed), and nothing new starts over it meanwhile
			if (left.Count > 0) {
				journal.NeedsRestore = true;
				journal.Verdict = Reasons.Of(Verdicts.StartExcept, why, string.Join(", ", LinesLeftWords(left)));
			}
			journal.Ended = DateTime.Now;
			journal.TrySave();
			log.Error(journal.Verdict);
			log.Simple("The run " + journal.Verdict + (left.Count == 0 ? ". Nothing in Mod Organizer was changed." : ". The mods are as they were."), state == RunState.Stopped ? Level.Warn : Level.Error);
			return new RunOutcome(state, journal.Verdict, journal.Folder);
		} catch (Exception e) when (finished) {
			// after the put-back of a finished run (the final save's own ending, a record the disk refused): the run stays finished
			log.Warn("after the run had finished: " + Plain(e, log));
			journal.Notes.Add("after the run had finished: " + Plain(e));
			if (journal.State == RunState.Finished && journal.Verdict == "") {
				journal.Verdict = Verdicts.Finished(todo.Count, total.Elapsed);
			}
			journal.Ended ??= DateTime.Now;
			journal.TrySave();
			return new RunOutcome(journal.State, journal.Verdict, journal.Folder);
		} catch (Exception e) {
			log.Error("the run stopped: " + PlainStep(e, log));
			// (a Stop is its own reason: with the exception's words for one, "stopped on request", the verdict said neither that
			// the profile is back nor where to carry on)
			return commands.Stopped ? Finish(ctx, snap0, RunState.Stopped) : Finish(ctx, snap0, RunState.Failed, PlainStep(e));
		} finally {
			try {
				commands.Dispose();
				boxes.Dispose();
				Native.KeepAwake(false);
				// the run is over: it no longer has an owner (a run that still needs its profile put back is then offered at once)
				journal.Pid = 0;
				journal.FinishingUp = false;
				journal.Doing = "";
				journal.Box = "";
				journal.TrySave();
				// after a run that did not finish (or whose ending never reached them) the setup's after-run commands still run, once:
				// they give back what the before-run commands took. No Stop can cut them short here - the run is already over
				if (!afterRan) {
					foreach (var cmd in setup.AfterRun) {
						// whatever one of them throws (a command Windows cannot even start): the next one still runs, and the run's
						// own outcome is what the caller gets
						try {
							Hook(ctx, cmd, "after the run", CancellationToken.None);
						} catch (Exception e) when (e is not OutOfMemoryException) {
							log.Warn("the command after the run did not work: " + Plain(e, log));
						}
						journal.CommandsOwed.Remove(cmd);
					}
				}
				if (setup.AfterRun.Count > 0) {
					journal.TrySave();
				}
				NoteChanges(mo2, a_req.DataDir, RunWho(journal), log);
			} finally {
				// Nothing of this run looks for its processes' children any more: the processes it held open are let go - the
				// tools' and the game's, and the Mod Organizers it started. After everything above, which still asks whose a
				// process is, and whatever any of it throws
				control.ReleaseOwned();
			}
		}
	}

	// The run's own game ended because a box of it stands that nobody here can answer: the game process alone, and of what runs
	// under it only what is on the run's record (number AND start time) as a program the run started itself - the rule a Stop
	// keeps. Never Faster Archives' own program (the step waits on it), never what the game merely opened, and never a process
	// under it that the run has no record of
	public static void EndGameAlone(Mo2Control a_control, int a_pid, DateTime a_at, RunLog a_log)
	{
		// (what stands under it, read while it still runs: once it has ended its children no longer name it)
		var under = Procs.Tree(a_pid).Where(p => p != a_pid).ToList();
		if (!Procs.KillOnly(a_pid, a_at)) {
			return;
		}
		var owned = a_control.Started.OwnedAt();
		foreach (var c in under) {
			var image = Procs.Image(c);
			if (!owned.TryGetValue(c, out var cat) || !a_control.Started.StartedImage(image) || FasterArchives.IsTool(image) ||
			    image.Equals("ModOrganizer.exe", StringComparison.OrdinalIgnoreCase)) {
				continue;
			}
			if (Procs.KillOnly(c, cat)) {
				a_log.Warn($"ended {image} (process {c}) with the game: started by this run");
			}
		}
	}

	// PGLite in the profile: by its own plugin in a ticked mod (a player's mod folder can carry any name: "PGLite 2.4", a merge),
	// or a ticked mod of that very name
	public static bool PgLiteTicked(Profile a_profile) =>
		a_profile.IsOn(Setup.PgLiteMod) || GameStart.Winning(a_profile, @"SKSE\Plugins\PGLite.dll") != null;

	public static string RunWho(Journal a_j) => $"the run of {a_j.Started.ToString("MMM d HH:mm", InvariantCulture)} ({a_j.SetupName})";

	// Mod Organizer as it is now against the last look, kept as a_who's changes (the step card and the changes command read them) - never a reason
	// to stop a run
	static void NoteChanges(Mo2Instance a_mo2, string a_dataDir, string a_who, RunLog a_log)
	{
		try {
			var rows = Mo2Changes.Record(a_mo2, a_dataDir, a_who);
			if (rows.Count > 0) {
				a_log.Detail($"{rows.Count} change(s) in Mod Organizer {(a_who == Mo2Changes.Outside ? "made outside the runner since its last look" : "by this run")}");
			}
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException) {
			a_log.Warn("could not note what Mod Organizer changed: " + e.Message);
		}
	}

	// an error in words for the player. The engine's own (a step that failed, Mod Organizer busy) and Windows' own about a file
	// read as they are (a full disk is named in front of Windows' words, which are in the PC's language); anything else is a fault
	// of the program, said as one - its type helps a bug report, the log has the rest
	// a_log: where that rest goes, the lines of the program it came from
	public static string Plain(Exception a_e, RunLog a_log) => Logged(a_e, Plain(a_e), a_log);

	public static string PlainStep(Exception a_e, RunLog a_log) => Logged(a_e, PlainStep(a_e), a_log);

	static string Logged(Exception a_e, string a_said, RunLog a_log)
	{
		if (a_said.EndsWith(MoreInTheLog, StringComparison.Ordinal)) {
			a_log.Detail(a_e.ToString());
		}
		return a_said;
	}

	const string MoreInTheLog = " - the run's detailed log has more";

	public static string Plain(Exception a_e) => a_e switch {
		OperationCanceledException => "stopped on request",
		IOException when (a_e.HResult & 0xFFFF) is 112 or 39 => "the disk is full: " + a_e.Message,
		StepFailedException or Mo2BusyException or IOException or UnauthorizedAccessException => a_e.Message,
		_ when ThrownHere(a_e) => a_e.Message,
		_ => $"something unexpected went wrong ({a_e.GetType().Name}: {a_e.Message}){MoreInTheLog}",
	};

	// the same for a step: a file another program holds comes with what to do about it
	public static string PlainStep(Exception a_e) =>
		Plain(a_e) + (a_e is IOException && (a_e.HResult & 0xFFFF) is 32 or 33 ? " - close what holds it" : "");

	// thrown by the engine's own code, so worded by it for the player ("Windows could not start ...", "not in the mod list: ...");
	// the same type thrown inside .NET reads "Sequence contains no matching element"
	static bool ThrownHere(Exception a_e)
	{
		try {
			return a_e.TargetSite?.DeclaringType?.Assembly == typeof(Runner).Assembly;
		} catch (Exception e) when (e is NotSupportedException or InvalidOperationException) {
			return false;
		}
	}

	static void RunPhase(RunContext a_ctx, string a_step, string a_title, Action a_work)
	{
		a_ctx.Log.Say("");
		a_ctx.Log.Say($"=== {a_title} ===");
		var r = a_ctx.Journal.Step(a_step);
		if (r != null) {
			r.State = StepState.Running;
			r.Started ??= DateTime.Now;
			r.Activity = a_title;
			a_ctx.Journal.Save();
		}
		try {
			a_work();
		} catch (Exception e) when (r != null) {
			r.State = e is OperationCanceledException ? StepState.Stopped : StepState.Failed;
			r.Note = PlainStep(e, a_ctx.Log);
			r.Ended = DateTime.Now;
			r.Activity = "";
			a_ctx.Journal.TrySave();
			throw;
		}
	}

	// every output the setup's steps make goes OFF before the first step (no tool reads its own or a later
	// step's output) - except the shader caches (no tool reads one, and with it off every game start recompiles) - plus every
	// mod a step replaces and the setup's LOD outputs
	static void OutputsOff(RunContext a_ctx, List<Setup.StepEntry> a_todo)
	{
		var off = OutputsToTurnOff(a_ctx.Setup, a_ctx.Profile.States(), a_todo).Select(o => o.Mod).ToList();
		// the mods that keep a list of the game's files (every ticked one that holds the plugin): off until the put-back, so no
		// game start of the run reads an old list
		var crdw = Crdw.Mods(a_ctx.Profile).Where(m => !off.Contains(m, StringComparer.OrdinalIgnoreCase)).ToList();
		off.AddRange(crdw);
		// a ticked mod whose plugin needs one of those as a master goes off with them (a tool refuses a plugin with a missing
		// master) - asked once every mod going off is in the list
		var deps = a_ctx.Profile.Dependents(off);
		a_ctx.Log.Say("every output OFF before the first tool:");
		foreach (var m in crdw) {
			a_ctx.Log.Say($"{m}: {Crdw.OffForTheRun}");
		}
		if (EarlierOutputs(a_ctx.Setup, a_todo) is { Count: > 0 } kept) {
			a_ctx.Log.Say($"left on, made by the steps before this run's first one (not run again): {string.Join(", ", kept)}");
		}
		foreach (var (m, why) in deps) {
			a_ctx.Log.Detail($"also off for the run: {m} ({why})");
		}
		a_ctx.Control.Close(null, a_ctx.Cancel);
		a_ctx.Profile.SetMods([], off.Concat(deps.Keys), a_ctx.Log);
		// the game now finds other files than a list made before the run names
		if (off.Count + deps.Count > 0) {
			++a_ctx.Journal.FilesChanged;
			a_ctx.Journal.SwitchedOff = true;
		}
	}

	// The steps the setup does not run because their old outputs are used, at their place in the order (a_at: before that
	// step of a_todo; a_due: the ones due there, each that another of them needs first): the old outputs come back on - what
	// fresh ones would do there - with every line of what that means in the run's log and one in its notes.
	// The ones due at one place are taken as ONE. Each is looked at first; then all go on the run's record as about to be
	// used; then all are switched on in one go; and only then is any of them marked as carried out, all in one write. A
	// check that fails, a Stop or a crash on the way leaves none of them carried out, and the put-back leaves every one as
	// the profile had it - never one switched on whose master another of them was still to bring.
	// a_before: the mod states the run's end leaves (what the run found, and what the player switched since)
	static void UseOldOutputs(RunContext a_ctx, List<Setup.StepEntry> a_due, List<Setup.StepEntry> a_todo, int a_at, Dictionary<string, char> a_before)
	{
		a_ctx.Cancel.ThrowIfCancellationRequested();
		var st = a_ctx.Profile.States();
		var mods = a_due.Select(d => new StepSettings(d.Settings).OutputMod!).ToList();
		foreach (var s in a_due) {
			LookAtOldOutput(a_ctx, s, a_todo, a_at, mods, a_before, st);
		}
		// On record before anything is switched for them, as what the run is about to do (not Done yet): a Stop or a crash
		// in the seconds Mod Organizer takes to close finds them there, and the put-back then leaves each old output as the
		// profile had it before the run - never switched on by a record of something that did not happen
		// (by its step: two steps that share an output mod are two uses, and the run's summary names both)
		var uses = new List<OldUse>();
		var named = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		for (var i = 0; i < a_due.Count; ++i) {
			var use = a_ctx.Journal.UsedOld.FirstOrDefault(u => u.Step == a_due[i].Key);
			if (use == null) {
				// (Listed: the run gives this mod its line - said once, for the first step that uses it)
				use = new OldUse { Step = a_due[i].Key, Name = StepCatalog.Name(a_due[i].Key), Mod = mods[i], Listed = !st.ContainsKey(mods[i]) && named.Add(mods[i]),
					WasOff = !a_before.TryGetValue(mods[i], out var found) || found != '+' };
				a_ctx.Journal.UsedOld.Add(use);
			}
			uses.Add(use);
		}
		a_ctx.Journal.Save();
		// (in master order: a_due is)
		var each = mods.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
		var unlisted = each.Where(m => !st.ContainsKey(m)).ToList();
		var wereOff = each.Count(m => !st.TryGetValue(m, out var f) || f != '+');
		// one wait for Mod Organizer to close, then the mod list read again: what is switched below is what the list holds now
		a_ctx.Control.Close(null, a_ctx.Cancel);
		// a mod the list does not name cannot be switched: it gets its line now, with the record above already written
		foreach (var m in unlisted) {
			a_ctx.Profile.ListMod(m, a_ctx.Log);
		}
		var now = a_ctx.Profile.States();
		var off = each.Where(m => now.TryGetValue(m, out var f) && f != '+').ToList();
		if (off.Count > 0) {
			a_ctx.Log.Detail("old outputs switched on:");
			a_ctx.Profile.SetMods(off, [], a_ctx.Log);
		}
		// Carried out only when every one of them is on now. One whose line is gone from the mod list (taken out by hand while
		// Mod Organizer closed) is not: the run stops here, none of the group is on record as carried out, and the put-back
		// leaves the whole group as the profile had it - the tools after this place never run without an output they need
		var after = a_ctx.Profile.States();
		if (each.Where(m => !after.TryGetValue(m, out var f) || f != '+').ToList() is { Count: > 0 } notOn) {
			throw new StepFailedException($"{string.Join(", ", notOn.Select(m => $"the old output \"{m}\""))} could not be switched on: {(notOn.Count == 1 ? "its line is" : "their lines are")} no longer in the mod list " +
				"(taken out while the run went on?) - the tools after this place would run without it");
		}
		// Their masters looked at again, as the profile stands after the wait for Mod Organizer to close: a master the player
		// unticked in that wait (or while Mod Organizer stayed open) would leave the next tool a plugin with its master off. The
		// run stops before anything of the group is ticked or carried out
		if (a_todo.Skip(a_at).Any(s => s.Key != "playsave")) {
			var ticked = a_ctx.Profile.ActivePlugins();
			for (var i = 0; i < a_due.Count; ++i) {
				if (OldOutput.MasterOffNow(a_ctx.Mo2, after, ticked, mods[i], mods) is { } needs) {
					throw new StepFailedException($"{StepCatalog.Name(a_due[i].Key)}: its old output cannot be used in this run: {needs} - the tools after it would find that plugin with a master missing");
				}
			}
		}
		// Every plugin of each of them ticked, in master order - also of one whose mod was on already (switched on in Mod
		// Organizer during an earlier tool, its plugin left unticked): the next tool finds each plugin it was promised
		a_ctx.Profile.ActivatePlugins(each, a_ctx.Setup.PlaceAfter);
		// (the setup's own plugin places)
		ApplyAfter(a_ctx, a_ctx.Cancel);
		// (one a tool of this run built again may have moved past them meanwhile)
		BehindMasters(a_ctx, each, a_ctx.Cancel);
		// they are on: from here the put-back keeps them on, like what the run built. All marked in one change of the record,
		// which a save on the box watch's thread never writes half of
		a_ctx.Journal.SaveWith(() => {
			foreach (var use in uses) {
				use.Done = true;
			}
			// the game finds their files again: a list of the game's files made while they were off is old
			a_ctx.Journal.FilesChanged += wereOff;
			foreach (var use in uses) {
				var note = $"{use.Name} was not run: its old output \"{use.Mod}\" is used, as this setup says. What changed in the mods since it was made is not in it.";
				if (!a_ctx.Journal.Notes.Contains(note)) {
					a_ctx.Journal.Notes.Add(note);
				}
			}
		});
	}

	// one of them, looked at right before the group is switched on: said in the log, and refused - before anything is put
	// on record or switched for any of the group - when it cannot be used. a_mods: the output mods of the whole group
	static void LookAtOldOutput(RunContext a_ctx, Setup.StepEntry a_s, List<Setup.StepEntry> a_todo, int a_at, List<string> a_mods,
		Dictionary<string, char> a_before, Dictionary<string, char> a_states)
	{
		var name = StepCatalog.Name(a_s.Key);
		var mod = new StepSettings(a_s.Settings).OutputMod!;
		a_ctx.Log.Say("");
		a_ctx.Log.Say($"=== {name}: not run - its old output \"{mod}\" is used, as this setup says ===");
		a_ctx.Log.Simple($"{name} is not run: its old output \"{mod}\" is used, as this setup says");
		var st = a_states;
		// (its masters are judged below, by what is switched on at this very moment - not worked out ahead, as the check did)
		foreach (var l in OldOutput.LookAt(a_ctx.Setup, a_ctx.Mo2, st, a_todo, null, [a_s], false)) {
			// The check before the run saw an output it could use. What ran since (a command of the setup, the tools before
			// this place) may have moved it away or taken a master of it out: the tools after this place are then not run on
			// an output that is not there, or that they would refuse - the run stops here, before anything is switched for it
			if (!l.There) {
				throw new StepFailedException($"{name}: it is set to use its old output, and there is none to use any more - \"{mod}\" is missing or holds nothing now (it was there when the run was checked)");
			}
			// (the others due at this place are on, their plugins ticked, before the next tool runs: their plugins count. Any
			// other master counts only while its plugin is ticked)
			if (a_todo.Skip(a_at).Any(s => s.Key != "playsave") && OldOutput.MasterOffNow(a_ctx.Mo2, st, a_ctx.Profile.ActivePlugins(), mod, a_mods) is { } needs) {
				throw new StepFailedException($"{name}: its old output cannot be used in this run: {needs} - the tools after it would find that plugin with a master missing");
			}
			// ... and against the profile the run's end leaves: a master in a mod that a command of the setup switched off
			// after the check (or that a tool of the run replaces) is not there for the game, whether or not a tool still
			// runs - the old output would stay on with its master off, also for the final save's game start
			if (OldOutput.MasterGoneAfterRun(a_ctx.Setup, a_ctx.Mo2, a_before, a_todo, mod) is { } gone) {
				throw new StepFailedException($"{name}: its old output cannot be used: {gone} - the game would not start with it");
			}
			// (it is off at this moment only because the run switched it off a while ago: no news for the log)
			foreach (var line in OldOutput.Warning(l with { On = true }, a_ctx.Setup.Profile)) {
				a_ctx.Log.Warn(line);
			}
		}
	}

	// A run that starts at a later step - "run from", "run again from the failed step", one
	// step only - leaves the outputs of the switched-on steps before it ON (the setup's "keepEarlierOutputs", default on): those
	// tools are not run again, and the tools after them build on what they made (DynDOLOD on TexGen's output, grass LOD on the
	// grass cache - dyndolod.info/Help/Grass-LOD). Off, every output goes off as in a whole run.
	public const string KeepEarlierSetting = "keepEarlierOutputs";

	public static bool KeepsEarlierOutputs(Setup a_setup) => Setup.Bool(a_setup.Root, KeepEarlierSetting) != false;

	// the output mods a run of a_todo leaves on because their steps come before its first step (empty for a whole run, or with
	// the setting off)
	public static HashSet<string> EarlierOutputs(Setup a_setup, IReadOnlyList<Setup.StepEntry>? a_todo)
	{
		var keep = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		if (a_todo is not { Count: > 0 } || !KeepsEarlierOutputs(a_setup)) {
			return keep;
		}
		// the steps a run would run or use, in order: a step this version does not know is in no run, and keeps nothing on
		var steps = a_setup.OnSteps;
		var first = steps.FindIndex(s => s.Key == a_todo[0].Key);
		foreach (var s in steps.Take(Math.Max(first, 0))) {
			if (new StepSettings(s.Settings).OutputMod is { } om) {
				keep.Add(om);
			}
		}
		// an output a step at or after the start makes again is that step's, and goes off for it as always
		foreach (var s in steps.Skip(Math.Max(first, 0)).Where(s => s.On && a_todo.Any(t => t.Key == s.Key))) {
			if (new StepSettings(s.Settings).OutputMod is { } om) {
				keep.Remove(om);
			}
		}
		return keep;
	}

	// the ticked mods a run switches off before its first tool, each with why (the run itself and its preview use this one list).
	// a_todo: the steps the run runs (null: the whole setup)
	public static List<(string Mod, string Why)> OutputsToTurnOff(Setup a_setup, IReadOnlyDictionary<string, char> a_states, IReadOnlyList<Setup.StepEntry>? a_todo = null)
	{
		var outList = new List<(string Mod, string Why)>();
		var earlier = EarlierOutputs(a_setup, a_todo);
		// a_replacedByTheRun: a step the run runs replaces it - it goes off even when an earlier step's output is kept on, or that
		// tool would read what it replaces
		void Add(string a_mod, string a_why, bool a_replacedByTheRun = false)
		{
			if (a_states.TryGetValue(a_mod, out var f) && f == '+' && (a_replacedByTheRun || !earlier.Contains(a_mod)) && !outList.Any(o => string.Equals(o.Mod, a_mod, StringComparison.OrdinalIgnoreCase))) {
				outList.Add((a_mod, a_why));
			}
		}
		var all = a_setup.EnabledSteps.Where(s => s.Key != "shaders").Select(s => (s.Key, Name: StepCatalog.Name(s.Key), S: new StepSettings(s.Settings))).ToList();
		foreach (var (_, name, s) in all) {
			if (s.OutputMod is { } om) {
				Add(om, Reasons.Of(Reasons.MadeBy, name));
			}
		}
		foreach (var (key, name, s) in all) {
			var inRun = a_todo == null || a_todo.Any(t => t.Key == key);
			foreach (var m in s.Replaces) {
				Add(m, Reasons.Of(Reasons.ReplacedBy, name), inRun);
			}
		}
		// an old output that is used goes off with the rest - no tool before its step's place reads it - and comes back on there
		foreach (var k in a_setup.KeptSteps) {
			Add(new StepSettings(k.Settings).OutputMod!, Reasons.Of(Reasons.UsedAgain, StepCatalog.Name(k.Key)));
		}
		foreach (var m in a_setup.LodOutputs) {
			Add(m, Reasons.LodOutput);
		}
		return outList;
	}

	// a run that did not finish may leave the runner's own save (QASmoke, DynDOLOD off) as the newest one: said in its verdict
	static void SaySaves(RunContext a_ctx)
	{
		if (InGame.SaveWarning(a_ctx) is { } w) {
			a_ctx.Journal.Verdict += " - " + w;
			a_ctx.Journal.Notes.Add(w);
			a_ctx.Log.Warn(w);
		}
	}

	// only the last few runs' backups are kept - the setup's "keepBackups" (default 5, 0 = keep all). Only THIS setup's run
	// folders go, oldest first, never the running one or one an unfinished run still needs
	public static void PruneBackups(RunContext a_ctx)
	{
		// cleanup only: whatever goes wrong here is a warning, never a failed run
		try {
			PruneBackupsUnguarded(a_ctx);
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or System.Security.SecurityException) {
			a_ctx.Log.Warn("old runs' backups not tidied: " + e.Message);
		}
	}

	static void PruneBackupsUnguarded(RunContext a_ctx)
	{
		PruneBackupsOf(a_ctx.Setup, Path.GetDirectoryName(a_ctx.Journal.Folder)!, a_ctx.BackupFolder, Setup.Int(a_ctx.Setup.Root, "keepBackups") ?? 5, a_ctx.Log);
		PruneRunRecords(Path.GetDirectoryName(a_ctx.Journal.Folder)!, a_ctx.Journal.SetupFile, a_ctx.Journal.Folder, RunsKept, a_ctx.Log);
	}

	// the run records a setup keeps (History shows as many): the window looks at every record once a second, and a program used
	// daily for a year would otherwise keep hundreds of folders and logs it never shows
	public const int RunsKept = 100;

	// all but the newest a_keep run records of this setup removed - never the running one, never one that did not finish (its
	// put-back still needs it), never one an undo still needs; returns the folders removed. A record that does not read may be one of this setup's newest, so
	// which ones are the newest is not known: nothing is removed
	public static List<string> PruneRunRecords(string a_runsDir, string a_setupFile, string? a_current, int a_keep, RunLog a_log)
	{
		var removed = new List<string>();
		var (runs, unread) = Journal.AllOrUnreadable(a_runsDir);
		if (unread is { } bad) {
			a_log.Warn($"old run records were not removed: the run record in \"{Path.GetFileName(bad.Folder)}\" could not be read ({bad.Why.Message})");
			return removed;
		}
		var mine = runs.Where(j => string.Equals(j.SetupFile, a_setupFile, StringComparison.OrdinalIgnoreCase)).ToList();
		// a run whose backup still stands can be undone, and only its record says how. It stays, and with it every later run that
		// an undo of it has to know of
		bool Standing(Journal a_j) => !a_j.Undone && RunUndo.LeftSomething(a_j);
		var undoable = mine.FindLastIndex(j => Standing(j) && Directory.Exists(j.BackupDir));
		foreach (var j in mine.Where((j, i) => i >= a_keep && !(i <= undoable && Standing(j)) && !j.Unfinished && (a_current == null || !Files.SamePath(j.Folder, a_current)))) {
			try {
				InGame.KeepTimes(a_runsDir, j);
				var d = new DirectoryInfo(j.Folder);
				foreach (var f in Files.Under(d.FullName).Where(f => f.IsReadOnly)) {
					f.IsReadOnly = false;
				}
				Files.DeleteDir(d.FullName);
				removed.Add(j.Folder);
			} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
				a_log.Warn($"an old run record could not be removed ({e.Message}): {j.Folder}");
			}
		}
		if (removed.Count > 0) {
			a_log.Detail($"{removed.Count} old run record(s) removed (the newest {a_keep} of this setup are kept)");
		}
		return removed;
	}

	// this setup's own run backups (by the run-folder name the runner gives them), newest first, with their size in bytes
	// (a_runsDir: the program's runs folder - with it, the backups made under an earlier name of the setup count too)
	public static List<(DirectoryInfo Dir, long Bytes)> BackupsOf(Setup a_setup, string? a_runsDir = null) =>
		BackupDirsOf(a_setup, a_runsDir == null ? null : Journal.All(a_runsDir)).Select(d => (d, Files.SizeOf(d.FullName))).ToList();

	// the same folders, newest first, without measuring them (pruning needs no sizes - a big LOD backup is never walked for it)
	// a_runs: the run records. A setup renamed since its last runs has backups under its older name, which no folder name ties to
	// it any more; each of its run records still names its own, and those in the setup's backup folder count as its own
	public static List<DirectoryInfo> BackupDirsOf(Setup a_setup, IEnumerable<Journal>? a_runs = null)
	{
		var root = a_setup.BackupDir;
		if (root == "" || !Directory.Exists(root)) {
			return [];
		}
		var own = new System.Text.RegularExpressions.Regex(@"^\d{4}-\d\d-\d\d \d\d-\d\d-\d\d " + System.Text.RegularExpressions.Regex.Escape(a_setup.Name) + "$");
		var dirs = new DirectoryInfo(root).GetDirectories().Where(d => own.IsMatch(d.Name)).ToList();
		foreach (var dir in (a_runs ?? []).Where(j => Files.SamePath(j.SetupFile, a_setup.File)).Select(DataRemoval.RunBackup).OfType<string>()) {
			if (Files.SamePath(Path.GetDirectoryName(dir) ?? "", root) && !dirs.Any(d => Files.SamePath(d.FullName, dir))) {
				dirs.Add(new DirectoryInfo(dir));
			}
		}
		return dirs.OrderByDescending(d => d.Name, StringComparer.Ordinal).ToList();
	}

	// all but the newest a_keep of this setup's run backups removed - never the running one (a_current) or one an unfinished run
	// still needs; returns the folders removed. Settings' "remove old backups now" calls it with the run lock held
	public static List<string> PruneBackupsOf(Setup a_setup, string a_runsDir, string? a_current, int a_keep, RunLog a_log)
	{
		var removed = new List<string>();
		if (a_keep <= 0) {
			return removed;
		}
		// a record that does not read may be the run whose backup an undo or a put-back still needs: nothing is removed. The
		// records are read once, and what stays is judged by that same read
		var (runs, unread) = Journal.AllOrUnreadable(a_runsDir);
		if (unread is { } bad) {
			a_log.Warn($"old run backups were not removed: the run record in \"{Path.GetFileName(bad.Folder)}\" could not be read ({bad.Why.Message})");
			return removed;
		}
		var needed = runs.Where(j => j.Unfinished && !string.IsNullOrWhiteSpace(j.BackupDir)).Select(j => Path.GetFullPath(j.BackupDir)).ToHashSet(StringComparer.OrdinalIgnoreCase);
		if (a_current != null) {
			needed.Add(Path.GetFullPath(a_current));
		}
		// the run an undo would take back: later runs that left nothing never push its backup out
		if (runs.Where(j => !j.Undone && RunUndo.LeftSomething(j) && !string.IsNullOrWhiteSpace(j.BackupDir) && string.Equals(j.SetupFile, a_setup.File, StringComparison.OrdinalIgnoreCase))
			    .OrderByDescending(j => j.Place).FirstOrDefault() is { } last) {
			needed.Add(Path.GetFullPath(last.BackupDir));
		}
		foreach (var d in BackupDirsOf(a_setup, runs).Skip(a_keep).Where(b => !needed.Contains(b.FullName))) {
			try {
				foreach (var f in Files.Under(d.FullName).Where(f => f.IsReadOnly)) {
					f.IsReadOnly = false;
				}
				Files.DeleteDir(d.FullName);
				removed.Add(d.FullName);
				a_log.Detail("an old run's backup removed (only the last " + a_keep + " are kept): " + d.Name);
			} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
				a_log.Warn($"an old run's backup could not be removed ({e.Message}): {d.FullName}");
			}
		}
		return removed;
	}

	// one step: run, put its parked output back if it did not finish, its built output switched on, the plugins placed
	static bool RunStep(RunContext a_ctx, Setup.StepEntry a_s)
	{
		var r = a_ctx.Journal.Step(a_s.Key)!;
		var step = StepRegistry.For(a_s.Key);
		a_ctx.Log.Say("");
		a_ctx.Log.Say($"=== {StepCatalog.Name(a_s.Key)} ===");
		a_ctx.Log.Simple($"{a_ctx.Journal.Steps.IndexOf(r) + 1}/{a_ctx.Journal.Steps.Count} {StepCatalog.Name(a_s.Key)} started");
		r.State = StepState.Running;
		r.Started ??= DateTime.Now;
		r.Activity = "starting";
		a_ctx.Journal.Save();
		Dictionary<string, DateTime>? overwriteBefore = null;
		var stepBegan = DateTime.UtcNow;
		List<string> learned = [];
		// (what a step takes is the time the PC was awake: a night asleep in the middle was the next run's "usually 9 h")
		var sw = AwakeClock.Begin();
		try {
			// inside the try: a folder of overwrite that cannot be listed fails this step like any other fault, with its record closed
			overwriteBefore = OverwriteFiles(a_ctx);
			OverwriteRecord.Write(a_ctx.Journal.Folder, a_s.Key, stepBegan, a_ctx.Mo2.OverwriteDir, overwriteBefore);
			a_ctx.Cancel.ThrowIfCancellationRequested();
			if (step == null) {
				throw new StepFailedException("this step is not available in this version");
			}
			learned = ToolSettings.Apply(a_ctx, a_s.Key);
			var ranFrom = DateTime.Now;
			step.Run(a_ctx, new StepSettings(a_s.Settings));
			// a note for the player, never what decides a step that has finished
			try {
				ToolSettings.CheckValues(a_ctx, a_s.Key, ranFrom);
			} catch (Exception e) when (e is not OperationCanceledException) {
				a_ctx.Log.Warn("the values the tool ran with could not be compared with the learned ones: " + Plain(e, a_ctx.Log));
			}
			StepKit.CloseTool(a_ctx, new StepSettings(a_s.Settings).Str("image"));
			foreach (var live in learned) {
				StepKit.PutFilesBack(a_ctx, live);
			}
			QuietGame.PutBack(a_ctx);
			// Every file the step changed only for its own run goes back now (a tool's settings pointed at this run, DynDOLOD's
			// preset): left to the run's end, a player who opened the tool hours into a run found it still set for the run. What
			// a step changed for good is settled by the step itself and stays. A file that will not go back yet is tried again at
			// the put-back, and said there
			StepKit.PutFilesBack(a_ctx);
		} catch (Exception e) {
			var stopped = e is OperationCanceledException;
			r.State = stopped ? StepState.Stopped : StepState.Failed;
			r.Note = PlainStep(e, a_ctx.Log);
			r.Ended = DateTime.Now;
			r.Activity = "";
			Crdw.StepEnded(a_ctx, false, Crdw.Writes(a_s.Key));
			a_ctx.AddWatchNotes();
			a_ctx.Journal.TrySave();
			a_ctx.Log.Error($"{StepCatalog.Name(a_s.Key)} {(stopped ? "STOPPED" : "FAILED")}: {r.Note}");
			var why = stopped ? null : ToolErrors.Explain(a_s.Key, r.Note);
			if (why != null) {
				a_ctx.Log.Warn($"what it means: {why.What} What to do: {why.Todo}{(why.Help != null ? " Help: " + why.Help : "")}");
			}
			foreach (var line in ToolErrors.Simple(StepCatalog.Name(a_s.Key), r.State, r.Note, why)) {
				a_ctx.Log.Simple(line, r.State == StepState.Stopped ? Level.Warn : Level.Error);
			}
			// a failure of the runner's own (no error the tool's help documents): what to do about it, with its code, in both logs
			if (!stopped && why == null && RunnerErrors.Find(r.Note) is { } own) {
				a_ctx.Log.Warn($"what to do: {own.Todo} [{own.Code}]");
				a_ctx.Log.Simple($"What to do: {own.Todo} [{own.Code}]", Level.Warn);
			}
			try {
				StepKit.CloseTool(a_ctx, new StepSettings(a_s.Settings).Str("image"));
				InGame.CloseGame(a_ctx);
			} catch (Exception e2) when (e2 is IOException or InvalidOperationException) {
				a_ctx.Log.Warn("could not close the tool: " + e2.Message);
			}
			PutBackParked(a_ctx, a_s.Key);
			StepKit.PutFilesBack(a_ctx);
			a_ctx.QuietFiles.Clear();
			a_ctx.NotBuiltInto.Clear();
			// overwrite could not even be listed before the step: nothing in it can be told as the step's, so nothing is moved
			if (overwriteBefore != null) {
				MoveNewOverwrite(a_ctx, overwriteBefore, stepBegan);
			}
			OverwriteRecord.Remove(a_ctx.Journal.Folder);
			return false;
		}
		// the step's output mod is this run's unless the step said it built nothing into it; what it switched on after it (SetAfter)
		// always is
		var set = new StepSettings(a_s.Settings);
		var single = set.OutputMod is { } om && !a_ctx.NotBuiltInto.Contains(om) ? om : null;
		// The mods the setup names as replaced by it are kept off with the new output, whichever tool made it. On record before that, a
		// fault after the tool's work would take the output out again and leave the old rival off too; one that built nothing replaces none
		var replaced = single == null && set.OutputMod != null ? [] : set.Replaces;
		a_ctx.NotBuiltInto.Clear();
		// All a finished step means - its outputs built, their old ones left in the backup, the mods it takes the place of off, the
		// step done - goes on record in the ONE write below. In two, a crash between them left a new output that no record called
		// this run's: never switched on, the old one never back, and the rival it takes the place of off as well.
		// The step is done from here, and on record as done BEFORE Mod Organizer is closed to tick its output: a Stop (or a
		// Mod Organizer that is busy) in those seconds ends the run with a step that finished - never one left "running" for
		// good - and the put-back ticks what it built
		// what the run's watch has to say about this step's game (a message it closed that the run does not know)
		a_ctx.AddWatchNotes();
		a_ctx.Journal.SaveWith(() => {
			var j = a_ctx.Journal;
			var built = new[] { single }.OfType<string>().Concat(a_ctx.PendingEnable).Distinct().ToList();
			j.Built.AddRange(built.Where(m => !j.Built.Contains(m)));
			foreach (var p in j.Parked.Where(p => !p.PutBack && (p.Step == a_s.Key || p.Mod == single || a_ctx.PendingEnable.Contains(p.Mod)))) {
				p.Replaced = true;
			}
			// (one that an earlier step replaced and this one has built anew is on again)
			j.Retire.RemoveAll(m => built.Contains(m, StringComparer.OrdinalIgnoreCase));
			j.Retire.AddRange(replaced.Except(j.Retire, StringComparer.OrdinalIgnoreCase).ToList());
			r.State = StepState.Done;
			r.Ended = DateTime.Now;
			r.AwakeSeconds = Math.Round(sw.Elapsed.TotalSeconds, 1);
			r.Activity = "";
			r.Progress = null;
			Crdw.StepEnded(a_ctx, true, Crdw.Writes(a_s.Key));
		});
		OverwriteRecord.Remove(a_ctx.Journal.Folder);
		Measure(a_ctx, r);
		a_ctx.Log.Say($"=== {StepCatalog.Name(a_s.Key)} done in {Times.Took(sw.Elapsed)} ===");
		a_ctx.Log.Simple($"{StepCatalog.Name(a_s.Key)} finished in {Times.Took(sw.Elapsed)}");
		ApplyAfter(a_ctx, a_ctx.Cancel);
		// a Mod Organizer kept open reads the lists in now, not only when the next tool starts through it: until then it holds
		// the old ones, and one click of the player's would have it save those over what this step switched. After the last tool, or
		// a stop asked for after this step, the run closes it next: neither ever fails on that answer
		if (GoesOn(a_ctx.Journal)) {
			a_ctx.Control.ReadBackInIfHeld(a_ctx.Cancel, true);
		}
		return true;
	}

	// whether the run goes on to another step after the one that just ended
	public static bool GoesOn(Journal a_j) => !Commands.StopAfterAsked(a_j) && a_j.Steps.Any(x => x.State == StepState.Pending);

	// How big the step's output came out, for the run's summary and for the next run's forecast of the room it needs. A note for
	// later, never what decides a step that has finished: a folder that will not list is simply not measured
	static void Measure(RunContext a_ctx, StepRecord a_r)
	{
		// (a step that built nothing into its mod has no size to tell: remembered as nothing, gigabytes left elsewhere would be
		// forecast as no room at all)
		if (a_r.Output is not { } mod || !a_ctx.Journal.Built.Concat(a_ctx.Journal.BuiltOff).Contains(mod, StringComparer.OrdinalIgnoreCase)) {
			return;
		}
		try {
			var dir = a_ctx.Mo2.ModDir(mod);
			a_r.OutputBytes = Files.SizeOf(dir);
			OutputSizes.Remember(a_ctx.Setup, dir, a_r.OutputBytes.Value);
			a_ctx.Journal.TrySave();
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) {
			a_ctx.Log.Detail($"{mod} was not measured ({e.Message})");
		}
	}

	// the run's summary at the end of its simple log, above the verdict (which stays its last line): what a player reads when
	// they come back to a run that ended
	static void SaySummary(RunContext a_ctx)
	{
		a_ctx.Log.Simple("");
		foreach (var (text, level) in RunSummary.Of(a_ctx.Journal).Marked()) {
			a_ctx.Log.Simple(text, level);
		}
		a_ctx.Log.Simple("");
	}

	// a_ct: what may end the wait for Mod Organizer to close - a step's Stop; nothing at the put-back, which a Stop has often just
	// asked for and must still tick what was built
	// a_only: the plugins the setup's places are given to (null: every one it names). A run that failed before it built any of them
	// leaves the player's own plugins where they are
	static void ApplyAfter(RunContext a_ctx, CancellationToken a_ct, HashSet<string>? a_only = null)
	{
		// What was asked is taken off the list before anything can fail (the read of the mod list just below can): a name left on
		// it would be switched on by the put-back's own pass, past its checks - an output whose files are still in the backup, or
		// an old output whose use was never carried out. What a step built is on record as built by now, and the put-back asks for
		// it again from that record
		var asked = a_ctx.PendingEnable.Distinct().ToList();
		a_ctx.PendingEnable.Clear();
		var st = a_ctx.Profile.States();
		var en = asked.Where(m => st.TryGetValue(m, out var f) && f != '+').ToList();
		var places = a_ctx.Setup.Placement.Where(r => a_only == null || a_only.Contains(r.Plugin)).ToList();
		if (en.Count > 0 || places.Count > 0) {
			a_ctx.Control.Close(null, a_ct);
		}
		if (en.Count > 0) {
			a_ctx.Log.Detail("new outputs switched on:");
			a_ctx.Profile.SetMods(en, [], a_ctx.Log);
			a_ctx.Profile.ActivatePlugins(en, a_ctx.Setup.PlaceAfter);
		}
		if (places.Count > 0) {
			var moved = a_ctx.Profile.PlacePlugins(places);
			a_ctx.Log.Detail("plugin placement: " + (moved.Count > 0 ? "updated " + string.Join(", ", moved) : "already where they go"));
		}
		BehindMasters(a_ctx, asked, a_ct);
	}

	static void BehindMasters(RunContext a_ctx, IEnumerable<string> a_mods, CancellationToken a_ct)
	{
		// A plugin built anew keeps the place its old one had - and may need one that stands further down by now (a mod installed
		// since). Mod Organizer moves it behind that one as it reads the lists; the tools that read them off the disk (EasyLod,
		// AnvilLOD) would meet it too early
		var behind = a_ctx.Profile.BehindTheirMasters(a_mods, () => a_ctx.Control.Close(null, a_ct));
		if (behind.Count > 0) {
			a_ctx.Log.Detail("moved behind the plugins they need: " + string.Join(", ", behind));
		}
	}

	// a step that did not finish: its parked old output goes back into its mod (what it half wrote goes to the backup)
	public static List<string> PutBackParked(RunContext a_ctx, string? a_step, Func<ParkRecord, bool>? a_only = null)
	{
		var failed = new List<string>();
		foreach (var p in a_ctx.Journal.Parked.Where(p => (a_step == null || p.Step == a_step) && (a_only == null || a_only(p)) && !p.Replaced && !p.PutBack && !p.Lost).Reverse()) {
			try {
				// A put-back whose beginning the record could not take (a full disk): the folder's own name says it instead, as a
				// rename needs no room. Without it the next try would take what this one brought back for the step's half-written
				// output, move it out again and find nothing left to put back
				var goingBack = p.To + " (going back)";
				if (Directory.Exists(goingBack)) {
					p.Returning = true;
				}
				// Its copy in the backup is not there. On a drive that is gone it may come back with the drive: not put back, and
				// asked again. In a backup that is there it was cleared away: nothing can bring it back
				var gone = !Directory.Exists(p.To) && !Directory.Exists(goingBack);
				if (gone && Path.GetPathRoot(Path.GetFullPath(p.To)) is { Length: > 0 } drive && !Directory.Exists(drive)) {
					throw new IOException($"the backup's drive {drive} is not there");
				}
				// a folder whose move into the backup failed half way: what still stands there is the player's own, never the
				// step's half-written output - the part that moved simply joins it again
				// (a mod whose park was cut off part way - Parking - is the same case: the rest of the player's old output)
				// (and a put-back that was cut off - Returning: the part of it that is back already)
				if (Directory.Exists(p.From) && (p.IsFolder ? p.Moved : !p.Parking) && !p.Returning) {
					var moved = Directory.EnumerateFileSystemEntries(p.From).Any(e => !Path.GetFileName(e).Equals("meta.ini", StringComparison.OrdinalIgnoreCase));
					if (moved) {
						// into a folder of its own: a put-back that is tried again (its record could not be written, then the
						// program died) takes what the first try brought back for half-written too, and in the same folder it would
						// write over what is kept there
						var half = StepKit.FreeFolder(Path.Combine(a_ctx.BackupFolder, "unfinished", p.Mod));
						Files.MoveContents(p.From, half, n => n.Equals("meta.ini", StringComparison.OrdinalIgnoreCase));
						// nothing in a mod folder is ever erased: what could not be moved stops the put-back, named
						var left = Directory.EnumerateFileSystemEntries(p.From).Where(e => !Path.GetFileName(e).Equals("meta.ini", StringComparison.OrdinalIgnoreCase)).ToList();
						if (left.Count > 0) {
							throw new IOException($"{left.Count} half-written file(s) could not be moved out, e.g. {Path.GetFileName(left[0])}");
						}
					}
				}
				if (gone && p.Returning) {
					// the last file had moved back before the record could say so
					p.PutBack = true;
					a_ctx.Journal.TrySave();
					continue;
				}
				if (gone) {
					// never said as "put back", never ticked holding nothing (PutBack keeps it off), and never counted as still
					// out either - that would keep every later put-back from ending
					p.Lost = true;
					var lost = p.IsFolder ? $"{p.Mod}: what stood there before the run is no longer in this run's backup ({p.To}), so it could not be put back"
						: $"{p.Mod}: its old output is no longer in this run's backup ({p.To}), so it could not be put back - the mod is left switched off";
					a_ctx.Journal.Notes.Add(lost);
					a_ctx.Journal.TrySave();
					a_ctx.Log.Error(lost);
					a_ctx.Log.Simple("Note: " + lost, Level.Error);
					continue;
				}
				p.Returning = true;
				if (!a_ctx.Journal.TrySave() && Directory.Exists(p.To) && !Directory.Exists(goingBack)) {
					try {
						Files.MoveDirectory(p.To, goingBack);
					} catch (Exception) {
						// neither can say it: nothing is moved, and the put-back stays on offer
						p.Returning = false;
						throw;
					}
				}
				foreach (var there in new[] { p.To, goingBack }.Where(Directory.Exists)) {
					Files.MoveContents(there, p.From);
				}
				p.PutBack = true;
				// the move is made: a record the disk refuses right now is not a put-back that failed
				// (the folder that says so goes only once the record does)
				if (a_ctx.Journal.TrySave() && Directory.Exists(goingBack) && Files.CountFiles(goingBack) == 0) {
					try {
						Files.DeleteDir(goingBack);
					} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
						// (an empty folder in the backup: it goes with it)
					}
				}
				a_ctx.Log.Detail($"{p.Mod}: its old output put back");
			} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
				failed.Add(p.Mod);
				a_ctx.Log.Error($"{p.Mod}: its old output could NOT be put back ({e.Message}) - it is in {p.To}");
			}
		}
		return failed;
	}

	// an old output that was no longer in the backup is not "back as it was": named behind the verdict
	static string WithLost(string a_verdict, Journal a_j)
	{
		var lost = a_j.Parked.Where(p => p.Lost && !p.IsFolder).Select(p => p.Mod).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
		var folders = a_j.Parked.Where(p => p.Lost && p.IsFolder).Select(p => p.Mod).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
		a_verdict = lost.Count == 0 ? a_verdict : Reasons.Of(lost.Count == 1 ? Verdicts.LostOne : Verdicts.LostMany, a_verdict, string.Join(", ", lost));
		return folders.Count == 0 ? a_verdict : Reasons.Of(Verdicts.LostFolders, a_verdict, string.Join(", ", folders));
	}

	// the order files back as they were before the run, then this run's outputs on, the replaced mods off, the plugins placed
	static RunOutcome Finish(RunContext a_ctx, Dictionary<string, byte[]>? a_snap, RunState a_state, string? a_why = null)
	{
		var j = a_ctx.Journal;
		// the put-back comes first: a record the disk will not take right now is said, and never what leaves a profile half switched
		void Keep()
		{
			if (!j.TrySave()) {
				a_ctx.Log.Warn("the run's record could not be written just now (is the disk full?) - the put-back goes on");
			}
		}
		var next = j.Steps.FirstOrDefault(r => r.State == StepState.Pending);
		foreach (var r in j.Steps.Where(r => r.State == StepState.Pending)) {
			r.State = StepState.Skipped;
		}
		// a step still on record as running was cut off between its own beginning and its own ending (the run stopped while Mod
		// Organizer closed around it): closed here, never left "running" in the history for good
		foreach (var r in j.Steps.Where(r => r.State == StepState.Running)) {
			r.State = a_ctx.Cancel.IsCancellationRequested ? StepState.Stopped : StepState.Failed;
			r.Ended ??= DateTime.Now;
			r.Activity = "";
			r.Progress = null;
			if (r.Note == "") {
				r.Note = a_why ?? "";
			}
		}
		var notBack = PutBackParked(a_ctx, null);
		var filesNotBack = StepKit.PutFilesBack(a_ctx);
		if (notBack.Count > 0 || filesNotBack.Count > 0) {
			// a mod whose old output could not come back is kept OFF (never ticked half empty, PutBack) and Restore stays on offer
			j.NeedsRestore = true;
			Keep();
		}
		try {
			PutBack(a_ctx, a_snap, a_state == RunState.Finished);
		} catch (Exception e) {
			j.State = RunState.Failed;
			j.NeedsRestore = true;
			j.UnansweredStartAt = a_ctx.Control.UnansweredSince;
			j.Verdict = Reasons.Of(Verdicts.NotBack, Plain(e, a_ctx.Log));
			Keep();
			a_ctx.Log.Error(j.Verdict);
			a_ctx.Log.Simple("Stopped: " + j.Verdict, Level.Error);
			return new RunOutcome(j.State, j.Verdict, j.Folder);
		}
		if (notBack.Count > 0 || filesNotBack.Count > 0 || a_ctx.LinesLeft.Count > 0 || a_ctx.MarksLeft.Count > 0) {
			// the run did not end cleanly, whatever its steps did: said so, never "finished" or "back as it was" - also when
			// only a line the run wrote into the mod list could not be taken out again (the put-back tries that again)
			j.State = RunState.Failed;
			j.NeedsRestore = true;
			j.Ended = DateTime.Now;
			j.Verdict = Reasons.Of(Verdicts.BackExcept, string.Join(", ", notBack.Concat(filesNotBack.Select(Path.GetFileName)).OfType<string>().Concat(LinesLeftWords(a_ctx.LinesLeft)).Concat(MarksLeftWords(a_ctx.MarksLeft))) +
				(notBack.Count > 0 || filesNotBack.Count > 0 ? " (kept off / in the backup)" : ""));
			Keep();
			a_ctx.Log.Error(j.Verdict);
			a_ctx.Log.Simple("Stopped: " + j.Verdict, Level.Error);
			return new RunOutcome(j.State, j.Verdict, j.Folder);
		}
		var failed = j.Steps.FirstOrDefault(r => r.State is StepState.Failed or StepState.Stopped);
		// stopped between two steps: said as after the last one that finished, never "at the start" of a run that built things
		var after = j.Steps.LastOrDefault(r => r.State == StepState.Done)?.Name;
		// a step's note may open with the step's name, which the verdict has just said
		var note = failed?.Note;
		if (note != null && note.StartsWith(failed!.Name + ": ", StringComparison.Ordinal)) {
			note = note[(failed.Name.Length + 2)..];
		}
		j.State = a_state == RunState.Finished ? RunState.Running : a_state;
		j.Verdict = a_state switch {
			RunState.Finished => "",
			RunState.Stopped when a_why != null => WithLost(a_why, j),
			RunState.Stopped when (failed ?? next) is { } from => Reasons.Of(Verdicts.CarryOn, WithLost(Verdicts.Stopped(failed?.Name, after, null), j), from.Name),
			RunState.Stopped => WithLost(Verdicts.Stopped(failed?.Name, after, null), j),
			_ => WithLost(Verdicts.Stopped(failed?.Name, after, string.IsNullOrEmpty(note) ? a_why : note), j),
		};
		if (a_state != RunState.Finished) {
			SaySaves(a_ctx);
			j.Ended = DateTime.Now;
			SaySummary(a_ctx);
			a_ctx.Log.Say(j.Verdict);
			a_ctx.Log.Simple((a_state == RunState.Stopped ? "Stopped: " : "Failed: ") + j.Verdict, a_state == RunState.Stopped ? Level.Warn : Level.Error);
			// a failed or stopped run's backups are pruned too (they piled up until the next finished run);
			// a folder an unfinished run still names is never touched
			Keep();
			PruneBackups(a_ctx);
		} else {
			// finished and still at its last chores, in one write: the window never sees a finished run that has no verdict yet
			j.State = RunState.Finished;
			j.FinishingUp = true;
		}
		Keep();
		return new RunOutcome(j.State, j.Verdict, j.Folder);
	}

	// the player's own changes laid back over a put-back's order files: their mods ticked / unticked (a mod they installed gets its
	// line), the plugins of a mod they ticked as they had them where they had chosen (else ticked, as Mod Organizer does), and the
	// plugins of a mod they unticked off unless another ticked mod still provides them
	public static void ReapplyTheirs(RunContext a_ctx, IReadOnlyDictionary<string, char> a_theirs, IReadOnlyDictionary<string, bool> a_marks)
	{
		var now = a_ctx.Profile.States();
		foreach (var m in a_theirs.Keys.Where(m => !now.ContainsKey(m) && Directory.Exists(a_ctx.Mo2.ModDir(m)))) {
			a_ctx.Profile.EnsureMod(m, a_ctx.Log);
		}
		var listed = a_ctx.Profile.States();
		var on = a_theirs.Where(p => p.Value == '+' && listed.ContainsKey(p.Key)).Select(p => p.Key).ToList();
		var off = a_theirs.Where(p => p.Value == '-' && listed.ContainsKey(p.Key)).Select(p => p.Key).ToList();
		a_ctx.Profile.SetMods(on, off, a_ctx.Log);
		a_ctx.Profile.ActivatePlugins(on);
		var theirPlugins = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		var unread = new List<string>();
		foreach (var m in on) {
			if (Plugins.TryInMod(a_ctx.Mo2.ModDir(m), out var names)) {
				theirPlugins.UnionWith(names);
			} else {
				unread.Add(m);
			}
		}
		if (unread.Count > 0) {
			// A ticked mod whose folder would not be read: its plugins are not known, and their marks are never dropped for it.
			// Every mark of the player's that no other ticked mod's plugin explains is set as they had it, and the log says so
			var others = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			foreach (var m in a_ctx.Profile.States().Where(p => p.Value == '+' && !unread.Contains(p.Key, StringComparer.OrdinalIgnoreCase)).Select(p => p.Key)) {
				if (Plugins.TryInMod(a_ctx.Mo2.ModDir(m), out var names)) {
					others.UnionWith(names);
				}
			}
			theirPlugins.UnionWith(a_marks.Keys.Where(k => !others.Contains(k)));
			foreach (var m in unread.Where(m => !a_ctx.MarksLeft.Contains(m, StringComparer.OrdinalIgnoreCase))) {
				a_ctx.MarksLeft.Add(m);
			}
			a_ctx.Log.Warn($"the folder of {string.Join(", ", unread)} could not be read: the plugins ticked or unticked by hand that no other mod holds are set as they were - the put-back stays on offer until it can read them");
		}
		a_ctx.Profile.SetPluginMarks(a_marks.Where(p => theirPlugins.Contains(p.Key)).ToDictionary(p => p.Key, p => p.Value, StringComparer.OrdinalIgnoreCase));
		a_ctx.Profile.DeactivatePlugins(off, true);
	}

	// What the player changed during the run - a_theirs, their mods switched, and their plugin ticks as they are now - kept
	// before a put-back's order files go back (the run's own or a step's), so a put-back that is cut off after its lists went
	// back, or cannot set every tick (a mod's folder did not read), is tried again with what the player had. What is read now
	// wins; what was kept before fills only what is no longer there to read (a switch or a plugin line the lists lost when they
	// went back), so a change the player made since is never undone by an older one. Kept in the run's record; when the disk
	// refuses it twice, in a file of its own in the run's backup folder (often another disk). Each keeping carries its time, and
	// the newer of the two places is the one read. When neither place takes it, the put-back stops before the order files go
	// back (a refusal, the put-back on offer): the player's changes are never held in memory alone
	//
	// a_snap: the lists this put-back puts back. After one that was cut off between its lists going back and the player's
	// changes being set again, a tick read now that equals the tick those lists hold is theirs (the restore's), not the
	// player's: the tick kept before it stands. One that differs is a change the player made since, and wins
	public static TheirsKept KeepTheirs(RunContext a_ctx, IReadOnlyDictionary<string, char> a_theirs, IReadOnlyDictionary<string, byte[]>? a_snap = null)
	{
		var keptFile = Path.Combine(a_ctx.BackupFolder, TheirsFile);
		var older = KeptTheirs(a_ctx);
		var restored = older != null && a_snap != null ? Profile.MarksOf(a_snap) : null;
		var kept = new TheirsKept { At = DateTime.UtcNow };
		foreach (var (mod, state) in older?.Mods ?? []) {
			kept.Mods[mod] = state;
		}
		foreach (var (mod, state) in a_theirs) {
			kept.Mods[mod] = state;
		}
		foreach (var (plugin, on) in older?.Marks ?? []) {
			kept.Marks[plugin] = on;
		}
		foreach (var (plugin, on) in a_ctx.Profile.PluginMarks()) {
			if (restored != null && restored.TryGetValue(plugin, out var back) && back == on && older!.Marks.ContainsKey(plugin)) {
				continue;
			}
			kept.Marks[plugin] = on;
		}
		a_ctx.Journal.Theirs = kept;
		if (a_ctx.Journal.TrySave() || a_ctx.Journal.TrySave()) {
			return kept;
		}
		try {
			Directory.CreateDirectory(a_ctx.BackupFolder);
			Files.WriteAtomic(keptFile, System.Text.Json.JsonSerializer.Serialize(kept));
			a_ctx.Log.Warn($"the run's record could not be written just now (is the disk full?) - what was changed in Mod Organizer is kept in {keptFile} instead");
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			// held only in memory, the player's changes would be lost to a crash between the lists going back and their being set
			// again: the lists stay as they are now, the player's changes in them, and the put-back stays on offer
			throw new IOException("what was changed in Mod Organizer during the run could not be kept anywhere - neither the run's record nor its backup folder takes a write " +
				$"(is the disk full?), so the profile is not put back now and keeps those changes; put it back once the disk has room ({e.Message})", e);
		}
		return kept;
	}

	// the file in a run's backup folder that holds what the player changed when its record would not take it
	const string TheirsFile = "changes made during the run.json";

	// What an earlier put-back kept of the player's changes: the newer of the record's and the backup folder's. A file that is
	// there but does not read may hold the newer of the two: the put-back stops before anything is written (the file and the
	// record kept as they are, the put-back on offer) - never read as none, which would let it go with what it held
	static TheirsKept? KeptTheirs(RunContext a_ctx)
	{
		TheirsKept? inFile = null;
		var file = Path.Combine(a_ctx.BackupFolder, TheirsFile);
		// opened, never first asked whether it is there: a look that cannot see the file (no access, a disk error) answers
		// "not there" just as an absent one does. Only a file or folder that is truly not there is none
		try {
			inFile = System.Text.Json.JsonSerializer.Deserialize<TheirsKept>(Files.DecodeText(Files.ReadPatiently(file))) ?? throw new System.Text.Json.JsonException("it holds nothing");
		} catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException) {
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Text.Json.JsonException) {
			throw new IOException($"the file that keeps what was changed in Mod Organizer during the run ({file}) could not be read ({e.Message}) - " +
				"the profile is not put back now and keeps those changes; put it back once that file can be read", e);
		}
		var inRecord = a_ctx.Journal.Theirs;
		return inRecord == null ? inFile : inFile == null || inRecord.At >= inFile.At ? inRecord : inFile;
	}

	// A run cut off while the open Mod Organizer kept its ticks and read its lists in: a change of the player's that read-in took
	// back out is in no list any more, only in the companion's copy - and nothing else is read off a run that kept Mod
	// Organizer open. A mod that stands otherwise in the copy than the run had left it, and than it was before the run, is the
	// player's change: it goes with what an earlier put-back kept, and is set again like that. -> the newest copy's plugin ticks
	static Dictionary<string, bool> TakeInKept(RunContext a_ctx, Dictionary<string, byte[]> a_snap)
	{
		var plugins = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
		// (the newest first: an older one adds only what a newer one does not name)
		var copies = a_ctx.Journal.KeepsAsked.AsEnumerable().Reverse().Select(id => Companion.KeptCopy(a_ctx.Mo2, id)).OfType<string>().ToList();
		if (copies.Count == 0) {
			return plugins;
		}
		// (cut off before the run had taken its picture of the lists: it had switched nothing, so they are compared as they stand)
		var switched = a_snap.Count > 0;
		if ((switched ? a_ctx.Profile.ReadOurs() : a_ctx.Profile.States()) is not { } ours) {
			a_ctx.Log.Warn($"the run was cut off while Mod Organizer read its lists in, and what the run had switched by then is not known: compare the ticks in Mod Organizer with the copy it kept ({string.Join(", ", copies)})");
			return plugins;
		}
		var before = switched ? Profile.StatesOf(a_snap) : ours;
		var kept = KeptTheirs(a_ctx) ?? new TheirsKept();
		var named = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		foreach (var copy in copies) {
			Dictionary<string, bool> held;
			try {
				held = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, bool>>(Files.ReadSharedText(copy)) ?? throw new System.Text.Json.JsonException("it holds nothing");
			} catch (Exception e) when (e is System.Text.Json.JsonException or IOException or UnauthorizedAccessException) {
				a_ctx.Log.Warn($"the ticks Mod Organizer kept when the run was cut off could not be read ({copy}: {e.Message}) - look at the last changes made in it before that");
				continue;
			}
			// A copy marked put back: Mod Organizer held these ticks again. A list it has saved since is the player's last word, and
			// the copy counts only where that list says the same
			var saved = Path.GetFileNameWithoutExtension(copy).EndsWith(" back", StringComparison.Ordinal) &&
				File.GetLastWriteTimeUtc(a_ctx.Profile.ModList) > File.GetLastWriteTimeUtc(copy);
			var (stand, ticks) = saved ? (a_ctx.Profile.States(), a_ctx.Profile.PluginMarks()) : (null, null);
			a_ctx.Log.Detail($"the run was cut off while Mod Organizer read its lists in: its ticks from just before are read from {copy}");
			foreach (var (key, on) in held) {
				if (key.StartsWith("mod ", StringComparison.Ordinal)) {
					var mod = key["mod ".Length..];
					// (a fixed entry of Mod Organizer's, '*', is never switched)
					bool Same(Dictionary<string, char> a_list) => a_list.TryGetValue(mod, out var c) ? c == '*' || c == '+' == on : !on;
					if (named.Add(mod) && !Same(ours) && !Same(before) && (stand == null || Same(stand))) {
						kept.Mods.TryAdd(mod, on ? '+' : '-');
					}
				} else if (key.StartsWith("plugin ", StringComparison.Ordinal)) {
					var plugin = key["plugin ".Length..];
					plugins.TryAdd(plugin, ticks != null && ticks.TryGetValue(plugin, out var tick) ? tick : on);
				}
			}
		}
		if (kept.Mods.Count > 0) {
			foreach (var (plugin, on) in plugins) {
				kept.Marks.TryAdd(plugin, on);
			}
			kept.At = DateTime.UtcNow;
			a_ctx.Journal.Theirs = kept;
			_ = a_ctx.Journal.TrySave() || a_ctx.Journal.TrySave();
			if (!switched) {
				// (with no lists to put back, the put-back sets nothing again: done here)
				a_ctx.Log.Warn($"{kept.Mods.Count} mod(s) were changed in Mod Organizer just before the run was cut off - set again: " +
					string.Join(", ", kept.Mods.Select(p => (p.Value == '+' ? "on " : "off ") + p.Key)));
				ReapplyTheirs(a_ctx, kept.Mods, kept.Marks);
				if (a_ctx.MarksLeft.Count == 0) {
					LetGoOfTheirs(a_ctx);
				}
			}
		}
		return plugins;
	}

	// a put-back sets no plugin's tick by itself (only those of a mod the player switched): the ones that copy held otherwise
	// than before the run and than now are named
	static void NamePluginsNotSet(RunContext a_ctx, Dictionary<string, bool> a_held, Dictionary<string, bool> a_before)
	{
		var now = a_ctx.Profile.PluginMarks();
		var left = a_held.Where(p => a_before.TryGetValue(p.Key, out var was) && was != p.Value && now.TryGetValue(p.Key, out var tick) && tick != p.Value)
			.Select(p => (p.Value ? "on " : "off ") + p.Key).Order(StringComparer.OrdinalIgnoreCase).ToList();
		if (left.Count > 0) {
			a_ctx.Log.Warn($"{left.Count} plugin tick(s) changed in Mod Organizer just before the run was cut off are as they were before the run: {string.Join(", ", left.Take(20))}{(left.Count > 20 ? ", ..." : "")} - set them again in Mod Organizer if they were meant to stay");
		}
	}

	// what the player changed is all set again: the record lets go of it, and so does the backup folder's file
	public static void LetGoOfTheirs(RunContext a_ctx)
	{
		a_ctx.Journal.Theirs = null;
		Files.TryDelete(Path.Combine(a_ctx.BackupFolder, TheirsFile));
	}

	static bool Same(Dictionary<string, char> a_was, KeyValuePair<string, char> a_now) => a_was.TryGetValue(a_now.Key, out var c) && c == a_now.Value;

	// a_finished: the run came to its end. One that did not leaves every plugin it built nothing of where the player has it
	public static void PutBack(RunContext a_ctx, Dictionary<string, byte[]>? a_snap, bool a_finished = false)
	{
		// the run is over: Mod Organizer closes as after any run
		a_ctx.Control.CompanionOn = false;
		a_ctx.Control.Close();
		// (also after a run cut off before it had saved the lists, which has none to put back)
		Files.DropHalfWritten(a_ctx.Profile.Dir);
		a_ctx.Profile.Mend(a_ctx.Log, a_snap);
		// what the player changed in Mod Organizer while the run went on (a mod ticked, unticked or installed) is kept, never
		// undone by the put-back - except on the mods this run owns (its outputs and the mods it replaces), which it decides
		var own = a_ctx.Journal.Added.Concat(a_ctx.Journal.Built).Concat(a_ctx.Journal.BuiltOff).Concat(a_ctx.Journal.Retire).Concat(a_ctx.Journal.ParkedMods)
			.Concat(a_ctx.Journal.UsedOld.Select(u => u.Mod)).ToHashSet(StringComparer.OrdinalIgnoreCase);
		// (and not one that stands as it is put back to anyway: a put-back stopped between the mod list and the plugin list - one
		// of them held open - leaves every mod the run had switched like that, and each would read as switched by the player)
		var cutOff = KeptTheirs(a_ctx);
		var was = a_snap == null ? [] : Profile.StatesOf(a_snap);
		var theirs = a_ctx.Profile.ChangedByOthers().Where(p => !own.Contains(p.Key) && (Kept(p.Key) || !Same(was, p))).ToDictionary(p => p.Key, p => p.Value, StringComparer.OrdinalIgnoreCase);
		bool Kept(string a_mod) => cutOff?.Mods.Keys.Contains(a_mod, StringComparer.OrdinalIgnoreCase) == true;
		// a put-back cut off after its lists went back (the program stopped) left the player's switches out of them: what it had
		// kept comes back with them - what the player has changed since wins
		if (cutOff != null) {
			foreach (var (mod, state) in cutOff.Mods.Where(p => !own.Contains(p.Key))) {
				theirs.TryAdd(mod, state);
			}
		}
		if (a_snap != null && a_snap.Count > 0) {
			a_ctx.Log.Say("the profile as it was before the run, with this run's finished outputs on:");
			// The mods the run had switched off come back on, and what it built with them: the game now finds other files than
			// at its last start in this run. A list of them made before this is old again (the final save, which starts the
			// game after this, makes it anew).
			if (a_ctx.Journal.SwitchedOff || a_ctx.Journal.Built.Count > 0) {
				++a_ctx.Journal.FilesChanged;
			}
			foreach (var a in a_ctx.Journal.Added) {
				a_ctx.Profile.Added.Add(a);
			}
			// an old output the run gave its line in the mod list and switched on keeps that line; one whose use was never
			// carried out loses it with the order files going back - the list is then as it was before the run
			foreach (var u in a_ctx.Journal.UsedOld.Where(u => u.Done && u.Listed)) {
				a_ctx.Profile.Added.Add(u.Mod);
			}
			// an output built into and left switched off keeps its line (unticked) like one the run made
			foreach (var m in a_ctx.Journal.BuiltOff) {
				a_ctx.Profile.Added.Add(m);
			}
			var before = was;
			// a mod the player installed during the run keeps its line (its state is set again below)
			foreach (var m in theirs.Keys.Where(m => !before.ContainsKey(m))) {
				a_ctx.Profile.Added.Add(m);
			}
			// what the player changed, kept in the run's record before the order files go back
			a_ctx.MarksLeft.Clear();
			var marks = theirs.Count == 0 ? [] : KeepTheirs(a_ctx, theirs, a_snap).Marks;
			// (the player's own mods first, while the list still holds their switches: these are kept on record by now, so a
			// cut-off on either side of the lists' going back reads right - noted after it, the state just put back would read as a
			// newer change of theirs at the next try)
			a_ctx.Profile.Expect(before.Where(p => theirs.ContainsKey(p.Key)).ToDictionary(p => p.Key, p => p.Value, StringComparer.OrdinalIgnoreCase));
			a_ctx.Profile.Restore(a_snap);
			// What the run expects the list to say is the state before it from here on, and the player's own switches laid back
			// over it are no part of that: an undo weeks later reads the difference as theirs. Left as the run's last switch had
			// it, a mod that was off for the tools alone would read as switched on by the player, and one the player did switch as
			// the run's own - an undo would then take it back
			a_ctx.Profile.Expect(before);
			if (theirs.Count > 0) {
				a_ctx.Log.Warn($"{theirs.Count} mod(s) were changed in Mod Organizer during the run - kept as they are: " +
					string.Join(", ", theirs.Select(p => (p.Value == '+' ? "on " : "off ") + p.Key)));
				var expected = a_ctx.Profile.OursNow();
				ReapplyTheirs(a_ctx, theirs, marks);
				a_ctx.Profile.OursBack(expected);
			}
			if (a_ctx.MarksLeft.Count == 0) {
				LetGoOfTheirs(a_ctx);
			}
		}
		// an output left empty (its step failed, was stopped, or never ran) never stays in the mod list - one the run made: a
		// folder that was there before the run stays where it is, empty or not, and only loses its new line (below)
		// (it stays on record as one the run added: the saved mod list holds its line, and is laid back again by a put-back that is
		// tried once more and by an undo - struck off the record here, that line would then stand for a mod there is no more)
		foreach (var a in a_ctx.Journal.Added.Where(a => !WasThere(a_ctx.Journal, a)).ToList()) {
			try {
				a_ctx.Profile.TakeOutEmptyOutput(a, a_ctx.BackupFolder, a_ctx.Log);
			} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
				a_ctx.Log.Warn($"{a}: is empty but could not be taken out ({e.Message})");
			}
		}
		a_ctx.LinesLeft.Clear();
		a_ctx.LinesLeft.AddRange(UnlistWhatTheRunOnlyListed(a_ctx.Profile, a_ctx.Journal, a_ctx.Log));
		// the order files are back: a record the disk refuses right now must not be what stops the outputs being ticked
		if (!a_ctx.Journal.TrySave()) {
			a_ctx.Log.Warn("the run's record could not be written just now (is the disk full?) - the put-back goes on");
		}
		var st = a_ctx.Profile.States();
		// replaced by this run for good, or its old output not back in it: still in the backup (off only while it is out), or
		// lost from it (a mod never goes on holding nothing)
		// (a folder's record carries a label, which may read like some mod's name and is never taken for one)
		var retire = a_ctx.Journal.Retire.Concat(a_ctx.Journal.Parked.Where(p => !p.Replaced && !p.PutBack && !p.IsFolder).Select(p => p.Mod))
			.Distinct(StringComparer.OrdinalIgnoreCase).Where(st.ContainsKey).ToList();
		if (retire.Count > 0) {
			a_ctx.Log.Detail("kept off (replaced by this run, or its old output not back in it): " + string.Join(", ", retire));
			a_ctx.Profile.SetMods([], retire, a_ctx.Log);
			// (an old output and the one that replaces it hold plugins of the same names: those of the new one stay ticked)
			a_ctx.Profile.DeactivatePlugins(retire, true);
		}
		// a mod whose old output is not back in it is not switched on again a line later because an earlier step of this run had
		// built it once
		var stillOut = a_ctx.Journal.Parked.Where(p => !p.Replaced && !p.PutBack && !p.IsFolder).Select(p => p.Mod).ToHashSet(StringComparer.OrdinalIgnoreCase);
		// only what passes the checks here is switched on by the put-back: whatever a step had asked for and never got is
		// either on record as built (asked for again below) or was never the run's to switch on
		a_ctx.PendingEnable.Clear();
		var byName = StringComparer.OrdinalIgnoreCase;
		// (and never a mod kept off just above: one a later step replaced for good stays off, also when the run had built it or
		// switched it on as an old output before that step)
		var built = a_ctx.Journal.Built.Where(m => st.ContainsKey(m) && !stillOut.Contains(m) && !retire.Contains(m, byName)).Distinct(byName).ToList();
		// An old output the run had switched back on at its step's place is the player's choice for this setup: on, like what
		// was built. Not one the run was only about to switch on (a Stop while Mod Organizer closed for it): that one stays
		// as the order files of before the run have it. And not one whose files a later step moved into the backup and could
		// not bring back (two steps can share an output mod): a mod never goes on holding nothing - a later put-back
		// switches it on once its files are back
		var used = a_ctx.Journal.UsedOld.Where(u => u.Done).Select(u => u.Mod).Where(m => st.ContainsKey(m) && !stillOut.Contains(m) && !retire.Contains(m, byName) && !built.Contains(m, byName))
			.Distinct(byName).ToList();
		// ... and only one whose plugins find every master in the profile this put-back leaves. What the player switched in
		// Mod Organizer during the run is kept (above): a master's mod they unticked meanwhile stays off, and the old output
		// that needs it is then left off too and named - left on, the game would not start, not for the final save either.
		// The profile as it stands once the mods kept off above are off (read again: a master in one of them is not there),
		// with the plugins ticked as they are now. A master counts when its plugin is ticked now, or when it is one of those
		// this put-back ticks below (what it switches on, and an old output whose line the run itself had put into the list).
		// (One that goes may be what another one needs: looked at until nothing more goes)
		var listedByRun = a_ctx.Journal.UsedOld.Where(u => u.Done && u.Listed).Select(u => u.Mod).ToHashSet(byName);
		var final = a_ctx.Profile.States();
		var active = a_ctx.Profile.ActivePlugins();
		for (var again = true; again;) {
			again = false;
			foreach (var m in used.ToList()) {
				var ticks = built.Concat(used).Where(o => !final.TryGetValue(o, out var f) || f != '+' || listedByRun.Contains(o)).ToList();
				// (a mod that came back switched on keeps its ticks as they were: a master of its own counts only while ticked)
				if (OldOutput.MasterNotOn(a_ctx.Mo2, final, active, m, ticks, ticks.Contains(m, byName)) is not { } miss) {
					continue;
				}
				used.Remove(m);
				again = true;
				if (final.TryGetValue(m, out var f) && f == '+') {
					// (its line came back switched on: one the run itself had put into the mod list)
					a_ctx.Profile.SetMods([], [m], a_ctx.Log);
					active = [.. active.Except(a_ctx.Profile.DeactivatePlugins([m], true), byName)];
				}
				final[m] = '-';
				var left = $"the old output \"{m}\" is left switched off: its {miss.Plugin} needs {miss.Master}, and no mod that is switched on holds it now (one switched off in Mod Organizer during the run?) - " +
					$"switch that mod on again and then \"{m}\", or build it again";
				a_ctx.Log.Warn(left);
				if (!a_ctx.Journal.Notes.Contains(left)) {
					a_ctx.Journal.Notes.Add(left);
				}
			}
		}
		// What comes on, in ONE pass and in master order - a plugin that another of them needs gets its place in the plugin
		// lists first, whichever way its mod's line came back: switched on already (an old output whose line the run itself
		// had put into the mod list - the lists of before the run hold none of its plugins), or still off (what was built,
		// and an old output that was listed and off). In two passes a master could end up listed after the plugin that
		// needs it. (A mod that came back on with its plugins in the lists keeps them as the player had them.)
		var on = OldOutput.ModsInMasterOrder(a_ctx.Mo2, [.. built, .. used]);
		var switchOn = on.Where(m => final[m] != '+').ToList();
		var tick = on.Where(m => final[m] != '+' || listedByRun.Contains(m)).ToList();
		if (switchOn.Count > 0 || tick.Count > 0) {
			// a Mod Organizer that came up since this put-back began is closed first. A Stop is often why the put-back
			// runs: it never ends this wait
			a_ctx.Control.Close(null, CancellationToken.None);
		}
		if (switchOn.Count > 0) {
			a_ctx.Log.Detail("new outputs switched on:");
			a_ctx.Profile.SetMods(switchOn, [], a_ctx.Log);
		}
		if (tick.Count > 0) {
			a_ctx.Profile.ActivatePlugins(tick, a_ctx.Setup.PlaceAfter);
		}
		// (the setup's own plugin places; a Stop is often why this put-back runs: it never ends the wait for Mod Organizer here)
		ApplyAfter(a_ctx, CancellationToken.None, a_finished ? null : on.SelectMany(m => Plugins.InMod(a_ctx.Mo2.ModDir(m))).ToHashSet(StringComparer.OrdinalIgnoreCase));
		BehindMasters(a_ctx, on, CancellationToken.None);
		LeaveOffWhatNeeds(a_ctx, [.. a_ctx.Journal.Retire.Where(m => was.TryGetValue(m, out var f) && f == '+').Distinct(byName)]);
		a_ctx.Control.HandBack();
	}

	// A mod of the player's that needs a plugin of one this run replaced for good: left on, the game would not start. It stays off, and that is
	// said (the undo of the run brings both back). Looked at once everything else is on - the run's own output may hold that very plugin
	static void LeaveOffWhatNeeds(RunContext a_ctx, List<string> a_retired)
	{
		if (a_retired.Count == 0) {
			return;
		}
		var now = a_ctx.Profile.States();
		// (as if they were still on, to see who would miss them)
		foreach (var m in a_retired) {
			now[m] = '+';
		}
		var without = Profile.DependentsOf(a_ctx.Mo2, now, a_retired);
		if (without.Count == 0) {
			return;
		}
		a_ctx.Control.Close(null, CancellationToken.None);
		a_ctx.Profile.SetMods([], [.. without.Keys], a_ctx.Log);
		a_ctx.Profile.DeactivatePlugins(without.Keys, true);
		foreach (var (mod, why) in without) {
			var said = $"\"{mod}\" is left switched off: {why}, which this run replaced - the game would not start with it. Undo brings both back";
			a_ctx.Log.Warn(said);
			if (!a_ctx.Journal.Notes.Contains(said)) {
				a_ctx.Journal.Notes.Add(said);
			}
		}
		a_ctx.Journal.TrySave();
	}

	// A mod that stood in the mods folder with no line in the mod list got one from the run before its first step (EnsureMod,
	// for a step's output - the order files of "before the run" were read after that, so they hold the line). Where the run
	// then left that mod as it was - not built by it, not switched on as an old output - the line goes again: the mod list
	// is as it was before the run, byte for byte. The folder is the player's and stays as it is. Not while what the mod
	// held is still in the run's backup (a later put-back brings that back first, and takes the line out then).
	// a_undone: the run was undone - nothing it built or used stands any more.
	// Returns the mods whose line could not be taken out (the mod list held by another program): for the caller to say,
	// and to keep the put-back on offer - the next one tries again
	static List<string> UnlistWhatTheRunOnlyListed(Profile a_profile, Journal a_j, RunLog a_log, bool a_undone = false)
	{
		var left = new List<string>();
		foreach (var m in a_j.Listed) {
			if (!a_undone && (a_j.Built.Contains(m, StringComparer.OrdinalIgnoreCase) || a_j.BuiltOff.Contains(m, StringComparer.OrdinalIgnoreCase) ||
			    a_j.UsedOld.Any(u => u.Done && u.Mod.Equals(m, StringComparison.OrdinalIgnoreCase)))) {
				continue;
			}
			if (a_j.Parked.Any(p => !p.IsFolder && p.Mod.Equals(m, StringComparison.OrdinalIgnoreCase) && !p.PutBack && (a_undone || !p.Replaced))) {
				continue;
			}
			try {
				a_profile.UnlistMod(m, a_log);
			} catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException) {
				a_log.Warn($"{m}: the line this run gave it in the mod list could not be taken out again ({e.Message})");
				left.Add(m);
			}
		}
		return left;
	}

	// the mod's folder stood in the mods folder before the run (it only lacked its line): the player's, never moved away
	static bool WasThere(Journal a_j, string a_mod) => a_j.Listed.Contains(a_mod, StringComparer.OrdinalIgnoreCase);

	// those lines, in a verdict's words
	static IEnumerable<string> LinesLeftWords(IEnumerable<string> a_mods) => a_mods.Select(m => $"the line this run gave \"{m}\" in the mod list");

	static IEnumerable<string> MarksLeftWords(IEnumerable<string> a_mods) => a_mods.Select(m => $"the plugin ticks of \"{m}\" (its folder could not be read)");

	// an interrupted run (a crash, Stop now, a power cut): every unfinished output back, the profile as before + the finished
	// outputs on - the window's Restore button and the command line's --restore
	// a_lateStartSettled: the player said a start Windows never answered has settled (the window's box, the command line's
	// --late-start-settled); asked once that start is older than UnansweredStartHold
	public static RunOutcome Restore(Journal a_j, bool a_lateStartSettled = false)
	{
		if (a_j.OwnerAlive) {
			return new RunOutcome(a_j.State, Verdicts.StillGoing, a_j.Folder);
		}
		// an undo that did not end: only ending it puts things right
		if (a_j.Undoing) {
			return Undo(a_j);
		}
		// one put-back at a time, never beside a run
		using var hold = HoldSoon(DataOf(a_j));
		return hold == null ? new RunOutcome(a_j.State, Verdicts.OtherGoing, a_j.Folder) : RestoreLocked(a_j, a_lateStartSettled);
	}

	// Whether a put-back of this run must first ask the player about a start of Mod Organizer Windows never answered: past
	// UnansweredStartHold nothing on the PC can tell whether it will still come, so only the player can say it has settled
	public static bool AsksAboutALateStart(Journal a_j) => a_j.UnansweredStartAt is { } asked && DateTime.UtcNow - asked >= UnansweredStartHold;

	// The setup a put-back or an undo works with. One that is gone or does not read must not leave a profile that can never be
	// put back (and every later start refused for it): the run's record names its Mod Organizer and its profile, and the
	// setup adds only where its plugins are placed. Null, with why, only for a record that names no Mod Organizer
	static Setup? SetupOf(Journal a_j, out string? a_why)
	{
		a_why = null;
		try {
			return Setup.Load(a_j.SetupFile);
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidDataException or ArgumentException) {
			a_why = e.Message;
		}
		return a_j.Mo2Exe == "" ? null : Setup.FromJson(new System.Text.Json.Nodes.JsonObject {
			["name"] = a_j.SetupName,
			["mo2"] = new System.Text.Json.Nodes.JsonObject { ["exe"] = a_j.Mo2Exe, ["instance"] = a_j.Mo2Instance, ["profile"] = a_j.Profile },
		}, a_j.SetupFile);
	}

	// The Mod Organizer a run worked in, for putting that run back or undoing it: the one its own record names. The setup may
	// name another by now (its Mod Organizer changed in Settings, or a new setup made under the same name), and a run's lists
	// must never be written into another Mod Organizer's profile of the same name. Where the record names none (a record of an
	// older version) the setup's is the one. Where the record's Mod Organizer or its instance folder is no longer there, nothing
	// takes its place: the put-back is refused, saying where it worked - another one's profile of that name is not the run's
	static Mo2Instance Mo2Of(Journal a_j, Setup a_setup)
	{
		if (a_j.Mo2Exe == "") {
			return Mo2Instance.Load(a_setup.Mo2Exe, a_setup.Mo2Instance).Making(a_setup);
		}
		var instance = string.IsNullOrWhiteSpace(a_j.Mo2Instance) ? null : a_j.Mo2Instance;
		if (!File.Exists(a_j.Mo2Exe) || instance != null && !File.Exists(Path.Combine(instance, Vortex.MarkOf(a_j.Mo2Exe)))) {
			throw new IOException(Reasons.Of(Reasons.RunsMo2Gone, a_j.Mo2Exe + (instance != null ? ", " + instance : "")));
		}
		return Mo2Instance.Load(a_j.Mo2Exe, a_j.Mo2Instance).Making(a_setup);
	}

	// What the cut-off run had started, and what its looks found running under that, still going: each ended alone, as the very
	// process on record (its number AND its start time). A run ended from outside leaves its tool and its Mod Organizer at work;
	// the put-back would otherwise wait on them as programs the player started. A number that is another program's by now is
	// passed by. The first started goes first: once ended it starts nothing more. What runs under one of them without being on
	// record (started after the run was cut off) is never ended: Mod Organizer's close waits for it as for the player's own
	// Faster Archives' repacker is never ended either, as at a Stop (FasterArchives.AtStop): a repack cut off leaves the game's
	// archives half written. Nor is the game: it may be writing a save. Mod Organizer's close waits for both (WhyNotClosable)
	// -> those it ended, each with when it began
	public static Dictionary<int, DateTime> EndCutOffPrograms(Journal a_j, RunLog a_log)
	{
		var ended = new Dictionary<int, DateTime>();
		foreach (var p in a_j.Programs) {
			if (Procs.StartTime(p.Pid) != p.StartedUtc) {
				continue;
			}
			// (one whose program could not be read as it went on record is asked again: it may be the repacker)
			var image = p.Image == "" ? Procs.Image(p.Pid) : p.Image;
			if (image.Equals("ModOrganizer.exe", StringComparison.OrdinalIgnoreCase)) {
				// closed the usual way right after this (Close), so a change it still holds is saved
				continue;
			}
			// a child on record is ended only as the tool itself under another number, never as something a tool opened (as at a Stop)
			if (!p.Own && !a_j.Programs.Any(o => o.Own && o.Image.Equals(image, StringComparison.OrdinalIgnoreCase))) {
				a_log.Say($"  {(image == "" ? "a program" : image)} ({p.Pid}) is left running: a tool of the run that did not finish had opened it");
				continue;
			}
			if (FasterArchives.IsTool(image)) {
				a_log.Warn($"  {image} ({p.Pid}) is left running: a repack cut off would leave the game's archives half written");
			} else if (Mo2Control.GameImages.Contains(image, StringComparer.OrdinalIgnoreCase)) {
				a_log.Warn($"  the game ({image}, {p.Pid}) is left running: it may be writing a save - close it, and the put-back goes on");
			} else if (image == "" && Procs.LookFailed) {
				a_log.Warn($"  a program ({p.Pid}) the run that did not finish had started is left running: Windows would not say which it is, and neither the game nor Faster Archives' repacker is ever cut off");
			} else if (Procs.KillOnly(p.Pid, p.StartedUtc)) {
				a_log.Say($"  ended {(image == "" ? "a program" : image)} ({p.Pid}): the run that did not finish had started it");
				ended[p.Pid] = p.StartedUtc;
			}
		}
		return ended;
	}

	// how long after a start Windows had not answered a put-back still waits: by then that start has come or never will
	public static TimeSpan UnansweredStartHold { get; set; } = TimeSpan.FromMinutes(15);

	// (the simple log - the window's default view - ended at the step a crash cut off, with nothing of the put-back or the undo)
	static string Sentence(string a_verdict) => char.ToUpperInvariant(a_verdict[0]) + a_verdict[1..];

	static RunOutcome RestoreLocked(Journal a_j, bool a_lateStartSettled)
	{
		// a start Windows had not answered when the run's own put-back stopped could still bring Mod Organizer up over this one:
		// held for UnansweredStartHold, then put back only once the player says it has settled
		if (a_j.UnansweredStartAt is { } asked && DateTime.UtcNow - asked < UnansweredStartHold) {
			return new RunOutcome(RunState.Failed, Reasons.Of(Verdicts.StartOwed, asked.ToLocalTime().ToString("HH:mm", InvariantCulture),
				(asked + UnansweredStartHold).ToLocalTime().ToString("HH:mm", InvariantCulture)), a_j.Folder);
		}
		if (a_j.UnansweredStartAt is { } never && !a_lateStartSettled) {
			return new RunOutcome(RunState.Failed, $"Windows never answered a start of Mod Organizer that run asked it for at {never.ToLocalTime():HH:mm}, so it could still come up - " +
				"has Mod Organizer come up since? The profile is put back only once that is confirmed (the window asks; on the command line: restore --late-start-settled)", a_j.Folder);
		}
		// when the cut-off run last wrote its record or was last seen alive, read before this put-back writes the record again: the
		// time that run died
		var lastWritten = File.GetLastWriteTime(a_j.File);
		if (a_j.State == RunState.Running && OverwriteRecord.Read(a_j.Folder)?.LastAlive.ToLocalTime() is { } alive && alive > lastWritten) {
			lastWritten = alive;
		}
		if (SetupOf(a_j, out var noSetup) is not { } setup) {
			return new RunOutcome(RunState.Failed, "the setup does not read: " + noSetup, a_j.Folder);
		}
		// a Mod Organizer that moved, a run folder that cannot be written: said in words, never a crash of the command line
		Mo2Instance mo2;
		try {
			mo2 = Mo2Of(a_j, setup);
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or InvalidDataException) {
			return new RunOutcome(RunState.Failed, "could not put the profile back: " + e.Message, a_j.Folder);
		}
		using var opened = OpenLog(a_j.Folder, out var noLog);
		if (opened == null) {
			return new RunOutcome(RunState.Failed, "could not put the profile back: the run's log could not be opened (" + noLog + ")", a_j.Folder);
		}
		RunLog log = opened;
		// the player pressed Restore: the Mod Organizer the cut-off run left open (or their own) is closed, as Start closes it
		var control = new Mo2Control(mo2, a_j.Profile, log) { AllowCloseTheirs = true, MeetAll = true };
		var ctx = new RunContext {
			Setup = setup, Mo2 = mo2, Profile = new Profile(mo2, a_j.Profile, () => control.Running), Control = control, Log = log, Journal = a_j,
			Cancel = CancellationToken.None, BackupFolder = a_j.BackupDir,
		};
		log.Say("RESTORE: putting the profile back after the run that did not finish");
		if (mo2.Vortex is { } vortex) {
			// (with no step on record as at work, nothing new in Data is known to be a tool's)
			var cut = OverwriteRecord.Read(a_j.Folder);
			vortex.CutOff = new(Path.Combine(a_j.BackupDir, "unfinished", "overwrite"), cut?.Record.Began.ToUniversalTime().AddSeconds(-2) ?? DateTime.MaxValue,
				cut?.LastAlive + BoxWatch.Every + TimeSpan.FromSeconds(2) ?? DateTime.MinValue);
		}
		// (in the record before anything else is written to it. Not the moment of the put-back: a run that died within a minute and
		// is put back the next morning would read as one of fourteen hours)
		a_j.Ended ??= lastWritten;
		if (noSetup != null) {
			log.Warn($"this run's setup does not read ({noSetup}) - the profile is put back all the same, without the setup's plugin places");
		}
		// what the cut-off run last wrote: anything else in the mod list now - changed during the run or since - is the player's,
		// kept by the put-back as at the end of a run (an older run left no such file: nothing is kept, as before)
		ctx.Profile.OursFile = Path.Combine(a_j.Folder, Profile.WatchFileName);
		try {
			if (!a_j.Mo2KeptOpen && ctx.Profile.LoadOurs()) {
				log.Detail("the run's switches read back - the changes made in Mod Organizer during the run are kept");
			}
		} catch (IOException e) {
			log.Error("restore failed: " + e.Message);
			return new RunOutcome(RunState.Failed, "could not put the profile back: " + e.Message, a_j.Folder);
		}
		// the run folder is <data>\Runs\<run>. What changed since the last look (the cut-off run's own changes, and anything
		// done after it) is noted first under a neutral name, so the put-back's look holds only the put-back
		var data = Path.GetDirectoryName(Path.GetDirectoryName(Path.GetFullPath(a_j.Folder)));
		if (data != null) {
			NoteChanges(mo2, data, "seen before putting back " + RunWho(a_j), log);
		}
		List<string> notBack;
		List<string> filesNotBack;
		try {
			var ended = EndCutOffPrograms(a_j, log);
			control.Close();
			control.WaitForOrphans(a_j.Started.ToUniversalTime(), CancellationToken.None);
			notBack = PutBackParked(ctx, null);
			filesNotBack = StepKit.PutFilesBack(ctx);
			var snap = a_j.LoadSnapshot();
			var marks = snap.Count > 0 ? Profile.MarksOf(snap) : ctx.Profile.PluginMarks();
			var held = TakeInKept(ctx, snap);
			PutBack(ctx, snap);
			NamePluginsNotSet(ctx, held, marks);
			// (what could not be set yet stays in the record's Theirs)
			a_j.KeepsAsked = [];
			// what the step in hand had left in overwrite would win over the outputs just put back
			if (OverwriteRecord.Read(a_j.Folder) is { } was && a_j.Step(was.Record.Step)?.State != StepState.Done) {
				ctx.GameLaunched = a_j.GameStarted;
				MoveNewOverwrite(ctx, was.Record.Files.ToDictionary(f => Path.GetFullPath(Path.Combine(mo2.OverwriteDir, f.Key)), f => f.Value, StringComparer.OrdinalIgnoreCase), was.Record.Began,
					OverwriteRecord.ToolSeen(was, ended.Concat(control.Met).DistinctBy(p => p.Key).ToDictionary(p => p.Key, p => p.Value), Procs.StartTime) ? null : was.LastAlive + BoxWatch.Every + TimeSpan.FromSeconds(2));
				OverwriteRecord.Remove(a_j.Folder);
			}
		} catch (Exception e) {
			log.Error("restore failed: " + Plain(e, log));
			log.Simple("The profile could not be put back: " + Plain(e), Level.Error);
			return new RunOutcome(RunState.Failed, "could not put the profile back: " + Plain(e), a_j.Folder);
		}
		control.FreeInstance();
		if (data != null) {
			NoteChanges(mo2, data, "putting back " + RunWho(a_j), log);
		}
		if (notBack.Count > 0 || filesNotBack.Count > 0 || ctx.LinesLeft.Count > 0 || ctx.MarksLeft.Count > 0) {
			// something is still out - or a line the run wrote into the mod list could not be taken out again: Restore stays
			// on offer (the window keeps its button) and says what
			a_j.NeedsRestore = true;
			a_j.Verdict = Reasons.Of(Verdicts.PutBackExcept, string.Join(", ", notBack.Concat(filesNotBack.Select(Path.GetFileName)).OfType<string>().Concat(LinesLeftWords(ctx.LinesLeft)).Concat(MarksLeftWords(ctx.MarksLeft))) +
				(notBack.Count > 0 || filesNotBack.Count > 0 ? " (kept off / in the backup)" : ""));
			a_j.TrySave();
			log.Error(a_j.Verdict);
			log.Simple(Sentence(a_j.Verdict), Level.Error);
			return new RunOutcome(RunState.Failed, a_j.Verdict, a_j.Folder);
		}
		// a step the crash cut off ends when its run record was last written - never left open (an open game step would read as
		// the runner's game running "until now" and hide every save the player made since)
		var died = a_j.Ended.Value;
		foreach (var r in a_j.Steps.Where(r => r.State is StepState.Running or StepState.Pending)) {
			if (r.State == StepState.Running) {
				r.Ended ??= died;
			}
			r.State = r.State == StepState.Running ? StepState.Stopped : StepState.Skipped;
		}
		a_j.State = RunState.Restored;
		a_j.NeedsRestore = false;
		a_j.UnansweredStartAt = null;
		a_j.Verdict = WithLost(Verdicts.PutBack, a_j);
		// (cut off before the lists were saved, there is no copy of them to put back)
		foreach (var damaged in mo2.DamagedLists(a_j.Profile)) {
			a_j.Notes.Add(damaged);
			a_j.Verdict = Reasons.Of(Verdicts.Damaged, a_j.Verdict, damaged);
			log.Warn(damaged);
		}
		if (a_j.CommandsOwed.Count > 0) {
			var owed = string.Join(" | ", a_j.CommandsOwed);
			a_j.Notes.Add($"this setup's command(s) before the run had run, and the one(s) after it had not when the run was cut off: {owed} - to be run by hand where they give back what the first took");
			a_j.Verdict = Reasons.Of(Verdicts.Owed, a_j.Verdict, owed);
			a_j.CommandsOwed = [];
		}
		if (!a_j.TrySave()) {
			log.Warn("the profile is back, but the run's record could not be written just now (is the disk full?) - it may still offer to put the profile back");
		}
		log.Say(a_j.Verdict);
		log.Simple(Sentence(a_j.Verdict));
		return new RunOutcome(RunState.Restored, a_j.Verdict, a_j.Folder);
	}

	// the last run undone - each output back to what it was before the run (the new one set aside in the run's
	// backup, never erased), outputs the run made new taken out, the order files as they were before it; whatever the player changed
	// in Mod Organizer since the run began stays
	// (an undo that stops before it began is a failed undo, whatever the run's own record says: the record is left as it is)
	public static RunOutcome Undo(Journal a_j)
	{
		var data = DataOf(a_j);
		using var hold = HoldSoon(data);
		if (hold == null) {
			return new RunOutcome(RunState.Failed, Verdicts.AnyGoing, a_j.Folder);
		}
		if (RunUndo.WhyNot(a_j, Journal.All(Path.GetDirectoryName(Path.GetFullPath(a_j.Folder))!).ToList()) is { } why) {
			return new RunOutcome(RunState.Failed, why, a_j.Folder);
		}
		if (SetupOf(a_j, out var noSetup) is not { } setup) {
			return new RunOutcome(RunState.Failed, "the setup does not read: " + noSetup, a_j.Folder);
		}
		Mo2Instance mo2;
		try {
			mo2 = Mo2Of(a_j, setup);
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or InvalidDataException) {
			return new RunOutcome(RunState.Failed, "nothing was undone: " + e.Message, a_j.Folder);
		}
		using var opened = OpenLog(a_j.Folder, out var noLog);
		if (opened == null) {
			return new RunOutcome(RunState.Failed, "nothing was undone: the run's log could not be opened (" + noLog + ")", a_j.Folder);
		}
		RunLog log = opened;
		var control = new Mo2Control(mo2, a_j.Profile, log) { AllowCloseTheirs = true };
		var ctx = new RunContext {
			Setup = setup, Mo2 = mo2, Profile = new Profile(mo2, a_j.Profile, () => control.Running) { OursFile = Path.Combine(a_j.Folder, Profile.WatchFileName) }, Control = control, Log = log,
			Journal = a_j, Cancel = CancellationToken.None, BackupFolder = a_j.BackupDir,
		};
		try {
			ctx.Profile.LoadOurs();
		} catch (IOException e) {
			log.Error("undo failed: " + e.Message);
			return new RunOutcome(RunState.Failed, "nothing was undone: " + e.Message, a_j.Folder);
		}
		log.Say("UNDO: putting things back as they were before this run");
		if (noSetup != null) {
			log.Warn($"this run's setup does not read ({noSetup}) - the run is undone all the same, without the setup's plugin places");
		}
		try {
			// (as before a run. An undo that was begun goes on with its own note)
			if (!a_j.Undoing) {
				mo2.Vortex?.Ended();
			}
			control.Close();
			if (data != null) {
				NoteChanges(mo2, data, Mo2Changes.Outside, log);
			}
			// a zip that does not read has changed nothing and holds nothing up
			RunUndo.Unpack(a_j.BackupDir);
			// read once: pressed again, the list may already be the old one and no longer shows them
			if (a_j.UndoTheirs == null) {
				var found = ctx.Profile.ChangedByOthers();
				foreach (var m in a_j.Added.Concat(a_j.Built).Concat(a_j.Retire).Concat(a_j.ParkedMods)) {
					found.Remove(m);
				}
				// (one that stands as the undo puts it back is no change to keep: an older version's record reads every mod the run
				// had off for its tools as switched by the player)
				var was = Profile.StatesOf(a_j.LoadSnapshot());
				foreach (var p in found.Where(p => Same(was, p)).ToList()) {
					found.Remove(p.Key);
				}
				a_j.UndoMarks = found.Count > 0 ? ctx.Profile.PluginMarks() : [];
				a_j.UndoTheirs = found;
			}
			var theirs = a_j.UndoTheirs;
			var marks = a_j.UndoMarks ?? [];
			a_j.Undoing = true;
			a_j.Save();
			var aside = Path.Combine(a_j.BackupDir, "undone");
			foreach (var p in a_j.Parked.Where(p => p.Replaced && !p.PutBack).Reverse().ToList()) {
				if (!p.SetAside && (!p.IsFolder || p.Moved)) {
					RunUndo.SetAside(p.From, aside, p.Mod);
					p.SetAside = true;
					a_j.Save();
				}
				if (Directory.Exists(p.To)) {
					Files.MoveContents(p.To, p.From);
				}
				p.PutBack = true;
				a_j.Save();
				log.Detail($"{p.Mod}: back as it was before this run");
			}
			// a mod a step changed in place (ACMOS's roads painted into a terrain LOD no step of this run rebuilt) keeps everything else it holds:
			// only those files go back. Where a step rebuilt the mod, its park record brought the whole mod back above
			var parkedMods = a_j.Parked.Where(p => p.Replaced && !p.IsFolder).ToList();
			// Also under a mod a later step replaced whole: the copy that step parked can hold an EARLIER step's rewrite of the file,
			// and only the file's first record is what stood there before the run. Laid over what the park brought back, it is the
			// same bytes where no step wrote the file before the park. (A file first written AFTER its mod was replaced has no
			// such record: what the park brought back is its state before the run.)
			var inPlace = RunUndo.FirstStates(a_j.Kept.Where(k => k.Settled), a_j.Parked);
			foreach (var k in inPlace) {
				if (k.Backup != null && File.Exists(k.Backup)) {
					StepKit.AsKept(k, Files.ReadPatiently(k.Backup));
					log.Detail($"{Path.GetFileName(k.Path)}: back as it was before this run");
				} else if (k.Backup == null && File.Exists(k.Path)) {
					// a file this run made new, straight into a mod that holds other things: only that file goes - set aside in the
					// run's backup with the rest of what the undo took out, never erased (it may hold an edit the player made since)
					var to = Files.FreeFile(Path.Combine(aside, "files", Path.GetFileName(k.Path)));
					Directory.CreateDirectory(Path.GetDirectoryName(to)!);
					Files.Move(k.Path, to);
					log.Detail($"{Path.GetFileName(k.Path)}: taken out again (this run made it) - set aside in the run's backup");
				}
			}
			// only what had no old output: one that had came back above, and pressed again it holds that old output
			foreach (var m in a_j.Built.Except(parkedMods.Select(p => p.Mod), StringComparer.OrdinalIgnoreCase).Where(m => Directory.Exists(mo2.ModDir(m)) && !inPlace.Any(k => Files.IsUnder(k.Path, mo2.ModDir(m))))) {
				RunUndo.SetAside(mo2.ModDir(m), aside, m);
				log.Detail($"{m}: this run's output set aside");
			}
			foreach (var a in a_j.Added) {
				ctx.Profile.Added.Add(a);
			}
			ctx.Profile.Restore(a_j.LoadSnapshot());
			if (theirs.Count > 0) {
				log.Warn($"{theirs.Count} mod(s) were changed in Mod Organizer since this run began - kept as they are: " +
					string.Join(", ", theirs.Select(p => (p.Value == '+' ? "on " : "off ") + p.Key)));
				ReapplyTheirs(ctx, theirs, marks);
			}
			foreach (var a in a_j.Added.Where(a => !WasThere(a_j, a)).ToList()) {
				ctx.Profile.TakeOutEmptyOutput(a, a_j.BackupDir, log);
			}
			// (one that cannot be taken out stops the undo here, as any file it cannot put back does: undone again, it is tried again)
			if (UnlistWhatTheRunOnlyListed(ctx.Profile, a_j, log, true) is { Count: > 0 } linesLeft) {
				throw new IOException(string.Join(", ", LinesLeftWords(linesLeft)) + " could not be taken out again");
			}
			// (nor is an undo whole while a mod's folder did not read and the player's plugin ticks in it were not all set again:
			// the record keeps their ticks, and undone again, it sets them)
			if (ctx.MarksLeft.Count > 0) {
				throw new IOException(string.Join(", ", MarksLeftWords(ctx.MarksLeft)) + " could not be set again");
			}
			control.HandBack();
		} catch (Exception e) {
			log.Error("undo failed: " + Plain(e, log));
			log.Simple("The undo stopped: " + Plain(e), Level.Error);
			var left = a_j.Undoing ? Verdicts.UndoLeftHalf : Verdicts.UndoLeft;
			if (a_j.Undoing) {
				a_j.State = RunState.Failed;
				a_j.Verdict = Reasons.Of(Verdicts.UndoHalf, Plain(e));
			}
			// (a record the disk refuses here - often the very reason the undo stopped - is said, never a second error)
			if (!a_j.TrySave()) {
				log.Warn("the run's record could not be written just now (is the disk full?)");
			}
			return new RunOutcome(RunState.Failed, Reasons.Of(left, Plain(e)), a_j.Folder);
		}
		a_j.Undone = true;
		a_j.Undoing = false;
		a_j.UndoTheirs = null;
		a_j.UndoMarks = null;
		a_j.State = RunState.Restored;
		a_j.Verdict = Verdicts.Undone;
		if (!a_j.TrySave()) {
			log.Warn("everything is undone, but the run's record could not be written just now (is the disk full?) - it may still read as not undone");
		}
		log.Say(a_j.Verdict);
		log.Simple(Sentence(a_j.Verdict));
		if (data != null) {
			NoteChanges(mo2, data, "undoing " + RunWho(a_j), log);
		}
		return new RunOutcome(RunState.Restored, a_j.Verdict, a_j.Folder);
	}

	static void BackupProfile(RunContext a_ctx)
	{
		var dst = Path.Combine(a_ctx.BackupFolder, "profile " + a_ctx.Profile.Name);
		Directory.CreateDirectory(dst);
		foreach (var f in Directory.GetFiles(a_ctx.Profile.Dir)) {
			Files.Copy(f, Path.Combine(dst, Path.GetFileName(f)), true);
		}
		a_ctx.Log.Detail($"profile {a_ctx.Profile.Name} backed up");
	}

	// a tool's scratch folder (the setup's "scratch") is recycled after a whole run - its output is in its mod by then
	static void RecycleScratch(RunContext a_ctx, List<Setup.StepEntry> a_todo)
	{
		var scratch = Setup.Str(a_ctx.Setup.Root, "scratch");
		if (string.IsNullOrWhiteSpace(scratch)) {
			return;
		}
		foreach (var d in a_todo.Select(s => new StepSettings(s.Settings).Str("output_dir")).OfType<string>().Distinct()) {
			if (!Files.IsUnder(d, scratch) || !Directory.Exists(d)) {
				continue;
			}
			// its output went into its mod, so the folder is normally empty; one that still holds files is left (never a box on the
			// player's screen, never an erase)
			if (Files.CountFiles(d) > 0) {
				a_ctx.Log.Warn($"scratch folder left as it is - it still holds {Files.CountFiles(d)} file(s): {d}");
				continue;
			}
			try {
				Files.DeleteDir(d);
				a_ctx.Log.Detail("empty scratch folder removed: " + d);
			} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
				a_ctx.Log.Warn($"scratch folder not removed ({e.Message}): {d}");
			}
		}
	}

	// overwrite's files and their times (what a step adds there is told apart from what was there before). The times come with the
	// folders' own listing: asked for file by file, tens of thousands of grass files there take a question to Windows each (what a
	// link in it points at stands somewhere else: a failed step's put-back must never move files out of there)
	public static Dictionary<string, DateTime> OverwriteFiles(RunContext a_ctx)
	{
		var files = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
		if (Directory.Exists(a_ctx.Mo2.OverwriteDir)) {
			foreach (var f in Files.Under(a_ctx.Mo2.OverwriteDir)) {
				files[f.FullName] = f.LastWriteTimeUtc;
			}
		}
		return files;
	}

	// What a step made in overwrite: a file that was there and changed, or one that was not there and was written or created since
	// the step began. A path new to overwrite that carries a date from before the step is NOT the step's (a crash logger renames
	// its own older logs at each game start) - it stays.
	public static (List<string> Made, List<string> Older) NewInOverwrite(IReadOnlyDictionary<string, DateTime> a_before, IReadOnlyDictionary<string, DateTime> a_now, DateTime a_beganUtc,
		Func<string, DateTime>? a_created = null)
	{
		var made = new List<string>();
		var older = new List<string>();
		var since = a_beganUtc.AddSeconds(-2);
		foreach (var (f, t) in a_now) {
			if (a_before.TryGetValue(f, out var was)) {
				if (was != t) {
					made.Add(f);
				}
			} else if (t >= since || (a_created ?? File.GetCreationTimeUtc)(f) >= since) {
				made.Add(f);
			} else {
				older.Add(f);
			}
		}
		return (made, older);
	}

	// of what a failed step "made" in overwrite: the files that were there before it and that the game it started rewrote
	public static List<string> RewrittenByTheGame(IEnumerable<string> a_made, IReadOnlyDictionary<string, DateTime> a_before, DateTime? a_gameLaunched, DateTime a_beganUtc) =>
		a_gameLaunched is { } launched && launched.ToUniversalTime() >= a_beganUtc.AddSeconds(-2) ? a_made.Where(a_before.ContainsKey).ToList() : [];

	// a failed step's new files in overwrite would win over the output put back: moved into the run's backup ("unfinished\overwrite")
	// - only what the step made, and a crash report among them is named with where it went
	// (a_until: a run that was cut off is known to have been alive until then; what was written later is not known to be its own)
	static void MoveNewOverwrite(RunContext a_ctx, Dictionary<string, DateTime> a_before, DateTime a_beganUtc, DateTime? a_until = null)
	{
		var ow = a_ctx.Mo2.OverwriteDir;
		List<string> fresh, older;
		try {
			(fresh, older) = NewInOverwrite(a_before, OverwriteFiles(a_ctx), a_beganUtc);
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			a_ctx.Log.Warn("overwrite could not be looked at after the failed step: " + e.Message);
			return;
		}
		// In a step that started the game, a file that stood in overwrite before and changed is the game's own rewrite of something
		// of the player's (a mod's settings, a cache it keeps, a log): left where it is. Moved out with the rest, the player's
		// overwrite lost it for good - nothing put its old bytes back. What is NEW since the step began still goes.
		var rewritten = RewrittenByTheGame(fresh, a_before, a_ctx.GameLaunched, a_beganUtc);
		if (rewritten.Count > 0) {
			fresh = fresh.Except(rewritten, StringComparer.OrdinalIgnoreCase).ToList();
			a_ctx.Log.Detail($"{rewritten.Count} file(s) already in Mod Organizer's overwrite that the game rewrote during the step are left as the game wrote them: " +
				string.Join(", ", rewritten.Take(4).Select(Path.GetFileName)) + (rewritten.Count > 4 ? " ..." : ""));
		}
		if (a_until is { } until) {
			var later = fresh.Where(f => File.GetLastWriteTimeUtc(f) > until || File.GetCreationTimeUtc(f) > until).ToList();
			if (later.Count > 0) {
				fresh = fresh.Except(later, StringComparer.OrdinalIgnoreCase).ToList();
				a_ctx.Note($"{later.Count} file(s) in Mod Organizer's overwrite were written after the run was cut off ({string.Join(", ", later.Take(4).Select(f => Path.GetRelativePath(ow, f)))}{(later.Count > 4 ? ", ..." : "")}). " +
					"They are left there and win over every mod: if they are of the tool that was working then, delete them in Mod Organizer");
			}
		}
		var reports = new List<string>();
		var stayed = new List<string>();
		var why = "";
		// each file on its own: one a program still holds (a log the tool is letting go of) never keeps the others in overwrite,
		// where they would win over the output just put back
		foreach (var f in fresh) {
			try {
				// under a name of its own: a second failed step of the run leaves files of the same names (a tool's log), and the
				// first step's are never written over
				var dst = Files.FreeFile(Path.Combine(a_ctx.BackupFolder, "unfinished", "overwrite", Path.GetRelativePath(ow, f)));
				Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
				Files.Move(f, dst);
				if (InGame.IsCrashReport(Path.GetFileName(f))) {
					reports.Add(dst);
				}
			} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
				stayed.Add(Path.GetRelativePath(ow, f));
				why = why == "" ? e.Message : why;
			}
		}
		if (fresh.Count > stayed.Count) {
			a_ctx.Log.Detail($"{fresh.Count - stayed.Count} file(s) the step left in Mod Organizer's overwrite moved to the backup (unfinished\\overwrite)");
		}
		foreach (var r in reports) {
			a_ctx.Log.Warn("the game's crash report went with them - it is now at " + r);
			a_ctx.Log.Simple("The game's crash report is in the run's backup: " + r, Level.Error);
		}
		if (stayed.Count > 0) {
			var text = $"{stayed.Count} file(s) the failed step left in Mod Organizer's overwrite could not be moved out ({why}) - they are still there and win over the output that was put back: " +
				string.Join(", ", stayed.Take(6)) + (stayed.Count > 6 ? " ..." : "");
			a_ctx.Log.Warn(text);
			a_ctx.Log.Simple("Note: " + text, Level.Warn);
			a_ctx.Journal.Notes.Add(text);
			a_ctx.Journal.TrySave();
		}
		if (older.Count > 0) {
			a_ctx.Log.Detail($"{older.Count} file(s) new to overwrite carry a date from before the step and were left where they are (not this run's): " +
				string.Join(", ", older.Take(4).Select(Path.GetFileName)) + (older.Count > 4 ? " ..." : ""));
		}
	}

	static void ReportOverwrite(RunContext a_ctx)
	{
		var n = Files.CountFiles(a_ctx.Mo2.OverwriteDir);
		if (n > 0) {
			var tops = Directory.EnumerateFileSystemEntries(a_ctx.Mo2.OverwriteDir).Select(Path.GetFileName).Take(8);
			a_ctx.Note($"Mod Organizer's overwrite holds {n} file(s) after the run ({string.Join(", ", tops)})");
		}
	}

	// how long a setup's own command may take, and how long once a Stop only hurries it (the offline tests shorten both)
	public static TimeSpan HookLimit { get; set; } = TimeSpan.FromMinutes(10);
	public static TimeSpan HookHurry { get; set; } = TimeSpan.FromSeconds(15);

	static string Said(TimeSpan a_t) => a_t.TotalMinutes >= 1 ? a_t.TotalMinutes.ToString("0.#", InvariantCulture) + " min" : a_t.TotalSeconds.ToString("0", InvariantCulture) + " s";

	// A setup's own command before / after a run; it must end with exit code 0, within its limit
	// (then its whole tree is ended). What it printed is read as it comes and never waited for: a program the command left
	// running keeps the command's output open for as long as it lives.
	// a_ct: a Stop that ends the command at once - a before-run command, where nothing is changed yet.
	// a_hurry: a Stop that only shortens its limit - an after-run command gives back what the before-run commands took, so a
	// Stop never skips it and never cuts it off at once; it is just not waited for long
	static void Hook(RunContext a_ctx, string a_command, string a_when, CancellationToken a_ct, CancellationToken a_hurry = default)
	{
		a_ct.ThrowIfCancellationRequested();
		a_ctx.Log.Detail($"{a_when}: {a_command}");
		// cmd reads its own quoting, not Windows' argument escaping: /s /c "<the command as written>" (its quotes kept as they are)
		// (Windows' own, by its whole path: named alone, one standing in the program's own folder would be taken first)
		var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"), "/d /s /c \"" + a_command + "\"") {
			UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
		};
		using var p = Process.Start(psi) ?? throw new StepFailedException("could not start: " + a_command);
		// one a Stop ends at once is one of the run's own processes: Stop's sweep ends it too
		if (a_ct.CanBeCanceled) {
			a_ctx.Control.Started.Add(p.Id);
		}
		var said = new List<string>();
		var readers = new[] { p.StandardOutput, p.StandardError }.Select(r => Task.Run(async () => {
			try {
				while (await r.ReadLineAsync(CancellationToken.None).ConfigureAwait(false) is { } ln) {
					lock (said) {
						said.Add(ln);
						if (said.Count > 40) {
							said.RemoveAt(0);
						}
					}
				}
			} catch (Exception e) when (e is IOException or ObjectDisposedException or InvalidOperationException) {
				// the pipe closed under the read (the process object let go): what was read stays
			}
		})).ToArray();
		using (var limit = CancellationTokenSource.CreateLinkedTokenSource(a_ct)) {
			limit.CancelAfter(HookLimit);
			var hurried = false;
			// let go before the limit itself: a Stop that comes later finds nothing of this wait
			using (a_hurry.Register(() => {
				hurried = true;
				limit.CancelAfter(HookHurry);
			})) {
				try {
					p.WaitForExitAsync(limit.Token).GetAwaiter().GetResult();
				} catch (OperationCanceledException) {
					// through the handle this run holds: never by its number alone, which may be somebody else's by now
					try {
						Procs.KillWhole(p);
					} catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception or AggregateException) {
						// it had ended already, or one of the programs under it would not go
					}
					a_ct.ThrowIfCancellationRequested();
					throw new StepFailedException(hurried ? $"the setup's command did not end within {Said(HookHurry)} of Stop and was ended: {a_command}"
						: $"the setup's command did not end within {Said(HookLimit)}: {a_command}");
				}
			}
		}
		// ended by Stop's own sweep a moment before this wait saw the Stop: stopped, not "exit code -1"
		a_ct.ThrowIfCancellationRequested();
		Task.WaitAll(readers, TimeSpan.FromSeconds(2));
		string[] last;
		lock (said) {
			last = said.Where(l => l.Trim() != "").TakeLast(5).ToArray();
		}
		foreach (var ln in last) {
			a_ctx.Log.Detail("| " + ln.TrimEnd());
		}
		if (p.ExitCode != 0) {
			throw new StepFailedException($"the setup's command ended with exit code {p.ExitCode}: {a_command}");
		}
	}
}

// The window talks to a running run through files in its folder: "stop" (stop now, safely), "stop after" (after the running
// step) and "continue" (the player did a guided in-game part).
// a_cancel cancels the run (the run owns its cancellation source; this only asks it). One look at a time: the next is set only
// once the last has finished, and Dispose waits for a look still going - so a Stop can never reach a cancellation source the run
// already let go (a throw there, on a timer thread, would end the whole program)
public sealed class Commands(Journal a_journal, Action a_cancel) : IDisposable
{
	readonly Journal _j = a_journal;
	readonly Action _cancel = a_cancel;
	readonly Lock _gate = new();
	Timer? _timer;
	bool _disposed;
	volatile bool _continue;

	// set on the command watcher's timer thread, read on the run's own
	volatile bool _stopped;

	public bool Stopped => _stopped;

	// what a Stop does at once, beside cancelling the run: ends the game and tools this run started (a cancel alone waits for the
	// step's next look, and a game would go on compiling)
	public Action? OnStop { get; set; }

	public static string Dir(string a_runFolder) => Path.Combine(a_runFolder, "commands");

	public static void Send(string a_runFolder, string a_command)
	{
		Directory.CreateDirectory(Dir(a_runFolder));
		Files.WriteAtomic(Path.Combine(Dir(a_runFolder), a_command + ".txt"), DateTime.Now.ToString("O"));
	}

	public void Start()
	{
		lock (_gate) {
			_timer ??= new Timer(_ => Poll(), null, 500, Timeout.Infinite);
		}
	}

	void Poll()
	{
		try {
			PollOnce();
		} catch (Exception) {
			// this is a timer thread: whatever left it would end the whole program, and a run that ends that way never puts the profile
			// back. A look that failed is made again at the next beat
		} finally {
			lock (_gate) {
				if (!_disposed) {
					_timer?.Change(500, Timeout.Infinite);
				}
			}
		}
	}

	void PollOnce()
	{
		var d = Dir(_j.Folder);
		if (!Directory.Exists(d)) {
			return;
		}
		if (File.Exists(Path.Combine(d, "stop.txt")) && !Stopped) {
			_stopped = true;
			_cancel();
			try {
				OnStop?.Invoke();
			} catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception or IOException) {
			}
		}
		// no save here: this is a timer thread, and the run's own thread saves the record often
		StopAfterAsked(_j);
		if (File.Exists(Path.Combine(d, "continue.txt"))) {
			_continue = true;
			Files.TryDelete(Path.Combine(d, "continue.txt"));
		}
	}

	// Whether the run is to stop after the step in hand, asked where that is decided too: the timer's look comes late on a busy PC, and
	// a step that ends just then would be followed by the next one
	public static bool StopAfterAsked(Journal a_j)
	{
		if (!a_j.StopAfterStep && File.Exists(Path.Combine(Dir(a_j.Folder), "stop after.txt"))) {
			a_j.StopAfterStep = true;
		}
		return a_j.StopAfterStep;
	}

	// how long Dispose waits for a look still going (the offline tests shorten it)
	public static TimeSpan DisposeWait { get; set; } = TimeSpan.FromSeconds(10);

	public bool TakeContinue() => _continue;

	public void ClearContinue() => _continue = false;

	public void Dispose()
	{
		Timer? t;
		lock (_gate) {
			if (_disposed) {
				return;
			}
			_disposed = true;
			t = _timer;
			_timer = null;
		}
		if (t == null) {
			return;
		}
		// a look still going finishes before the run lets go of what it uses. The event is released only once the timer has set it:
		// a look still going after the wait sets it later, and a released event there would throw on a timer thread and end the program
#pragma warning disable CA2000
		var done = new ManualResetEvent(false);
#pragma warning restore CA2000
		if (!t.Dispose(done) || done.WaitOne(DisposeWait)) {
			done.Dispose();
		}
	}
}
