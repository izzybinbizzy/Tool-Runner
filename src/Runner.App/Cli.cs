// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
namespace ToolRunner.App;

// The command line (for players who script):
//   "Tool Runner.exe" run --setup <file> [--only <step> | [--from <step>] [--until <step>]]  a run, no window
//   "Tool Runner.exe" retry --setup <file>                                                  its last run again, from the step that did not finish
//   "Tool Runner.exe" check --setup <file>                                                  the pre-check, printed
//   "Tool Runner.exe" preview --setup <file> [the same steps]                                what a run would do (nothing changed)
//   "Tool Runner.exe" dryrun --setup <file> [the same steps]                                 everything a start would meet and then do: nothing started, nothing written
//   "Tool Runner.exe" status [--setup <file>]                                               what is going right now
//   "Tool Runner.exe" catalog                                                               every refusal and failure of its own: its code, what it means, what to do
//   "Tool Runner.exe" lod --setup <file> --step <step>                                      the mods a LOD step builds from, with their pages
//   "Tool Runner.exe" restore [--setup <file>] [--late-start-settled]                       put back an interrupted run
//   "Tool Runner.exe" undo --setup <file>                                                   the setup's last run undone: its outputs and lists as before it
//   "Tool Runner.exe" import --file <setup file> [--name <setup name>]                      a setup from elsewhere brought into the Setups folder
//   "Tool Runner.exe" stop | stop-after [--run <folder>]                                    ask the running run (or only that one) to stop
//   "Tool Runner.exe" changes --setup <file> [--look]                                       what Mod Organizer changed, newest first
//   "Tool Runner.exe" tools --mo2 <ModOrganizer.exe> [--instance <folder>] [--add]          which tools it finds, where to get the rest; --add puts the found ones in Mod Organizer's list
//   "Tool Runner.exe" addon-check <file>                                                    what is wrong with an add-on file, in plain words
//   "Tool Runner.exe" bugreport [--setup <file>]                                            one zip for a bug report (the setup's last run), names masked
//   "Tool Runner.exe" share --setup <file> [--out <folder>]                                 a copy of the setup to share: its paths and commands taken out
//   "Tool Runner.exe" mcp                                                                   an AI assistant's connection (Mcp.cs): one JSON message a line, in and out
// --json after run, retry, check, preview, dryrun, status, catalog, changes or tools prints one JSON object and nothing else (Reports.cs)
// exit 0 = finished / clean / would start / idle, 1 = failed / refused / a run was cut off, 2 = stopped, 3 = bad arguments
//      (an unknown command, a missing option, one the command does not have or one without what it names, a file that is not
//      there or is no setup), 5 = (status) a run is going (4 is not used)
public static class Cli
{
	// What the window itself is started with (App.OnStartup): nothing, the off-screen pictures, a start from Mod Organizer's
	// Tools menu. Anything else typed is a command - a known one is carried out, an unknown one is said to be none. It never
	// opens the window: a script with a misspelt command would sit behind a window nobody asked for, waiting on nothing
	public static bool Handles(string[] a_args) => a_args.Length > 0 && a_args[0] is not ("--snapshot" or "--page" or "--for-profile");

	// one JSON object on the output and nothing else: no line of words before or after it
	static bool Json(string[] a_args) => a_args.Contains("--json");

	static int Print(System.Text.Json.Nodes.JsonObject a_o, int a_exit)
	{
		Console.WriteLine(Reports.Text(a_o));
		return a_exit;
	}

	static string? Opt(string[] a_args, string a_name)
	{
		var i = Array.IndexOf(a_args, a_name);
		return i >= 0 && i + 1 < a_args.Length ? a_args[i + 1] : null;
	}

