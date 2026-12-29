// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json.Nodes;
using ToolRunner;
using ToolRunner.Steps;

namespace ToolRunner.Tests;

// The offline tests: every edge case proven against a fake Mod Organizer setup in a scratch folder (no real MO2, no game,
// nothing of the PC's own touched). Exit 0 = every test passed.
//   Runner.Tests.exe [<filter>]   (several names with a comma between them: "HungWindow,RealBoxes")
public static partial class Program
{
	static int s_pass, s_fail, s_notRun;
	static readonly List<string> Failures = [];

	public static int Main(string[] a_args)
	{
		CountTheTimeHad();
		// The regional settings of another player's Windows ("tr-TR": an "i" whose capital is another letter; "ar-SA", "th-TH": another
		// calendar; "de-DE": a comma in numbers), for the tests and every program they start: ToolRunnerCulture names them
		if (Environment.GetEnvironmentVariable("ToolRunnerCulture") is { Length: > 0 } culture) {
			System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.DefaultThreadCurrentCulture = System.Globalization.CultureInfo.GetCultureInfo(culture);
		}
		if (a_args.Length > 0 && a_args[0] == "-autorun") {
			return FakeAcmos(a_args);
		}
		// (by its name before its words: another stand-in takes the same ones)
		if (Path.GetFileNameWithoutExtension(Environment.ProcessPath) == "TreeLODGen") {
			return FakeTreeLodGen();
		}
		if (a_args.Contains("--autostart") && Environment.GetEnvironmentVariable("ToolRunnerFakeLauncher") is { } launcher) {
			return FakeLauncher(a_args, launcher);
		}
		if (a_args.Contains("--data") && a_args.Contains("--out") && a_args.Contains("--plugins")) {
			return FakeNgioByItself(a_args);
		}
		if (a_args.Length > 0 && (a_args[0] is "generate" or "--data" || a_args.Contains("--output"))) {
			return FakeLodTool(a_args);
		}
		if (a_args is ["--live-vortex", var vortex, var program, .. var more]) {
			return LiveVortex(vortex, program, string.Join(" ", more));
		}
		if (a_args.Length > 1 && a_args[0] == "world") {
			return FakeEasyLod(a_args);
		}
		if (a_args.Length > 1 && a_args[0] == "-window") {
			return StandInWindow(a_args[1]);
		}
		if (a_args.Length > 2 && a_args[0] == "-hooked") {
			return StandInHooked(a_args[1], a_args[2]);
		}
		if (Path.GetFileNameWithoutExtension(Environment.ProcessPath) == "Synthesis") {
			return FakeSynthesis();
		}
		if (a_args.Length > 2 && a_args[0] == "-live") {
			return Live(a_args[1], a_args[2], a_args.ElementAtOrDefault(3), a_args.ElementAtOrDefault(4));
		}
		if (a_args.Length > 3 && a_args[0] == "-livesynthesis") {
			return Live(a_args[1], a_args[2], a_synthesis: a_args[3]);
		}
		if (a_args.Length > 2 && a_args[0] == "-liveinstalled") {
			return Live(a_args[1], a_args[2], a_installed: true);
		}
		if (a_args.Length > 2 && a_args[0] == "-livecommands") {
			return Live(a_args[1], a_args[2], a_commands: true);
		}
		if (a_args.Length > 2 && a_args[0] == "-livebig") {
			return Live(a_args[1], a_args[2], a_big: 3500);
		}
		if (a_args.Length > 3 && a_args[0] == "-liveeasylod") {
			return Live(a_args[1], a_args[2], a_easyLod: a_args[3]);
		}
		if (a_args.Length > 6 && a_args[0] == "-livenight") {
			return Live(a_args[1], a_args[2], a_synthesis: a_args[3], a_pgPatcher: a_args[4], a_pandora: a_args[5], a_easyLod: a_args[6], a_night: true);
		}
		if (a_args.Length > 6 && a_args[0] == "-stage") {
			return Live(a_args[1], a_args[2], a_synthesis: a_args[3], a_pgPatcher: a_args[4], a_pandora: a_args[5], a_easyLod: a_args[6], a_night: true, a_stage: true);
		}
		if (a_args.Length > 3 && a_args[0] == "-liveacmos") {
			return Live(a_args[1], a_args[2], a_acmos: a_args[3]);
		}
		if (a_args.Length > 3 && a_args[0] == "-liverootbuilder") {
			return Live(a_args[1], a_args[2], a_rootBuilder: a_args[3]);
		}
		if (Path.GetFileName(Environment.ProcessPath)!.StartsWith("Pandora Behaviour Engine", StringComparison.Ordinal)) {
			return FakePandora();
		}
		if (Path.GetFileName(Environment.ProcessPath) == "PGPatcher.exe") {
			return FakePgPatcher(a_args);
		}
		if (Path.GetFileName(Environment.ProcessPath) == "Nemesis Unlimited Behavior Engine.exe") {
			return FakeNemesis();
		}
		if (Path.GetFileName(Environment.ProcessPath) == "FasterNGIO.exe") {
			return FakeFasterNgio(a_args);
		}
		if (Path.GetFileName(Environment.ProcessPath) == "Set Me Up.exe") {
			return ToolToSetUp();
		}
		if (Path.GetFileName(Environment.ProcessPath) == "SkyrimSE.exe") {
			return StandInGame();
		}
		if (Path.GetFileName(Environment.ProcessPath) == "ModOrganizer.exe") {
			return StandInMo2();
		}
		if (Path.GetFileNameWithoutExtension(Environment.ProcessPath) == "LivePatcher") {
			return LivePatcher(a_args);
		}
		// (the window opens in Windows' language until one is picked: no test goes by the PC it runs on)
		ToolRunner.App.WindowWords.WindowsSpeaks = () => System.Globalization.CultureInfo.InvariantCulture;
		ToolFinder.OnTheDrive = false;
		if (a_args is ["--snapshot", _, ..]) {
			return LookOver(a_args);
		}
		if (Environment.GetEnvironmentVariable(WalkVariable) != null && a_args is ["--for-profile", ..]) {
			return WindowAgain(a_args);
		}
		if (Environment.GetEnvironmentVariable(WalkVariable) != null && ToolRunner.App.Cli.Handles(a_args)) {
			WalkTools();
			return ToolRunner.App.Program.Main(a_args);
		}
		// (a stand-in for a tool started with nothing to do would run the tests themselves, and wait for this very run to end)
		if (a_args.Length == 0 && Path.GetFileName(Environment.ProcessPath)?.StartsWith("Vortex test tool", StringComparison.Ordinal) == true) {
			return 3;
		}
		if (a_args is ["-walk", .. var parts]) {
			return Walk(parts);
		}
		if (a_args is ["-upgrade", var oldTests]) {
			return Upgrade(oldTests);
		}
		if (a_args is ["-race", var rounds, var atOnce]) {
			return Race(int.Parse(rounds, System.Globalization.CultureInfo.InvariantCulture), int.Parse(atOnce, System.Globalization.CultureInfo.InvariantCulture));
		}
		if (a_args is ["-chaos", var times, var longest]) {
			return Chaos(int.Parse(times, System.Globalization.CultureInfo.InvariantCulture), int.Parse(longest, System.Globalization.CultureInfo.InvariantCulture));
		}
		if (a_args is ["-full", var disk, var small, var least, var most, var by]) {
			return (disk == "undo" ? UndoOnAFullDisk : disk == "settings" ? SettingsOnAFullDisk : disk == "backups" ? BackupsOnAFullDisk : disk == "unplug" ? DriveUnplugged : (Func<string, int, int, int, int>)DiskFull)(small, int.Parse(least, System.Globalization.CultureInfo.InvariantCulture), int.Parse(most, System.Globalization.CultureInfo.InvariantCulture), int.Parse(by, System.Globalization.CultureInfo.InvariantCulture));
		}
		if (a_args.Length > 1 && a_args[0] == "-fuzz") {
			return Fuzz(double.Parse(a_args[1], System.Globalization.CultureInfo.InvariantCulture), a_args.Length > 2 ? int.Parse(a_args[2], System.Globalization.CultureInfo.InvariantCulture) : Environment.TickCount);
		}
		if (a_args is ["-big", var lists, var bigRoot, var bigFiles]) {
			return Big(lists, bigRoot, int.Parse(bigFiles, System.Globalization.CultureInfo.InvariantCulture));
		}
		if (a_args.Length > 1 && a_args[0] == "-setup") {
			return MakeSetup(a_args[1]);
		}
		if (Path.GetFileNameWithoutExtension(Environment.ProcessPath) == "LiveNetTool") {
			return LiveTool(a_args);
		}
		if (Path.GetFileNameWithoutExtension(Environment.ProcessPath) == "nxmhandler") {
			File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "answer.txt"), MessageBoxW(0, "A nxm handler from a different Mod Organizer installation has been registered. Do you want to replace it?", "Change Handler?", 4)
				.ToString(System.Globalization.CultureInfo.InvariantCulture));
			return 0;
		}
		if (Path.GetFileNameWithoutExtension(Environment.ProcessPath) == "LandscapeFixer") {
			return FakeLauncher(a_args);
		}
		if (Path.GetFileNameWithoutExtension(Environment.ProcessPath) is "xLODGenx64" or "TexGenx64" or "DynDOLODx64") {
			return FakeLodTool(Path.GetFileNameWithoutExtension(Environment.ProcessPath)![..^3], a_args);
		}
		// ("-part 2/3": every third test, from the second one on - three machines share the whole of them. Never three at once on one: many stand in for
		// the same programs)
		var part = (Of: 1, Mine: 1);
		if (a_args is ["-part", var share]) {
			if (share.Split('/') is not [var mine, var of] || !int.TryParse(mine, out part.Mine) || !int.TryParse(of, out part.Of) || part.Mine < 1 || part.Mine > part.Of) {
				Console.WriteLine("-part wants 1/3, 2/3 or 3/3, not " + share);
				return 1;
			}
		}
		var filter = a_args.Length > 0 && a_args[0] != "-part" ? a_args[0] : "";
		// (a stand-in started with words nothing above knows would run the tests themselves, and wait for this very run to end)
		if (filter.StartsWith('-') && filter != CutOffWord) {
			Console.WriteLine($"nothing here is started with {filter}");
			return 3;
		}
		// (as the program itself does at its start: the tests open windows too)
		Wine.GiveFonts(Path.Combine(ToolRunner.App.FontPick.Folder, "Jost.ttf"));
		NotThisPc();
		// a real run of the program on this PC holds the real run lock
		// (programs a test starts to run beside each other share one: it names it for them)
		Runner.LockScope = Environment.GetEnvironmentVariable("ToolRunnerLockScope") ?? " tests " + Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture);
		// (a test that holds the lock beside a run just ended wants its answer at once; the one about that wait sets it itself)
		Runner.LastChores = TimeSpan.Zero;
		// (a program with a console of its own would show it on the screen in use)
		Mo2Control.StartInstead = StartUnseen;
		// (what Mod Organizer is asked to start is these tests' own program then, not the one they test)
		Quiet.Program = null;
		if (a_args is [CutOffWord, var what, var setupFile, var dataDir]) {
			// (an error out of it is told and ends it: left to Windows, or to Wine's debugger, the dead process stays and is waited for)
			try {
				return CutOffChild(what, setupFile, dataDir);
			} catch (Exception e) {
				Console.WriteLine("THREW " + e);
				return 4;
			}
		}
		// nor this PC's own data: the tests' data folder stands beside them before anything asks for one, so an app-data
		// folder this PC chose for every copy of the program is never taken for theirs
		// (two runs from the same folder take turns: the data folder beside them is shared, and one run's clean-up would take it
		// from under the other)
		using var oneRun = new Mutex(false, "Local\\ToolRunnerTests " + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(AppContext.BaseDirectory.ToUpperInvariant())))[..16]);
		try {
			oneRun.WaitOne();
		} catch (AbandonedMutexException) {
			// the run before was stopped without letting go: the turn is this run's
		}
		ClearEarlier();
		var testData = Path.Combine(AppContext.BaseDirectory, Brand.Name + " Data");
		var madeData = !Directory.Exists(testData);
		Directory.CreateDirectory(testData);
		try {
			Console.WriteLine($"on .NET {Environment.Version}, {System.Runtime.InteropServices.RuntimeInformation.OSDescription}{(part.Of > 1 ? $", part {part.Mine} of {part.Of}" : "")}");
			RunAll(filter, part);
		} finally {
			// (made by this run: gone with it, a test that failed too; one that was there before stays as it was)
			if (madeData) {
				try {
					Directory.Delete(testData, true);
				} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
					Console.WriteLine("the tests' data folder could not be removed: " + e.Message);
				}
			}
		}
		Console.WriteLine();
		if (s_pass + s_fail + s_notRun == 0) {
			// (a slip in the filter is no pass)
			Console.WriteLine($"=== NO TEST has \"{filter}\" in its name ===");
			return 1;
		}
		var notRun = s_notRun > 0 ? $", {s_notRun} NOT RUN" : "";
		Console.WriteLine(s_fail == 0 && s_notRun == 0 ? $"=== ALL {s_pass} TESTS PASS ===" : $"=== {s_fail} FAILED, {s_pass} passed{notRun} ===");
		// (nor is a round in which none of them could run)
		return s_fail == 0 && s_pass > 0 ? 0 : 1;
	}

	// what a test that hangs left behind: the work of Linux's it still waits for, and the last lines of the newest log it wrote
	static string WhereItWaits()
	{
		var said = new List<string> { "      the last thing it found right: " + s_held };
		using (var writes = new Mutex(false, @"Local\" + Brand.Name + " data writes")) {
			try {
				if (writes.WaitOne(0)) {
					writes.ReleaseMutex();
				} else {
					said.Add("      somebody holds the turn to write into the data folder");
				}
			} catch (AbandonedMutexException) {
				writes.ReleaseMutex();
			}
		}
		try {
			foreach (var f in Directory.GetFiles(Path.GetTempPath(), "tool runner sh *")) {
				said.Add($"      {Path.GetExtension(f) switch { "" => "a shell's answer", var e => e }}, {(DateTime.UtcNow - File.GetLastWriteTimeUtc(f)).TotalMinutes:0} min old: {Files.ReadSharedText(f).Trim()}");
			}
			if (new DirectoryInfo(Path.Combine(Path.GetTempPath(), "Tool Runner tests")) is { Exists: true } all &&
			    all.EnumerateFiles("*.txt", SearchOption.AllDirectories).Where(f => f.Name is "log.txt" or "steps.txt").MaxBy(f => f.LastWriteTimeUtc) is { } log) {
				said.Add($"      {log.Name}, {(DateTime.UtcNow - log.LastWriteTimeUtc).TotalMinutes:0} min old: {string.Join(" | ", Files.ReadSharedText(log.FullName).TrimEnd().Split('\n').TakeLast(4).Select(l => l.Trim()))}");
			}
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			said.Add("      (what it left could not be read: " + e.Message + ")");
		}
		return string.Join("\n", said);
	}

	static void RunAll(string filter, (int Of, int Mine) a_part)
	{
		var tests = typeof(Program).GetMethods(System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)
			.Where(m => m.Name.StartsWith("T_", StringComparison.Ordinal) && filter.Split(',').Any(n => m.Name.Contains(n, StringComparison.OrdinalIgnoreCase))).OrderBy(m => m.MetadataToken).Where((_, i) => i % a_part.Of == a_part.Mine - 1);
		foreach (var t in tests) {
			var sw = Stopwatch.StartNew();
			// every test begins with the program's own steps: a stand-in an earlier test put in is never this one's
			StepRegistry.PutBackOwn();
			s_held = "nothing yet";
			// (one that never comes back says which it is and what of its own still runs, and ends the tests there: it sat for hours without a word.
			// One that a PC busy with other work gives little of its processor goes on with what it gets, for three quarters of an hour)
			var used = new Dictionary<int, Procs.Used>();
			using var hangs = new Timer(_ => {
				var before = used;
				used = Procs.TreeUsed(Environment.ProcessId);
				if (sw.Elapsed < TimeSpan.FromMinutes(45) && Procs.Worked(before, used)) {
					Console.WriteLine($"      {t.Name[2..]} goes on, for {sw.Elapsed.TotalMinutes:0} minutes now");
					return;
				}
				var under = Procs.Tree(Environment.ProcessId).Where(p => p != Environment.ProcessId).ToList();
				Console.WriteLine($"HANGS  {t.Name[2..]}, after {sw.Elapsed.TotalMinutes:0} minutes; under it: " + string.Join(", ", under.Select(p => $"{Procs.Image(p)} ({p})")));
				Console.WriteLine(WhereItWaits());
				// (a stand-in left open would be taken for the real tool by the next tests)
				under.ForEach(EndTree);
				Console.WriteLine($"=== {t.Name[2..]} HANGS, {s_fail} failed, {s_pass} passed ===");
				Environment.Exit(1);
			}, null, TimeSpan.FromMinutes(12), TimeSpan.FromMinutes(1));
			try {
				t.Invoke(null, null);
				++s_pass;
				Console.WriteLine($"PASS  {t.Name[2..]}  ({sw.ElapsedMilliseconds} ms)");
			} catch (System.Reflection.TargetInvocationException e) when (e.InnerException is NotNowException) {
				++s_notRun;
				Console.WriteLine($"NOT RUN  {t.Name[2..]}: {e.InnerException.Message}");
			} catch (System.Reflection.TargetInvocationException e) {
				++s_fail;
				var msg = e.InnerException?.Message ?? e.Message;
				Failures.Add($"{t.Name[2..]}: {msg}");
				Console.WriteLine($"FAIL  {t.Name[2..]}: {msg}");
				Console.WriteLine(string.Join('\n', (e.InnerException?.StackTrace ?? "").Split('\n').Take(8).Select(l => "      " + l.Trim())));
			}
		}
	}

	// a program started on the desktop the tests are on, with no console
	static int StartUnseen(string a_commandLine, string a_cwd)
	{
		var end = a_commandLine.StartsWith('"') ? a_commandLine.IndexOf('"', 1) + 1 : a_commandLine.IndexOf(' ', StringComparison.Ordinal);
		var program = end > 0 ? a_commandLine[..end] : a_commandLine;
		using var p = Process.Start(new ProcessStartInfo(program.Trim('"'), a_commandLine[program.Length..].Trim()) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = a_cwd })!;
		return p.Id;
	}

	// a test that cannot run beside what is open on this PC: said so, never counted as passed
	sealed class NotNowException(string a_message) : Exception(a_message);

	// where a test puts a copy of the program with a data folder of its own. Under the temp folder the program would keep its data in
	// the player's app data instead (AppPaths), whatever stands beside it
	static string CopyPlace(string a_what)
	{
		var beside = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory))!;
		return Files.IsUnder(beside, Path.GetTempPath()) ? throw new NotNowException("the tests were built under the temporary folder, and a copy of the program there writes into the player's data folder") :
			Path.Combine(beside, $"Tool Runner test {a_what} {Guid.NewGuid():N}");
	}

	// a folder on another drive than the temp folder's (null: this PC has one drive): where these tests stand, when that is one, and a drive's
	// root only where there is no other place
	static string? AnotherDrive()
	{
		if (OnWine()) {
			return @"Z:\dev\shm";
		}
		bool Apart(string a_path) => !string.Equals(Path.GetPathRoot(a_path), Path.GetPathRoot(Path.GetTempPath()), StringComparison.OrdinalIgnoreCase);
		var beside = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory))!;
		var with = DriveInfo.GetDrives().Where(d => d is { DriveType: DriveType.Fixed, IsReady: true, AvailableFreeSpace: > 2L << 30 }).Select(d => d.RootDirectory.FullName).Where(Apart).ToList();
		return with.Any(d => d.Equals(Path.GetPathRoot(beside), StringComparison.OrdinalIgnoreCase)) ? beside : with.FirstOrDefault();
	}

	// a folder with no blank in its path, as the program's own work folder has none
	static string PlaceWithNoBlank() => Path.Combine(OnWine() ? Path.Combine(Path.GetPathRoot(AppContext.BaseDirectory)!, "tmp") : Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
		"ToolRunnerTests-" + Guid.NewGuid().ToString("N")[..8]);

	// what a run that was stopped, and could take nothing away, left a day ago and longer: these tests' own names, and nothing else, and
	// only where they work; nothing at a drive's root is ever erased here
	static void ClearEarlier()
	{
		var own = new System.Text.RegularExpressions.Regex("^(Tool Runner tests?( tool| json| windowless)?|Tool Runner released) [0-9a-f]{32}$|^ToolRunnerTests-[0-9a-f]{8}([0-9a-f]{24})?$", System.Text.RegularExpressions.RegexOptions.CultureInvariant);
		var scratch = Path.Combine(Path.GetTempPath(), "Tool Runner tests");
		var places = new List<string> { Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory))!, Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), scratch };
		foreach (var place in places.Where(p => Directory.Exists(p) && !string.Equals(p, Path.GetPathRoot(p), StringComparison.OrdinalIgnoreCase))) {
			try {
				foreach (var old in new DirectoryInfo(place).EnumerateDirectories().Where(d => (place == scratch || own.IsMatch(d.Name)) && d.LastWriteTimeUtc < DateTime.UtcNow.AddDays(-1)).ToList()) {
					try {
						foreach (var f in Files.Under(old.FullName).Where(f => f.IsReadOnly)) {
							f.IsReadOnly = false;
						}
						Files.DeleteDir(old.FullName);
					} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
						Console.WriteLine($"left of an earlier run, and still there: {old.FullName} ({e.Message})");
					}
				}
			} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
				// (a place that does not list)
			}
		}
	}

	// ends the programs of this name that were started from a_folder, and no other: the player's own Skyrim or tool has the same name
	static void EndFrom(string a_image, string a_folder)
	{
		foreach (var p in Procs.ByImage(a_image)) {
			using (p) {
				// (Windows names a program by where it really is, whatever link the folder was reached by)
				if (Procs.PathOf(p.Id) is { } at && (Files.IsUnder(at, a_folder) || (Files.FinalPath(a_folder) is { } real && Files.IsUnder(at, real)))) {
					p.Kill();
					p.WaitForExit(5000);
				}
			}
		}
	}

	// what the test on now last found right (one that hangs says so)
	static volatile string s_held = "";

	static void Check(bool a_ok, string a_what)
	{
		if (!a_ok) {
			throw new InvalidOperationException(a_what);
		}
		s_held = a_what;
	}

	// On a PC that other work keeps busy these tests get little of the processor, and what is over within a moment takes minutes by the clock. Their
	// limits count the time they really had: the beats of a thread that only sleeps, each as long as on a PC left alone, however late the next came
	static readonly Queue<long> s_beats = new();

	static void CountTheTimeHad() => new Thread(() => {
		for (;; Thread.Sleep(50)) {
			lock (s_beats) {
				s_beats.Enqueue(Stopwatch.GetTimestamp());
				if (s_beats.Count > 200_000) {
					s_beats.Dequeue();
				}
			}
		}
	}) { IsBackground = true }.Start();

	// (a_took: the time up to now)
	static bool InTime(TimeSpan a_took, TimeSpan a_limit)
	{
		if (a_took < a_limit) {
			return true;
		}
		var since = Stopwatch.GetTimestamp() - (long)(a_took.TotalSeconds * Stopwatch.Frequency);
		lock (s_beats) {
			return TimeSpan.FromMilliseconds(65) * s_beats.Count(b => b >= since) < a_limit;
		}
	}

	static void Equal<T>(T a_expected, T a_actual, string a_what)
	{
		if (!EqualityComparer<T>.Default.Equals(a_expected, a_actual)) {
			throw new InvalidOperationException($"{a_what}: expected <{a_expected}>, got <{a_actual}>");
		}
		s_held = a_what;
	}

	// a run that finishes; one that does not says why
	static RunOutcome Finishes(RunRequest a_run, string a_what)
	{
		var r = Runner.Run(a_run);
		Check(r.State == RunState.Finished, $"{a_what}: it is {r.State}: {r.Verdict}");
		return r;
	}

	static TE Throws<TE>(Action a_act, string a_what) where TE : Exception
	{
		try {
			a_act();
		} catch (TE e) {
			return e;
		}
		throw new InvalidOperationException($"{a_what}: no {typeof(TE).Name}");
	}

	// what only a window's own kind of thread may do; what goes wrong there is this test's
	static void OnAWindowThread(Action a_do)
	{
		System.Runtime.ExceptionServices.ExceptionDispatchInfo? failed = null;
		var t = new Thread(() => {
			try {
				a_do();
			} catch (Exception e) when (e is not OutOfMemoryException) {
				failed = System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(e);
			}
		});
		t.SetApartmentState(ApartmentState.STA);
		t.Start();
		t.Join();
		failed?.Throw();
	}

	static void EndTree(int a_pid)
	{
		if (Procs.StartTime(a_pid) is { } at) {
			Procs.KillTree(a_pid, at);
		}
	}

	[System.Runtime.InteropServices.DllImport("kernel32.dll", EntryPoint = "CreateFileW", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)]
	static extern Microsoft.Win32.SafeHandles.SafeFileHandle OpenForLink(string a_name, uint a_access, uint a_share, nint a_security, uint a_how, uint a_flags, nint a_template);

	[System.Runtime.InteropServices.DllImport("kernel32.dll", EntryPoint = "DeviceIoControl", SetLastError = true)]
	[return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
	static extern bool SetReparse(Microsoft.Win32.SafeHandles.SafeFileHandle a_handle, uint a_code, byte[] a_in, int a_inSize, nint a_out, int a_outSize, out int a_returned, nint a_overlapped);

	// A junction a_link -> a_target made by Windows' own call: no command processor, so nothing in either path is read as
	// anything but itself (a "%" in a temp folder's name included)
	static void Junction(string a_link, string a_target)
	{
		if (OnWine()) {
			// (Wine 9 makes none. What a player has there is a link of Linux's own)
			LinuxLink(a_link, a_target);
			if (!Files.IsLink(a_link)) {
				throw new IOException($"the link {a_link} could not be made");
			}
			return;
		}
		var target = Path.GetFullPath(a_target);
		var named = Encoding.Unicode.GetBytes(@"\??\" + target);
		var shown = Encoding.Unicode.GetBytes(target);
		// a mount point's reparse data: tag, length, then the two names' places and lengths, then the names (each ending in 0)
		var dataLength = 8 + named.Length + 2 + shown.Length + 2;
		var data = new byte[8 + dataLength];
		BitConverter.GetBytes(0xA0000003u).CopyTo(data, 0);
		BitConverter.GetBytes((ushort)dataLength).CopyTo(data, 4);
		BitConverter.GetBytes((ushort)0).CopyTo(data, 8);
		BitConverter.GetBytes((ushort)named.Length).CopyTo(data, 10);
		BitConverter.GetBytes((ushort)(named.Length + 2)).CopyTo(data, 12);
		BitConverter.GetBytes((ushort)shown.Length).CopyTo(data, 14);
		named.CopyTo(data, 16);
		shown.CopyTo(data, 16 + named.Length + 2);
		Directory.CreateDirectory(a_link);
		const uint Write = 0x40000000, OpenExisting = 3, BackupSemantics = 0x02000000, OpenReparsePoint = 0x00200000, SetReparsePoint = 0x000900A4;
		using var h = OpenForLink(a_link, Write, 0, 0, OpenExisting, BackupSemantics | OpenReparsePoint, 0);
		if (h.IsInvalid || !SetReparse(h, SetReparsePoint, data, data.Length, 0, 0, out _, 0)) {
			throw new IOException($"the junction {a_link} could not be made (error {System.Runtime.InteropServices.Marshal.GetLastWin32Error()})");
		}
	}

	static void LinuxLink(string a_link, string a_target)
	{
		Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(a_link))!);
		Wine.Sh("ln -s -- \"$1\" \"$2\"", a_target, a_link);
	}

	// the same, handing back what was thrown (to read its message)
	static TE Thrown<TE>(Action a_act, string a_what) where TE : Exception
	{
		try {
			a_act();
		} catch (TE e) {
			return e;
		}
		throw new InvalidOperationException(a_what + ": did not throw " + typeof(TE).Name);
	}

	// when this process (the tests) started, as a run's record keeps it
	static DateTime StartedUtc()
	{
		using var me = Process.GetCurrentProcess();
		return me.StartTime.ToUniversalTime();
	}

	// ------------------------------------------------------------------ a fake Mod Organizer on disk
	sealed class FakeMo2 : IDisposable
	{
		public string Root { get; }
		// the folder Dispose removes: Root, or the folder a deeper Root was made in
		public string Top { get; }
		public string Exe => Path.Combine(Root, "MO2", "ModOrganizer.exe");
		public string Instance => Path.Combine(Root, "MO2");
		public string Game => Path.Combine(Root, "Game");
		public string ProfileDir => Path.Combine(Instance, "profiles", "Test");
		public string Mods => Path.Combine(Instance, "mods");
		public string Overwrite => Path.Combine(Instance, "overwrite");
		public string Backups => Path.Combine(Root, "Backups");
		public string Data => Path.Combine(Root, "RunnerData");
		public string SetupFile => Path.Combine(Data, "Setups", "Test.json");

		// every test runs under a folder with a space, an apostrophe, accents and a non-Latin letter in it - a player's paths can hold any
		public const string OddFolder = "Pläyer's Mödding – ü ж";

		public FakeMo2(string a_nl = "\r\n", string a_deeper = "", string a_folder = OddFolder)
		{
			Top = Path.Combine(Path.GetTempPath(), "Tool Runner tests", a_folder + " " + Guid.NewGuid().ToString("N")[..8]);
			Root = Path.Combine(Top, a_deeper);
			Directory.CreateDirectory(Path.Combine(Game, "Data"));
			Directory.CreateDirectory(ProfileDir);
			Directory.CreateDirectory(Mods);
			Directory.CreateDirectory(Overwrite);
			File.WriteAllText(Exe, "");
			File.WriteAllText(Path.Combine(Instance, "ModOrganizer.ini"),
				$"[General]\r\ngameName=Skyrim Special Edition\r\ngamePath=@ByteArray({Game.Replace("\\", "\\\\")})\r\nselected_profile=@ByteArray(Test)\r\nfirst_start=false\r\nversion=2.5.2\r\n" +
				"[customExecutables]\r\nsize=1\r\n1\\title=SKSE\r\n1\\binary=" + Path.Combine(Game, "skse64_loader.exe").Replace('\\', '/') + "\r\n1\\arguments=\r\n" +
				"[Settings]\r\nbase_directory=" + Instance.Replace('\\', '/') + "\r\n");
			Plugin(Path.Combine(Game, "Data", "Skyrim.esm"), true);
			Mod("Base Mod", ("BaseMod.esp", false, []));
			Mod("Master Mod", ("MasterMod.esm", true, []));
			Mod("Output A", ("OutA.esp", false, []));
			Mod("Output B", ("OutB.esp", false, ["OutA.esp"]));
			Mod("Needs B", ("NeedsB.esp", false, ["OutB.esp"]));
			Mod("Replaced", ("Old.esp", false, []));
			// modlist: first line = highest priority; the last line is the top of MO2's pane
			File.WriteAllText(Path.Combine(ProfileDir, "modlist.txt"),
				string.Join(a_nl, "# This file was automatically generated by Mod Organizer.", "+Needs B", "+Output B", "+Output A", "+Replaced", "+Master Mod", "+Base Mod", "*DLC: Dawnguard", "-Other_separator") + a_nl);
			File.WriteAllText(Path.Combine(ProfileDir, "plugins.txt"), string.Join(a_nl, "# comment", "*MasterMod.esm", "*BaseMod.esp", "*Old.esp", "*OutA.esp", "*OutB.esp", "*NeedsB.esp") + a_nl);
			File.WriteAllText(Path.Combine(ProfileDir, "loadorder.txt"), string.Join(a_nl, "Skyrim.esm", "MasterMod.esm", "BaseMod.esp", "Old.esp", "OutA.esp", "OutB.esp", "NeedsB.esp") + a_nl);
			File.WriteAllText(Path.Combine(ProfileDir, "archives.txt"), "");
			Directory.CreateDirectory(Path.GetDirectoryName(SetupFile)!);
		}

		public void Mod(string a_name, params (string Plugin, bool Master, string[] Masters)[] a_plugins)
		{
			var d = Path.Combine(Mods, a_name);
			Directory.CreateDirectory(d);
			File.WriteAllText(Path.Combine(d, "meta.ini"), "[General]\r\n");
			foreach (var (p, m, ms) in a_plugins) {
				Plugin(Path.Combine(d, p), m, ms);
			}
		}

		public static void Plugin(string a_path, bool a_master, params string[] a_masters)
		{
			var body = new MemoryStream();
			foreach (var m in a_masters) {
				var b = Encoding.ASCII.GetBytes(m + "\0");
				body.Write(Encoding.ASCII.GetBytes("MAST"));
				body.Write(BitConverter.GetBytes((ushort)b.Length));
				body.Write(b);
				body.Write(Encoding.ASCII.GetBytes("DATA"));
				body.Write(BitConverter.GetBytes((ushort)8));
				body.Write(new byte[8]);
			}
			var head = new byte[24];
			Encoding.ASCII.GetBytes("TES4").CopyTo(head, 0);
			BitConverter.GetBytes((uint)body.Length).CopyTo(head, 4);
			head[8] = (byte)(a_master ? 1 : 0);
			using var f = File.Create(a_path);
			f.Write(head);
			f.Write(body.ToArray());
		}

		public string Text(string a_file) => File.ReadAllText(Path.Combine(ProfileDir, a_file));

		public Setup WriteSetup(params (string Step, JsonObject Settings)[] a_steps)
		{
			var steps = new JsonArray();
			foreach (var (s, o) in a_steps) {
				steps.Add(new JsonObject { ["step"] = s, ["on"] = true, ["settings"] = o });
			}
			var root = new JsonObject {
				["schema"] = 2, ["name"] = "Test", ["mo2"] = new JsonObject { ["exe"] = Exe, ["instance"] = Instance, ["profile"] = "Test" },
				["backups"] = Backups, ["idleMinutes"] = 2, ["steps"] = steps,
			};
			var setup = Setup.FromJson(root, SetupFile);
			setup.Save();
			return setup;
		}

		public void Dispose()
		{
			// (Windows lets go of a program that was just ended a moment later)
			var why = "";
			for (var i = 0; i < 12 && Directory.Exists(Top); ++i) {
				try {
					// a test's read-only files would stop the delete
					foreach (var f in new DirectoryInfo(Top).EnumerateFiles("*", SearchOption.AllDirectories).Where(f => f.IsReadOnly)) {
						f.IsReadOnly = false;
					}
					Directory.Delete(Top, true);
				} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
					why = e.Message;
					Thread.Sleep(250);
				}
			}
			if (Directory.Exists(Top)) {
				Console.WriteLine($"      left behind: {Top} ({why})");
			}
		}
	}

	static Profile ProfileOf(FakeMo2 a_f) => new(Mo2Instance.Load(a_f.Exe, a_f.Instance), "Test", () => false);
}
