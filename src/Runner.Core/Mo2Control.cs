// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
using System.Diagnostics;

namespace ToolRunner;

public sealed class Mo2BusyException(string a_message) : Exception(a_message);

public sealed class StepFailedException(string a_message) : Exception(a_message)
{
	// a program that was gone before it could be held: the code it ended with (0 too where Windows does not say)
	public int? AtOnce { get; init; }
}

// Mod Organizer itself: started detached (WMI - a child of a job-limited process makes MO2 fail to start SKSE), closed with
// its own window message and its own questions answered, never while it downloads or the game runs, and its executables run
// through the open instance so every tool sees the virtual Data folder.
public sealed class Mo2Control(Mo2Instance a_mo2, string a_profile, RunLog a_log)
{
	static readonly string[] NoneSeen = ["  (none seen)"];

	public Mo2Instance Mo2 { get; } = a_mo2;
	public string ProfileName { get; } = a_profile;
	readonly RunLog _log = InItsWords(a_mo2, a_log);

	static RunLog InItsWords(Mo2Instance a_mo2, RunLog a_log)
	{
		if (a_mo2.Vortex != null && a_log != RunLog.Null) {
			a_log.Words = Vortex.Words;
		}
		return a_log;
	}

	// (a WMI start cannot reach a hidden desktop: it leaves its WinstationDesktop setting out, and the window opens on the player's
	// screen; a hidden start goes through HiddenDesktop.Start, which watches for exactly that)
	// what Windows' management service answers for a start that was none (Win32_Process.Create), in words
	public static string StartCode(uint a_code) => $"code {a_code}" + a_code switch {
		2 => ": access denied - an antivirus program or the protection of Windows may have stopped it",
		3 => ": this Windows user may not start it",
		8 => ": Windows gives no reason - the program's file may be damaged, or be blocked",
		9 => ": the program or its folder is not there",
		21 => ": Windows refused how it was asked",
		_ => "",
	};

	// (Mod Organizer is said by its name: what to do about it is not what helps with a tool)
	public static string NotStarted(string a_commandLine) =>
		a_commandLine.Contains(@"\ModOrganizer.exe", StringComparison.OrdinalIgnoreCase) ? "Windows could not start Mod Organizer: " + a_commandLine : "Windows could not start " + a_commandLine;

	public static int StartDetached(string a_commandLine, string a_cwd) => StartInstead?.Invoke(a_commandLine, a_cwd) ?? StartDetached(a_commandLine, a_cwd, ShowNoActivate);

	// (the offline tests: what the service starts shows on the screen in use, also when they run on another desktop)
	public static Func<string, string, int>? StartInstead { get; set; }

	// Windows' SW_SHOWNOACTIVATE: the window shows, but never takes the front from what the player is doing
	const int ShowNoActivate = 4;

	// how long Windows' management service is given to answer one start
	static readonly TimeSpan StartAnswer = TimeSpan.FromMinutes(2);

	// The service did not answer in time: the start may still happen. Answer is its answer still to come - the number of the
	// very process that start made (0: none came, or it failed) - so whoever asked can put that process on record once it is
	// known, and write nothing that process could find half done before then
	public sealed class StartUnansweredException(string a_message, Task<int> a_answer) : InvalidOperationException(a_message)
	{
		public Task<int> Answer { get; } = a_answer;
	}

	// The start is asked of Windows' management service (Win32_Process.Create): what is started is that service's child
	// and none of this process's. It is asked through Windows' own scripting objects for the service (wbemdisp.dll), each
	// member by its name. The System.Management package made this same one call, and put itself and System.CodeDom - half
	// a megabyte, a sixth of the program file - into the program for it. Those objects live in a single-threaded apartment:
	// a thread of its own makes them, asks, and lets them go. a_show: how the program's window is shown (Windows' ShowWindow
	// numbers; 0 is hidden)
	public static int StartDetached(string a_commandLine, string a_cwd, int a_show)
	{
		if (Wine.Here) {
			return Wine.Start(a_commandLine, a_cwd, a_show);
		}
		var pid = 0;
		Exception? failed = null;
		// the asker's end and the caller's giving up, told apart under one lock: a start that comes back after the caller has said
		// it failed is ended at once - left running, it is on nobody's record and passes for the player's own
		var gate = new Lock();
		var finished = false;
		var abandoned = false;
		// the answer a caller that gave up waits for after all (StartUnansweredException.Answer)
		var late = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
		var asker = new Thread(() => {
			// every object the service hands out holds a reference into it until it is let go: each is, the last one first
			var held = new List<object>();
			object Keep(object? a_o)
			{
				held.Add(a_o ?? throw new InvalidOperationException("its management service gave nothing back"));
				return a_o;
			}
			static object? Ask(object a_on, string a_name, params object?[] a_args) => a_on.GetType().InvokeMember(a_name,
				System.Reflection.BindingFlags.InvokeMethod | System.Reflection.BindingFlags.GetProperty, null, a_on, a_args, InvariantCulture);
			static void Put(object a_on, string a_name, object? a_value) =>
				a_on.GetType().InvokeMember(a_name, System.Reflection.BindingFlags.SetProperty, null, a_on, [a_value], InvariantCulture);
			object Property(object a_of, string a_name) => Keep(Ask(Keep(Ask(a_of, "Properties_")), "Item", a_name));
			try {
				var locator = Keep(Activator.CreateInstance(Type.GetTypeFromProgID("WbemScripting.SWbemLocator", true)!));
				// (with the caller's own rights, whatever this PC's default for scripts is set to)
				Put(Keep(Ask(locator, "Security_")), "ImpersonationLevel", 3);
				var services = Keep(Ask(locator, "ConnectServer", ".", @"root\cimv2"));
				var startup = Keep(Ask(Keep(Ask(services, "Get", "Win32_ProcessStartup")), "SpawnInstance_"));
				Put(Property(startup, "ShowWindow"), "Value", a_show);
				var process = Keep(Ask(services, "Get", "Win32_Process"));
				var create = Keep(Ask(Keep(Ask(process, "Methods_")), "Item", "Create"));
				var asked = Keep(Ask(Keep(Ask(create, "InParameters")), "SpawnInstance_"));
				Put(Property(asked, "CommandLine"), "Value", a_commandLine);
				Put(Property(asked, "CurrentDirectory"), "Value", a_cwd);
				Put(Property(asked, "ProcessStartupInformation"), "Value", startup);
				var answer = Keep(Ask(process, "ExecMethod_", "Create", asked));
				var rc = Convert.ToUInt32(Ask(Property(answer, "ReturnValue"), "Value"), InvariantCulture);
				if (rc != 0) {
					throw new InvalidOperationException(StartCode(rc));
				}
				var started = Convert.ToInt32(Ask(Property(answer, "ProcessId"), "Value"), InvariantCulture);
				if (started == 0) {
					throw new InvalidOperationException("no process number came back");
				}
				lock (gate) {
					if (abandoned) {
						// the caller has given up waiting here: the number goes to its answer still to come, never ended from here
						late.TrySetResult(started);
					} else {
						pid = started;
					}
				}
			} catch (OutOfMemoryException e) {
				// (nothing may leave this thread: an error that does ends the whole program, and a run that ends that way
				// never puts the profile back)
				failed = e;
			} catch (Exception e) when (e is not OutOfMemoryException) {
				// an error of the object that was asked comes wrapped in the asking's own
				failed = e is System.Reflection.TargetInvocationException { InnerException: { } inner } ? inner : e;
			} finally {
				for (var i = held.Count - 1; i >= 0; --i) {
					if (System.Runtime.InteropServices.Marshal.IsComObject(held[i])) {
						System.Runtime.InteropServices.Marshal.ReleaseComObject(held[i]);
					}
				}
				lock (gate) {
					finished = true;
				}
				// (a start that failed, or came back before the caller gave up: no process is still to come)
				late.TrySetResult(0);
			}
		}) { IsBackground = true, Name = "start by Windows' management service" };
		asker.SetApartmentState(ApartmentState.STA);
		asker.Start();
		if (!asker.Join(StartAnswer)) {
			// (a start that came back in the meantime counts: its number is on record from here on)
			lock (gate) {
				abandoned = !finished && pid == 0;
			}
			if (abandoned) {
				throw new StartUnansweredException(NotStarted(a_commandLine) + $" (its management service did not answer within {StartAnswer.TotalMinutes:0} minutes)", late.Task);
			}
		}
		if (pid != 0) {
			return pid;
		}
		if (failed != null) {
			throw new InvalidOperationException($"{NotStarted(a_commandLine)} ({failed.Message})", failed);
		}
		return pid;
	}

	// a global instance named on every command line (else MO2 opens the instance it used last)
	string Instance => Mo2.GlobalName is { } n ? " " + Option("instance", n) : "";

	// An option and its value as one piece. Mod Organizer reads its line twice (its source: CommandLine::process), the first time
	// for its own options anywhere in it: with the value a piece of its own, a tool's argument that begins like one of them ("-p:",
	// "-i", "--logs") was taken for it, and so was an instance's name that begins with a dash. It ends there with a word to nobody,
	// and the run waits minutes for the tool
	public static string Option(string a_name, string a_value) => Told($"--{a_name}={a_value}");

	// its line to run a_what: the title of an entry of its list, or a program's path
	string RunLine(string a_what, bool a_byPath, string? a_args) => $"{Quote(Mo2.Exe)}{Instance} {Option("profile", ProfileName)} run {(a_byPath ? "" : "-e ")}" +
		(a_what.StartsWith('-') ? Option("NAME", a_what) : Told(a_what)) + (string.IsNullOrEmpty(a_args) ? "" : " " + Option("arguments", a_args));

	// The instance Mod Organizer opens when nobody names one: one entry of this Windows user for every copy of it on the PC
	// ("" = the portable one beside the program, where there is one). The offline tests answer for it
	public static Func<string> CurrentInstance { get; set; } = () => Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Mod Organizer Team\Mod Organizer", "CurrentInstance", null) as string ?? "";

	// its own lock, beside its program: with this file there it opens the portable instance and no other
	string PortableLock => Path.Combine(Path.GetDirectoryName(Mo2.Exe)!, "portable.txt");
	const string OurLock = "Made by Tool Runner for the length of a run, so that Mod Organizer opens this portable instance. It goes with the run; if it is still here and no run is going, delete it.";

	bool LockIsOurs()
	{
		try {
			return File.Exists(PortableLock) && Files.ReadSharedText(PortableLock) == OurLock;
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			return false;
		}
	}

	// A portable instance cannot be named on Mod Organizer's command line. With another one entered as the current (the player
	// uses a global instance too, in this copy or another), a start opened that one, and the tools ran on its lists. So its lock
	// is there while the run has Mod Organizer to start. The player's own is left as it is
	void HoldInstance()
	{
		var portable = Mo2.GlobalName == null && Files.SamePlace(Path.GetDirectoryName(Mo2.IniPath)!, Path.GetDirectoryName(Mo2.Exe)!);
		if (!portable) {
			FreeInstance();
			return;
		}
		if (CurrentInstance() is not { Length: > 0 } other || File.Exists(PortableLock)) {
			return;
		}
		try {
			Files.WriteAtomic(PortableLock, OurLock);
			_log.Detail($"Mod Organizer would open its instance \"{other}\" - held to the portable one of this setup for the run ({Path.GetFileName(PortableLock)} beside it)");
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			throw new StepFailedException($"Mod Organizer would open its instance \"{other}\", not the portable one of this setup, and it could not be told otherwise ({e.Message})");
		}
	}

	public void FreeInstance()
	{
		if (LockIsOurs()) {
			Files.TryDelete(PortableLock);
		}
	}

	// one argument for a Windows command line (the CommandLineToArgvW rules): backslashes before a quote and at the end doubled,
	// so "D:\LOD\" does not swallow the next argument
	public static string Quote(string a) => Quote(a, false);

	// One argument for Mod Organizer's own command line. It takes the line apart into 8-bit texts, a letter to a byte, and then
	// reads those as UTF-8 (its source, 2.4.0 to today: boost's program_options in the "C" locale, then QString::fromStdString).
	// Handed over as it is, an "ü" comes out as a mark for "unreadable", and any letter past U+00FF, a dash included, makes it drop
	// the whole request with no word: a profile, an instance or a folder of such a name could not be used at all. Handed over as
	// the bytes of its UTF-8, each as a letter of its own, it is put together again there whole
	public static string Told(string a) => a.All(char.IsAscii) ? Quote(a) : Quote(System.Text.Encoding.Latin1.GetString(System.Text.Encoding.UTF8.GetBytes(a)), true);

	static string Quote(string a, bool a_always)
	{
		if (!a_always && a.Length > 0 && a.IndexOfAny([' ', '\t', '"']) < 0) {
			return a;
		}
		var sb = new System.Text.StringBuilder("\"");
		var slashes = 0;
		foreach (var c in a) {
			if (c == '\\') {
				++slashes;
				continue;
			}
			sb.Append('\\', c == '"' ? slashes * 2 + 1 : slashes);
			slashes = 0;
			sb.Append(c);
		}
		sb.Append('\\', slashes * 2);
		return sb.Append('"').ToString();
	}

	// every tool process this run started (a tool is only ever ended by these PIDs and their children - never by its name)
	public StartedSet Started { get; } = new();

	// this setup's Mod Organizer (its exe); one whose path cannot be read (started as administrator) is counted apart
	public List<int> Pids() => Mo2Processes(false);

	List<int> Unreadable() => Mo2Processes(true);

	public List<int> StaysUnreadable() => StaysUnreadable(Unreadable, Unread, TimeSpan.FromSeconds(3));

	// (what was found to stay unreadable, so the next look does not wait for it again)
	static readonly HashSet<int> Unread = [];

	// A program that is just starting, or ending, does not tell where it is either: only one that stays so is told as one Windows
	// will not let this program read
	public static List<int> StaysUnreadable(Func<List<int>> a_look, HashSet<int> a_known, TimeSpan a_for)
	{
		var now = a_look();
		lock (a_known) {
			a_known.IntersectWith(now);
			if (now.All(a_known.Contains)) {
				return now;
			}
		}
		for (var sw = AwakeClock.Begin(); now.Count > 0 && sw.Elapsed < a_for;) {
			Thread.Sleep(100);
			now = [.. a_look().Intersect(now)];
		}
		lock (a_known) {
			a_known.UnionWith(now);
		}
		return now;
	}

	List<int> Mo2Processes(bool a_unreadable)
	{
		var (mine, unreadable) = Mo2ProcessesBoth();
		return a_unreadable ? unreadable : mine;
	}

	// both in one look at the process list (IsRunning asks for both, every few hundred milliseconds while a close or a start waits)
	(List<int> Mine, List<int> Unreadable) Mo2ProcessesBoth()
	{
		var want = Path.GetFullPath(Mo2.Exe);
		var mine = new List<int>();
		var unreadable = new List<int>();
		foreach (var p in Procs.ByImage("ModOrganizer.exe")) {
			var exe = Procs.ExePath(p);
			if (exe == null) {
				unreadable.Add(p.Id);
			} else if (Files.SamePlace(exe, want)) {
				mine.Add(p.Id);
			}
			p.Dispose();
		}
		return (mine, unreadable);
	}

	// Is the Mod Organizer that is open on another of its instances? Several global instances share one program, so its path does
	// not tell them apart, nor does its window; but it keeps the log of the instance it shows open for writing, and lets go of
	// it when it changes to another (its source, 2.5.2: MOApplication::setup). Not known (no log yet): no
	public static bool ShowsAnotherInstance(Mo2Instance a_mo2)
	{
		var log = Path.Combine(Path.GetDirectoryName(a_mo2.IniPath)!, "logs", "mo_interface.log");
		try {
			using var free = new FileStream(log, FileMode.Open, FileAccess.Read, FileShare.Read);
			return true;
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			return false;
		}
	}

	// what runs under Mod Organizer that this run did not start (the player's own xEdit, BodySlide, a second tool): MO2 is never
	// closed under it - MO2 answers "programs are still running" by ending them. a_windowed: only those with a window open
	public List<(int Pid, string Image)> ForeignChildren(bool a_windowed)
	{
		Started.Sweep();
		var blind = false;
		List<int> TreeOf(int a_root)
		{
			var tree = Procs.Tree(a_root);
			blind |= Procs.LookFailed;
			return tree;
		}
		var ours = new HashSet<int>(Started.Live().SelectMany(TreeOf));
		ours.UnionWith(Started.Owned());
		var mine = Pids();
		blind |= Procs.LookFailed;
		var closed = Unreadable();
		blind |= Procs.LookFailed;
		var mo2 = mine.Concat(closed).ToHashSet();
		var under = mo2.SelectMany(TreeOf).Distinct().ToList();
		ForeignBlind = blind;
		var outList = new List<(int, string)>();
		foreach (var pid in under) {
			if (mo2.Contains(pid) || ours.Contains(pid)) {
				continue;
			}
			var image = Procs.Image(pid);
			// (the console Windows gives a program is none: it is there for as long as that program is)
			if (image == "" || image.Equals("ModOrganizer.exe", StringComparison.OrdinalIgnoreCase) || image.Equals("conhost.exe", StringComparison.OrdinalIgnoreCase) ||
			    IsThisProgram(image) || IsLinkHelper(pid, image)) {
				continue;
			}
			if (Procs.StartTime(pid) is { } began) {
				_met[pid] = began;
			}
			if (a_windowed && Native.TopWindowsOf([pid]).Count == 0) {
				continue;
			}
			outList.Add((pid, image));
		}
		return outList;
	}