	// What each command takes: the options that name something (what they name follows), its switches, and how many words
	// of its own it takes with no option before them
	static readonly Dictionary<string, (string[] Named, string[] Switches, int Words)> Takes = new(StringComparer.Ordinal) {
		["run"] = (["--setup", "--only", "--from", "--until"], ["--json"], 0),
		["retry"] = (["--setup"], ["--json"], 0),
		["check"] = (["--setup"], ["--json"], 0),
		["preview"] = (["--setup", "--only", "--from", "--until"], ["--json"], 0),
		["dryrun"] = (["--setup", "--only", "--from", "--until"], ["--json"], 0),
		["status"] = (["--setup"], ["--json"], 0),
		["catalog"] = ([], ["--json"], 0),
		["lod"] = (["--setup", "--step"], [], 0),
		["restore"] = (["--setup"], ["--late-start-settled"], 0),
		["undo"] = (["--setup"], [], 0),
		["stop"] = (["--run"], [], 0),
		["stop-after"] = (["--run"], [], 0),
		["import"] = (["--file", "--name"], [], 0),
		["changes"] = (["--setup"], ["--look", "--json"], 0),
		["bugreport"] = (["--setup"], [], 0),
		["tools"] = (["--mo2", "--instance"], ["--add", "--json"], 0),
		["addon-check"] = ([], [], 1),
		["share"] = (["--setup", "--out"], [], 0),
		["mcp"] = ([], [], 0),
	};

	// What was typed that its command does not take, in words (null: all of it is the command's, or the word is no command). Passed
	// over without a word, "run --setup x --form texgen" (a slip for --from) and "run --setup x --only" (the step forgotten) would
	// both run every step of the setup
	public static string? NotTaken(string[] a_args)
	{
		if (a_args.Length == 0 || !Takes.TryGetValue(a_args[0], out var takes)) {
			return null;
		}
		var given = new HashSet<string>(StringComparer.Ordinal);
		var words = 0;
		for (var i = 1; i < a_args.Length; ++i) {
			var a = a_args[i];
			if (takes.Switches.Contains(a)) {
				continue;
			}
			if (takes.Named.Contains(a)) {
				if (i + 1 >= a_args.Length || a_args[i + 1].StartsWith("--", StringComparison.Ordinal)) {
					return $"{a} needs what it names right after it";
				}
				if (!given.Add(a)) {
					return $"{a} is given twice";
				}
				++i;
			} else if (a.StartsWith("--", StringComparison.Ordinal)) {
				return $"{a} is no option of {a_args[0]} " + (takes.Named.Length + takes.Switches.Length == 0 ? "(it takes none)" : $"(it takes: {string.Join(", ", takes.Named.Concat(takes.Switches))})");
			} else if (++words > takes.Words) {
				return $"\"{a}\" is not expected there - what an option names goes right after the option, and a name or a path with a blank in it goes in quotes";
			}
		}
		// (the one step alone was run, and the other option passed over without a word)
		if (given.Contains("--only") && (given.Contains("--from") || given.Contains("--until"))) {
			return "--only runs one step: it does not go with --from or --until";
		}
		return null;
	}

	// the refusal this command printed, if it printed one (Said, WriteRefusal)
	static string? _refused;

	public static int Execute(string[] a_args)
	{
		// (an AI app talks to it through the streams it started it with: no console is joined, and nothing else is printed)
		if (a_args is ["mcp"]) {
			return Mcp.Serve();
		}
		_refused = null;
		var code = Carry(a_args);
		// a run or retry that was refused before it made a record: its answer kept under its own process number, for whoever
		// started it apart and cannot read what it printed (an AI assistant's start, Mcp)
		if (code != 0 && _refused != null && a_args.Length > 0 && a_args[0] is "run" or "retry") {
			Engine.WriteStartResult(code, _refused);
		}
		return code;
	}

	// a start that may not use its data folder: said as any refusal, exit 1 (the AI server too: its app reads the reason off its error stream)
	public static int CannotStart(string[] a_args, string a_why)
	{
		if (a_args is ["mcp"]) {
			Console.Error.WriteLine(a_why);
			return 1;
		}
		ConsoleAttach.ToParent();
		Said(a_args, a_why);
		return 1;
	}

