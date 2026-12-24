using System.Diagnostics;

namespace ToolRunner;

public sealed class Mo2BusyException(string a_message) : Exception(a_message);

public sealed class StepFailedException(string a_message) : Exception(a_message);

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

	// (a WMI start cannot reach a hidden desktop: its WinstationDesktop setting was ignored and the window opened on the player's
	// screen - measured; a hidden start goes through HiddenDesktop.Start, which watches for exactly that)
	public static int StartDetached(string a_commandLine, string a_cwd) => StartDetached(a_commandLine, a_cwd, ShowNoActivate);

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
		var pid = 0;
		Exception? failed = null;
		// the asker's end and the caller's giving up, told apart under one lock: a start that comes back after the caller has
		// said it failed is ended at once - left running, nobody would have it on record (a Mod Organizer that started that
		// way was taken for the player's own)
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
					throw new InvalidOperationException($"code {rc}");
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
				throw new StartUnansweredException($"Windows could not start {a_commandLine} (its management service did not answer within {StartAnswer.TotalMinutes:0} minutes)", late.Task);
			}
		}
		if (pid != 0) {
			return pid;
		}
		if (failed != null) {
			throw new InvalidOperationException($"Windows could not start {a_commandLine} ({failed.Message})", failed);
		}
		return pid;
	}

	// a global instance named on every command line (else MO2 opens the instance it used last)
	string Instance => Mo2.GlobalName is { } n ? " -i " + Quote(n) : "";

	// one argument for a Windows command line (the CommandLineToArgvW rules): backslashes before a quote and at the end doubled,
	// so "D:\LOD\" does not swallow the next argument
	public static string Quote(string a)
	{
		if (a.Length > 0 && a.IndexOfAny([' ', '\t', '"']) < 0) {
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

	public List<int> Unreadable() => Mo2Processes(true);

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
			} else if (string.Equals(Path.GetFullPath(exe), want, StringComparison.OrdinalIgnoreCase)) {
				mine.Add(p.Id);
			}
			p.Dispose();
		}
		return (mine, unreadable);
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
			if (image == "" || image.Equals("ModOrganizer.exe", StringComparison.OrdinalIgnoreCase) || IsThisProgram(image)) {
				continue;
			}
			if (a_windowed && Native.TopWindowsOf([pid]).Count == 0) {
				continue;
			}
			outList.Add((pid, image));
		}
		return outList;
	}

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
	// the step that goes on may write again (read in again at its end) - a held Mod Organizer that counted as open refused them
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
			throw new StepFailedException($"Mod Organizer's companion did not read the lists back in within {CompanionRefresh.TotalMinutes:0} minutes - put the profile back, then switch off \"Keep Mod Organizer open\" in Settings");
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
				(File.Exists(done) && SameBytes(stub, done, a_ct) ? stale : active).Add(Path.GetFileName(stub));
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
	List<(int Pid, string Image)> Leftovers()
	{
		var roots = new[] { Mo2.BaseDir, Path.GetDirectoryName(Mo2.Exe)!, Mo2.GameDir }.Select(Path.GetFullPath).ToList();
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
		var sw = Stopwatch.StartNew();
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
		return Native.TopWindowsOf(pids).FirstOrDefault(h => Native.WindowText(h).Contains("Mod Organizer v2", StringComparison.Ordinal));
	}

	public void Start(CancellationToken a_ct)
	{
		if (Mo2.Vortex is { } vortex) {
			ToolEnded();
			vortex.WaitsForPlayer = Waiting;
			vortex.Push(ProfileName, _log, a_ct);
			vortex.Look();
			return;
		}
		if (HeldOpen) {
			if (IsRunning()) {
				ReadBackIn(a_ct);
			} else {
				HeldOpen = false;
			}
		}
		if (!Running) {
			WaitForLeftovers(a_ct);
			// a Stop already asked for never starts Mod Organizer (it would only have to be closed again for the put-back)
			a_ct.ThrowIfCancellationRequested();
			_log.Detail($"starting Mod Organizer (profile {ProfileName})");
			var askedAt = Asking();
			_mo2LaunchedAt = Environment.TickCount64;
			try {
				_lastStarted = Launch($"{Quote(Mo2.Exe)}{Instance} -p {Quote(ProfileName)}", Path.GetDirectoryName(Mo2.Exe)!);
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
		WaitReady(a_ct);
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
	// list it by name yet, or not let its path be read - it still counts as running (a put-back that read "closed" in that moment
	// wrote the order files under it)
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
		Started.Release();
		_ownMo2.Release();
	}

	// The player's Mod Organizer this run's requests go to, as one is handed over (null: the run's own takes them). Mod Organizer
	// gives every request to the first one started; a second, opened beside it with --multiple, takes none
	(int Pid, DateTime At)? _askedOf;

	void NoteAsked()
	{
		_askedOf = null;
		if (_lastStarted is { } own && _ownMo2.SameProcess(own)) {
			return;
		}
		foreach (var p in TheirMo2()) {
			if (Procs.StartTime(p) is { } at && (_askedOf is not { } first || at < first.At)) {
				_askedOf = (p, at);
			}
		}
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

	// Told what the run waits on the player for while it waits for their own Mod Organizer to close, and "" once it goes on:
	// the run puts it in its record, where the window (another process) reads it and shows its waiting-for-you band. It used
	// to be a flag here that nothing could read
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
		WaitingForPlayer?.Invoke("close the Mod Organizer opened meanwhile and the run goes on by itself");
		try {
			var w = Stopwatch.StartNew();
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

	public Func<ReadySignals>? ReadyProbe { get; set; }
	public Action<string>? PressBoxProbe { get; set; }
	public Func<string, string, int> Launch { get; set; } = a_mo2.Vortex == null ? StartDetached : HiddenDesktop.StartBeside;
	public static TimeSpan ReadyQuiet { get; set; } = TimeSpan.FromSeconds(3);
	public static TimeSpan ReadyLimit { get; set; } = TimeSpan.FromMinutes(5);
	public static TimeSpan Poll { get; set; } = TimeSpan.FromMilliseconds(500);
	const double QuietShare = 0.16;
	const string SecondaryBox = "secondary process";
	// a second ModOrganizer.exe started in the same second as another (an nxm link, the player's click): its own box, OK ends it.
	// Answered only within a minute of a start this run sent - a box of a copy the player started is left to the player
	const string AlreadyBox = "already running";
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

	// MO2's "secondary process" box is ours to answer (it only says the request was lost - the caller asks again);
	// any other box of MO2's keeps it from being ready and is named when the wait gives up
	public void WaitReady(CancellationToken a_ct)
	{
		var sw = Stopwatch.StartNew();
		TimeSpan? quietSince = null, lastAt = null;
		var lastCpu = TimeSpan.Zero;
		while (true) {
			a_ct.ThrowIfCancellationRequested();
			var s = (ReadyProbe ?? ReadNow)();
			var now = sw.Elapsed;
			var answer = s.Box != null && (s.Box.Contains(SecondaryBox, StringComparison.OrdinalIgnoreCase) ||
				s.Box.Contains(AlreadyBox, StringComparison.OrdinalIgnoreCase) && WeJustLaunched());
			if (answer && now > ReadyLimit) {
				throw new StepFailedException($"Mod Organizer was not ready after {ReadyLimit.TotalMinutes:0.#} minutes - its box stays open after OK: " + Trim(s.Box!));
			}
			if (answer && s.Box!.Contains(AlreadyBox, StringComparison.OrdinalIgnoreCase)) {
				_log.Detail("a second copy of Mod Organizer, started at the same moment, said one is already running - answered OK (it ends)");
				PressBox(s.Box);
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
			var busy = lastAt is not { } t || (s.Cpu - lastCpu).TotalMilliseconds > QuietShare * Math.Max(1, (now - t).TotalMilliseconds);
			lastCpu = s.Cpu;
			lastAt = now;
			var why = !s.Window ? "its window is not open" : !s.Responsive ? "it does not answer" : s.Box != null ? "it shows a box: " + Trim(s.Box) :
				busy ? "it is still loading" : null;
			if (why == null) {
				quietSince ??= now;
				if (now - quietSince >= ReadyQuiet) {
					return;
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

	// closes MO2 by its own window message (re-sent every 20 s), answering its questions; refused while it downloads or the
	// game runs (MO2 answers "programs are still running" by ending them - a loading game once ended that way)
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
		var (mine, unreadable) = Mo2ProcessesBoth();
		return mine.Count > 0 || unreadable.Count > 0 || Procs.LookFailed || OwnStarting();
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
			theirs = ForeignChildren(true);
			blind |= ForeignBlind;
		}
		var repack = (RepackProbe ?? Repackers)();
		blind |= repack == null;
		return WhyBusy(dl, game, theirs.Select(t => t.Image).ToList(), repack, blind);
	}

	// the words for what holds Mod Organizer open (null: nothing does)
	public static string? WhyBusy(IReadOnlyList<string> a_downloads, IReadOnlyList<string> a_game, IReadOnlyList<string> a_theirs, IReadOnlyList<int>? a_repack, bool a_blind) =>
		a_downloads.Count > 0 ? "Mod Organizer is downloading (" + string.Join(", ", a_downloads.Take(3)) + ")" :
		a_game.Count > 0 ? "the game is running (" + string.Join(", ", a_game) + ")" :
		a_repack is { Count: > 0 } ? "Faster Archives' program is still open (it repacks the game's archives, or waits for a choice in its window)" :
		a_theirs.Count > 0 ? "a program started by hand runs under Mod Organizer (" + string.Join(", ", a_theirs.Distinct()) + ")" :
		a_blind || a_repack == null ? "Windows would not list the running programs, so a game, a repack or a program started by hand may run under Mod Organizer" :
		null;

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
			for (var w = Stopwatch.StartNew(); OwnStarting() && Pids().Count == 0 && w.Elapsed < StartingGrace;) {
				if (a_ct.WaitHandle.WaitOne(250)) {
					break;
				}
			}
			if (Unreadable().Count > 0) {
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
		var waited = Stopwatch.StartNew();
		var told = false;
		while (true) {
			a_ct.ThrowIfCancellationRequested();
			if (WhyNotClosable(a_ct) is not { } why) {
				break;
			}
			if (waited.Elapsed > BusyWait) {
				throw new Mo2BusyException($"{why} for {BusyWait.TotalMinutes:0} minutes - Mod Organizer is never closed under it");
			}
			if (!told) {
				_log.Warn($"{why} - waiting for it to end before closing Mod Organizer (up to {BusyWait.TotalMinutes:0} minutes)");
				told = true;
			}
			Waits.Pause(TimeSpan.FromSeconds(5), a_ct);
		}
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
				HeldOpen = true;
				return;
			}
			var why = "does not answer";
			// (asked first whether it answers at all: one that does not is given up on in seconds, never after the refresh's minutes)
			if (Companion.Ask(Mo2, ProfileName, "ping", CompanionPing, a_ct)) {
				// (one from before "refresh keep" did nothing: the run has written nothing yet, so Mod Organizer closes and saves its own)
				if (ReadBackIn(a_ct, true, true)) {
					HeldOpen = true;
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
		_log.Detail("closing Mod Organizer");
		_boxesBeforeClose = [.. Uia.Boxes(Pids()).Select(b => b.Text)];
		var sw = Stopwatch.StartNew();
		var limit = a_timeout ?? TimeSpan.FromMinutes(5);
		var lastPost = TimeSpan.FromSeconds(-30);
		// a Stop ends this wait too (the tools box's Stop reaches it while Mod Organizer stays open); a close made without one -
		// the put-back's - waits as before
		while (IsRunning() && sw.Elapsed < limit) {
			a_ct.ThrowIfCancellationRequested();
			if (sw.Elapsed - lastPost > TimeSpan.FromSeconds(20)) {
				var h = MainWindow();
				if (h != 0) {
					Native.PostMessage(h, Native.WM_CLOSE, 0, 0);
				}
				lastPost = sw.Elapsed;
			}
			AnswerCloseBoxes();
			Waits.Pause(TimeSpan.FromMilliseconds(700), a_ct);
		}
		if (IsRunning()) {
			// said with its cause: the box it shows that this run does not answer (the player's own work in it) holds it open
			var limitSaid = limit.TotalMinutes >= 1 ? $"{limit.TotalMinutes:0.#} minutes" : $"{limit.TotalSeconds:0} seconds";
			var open = RunningProbe == null ? Uia.Boxes(Pids()).Select(b => b.Text).FirstOrDefault(_leftAlone.Contains) : null;
			throw new StepFailedException($"Mod Organizer did not close within {limitSaid} - " +
				(open != null ? "it shows a box only the player can answer: " + Trim(open) : "it shows no box this program knows; close it by hand, then start again"));
		}
		_log.Detail($"Mod Organizer closed after {sw.Elapsed.TotalSeconds:0} s");
		a_ct.WaitHandle.WaitOne(800);
	}

	readonly HashSet<string> _leftAlone = [];
	HashSet<string> _boxesBeforeClose = [];

	// a Mod Organizer set to words we cannot read (its own setting, else Windows' language, as it picks one itself)
	public static bool SpeaksOther(string a_setting, string a_windows) => !(a_setting == "" ? a_windows : a_setting).StartsWith("en", StringComparison.OrdinalIgnoreCase);

	public static TimeSpan PlayerQuiet { get; set; } = TimeSpan.FromSeconds(45);

	public static bool PlayerUsing(IReadOnlyCollection<int> a_mo2Pids, int a_foregroundPid, TimeSpan a_sinceInput) =>
		a_mo2Pids.Contains(a_foregroundPid) && a_sinceInput < PlayerQuiet;

	void WaitWhilePlayerUses(CancellationToken a_ct)
	{
		var told = false;
		var w = Stopwatch.StartNew();
		while (PlayerUsing(Pids(), Native.ForegroundPid(), Native.SinceLastInput())) {
			if (!told) {
				_log.Warn($"Mod Organizer is in use - the run closes it once it was left alone for {PlayerQuiet.TotalSeconds:0} seconds (or switched to another window)");
				told = true;
			}
			if (w.Elapsed > UserWait) {
				throw new Mo2BusyException($"Mod Organizer was in use for {UserWait.TotalMinutes:0} minutes - the run stopped here without closing it; run again from this step when it is free");
			}
			a_ct.ThrowIfCancellationRequested();
			a_ct.WaitHandle.WaitOne(TimeSpan.FromSeconds(2));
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
				var theirs = ForeignChildren(false);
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
		if (main != 0 && Uia.FromHandle(main) is { } e) {
			// by its class and its button's object name in any language (MO2's ProblemsDialog, closeButton)
			foreach (var w in Uia.All(e, System.Windows.Automation.ControlType.Window).Where(w => Uia.Name(w) == "Notifications" || Uia.ClassName(w) == "ProblemsDialog")) {
				if ((Uia.Button(w, "Close") ?? Uia.RealButtons(w).FirstOrDefault(b => Uia.AutomationId(b).EndsWith("closeButton", StringComparison.Ordinal))) is { } c) {
					_log.Detail("Mod Organizer's notifications box closed");
					Uia.Press(c);
				}
			}
		}
	}

	static string Trim(string a_s) => a_s.Length > 200 ? a_s[..200] + " ..." : a_s;

	// run one of MO2's executables through the running instance; returns the tool's process once it exists
	public Process RunExecutable(string a_title, string a_image, string? a_args, CancellationToken a_ct, TimeSpan? a_startTimeout = null)
	{
		var proc = RunThrough(a_title, a_image, a_args, a_startTimeout, false, null, a_ct);
		if (proc == null) {
			throw new StepFailedException($"{a_image} started and ended at once - start it once by hand to see what it says");
		}
		return proc;
	}

	// a program by its own path, one that is in no Executables list (an add-on's). Null: it started and had ended again before it
	// was seen, as a small patcher does; a_wrote (the file it makes is there) says so where Mod Organizer keeps no log of it
	// a_awaited: the program that is awaited, where a_path is a command line that starts it
	public Process? RunProgram(string a_path, string a_image, string? a_args, CancellationToken a_ct, Func<bool>? a_wrote = null, string? a_awaited = null) =>
		RunThrough(a_path, a_image, a_args, null, true, a_wrote, a_ct, a_awaited);

	// Vortex has no virtual folder: a program is started as it stands on the disk, on the game folder as just deployed. Null: it had
	// ended before it was seen
	Process? StartDirect(string a_title, string a_image, string? a_args, bool a_byPath, HashSet<int> a_old, TimeSpan a_limit, CancellationToken a_ct)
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
			// a starter of the tool (a script host, a launcher): the tool itself is waited for by its image
			pid = 0;
			for (var sw = Stopwatch.StartNew(); pid == 0; pid = FreshPid(a_image, a_old)) {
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
		return OpenLive(pid, a_image);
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
		// (as under Mod Organizer, and no undo brings the old ones back there either: said, so the player knows which mods to install anew)
		if (vortex.WrittenInto is { Count: > 0 } into) {
			_log.Warn($"{into.Count} file(s) of your mods were written into where they stand, so the mods' own copies are changed: {string.Join(", ", into.Take(5))}{(into.Count > 5 ? ", ..." : "")}");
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

	Process? RunThrough(string a_title, string a_image, string? a_args, TimeSpan? a_startTimeout, bool a_byPath, Func<bool>? a_wrote, CancellationToken a_ct, string? a_awaited = null)
	{
		Start(a_ct);
		var old = Procs.Pids(a_image).ToHashSet();
		// (Java is any Java program's: only a new process counts as the tool, below)
		if (old.Count > 0 && !IsShared(a_image)) {
			throw new StepFailedException($"{a_image} is already running (process {string.Join(", ", old)}) - close it first");
		}
		if (Mo2.Vortex != null) {
			_log.Detail($"running {a_title}{(string.IsNullOrEmpty(a_args) ? "" : " with " + a_args)}");
			return StartDirect(a_title, a_image, a_args, a_byPath, old, a_startTimeout ?? TimeSpan.FromMinutes(3), a_ct);
		}
		_log.Detail($"running {a_title} through Mod Organizer{(string.IsNullOrEmpty(a_args) ? "" : " with " + a_args)}");
		var cmd = $"{Quote(Mo2.Exe)}{Instance} -p {Quote(ProfileName)} run {(a_byPath ? "" : "-e ")}{Quote(a_title)}" + (string.IsNullOrEmpty(a_args) ? "" : $" -a {Quote(a_args)}");
		var logAt = LogLength();
		var vfsAt = VfsLogs();
		var asked = DateTime.Now;
		// a program by its path that came and went between two looks: since when that is known (0: it is not)
		long goneSince = 0;
		var ended = false;
		// what Mod Organizer starts while the tool is awaited - every process whose parent is one of its own, as it appears (a tool
		// that starts and ends between two looks is still named); kept with the rest only when the tool never appears
		var started = new List<string>();
		var known = new HashSet<int>();
		// a new process of the tool's name that Mod Organizer did not start (the player's own copy, started in the same moment): never
		// taken for the tool, so it is never closed or ended by this run - named if the tool itself never comes
		var untraced = new HashSet<int>();
		var shells = a_awaited == null || a_args == null ? null : Procs.Pids(Path.GetFileName(a_title)).ToHashSet();
		int Watch()
		{
			if (shells != null) {
				HoldShell(Path.GetFileName(a_title), a_args!, shells);
			}
			try {
				// a child of Mod Organizer, and any new copy of Mod Organizer itself whoever started it (the helper it runs for a
				// program it cannot start directly lived 3 s and was missed by the parent test alone)
				var mo2 = Pids().ToHashSet();
				foreach (var (child, parent) in Procs.Snapshot().Where(p => (mo2.Contains(p.Parent) || mo2.Contains(p.Pid)) && known.Add(p.Pid))) {
					started.Add($"{DateTime.Now:HH:mm:ss.f}  {Procs.Image(child)} (process {child}, started by {parent})");
				}
			} catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) {
				if (started.Count == 0 || !started[^1].StartsWith('(')) {
					started.Add($"(processes could not be listed: {e.Message})");
				}
			}
			// only a process Mod Organizer started (or one hooked into its virtual folder) is the tool: "this run's" is what lets
			// the run close it, and end it at a Stop
			var fresh = FreshPid(a_image, old, Traced);
			if (fresh != 0 || !a_byPath) {
				return fresh;
			}
			if (goneSince == 0) {
				goneSince = Hooked(vfsAt, a_awaited ?? a_title) || a_wrote?.Invoke() == true ? Environment.TickCount64 : 0;
				return 0;
			}
			ended = Environment.TickCount64 - goneSince >= QuickToolSettle.TotalMilliseconds;
			// (any number but 0 ends the wait: the process it stands for is gone and never opened)
			return ended ? -1 : 0;
		}
		bool Traced(int a_pid)
		{
			if (IsMo2s(a_pid)) {
				untraced.Remove(a_pid);
				return true;
			}
			untraced.Add(a_pid);
			return false;
		}
		var startLimit = a_startTimeout ?? TimeSpan.FromMinutes(3);
		var pid = LaunchTool(cmd, Watch, startLimit, a_ct) ?? throw new StepFailedException(
			$"{a_image} did not start within {startLimit.TotalMinutes:0} minutes - is MO2's executable \"{a_awaited ?? a_title}\" right?" +
			(untraced.Count > 0 ? $" (a new {a_image} did start - process {string.Join(", ", untraced)} - but not through Mod Organizer: it is left alone)" : "") +
			WhatMo2Said(a_title, a_image, logAt) + KeepEvidence(a_title, logAt, asked, started));
		if (ended) {
			_log.Detail($"{a_image} started through Mod Organizer and had ended before it was seen at work");
			return null;
		}
		_log.Detail($"{a_image} started through Mod Organizer (process {pid})");
		Ours(pid);
		return OpenLive(pid, a_image);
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
	// prints how to use it and ends) is said in words - it used to reach the player as .NET's own "Process with an Id of 4412 is
	// not running"
	// The process held open from here on: Procs.End ends it through this one handle, so a number that changes hands after it
	// ended never leads to another program
	public static Process Open(int a_pid, string a_what) => OpenLive(a_pid, a_what) ??
		throw new StepFailedException($"{a_what} started and ended at once - start it once by hand to see what it says");

	// the same, null for one that has ended
	static Process? OpenLive(int a_pid, string a_what)
	{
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
	// wrote in its log since the request, so the failure says why instead of only that (Landscape Fixer's start went
	// unanswered, and by the time anyone looked Mod Organizer had rotated its logs away)
	// a tool that never appeared: everything Mod Organizer did meanwhile, unfiltered, in a file of the run folder - the processes it
	// started, its whole log since the request, and which processes its virtual folder was put into (the short message keeps only
	// warnings and errors, which twice left a failed start without a cause)
	string KeepEvidence(string a_title, long a_logFrom, DateTime a_asked, List<string> a_started)
	{
		if (_log.TextPath is not { } logPath || Path.GetDirectoryName(logPath) is not { } folder) {
			return "";
		}
		try {
			var lines = new List<string> { $"{a_title} was asked for at {a_asked:HH:mm:ss}; it never appeared.", "", "Mod Organizer's processes and their children seen while waiting (the first ones may be older than the request):" };
			lines.AddRange(a_started.Count == 0 ? NoneSeen : a_started.Select(s => "  " + s));
			lines.AddRange(["", "Mod Organizer's log since the request:"]);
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
	public static int FreshPid(string a_image, HashSet<int> a_old, Func<int, bool>? a_accept = null)
	{
		var procs = Procs.ByImage(a_image);
		var pid = procs.Select(p => p.Id).FirstOrDefault(id => !a_old.Contains(id) && (a_accept == null || a_accept(id)));
		procs.ForEach(p => p.Dispose());
		return pid;
	}

	// started under the Mod Organizer this run's requests go to, or hooked into its virtual folder (the shell that started it may
	// have ended; another Mod Organizer's virtual folder is not this one's). A process ends only by a PID this run started
	bool IsMo2s(int a_pid) => IsMo2s(a_pid, out _);

	// a_blind: Windows would not give its list of processes, so "not under Mod Organizer" was not learned
	// a_any: under any Mod Organizer of this program, a second one the player opened included (what a close waits for)
	public bool IsMo2s(int a_pid, out bool a_blind, bool a_any = false)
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
			others = [.. TheirMo2().Where(p => _askedOf is not { } asked || asked.Pid != p || asked.At != Procs.StartTime(p))];
			a_blind |= Procs.LookFailed;
		}
		var parents = new Dictionary<int, int>();
		foreach (var (pid, parent) in Procs.Snapshot()) {
			parents[pid] = parent;
		}
		a_blind |= Procs.LookFailed;
		var at = a_pid;
		for (var up = 0; up < 8 && parents.TryGetValue(at, out var parent); ++up, at = parent) {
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
	// so a Stop in that moment ends it with whatever it starts. a_seen: those judged already, the ones from before the start included
	void HoldShell(string a_image, string a_args, HashSet<int> a_seen)
	{
		foreach (var pid in Procs.Pids(a_image).Where(p => !a_seen.Contains(p))) {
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

	public int? LaunchTool(string a_cmd, Func<int> a_freshPid, TimeSpan a_limit, CancellationToken a_ct)
	{
		for (var attempt = 0; attempt < 3; ++attempt) {
			WaitReady(a_ct);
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
			var waited = Stopwatch.StartNew();
			var lost = false;
			while (waited.Elapsed < a_limit && !lost) {
				if (a_ct.IsCancellationRequested) {
					// a Stop while the start was on its way: a tool Mod Organizer has started meanwhile is the run's all the same -
					// put on its record, so the Stop ends it and nothing of it holds Mod Organizer (and the put-back) open
					if (a_freshPid() is var came && came != 0) {
						Ours(came);
					}
					a_ct.ThrowIfCancellationRequested();
				}
				if (a_freshPid() is var pid && pid != 0) {
					return pid;
				}
				lost = (ReadyProbe ?? ReadNow)().Box?.Contains(SecondaryBox, StringComparison.OrdinalIgnoreCase) == true;
				a_ct.WaitHandle.WaitOne(Poll);
			}
			if (!lost) {
				return null;
			}
			_log.Warn("Mod Organizer lost the request (a second copy of it started while it was busy) - asking again once it is ready");
		}
		return null;
	}

	// the game through MO2's executable (SKSE); returns the game's process id once it exists
	public int LaunchGame(string a_title, Func<int> a_gamePid, CancellationToken a_ct)
	{
		EnsureSteam(a_ct);
		Start(a_ct);
		var startLimit = TimeSpan.FromMinutes(5);
		if (Mo2.Vortex != null) {
			_log.Detail($"starting the game ({a_title})");
			using (StartDirect(a_title, Path.GetFileName(Mo2.Executable(a_title)?.Binary ?? a_title), null, false, [], startLimit, a_ct)) {
			}
			for (var sw = Stopwatch.StartNew(); sw.Elapsed < startLimit;) {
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
		_log.Detail($"starting the game through Mod Organizer ({a_title})");
		var pid = LaunchTool($"{Quote(Mo2.Exe)}{Instance} -p {Quote(ProfileName)} run -e {Quote(a_title)}", a_gamePid, startLimit, a_ct) ??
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

	// a Steam of another Windows account on this PC does not serve this user's game
	static bool SteamInMySession()
	{
		int session;
		using (var self = Process.GetCurrentProcess()) {
			session = self.SessionId;
		}
		var found = false;
		foreach (var p in Procs.ByImage("steam.exe")) {
			using (p) {
				try {
					found |= p.SessionId == session;
				} catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) {
				}
			}
		}
		return found;
	}

	public void EnsureSteam(CancellationToken a_ct) => EnsureSteam(Mo2.GameDir, a_ct);

	public void EnsureSteam(string a_gameDir, CancellationToken a_ct)
	{
		if (!IsSteamGame(a_gameDir)) {
			return;
		}
		bool Up() => SteamRunningProbe?.Invoke() ?? SteamInMySession();
		if (Up()) {
			return;
		}
		var exe = (SteamExeProbe ?? SteamExe)();
		if (exe == null || (SteamExeProbe == null && !File.Exists(exe))) {
			throw new StepFailedException("Steam is not running and its program could not be found - start Steam, then start the run again");
		}
		_log.Detail("Steam is not running - starting it (Mod Organizer waits for it before the game starts)");
		Launch($"{Quote(exe)} -silent", Path.GetDirectoryName(exe)!);
		var sw = Stopwatch.StartNew();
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
	// hooked into its virtual folder is that tool: a copy the player opens in the same minute is never taken for it, nor ended
	public int? RunInside(string a_program, string a_args, string a_image, CancellationToken a_ct)
	{
		Start(a_ct);
		var old = Procs.Pids(a_image).ToHashSet();
		if (Mo2.Vortex != null) {
			using var direct = StartDirect(a_program, a_image, a_args, true, old, TimeSpan.FromMinutes(1), a_ct);
			return direct?.Id;
		}
		var shell = Path.GetFileName(a_program);
		var shells = Procs.Pids(shell).ToHashSet();
		var cmd = $"{Quote(Mo2.Exe)}{Instance} -p {Quote(ProfileName)} run {Quote(a_program)} -a {Quote(a_args)}";
		var pid = LaunchTool(cmd, () => {
			HoldShell(shell, a_args, shells);
			return FreshPid(a_image, old, IsMo2s);
		}, TimeSpan.FromMinutes(1), a_ct);
		if (pid is { } p) {
			Ours(p);
		}
		return pid;
	}
}