	const string LinkHelper = "nxmhandler.exe";

	// Mod Organizer's own helper for download links, beside its program. It starts it each time it starts itself, and where another
	// Mod Organizer has the links the helper asks, every time, whether to take them over (its source: "Change Handler?"). Taken for
	// a program of the player's, it holds the close for half an hour, and then ends the run
	bool IsLinkHelper(int a_pid, string a_image)
	{
		if (!a_image.Equals(LinkHelper, StringComparison.OrdinalIgnoreCase)) {
			return false;
		}
		try {
			using var p = Process.GetProcessById(a_pid);
			return Procs.ExePath(p) is { } exe && Files.SamePlace(exe, Path.Combine(Path.GetDirectoryName(Mo2.Exe)!, LinkHelper));
		} catch (Exception e) when (e is ArgumentException or InvalidOperationException) {
			return false;
		}
	}

	// That question, asked by a Mod Organizer this run started, is answered No: everything stays as it is, and it is asked again at
	// the next start as always. Left open, one more stands there after each of the run's starts. Its No by its own word alone:
	// beside it stands "No, don't ask again", which would be a choice of the player's
	void AnswerLinkQuestion()
	{
		if (RunningProbe != null) {
			return;
		}
		var own = _ownMo2.Live().ToHashSet();
		foreach (var (pid, parent) in Procs.Of(LinkHelper)) {
			if (own.Contains(parent) && IsLinkHelper(pid, LinkHelper)) {
				foreach (var box in Uia.Boxes([pid])) {
					if (Uia.Button(box.Element, "No") is { } no && Uia.Press(no)) {
						_log.Detail("Mod Organizer's helper asks about download links - answered No, nothing is changed: " + Trim(box.Text));
					}
				}
			}
		}
	}

	// How long a program of someone else's that has no window is waited for. Nobody can be asked to close one, and some never
	// end by themselves for a long while (a compiler's helper)
	public static TimeSpan WindowlessWait { get; set; } = TimeSpan.FromMinutes(5);

	// left behind by a build and idle: nothing is lost with them
	static readonly string[] s_idlers = ["VBCSCompiler.exe", "MSBuild.exe"];

	static bool IsIdler((int Pid, string Image) a_p) => s_idlers.Contains(a_p.Image, StringComparer.OrdinalIgnoreCase) && Native.TopWindowsOf([a_p.Pid]).Count == 0;

	readonly Dictionary<(int Pid, DateTime? Began), long> _windowless = [];

	// Is that program still to be waited for? Known by its number and when it began: Windows gives a number out again, and the next
	// program with it would count as waited for already. a_since: when each was seen first; a_now: Windows' tick clock
	public static bool StillWaitedFor(Dictionary<(int Pid, DateTime? Began), long> a_since, int a_pid, DateTime? a_began, long a_now)
	{
		var since = a_since.TryGetValue((a_pid, a_began), out var at) ? at : a_since[(a_pid, a_began)] = a_now;
		return a_now - since < WindowlessWait.TotalMilliseconds;
	}

	// The programs of someone else's that Mod Organizer must not be closed under: each one with a window, and each one without
	// that works in its virtual folder (a console patcher). It asks nothing about them: a close it is sent while a program runs
	// under it and its lock is up takes its window away that very moment (its source, 2.5.2: MainWindow::closeEvent), and only
	// a helper of its own stays with the program until that is over
	List<(int Pid, string Image)> ForeignAtWork()
	{
		return ForeignChildren(false).Where(p => {
			if (Native.TopWindowsOf([p.Pid]).Count > 0) {
				return true;
			}
			if (IsIdler(p) || !Hooked(p.Pid)) {
				return false;
			}
			return StillWaitedFor(_windowless, p.Pid, Procs.StartTime(p.Pid), Environment.TickCount64);
		}).ToList();
	}