	static int Carry(string[] a_args)
	{
		ConsoleAttach.ToParent();
		// before anything is looked at or started
		if (NotTaken(a_args) is { } slip) {
			Said(a_args, slip);
			return 3;
		}
		try {
			// (a setup named here may be the one a cut-off rename left without its tools' settings)
			if (a_args[0] is "run" or "retry" or "check" or "preview" or "dryrun" or "restore" or "undo" or "changes" or "tools" or "lod") {
				SetupFiles.FinishRename(AppPaths.Runs);
			}
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			// (the command goes on: it says itself what it finds missing)
		}
		try {
			return a_args[0] switch {
				"run" => Run(a_args),
				"retry" => RetryCmd(a_args),
				"check" => Check(a_args),
				"preview" => Preview(a_args),
				"dryrun" => DryRunCmd(a_args),
				"status" => StatusCmd(a_args),
				"catalog" => CatalogCmd(a_args),
				"lod" => Lod(a_args),
				"restore" => RestoreCmd(a_args),
				"undo" => UndoCmd(a_args),
				"stop" or "stop-after" => Stop(a_args[0], Opt(a_args, "--run")),
				"import" => Import(a_args),
				"changes" => Changes(a_args),
				"bugreport" => BugReportCmd(a_args),
				"tools" => ToolsCmd(a_args),
				"addon-check" => AddOnCheckCmd(a_args),
				"share" => ShareCmd(a_args),
				"--help" or "-h" or "/?" or "help" => Help(),
				"--version" or "version" => Version(),
				_ => Unknown(a_args),
			};
		} catch (ArgumentException e) {
			// what was typed is wrong: an option left out, a file it names that is not there or is no setup (Named)
			Said(a_args, e.Message);
			// (the window that started a run whose setup is gone by now reads the reason here)
			if (a_args[0] == "run") {
				WriteRefusal(e.Message);
			}
			return 3;
		} catch (Exception e) when (Refused(e)) {
			Said(a_args, e.Message);
			return 1;
		} catch (Exception e) {
			// never Windows' crash box (a window on the player's screen): said, logged, exit 1
			Said(a_args, "something went wrong - " + e.GetType().Name + ": " + e.Message);
			App.LogCrash(e);
			return 1;
		}
	}

	// the disk or Windows refused, a file the command reads on its way is damaged (a run's record, Mod Organizer's own), or the
	// program itself says no (Mod Organizer is open): its plain reason, and no crash note for what is no fault of the program
	public static bool Refused(Exception a_e) =>
		a_e is IOException or UnauthorizedAccessException or InvalidDataException or System.Text.Json.JsonException or Mo2BusyException or Mo2OpenException or StepFailedException;

	// a command that could not be carried out: in words, or as the one JSON object a script was promised
	static void Said(string[] a_args, string a_error)
	{
		_refused = a_error;
		var why = Explain.For("", a_error);
		if (Json(a_args)) {
			Console.WriteLine(Reports.Text(new System.Text.Json.Nodes.JsonObject { ["schema"] = Reports.Schema, ["program"] = Brand.Name, ["command"] = a_args[0], ["error"] = a_error,
				["code"] = why?.Code, ["means"] = why?.What, ["todo"] = why?.Todo }));
		} else {
			Console.WriteLine("Tool Runner: " + string.Join(Environment.NewLine, Explain.Lines("", a_error)));
		}
	}

	static int Unknown(string[] a_args)
	{
		Said(a_args, $"\"{a_args[0]}\" is no command");
		if (!Json(a_args)) {
			Help();
		}
		return 3;
	}

	static int Help()
	{
		Console.WriteLine("Tool Runner - run | retry | check | preview | dryrun | status | catalog | lod | restore | undo | stop | stop-after | changes | import | bugreport | share | tools | addon-check | mcp");
		foreach (var (command, takes) in Takes.Where(t => t.Value.Named.Length + t.Value.Switches.Length + t.Value.Words > 0)) {
			var options = takes.Named.Select(n => $"{n} <{n[2..] switch { "only" or "from" or "until" or "step" => "step", "setup" => "name or file", "run" or "instance" or "out" => "folder", "name" => "name", _ => "file" }}>");
			Console.WriteLine($"  {command} {string.Join(" ", (takes.Words > 0 ? options.Append("<file>") : options).Concat(takes.Switches))}");
		}
		Console.WriteLine("  --json prints one JSON object. What each command does and the exit codes: https://github.com/izzybinbizzy/Tool-Runner/wiki");
		return 0;
	}

