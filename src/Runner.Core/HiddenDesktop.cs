using System.Diagnostics;
using System.Runtime.InteropServices;

namespace ToolRunner;

// A tool that needs no load order and no clicks (ACMOS with -autorun) runs on a Windows desktop of its own that nobody sees:
// its window never shows on the player's screen and can never take the focus. Proven (ACMOS: 8 s, "All Done!").
public sealed partial class HiddenDesktop : IDisposable
{
	const uint GENERIC_ALL = 0x10000000, CREATE_NO_WINDOW = 0x08000000, CREATE_BREAKAWAY_FROM_JOB = 0x01000000;

	[LibraryImport("user32.dll", EntryPoint = "CreateDesktopW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
	private static partial nint CreateDesktop(string a_name, nint a_device, nint a_mode, uint a_flags, uint a_access, nint a_sa);

	[LibraryImport("user32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static partial bool CloseDesktop(nint a_desk);

	[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
	struct STARTUPINFO
	{
		public int cb;
		public string? lpReserved, lpDesktop, lpTitle;
		public int dwX, dwY, dwXSize, dwYSize, dwXCountChars, dwYCountChars, dwFillAttribute, dwFlags;
		public short wShowWindow, cbReserved2;
		public nint lpReserved2, hStdInput, hStdOutput, hStdError;
	}

	[StructLayout(LayoutKind.Sequential)]
	struct PROCESS_INFORMATION
	{
		public nint hProcess, hThread;
		public int dwProcessId, dwThreadId;
	}

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	static extern bool CreateProcessW(string? a_app, char[] a_cmd, nint a_pa, nint a_ta, bool a_inherit, uint a_flags, nint a_env,
		string a_cwd, ref STARTUPINFO a_si, out PROCESS_INFORMATION a_pi);

	[DllImport("kernel32.dll")]
	static extern bool CloseHandle(nint a_h);

	readonly nint _desk;
	public string Name { get; }

	public HiddenDesktop(string a_name = "Tool Runner")
	{
		Name = a_name.Replace(' ', '-');
		_desk = CreateDesktop(Name, 0, 0, 0, GENERIC_ALL, 0);
		if (_desk == 0) {
			throw new InvalidOperationException("Windows would not make a hidden desktop (error " + Marshal.GetLastWin32Error() + ")");
		}
	}

	public Process Start(string a_commandLine, string a_cwd)
	{
		var si = new STARTUPINFO { cb = Marshal.SizeOf<STARTUPINFO>(), lpDesktop = Name };
		// CreateProcessW may write into the command line: a writable, zero-ended buffer. CREATE_NO_WINDOW: a console program gets
		// no console - Windows Terminal would open one on the player's screen whatever desktop the program is on
		if (!CreateProcessW(null, (a_commandLine + "\0").ToCharArray(), 0, 0, false, CREATE_NO_WINDOW, 0, a_cwd, ref si, out var pi)) {
			throw new StepFailedException($"could not start {a_commandLine} (error {Marshal.GetLastWin32Error()})");
		}
		CloseHandle(pi.hThread);
		var root = pi.dwProcessId;
		Process p;
		try {
			// taken while Windows' own handle still holds the process (a PID could be reused once both are closed), with a handle
			// of its own held at once - so its exit code can still be read after it ended
			p = Process.GetProcessById(root);
			_ = p.SafeHandle;
		} catch (ArgumentException) {
			throw new StepFailedException($"{a_commandLine} ended as soon as it started");
		} finally {
			CloseHandle(pi.hProcess);
		}
		Watch(root);
		return p;
	}

	// A program started as this one's own, on the desktop and with the user folder this one has (Windows' management service, which
	// Mod Organizer is started through, gives a program neither). Out of the job this program sits in, where that job lets a program
	// out, so it outlives it. Its window shows without taking the front. Returns its number
	public static int StartBeside(string a_commandLine, string a_cwd)
	{
		var si = new STARTUPINFO { cb = Marshal.SizeOf<STARTUPINFO>(), dwFlags = 1, wShowWindow = 4 };
		if (!CreateProcessW(null, (a_commandLine + "\0").ToCharArray(), 0, 0, false, CREATE_NO_WINDOW | CREATE_BREAKAWAY_FROM_JOB, 0, a_cwd, ref si, out var pi) &&
		    !CreateProcessW(null, (a_commandLine + "\0").ToCharArray(), 0, 0, false, CREATE_NO_WINDOW, 0, a_cwd, ref si, out pi)) {
			throw new InvalidOperationException($"Windows could not start {a_commandLine} (error {Marshal.GetLastWin32Error()})");
		}
		CloseHandle(pi.hThread);
		CloseHandle(pi.hProcess);
		return pi.dwProcessId;
	}

	// THE LEAK GUARD: a tool started here must never show on the player's screen (a start that ignores the desktop it was
	// given does). Every half second while the tool runs, its whole process tree is looked for among the visible windows of
	// the normal desktop; one found there ends the tree at once (by PID) and the step fails naming it.
	public string? Leak => _leak;

	// written by a guard's thread, read by the run's
	volatile string? _leak;

	public static Func<IReadOnlyCollection<int>, List<nint>> OnPlayersDesktop { get; set; } = a_pids => Native.TopWindowsOf(a_pids, true);

	// the offline tests only: how a process of a leaked tool is ended
	public static Action<int, DateTime> End { get; set; } = (a_pid, a_at) => Procs.KillTree(a_pid, a_at);

	public static TimeSpan GuardPoll { get; set; } = TimeSpan.FromMilliseconds(500);

	readonly CancellationTokenSource _stop = new();
	readonly List<Thread> _guards = [];

	void Watch(int a_root)
	{
		// the guard's own hold on the stop request and its wait handle, taken before it starts: it never reaches into the source
		// again, which Dispose may be letting go while a guard is still inside a long look
		var stop = _stop.Token;
		var wake = stop.WaitHandle;
		var t = new Thread(() => {
			while (!stop.IsCancellationRequested && Procs.Alive(a_root)) {
				// a look that fails (a process gone mid-read) is tried again next time: an exception here would end the program
				try {
					// every process of the tree held from the moment it is listed: its number is nobody else's until it is let go
					var tree = Procs.HeldTree(a_root);
					try {
						var shown = OnPlayersDesktop(tree.Select(t => t.Pid).ToList());
						if (shown.Count > 0) {
							_leak = "a window of the tool opened on the player's screen (" + string.Join(", ", shown.Select(h => "'" + Native.WindowText(h) + "'")) + ") - the tool was ended";
							// each by its number AND the start time read through its hold, children first
							// (and looked for again as long as it is there: an end that does not take would leave it on the
							// player's screen, with nobody watching it any more)
							foreach (var (pid, at, _) in tree.AsEnumerable().Reverse()) {
								End(pid, at);
							}
						}
					} finally {
						foreach (var (_, _, hold) in tree) {
							hold.Dispose();
						}
					}
				} catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception or ArgumentException) {
				}
				try {
					wake.WaitOne(GuardPoll);
				} catch (ObjectDisposedException) {
					return;
				}
			}
		}) { IsBackground = true, Name = "hidden desktop leak guard" };
		_guards.Add(t);
		t.Start();
	}

	[LibraryImport("user32.dll", SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static partial bool SetThreadDesktop(nint a_desk);

	[LibraryImport("user32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static partial bool EnumDesktopWindows(nint a_desk, Native.EnumWindowsProc a_cb, nint a_param);

	// every top-level window on this desktop (no thread switch needed to list them)
	public List<nint> Windows()
	{
		var outList = new List<nint>();
		EnumDesktopWindows(_desk, (h, _) => {
			outList.Add(h);
			return true;
		}, 0);
		return outList;
	}

	// window lookups (EnumWindows, UI Automation) see only the calling thread's desktop: they run on a thread switched to this one
	public T Run<T>(Func<T> a_body)
	{
		T? result = default;
		Exception? error = null;
		var t = new Thread(() => {
			try {
				if (!SetThreadDesktop(_desk)) {
					throw new InvalidOperationException("Windows would not switch a thread to the hidden desktop (error " + Marshal.GetLastWin32Error() + ")");
				}
				result = a_body();
			} catch (Exception e) {
				error = e;
			}
		});
		// MTA: an STA thread gets COM's hidden window at start, and a thread that owns a window cannot change desktop (error 170)
		t.SetApartmentState(ApartmentState.MTA);
		t.Start();
		t.Join();
		if (error != null) {
			throw new InvalidOperationException("on the hidden desktop: " + error.Message, error);
		}
		return result!;
	}

	// Every guard thread (one per tool started here) is waited for before the stop request and the desktop go (it may be
	// mid-look). A guard still inside a look after that wait (ending a leaked tree takes ten seconds a process) keeps the stop
	// request alive: let go under it, its next wait would throw on a thread of its own and end the whole program mid-run
	public void Dispose()
	{
		_stop.Cancel();
		var ended = true;
		foreach (var g in _guards) {
			ended &= g.Join(TimeSpan.FromSeconds(10));
		}
		if (ended) {
			_stop.Dispose();
		}
		CloseDesktop(_desk);
	}
}