	// (a_by: as InVfs')
	static bool Hooked(int a_pid, string? a_by = null)
	{
		try {
			using var p = Process.GetProcessById(a_pid);
			return InVfs(p, a_by);
		} catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) {
			return false;
		}
	}

	// every program seen under Mod Organizer that this control did not start, and when it began (UTC): a put-back after a crash
	// tells the cut-off step's own tool by it (OverwriteRecord.ToolSeen)
	readonly Dictionary<int, DateTime> _met = [];

	public IReadOnlyDictionary<int, DateTime> Met => _met;

	// Look for them for as long as Mod Organizer closes too (the put-back's control): a tool the dead run had just asked for
	// begins while it does, and Mod Organizer stays until it is over
	public bool MeetAll { get; init; }

	// Windows would not give its list of processes at one of the last ForeignChildren's looks: what it returned may be short,
	// and "nothing of the player's runs under Mod Organizer" was not learned
	public bool ForeignBlind { get; private set; }

	// a program anyone can be running: being new is not enough to make one the tool
	public static bool IsShared(string a_image) => IsJava(a_image) || a_image.Equals("cmd.exe", StringComparison.OrdinalIgnoreCase);

	public static bool IsJava(string a_image) => a_image.Equals("javaw.exe", StringComparison.OrdinalIgnoreCase) || a_image.Equals("java.exe", StringComparison.OrdinalIgnoreCase);

	// this program started from Mod Organizer's Tools menu is its child, and never a program the run waits for
	public static bool IsThisProgram(string a_image) => Journal.IsRunnerName(Path.GetFileNameWithoutExtension(a_image));

	public bool Running => IsRunning() && !HeldOpen;

	// the option to keep Mod Organizer open during a run. HeldOpen: it stays open, and the order files may be written; what is written is
	// read back in before anything else starts or it closes, or it would write its old lists over them
	public bool CompanionOn { get; set; }
	public bool HeldOpen { get; private set; }
	// the companion did not answer and Mod Organizer closes as usual after all: the run's record must say so
	public Action? CompanionGaveUp { get; set; }
	public static TimeSpan CompanionPing { get; set; } = TimeSpan.FromSeconds(5);
	public static TimeSpan CompanionRefresh { get; set; } = TimeSpan.FromMinutes(3);

	// a mod switched on or off inside the open Mod Organizer by the companion (Companion.Switch): false when the option is off,
	// Mod Organizer is not open, or the companion did not do it (silent, or a plugin from before this ask). a_wasOn: Mod
	// Organizer's list held the mod on before the switch
	public bool SwitchInside(string a_mod, bool a_on, CancellationToken a_ct, out bool a_wasOn)
	{
		a_wasOn = false;
		return CompanionOn && IsRunning() && Companion.Switch(Mo2, ProfileName, a_mod, a_on, CompanionRefresh, a_ct, out a_wasOn);
	}

	// what was written while it was held is read back in now (nothing when it was not held). a_holdOn: it stays held after it, so
	// the step that goes on may write again (read in again at its end)
	public void ReadBackInIfHeld(CancellationToken a_ct, bool a_holdOn = false)
	{
		if (!HeldOpen) {
			return;
		}
		if (IsRunning()) {
			ReadBackIn(a_ct);
			HeldOpen = a_holdOn;
		} else {
			HeldOpen = false;
		}
	}

	// a_keep: a read-in BEFORE the run writes the order files. Mod Organizer writes a change it holds before it reads the files,
	// but when that write fails it shows its error, goes on, and the read takes the change back out: the companion compares what
	// it held before with what it holds after, and a change of the player's lost that way stops the step (the run's write would
	// make it final). After the run's own write (a_keep false) the read is only to take that write in - unless a read-in that had
	// to keep the player's change was refused before it (_unkept): until one has kept it, every read-in keeps first, the
	// put-back's too, or the change still held in Mod Organizer would go with it
	// a_mayClose: nothing is written yet, so a companion that cannot keep is no stop -> false, and nothing was read in
	bool ReadBackIn(CancellationToken a_ct, bool a_keep = false, bool a_mayClose = false)
	{
		var owed = _unkept;
		a_keep |= _unkept;
		_unkept = a_keep;
		var id = Guid.NewGuid().ToString("N");
		if (a_keep) {
			KeepAsked?.Invoke(id);
		}
		var said = Companion.Answer(Mo2, ProfileName, a_keep ? "refresh keep" : "refresh", CompanionRefresh, a_ct, id);
		// a companion from before "refresh keep" answers it "ok" and reads nothing in: it cannot keep what Mod Organizer holds
		if (a_keep && said == "ok") {
			if (a_mayClose && !owed) {
				KeepAsked?.Invoke(null);
				_unkept = false;
				return false;
			}
			throw new StepFailedException("Mod Organizer still runs an earlier version of Tool Runner's menu entry, which cannot keep its ticks before it reads its lists in, so nothing was read in - close Mod Organizer, then run again from this step");
		}
		if (said == null) {
			throw new StepFailedException($"Mod Organizer's companion did not read the lists back in within {CompanionRefresh.TotalMinutes:0} minutes - put the profile back, then switch off \"Keep MO2 open during a run\" in Settings > Run");
		}
		if (said == "unkept") {
			throw new StepFailedException("Mod Organizer's companion could not keep its ticks on disk before reading its lists in, so nothing was read in - check that Mod Organizer's plugins folder can be written, or close Mod Organizer, then run again from this step");
		}
		if (UnreadCopy(said) is { } copy) {
			throw new StepFailedException(UnreadWords(Path.Combine(Companion.Folder(Mo2), copy)));
		}
		// an earlier companion says "unread" alone and names no copy: its copies are in its own folder
		if (said == "unread") {
			throw new StepFailedException(UnreadWords(Companion.Folder(Mo2) + NewestKept));
		}
		if (LostInReadBack(said) is { } lost) {
			throw new StepFailedException($"Mod Organizer could not save a change made in it before the run went on ({lost}) - it shows why in its window, and the change is back in Mod Organizer. " +
				"Let Mod Organizer save it (or close it), then run again from this step");
		}
		if (LostInReadBack(said, "unrestored ") is { } stillOut) {
			throw new StepFailedException(UnrestoredWords(stillOut));
		}
		if (a_keep) {
			KeepAsked?.Invoke(null);
		}
		_unkept = false;
		HeldOpen = false;
		return true;
	}

	// a read-in that keeps what Mod Organizer holds: its id before it is asked (the companion's copy carries it), null once one
	// has kept it. For the run's record: cut off in between, the copy alone holds what that read-in took out
	public Action<string?>? KeepAsked { get; set; }

	// a read-in that had to keep a change held in Mod Organizer was refused, and none has kept it since
	bool _unkept;

	// where an earlier companion's copy is, when its answer names none
	const string NewestKept = " (the newest \"kept\" file there)";

	// the step's stop when the ticks could not be read after the read-in, so nothing says whether a change went with it (TR-444)
	public static string UnreadWords(string a_copy) =>
		"Mod Organizer's ticks could not be read after its lists were read in, so a change made in it just before may be missing - " +
		$"what it held before is kept in {a_copy}. Check the ticks in Mod Organizer against it, then run again from this step";

	// the copy an "unread" answer names (null: another answer)
	public static string? UnreadCopy(string a_answer) =>
		a_answer.StartsWith("unread ", StringComparison.Ordinal) ? Path.GetFileName(a_answer["unread ".Length..].Trim()) : null;

	// the step's stop when Mod Organizer would not take a lost tick back (TR-442)
	public static string UnrestoredWords(string a_ticks) =>
		$"Mod Organizer could not save a change made in it before the run went on, and it would not take the change back, or that could not be checked ({a_ticks}) - " +
		"look at those ticks in Mod Organizer, set by hand what is not right, let it save them, then run again from this step";

	// what a "refresh keep" answer says was lost ("lost ": put back since; "unrestored ": still out), in words (null: nothing)
	public static string? LostInReadBack(string a_answer, string a_word = "lost ") =>
		a_answer.StartsWith(a_word, StringComparison.Ordinal) ? string.Join(", ", a_answer[a_word.Length..].Split('|', StringSplitOptions.RemoveEmptyEntries)) : null;

	public List<string> DownloadsInProgress(CancellationToken a_ct = default) => Downloads(Mo2.DownloadsDir, a_ct).Active;

	// what stands for the downloads when their folder could not be looked into
	public const string UnreadDownloads = "its downloads folder could not be read, so a download may be going";

	// Is this unfinished download going right now? A paused one is an ".unfinished" file too, and so is every one that Mod
	// Organizer was closed on, for as long as the player keeps it: counted as going, each held every start for good - also for
	// who had paused it, as the refusal says to. Read in Mod Organizer's source (downloadmanager.cpp): it holds the file open to
	// write while it downloads, and closes it at a pause, an error and its own end; at a pause it writes "paused=true" beside
	// it. (That line stays when the download is taken up again, so the open file is asked first.) One written a moment ago and
	// not paused may be between two tries of its own.
	static bool UnderWay(string a_stub)
	{
		try {
			using var _ = new FileStream(a_stub, FileMode.Open, FileAccess.Read, FileShare.Read);
		} catch (FileNotFoundException) {
			return false;
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			return true;
		}
		if (DateTime.UtcNow - File.GetLastWriteTimeUtc(a_stub) > TimeSpan.FromMinutes(1)) {
			return false;
		}
		try {
			return !Files.ReadSharedText(a_stub + ".meta").Split('\n').Any(l => l.Trim().Equals("paused=true", StringComparison.OrdinalIgnoreCase));
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			return true;
		}
	}

	// a download MO2 finished but whose "<file>.unfinished" stayed beside it, byte for byte the same: MO2 cannot finish it and
	// resumes it at every start, so it is no download in progress (one would hold every start for good) - named,
	// never deleted (the player removes it, or its row in MO2's Downloads tab)
	// a_ct: a Stop ends the look (a pair being compared counts as neither: OperationCanceledException leaves it)
	public static (List<string> Active, List<string> Stale) Downloads(string a_dir, CancellationToken a_ct = default)
	{
		var active = new List<string>();
		var stale = new List<string>();
		if (string.IsNullOrEmpty(a_dir)) {
			return (active, stale);
		}
		try {
			string[] stubs;
			try {
				stubs = Directory.GetFiles(a_dir, "*.unfinished");
			} catch (DirectoryNotFoundException) {
				// truly no folder: nothing downloads (Directory.Exists says "no" for a folder it may not read as well)
				return (active, stale);
			}
			foreach (var stub in stubs) {
				a_ct.ThrowIfCancellationRequested();
				var done = stub[..^".unfinished".Length];
				if (File.Exists(done) && SameBytes(stub, done, a_ct)) {
					stale.Add(Path.GetFileName(stub));
				} else if (UnderWay(stub)) {
					active.Add(Path.GetFileName(stub));
				}
			}
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			// a folder that could not be looked into is no answer: "nothing downloads" is not known, and Mod Organizer is never
			// closed under a download - it counts as one, by its reason
			active.Add(UnreadDownloads);
		}
		return (active, stale);
	}

	// a pair compared once per (size, write time) of both files - Close() polls the downloads while it waits. Held to a few hundred
	// answers (every new size or time of a download is a new key: a program open for weeks must not keep them all)
	static readonly System.Collections.Concurrent.ConcurrentDictionary<(string, long, DateTime, DateTime), bool> s_same = new();
	const int SameKept = 256;

	static bool SameBytes(string a_a, string a_b, CancellationToken a_ct = default)
	{
		try {
			FileInfo fa = new(a_a), fb = new(a_b);
			if (fa.Length != fb.Length) {
				return false;
			}
			if (s_same.Count > SameKept) {
				s_same.Clear();
			}
			// (a comparison a Stop cut off is not kept: the next look compares the pair again)
			return s_same.GetOrAdd((a_a.ToLowerInvariant(), fa.Length, fa.LastWriteTimeUtc, fb.LastWriteTimeUtc), _ => Hash(a_a, a_ct).AsSpan().SequenceEqual(Hash(a_b, a_ct)));
		} catch (IOException) {
			return false;
		} catch (UnauthorizedAccessException) {
			return false;
		}
	}

	// a file's SHA-256, a Stop looked at between its parts
	static byte[] Hash(string a_file, CancellationToken a_ct)
	{
		using var f = File.OpenRead(a_file);
		using var h = System.Security.Cryptography.IncrementalHash.CreateHash(System.Security.Cryptography.HashAlgorithmName.SHA256);
		var part = new byte[1 << 20];
		int n;
		while ((n = f.Read(part, 0, part.Length)) > 0) {
			a_ct.ThrowIfCancellationRequested();
			h.AppendData(part, 0, n);
		}
		return h.GetHashAndReset();
	}

	// a program still running from Mod Organizer's own folders while MO2 is closed (a crash dumper of a game that died, kept
	// alive inside the virtual Data folder): MO2 started beside it can crash at once (measured, three crashes) - so
	// MO2 waits for it to end, then names it and refuses the start; it is never ended here (its PID may not be ours)
	public Func<List<(int Pid, string Image)>>? LeftoverProbe { get; set; }
	public static TimeSpan LeftoverWait { get; set; } = TimeSpan.FromMinutes(2);

	// only a process still hooked into MO2's virtual folder (usvfs loaded) - a program that merely lives in a mod folder (a
	// DevBench bridge, a tool kept there) and runs on its own is no leftover
	// (the mods folder by its own name: it can stand outside the instance, on another drive)
	public static List<string> ProgramRoots(Mo2Instance a_mo2) =>
		[.. new[] { a_mo2.BaseDir, a_mo2.ModsDir, Path.GetDirectoryName(a_mo2.Exe)!, a_mo2.GameDir }.Where(d => d != "").Select(Path.GetFullPath).Distinct(StringComparer.OrdinalIgnoreCase)];

	List<(int Pid, string Image)> Leftovers()
	{
		var roots = ProgramRoots(Mo2);
		var outList = new List<(int, string)>();
		foreach (var p in Process.GetProcesses()) {
			using (p) {
				if (p.Id == Environment.ProcessId || p.ProcessName.Equals("ModOrganizer", StringComparison.OrdinalIgnoreCase)) {
					continue;
				}
				if (Procs.ExePath(p) is { } exe && roots.Any(r => Files.IsUnder(exe, r)) && InVfs(p)) {
					outList.Add((p.Id, Path.GetFileName(exe)));
				}
			}
		}
		return outList;
	}

	// a_by: only the virtual folder of the Mod Organizer in that folder - what it starts loads the hook library beside its exe
	public static bool InVfs(Process a_p, string? a_by = null)
	{
		try {
			return a_p.Modules.Cast<ProcessModule>().Any(m => m.ModuleName.StartsWith("usvfs", StringComparison.OrdinalIgnoreCase) &&
				(a_by == null || SameFolder(Path.GetDirectoryName(m.FileName)!, a_by)));
		} catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException or NotSupportedException) {
			return false;
		}
	}

	static bool SameFolder(string a_a, string a_b) =>
		Files.SamePath(a_a, a_b) || (Files.FinalPath(a_a) is { } a && Files.FinalPath(a_b) is { } b && Files.SamePath(a, b));

	public void WaitForLeftovers(CancellationToken a_ct)
	{
		var probe = LeftoverProbe ?? Leftovers;
		var left = probe();
		if (left.Count == 0) {
			return;
		}
		_log.Detail($"still running from Mod Organizer's folders: {string.Join(", ", left.Select(l => $"{l.Image} ({l.Pid})"))} - waiting for it to end before Mod Organizer starts");
		var sw = AwakeClock.Begin();
		while (sw.Elapsed < LeftoverWait) {
			a_ct.ThrowIfCancellationRequested();
			a_ct.WaitHandle.WaitOne(Poll);
			if ((left = probe()).Count == 0) {
				return;
			}
		}
		if ((left = probe()).Count == 0) {
			return;
		}
		throw new StepFailedException($"{string.Join(", ", left.Select(l => $"{l.Image} (process {l.Pid})"))} still runs from Mod Organizer's folders - " +
			"left over from a game that closed? Let it finish or close it, then start again (Mod Organizer can crash when started beside it)");
	}

	public static readonly string[] GameImages = ["SkyrimSE.exe", "skse64_loader.exe"];

	// the look itself; Procs.LookFailed right after it says whether Windows gave its list
	static List<string> GameLook()
	{
		var up = Procs.Running(GameImages);
		return GameImages.Where((_, i) => up[i]).ToList();
	}

	public static Func<List<string>> GameProbe { get; set; } = GameLook;

	public static List<string> GameRunning() => GameProbe();

	// a_pids: this setup's Mod Organizer processes when the caller has just listed them
	nint MainWindow(List<int>? a_pids = null)
	{
		var pids = a_pids ?? Pids();
		return Native.TopWindowsOf(pids).FirstOrDefault(IsMain);
	}

	static bool IsMain(nint a_window) => Native.WindowText(a_window).Contains("Mod Organizer v2", StringComparison.Ordinal);

	// Mod Organizer with nothing of it on the screen: how much it has worked so far (null: it shows a window, or is not there) -
	// the offline tests give their own
	public Func<TimeSpan?>? NoWindowProbe { get; set; }

	TimeSpan? NoWindow()
	{
		if (NoWindowProbe != null || RunningProbe != null) {
			return NoWindowProbe?.Invoke();
		}
		var pids = Pids();
		return pids.Count == 0 || Native.TopWindowsOf(pids).Count > 0 ? null : pids.Aggregate(TimeSpan.Zero, (t, p) => t + Procs.Cpu(p));
	}

	// how long one that was asked to close and shows nothing any more is given, idle all the while, to end by itself
	public static TimeSpan LeftoverGrace { get; set; } = TimeSpan.FromSeconds(45);

	public Action? EndLeftoverProbe { get; set; }

	void EndLeftover()
	{
		if (EndLeftoverProbe != null) {
			EndLeftoverProbe();
			return;
		}
		foreach (var p in Pids()) {
			if (Procs.StartTime(p) is { } began) {
				Procs.KillOnly(p, began);
			}
		}
	}

	// how the Mod Organizer that does not close stands, for the message
	string HowItStands()
	{
		if (RunningProbe != null) {
			return "it shows no box this program knows";
		}
		var pids = Pids();
		var main = Native.TopWindowsOf(pids, false).FirstOrDefault(IsMain);
		return main == 0 ? "it has no window (end ModOrganizer.exe in Windows' Task Manager)" :
			!Native.IsWindowVisible(main) ? "its window is hidden (end ModOrganizer.exe in Windows' Task Manager)" :
			!Native.Responds(main) ? "its window does not answer Windows (it hangs, or works on something long)" : "it shows no box this program knows";
	}

	// what is seen to right before Mod Organizer is started, while it is closed (the run looks after the profile's lists)
	public Action? BeforeStart { get; set; }

	public void Start(CancellationToken a_ct)
	{
		if (Mo2.Vortex is { } vortex) {
			ToolEnded();
			vortex.WaitsForPlayer = Waiting;
			vortex.Push(ProfileName, _log, a_ct);
			vortex.Look();
			return;
		}
		Native.WatchInput();
		if (HeldOpen) {
			if (IsRunning()) {
				ReadBackIn(a_ct);
			} else {
				HeldOpen = false;
			}
		}
		// One the player opened since the last close: it shows the profile, and with several instances the instance, they opened it
		// on, and takes over whatever is asked of it whatever the request names. The tool would run on that one's lists
		if (!HeldOpen && !AllowCloseTheirs && (RunningProbe == null || TheirsProbe != null) && Running) {
			WaitForTheirs(a_ct);
		}
		for (var attempt = 1;; ++attempt) {
			if (!Running) {
				WaitForLeftovers(a_ct);
				// a Stop already asked for never starts Mod Organizer (it would only have to be closed again for the put-back)
				a_ct.ThrowIfCancellationRequested();
				HoldInstance();
				BeforeStart?.Invoke();
				ForgetCutOffStart();
				_log.Detail($"starting Mod Organizer (profile {ProfileName})");
				var askedAt = Asking();
				_mo2LaunchedAt = Environment.TickCount64;
				try {
					_lastStarted = Launch($"{Quote(Mo2.Exe)}{Instance} {Option("profile", ProfileName)}", Path.GetDirectoryName(Mo2.Exe)!);
				} catch (StartUnansweredException e) {
					// Mod Organizer may come up all the same: the start's own answer is waited for before Mod Organizer counts as
					// closed (LateStartsSettled)
					Asked(e.Answer, askedAt);
					throw;
				} catch {
					Asked(null, askedAt);
					throw;
				}
				Asked(null, askedAt);
				_ownMo2.Add(_lastStarted.Value);
			}
			if (WaitReady(true, a_ct)) {
				break;
			}
			// (it is not there any more: its window would be waited for in vain, five minutes each time)
			if (attempt == 3) {
				throw new StepFailedException($"Mod Organizer closed {attempt} times while it was starting - " + (CutOffAt() is { } plugin ?
					$"each time as it loaded its plugin \"{plugin}\": start it by hand and let it skip that one, or take the plugin out" : "its log (logs\\mo_interface.log) may say why"));
			}
			_log.Warn("Mod Organizer closed while it was starting (it crashed, or was closed by hand) - starting it again");
		}
		AnswerLinkQuestion();
		// whatever it was that kept it from opening the one it was asked for: nothing is run in another
		if (ReadyProbe == null && RunningProbe == null && ShowsAnotherInstance(Mo2)) {
			throw new StepFailedException($"Mod Organizer opened another of its instances, not the one of this setup ({Path.GetDirectoryName(Mo2.IniPath)})");
		}
	}

	// Mod Organizer notes each plugin before it loads it, and takes the note away once all are loaded (its source, 2.5.2:
	// PluginContainer::loadPlugins). One that ended meanwhile - a crash, a PC switched off, a run cut off as it started it - leaves
	// the note, and the next start asks about it before it has any window: skip that plugin, blacklist it, or load it. An
	// unattended start stands there for good. Without the note it loads them all, as that last answer would
	string CutOffNote => Path.Combine(Path.GetDirectoryName(Mo2.IniPath)!, "plugin_loadcheck.tmp");

	string? CutOffAt()
	{
		try {
			return File.Exists(CutOffNote) ? File.ReadAllLines(CutOffNote).Select(l => l.Trim()).LastOrDefault(l => l != "") : null;
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			return null;
		}
	}

	// What runs its add-ons written in Python keeps such a mark of its own, in the instance's settings, while it starts Python (its
	// source: ProxyPython::init). The next start asks whether to try again, with "No" chosen - and that No switches every Python add-on
	// off for good. Seen under Wine, where Python takes seconds to start and a cut is likely to fall there; Windows is the same
	// Without the mark Python is started as always
	static readonly System.Text.RegularExpressions.Regex s_pythonMark = new(@"(?m)^(Python%20Proxy\\tryInit=)true(?=\r?$)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

	void ForgetCutOffPython()
	{
		try {
			var text = Files.ReadSharedText(Mo2.IniPath);
			if (s_pythonMark.IsMatch(text)) {
				Files.WriteAtomic(Mo2.IniPath, s_pythonMark.Replace(text, "$1false"));
				_log.Detail("Mod Organizer ended while it started Python the last time and would ask about it now - it starts it, as always");
			}
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			_log.Warn($"Mod Organizer may ask about its Python add-ons, which it did not finish starting the last time: its settings could not be looked at or written ({e.Message})");
		}
	}

	void ForgetCutOffStart()
	{
		ForgetCutOffPython();
		if (CutOffAt() is not { } plugin) {
			return;
		}
		try {
			File.Delete(CutOffNote);
			_log.Detail($"Mod Organizer ended while it loaded its plugins the last time (at \"{plugin}\") and would ask about it now - it loads them all, as always");
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			_log.Warn($"Mod Organizer will ask about its plugin \"{plugin}\", which it did not finish loading the last time: its note could not be taken away ({e.Message})");
		}
	}

	// starts the service did not answer in time, whose answer is still to come (Mod Organizer's own, or one handed on to it),
	// each with when it was asked
	readonly List<(Task<int> Answer, DateTime AskedAt)> _lateStarts = [];

	// the start being asked of Windows right now (null: none) - on record from before it is asked until it is answered
	DateTime? _asking;

	// when the oldest start not answered yet was asked (null: none) - the one being asked right now included, so a crash while
	// Windows still works on it leaves it in the run's record; a put-back pressed later, in another process, waits for it too
	public DateTime? UnansweredSince => _lateStarts.Select(s => (DateTime?)s.AskedAt).Append(_asking).Min();

	// told the time of the oldest start not answered yet whenever it changes (null: none left), and answers whether it is on
	// record: the run keeps it in its record at once. A start that cannot be put on record is never asked - a crash after it
	// would leave a put-back that knows nothing of a Mod Organizer still to come
	public Func<DateTime?, bool>? UnansweredChanged { get; set; }

	// a start about to be asked: on record first (the time it is asked at), or refused
	DateTime Asking()
	{
		var at = DateTime.UtcNow;
		_asking = at;
		if (UnansweredChanged?.Invoke(UnansweredSince) == false) {
			_asking = null;
			UnansweredChanged.Invoke(UnansweredSince);
			throw new IOException("the run's record could not be written (is the disk full?), so a start of Mod Organizer could not be put on record - it is not started");
		}
		return at;
	}

	// that start answered (a_late: it was not, and its answer is still to come - waited for before Mod Organizer counts as closed)
	void Asked(Task<int>? a_late, DateTime a_at)
	{
		_asking = null;
		if (a_late != null) {
			_lateStarts.Add((a_late, a_at));
		}
		UnansweredChanged?.Invoke(UnansweredSince);
	}

	// how long a put-back waits for such an answer before it refuses to write the profile (the start may still bring Mod
	// Organizer up over it); a test sets it short
	public static TimeSpan LateStartWait { get; set; } = TimeSpan.FromMinutes(5);

	// Each start the service answered late: its answer waited for. One still not answered stops whoever is about to write the
	// profile: Mod Organizer could still come up over it, so nothing is written meanwhile, and the put-back stays on offer.
	// The process a late answer names is never put on the run's record: by the time the answer comes, the process that start
	// made may have ended and its number gone to another program, and nothing read then tells the two apart. A Mod Organizer
	// that came up from it is treated as the player's - waited for, never closed by the run itself
	void LateStartsSettled(CancellationToken a_ct)
	{
		foreach (var late in _lateStarts.ToList()) {
			if (!late.Answer.Wait(LateStartWait, a_ct)) {
				throw new Mo2BusyException($"Windows has not answered a start this run asked it for in {LateStartWait.TotalMinutes:0} minutes - Mod Organizer could still come up, so the profile is not written now; put it back again in a few minutes");
			}
			if (late.Answer.Result is var pid and not 0) {
				_log.Warn($"Windows answered a start it had not answered in time (process {pid}) - a Mod Organizer that came up from it cannot be proven to be the run's, so it is treated as the player's: close it when the run asks");
				// not owned, but seen: a Mod Organizer that came up a moment ago may not be listed yet, so it counts as running for
				// the seconds one started at once gets (OwnStarting), and nothing is written under it meanwhile
				_lastStarted = pid;
				_mo2LaunchedAt = Environment.TickCount64;
			}
			_lateStarts.Remove(late);
			UnansweredChanged?.Invoke(UnansweredSince);
		}
	}

	// the Mod Organizer this run started last (or a late answer named - seen, never owned): for its first seconds Windows may not
	// list it by name yet, or not let its path be read - it still counts as running, or a put-back would write the order files
	// under it
	int? _lastStarted;
	public static TimeSpan StartingGrace { get; set; } = TimeSpan.FromSeconds(20);

	bool OwnStarting() => _lastStarted is { } pid && _mo2LaunchedAt is { } at && TimeSpan.FromMilliseconds(Environment.TickCount64 - at) < StartingGrace && Procs.Alive(pid);

	// the Mod Organizer processes this run started itself - any other one is the player's, and a run never fights the player
	// over it. The player's is never closed mid-run:
	// the run says so and waits for the player to close it (UserWait), then goes on; only the run's very first close, which the
	// player asked for by pressing Start, may close it (AllowCloseTheirs)
	// with their start times: a PID Windows gives the player's Mod Organizer later is never taken for the run's
	readonly StartedSet _ownMo2 = new();

	// every process this run started itself that is still that process: its own Mod Organizer (the game and the tools start
	// under it) and what the run started directly
	public List<int> RunProcesses() => [.. _ownMo2.Live(), .. Started.Live()];

	// Whoever started processes through this control is done with it (a run, a tool opened to test it or to learn its
	// settings): every process it held open to know it by is let go - the tools' and the game's, and the Mod Organizers it
	// started. What is on record stays on record. Called last, after the final look at whose a process is
	public void ReleaseOwned()
	{
		FreeInstance();
		RemoveStartFolders();
		Started.Release();
		_ownMo2.Release();
	}

	// The player's Mod Organizer this run's requests go to, as one is handed over (null: the run's own takes them). Mod Organizer
	// gives every request to the first one started; a second, opened beside it with --multiple, takes none
	(int Pid, DateTime At)? _askedOf;
	// the request went to one the player opened, before this moment: none of them could be read then, and it is asked again. Null: to the run's own
	DateTime? _askedTheirs;

	void NoteAsked()
	{
		(_askedOf, _askedTheirs) = (null, null);
		if (_lastStarted is { } own && _ownMo2.SameProcess(own)) {
			return;
		}
		var now = DateTime.UtcNow;
		var theirs = FirstOf(TheirMo2(), now);
		// (one held open from the start on is the run's own by now, and was there before any the player opened beside it since)
		if (FirstOf([.. Pids().Where(_ownMo2.SameProcess)], now) is { } held && (theirs is not { } t || held.At <= t.At)) {
			return;
		}
		(_askedOf, _askedTheirs) = (theirs, now);
	}

	// the one opened first of those that ran before a_before
	static (int Pid, DateTime At)? FirstOf(List<int> a_theirs, DateTime a_before)
	{
		(int Pid, DateTime At)? first = null;
		foreach (var p in a_theirs) {
			if (Procs.StartTime(p) is { } at && at <= a_before && (first is not { } f || at < f.At)) {
				first = (p, at);
			}
		}
		return first;
	}

	// the player's other Mod Organizers: what one of these starts is no tool of this run's
	// (one that is just ending stands in the list for a moment without a start time: it is the one asked still)
	HashSet<int> NotAsked()
	{
		var theirs = TheirMo2();
		if (_askedOf == null && _askedTheirs is { } before) {
			_askedOf = FirstOf(theirs, before);
		}
		return [.. theirs.Where(p => _askedOf is not { } asked || asked.Pid != p || Procs.StartTime(p) is { } at && at != asked.At)];
	}

	public bool AllowCloseTheirs { get; set; }

	public static TimeSpan UserWait { get; set; } = TimeSpan.FromMinutes(30);

	public Func<List<int>>? TheirsProbe { get; set; }

	public List<int> TheirMo2()
	{
		if (TheirsProbe != null) {
			return TheirsProbe();
		}
		var others = Pids().Where(p => !_ownMo2.SameProcess(p)).ToList();
		if (others.Count == 0) {
			return others;
		}
		// a Mod Organizer started by one of this run's own (it restarts itself, or a request it was handed starts another) is the
		// run's too - only one with no such parent is the player's
		var parent = new Dictionary<int, int>();
		foreach (var (pid, par) in Procs.Snapshot()) {
			parent[pid] = par;
		}
		var theirs = new List<int>();
		foreach (var p in others) {
			var ours = false;
			for (int at = p, hops = 0; !ours && hops < 8 && parent.TryGetValue(at, out var up) && up != 0 && up != at; at = up, ++hops) {
				// a real parent of ours: the very process we started, and started before this one
				if (_ownMo2.SameProcess(up) && Procs.StartTime(up) is { } ut && Procs.StartTime(p) is { } pt && ut <= pt) {
					ours = true;
					break;
				}
			}
			if (ours) {
				_ownMo2.Add(p);
			} else {
				theirs.Add(p);
			}
		}
		return theirs;
	}

	// Told what the run waits on the player for while it waits for their own Mod Organizer to close, and "" once it goes on: the
	// run puts it in its record, where the window (another process) reads it and shows its band for that.
	public Action<string>? WaitingForPlayer { get; set; }

	void WaitForTheirs(CancellationToken a_ct)
	{
		var theirs = TheirMo2();
		if (theirs.Count == 0) {
			return;
		}
		_log.Warn($"Mod Organizer was opened outside this run (process {string.Join(", ", theirs)}) - it is never closed while in use. " +
			$"Close it when done with it and the run goes on by itself (it waits up to {UserWait.TotalMinutes:0} minutes; Stop ends the run safely)");
		// the simple log (the window's default view) says it too - the wait can be long
		_log.Simple($"Waiting: close the Mod Organizer opened meanwhile and the run goes on (up to {UserWait.TotalMinutes:0} minutes).", Level.Error);
		WaitingForPlayer?.Invoke(Asks.CloseTheirs);
		try {
			var w = AwakeClock.Begin();
			while (TheirMo2().Count > 0) {
				a_ct.ThrowIfCancellationRequested();
				if (w.Elapsed > UserWait) {
					throw new Mo2BusyException($"the Mod Organizer opened meanwhile stayed open for {UserWait.TotalMinutes:0} minutes - the run stopped here without touching it; close it, then run again from this step");
				}
				a_ct.WaitHandle.WaitOne(Poll);
			}
		} finally {
			WaitingForPlayer?.Invoke("");
		}
		_log.Detail("the Mod Organizer opened meanwhile is closed - the run goes on");
	}

	// A second ModOrganizer.exe ("run -e <tool>", an nxm link) hands its request to the open one, which can take it only once it
	// has finished loading its plugins; one started sooner gets "failed to receive data from secondary process" (19 s
	// after a start). Ready = its window open and enabled, answering messages, no box of its own open, and its own process
	// quiet (under a sixth of one core) for ReadyQuiet.
	public sealed record ReadySignals(bool Window, bool Responsive, TimeSpan Cpu, string? Box);

	public Func<ReadySignals>? ReadyProbe { get; set; } = StandIn?.Ready;
	public Action<string>? PressBoxProbe { get; set; }
	public Func<string, string, int> Launch { get; set; } = StandIn?.Launch ?? (a_mo2.Vortex == null ? StartDetached : HiddenDesktop.StartBeside);

	// (the offline tests: what stands in for Mod Organizer in every control made meanwhile, also one a test never gets to see)
	public static (Func<ReadySignals> Ready, Func<string, string, int> Launch)? StandIn { get; set; }
	public static TimeSpan ReadyQuiet { get; set; } = TimeSpan.FromSeconds(3);
	public static TimeSpan ReadyLimit { get; set; } = TimeSpan.FromMinutes(5);
	public static TimeSpan Poll { get; set; } = TimeSpan.FromMilliseconds(500);
	const double QuietShare = 0.16;
	// a second ModOrganizer.exe started in the same second as another (an nxm link, the player's click): its own box, OK ends it.
	// Answered only within a minute of a start this run sent - a box of a copy the player started is left to the player
	// (Windows' tick clock: it only runs forward, whatever the PC's clock is set to meanwhile)
	long? _mo2LaunchedAt;

	bool WeJustLaunched() => _mo2LaunchedAt is { } t && Environment.TickCount64 - t < 60_000;

	ReadySignals ReadNow()
	{
		var pids = Pids();
		var h = MainWindow(pids);
		var cpu = pids.Aggregate(TimeSpan.Zero, (t, pid) => t + Procs.Cpu(pid));
		var box = Uia.Boxes(pids).Select(b => b.Text).FirstOrDefault();
		return new(h != 0 && Native.IsWindowEnabled(h), h != 0 && Native.Responds(h), cpu, box);
	}

	void PressBox(string a_text)
	{
		if (PressBoxProbe != null) {
			PressBoxProbe(a_text);
			return;
		}
		foreach (var b in Uia.Boxes(Pids()).Where(b => b.Text == a_text)) {
			if ((b.Buttons.Count == 1 ? b.Buttons[0] : Uia.Button(b.Element, "OK", "Close")) is { } ok) {
				Uia.Press(ok);
			}
		}
	}

	// when the last wait found it ready (Windows' tick clock)
	long? _readyAt;

	// It was found ready a moment ago and nothing was asked of it since: one more look is enough, not the whole quiet time
	// again. Start waits for it, and the request that follows waited once more - three seconds of every step and game start
	bool StillReady()
	{
		var just = _readyAt is { } t && Environment.TickCount64 - t < 1500;
		_readyAt = null;
		return just && (ReadyProbe ?? ReadNow)() is { Window: true, Responsive: true, Box: null };
	}

	// MO2's "secondary process" box is ours to answer (it only says the request was lost - the caller asks again);
	// any other box of MO2's keeps it from being ready and is named when the wait gives up
	public void WaitReady(CancellationToken a_ct) => WaitReady(false, a_ct);

	// a_orGone: false as soon as the Mod Organizer that was there has been gone for a while (GoneGrace)
	bool WaitReady(bool a_orGone, CancellationToken a_ct)
	{
		var (seen, goneAt) = (false, (long?)null);
		var sw = AwakeClock.Begin();
		TimeSpan? quietSince = null, lastAt = null;
		var lastCpu = TimeSpan.Zero;
		while (true) {
			a_ct.ThrowIfCancellationRequested();
			if (a_orGone) {
				var running = IsRunning();
				seen |= running;
				goneAt = running ? null : goneAt ?? Environment.TickCount64;
				if (seen && goneAt is { } since && Environment.TickCount64 - since >= GoneGrace.TotalMilliseconds) {
					return false;
				}
			}
			var s = (ReadyProbe ?? ReadNow)();
			var now = sw.Elapsed;
			var already = s.Box != null && Mo2Words.AlreadyOpen(s.Box);
			var answer = s.Box != null && (Mo2Words.RequestLost(s.Box) || already && WeJustLaunched());
			if (answer && now > ReadyLimit) {
				throw new StepFailedException($"Mod Organizer was not ready after {ReadyLimit.TotalMinutes:0.#} minutes - its box stays open after OK: " + Trim(s.Box!));
			}
			if (answer && already) {
				_log.Detail("a second copy of Mod Organizer, started at the same moment, said one is already running - answered OK (it ends)");
				PressBox(s.Box!);
				quietSince = null;
				a_ct.WaitHandle.WaitOne(Poll);
				continue;
			}
			if (answer) {
				_log.Detail("Mod Organizer said it lost a request from a second copy of itself - answered OK");
				PressBox(s.Box!);
				quietSince = null;
				a_ct.WaitHandle.WaitOne(Poll);
				continue;
			}
			// (Wine says so in a box of its own, and nobody can answer it into going on)
			if (s.Box?.Contains("mscoree", StringComparison.OrdinalIgnoreCase) == true) {
				throw new StepFailedException("Mod Organizer cannot start in this Wine prefix: there is no .NET for its add-ons (Wine Mono)");
			}
			var busy = lastAt is not { } t || (s.Cpu - lastCpu).TotalMilliseconds > QuietShare * Math.Max(1, (now - t).TotalMilliseconds);
			lastCpu = s.Cpu;
			lastAt = now;
			// (its box first: a question it asks before it has its window is what the player has to know of)
			var why = s.Box != null ? "it shows a box: " + Trim(s.Box) : !s.Window ? "its window is not open" : !s.Responsive ? "it does not answer" :
				busy ? "it is still loading" : null;
			if (why == null) {
				quietSince ??= now;
				if (now - quietSince >= ReadyQuiet) {
					_readyAt = Environment.TickCount64;
					return true;
				}
			} else {
				quietSince = null;
			}
			if (now > ReadyLimit) {
				throw new StepFailedException($"Mod Organizer was not ready after {ReadyLimit.TotalMinutes:0.#} minutes - {why}");
			}
			a_ct.WaitHandle.WaitOne(Poll);
		}
	}

	// closes MO2 by its own window message (re-sent every 20 s), answering its questions; refused while it downloads or the game
	// runs (MO2 answers "programs are still running" by ending them)
	// a download or a game started while the run goes: MO2 is never closed under it - the run waits for it to end (up to
	// a_busyWait), then gives up with the reason
	public static TimeSpan BusyWait { get; set; } = TimeSpan.FromMinutes(30);

	public Func<bool>? RunningProbe { get; set; }

	// a Mod Organizer whose path cannot be read counts as running (no profile file is written under it)
	// A list of processes Windows would not give is no proof that Mod Organizer is closed: it counts as open, and nothing is
	// written under it. Each of the two looks is judged right after it (the second one working again once hid the first's failure)
	bool IsRunning()
	{
		if (RunningProbe?.Invoke() is { } probed) {
			return probed;
		}
		if (Mo2.Vortex != null) {
			// (Vortex may stay open: nothing of a run writes a file it holds)
			return false;
		}
		var (mine, unreadable) = Settled(Mo2ProcessesBoth, () => StaysUnreadable().Count > 0);
		return mine.Count > 0 || unreadable.Count > 0 || Procs.LookFailed || OwnStarting();
	}

	// One that cannot be read is just starting or ending, another one as like as not: looked at again once it can be told where it is -
	// and again when that look meets the next such one. a_stays: one stays unreadable (it has waited for that)
	public static (List<int> Mine, List<int> Unreadable) Settled(Func<(List<int> Mine, List<int> Unreadable)> a_look, Func<bool> a_stays)
	{
		var now = a_look();
		for (var again = 0; again < 20 && now.Mine.Count == 0 && now.Unreadable.Count > 0 && !a_stays(); ++again) {
			now = a_look();
		}
		return now;
	}

	// the run was asked to stop (the run's own cancellation): a close made for the put-back waits for nothing it can do without -
	// set by the run; none = never asked
	public CancellationToken StopAsked { get; set; }

	public Func<List<(int Pid, string Image)>>? ForeignProbe { get; set; }

	public Func<List<int>?>? RepackProbe { get; set; }

	// Faster Archives' own program, started by the run's game or under this Mod Organizer. Mod Organizer ends the programs
	// under it when it closes, and a repack cut off leaves archives half written: the close waits for it like for a
	// program of the player's (a Stop leaves its window open on purpose - FasterArchives.Wait).
	// null: Windows would not give its list of processes. That is no answer - least of all "none runs" - and Mod Organizer
	// stays open on it
	public List<int>? Repackers()
	{
		var running = Procs.Pids(FasterArchives.ToolImage);
		if (Procs.LookFailed) {
			return null;
		}
		if (running.Count == 0) {
			return running;
		}
		Started.Sweep();
		var owned = Started.Owned();
		var found = new List<int>();
		foreach (var p in running) {
			if (owned.Contains(p)) {
				found.Add(p);
				continue;
			}
			var under = IsMo2s(p, out var blind, true);
			// whose it is could not be read: counted, so the close waits rather than ends a repack that may be this instance's
			if (under || blind) {
				found.Add(p);
			}
		}
		return found;
	}

	// Why Mod Organizer may not be closed right now (null: nothing holds it), looked at once: a download, the game, Faster
	// Archives' repack, a program the player started under it. A close waits on any of these; a box that opens a tool through
	// Mod Organizer asks this first, so the player is told what holds it instead of a window that waits without a word.
	// A list of processes Windows would not give is no answer: neither "no game runs" nor "no repack does" nor "nothing of yours
	// runs under Mod Organizer" was learned, and Mod Organizer ends what runs under it when it closes.
	public string? WhyNotClosable(CancellationToken a_ct = default)
	{
		var dl = DownloadsInProgress(a_ct);
		a_ct.ThrowIfCancellationRequested();
		var game = GameRunning();
		var blind = GameProbe == GameLook && Procs.LookFailed;
		List<(int Pid, string Image)> theirs;
		if (ForeignProbe != null) {
			theirs = ForeignProbe();
		} else {
			theirs = ForeignAtWork();
			blind |= ForeignBlind;
		}
		var repack = (RepackProbe ?? Repackers)();
		blind |= repack == null;
		return WhyBusy(dl, game, theirs.Select(t => t.Image).ToList(), repack, blind);
	}

	// the words for what holds Mod Organizer open (null: nothing does)
	public static string? WhyBusy(IReadOnlyList<string> a_downloads, IReadOnlyList<string> a_game, IReadOnlyList<string> a_theirs, IReadOnlyList<int>? a_repack, bool a_blind) =>
		a_downloads.Count > 0 ? Reasons.Of(Reasons.Downloading, string.Join(", ", a_downloads.Take(3))) :
		a_game.Count > 0 ? Reasons.Of(Reasons.GameRuns, string.Join(", ", a_game)) :
		a_repack is { Count: > 0 } ? Reasons.RepackOpen :
		a_theirs.Count > 0 ? Reasons.Of(Reasons.TheirsRuns, string.Join(", ", a_theirs.Distinct())) :
		a_blind || a_repack == null ? Reasons.NotListed :
		null;

	// Mod Organizer stays open. The one the player had open, held in place of being closed at Start, is the run's own from here on:
	// counted as theirs, the next look would stop the run and ask them to close it - and it always is open for who starts this
	// program from its Tools menu, where the companion this option needs has its entry
	void Hold()
	{
		HeldOpen = true;
		if (AllowCloseTheirs) {
			foreach (var p in Pids().Where(p => !_ownMo2.SameProcess(p)).ToList()) {
				_ownMo2.Add(p);
			}
		}
	}

	public void Close(TimeSpan? a_timeout = null, CancellationToken a_ct = default)
	{
		if (Mo2.Vortex is { } vortex) {
			// (nothing to close: what the player switched in Vortex comes into the lists before the run writes them)
			ToolEnded();
			vortex.Pull(ProfileName);
			return;
		}
		LateStartsSettled(a_ct);
		if (!IsRunning()) {
			HeldOpen = false;
			return;
		}
		if (RunningProbe == null) {
			// one this run started a moment ago becomes readable within seconds: only one that stays unreadable is somebody else's
			for (var w = AwakeClock.Begin(); OwnStarting() && Pids().Count == 0 && w.Elapsed < StartingGrace;) {
				if (a_ct.WaitHandle.WaitOne(250)) {
					break;
				}
			}
			if (StaysUnreadable().Count > 0) {
				throw new Mo2BusyException("a Mod Organizer runs that this program cannot read (started as administrator?) - close it by hand, then start again");
			}
		}
		// (a test that fakes MO2 with RunningProbe fakes the player's copy with TheirsProbe too, or it has none)
		if (!AllowCloseTheirs && (RunningProbe == null || TheirsProbe != null)) {
			WaitForTheirs(a_ct);
			if (!IsRunning()) {
				return;
			}
		}
		WaitUntilClosable(a_ct);
		// the player may be working in the run's own Mod Organizer (one per instance - a second start lands in this one): while it
		// is in front and touched in the last PlayerQuiet, the close waits for the player to stop (never shuts a window under them)
		if (RunningProbe == null) {
			WaitWhilePlayerUses(a_ct);
		}
		if (CompanionOn && RunningProbe == null) {
			// Mod Organizer stays open, and the run writes the order files under it. Before that it reads them in again: a change of the
			// player's it holds unwritten (its writer waits 200 ms) is written first - Mod Organizer writes a pending list before it
			// reads one - and its lists then match the files. Left pending, its writer put its whole list over the run's write a
			// moment later, and the run's switches were undone
			if (HeldOpen) {
				ReadBackIn(a_ct, true);
				Hold();
				return;
			}
			var why = "does not answer";
			// (asked first whether it answers at all: one that does not is given up on in seconds, never after the refresh's minutes)
			if (Companion.Ask(Mo2, ProfileName, "ping", CompanionPing, a_ct)) {
				// (one from before "refresh keep" did nothing: the run has written nothing yet, so Mod Organizer closes and saves its own)
				if (ReadBackIn(a_ct, true, true)) {
					Hold();
					return;
				}
				why = "is from an earlier version";
			}
			_log.Warn($"Mod Organizer's companion {why}, so Mod Organizer closes between the steps as usual (add the Tools menu entry in Settings, and start Mod Organizer once)");
			CompanionOn = false;
			CompanionGaveUp?.Invoke();
		}
		if (HeldOpen) {
			ReadBackIn(a_ct);
		}
		AnswerLinkQuestion();
		_log.Detail("closing Mod Organizer");
		_boxesBeforeClose = [.. Uia.Boxes(Pids()).Select(b => b.Text)];
		var sw = AwakeClock.Begin();
		var limit = a_timeout ?? TimeSpan.FromMinutes(5);
		var lastPost = TimeSpan.FromSeconds(-30);
		var heldTold = false;
		(TimeSpan Worked, TimeSpan Since)? bare = null;
		// a Stop ends this wait too (the tools box's Stop reaches it while Mod Organizer stays open); a close made without one -
		// the put-back's - waits as before
		while (IsRunning() && sw.Elapsed < limit) {
			a_ct.ThrowIfCancellationRequested();
			var began = sw.Elapsed;
			// (never while a program of someone else's has begun under it since)
			var atWork = RunningProbe == null ? ForeignAtWork() : [];
			if (atWork.Count > 0) {
				if (!heldTold) {
					_log.Warn($"{string.Join(", ", atWork.Select(t => t.Image).Distinct())} runs under Mod Organizer - waiting for it to end before closing it");
					heldTold = true;
				}
				if (sw.Elapsed > BusyWait) {
					throw new Mo2BusyException($"{Reasons.Of(Reasons.TheirsRuns, string.Join(", ", atWork.Select(t => t.Image).Distinct()))} for {BusyWait.TotalMinutes:0} minutes - Mod Organizer is never closed under it");
				}
			} else if (sw.Elapsed - lastPost > TimeSpan.FromSeconds(20)) {
				// (still loading, it has no window yet: asked the moment it has one, not twenty seconds later)
				var h = MainWindow();
				if (h != 0) {
					// (asked before and still open: a box of its own may hold it, and that is hidden with a window the player minimized)
					if (lastPost > TimeSpan.Zero) {
						Native.Unminimize(h);
					}
					Native.PostMessage(h, Native.WM_CLOSE, 0, 0);
					lastPost = sw.Elapsed;
				} else if (RunningProbe == null && sw.Elapsed > TimeSpan.FromSeconds(20)) {
					// (a window it has put away - a newer Mod Organizer can hide in the notification area - takes the close as well)
					foreach (var away in Native.TopWindowsOf(Pids(), false).Where(IsMain)) {
						Native.PostMessage(away, Native.WM_CLOSE, 0, 0);
						lastPost = sw.Elapsed;
					}
				}
			}
			// It took the close (its lists and settings are saved before its window goes), nothing runs under it, and it neither ends
			// nor does anything: nobody can close that by hand either, there is no window to close
			if ((lastPost > TimeSpan.Zero || !Young()) && NoWindow() is { } worked && (RunningProbe != null || ForeignChildren(false).Count == 0)) {
				if (bare is not { } b || (worked - b.Worked).TotalMilliseconds > 1000) {
					bare = (worked, sw.Elapsed);
				} else if (sw.Elapsed - b.Since >= LeftoverGrace) {
					_log.Warn("Mod Organizer closed its window but did not end - its leftover, which did nothing any more, is ended");
					EndLeftover();
					bare = null;
				}
			} else {
				bare = null;
			}
			if (MeetAll) {
				_ = ForeignChildren(false);
			}
			AnswerCloseBoxes();
			Waits.Pause(TimeSpan.FromMilliseconds(700), a_ct);
			// (the time such a program takes is none of Mod Organizer's: all of this look, on a busy PC far more than its pause)
			limit += atWork.Count > 0 ? sw.Elapsed - began : TimeSpan.Zero;
		}
		if (IsRunning()) {
			// said with its cause: the box it shows that this run does not answer (the player's own work in it) holds it open
			var limitSaid = limit.TotalMinutes >= 1 ? $"{limit.TotalMinutes:0.#} min" : $"{limit.TotalSeconds:0} s";
			var open = RunningProbe == null ? Uia.Boxes(Pids()).Select(b => b.Text).FirstOrDefault(_leftAlone.Contains) : null;
			var under = RunningProbe == null ? ForeignChildren(false).Select(t => t.Image).Distinct().ToList() : [];
			throw new StepFailedException($"Mod Organizer did not close within {limitSaid} - " +
				(open != null ? "it shows a box only the player can answer: " + Trim(open) :
					under.Count > 0 ? $"{string.Join(", ", under)} still runs under it; let it finish or close it, then start again" :
					HowItStands() + "; close it by hand, then start again"));
		}
		_log.Detail($"Mod Organizer closed after {sw.Elapsed.TotalSeconds:0} s");
		a_ct.WaitHandle.WaitOne(800);
	}

	// for so long a Mod Organizer without a window is taken for one that is still starting
	public static TimeSpan ComingUp { get; set; } = TimeSpan.FromMinutes(1);

	// the Mod Organizer that is open began to run (UTC, null: not known) - the offline tests give their own
	public Func<DateTime?>? BeganProbe { get; set; }

	bool Young() => (BeganProbe != null ? BeganProbe() : Pids().Select(Procs.StartTime).Max()) is { } began && DateTime.UtcNow - began < ComingUp;

	// It can take half an hour, so the simple log and the window say what it is on - the run looked stuck on nothing. What is
	// the player's to end (their program, the game) is asked of them; a download or a repack ends by itself
	void WaitUntilClosable(CancellationToken a_ct)
	{
		var waited = AwakeClock.Begin();
		string? told = null;
		Action<string>? shownBy = null;
		try {
			while (true) {
				a_ct.ThrowIfCancellationRequested();
				if (WhyNotClosable(a_ct) is not { } why) {
					break;
				}
				if (waited.Elapsed > BusyWait) {
					throw new Mo2BusyException($"{why} for {BusyWait.TotalMinutes:0} minutes - Mod Organizer is never closed under it");
				}
				if (why != told) {
					var said = Reasons.Of(Doings.Mo2Held, why, $"{BusyWait.TotalMinutes:0}");
					_log.Warn(said);
					_log.Simple("Note: " + said, Level.Warn);
					shownBy?.Invoke("");
					var held = TextForm.Of(why, [Reasons.GameRuns, Reasons.TheirsRuns]);
					var ask = held?.Form switch { Reasons.GameRuns => Asks.CloseGame, Reasons.TheirsRuns => Asks.CloseProgram, _ => null };
					shownBy = ask != null ? WaitingForPlayer : NowDoing;
					shownBy?.Invoke(ask != null ? Asks.Of(ask, held!.Value.Values[0]) : said);
					told = why;
				}
				Waits.Pause(TimeSpan.FromSeconds(5), a_ct);
			}
		} finally {
			shownBy?.Invoke("");
		}
	}

	// The programs that work on in this setup's Mod Organizer's virtual folder with no Mod Organizer above them any more, begun
	// since a_since: what a run that was cut off had started, when Mod Organizer went with it. One in another install's virtual
	// folder is not among them, whether that one is open or not: its hook library is another file. Nor is one under a Mod
	// Organizer that is open (the caller has closed this setup's)
	public static Func<DateTime, List<(int Pid, string Image)>>? OrphanProbe { get; set; }

	List<(int Pid, string Image)> Orphans(DateTime a_since)
	{
		var up = new Dictionary<int, int>();
		foreach (var (pid, parent) in Procs.Snapshot()) {
			up[pid] = parent;
		}
		bool UnderMo2(int a_pid)
		{
			for (int at = a_pid, hops = 0; hops < 16 && up.TryGetValue(at, out var p) && p != 0 && p != at && Procs.StartTime(p) <= Procs.StartTime(at); at = p, ++hops) {
				if (Procs.Image(p).Equals("ModOrganizer.exe", StringComparison.OrdinalIgnoreCase)) {
					return true;
				}
			}
			return false;
		}
		var ours = Path.GetDirectoryName(Mo2.Exe);
		var found = new List<(int, string)>();
		foreach (var pid in up.Keys.Where(p => p != Environment.ProcessId)) {
			if (Procs.StartTime(pid) is not { } began || began < a_since || Procs.Image(pid) is not { Length: > 0 } image || image.Equals("ModOrganizer.exe", StringComparison.OrdinalIgnoreCase) ||
			    s_idlers.Contains(image, StringComparer.OrdinalIgnoreCase) || !Hooked(pid, ours) || UnderMo2(pid)) {
				continue;
			}
			_met[pid] = began;
			found.Add((pid, image));
		}
		return found;
	}

	// A put-back after a run whose program and Mod Organizer are both gone: a tool that still works would write on into the
	// outputs that were just put back - new files among the old ones, and nobody told. Waited for like one under Mod Organizer
	public void WaitForOrphans(DateTime a_since, CancellationToken a_ct)
	{
		var look = OrphanProbe ?? (RunningProbe == null ? Orphans : static _ => []);
		var waited = AwakeClock.Begin();
		var told = "";
		while (look(a_since) is { Count: > 0 } left) {
			a_ct.ThrowIfCancellationRequested();
			var names = string.Join(", ", left.Select(l => l.Image).Distinct());
			if (waited.Elapsed > BusyWait) {
				throw new Mo2BusyException($"{names}, started by the run that was cut off, still works after {BusyWait.TotalMinutes:0} minutes - let it finish or close it, then put the profile back again");
			}
			if (names != told) {
				var said = $"{names}, started by the run that was cut off, still works - the profile is put back when it has ended (closing it ends the wait; up to {BusyWait.TotalMinutes:0} minutes)";
				_log.Warn(said);
				_log.Simple(said, Level.Warn);
				told = names;
			}
			Waits.Pause(Poll, a_ct);
		}
	}

	readonly HashSet<string> _leftAlone = [];
	HashSet<string> _boxesBeforeClose = [];

	// a Mod Organizer set to words we cannot read (its own setting, else Windows' language, as it picks one itself)
	public static bool SpeaksOther(string a_setting, string a_windows) => !(a_setting == "" ? a_windows : a_setting).StartsWith("en", StringComparison.OrdinalIgnoreCase);

	public static TimeSpan PlayerQuiet { get; set; } = TimeSpan.FromSeconds(45);

	// a_sinceStart: how long ago the run started that Mod Organizer (null: it did not). It comes to the front by itself, so what
	// was touched before it was there - START in the runner's own window, above all - says nothing about it
	public static bool PlayerUsing(IReadOnlyCollection<int> a_mo2Pids, int a_foregroundPid, TimeSpan a_sinceInput, TimeSpan? a_sinceStart = null) =>
		a_mo2Pids.Contains(a_foregroundPid) && a_sinceInput < PlayerQuiet && (a_sinceStart is not { } start || a_sinceInput < start);

	// told what the run waits for where it is not the player's to end ("" once it goes on): the window shows it as what the run does now
	public Action<string>? NowDoing { get; set; }

	void WaitWhilePlayerUses(CancellationToken a_ct)
	{
		var told = false;
		var w = AwakeClock.Begin();
		try {
			while (PlayerUsing(Pids(), Native.ForegroundPid(), Native.SincePlayersInput(), _mo2LaunchedAt is { } at ? TimeSpan.FromMilliseconds(Environment.TickCount64 - at) : null)) {
				if (!told) {
					var said = Reasons.Of(Doings.Mo2InUse, $"{PlayerQuiet.TotalSeconds:0}");
					_log.Warn(said);
					_log.Simple("Note: " + said, Level.Warn);
					NowDoing?.Invoke(said);
					told = true;
				}
				if (w.Elapsed > UserWait) {
					throw new Mo2BusyException($"Mod Organizer was in use for {UserWait.TotalMinutes:0} minutes - the run stopped here without closing it; run again from this step when it is free");
				}
				a_ct.ThrowIfCancellationRequested();
				a_ct.WaitHandle.WaitOne(TimeSpan.FromSeconds(2));
			}
		} finally {
			if (told) {
				NowDoing?.Invoke("");
			}
		}
	}

	// the questions and notices Mod Organizer itself shows when it closes - every Windows language says them in its own words, so
	// the known shapes are read by their key words in English and by MO2's own one-button notice (an OK alone). In another language
	// nothing else is answered Yes: its only close question is the downloads one (read off its source), told by the state below.
	// A question about files (to recycle, delete, move or copy them - a plugin's, shown while Mod Organizer closes) is the
	// player's, whatever else its words say
	public static bool CloseBox(string a_text, int a_buttons = 0) =>
		a_buttons == 1 ||
		(!System.Text.RegularExpressions.Regex.IsMatch(a_text, @"\b(recycl\w*|delet\w*|remov\w*|mov(e|es|ed|ing)|cop(y|ies|ied)|files?)\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase) &&
		 System.Text.RegularExpressions.Regex.IsMatch(a_text, @"\b(quit\w*|exit\w*|clos\w*|error\w*|fail\w*|warning\w*|notification\w*)\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase));

	// a box MO2 shows while closing: the downloads question is never answered Yes (Cancel, and closing stops); "programs are
	// still running" gets Yes only when every one of them is this run's (else No - MO2 would end the player's own program); its
	// Notifications window and its own Qt error boxes block the close - answered OK / Close
	void AnswerCloseBoxes()
	{
		var otherWords = SpeaksOther(Mo2.Language, System.Globalization.CultureInfo.CurrentUICulture.Name);
		foreach (var box in Uia.Boxes(Pids())) {
			// A question of its own making, left open: about a program it was asked to start (its last answer calls that off), or
			// about a plugin, before it has its window (the last one loads it). None is about closing, and it closes after each
			if (box.Mo2Question && box.Answers is { Count: > 0 } answers) {
				_log.Detail($"Mod Organizer has a question open: {Trim(box.Text)} - {Uia.Name(answers[^1])}");
				Uia.Press(answers[^1]);
				continue;
			}
			// what the box asks cannot be read in another language, but the state it would ask about can
			var cameAfter = otherWords && !_boxesBeforeClose.Contains(box.Text);
			if (box.Text.Contains("download", StringComparison.OrdinalIgnoreCase) || (cameAfter && DownloadsInProgress().Count > 0)) {
				var cancel = Uia.Button(box.Element, "Cancel", "No") ?? (cameAfter ? Uia.NoByPlace(box.Buttons) : null);
				if (cancel != null) {
					Uia.Press(cancel);
				}
				throw new Mo2BusyException("Mod Organizer asked about downloads in progress - answered Cancel, left open: " + Trim(box.Text));
			}
			if (box.Text.Contains("running", StringComparison.OrdinalIgnoreCase) || cameAfter) {
				var theirs = ForeignChildren(false).Where(t => !IsIdler(t)).ToList();
				// (whose they are could not be read: never Yes on that)
				if (theirs.Count > 0 || ForeignBlind) {
					if ((Uia.Button(box.Element, "No", "Cancel") ?? (cameAfter ? Uia.NoByPlace(box.Buttons) : null)) is { } no) {
						Uia.Press(no);
					}
					throw new Mo2BusyException("Mod Organizer asked to end programs that are still running, " +
						(theirs.Count > 0 ? $"among them the player's ({string.Join(", ", theirs.Select(t => t.Image).Distinct())})" : "and Windows would not say whose they are") +
						$" - answered No, left open: {Trim(box.Text)}");
				}
			}
			// only the boxes MO2 itself shows on closing are answered (a quit question, its own error / notice); any other box
			// may be the player's own work in MO2 and is left alone - the close then waits, and names it at its limit
			if (!CloseBox(box.Text, box.Buttons.Count)) {
				if (_leftAlone.Add(box.Text)) {
					_log.Warn($"Mod Organizer shows a box this run does not answer - left for the player: {Trim(box.Text)}");
				}
				continue;
			}
			// a one-button notice is pressed by its only button whatever its words (a Mod Organizer in another language)
			var ok = box.Buttons.Count == 1 ? box.Buttons[0] : Uia.Button(box.Element, "Yes", "OK", "Close", "Exit");
			if (ok != null) {
				_log.Detail($"Mod Organizer asked on close: {Trim(box.Text)} - {Uia.Name(ok)}");
				Uia.Press(ok);
			}
		}
		var main = MainWindow();
		if (main != 0) {
			// by its class and its button's object name in any language (MO2's ProblemsDialog, closeButton)
			foreach (var w in Uia.InFrontOf(main, Pids()).Where(w => Uia.Name(w) == "Notifications" || Uia.ClassName(w) == "ProblemsDialog")) {
				if ((Uia.Button(w, "Close") ?? Uia.RealButtons(w).FirstOrDefault(b => Uia.AutomationId(b).EndsWith("closeButton", StringComparison.Ordinal))) is { } c) {
					_log.Detail("Mod Organizer's notifications box closed");
					Uia.Press(c);
				}
			}
		}
	}

	static string Trim(string a_s) => a_s.Length > 200 ? a_s[..200] + " ..." : a_s;

	// Mod Organizer starts a tool that lies in a mod where the game sees it: in Data, which only its virtual folder shows there (its
	// source, 2.5.2: adjustForVirtualized). Wine opens the folder a program starts in before that program is under the virtual one,
	// finds none, and starts it in Windows' own folder (seen with Nemesis, which then found none of its files; Linux guides
	// have players make such folders by hand). So the folder is made for real, empty, and goes again with the run.
	// a_folder: the folder the tool is set to start in
	readonly List<string> _startFolders = [];

	public static string? StartFolderIn(string a_mods, string a_data, string? a_folder)
	{
		if (string.IsNullOrWhiteSpace(a_folder) || !Files.IsUnder(a_folder, a_mods)) {
			return null;
		}
		var parts = Path.GetRelativePath(a_mods, a_folder).Split('\\', StringSplitOptions.RemoveEmptyEntries);
		return parts.Length > 1 ? Path.Combine([a_data, .. parts[1..]]) : null;
	}

	void MakeStartFolder(string? a_folder)
	{
		if (!Wine.Here || StartFolderIn(Mo2.ModsDir, Path.Combine(Mo2.GameDir, "Data"), a_folder) is not { } real) {
			return;
		}
		try {
			var missing = new Stack<string>();
			for (var at = real; !Directory.Exists(at); at = Path.GetDirectoryName(at)!) {
				missing.Push(at);
			}
			while (missing.TryPop(out var dir)) {
				Directory.CreateDirectory(dir);
				_startFolders.Add(dir);
			}
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			_log.Warn($"the folder the tool starts in could not be made in the game's Data ({e.Message}) - it may not find its files");
		}
	}

	// (deepest first; one that holds anything by now is not this program's to take away)
	void RemoveStartFolders()
	{
		foreach (var dir in _startFolders.AsEnumerable().Reverse()) {
			try {
				Directory.Delete(dir);
			} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			}
		}
		_startFolders.Clear();
	}

	// run one of MO2's executables through the running instance; returns the tool's process once it exists
	public Process RunExecutable(string a_title, string a_image, string? a_args, CancellationToken a_ct, TimeSpan? a_startTimeout = null) =>
		RunThrough(a_title, a_image, a_args, null, a_startTimeout, false, a_ct) ?? throw EndedAtOnce(a_image);

	// The same for one that ends by itself when its work is done, however short that was: it is handed back also when it has
	// ended by then, and the step judges it by its exit code and what it wrote
	public Process RunToItsEnd(string a_title, string a_image, string? a_args, CancellationToken a_ct) =>
		RunThrough(a_title, a_image, a_args, static () => false, null, false, a_ct) ?? throw EndedAtOnce(a_image);

	// a program by its own path, one that is in no Executables list (an add-on's). Null: it started and had ended again before it
	// was seen, as a small patcher does; a_wrote (the file it makes is there) says so where Mod Organizer keeps no log of it
	// a_awaited: the program that is awaited, where a_path is a command line that starts it
	public Process? RunProgram(string a_path, string a_image, string? a_args, CancellationToken a_ct, Func<bool>? a_wrote = null, string? a_awaited = null) =>
		RunThrough(a_path, a_image, a_args, a_wrote ?? (static () => false), null, true, a_ct, a_awaited);

	// Vortex has no virtual folder: a program is started as it stands on the disk, on the game folder as just deployed. Null: it had
	// ended before it was seen
	Process? StartDirect(string a_title, string a_image, string? a_args, bool a_byPath, RanBefore? a_old, TimeSpan a_limit, CancellationToken a_ct)
	{
		var entry = a_byPath ? new Mo2Executable(a_title, a_title, "", "") : Mo2.Executable(a_title) ??
			throw new StepFailedException($"Mod Organizer has no executable called \"{a_title}\"");
		if (!File.Exists(entry.Binary)) {
			throw new StepFailedException($"\"{a_title}\" names a program which does not exist: {entry.Binary}");
		}
		a_ct.ThrowIfCancellationRequested();
		var args = string.IsNullOrEmpty(a_args) ? entry.Arguments : a_args;
		var program = Mo2.Vortex!.Started(entry.Binary);
		var own = Path.GetDirectoryName(entry.Binary)!;
		var pid = Launch(Quote(program) + (args == "" ? "" : " " + args), entry.WorkingDirectory == "" || Files.SamePath(entry.WorkingDirectory, own) ? Path.GetDirectoryName(program)! : entry.WorkingDirectory);
		Ours(pid);
		var starter = pid;
		if (!Path.GetFileName(entry.Binary).Equals(a_image, StringComparison.OrdinalIgnoreCase)) {
			// A starter of the tool (a script host, a launcher): the tool itself is waited for by its image. One the player opens meanwhile is not
			// it: what the starter started is on the run's record. (A starter that was over before it got there has nothing on record)
			var onRecord = Procs.StartTime(starter) != null;
			bool Its(int a_pid)
			{
				Started.Sweep();
				return Started.Owned().Contains(a_pid);
			}
			pid = 0;
			for (var sw = AwakeClock.Begin(); pid == 0; pid = FreshPid(a_image, a_old, onRecord ? Its : null)) {
				if (a_byPath && sw.Elapsed > QuickToolSettle && Procs.StartTime(starter) == null) {
					// (its starter has ended and it is nowhere: done before it was seen)
					return null;
				}
				if (sw.Elapsed > a_limit) {
					throw new StepFailedException($"{a_image} did not start within {a_limit.TotalMinutes:0} minutes - is the program \"{a_title}\" right?");
				}
				if (a_ct.WaitHandle.WaitOne(Poll)) {
					a_ct.ThrowIfCancellationRequested();
				}
			}
			Ours(pid);
		}
		_log.Detail($"{a_image} started (process {pid})");
		return OpenLive(pid, a_image, out _);
	}

	// a tool or the game has ended: with Vortex, what it wrote into the game's Data folder goes into the overwrite folder
	public void ToolEnded()
	{
		if (Mo2.Vortex is not { } vortex) {
			return;
		}
		if (vortex.Collect() is > 0 and var n) {
			_log.Detail($"{n} new file(s) of the game's Data folder collected");
		}
		if (vortex.LeftThere is { Count: > 0 } left) {
			_log.Warn($"{left.Count} file(s) of the game's Data folder are not known to be the cut-off tool's and stay where they stand: {string.Join(", ", left.Take(5))}{(left.Count > 5 ? ", ..." : "")}");
		}
		// (as under Mod Organizer, and no undo brings the old ones back there either: said, so the player knows which mods to install anew)
		if (vortex.WrittenInto is { Count: > 0 } into) {
			_log.Warn($"{into.Count} file(s) of installed mods were written into where they stand, so the mods hold the changed files now: {string.Join(", ", into.Take(5))}{(into.Count > 5 ? ", ..." : "")}");
		}
	}

	void Waiting(string a_what)
	{
		if (a_what != "") {
			_log.Warn(a_what);
		}
		WaitingForPlayer?.Invoke(a_what);
	}

	// the run's lists are final: with Vortex they are handed back to it and deployed, and what no output took goes back into Data
	public void HandBack()
	{
		if (Mo2.Vortex is not { } vortex) {
			return;
		}
		ToolEnded();
		vortex.GiveBack();
		vortex.WaitsForPlayer = Waiting;
		try {
			vortex.Push(ProfileName, _log, CancellationToken.None);
			vortex.Ended();
		} catch (StepFailedException e) {
			// (an IOException: the put-back stays on offer, as for any list that could not be written)
			throw new IOException(e.Message, e);
		}
	}

	// how long a program that started must stay unseen before it counts as ended (one that starts itself again is seen in it)
	public static TimeSpan QuickToolSettle { get; set; } = TimeSpan.FromSeconds(5);

	// how often what the watch for a tool just asked for has found (Glimpses) is taken in, and how long one that has ended is given to
	// come back under another number (a launcher that starts itself again)
	static readonly TimeSpan Glance = TimeSpan.FromMilliseconds(20);
	static readonly TimeSpan ComesBack = TimeSpan.FromSeconds(2);

	// The same for a tool that may have done its work before anyone looks: a small patcher is over in a tenth of a second. Looked
	// for twice a second it is never seen, and its work would be thrown away as that of a tool that "did not start". It is held
	// from the moment it is listed, so its exit code can be read after it has ended.
	// a_made: the tool's own work is there. With it, one that has ended is handed back like any other, and null means that it came
	// and went between two looks and left its work. Without it, a tool that has ended at once is a failure, said so
	// a_byPath: a_title is the program's own path, for one that is in no Executables list (an add-on's)
	public Process? RunThrough(string a_title, string a_image, string? a_args, Func<bool>? a_made, TimeSpan? a_startTimeout, bool a_byPath, CancellationToken a_ct, string? a_awaited = null)
	{
		Start(a_ct);
		var old = new RanBefore(a_image);
		// (Java is any Java program's: only a new process counts as the tool, below)
		if (old.Numbers.Count > 0 && !IsShared(a_image)) {
			throw new StepFailedException($"{a_image} is already running (process {string.Join(", ", old.Numbers)}) - close it first");
		}
		if (Mo2.Vortex != null) {
			_log.Detail($"running {a_title}{(string.IsNullOrEmpty(a_args) ? "" : " with " + a_args)}");
			return StartDirect(a_title, a_image, a_args, a_byPath, old, a_startTimeout ?? ToolStart, a_ct);
		}
		_log.Detail($"running {a_title} through Mod Organizer{(string.IsNullOrEmpty(a_args) ? "" : " with " + a_args)}");
		MakeStartFolder(a_byPath ? Path.GetDirectoryName(a_title) : Mo2.Executable(a_title) is { } entry ?
			string.IsNullOrWhiteSpace(entry.WorkingDirectory) ? Path.GetDirectoryName(entry.Binary) : entry.WorkingDirectory : null);
		var cmd = RunLine(a_title, a_byPath, a_args);
		var logAt = LogLength();
		var vfsAt = VfsLogs();
		var asked = DateTime.Now;
		// what Mod Organizer starts while the tool is awaited - every process whose parent is one of its own, as it appears (a tool
		// that starts and ends between two looks is still named); kept with the rest only when the tool never appears
		var started = new List<string>();
		var known = new HashSet<int>();
		// a new process of the tool's name that Mod Organizer did not start (the player's own copy, started in the same moment): never
		// taken for the tool, so it is never closed or ended by this run - named if the tool itself never comes
		var untraced = new HashSet<int>();
		var shells = a_awaited == null || a_args == null ? null : new RanBefore(Path.GetFileName(a_title));
		// each new process of the tool's name, held from the look that found it; Ours: Mod Organizer started it, or one of these did
		var held = new Dictionary<int, (Process Process, bool Ours)>();
		// Mod Organizer's own process, known from before the request: one that crashes right after it has started the tool is
		// still the one that started it. (Another one the player opened beside it is none: whom the request went to is known at
		// the first look)
		var open = Pids().ToHashSet();
		using var glimpses = new Glimpses(a_image, open);
		HashSet<int>? askedOf = null;
		// for a program inside a mod Mod Organizer starts a second copy of itself, which starts the program and lives as long as it
		// does. One that ends with nothing started has given up, without a box and without a line in the log. Started: what it did start
		(Process Process, string? Started)? helper = null;
		// one seen before it was known whom the request went to, or before it could be held, with what it started: looked at again
		var early = new List<Glimpses.Seen>();
		var parents = new HashSet<int>();
		long? helperEndedAt = null;
		long? endedAt = null, madeAt = null;
		// what no list of Windows' could be had to tell whose it is: asked again at every look
		var unsure = new List<Glimpses.Seen>();
		// one of Mod Organizer's came and had ended before it could be held: there is no exit code of it to be had, but it was there
		var flown = false;
		bool OursNow(Glimpses.Seen a_one)
		{
			var blind = false;
			var ours = askedOf!.Contains(a_one.Parent) || held.TryGetValue(a_one.Parent, out var by) && by.Ours || IsMo2s(a_one.Pid, out blind, false, a_one.Parent);
			if (ours) {
				untraced.Remove(a_one.Pid);
			} else {
				if (untraced.Add(a_one.Pid)) {
					started.Add($"{DateTime.Now.ToString("HH:mm:ss.f", InvariantCulture)}  {a_one.Image} (process {a_one.Pid}, started by {a_one.Parent}) - the request went to {(askedOf.Count == 0 ? "one not known yet" : string.Join(", ", askedOf))}");
				}
				// (nor is it settled while nobody knows whom the request went to: a Mod Organizer that crashes as it starts the tool can
				// stand in the list for a moment more, and is known for the one asked only once it has left it)
				if (blind || askedOf.Count == 0) {
					unsure.Add(a_one);
				}
			}
			if (a_one.Held is { } p) {
				held[a_one.Pid] = (p, ours);
				if (ours) {
					Ours(a_one.Pid);
				}
			} else {
				flown |= ours;
			}
			return ours;
		}
		bool Look()
		{
			var came = false;
			if (askedOf is not { Count: > 0 }) {
				var first = askedOf == null;
				// (one just started cannot be read for a moment: with none known yet, it is asked for again)
				if (!first) {
					open.UnionWith(Pids());
				}
				askedOf = [.. open.Except(NotAsked())];
				parents.UnionWith(askedOf);
				glimpses.Under(parents);
				if (first) {
					glimpses.DueNow();
				}
			}
			var again = unsure.ToList();
			unsure.Clear();
			foreach (var one in again) {
				came |= OursNow(one);
			}
			var before = early.ToList();
			early.Clear();
			before.ForEach(OfItsOwn);
			while (glimpses.Next(out var one)) {
				if (Procs.SameImage(one.Image, a_image)) {
					came |= OursNow(one);
				} else {
					OfItsOwn(one);
				}
			}
			return came;
		}
		void OfItsOwn(Glimpses.Seen a_one)
		{
			if (helper is { } h && a_one.Parent == h.Process.Id) {
				// (the window of a console program is no start of anything)
				helper = (h.Process, h.Started ?? (Procs.SameImage(a_one.Image, "conhost.exe") ? null : a_one.Image == "" ? "a program without a name" : a_one.Image));
				a_one.Held?.Dispose();
			} else if (helper == null && Procs.SameImage(a_one.Image, Mo2.Exe) && (askedOf!.Count == 0 || askedOf.Contains(a_one.Parent))) {
				var second = a_one.Held ?? Glimpses.Hold(a_one.Pid);
				if (second == null && Procs.StartTime(a_one.Pid) == null) {
					return;
				}
				if (second == null || askedOf.Count == 0) {
					early.Add(a_one with { Held = second });
					return;
				}
				helper = (second, null);
				parents.Add(a_one.Pid);
				glimpses.Under(parents);
			} else if (helper == null && early.Exists(e => e.Pid == a_one.Parent)) {
				early.Add(a_one);
			} else {
				a_one.Held?.Dispose();
			}
		}
		// for the file kept of a tool that never came
		string SecondCopy()
		{
			if (helper is not { } h) {
				return early.Count == 0 ? "none was seen" : $"seen, but not known whose it is or not to be held (process {string.Join(", ", early.Select(e => e.Pid))})";
			}
			return $"process {h.Process.Id}, " + (h.Process.HasExited ? $"ended with the code {h.Process.ExitCode}" : "still running") + (h.Started != null ? $", it started something ({h.Started})" : ", nothing it started was seen");
		}
		int Watch()
		{
			Look();
			if (shells != null) {
				HoldShell(Path.GetFileName(a_title), a_args!, shells);
			}
			try {
				// a child of Mod Organizer, and any new copy of Mod Organizer itself whoever started it (the helper it runs for a
				// program it cannot start directly lives a few seconds, too short for the parent test alone)
				var mo2 = Pids().ToHashSet();
				foreach (var (child, parent) in Procs.Snapshot().Where(p => (mo2.Contains(p.Parent) || mo2.Contains(p.Pid)) && known.Add(p.Pid))) {
					started.Add($"{DateTime.Now.ToString("HH:mm:ss.f", InvariantCulture)}  {Procs.Image(child)} (process {child}, started by {parent})");
				}
			} catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) {
				if (started.Count == 0 || !started[^1].StartsWith('(')) {
					started.Add($"(processes could not be listed: {e.Message})");
				}
			}
			// only a process Mod Organizer started (or one hooked into its virtual folder) is the tool: "this run's" is what lets
			// the run close it, and end it at a Stop
			if (FreshPid(a_image, old, Traced) is var live && live != 0) {
				if (shells != null) {
					HoldShell(Path.GetFileName(a_title), a_args!, shells);
				}
				endedAt = null;
				return live;
			}
			// every one that came has ended: the last of them is the tool, once none has come back in its place
			if (held.LastOrDefault(h => h.Value.Ours) is { Value.Process: not null } last) {
				endedAt ??= Environment.TickCount64;
				return Environment.TickCount64 - endedAt >= ComesBack.TotalMilliseconds ? last.Key : 0;
			}
			// That second copy waits for the program it starts and ends with that one's code (its source, 2.5.2:
			// LaunchCommand::SpawnWaitProcess; -1 where Windows did not start it, 1 over its arguments): with 0 the tool was there
			// and ended well, however short it was
			if (helper is { Started: null } through && held.Count == 0 && through.Process.HasExited && through.Process.ExitCode == 0) {
				flown = true;
			}
			if (flown && FreshPid(a_image, old) == 0) {
				endedAt ??= Environment.TickCount64;
				return Environment.TickCount64 - endedAt >= ComesBack.TotalMilliseconds ? OnlyItsWork : 0;
			}
			// none was seen that is surely it, none of its name runs (any more), and its work is there (and still is at a later look) -
			// or, of a program by its path, Mod Organizer's log of its virtual folder names it: it was there
			if (a_made != null && FreshPid(a_image, old) == 0 && (a_made() || a_byPath && (madeAt != null || Hooked(vfsAt, a_awaited ?? a_title)))) {
				madeAt ??= Environment.TickCount64;
				return Environment.TickCount64 - madeAt >= (a_byPath ? QuickToolSettle : ComesBack).TotalMilliseconds ? OnlyItsWork : 0;
			}
			madeAt = null;
			if (helper is { Started: null } gaveUp && held.Count == 0 && gaveUp.Process.HasExited && a_made?.Invoke() != true && !a_ct.IsCancellationRequested) {
				helperEndedAt ??= Environment.TickCount64;
				if (Environment.TickCount64 - helperEndedAt >= ComesBack.TotalMilliseconds) {
					throw new StepFailedException($"{a_image} was not started: for a program that lies inside a mod, Mod Organizer starts a second copy of itself, " +
						$"and that copy ended without starting it (it ended with the code {Procs.CodeWords(gaveUp.Process.ExitCode)})." +
						(Mo2Words.HelperGivesUpOver(a_args ?? Mo2.Executable(a_title)?.Arguments ?? "") is { } over
							? $" It reads the program's arguments as options for itself, and gives up over \"{over}\". Unpack the program into a separate folder outside Mod Organizer's mods, and start it from there."
							: " Start it once from Mod Organizer's window to see whether it starts there.") +
						KeepEvidence(a_title, logAt, asked, started, SecondCopy()));
				}
			}
			return 0;
		}
		bool Traced(int a_pid)
		{
			if (held.TryGetValue(a_pid, out var h) && h.Ours || IsMo2s(a_pid)) {
				untraced.Remove(a_pid);
				return true;
			}
			untraced.Add(a_pid);
			return false;
		}
		var startLimit = a_startTimeout ?? ToolStart;
		Process? tool = null;
		try {
			var pid = LaunchTool(cmd, Watch, startLimit, a_ct, Look, a_image) ?? throw new StepFailedException(
				$"{a_image} did not start within {startLimit.TotalMinutes:0} minutes - is MO2's executable \"{a_awaited ?? a_title}\" right?" +
				(untraced.Count > 0 ? $" (a new {a_image} did start - process {string.Join(", ", untraced)} - but not through Mod Organizer: it is left alone)" : "") +
				WhatMo2Said(a_title, a_image, logAt) + KeepEvidence(a_title, logAt, asked, started, SecondCopy()));
			if (pid == OnlyItsWork) {
				_log.Detail($"{a_image} was over before it could be looked at" + (a_made?.Invoke() == true ? "; what it wrote is there" : ""));
				return null;
			}
			_log.Detail($"{a_image} started through Mod Organizer (process {pid})");
			Ours(pid);
			if (!held.TryGetValue(pid, out var h)) {
				return a_made == null ? Open(pid, a_image) : OpenLive(pid, a_image, out _);
			}
			if (a_made == null && h.Process.HasExited) {
				throw EndedAtOnce(a_image, h.Process);
			}
			return tool = h.Process;
		} finally {
			// (the holds go, all but the tool's own)
			helper?.Process.Dispose();
			early.ForEach(e => e.Held?.Dispose());
			foreach (var (p, _) in held.Values.Where(h => h.Process != tool)) {
				p.Dispose();
			}
		}
	}

	// what LaunchTool hands back for a tool that came and went and cannot be held: no look has seen it and its work is there, or one saw
	// it end (never a process's number)
	const int OnlyItsWork = -1;

	public static StepFailedException EndedAtOnce(string a_what, Process? a_p = null)
	{
		var code = 0;
		try {
			code = a_p?.ExitCode ?? 0;
		} catch (InvalidOperationException) {
		}
		return new($"{a_what} started and ended at once - start it once by hand to see what it says" + (code == 0 ? "" : $" (it ended with the code {Procs.CodeWords(code)})")) { AtOnce = code };
	}

	// Mod Organizer's logs of its virtual folder as they stand, each with its length - asked of the file itself: the folder's own
	// listing keeps an open file's old length until it is closed
	Dictionary<string, long> VfsLogs()
	{
		try {
			var logs = new DirectoryInfo(Path.GetDirectoryName(Mo2Log)!);
			return logs.Exists ? logs.EnumerateFiles("usvfs-*.log").ToDictionary(f => f.FullName, f => new FileInfo(f.FullName).Length, StringComparer.OrdinalIgnoreCase) : [];
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			return [];
		}
	}

	// whether a program was put into the virtual folder since a_from: its log names every program with its path, one that ended
	// between two looks too
	bool Hooked(Dictionary<string, long> a_from, string a_program) =>
		VfsLogs().Any(log => log.Value != a_from.GetValueOrDefault(log.Key) &&
			RawLinesSince(log.Key, a_from.GetValueOrDefault(log.Key), int.MaxValue).Any(l => HookOf(l, a_program)));

	public static bool HookOf(string a_line, string a_program) =>
		System.Text.RegularExpressions.Regex.Match(a_line, @"inithooks called .*? in process (.+?):\d+ \(") is { Success: true } m && Files.SamePath(m.Groups[1].Value, a_program);

	// A process just seen starting, held for the step. One that ended in the moment between (a missing DLL, a console tool that
	// prints how to use it and ends) is said in words, not as .NET's own "Process with an Id of 4412 is not running"
	// The process held open from here on: Procs.End ends it through this one handle, so a number that changes hands after it ended
	// never leads to another program
	public static Process Open(int a_pid, string a_what) => OpenLive(a_pid, a_what, out var why) ?? throw why;

	// the same, null for one that has ended (a_why: what is said of it then)
	static Process? OpenLive(int a_pid, string a_what, out StepFailedException a_why)
	{
		a_why = EndedAtOnce(a_what);
		Process p;
		try {
			p = Process.GetProcessById(a_pid);
		} catch (ArgumentException) {
			return null;
		}
		bool ended;
		try {
			_ = p.SafeHandle;
			ended = p.HasExited;
		} catch (System.ComponentModel.Win32Exception e) {
			p.Dispose();
			throw new StepFailedException($"{a_what} could not be held by this program ({e.Message}) - it may run as administrator while this program does not");
		} catch (InvalidOperationException) {
			ended = true;
		}
		if (ended) {
			a_why = EndedAtOnce(a_what, p);
			p.Dispose();
			return null;
		}
		return p;
	}

	public void Ours(int a_pid) => Started.Add(a_pid);

	// Mod Organizer's own log of this session (beside its ModOrganizer.ini, in "logs")
	string Mo2Log => Path.Combine(Path.GetDirectoryName(Mo2.IniPath)!, "logs", "mo_interface.log");

	long LogLength()
	{
		try {
			return File.Exists(Mo2Log) ? new FileInfo(Mo2Log).Length : 0;
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			return 0;
		}
	}

	// a tool Mod Organizer was asked to start never appeared: what Mod Organizer shows (any window beside its main one) and what it
	// wrote in its log since the request, so the failure says why - Mod Organizer rotates its logs away
	// a tool that never appeared: everything Mod Organizer did meanwhile, unfiltered, in a file of the run folder - the processes
	// it started, its whole log since the request, and which processes its virtual folder was put into (the short message keeps
	// only warnings and errors, which can leave a failed start without a cause)
	string KeepEvidence(string a_title, long a_logFrom, DateTime a_asked, List<string> a_started, string a_second)
	{
		if (_log.TextPath is not { } logPath || Path.GetDirectoryName(logPath) is not { } folder) {
			return "";
		}
		try {
			var lines = new List<string> { $"{a_title} was asked for at {a_asked:HH:mm:ss}; it never appeared.", "", "Mod Organizer's processes and their children seen while waiting (the first ones may be older than the request):" };
			lines.AddRange(a_started.Count == 0 ? NoneSeen : a_started.Select(s => "  " + s));
			lines.AddRange(["", "The second copy it starts for a program inside a mod: " + a_second, "", "Mod Organizer's log since the request:"]);
			lines.AddRange(RawLinesSince(Mo2Log, a_logFrom).Select(s => "  " + s));
			var logs = Path.GetDirectoryName(Mo2Log)!;
			var vfs = Directory.Exists(logs)
				? new DirectoryInfo(logs).EnumerateFiles("usvfs-*.log").Where(f => f.LastWriteTimeUtc >= a_asked.ToUniversalTime().AddMinutes(-1)).OrderBy(f => f.LastWriteTimeUtc).ToList()
				: new List<FileInfo>();
			foreach (var f in vfs) {
				lines.AddRange(["", $"Its virtual folder ({f.Name}):"]);
				// its few lines picked from the whole of it first, then the limit (its hook lines would otherwise push them out)
				lines.AddRange(RawLinesSince(f.FullName, 0, int.MaxValue).Where(l => l.Contains("inject", StringComparison.OrdinalIgnoreCase) ||
					l.Contains("inithooks called", StringComparison.OrdinalIgnoreCase) || l.Contains("remove from process", StringComparison.OrdinalIgnoreCase)).TakeLast(400).Select(s => "  " + s));
			}
			// a title may hold characters a file name cannot (an executable called "DynDOLOD: x64")
			var safe = string.Concat(a_title.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '-' : c)).Trim();
			var file = Path.Combine(folder, $"{(safe == "" ? "tool" : safe)} did not start.txt");
			Files.WriteAtomic(file, string.Join("\r\n", lines) + "\r\n");
			return $" Everything Mod Organizer did meanwhile is in \"{Path.GetFileName(file)}\" in the run's folder.";
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			return "";
		}
	}

	// every line a log gained after a_from (the whole log when it was started again meanwhile), at most its last a_max
	public static List<string> RawLinesSince(string a_file, long a_from, int a_max = 400)
	{
		try {
			if (!File.Exists(a_file)) {
				return [];
			}
			using var fs = new FileStream(a_file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
			var from = a_from <= fs.Length ? a_from : 0;
			from = Math.Max(from, fs.Length - 4_000_000);
			fs.Seek(from, SeekOrigin.Begin);
			using var r = new StreamReader(fs);
			var lines = r.ReadToEnd().Split('\n').Select(l => l.TrimEnd('\r')).Where(l => l != "").ToList();
			return lines.Count > a_max ? lines[^a_max..] : lines;
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			return [];
		}
	}

	string WhatMo2Said(string a_title, string a_image, long a_logFrom)
	{
		var parts = new List<string>();
		try {
			var main = MainWindow();
			foreach (var h in Native.TopWindowsOf(Pids()).Where(h => h != main)) {
				var text = Uia.FromHandle(h) is { } e ? Uia.TextOf(e, 300) : "";
				var title = Native.WindowText(h);
				if (title != "" || text != "") {
					parts.Add($"a window \"{title}\"{(text == "" || text == title ? "" : ": " + text)}");
				}
			}
		} catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) {
		}
		var lines = LogLinesSince(Mo2Log, a_logFrom, a_title, a_image);
		return (parts.Count > 0 ? " Mod Organizer shows " + string.Join("; ", parts) + "." : " Mod Organizer shows no box.") +
			(lines.Count > 0 ? " Its log since the request: " + string.Join(" | ", lines) : "");
	}

	// the lines a log gained after a_from (the whole log when it was started again meanwhile) that name the tool or are a warning /
	// error of Mod Organizer's - at most a_max, newest last
	public static List<string> LogLinesSince(string a_file, long a_from, string a_title, string a_image, int a_max = 6)
	{
		try {
			if (!File.Exists(a_file)) {
				return [];
			}
			// only the part written since the request is read (a long session's log can be large), and at most its last 1 MB
			using var fs = new FileStream(a_file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
			var from = a_from <= fs.Length ? a_from : 0;
			from = Math.Max(from, fs.Length - 1024 * 1024);
			fs.Seek(from, SeekOrigin.Begin);
			var bytes = new byte[fs.Length - from];
			fs.ReadExactly(bytes);
			var text = System.Text.Encoding.UTF8.GetString(bytes);
			var stem = Path.GetFileNameWithoutExtension(a_image);
			return text.Split('\n').Select(l => l.TrimEnd('\r').Trim()).Where(l => l != "" &&
				(l.Contains(a_title, StringComparison.OrdinalIgnoreCase) || l.Contains(stem, StringComparison.OrdinalIgnoreCase) ||
				 System.Text.RegularExpressions.Regex.IsMatch(l, @"\[(E|W)\]|\b(error|warning|failed)\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase)))
				.TakeLast(a_max).Select(l => l.Length > 240 ? l[..240] + " ..." : l).ToList();
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			return [];
		}
	}

	// hand MO2 one request and wait for the tool's process; a request MO2 lost (its "secondary process" box) is asked again
	// once MO2 is ready - at most twice more
	// a_accept: a process of this image can also be somebody else's (Java), so being new is not enough
	public static int FreshPid(string a_image, RanBefore? a_old, Func<int, bool>? a_accept = null)
	{
		var procs = Procs.ByImage(a_image);
		var pid = procs.Select(p => p.Id).FirstOrDefault(id => a_old?.Has(id) != true && (a_accept == null || a_accept(id)));
		procs.ForEach(p => p.Dispose());
		return pid;
	}

	// started under the Mod Organizer this run's requests go to, or hooked into its virtual folder (the shell that started it may
	// have ended; another Mod Organizer's virtual folder is not this one's). A process ends only by a PID this run started
	bool IsMo2s(int a_pid) => IsMo2s(a_pid, out _);

	// a_blind: Windows would not give its list of processes, so "not under Mod Organizer" was not learned
	// a_any: under any Mod Organizer of this program, a second one the player opened included (what a close waits for)
	// a_parent: what started it, where that is known (0: not) - Windows' list no longer names one that has ended by now
	public bool IsMo2s(int a_pid, out bool a_blind, bool a_any = false, int a_parent = 0)
	{
		var mo2 = Pids().ToHashSet();
		a_blind = Procs.LookFailed;
		HashSet<int> others = [];
		if (!a_any) {
			// (what a program on the run's record started is the run's, whichever of them still lives)
			Started.Sweep();
			if (Started.Owned().Contains(a_pid)) {
				return true;
			}
			others = NotAsked();
			a_blind |= Procs.LookFailed;
		}
		var parents = new Dictionary<int, int>();
		foreach (var (pid, parent) in Procs.Snapshot()) {
			parents[pid] = parent;
		}
		if (a_parent != 0) {
			parents[a_pid] = a_parent;
		}
		a_blind |= Procs.LookFailed;
		var at = a_pid;
		for (var up = 0; up < 8 && parents.TryGetValue(at, out var parent) && !Procs.OnlyItsNumber(at, parent); ++up, at = parent) {
			// (a copy of itself Mod Organizer starts for a program it cannot start straight: whose that one is, its own parent says)
			if (mo2.Contains(parent) && !others.Contains(parent)) {
				return true;
			}
		}
		// (they share one hook library: with another one open, or not known, its parent alone says whose it is)
		if (others.Count > 0 || a_blind && !a_any) {
			return false;
		}
		try {
			using var p = Process.GetProcessById(a_pid);
			return InVfs(p, Path.GetDirectoryName(Mo2.Exe));
		} catch (Exception e) when (e is ArgumentException or InvalidOperationException) {
			return false;
		}
	}

	// The command file a tool is started through runs before the tool does: its interpreter goes on the run's record as it appears,
	// so a Stop in that moment ends it with whatever it starts (looked for once more as the tool is found: the two can come between
	// one look for it and the look for the tool). a_seen: those judged already, the ones from before the start included
	void HoldShell(string a_image, string a_args, RanBefore a_seen)
	{
		foreach (var pid in Procs.Pids(a_image).Where(p => !a_seen.Has(p))) {
			// Mod Organizer's AND on this request: the player may open one through Mod Organizer, or run the file by hand
			// (one that cannot be told yet, or not yet as Mod Organizer's, is looked at again)
			var asked = IsShellOf(pid, a_args);
			if (asked == true && IsMo2s(pid)) {
				a_seen.Add(pid);
				Ours(pid);
			} else if (asked == false) {
				a_seen.Add(pid);
			}
		}
	}

	// whether a command interpreter was started with these very arguments ("/c <file>", a path without spaces). Null: not known
	public static bool? IsShellOf(int a_pid, string a_args) =>
		Procs.CommandLine(a_pid) is { } line ? Unquoted(line).EndsWith(" " + Unquoted(a_args), StringComparison.OrdinalIgnoreCase) : null;

	static string Unquoted(string a_text) => a_text.Replace("\"", "", StringComparison.Ordinal).Trim();

	// how long a program asked of Mod Organizer may take to come: with many mods it puts its virtual folder together first (the offline
	// tests shorten it)
	public static TimeSpan ToolStart { get; set; } = TimeSpan.FromMinutes(3);

	// how long no Mod Organizer may be there, the tool not come yet, before the request counts as gone with it
	public static TimeSpan GoneGrace { get; set; } = TimeSpan.FromSeconds(8);

	// a_look: a quick look for the tool between two whole ones; true ends the pause
	// a_name: the program's file, as a message about it names it
	public int? LaunchTool(string a_cmd, Func<int> a_freshPid, TimeSpan a_limit, CancellationToken a_ct, Func<bool>? a_look = null, string a_name = "the program")
	{
		var gone = false;
		_easyLodSaid.Clear();
		for (var attempt = 0; attempt < 3; ++attempt) {
			if (gone) {
				Start(a_ct);
			} else if (attempt > 0 || !StillReady()) {
				WaitReady(a_ct);
			}
			a_ct.ThrowIfCancellationRequested();
			_readyAt = null;
			NoteAsked();
			var askedTool = Asking();
			_mo2LaunchedAt = Environment.TickCount64;
			// the second Mod Organizer that hands the request on is the run's own, never taken for the player's while it lives
			try {
				_ownMo2.Add(Launch(a_cmd, Path.GetDirectoryName(Mo2.Exe)!));
				Asked(null, askedTool);
			} catch (StartUnansweredException e) {
				// the request may have reached the open Mod Organizer all the same: the tool is waited for as always, so one it
				// starts is on the run's record (a tool left open off the record would hold Mod Organizer, and the put-back, open),
				// and the second Mod Organizer that carries the request is waited for before Mod Organizer counts as closed
				Asked(e.Answer, askedTool);
				_log.Warn(e.Message + " - waiting for the tool all the same");
			} catch {
				Asked(null, askedTool);
				throw;
			}
			var waited = AwakeClock.Begin();
			var lost = false;
			gone = false;
			long? goneAt = null;
			AwakeClock? easyLod = null;
			void EasyLodOver()
			{
				if (easyLod is not { IsRunning: true }) {
					return;
				}
				easyLod.Stop();
				_log.Detail($"EasyLod's look took {easyLod.Elapsed.TotalSeconds:0} s");
				NowDoing?.Invoke("");
			}
			while ((waited.Elapsed < a_limit || (easyLod is { IsRunning: true } && easyLod.Elapsed < EasyLodWait)) && !lost && !gone) {
				if (a_ct.IsCancellationRequested) {
					EasyLodOver();
					CallOff(a_freshPid);
					a_ct.ThrowIfCancellationRequested();
				}
				if (a_freshPid() is var pid && pid != 0) {
					// (it can come within the very look in which EasyLod ended)
					EasyLodOver();
					return pid;
				}
				a_look?.Invoke();
				// EasyLod's plugin holds the start back while it brings its LOD up to date - ten minutes for a first build, and longer:
				// that is no start that failed, and the limit counts from its end. (There is nothing to answer in Mod Organizer meanwhile)
				if (EasyLodWorks()) {
					if (easyLod == null) {
						_log.Say(EasyLod.Busy);
						NowDoing?.Invoke(EasyLod.Busy);
						easyLod = AwakeClock.Begin();
					}
					if (easyLod.Elapsed < EasyLodWait) {
						waited.Restart();
					}
					a_ct.WaitHandle.WaitOne(Poll);
					continue;
				}
				if (easyLod is { IsRunning: true }) {
					EasyLodOver();
					waited.Restart();
				}
				if (ReadyProbe == null) {
					AnswerBeforeATool(a_name);
				}
				lost = (ReadyProbe ?? ReadNow)().Box is { } said && Mo2Words.RequestLost(said);
				// Mod Organizer itself is no more (it crashed, or was closed by hand) and the tool did not come: nothing will start
				// it.
				goneAt = IsRunning() ? null : goneAt ?? Environment.TickCount64;
				gone = goneAt is { } since && Environment.TickCount64 - since >= GoneGrace.TotalMilliseconds;
				if (a_look == null) {
					a_ct.WaitHandle.WaitOne(Poll);
				} else {
					for (var w = AwakeClock.Begin(); !a_look() && w.Elapsed < Poll && !a_ct.WaitHandle.WaitOne(Glance);) {
					}
				}
			}
			EasyLodOver();
			if (gone) {
				if (attempt == 2) {
					throw new StepFailedException($"Mod Organizer closed {attempt + 1} times before the tool started - its log (logs\\mo_interface.log) may say why");
				}
				_log.Warn("Mod Organizer closed before the tool started (it crashed, or was closed by hand) - starting it again and asking once more");
				continue;
			}
			if (!lost) {
				// (one last look: on a PC that stood still for longer than the limit had left, it came in that very time)
				return a_freshPid() is var late && late != 0 ? late : null;
			}
			_log.Warn("Mod Organizer lost the request (a second copy of it started while it was busy) - asking again once it is ready");
		}
		return null;
	}

	// EasyLod's plugin at work before the game starts: its builder runs under Mod Organizer. (Never told by its window with the bar: that
	// one comes after three seconds, and is gone again as soon as the last world begins - its bar is full then, and Qt closes a
	// full one - while that world is still built for minutes.) The offline tests give their own answer
	public Func<bool>? EasyLodProbe { get; set; }

	bool EasyLodWorks() => EasyLodProbe?.Invoke() ?? (RunningProbe == null && EasyLod.Watches(Mo2) && EasyLodBuilders().Count > 0);

	List<int> EasyLodBuilders()
	{
		// (known by its own place, in this Mod Organizer's plugins, not by its parent's: Windows does not always tell the place of a
		// Mod Organizer that is loading something, and a builder that then passed for nobody's built on after a Stop)
		return EasyLod.Program(Mo2) is not { } program ? [] :
			[.. Procs.Of(EasyLod.ProgramFile).Where(p => Procs.Image(p.Parent).Equals("ModOrganizer.exe", StringComparison.OrdinalIgnoreCase) && Procs.PathOf(p.Pid) is { } at && Files.SamePlace(at, program)).Select(p => p.Pid)];
	}

	// A Stop while a start was on its way. Mod Organizer has the request and may start the tool all the same, a moment from now:
	// waited for that long, and ended as the run's own. (Not on its record, a tool that comes seconds after the Stop would pass for
	// one of the player's, and Mod Organizer would stay open for it)
	// EasyLod's plugin may hold the start back just then. Its own way out, "Skip", starts the game all the same: so its builder is
	// ended, and the plugin's question whether to start the game anyway is answered No. What was built so far stays, and its next
	// look goes on from there (its source: _build)
	void CallOff(Func<int> a_freshPid)
	{
		var watches = RunningProbe == null && EasyLod.Watches(Mo2);
		var held = false;
		TimeSpan? refused = null;
		for (var sw = AwakeClock.Begin(); ; Thread.Sleep(200)) {
			if (a_freshPid() is var came && came != 0) {
				if (came > 0) {
					Ours(came);
					// (ended here: the Stop's own look at what the run started is over by now)
					var image = Procs.Image(came);
					if (Procs.StartTime(came) is { } at && came != Environment.ProcessId && Procs.KillTree(came, at)) {
						_log.Warn($"Stop: ended {image} (process {came}), started by this run");
					}
				}
				return;
			}
			foreach (var pid in watches ? EasyLodBuilders() : []) {
				held = true;
				if (Procs.StartTime(pid) is { } began && Procs.KillOnly(pid, began)) {
					_log.Detail("EasyLod's look called off: Stop was pressed");
				}
			}
			if (sw.Elapsed > (refused ?? (held ? TimeSpan.FromSeconds(17) : TimeSpan.Zero)) + LateTool) {
				return;
			}
			if (!watches) {
				continue;
			}
			foreach (var box in Uia.Boxes(Pids())) {
				if (EasyLod.Answer(box.Title, box.Text, true) is { } way) {
					if (Uia.Button(box.Element, way) is { } button && Uia.Press(button)) {
						held = true;
						refused ??= way == "No" ? sw.Elapsed : null;
					}
				} else if (refused != null && !box.Mo2Question && box.Buttons.Count == 1) {
					// (Mod Organizer says next that the program did not start. Still open, that box swallowed the close that follows, and
					// the next one is sent twenty seconds later: so it is seen gone first)
					var open = Native.TopWindowsOf(Pids()).Count;
					Uia.Press(box.Buttons[0]);
					for (var i = 0; i < 20 && Native.TopWindowsOf(Pids()).Count >= open; ++i) {
						Thread.Sleep(100);
					}
					return;
				}
			}
		}
	}

	// how long after a Stop a tool that was just asked for may still come
	public static TimeSpan LateTool { get; set; } = TimeSpan.FromSeconds(3);

	readonly HashSet<string> _easyLodSaid = [];

	// how long it is given at the most: a first build of a big modlist on a slow PC
	public static TimeSpan EasyLodWait { get; set; } = TimeSpan.FromHours(2);

	// What Mod Organizer asks between a request and the start of its program. About Steam: it goes on without - no tool needs it,
	// and a game's start has seen to Steam itself (EnsureSteam). It cannot start the program: no use waiting for that one. The
	// rest is the player's to decide, and said at once
	void AnswerBeforeATool(string a_name)
	{
		foreach (var box in Uia.Boxes(Pids())) {
			if (!box.Mo2Question) {
				// (a box just answered can still stand there at the next look: said once)
				if (EasyLod.Answer(box.Title, box.Text) is { } way && Uia.Button(box.Element, way, "OK") is { } button && Uia.Press(button) && _easyLodSaid.Add(box.Text)) {
					_log.Warn($"EasyLod's plugin in Mod Organizer says: {Trim(box.Text)} - {way}");
				}
				continue;
			}
			var answers = box.Answers;
			var names = answers.Select(Uia.Name).ToList();
			if (Mo2Words.AsksAboutSteam(box.Asked, names)) {
				if (Uia.Press(answers[1])) {
					_log.Detail($"Mod Organizer asks about Steam before it starts the program - {names[1]}");
				}
			} else if (answers.Count == 0 && box.Buttons.Count > 0) {
				var said = Mo2Words.Readable(box.Text, a_name);
				said = said.Length > 500 ? said[..500] + " ..." : said;
				Uia.Press(Uia.Button(box.Element, "OK") ?? box.Buttons[^1]);
				throw new StepFailedException("Mod Organizer cannot start the program: " + said);
			} else if (_leftAlone.Add(box.Text)) {
				_log.Warn($"Mod Organizer asks before it starts the program, and only the player can answer: {Trim(box.Text)}");
				_log.Simple("Note: Mod Organizer asks something before it starts the program - answer it and the run goes on", Level.Warn);
			}
		}
	}

	// the game through MO2's executable (SKSE); returns the game's process id once it exists
	public int LaunchGame(string a_title, Func<int> a_gamePid, CancellationToken a_ct)
	{
		EnsureSteam(a_ct);
		Start(a_ct);
		var startLimit = TimeSpan.FromMinutes(5);
		if (Mo2.Vortex != null) {
			_log.Detail($"starting the game ({a_title})");
			using (StartDirect(a_title, Path.GetFileName(Mo2.Executable(a_title)?.Binary ?? a_title), null, false, null, startLimit, a_ct)) {
			}
			for (var sw = AwakeClock.Begin(); sw.Elapsed < startLimit;) {
				if (a_gamePid() is var up && up != 0) {
					Started.Add(up);
					return up;
				}
				if (a_ct.WaitHandle.WaitOne(Poll)) {
					a_ct.ThrowIfCancellationRequested();
				}
			}
			throw new StepFailedException($"the game did not start within {startLimit.TotalMinutes:0} minutes");
		}
		var pid = LaunchTool(RunLine(a_title, false, null), a_gamePid, startLimit, a_ct) ??
			throw new StepFailedException($"the game did not start within {startLimit.TotalMinutes:0} minutes - is MO2's executable \"{a_title}\" right?");
		// the run's own game: the only one it may close (a game the player starts is never touched)
		Started.Add(pid);
		return pid;
	}

	// a Steam copy of the game needs Steam running: without it Mod Organizer's game start stops on its own "start Steam?" question
	// and waits there - so Steam is started first (silently, from the path it registered) and given time to sign in
	public Func<bool>? SteamRunningProbe { get; set; }
	public Func<string?>? SteamExeProbe { get; set; }
	public static TimeSpan SteamWait { get; set; } = TimeSpan.FromMinutes(2);
	public static TimeSpan SteamSettle { get; set; } = TimeSpan.FromSeconds(20);

	// a Steam build ships steam_api64.dll wherever its folder was copied to (a modlist's "Stock Game"); a GOG build does not
	public static bool IsSteamGame(string a_gameDir) =>
		File.Exists(Path.Combine(a_gameDir, "steam_api64.dll")) || a_gameDir.Replace('/', '\\').Contains(@"\steamapps\", StringComparison.OrdinalIgnoreCase);

	static string? SteamExe()
	{
		var p = Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamExe", null) as string;
		return string.IsNullOrEmpty(p) ? null : Path.GetFullPath(p.Replace('/', '\\'));
	}

	// the last look saw Proton's stand-in for Steam and no Windows Steam: from in here no Steam can be started
	static bool s_protonAlone;

	// A Steam another Windows user was given in this session ("Run as") serves that user's games alone. a_mine: whether it runs as this user
	// (null: Windows would not say, as of one started as administrator); a_noted: the one Steam has on record for this user, by which the
	// game's own steam_api64.dll finds it
	public static bool ServesThisUser(int a_pid, bool? a_mine, int a_noted) => a_mine ?? a_noted == a_pid;

	static int SteamOnRecord() => Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam\ActiveProcess", "pid", 0) as int? ?? 0;

	// a Steam of another Windows account on this PC does not serve this user's game
	static bool SteamInMySession()
	{
		int session;
		using (var self = Process.GetCurrentProcess()) {
			session = self.SessionId;
		}
		var (found, standIn) = (false, false);
		foreach (var p in Procs.ByImage("steam.exe")) {
			using (p) {
				try {
					var here = p.SessionId == session && (Wine.Here || ServesThisUser(p.Id, Procs.Mine(p.Id), SteamOnRecord()));
					// (Proton's own, in the system's folder: it says nothing of Steam itself)
					var proton = Wine.Here && Wine.IsStandIn(p);
					(found, standIn) = (found || (here && !proton), standIn || (here && proton));
				} catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) {
				}
			}
		}
		s_protonAlone = standIn && !found;
		return found || (Wine.Here && (Wine.SteamUp() ?? standIn));
	}

	public void EnsureSteam(CancellationToken a_ct) => EnsureSteam(Mo2.GameDir, a_ct);

	public void EnsureSteam(string a_gameDir, CancellationToken a_ct)
	{
		if (!IsSteamGame(a_gameDir)) {
			return;
		}
		bool Up() => SteamRunningProbe?.Invoke() ?? SteamInMySession();
		// (before the question: with Proton's there, no Steam for Windows is started, which Proton keeps a file of in the prefix)
		if (SteamRunningProbe == null && Wine.StandInForSteam(a_ct)) {
			_log.Detail("Proton's own Steam put beside the game");
		}
		if (Up()) {
			return;
		}
		var exe = (SteamExeProbe ?? SteamExe)();
		if (exe == null || (SteamExeProbe == null && (s_protonAlone || !File.Exists(exe)))) {
			throw new StepFailedException("Steam is not running and its program could not be found - start Steam, then start the run again");
		}
		_log.Detail("Steam is not running - starting it (Mod Organizer waits for it before the game starts)");
		Launch($"{Quote(exe)} -silent", Path.GetDirectoryName(exe)!);
		var sw = AwakeClock.Begin();
		while (!Up()) {
			a_ct.ThrowIfCancellationRequested();
			if (sw.Elapsed > SteamWait) {
				throw new StepFailedException($"Steam did not start within {SteamWait.TotalMinutes:0} minutes - start it, then start the run again");
			}
			a_ct.WaitHandle.WaitOne(Poll);
		}
		a_ct.WaitHandle.WaitOne(SteamSettle);
		a_ct.ThrowIfCancellationRequested();
	}

	// run an arbitrary program inside MO2's virtual folder (MO2 cannot start some tools straight - FasterNGIO ends at once); its
	// process (by its image, once it appears) is the run's own, so a stop ends it by PID. Only a process Mod Organizer started or
	// hooked into its virtual folder is that tool: a copy the player opens in the same minute is never taken for it, nor ended.
	// a_over: it has come and gone, by what it left behind. Null: it did not come in time, or is over
	public int? RunInside(string a_program, string a_args, string a_image, CancellationToken a_ct, Func<bool>? a_over = null)
	{
		Start(a_ct);
		var old = new RanBefore(a_image);
		if (Mo2.Vortex != null) {
			using var direct = StartDirect(a_program, a_image, a_args, true, old, ToolStart, a_ct);
			return direct?.Id;
		}
		var shell = Path.GetFileName(a_program);
		var shells = new RanBefore(shell);
		var pid = LaunchTool(RunLine(a_program, true, a_args), () => {
			HoldShell(shell, a_args, shells);
			var came = FreshPid(a_image, old, IsMo2s);
			return came == 0 && a_over?.Invoke() == true && FreshPid(a_image, old) == 0 ? OnlyItsWork : came;
		}, ToolStart, a_ct, null, a_image);
		if (pid is not { } p || p == OnlyItsWork) {
			return null;
		}
		Ours(p);
		HoldShell(shell, a_args, shells);
		return p;
	}
}