	static int Version()
	{
		Console.WriteLine($"{Brand.Name} {MainWindow.AppVersion}");
		return 0;
	}

	// a copy of the setup another player can import - paths of this PC and its commands taken out
	static int ShareCmd(string[] a_args)
	{
		var setup = Loaded(SetupArg(a_args));
		var (outFile, removed) = SetupShare.Write(setup, Opt(a_args, "--out") is { } o ? Path.GetFullPath(o) : Path.Combine(AppPaths.Data, "Shared setups"), MainWindow.AppVersion);
		Console.WriteLine($"shared copy: {outFile}");
		foreach (var r in removed) {
			Console.WriteLine("  taken out: " + r);
		}
		return 0;
	}

	// the newest run of the setup (or of any setup), zipped with its logs for a bug report; prints where the zip is
	static int BugReportCmd(string[] a_args)
	{
		var setup = Opt(a_args, "--setup") is { } s ? SetupNamed(s, AppPaths.Setups) : null;
		var run = Journal.All(AppPaths.Runs).FirstOrDefault(j => setup == null || string.Equals(j.SetupFile, setup, StringComparison.OrdinalIgnoreCase));
		var zip = BugReport.Make(AppPaths.Data, run, Path.Combine(AppPaths.Data, "Bug reports"), MainWindow.AppVersion);
		Console.WriteLine($"bug report: {zip}");
		Console.WriteLine($"attach it to an issue: {BugReport.Issues}");
		return 0;
	}

	static string SetupArg(string[] a_args)
	{
		var typed = Opt(a_args, "--setup") ?? throw new ArgumentException("--setup <setup> is needed: a setup's name, or its file");
		var file = SetupNamed(typed, AppPaths.Setups);
		// (a file that is not there is each command's own to answer: a dry run's answer to a script names it as a refusal)
		if (File.Exists(file) || !Setup.PlainName(typed)) {
			return file;
		}
		// a name that is not there is said with those that are, never as a file that does not read
		var there = Mcp.Setups(AppPaths.Setups).Select(s => s.Name).ToList();
		throw new ArgumentException($"there is no setup \"{typed}\" - " +
			(there.Count == 0 ? $"none is in {AppPaths.Setups}" : $"the setups are: {string.Join(", ", there)}; one that stands elsewhere is named by its file"));
	}

	// A setup as it was typed: a file, or the name the window shows, with or without ".json" - then the one in a_setups. What
	// names neither comes back as the file it would be (a run's record still names a setup that is gone)
	public static string SetupNamed(string a_typed, string a_setups)
	{
		var file = Path.GetFullPath(a_typed);
		if (File.Exists(file) || !Setup.PlainName(a_typed)) {
			return file;
		}
		var own = Path.GetFullPath(Path.Combine(a_setups, a_typed + ".json"));
		return File.Exists(own) ? own : Path.Combine(a_setups, a_typed) is var with && File.Exists(with) ? Path.GetFullPath(with) : file;
	}

	// what the command line names, read: a file that is not there or is no setup is what was typed (exit 3), never a fault found
	// while the command works (exit 1)
	static T Named<T>(Func<T> a_read)
	{
		try {
			return a_read();
		} catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException or InvalidDataException or System.Text.Json.JsonException) {
			throw new ArgumentException(e.Message, e);
		}
	}

	static int Run(string[] a_args)
	{
		var setup = SetupArg(a_args);
		return RunOne(new RunRequest(setup, AppPaths.Data, Opt(a_args, "--only"), Opt(a_args, "--from"), Opt(a_args, "--until")), Json(a_args));
	}

	static int RetryCmd(string[] a_args)
	{
		var setup = SetupArg(a_args);
		var last = Journal.All(AppPaths.Runs).FirstOrDefault(j => string.Equals(j.SetupFile, setup, StringComparison.OrdinalIgnoreCase));
		if (last == null) {
			Said(a_args, "this setup has no run to start again");
			return 1;
		}
		if (Retry.Request(last, AppPaths.Data) is not { } req) {
			Said(a_args, last.Live && last.OwnerAlive ? "another run is going - wait for it, or stop it in the window" : last.Unfinished ? "its last run did not finish - put the profile back first (restore)" : "its last run finished - nothing to run again");
			return 1;
		}
		if (!Json(a_args)) {
			Console.WriteLine($"starting again from {StepCatalog.Name(req.From!)}");
		}
		return RunOne(req, Json(a_args), "retry");
	}

	// the run's record as it stands on disk at its end (null: a refused start made none, or it no longer reads)
	static Journal? Ended(RunOutcome a_outcome)
	{
		try {
			return a_outcome.Folder == null ? null : Journal.Load(a_outcome.Folder);
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidDataException) {
			return null;
		}
	}

	static int RunOne(RunRequest a_req, bool a_json = false, string a_command = "run")
	{
		Speak(a_req.SetupFile);
		// the run's log on the command line while it goes; a script that asked for JSON gets its one object and nothing else
		var outcome = Runner.Run(a_json ? a_req : a_req with { Echo = Console.WriteLine });
		var ended = Ended(outcome);
		if (a_json) {
			Console.WriteLine(Reports.Text(Reports.Outcome(outcome, ended, a_command)));
		} else if (ended != null) {
			// the verdict, then what the run did in a few lines
			Console.WriteLine(outcome.Verdict);
			foreach (var line in RunSummary.Of(ended).Lines()) {
				Console.WriteLine(line);
			}
		} else {
			foreach (var line in Explain.Lines("", outcome.Verdict)) {
				Console.WriteLine(line);
			}
		}
		if (outcome.Folder == null) {
			WriteRefusal(outcome.Verdict);
		}
		return outcome.State switch {
			RunState.Finished => 0,
			RunState.Stopped => 2,
			_ => 1,
		};
	}

	// refused before anything changed: the window reads the reason here
	static void WriteRefusal(string a_why)
	{
		_refused = a_why;
		try {
			Directory.CreateDirectory(AppPaths.Runs);
			Files.WriteAtomic(Engine.RefusalFile, a_why);
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			// (the reason was printed already; a window started later reads it as "no reason given")
		}
	}

	static int Check(string[] a_args)
	{
		var setup = Loaded(SetupArg(a_args));
		var mo2 = Mo2Instance.Load(setup.Mo2Exe, setup.Mo2Instance);
		var issues = Preflight.Whole(setup, mo2);
		var ready = !issues.Any(i => i.Blocking);
		if (Json(a_args)) {
			return Print(Reports.Check(setup, issues), ready ? 0 : 1);
		}
		foreach (var i in issues) {
			Console.WriteLine($"{(i.Blocking ? "BLOCKS" : "note  ")}  {(i.Step == "" ? "" : StepCatalog.Name(i.Step) + ": ")}{i.Text}");
			// what stops a run comes with what to do about it
			if (i.Blocking && Explain.For(i.Step, i.Text) is { } why) {
				Console.WriteLine($"        What to do: {why.Todo}{(why.Code == null ? "" : $" [{why.Code}]")}");
			}
		}
		Console.WriteLine(ready ? "READY" : "NOT READY");
		return ready ? 0 : 1;
	}

	// everything a start would meet and then do, and nothing started: exit 0 = it would start, 1 = it would be refused
	static int DryRunCmd(string[] a_args)
	{
		var file = SetupArg(a_args);
		var report = DryRun.Make(new RunRequest(file, AppPaths.Data, Opt(a_args, "--only"), Opt(a_args, "--from"), Opt(a_args, "--until")));
		var usual = Engine.UsualTimes(file);
		TimeSpan? Usual(string a_key) => usual.TryGetValue(a_key, out var t) ? t : null;
		if (Json(a_args)) {
			return Print(Reports.DryRun(report, Usual), report.Starts ? 0 : 1);
		}
		Console.WriteLine("DRY RUN - nothing is started and nothing is changed.");
		foreach (var l in report.Lines(Usual)) {
			Console.WriteLine(l);
		}
		return report.Starts ? 0 : 1;
	}

	// every refusal and failure the program knows as its own, by its code (the guide's list is made from this)
	static int CatalogCmd(string[] a_args)
	{
		if (Json(a_args)) {
			return Print(Reports.Catalog(), 0);
		}
		foreach (var e in RunnerErrors.Listed) {
			Console.WriteLine($"{e.Code}  {e.What}");
			Console.WriteLine($"        {e.Todo}");
		}
		return 0;
	}

	// what is going right now: exit 0 = nothing, 5 = a run is going, 1 = a run was cut off and its profile is not back
	static int StatusCmd(string[] a_args)
	{
		var s = RunStatus.Take(AppPaths.Data, Opt(a_args, "--setup") is { } f ? SetupNamed(f, AppPaths.Setups) : null);
		// (a setup that is gone and still has its runs is answered; a slip in its name read as "no run yet")
		if (Opt(a_args, "--setup") is { } typed && s is { Run: null, Interrupted: null, Last: null } && !File.Exists(SetupNamed(typed, AppPaths.Setups))) {
			SetupArg(a_args);
			throw new ArgumentException($"there is no setup file {typed}");
		}
		var exit = s.Run != null ? 5 : s.Interrupted != null ? 1 : 0;
		if (Json(a_args)) {
			return Print(Reports.Status(s, MainWindow.AppVersion), exit);
		}
		foreach (var l in RunStatus.Lines(s)) {
			Console.WriteLine(l);
		}
		return exit;
	}

	static int Preview(string[] a_args)
	{
		var setup = Loaded(SetupArg(a_args));
		var mo2 = Mo2Instance.Load(setup.Mo2Exe, setup.Mo2Instance);
		var usual = Engine.UsualTimes(setup.File);
		var p = RunPreview.Build(setup, mo2, Runner.Plan(setup, Opt(a_args, "--only"), Opt(a_args, "--from"), Opt(a_args, "--until")), DryRun.LastOf(setup, mo2, AppPaths.Data));
		if (Json(a_args)) {
			return Print(Reports.Preview(setup, p, k => usual.TryGetValue(k, out var t) ? t : null), 0);
		}
		foreach (var l in p.Lines(k => usual.TryGetValue(k, out var t) ? t : null)) {
			Console.WriteLine(l);
		}
		return 0;
	}

	static int Lod(string[] a_args)
	{
		var setup = Loaded(SetupArg(a_args));
		var step = Opt(a_args, "--step") ?? throw new ArgumentException("--step <step> is needed (grass, texgen, dyndolod, treelodgen, xlodgen, anvillod, easylod)");
		if (!LodGuide.Applies(step)) {
			throw new ArgumentException($"\"{step}\" is not a LOD step");
		}
		var mo2 = Mo2Instance.Load(setup.Mo2Exe, setup.Mo2Instance);
		if (LodGuide.SetupNote(setup, mo2, step) is { } note) {
			Console.WriteLine("note    " + note);
		}
		foreach (var (title, url) in LodGuide.DocsFor(setup, mo2, step)) {
			Console.WriteLine($"help    {title}: {url}");
		}
		foreach (var h in LodGuide.Find(setup, mo2, step)) {
			Console.WriteLine($"mod     {h.Mod} ({h.What}){(h.Page == null ? "" : "  " + h.Page)}");
		}
		return 0;
	}

	// --look notes what changed since the last look first (refused while a run goes: its changes would read as made outside it)
	static int Changes(string[] a_args)
	{
		var setup = Loaded(SetupArg(a_args));
		var mo2 = Mo2Instance.Load(setup.Mo2Exe, setup.Mo2Instance);
		var dir = Mo2Changes.Dir(AppPaths.Data, mo2);
		int? looked = null;
		if (a_args.Contains("--look")) {
			if (Mo2Changes.RecordOutside(mo2, AppPaths.Data) is not { } n) {
				Said(a_args, "not looked: a run is going or did not finish - its changes would read as made outside Tool Runner");
				return 1;
			}
			looked = n;
			if (!Json(a_args)) {
				Console.WriteLine($"{n} new change(s)");
			}
		}
		var since = Mo2Changes.WatchedSince(dir);
		if (Json(a_args)) {
			return Print(Reports.Changes(setup, since, looked, Enumerable.Reverse(Mo2Changes.Shown(Mo2Changes.Read(dir), setup.ChangesHideProfiles, setup.ChangesHideMods))), 0);
		}
		Console.WriteLine(since == null ? "not watched yet - a run or a look starts it" : $"watched since {since.Value.ToString("yyyy-MM-dd HH:mm", InvariantCulture)}");
		foreach (var r in Enumerable.Reverse(Mo2Changes.Shown(Mo2Changes.Read(dir), setup.ChangesHideProfiles, setup.ChangesHideMods))) {
			Console.WriteLine($"{r.When.ToString("yyyy-MM-dd HH:mm", InvariantCulture)}  {r.Mod}: {r.What}  [{(r.Profiles.Count == 0 ? "Mod Organizer" : string.Join(", ", r.Profiles))}]  {r.Who}");
		}
		return 0;
	}

	// for modders: addon-check <file>, exit 0 = it is right
	static int AddOnCheckCmd(string[] a_args)
	{
		if (a_args.Length < 2) {
			Console.WriteLine("addon-check needs the add-on file");
			return 3;
		}
		var file = Path.GetFullPath(a_args[1]);
		// the mod's folder is the one above the add-on folder, when it sits in one
		var parent = Path.GetDirectoryName(file);
		var mod = AddOns.IsFolderInMod(Path.GetFileName(parent)) ? Path.GetDirectoryName(parent) : null;
		var problems = AddOns.Problems(Named(() => Files.ReadSharedText(file)), mod);
		Console.WriteLine(problems.Count == 0 ? "It is right." : string.Join(Environment.NewLine, problems));
		return problems.Count == 0 ? 0 : 1;
	}

	// (a setup that does not read is refused by the run itself, in words)
	static void Speak(string a_file)
	{
		try {
			Vortex.Spoken = Vortex.Is(Setup.Load(a_file).Mo2Exe);
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or System.Text.Json.JsonException or ArgumentException) {
		}
	}

	// a setup of a command, whose mod manager every message then names
	static Setup Loaded(string a_file)
	{
		var setup = Named(() => Setup.Load(a_file));
		Vortex.Spoken = Vortex.Is(setup.Mo2Exe);
		return setup;
	}

	// the first-start helper: tools --mo2 <ModOrganizer.exe or Vortex.exe> [--instance <folder>] [--add]
	static int ToolsCmd(string[] a_args)
	{
		if (Opt(a_args, "--mo2") is not { } exe) {
			Said(a_args, "tools needs --mo2 <ModOrganizer.exe or Vortex.exe>");
			return 3;
		}
		var mo2 = Named(() => Mo2Instance.Load(exe, Opt(a_args, "--instance")));
		var rows = ToolFinder.Find(mo2);
		if (Json(a_args)) {
			return Print(Reports.Tools(rows, a_args.Contains("--add") ? ToolFinder.AddFound(mo2, rows) : null), 0);
		}
		foreach (var r in rows) {
			Console.WriteLine(r.State switch {
				ToolFinder.Found.Listed => $"{r.Tool.Name}: in the list",
				ToolFinder.Found.NotListed => $"{r.Tool.Name}: found, not in the list - {r.Binary}",
				_ => $"{r.Tool.Name}: not found - {r.Tool.Where}: {r.Tool.Page}",
			});
		}
		if (a_args.Contains("--add")) {
			var added = ToolFinder.AddFound(mo2, rows);
			Console.WriteLine(added.Count == 0 ? "nothing to add" : $"added to {(mo2.Vortex == null ? "Mod Organizer's" : "this program's")} list: {string.Join(", ", added)}");
		}
		return 0;
	}

	// the setup's last run that left anything undone: undo --setup <file>
	static int UndoCmd(string[] a_args)
	{
		var setup = SetupArg(a_args);
		var j = Journal.All(AppPaths.Runs).Where(j => !j.Undone && (j.Unfinished || RunUndo.LeftSomething(j)) && string.Equals(j.SetupFile, setup, StringComparison.OrdinalIgnoreCase)).OrderByDescending(j => j.Place).FirstOrDefault();
		if (j == null) {
			Console.WriteLine("nothing to undo: this setup has no run that changed anything");
			return 0;
		}
		Vortex.Spoken = Vortex.Is(j.Mo2Exe);
		var r = Runner.Undo(j);
		Console.WriteLine(r.Verdict);
		return r.State == RunState.Restored ? 0 : 1;
	}

	static int RestoreCmd(string[] a_args)
	{
		var setup = Opt(a_args, "--setup") is { } s ? SetupNamed(s, AppPaths.Setups) : null;
		var j = Journal.All(AppPaths.Runs).FirstOrDefault(j => j.Unfinished && !j.OwnerAlive && (setup == null || string.Equals(j.SetupFile, setup, StringComparison.OrdinalIgnoreCase)));
		if (j == null) {
			Console.WriteLine("nothing to put back: no run was interrupted");
			return 0;
		}
		Vortex.Spoken = Vortex.Is(j.Mo2Exe);
		// a start Windows never answered: put back only when the command says it has settled (the window asks instead)
		var r = Runner.Restore(j, a_args.Contains("--late-start-settled", StringComparer.Ordinal));
		Console.WriteLine(r.Verdict);
		return r.State == RunState.Restored ? 0 : 1;
	}

	// the name a setup from elsewhere is kept under (SetupShare.PlainNameOf)
	public static string? ImportName(string a_given) => SetupShare.PlainNameOf(a_given);

	// a setup file from elsewhere brought into the Setups folder: import --file <setup json> [--name <setup name>]
	// (the window does the same from New setup > Import a setup file: SetupShare.BringIn)
	static int Import(string[] a_args)
	{
		var file = Opt(a_args, "--file") ?? throw new ArgumentException("--file <setup file> is needed");
		var got = Named(() => SetupShare.BringIn(file, Opt(a_args, "--name"), AppPaths.Setups, false, AppPaths.Data));
		if (got.NoName) {
			throw new ArgumentException(got.Lines[0] + ": give it a name with --name <setup name>");
		}
		if (got.NotASetup) {
			throw new ArgumentException(got.Lines[0]);
		}
		foreach (var line in got.Lines) {
			Console.WriteLine(line);
		}
		return got.File == null ? 1 : 0;
	}

	// a_run: the folder of the one run to stop (an AI assistant's stop, Mcp): that run, or nothing - never one that started in its
	// place since
	static int Stop(string a_what, string? a_run = null)
	{
		var j = Engine.Active();
		if (a_run != null) {
			if (j == null || !Files.SamePath(j.Folder, a_run)) {
				Console.WriteLine("that run is no longer going - nothing was asked to stop");
				return 0;
			}
			Commands.Send(j.Folder, a_what == "stop" ? "stop" : "stop after");
			Console.WriteLine(a_what == "stop" ? "asked to stop now (safely)" : "asked to stop after the running step");
			return 0;
		}
		if (j == null) {
			Console.WriteLine("no run is going");
			return 0;
		}
		Commands.Send(j.Folder, a_what == "stop" ? "stop" : "stop after");
		Console.WriteLine(a_what == "stop" ? "asked to stop now (safely)" : "asked to stop after the running step");
		return 0;
	}
}
