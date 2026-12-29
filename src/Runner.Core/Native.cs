// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace ToolRunner;

// The Win32 calls the runner needs. None of them brings a window to the front or moves the real mouse: buttons are pressed
// through UI Automation or posted messages, text read with WM_GETTEXT, a list photographed with PrintWindow.
public static partial class Native
{
	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	static extern bool CreateHardLinkW(string a_new, string a_existing, nint a_security);

	// one file under a second name; false when the volume or the file's link count refuses it
	public static bool HardLink(string a_new, string a_existing) => CreateHardLinkW(a_new, a_existing, 0);

	public const uint WM_CLOSE = 0x0010, WM_GETTEXT = 0x000D, WM_GETTEXTLENGTH = 0x000E, WM_KEYDOWN = 0x0100, WM_KEYUP = 0x0101,
		WM_CHAR = 0x0102, BM_CLICK = 0x00F5;
	public const uint LB_SETCURSEL = 0x0186, LB_SETTOPINDEX = 0x0197, LB_GETTOPINDEX = 0x018E, LB_GETCOUNT = 0x018B, LB_GETITEMRECT = 0x0198;
	public const int VK_SPACE = 0x20;

	public delegate bool EnumWindowsProc(nint a_hwnd, nint a_param);

	[LibraryImport("user32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	public static partial bool EnumWindows(EnumWindowsProc a_cb, nint a_param);

	[LibraryImport("user32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	public static partial bool EnumChildWindows(nint a_parent, EnumWindowsProc a_cb, nint a_param);

	[LibraryImport("user32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	public static partial bool IsWindowVisible(nint a_hwnd);

	[LibraryImport("user32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	public static partial bool IsWindow(nint a_hwnd);

	[LibraryImport("user32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static partial bool IsIconic(nint a_hwnd);

	[LibraryImport("user32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static partial bool ShowWindowAsync(nint a_hwnd, int a_how);

	[LibraryImport("user32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static partial bool ShowWindow(nint a_hwnd, int a_how);

	// a window of this program's own back from the taskbar, to what it was before (Windows' SW_RESTORE)
	public static void Restore(nint a_hwnd) => ShowWindow(a_hwnd, 9);

	// A minimized window back at its place, behind whatever the player works in (Windows' SW_SHOWNOACTIVATE). True: it was one.
	// Asked for, never waited for: a window that hangs holds nothing up here. A dialog, or a part of one, brings back the window it
	// belongs to: it is that one the player minimized, and Windows hid the dialog with it
	public static bool Unminimize(nint a_hwnd)
	{
		var was = false;
		for (var (at, hops) = (a_hwnd == 0 ? 0 : GetAncestor(a_hwnd, 2), 0); at != 0 && hops < 8; at = GetWindow(at, 4), ++hops) {
			was |= IsIconic(at) && ShowWindowAsync(at, 4);
		}
		return was;
	}

	[LibraryImport("user32.dll")]
	private static partial nint GetWindowDpiAwarenessContext(nint a_hwnd);

	[LibraryImport("user32.dll")]
	private static partial nint SetThreadDpiAwarenessContext(nint a_context);

	// A window measured and drawn in its own points for as long as this is held. A tool that does not know the scale of the screen
	// it is on (two screens of different scales) is stretched by Windows: asked from this program, which does know it, the
	// window's size and picture are in the screen's points, and what the tool itself answers (where a row of its list is) in
	// its own. Held on the thread that made it, and let go there
	public readonly ref struct OwnPoints : IDisposable
	{
		readonly nint _was;

		public OwnPoints(nint a_hwnd) => _was = GetWindowDpiAwarenessContext(a_hwnd) is not 0 and var its ? SetThreadDpiAwarenessContext(its) : 0;

		public void Dispose()
		{
			if (_was != 0) {
				_ = SetThreadDpiAwarenessContext(_was);
			}
		}
	}

	[LibraryImport("user32.dll")]
	private static partial nint GetWindow(nint a_hwnd, uint a_cmd);

	// a window another window owns (GW_OWNER): a dialog or box of any toolkit - Delphi, WPF, WinForms - never a tool's main window
	public static bool IsOwned(nint a_hwnd) => GetWindow(a_hwnd, 4) != 0;

	[LibraryImport("user32.dll", EntryPoint = "MB_GetString")]
	private static partial nint MessageBoxWord(uint a_button);

	// Windows' own numbers for the words its message boxes put on their buttons
	public const uint OkButton = 0, CancelButton = 1, CloseButton = 7, ContinueButton = 10;

	static readonly System.Collections.Concurrent.ConcurrentDictionary<uint, string> ButtonWords = new();

	// what one of Windows' own message-box buttons reads in this Windows' language, its "&" taken out ("" when Windows does not say)
	public static string ButtonWord(uint a_button) => ButtonWords.GetOrAdd(a_button, static b => {
		try {
			var p = MessageBoxWord(b);
			return p == 0 ? "" : (Marshal.PtrToStringUni(p) ?? "").Replace("&", "", StringComparison.Ordinal).Trim();
		} catch (EntryPointNotFoundException) {
			return "";
		}
	});

	// what Windows' own OK, Close and Continue buttons read here: a notice's one button that only acknowledges
	public static IReadOnlyCollection<string> AcknowledgeWords() => [.. new[] { OkButton, CloseButton, ContinueButton }.Select(ButtonWord).Where(w => w != "")];

	[LibraryImport("user32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	public static partial bool IsWindowEnabled(nint a_hwnd);

	[LibraryImport("user32.dll", EntryPoint = "SendMessageTimeoutW")]
	private static partial nint SendMessageTimeout(nint a_hwnd, uint a_msg, nint a_w, nint a_l, uint a_flags, uint a_ms, out nint a_result);

	[DllImport("user32.dll", EntryPoint = "SendMessageTimeoutW", CharSet = CharSet.Unicode)]
	static extern nint SendMessageTimeoutBuf(nint a_hwnd, uint a_msg, nint a_w, [Out] char[] a_buf, uint a_flags, uint a_ms, out nint a_result);

	[DllImport("user32.dll", EntryPoint = "SendMessageTimeoutW")]
	static extern nint SendMessageTimeoutRect(nint a_hwnd, uint a_msg, nint a_w, ref RECT a_rect, uint a_flags, uint a_ms, out nint a_result);

	const uint WM_NULL = 0x0000, SMTO_BLOCK = 0x0001, SMTO_ABORTIFHUNG = 0x0002;

	// the window's thread answers a message within a_ms (a window busy loading or hung does not)
	public static bool Responds(nint a_hwnd, uint a_ms = 1000) => SendMessageTimeout(a_hwnd, WM_NULL, 0, 0, SMTO_ABORTIFHUNG, a_ms, out _) != 0;

	// how long another program's window is given to answer one message (the offline tests shorten it)
	public static uint SendLimitMs { get; set; } = 5000;

	// A message to another program's window, with a time limit: a tool whose window thread hangs (or is busy for minutes, as
	// the xEdit-based tools are) never holds the step that asks. The step's own deadline and idle rule are looked at by the
	// very loop that sends these, so a plain send to a hung window stopped the clock that should have ended the step. False =
	// no answer in time, or the window is gone
	public static bool TrySend(nint a_hwnd, uint a_msg, nint a_w, nint a_l, out nint a_result) =>
		SendMessageTimeout(a_hwnd, a_msg, a_w, a_l, SMTO_ABORTIFHUNG | SMTO_BLOCK, SendLimitMs, out a_result) != 0;

	// the same for a message that fills a rectangle (a list row's place)
	public static bool TrySend(nint a_hwnd, uint a_msg, nint a_w, ref RECT a_rect) =>
		SendMessageTimeoutRect(a_hwnd, a_msg, a_w, ref a_rect, SMTO_ABORTIFHUNG | SMTO_BLOCK, SendLimitMs, out _) != 0;

	[LibraryImport("user32.dll")]
	public static partial uint GetWindowThreadProcessId(nint a_hwnd, out uint a_pid);

	[LibraryImport("user32.dll")]
	public static partial nint GetForegroundWindow();

	[StructLayout(LayoutKind.Sequential)]
	struct LastInput
	{
		public uint Size;
		public uint Time;
	}

	[LibraryImport("user32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static partial bool GetLastInputInfo(ref LastInput a_info);

	// how long since the player last touched the keyboard or mouse (any program) - TimeSpan.MaxValue when Windows cannot say
	public static TimeSpan SinceLastInput()
	{
		if (Wine.Here) {
			WatchInput();
			return TimeSpan.FromMilliseconds(Environment.TickCount64 - Volatile.Read(ref s_touchedAt));
		}
		var li = new LastInput { Size = (uint)Marshal.SizeOf<LastInput>() };
		return GetLastInputInfo(ref li) ? TimeSpan.FromMilliseconds(unchecked((uint)Environment.TickCount - li.Time)) : TimeSpan.MaxValue;
	}

	// This program's own presses of buttons, each with the player's last touch before it (Windows' tick clock)
	static readonly Queue<(long From, long To, long Before)> s_presses = new();

	// A box that closes under the mouse counts for Windows as the mouse having moved, within a few thousandths of a second
	// (measured: 5 to 20). So this program's own press of one of Mod Organizer's boxes would look like the player at work there,
	// and be waited out
	public static void Pressing(Action a_press)
	{
		var (from, before) = (Environment.TickCount64, PlayersInput());
		try {
			a_press();
		} finally {
			lock (s_presses) {
				s_presses.Enqueue((from, Environment.TickCount64, before));
				while (s_presses.Count > 32) {
					s_presses.Dequeue();
				}
			}
		}
	}

	static long PlayersInput()
	{
		var since = SinceLastInput();
		lock (s_presses) {
			return since == TimeSpan.MaxValue ? long.MinValue : TouchedAt(Environment.TickCount64 - (long)since.TotalMilliseconds, s_presses);
		}
	}

	// when the player last touched anything: Windows' own word for it, unless that falls into one of this program's presses or a
	// moment after (both clocks tick in steps of sixteen thousandths) - then what it was before that press
	public static long TouchedAt(long a_last, IEnumerable<(long From, long To, long Before)> a_presses) =>
		a_presses.Where(p => a_last >= p.From - 32 && a_last <= p.To + 250).Select(p => (long?)p.Before).FirstOrDefault() ?? a_last;

	// how long since the player last touched the keyboard or mouse, this program's own presses left out
	public static TimeSpan SincePlayersInput() => PlayersInput() is var at && at == long.MinValue ? TimeSpan.MaxValue : TimeSpan.FromMilliseconds(Math.Max(0, Environment.TickCount64 - at));

	[LibraryImport("user32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static partial bool GetCursorPos(out POINT a_at);

	[LibraryImport("user32.dll")]
	private static partial short GetAsyncKeyState(int a_key);

	static long s_touchedAt = Environment.TickCount64;
	static int s_watched;

	// The same question under Wine, which answers it wrongly: a window that comes or goes under a mouse lying still counts there as
	// the mouse having moved. Each tool that closes over Mod Organizer's window would look like the player at work in it. So once a
	// second it is looked whether the mouse stands elsewhere, or any key or mouse button went down since. Told to begin when Mod
	// Organizer is started: the first answer has a past then
	public static void WatchInput()
	{
		if (!Wine.Here || Interlocked.Exchange(ref s_watched, 1) == 1) {
			return;
		}
		static bool Pressed()
		{
			var any = false;
			for (var key = 1; key < 255; ++key) {
				// (each asked: the asking is what takes the mark of a press away)
				any |= GetAsyncKeyState(key) != 0;
			}
			return any;
		}
		_ = Pressed();
		GetCursorPos(out var was);
		new Thread(() => {
			while (true) {
				Thread.Sleep(1000);
				var pressed = Pressed();
				if (pressed || GetCursorPos(out var at) && (at.X != was.X || at.Y != was.Y)) {
					Volatile.Write(ref s_touchedAt, Environment.TickCount64);
					GetCursorPos(out was);
				}
			}
		}) { IsBackground = true, Name = "the player's mouse and keys under Wine" }.Start();
	}

	// Waits as short as they are asked for, while this is held. Windows' own clock ticks sixty-four times a second: a wait of ten
	// thousandths takes sixteen, one of thirty nearly fifty, and a program over in less is never seen
	public sealed class FineClock : IDisposable
	{
		readonly bool _on = TimeBeginPeriod(1) == 0;
		bool _over;

		public void Dispose()
		{
			if (_on && !_over) {
				_over = true;
				_ = TimeEndPeriod(1);
			}
		}
	}

	[DllImport("winmm.dll", EntryPoint = "timeBeginPeriod")]
	static extern uint TimeBeginPeriod(uint a_ms);

	[DllImport("winmm.dll", EntryPoint = "timeEndPeriod")]
	static extern uint TimeEndPeriod(uint a_ms);

	[LibraryImport("kernel32.dll", EntryPoint = "GetModuleHandleW", StringMarshalling = StringMarshalling.Utf16)]
	private static partial nint GetModuleHandle(string a_name);

	// this program has that library in it
	public static bool HasLoaded(string a_library) => GetModuleHandle(a_library) != 0;

	[LibraryImport("user32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static partial bool SetForegroundWindow(nint a_window);

	// The window of a tool the player just asked for, brought in front of this program's, once: it comes up by way of Mod
	// Organizer, and so behind the window its button was pressed in. Only while nothing but this program or Mod Organizer is in
	// front - a player who has turned to something else is left there. True: done, or not to be done; false: its window is not
	// there yet
	public static bool ShowAsked(IReadOnlyCollection<int> a_tool)
	{
		var front = ForegroundPid();
		if (!MayShow(front, Environment.ProcessId, a_tool, Procs.ByImage("ModOrganizer.exe").Select(p => { using (p) { return p.Id; } }).ToList())) {
			return true;
		}
		if (TopWindowsOf(a_tool).FirstOrDefault(h => WindowText(h) != "") is not (var window and not 0)) {
			return false;
		}
		_ = SetForegroundWindow(window);
		return true;
	}

	// (nothing in front, as between two windows, counts as ours)
	public static bool MayShow(int a_front, int a_self, IReadOnlyCollection<int> a_tool, IReadOnlyCollection<int> a_mo2) =>
		!a_tool.Contains(a_front) && (a_front == 0 || a_front == a_self || a_mo2.Contains(a_front));

	// the process that owns the window in front (0 when none)
	public static int ForegroundPid() => GetWindowThreadProcessId(GetForegroundWindow(), out var pid) == 0 ? 0 : (int)pid;

	[DllImport("user32.dll", EntryPoint = "GetWindowTextW", CharSet = CharSet.Unicode)]
	static extern int GetWindowTextW(nint a_hwnd, [Out] char[] a_text, int a_max);

	[DllImport("user32.dll", EntryPoint = "GetClassNameW", CharSet = CharSet.Unicode)]
	static extern int GetClassNameW(nint a_hwnd, [Out] char[] a_text, int a_max);

	[DllImport("user32.dll", CharSet = CharSet.Unicode)]
	static extern uint RealGetWindowClassW(nint a_hwnd, [Out] char[] a_text, uint a_max);

	[LibraryImport("user32.dll", EntryPoint = "PostMessageW")]
	[return: MarshalAs(UnmanagedType.Bool)]
	public static partial bool PostMessage(nint a_hwnd, uint a_msg, nint a_w, nint a_l);

	const uint WM_MOUSEMOVE = 0x0200, WM_LBUTTONDOWN = 0x0201, WM_LBUTTONUP = 0x0202;
	const int MK_LBUTTON = 1;

	[StructLayout(LayoutKind.Sequential)]
	struct POINT
	{
		public int X, Y;
	}

	[LibraryImport("user32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static partial bool ScreenToClient(nint a_hwnd, ref POINT a_at);

	const string WpfClass = "HwndWrapper[";

	[LibraryImport("user32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static partial bool SetCursorPos(int a_x, int a_y);

	[LibraryImport("user32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static partial bool AttachThreadInput(uint a_ours, uint a_theirs, [MarshalAs(UnmanagedType.Bool)] bool a_on);

	[LibraryImport("kernel32.dll")]
	private static partial uint GetCurrentThreadId();

	[LibraryImport("user32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static partial bool GetKeyboardState([Out] byte[] a_keys);

	[LibraryImport("user32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static partial bool SetKeyboardState(byte[] a_keys);

	// A WPF window (Synthesis) does not go by the messages alone: it looks itself where the mouse stands and whether its button is
	// down, and a click that was only posted does nothing. Both are made so for the few thousandths of a second the messages take -
	// the button down for that window alone - and put back. (Tried under Wine 9: without either of the two it is no click.) The
	// window neither has to be in front nor comes there
	static bool ClickWpf(nint a_hwnd, int a_x, int a_y, nint a_where)
	{
		const int VK_LBUTTON = 1;
		const byte Down = 0x80;
		var (ours, theirs) = (GetCurrentThreadId(), GetWindowThreadProcessId(a_hwnd, out _));
		if (theirs == 0 || !AttachThreadInput(ours, theirs, true)) {
			return false;
		}
		bool Tell(uint a_msg, nint a_w) => SendMessageTimeout(a_hwnd, a_msg, a_w, a_where, SMTO_ABORTIFHUNG, 2000, out _) != 0;
		var stood = GetCursorPos(out var was);
		var keys = new byte[256];
		try {
			_ = SetCursorPos(a_x, a_y);
			_ = GetKeyboardState(keys);
			_ = Tell(WM_MOUSEMOVE, 0);
			keys[VK_LBUTTON] |= Down;
			var down = SetKeyboardState(keys) && Tell(WM_LBUTTONDOWN, MK_LBUTTON);
			keys[VK_LBUTTON] = 0;
			_ = SetKeyboardState(keys);
			// (what the button starts may take longer than the answer is waited for: pressed all the same)
			_ = Tell(WM_LBUTTONUP, 0);
			return down;
		} finally {
			if (stood) {
				_ = SetCursorPos(was.X, was.Y);
			}
			_ = AttachThreadInput(ours, theirs, false);
		}
	}

	// What a click at this place of the screen tells the window, posted to it: the mouse itself stays where it is. False: the
	// window is gone
	public static bool PostClick(nint a_hwnd, int a_x, int a_y)
	{
		var at = new POINT { X = a_x, Y = a_y };
		if (!ScreenToClient(a_hwnd, ref at)) {
			return false;
		}
		var where = (nint)((at.Y << 16) | (at.X & 0xFFFF));
		if (ClassName(a_hwnd).StartsWith(WpfClass, StringComparison.Ordinal)) {
			return ClickWpf(a_hwnd, a_x, a_y, where);
		}
		return PostMessage(a_hwnd, WM_MOUSEMOVE, 0, where) && PostMessage(a_hwnd, WM_LBUTTONDOWN, MK_LBUTTON, where) && PostMessage(a_hwnd, WM_LBUTTONUP, 0, where);
	}

	[StructLayout(LayoutKind.Sequential)]
	public struct RECT
	{
		public int Left, Top, Right, Bottom;
		public readonly int Width => Right - Left;
		public readonly int Height => Bottom - Top;
	}

	[LibraryImport("user32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	public static partial bool GetClientRect(nint a_hwnd, out RECT a_rect);

	[LibraryImport("user32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	public static partial bool PrintWindow(nint a_hwnd, nint a_hdc, uint a_flags);

	[LibraryImport("kernel32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static partial bool QueryUnbiasedInterruptTime(out ulong a_ticks);

	// how long the PC has been awake since it started, in 100-nanosecond ticks: time asleep or hibernating is not in it
	public static ulong AwakeTicks() => QueryUnbiasedInterruptTime(out var t) ? t : (ulong)Environment.TickCount64 * TimeSpan.TicksPerMillisecond;

	[LibraryImport("kernel32.dll")]
	public static partial uint SetThreadExecutionState(uint a_flags);

	public const uint ES_CONTINUOUS = 0x80000000, ES_SYSTEM_REQUIRED = 0x00000001;

	[LibraryImport("user32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	public static partial bool FlashWindowEx(ref FLASHWINFO a_info);

	[StructLayout(LayoutKind.Sequential)]
	public struct FLASHWINFO
	{
		public uint Size;
		public nint Hwnd;
		public uint Flags;
		public uint Count;
		public uint Timeout;
	}

	public static string WindowText(nint a_hwnd)
	{
		var buf = new char[512];
		var n = GetWindowTextW(a_hwnd, buf, buf.Length);
		return new string(buf, 0, Math.Max(n, 0));
	}

	public static string ClassName(nint a_hwnd)
	{
		var buf = new char[256];
		var n = GetClassNameW(a_hwnd, buf, buf.Length);
		return new string(buf, 0, Math.Max(n, 0));
	}

	// the control of Windows' own that a program's control is made of: WinForms' buttons are a "Button" (Delphi's TButton is not known as one)
	public static string RealClassName(nint a_hwnd)
	{
		var buf = new char[256];
		var n = RealGetWindowClassW(a_hwnd, buf, (uint)buf.Length);
		return new string(buf, 0, (int)n);
	}

	// how long an edit / memo's text is (-1: no answer in time, or the window is gone)
	public static int TextLength(nint a_hwnd) => TrySend(a_hwnd, WM_GETTEXTLENGTH, 0, 0, out var length) ? (int)length : -1;

	// The end of an edit / memo's text - at most a_most letters of it - and how long the whole is. (0, ""): no text, or no
	// answer in time; the caller's loop goes on to its own clock. The FULL text is asked for (UI Automation cuts a VCL memo at
	// 2048 characters, and an edit control gives no part of its text without changing what is selected in it), into a_buf,
	// which the caller keeps from look to look: a log box of megabytes was made anew as an array, and again as a text, at
	// every look. Unpacked when a tool answers with its ANSI bytes packed two to a character (xLODGen 4.1.5o)
	public static (int Length, string Tail) ControlTail(nint a_hwnd, int a_most, ref char[] a_buf)
	{
		var n = TextLength(a_hwnd);
		if (n <= 0) {
			return (0, "");
		}
		if (a_buf.Length < n + 1) {
			a_buf = new char[Math.Max(n + 1, a_buf.Length * 2)];
		} else {
			Array.Clear(a_buf, 0, n + 1);
		}
		return SendMessageTimeoutBuf(a_hwnd, WM_GETTEXT, n + 1, a_buf, SMTO_ABORTIFHUNG | SMTO_BLOCK, SendLimitMs, out var got) != 0
			? (n, TailOf(a_buf.AsSpan(0, Math.Clamp((int)got, 0, n + 1)), a_most))
			: (0, "");
	}

	// the whole text of an edit control ("": none, or no answer in time)
	public static string FullText(nint a_hwnd)
	{
		var buf = Array.Empty<char>();
		return ControlTail(a_hwnd, int.MaxValue, ref buf).Tail;
	}

	// The last a_most letters of a text as a tool's window answered it. A tool that packs its ANSI bytes two to a character counts BYTES
	// in its answer, so half the buffer stays empty; the text ends at the first empty character, or those empties outvote the packed half
	// and it is never unpacked (xLODGen's "LOD generation done." goes unseen then, and the finished tool is called idle). Whether it is
	// packed is told by the WHOLE of it (its last lines alone can be mostly letters of another alphabet); only the end is made a text
	public static string TailOf(ReadOnlySpan<char> a_text, int a_most)
	{
		var nul = a_text.IndexOf('\0');
		if (nul >= 0) {
			a_text = a_text[..nul];
		}
		if (!Packed(a_text)) {
			return new string(a_text[^Math.Min(a_most, a_text.Length)..]);
		}
		// two letters to a character: the last a_most of them stand in half as many characters
		return Unpack(a_text[^Math.Min(a_most / 2 + 1, a_text.Length)..]);
	}

	static bool Packed(ReadOnlySpan<char> a_s)
	{
		if (a_s.IsEmpty) {
			return false;
		}
		var wide = 0;
		foreach (var c in a_s) {
			if (c > 0x2FFF) {
				++wide;
			}
		}
		if (wide < a_s.Length * 0.6) {
			return false;
		}
		var raw = MemoryMarshal.AsBytes(a_s);
		var printable = 0;
		foreach (var b in raw) {
			if (b is >= 32 and < 127 or 9 or 10 or 13) {
				++printable;
			}
		}
		return printable >= raw.Length * 0.9;
	}

	static string Unpack(ReadOnlySpan<char> a_s) => Encoding.Latin1.GetString(MemoryMarshal.AsBytes(a_s)).Replace("\0", "");

	// Windows 11 puts windows into a program that has had the keyboard: marks of the input language, "visible" though the program shows
	// nothing. One that has put its window away would count as open for good
	static bool IsInputMark(nint a_hwnd) => ClassName(a_hwnd) is "UAC_InputIndicatorOverlayWnd" or "UAC Input Indicator";

	public static List<nint> TopWindowsOf(IReadOnlyCollection<int> a_pids, bool a_visibleOnly = true)
	{
		var outList = new List<nint>();
		EnumWindows((h, _) => {
			if ((!a_visibleOnly || IsWindowVisible(h)) && GetWindowThreadProcessId(h, out var pid) != 0 && a_pids.Contains((int)pid) && !(a_visibleOnly && IsInputMark(h))) {
				outList.Add(h);
			}
			return true;
		}, 0);
		return outList;
	}

	[LibraryImport("user32.dll", EntryPoint = "GetAncestor")]
	private static partial nint GetAncestor(nint a_hwnd, uint a_which);

	// the window a control stands in (0: it is a top window)
	public static nint ParentOf(nint a_hwnd) => GetAncestor(a_hwnd, 1) is var up && up != 0 && GetAncestor(up, 1) != 0 ? up : 0;

	// the visible top windows that this one owns, or that one of those owns
	public static List<nint> OwnedBy(nint a_hwnd)
	{
		if (GetWindowThreadProcessId(a_hwnd, out var pid) == 0) {
			return [];
		}
		bool Its(nint a_h)
		{
			for (var (at, hops) = (GetWindow(a_h, 4), 0); at != 0 && hops < 8; at = GetWindow(at, 4), ++hops) {
				if (at == a_hwnd) {
					return true;
				}
			}
			return false;
		}
		return [.. TopWindowsOf([(int)pid]).Where(h => h != a_hwnd && Its(h))];
	}

	[LibraryImport("user32.dll", EntryPoint = "GetWindowLongW")]
	private static partial int GetWindowLong(nint a_hwnd, int a_which);

	// a button to press, among the things of Windows' button class (tick boxes, choices, the frame of a group)
	public static bool IsPushButton(nint a_hwnd) => (GetWindowLong(a_hwnd, -16) & 0xF) is 0 or 1 or 0xB or 0xC or 0xD or 0xE or 0xF;

	// the rows of a list box, asked of it
	public static List<string> ListRows(nint a_list)
	{
		const uint LB_GETTEXT = 0x0189, LB_GETTEXTLEN = 0x018A;
		var rows = new List<string>();
		if (!TrySend(a_list, LB_GETCOUNT, 0, 0, out var count)) {
			return rows;
		}
		for (nint i = 0; i < count; ++i) {
			if (!TrySend(a_list, LB_GETTEXTLEN, i, 0, out var length) || length < 0) {
				return rows;
			}
			var text = new char[length + 2];
			if (SendMessageTimeoutBuf(a_list, LB_GETTEXT, i, text, SMTO_ABORTIFHUNG | SMTO_BLOCK, SendLimitMs, out var got) == 0 || got < 0) {
				return rows;
			}
			rows.Add(new string(text, 0, (int)Math.Min(got, length)));
		}
		return rows;
	}

	public static List<nint> ChildWindows(nint a_parent)
	{
		var outList = new List<nint>();
		EnumChildWindows(a_parent, (h, _) => {
			outList.Add(h);
			return true;
		}, 0);
		return outList;
	}

	// keep the PC from sleeping while a run goes (the screen may still turn off and lock - nothing here needs it on)
	// (null: done; else why it could not be, on Linux)
	public static string? KeepAwake(bool a_on)
	{
		_ = SetThreadExecutionState(a_on ? ES_CONTINUOUS | ES_SYSTEM_REQUIRED : ES_CONTINUOUS);
		return Wine.Here ? Wine.KeepAwake(a_on) : null;
	}

	public static void Flash(nint a_hwnd, bool a_on)
	{
		var fi = new FLASHWINFO { Size = (uint)Marshal.SizeOf<FLASHWINFO>(), Hwnd = a_hwnd, Flags = a_on ? 3u | 0x0Cu : 0u, Count = 0, Timeout = 0 };
		FlashWindowEx(ref fi);
	}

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

	// A program started with what .NET's own start cannot say: the desktop it goes to (null: this one), how its window shows (null: as it
	// likes). Hold: the process, until the caller lets go. Null: Windows refused it (Marshal.GetLastWin32Error)
	public static (int Pid, SafeProcessHandle Hold)? Start(string a_commandLine, string a_cwd, uint a_flags, string? a_desktop = null, int? a_show = null)
	{
		const int UseShowWindow = 1;
		var si = new STARTUPINFO { cb = Marshal.SizeOf<STARTUPINFO>(), lpDesktop = a_desktop, dwFlags = a_show == null ? 0 : UseShowWindow, wShowWindow = (short)(a_show ?? 0) };
		// (CreateProcessW may write into the command line: a writable, zero-ended buffer)
		if (!CreateProcessW(null, (a_commandLine + "\0").ToCharArray(), 0, 0, false, a_flags, 0, a_cwd, ref si, out var pi)) {
			return null;
		}
		CloseHandle(pi.hThread);
		return (pi.dwProcessId, new SafeProcessHandle(pi.hProcess, true));
	}
}

// process helpers: find by image name, CPU of a whole tree, kill a tree by PID (never by name or window title)
public static partial class Procs
{
	// Every look by image name is one walk of Windows' own process list (the toolhelp snapshot), the names compared in place.
	// Process.GetProcessesByName builds an object for every process and thread of the PC on each call - the window asks every poll
	// and a step every two seconds, and that would be most of what an idle window costs.

	// an image's name without its ".exe" - what the name a caller gives is compared with
	static ReadOnlySpan<char> Bare(ReadOnlySpan<char> a_image) =>
		a_image.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? a_image[..^4] : a_image;

	public static bool SameImage(string a_listed, string a_image) => Is(a_listed, Path.GetFileNameWithoutExtension(a_image));

	static bool Is(ReadOnlySpan<char> a_listed, ReadOnlySpan<char> a_want) => Bare(a_listed).Equals(a_want, StringComparison.OrdinalIgnoreCase);

	// the ids of the processes of an image
	public static List<int> Pids(string a_image) => [.. Of(a_image).Select(p => p.Pid)];

	// the same, each with its parent's number
	public static List<(int Pid, int Parent)> Of(string a_image)
	{
		var want = Path.GetFileNameWithoutExtension(a_image);
		var outList = new List<(int, int)>();
		Walk((pid, parent, image) => {
			if (Is(image, want)) {
				outList.Add((pid, parent));
			}
			return true;
		});
		return outList;
	}

	// the same, and every process that one of a_parents started, whatever its name - from one look. a_all: takes in the number of every
	// process there is
	public static List<(int Pid, int Parent, string Image)> OfOrUnder(string a_image, IReadOnlySet<int> a_parents, HashSet<int> a_all)
	{
		var want = Path.GetFileNameWithoutExtension(a_image);
		var outList = new List<(int, int, string)>();
		Walk((pid, parent, image) => {
			a_all.Add(pid);
			if (Is(image, want) || a_parents.Contains(parent)) {
				outList.Add((pid, parent, image.ToString()));
			}
			return true;
		});
		return outList;
	}

	public static bool Running(string a_image) => Of(a_image).Count > 0;

	// which of several images run, from ONE look (the window's poll asks for Mod Organizer and the game together)
	public static bool[] Running(IReadOnlyList<string> a_images)
	{
		var want = a_images.Select(Path.GetFileNameWithoutExtension).ToArray();
		var found = new bool[want.Length];
		Walk((_, _, image) => {
			for (var i = 0; i < want.Length; ++i) {
				found[i] |= Is(image, want[i]);
			}
			return true;
		});
		return found;
	}

	// the caller owns (and disposes) every Process returned; one that ended since the look is left out
	public static List<Process> ByImage(string a_image)
	{
		var outList = new List<Process>();
		foreach (var pid in Pids(a_image)) {
			try {
				outList.Add(Process.GetProcessById(pid));
			} catch (ArgumentException) {
			}
		}
		return outList;
	}

	// where a program is (null: Windows does not say, or not yet)
	public static string? ExePath(Process a_p)
	{
		try {
			return OfTheProgram(a_p.MainModule?.FileName);
		} catch (Exception e) when (e is Win32Exception or InvalidOperationException) {
			return null;
		}
	}

	// has this very process ended? (one Windows no longer lets us ask about is gone)
	public static bool Ended(Process a_p)
	{
		try {
			return a_p.HasExited;
		} catch (Exception e) when (e is Win32Exception or InvalidOperationException) {
			return true;
		}
	}

	// In a program's very first moment Windows names its own ntdll.dll, the first thing it loads, in the program's place (measured: 36 looks over
	// 500 starts). That is no answer yet: taken for one, a Mod Organizer that just starts was another one's, and the lists were written under it
	public static string? OfTheProgram(string? a_first) =>
		a_first != null && Path.GetFileName(a_first).Equals("ntdll.dll", StringComparison.OrdinalIgnoreCase) ? null : a_first;

	// child processes through a snapshot of every process's parent (CIM is slow; the toolhelp snapshot is not). A child counts
	// only when it started after its parent: Windows keeps a dead parent's PID in its children, and a new process can reuse it
	public static List<int> Tree(int a_root) => Under(a_root, Snapshot(), Began);

	// a_parent is not what started a_pid: it began later, and only has the number of the one that did
	public static bool OnlyItsNumber(int a_pid, int a_parent) => Began(a_pid) is { } child && Began(a_parent) is { } parent && child < parent;

	// what started a_pid, what started that, and so on up. a_parents: every process and the number of the one that started it (Parents)
	public static IEnumerable<int> Above(int a_pid, IReadOnlyDictionary<int, int> a_parents)
	{
		for (int at = a_pid, hops = 0; hops < 16 && a_parents.TryGetValue(at, out var up) && up != 0 && up != at && !OnlyItsNumber(at, up); at = up, ++hops) {
			yield return up;
		}
	}

	public static Dictionary<int, int> Parents() => Snapshot().ToDictionary(p => p.Pid, p => p.Parent);

	// a_parents: every process and the number of the one that started it. a_began: when one started, told of one that has ended
	// too: with no answer for a tool that has just closed, every old process whose own parent, gone long since, had the same number
	// would be the tool's child.
	public static List<int> Under(int a_root, IEnumerable<(int Pid, int Parent)> a_parents, Func<int, DateTime?> a_began)
	{
		var parents = a_parents.ToList();
		var outList = new List<int> { a_root };
		var started = new Dictionary<int, DateTime?>();
		DateTime? Start(int a_pid) => started.TryGetValue(a_pid, out var t) ? t : started[a_pid] = a_began(a_pid);
		for (int i = 0; i < outList.Count; ++i) {
			foreach (var (pid, ppid) in parents) {
				if (ppid == outList[i] && pid != a_root && !outList.Contains(pid) &&
				    !(Start(pid) is { } c && Start(ppid) is { } p && c < p)) {
					outList.Add(pid);
				}
			}
		}
		return outList;
	}

	// The same tree, each process held open from the moment it is listed, with the start time read through that hold: while
	// the holds stand no number of it can change hands, so whoever ends them by number and start time ends these very
	// processes. A number another process took between the list and its hold is left out - listed again with the holds in
	// place, it no longer stands under the parent it was listed under. The caller lets every hold go.
	public static List<(int Pid, DateTime Started, IDisposable Hold)> HeldTree(int a_root)
	{
		var before = Parents();
		var held = new Dictionary<int, (DateTime Started, IDisposable Hold)>();
		try {
			foreach (var pid in Tree(a_root)) {
				if (Hold(pid) is { } h) {
					held[pid] = h;
				}
			}
			var after = Parents();
			var kept = new List<(int, DateTime, IDisposable)>();
			// the root ended between its listing and its hold: nothing is kept, and no child's hold is left open
			if (!held.TryGetValue(a_root, out var root)) {
				foreach (var (_, hold) in held.Values) {
					hold.Dispose();
				}
				return kept;
			}
			kept.Add((a_root, root.Started, root.Hold));
			var keptPids = new HashSet<int> { a_root };
			// parents before children: a child stays only under a parent that stayed, listed under it both times, started after it
			for (var grew = true; grew;) {
				grew = false;
				foreach (var (pid, (started, hold)) in held) {
					if (keptPids.Contains(pid) || !before.TryGetValue(pid, out var parent) || !after.TryGetValue(pid, out var parentNow) ||
					    parent != parentNow || !keptPids.Contains(parent) || started < held[parent].Started) {
						continue;
					}
					kept.Add((pid, started, hold));
					keptPids.Add(pid);
					grew = true;
				}
			}
			foreach (var (_, (_, hold)) in held.Where(h => !keptPids.Contains(h.Key))) {
				hold.Dispose();
			}
			return kept;
		} catch {
			foreach (var (_, hold) in held.Values) {
				hold.Dispose();
			}
			throw;
		}
	}

	// a time as Windows keeps it; null for a number that is none (a process on its way out can carry one, and the run in hand must
	// not end on it)
	public static DateTime? Stamp(long a_time) => a_time > 0 && a_time <= DateTime.MaxValue.ToFileTimeUtc() ? DateTime.FromFileTimeUtc(a_time) : null;

	// a process held open with its start time read through the hold (null: gone, ended, or closed to this user)
	static (DateTime Started, SafeProcessHandle Hold)? Hold(int a_pid)
	{
		var h = Living(a_pid);
		if (h != null && BeganOf(h) is { } at) {
			return (at, h);
		}
		h?.Dispose();
		return null;
	}

	// a process that runs, opened to be asked (null: gone, ended, or closed to this user)
	static SafeProcessHandle? Living(int a_pid)
	{
		var h = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION | SYNCHRONIZE, false, (uint)a_pid);
		// (a process that ended stays openable while anyone holds a handle to it: its handle is signalled)
		if (!h.IsInvalid && WaitForSingleObject(h, 0) != 0) {
			return h;
		}
		h.Dispose();
		return null;
	}

	// what .NET says of a process that has ended meanwhile, or may not be touched. (Of several, the first is ended and one under it would not go)
	static bool Went(Exception a_e) => a_e is ArgumentException or InvalidOperationException or Win32Exception or AggregateException;

	public static TimeSpan Cpu(int a_pid) => CpuOrNull(a_pid) ?? TimeSpan.Zero;

	// the same, with "not readable" told apart from "none used" (null: the process is gone or may not be read)
	public static TimeSpan? CpuOrNull(int a_pid)
	{
		if (Wine.Here) {
			return Wine.CpuOf(a_pid);
		}
		try {
			using var p = Process.GetProcessById(a_pid);
			return p.TotalProcessorTime;
		} catch (Exception e) when (Went(e)) {
			return null;
		}
	}

	// what a program has used so far: processor time, and the bytes it has read and written
	public readonly record struct Used(TimeSpan Cpu, long Bytes);

	[StructLayout(LayoutKind.Sequential)]
	struct IoCounters
	{
		public ulong Reads, Writes, Others, ReadBytes, WrittenBytes, OtherBytes;
	}

	[DllImport("kernel32.dll")]
	static extern bool GetProcessIoCounters(SafeProcessHandle a_process, out IoCounters a_io);

	// (0: gone, or closed to this user)
	static long Bytes(int a_pid)
	{
		if (Wine.Here) {
			return Wine.BytesOf(Image(a_pid));
		}
		using var h = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, (uint)a_pid);
		return !h.IsInvalid && GetProcessIoCounters(h, out var io) ? (long)(io.ReadBytes + io.WrittenBytes) : 0;
	}

	// a program and all it started, each by itself: one that ends never makes the whole fall
	public static Dictionary<int, Used> TreeUsed(int a_root) => Tree(a_root).ToDictionary(p => p, p => new Used(Cpu(p), Bytes(p)));

	static readonly TimeSpan WorkCpu = TimeSpan.FromMilliseconds(300);
	const long WorkBytes = 1 << 20;

	// Whether they worked between two readings some seconds apart: by the processor, or by the disk - one that packs or copies large
	// files from a slow disk uses next to no processor (a new one counts whole). a_window: the one whose window is watched, whose
	// processor time is no work: a window drawing itself uses some (0: none)
	public static bool Worked(IReadOnlyDictionary<int, Used> a_before, IReadOnlyDictionary<int, Used> a_now, int a_window = 0)
	{
		var (cpu, bytes) = (TimeSpan.Zero, 0L);
		foreach (var (pid, now) in a_now) {
			var was = a_before.GetValueOrDefault(pid);
			cpu += pid == a_window || now.Cpu < was.Cpu ? TimeSpan.Zero : now.Cpu - was.Cpu;
			bytes += Math.Max(0, now.Bytes - was.Bytes);
		}
		return cpu > WorkCpu || bytes >= WorkBytes;
	}

	// how long what was ended is waited for
	const int GoesWithin = 30000;

	// A process and all it started, gone when this returns. .NET waits for none of them, and one that was ended is there until it has had
	// the processor for it, its files held: on a full PC a child was still there 8.5 seconds later (measured)
	public static void KillWhole(Process a_p)
	{
		var all = Tree(a_p.Id).Select(Living).OfType<SafeProcessHandle>().ToList();
		try {
			EndWhole(a_p);
			var sw = Stopwatch.StartNew();
			foreach (var h in all) {
				_ = WaitForSingleObject(h, (uint)Math.Max(0, GoesWithin - sw.ElapsedMilliseconds));
			}
		} finally {
			all.ForEach(h => h.Dispose());
		}
	}

	// .NET ends the process first and then goes through every process of the PC for its children by when each
	// began; one that is just going can answer with a time that is none, and .NET throws on it half way ("Not a valid Win32
	// FileTime"), with children left running. Gone through again then
	static void EndWhole(Process a_p)
	{
		for (var tries = 1;; ++tries) {
			try {
				a_p.Kill(true);
				return;
			} catch (ArgumentException) when (tries < 5) {
				Thread.Sleep(50);
			} catch (ArgumentException) {
				return;
			}
		}
	}

	// A process this run holds the Process of, ended through that handle with all it started: its number may be another's by
	// now, the handle is not
	public static void End(Process a_p)
	{
		try {
			KillWhole(a_p);
		} catch (Exception e) when (Went(e)) {
		}
	}

	// A program's end code for the player. Windows ends one that crashed with a code of its own ("-1073741819"), which says
	// nothing to anybody; written as Windows' own number it can at least be looked up
	public static string CodeWords(int a_code) => (uint)a_code switch {
		>= 0xC0000000 and < 0xD0000000 => $"{a_code} (0x{a_code:X8}: it crashed)",
		0xE0434352 => $"{a_code} (0x{a_code:X8}: an error in it that it did not catch)",
		_ => a_code.ToString(InvariantCulture),
	};

	// The same for the process that was put on record by its number: opened once, its start time read and the end made through that
	// one handle. Asked by number twice - "is it still the one?", then "end it" - a number that changed hands in between
	// would end somebody else's program. False: it was no longer that process (or could not be opened), and nothing was ended.
	public static bool KillTree(int a_root, DateTime a_startedUtc) => KillVerified(a_root, a_startedUtc, true);

	// That one process alone, the same way: what it started is left running (whoever ends those names each one by its own
	// number and start time)
	public static bool KillOnly(int a_pid, DateTime a_startedUtc) => KillVerified(a_pid, a_startedUtc, false);

	static bool KillVerified(int a_root, DateTime a_startedUtc, bool a_tree)
	{
		try {
			using var p = Process.GetProcessById(a_root);
			// (the handle is taken here and kept by the object: what follows speaks of this one process, whatever becomes of its number)
			// (its start read off that handle, in UTC as StartTime reads it)
			if (p.HasExited || !GetProcessTimes(p.SafeHandle, out var created, out _, out _, out _) || Stamp(created) != a_startedUtc) {
				return false;
			}
			if (a_tree) {
				KillWhole(p);
			} else {
				p.Kill();
			}
			p.WaitForExit(10000);
			return true;
		} catch (Exception e) when (Went(e)) {
			return e is AggregateException;
		}
	}

	// when a process started (null = gone or not readable) - a PID alone can be reused by a new process after a crash
	// Asked of the process through one handle that reads nothing else - every record a run keeps is asked this at every beat of
	// its watch, and a Process object for each answer was most of that beat. Read in UTC straight off Windows' own stamp (the
	// local time and back, as Process.StartTime gives it, is an hour out for a process started in the hour a clock change repeats)
	public static DateTime? StartTime(int a_pid)
	{
		using var h = Living(a_pid);
		return h == null ? null : BeganOf(h);
	}

	// whether a process runs as this Windows user (null: Windows would not say, or it is gone)
	public static bool? Mine(int a_pid)
	{
		using var h = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, (uint)a_pid);
		if (h.IsInvalid || !OpenProcessToken(h, TOKEN_QUERY, out var token)) {
			return null;
		}
		using (token) {
			try {
				using var its = new System.Security.Principal.WindowsIdentity(token.DangerousGetHandle());
				using var me = System.Security.Principal.WindowsIdentity.GetCurrent();
				return its.User == me.User;
			} catch (Exception e) when (e is ArgumentException or System.Security.SecurityException or UnauthorizedAccessException) {
				return null;
			}
		}
	}

	const uint TOKEN_QUERY = 0x0008;

	[LibraryImport("advapi32.dll", SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static partial bool OpenProcessToken(SafeProcessHandle a_process, uint a_access, out SafeAccessTokenHandle a_token);

	// when a process started, one that has ended too for as long as anyone holds it open (its number is nobody else's till then)
	static DateTime? Began(int a_pid)
	{
		using var h = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, (uint)a_pid);
		return h.IsInvalid ? null : BeganOf(h);
	}

	// Wine lists a process before it is loaded, and what stands for its start until then is what an earlier one left in that memory (its source:
	// the start is set together with the process block, in init_process_done). Taken then, the process would be another one a moment
	// later: waited for, for the moments that takes. Null: not known
	static DateTime? BeganOf(SafeProcessHandle a_process)
	{
		for (var tries = 0; Wine.Here && !IsLoaded(a_process); ++tries) {
			if (tries == 200) {
				return null;
			}
			Thread.Sleep(5);
		}
		return GetProcessTimes(a_process, out var created, out _, out _, out _) ? Stamp(created) : null;
	}

	// it has its process block
	static unsafe bool IsLoaded(SafeProcessHandle a_process)
	{
		var basic = stackalloc byte[48];
		return NtQueryInformationProcess(a_process, 0, basic, 48, out _) == 0 && *(nint*)(basic + 8) != 0;
	}

	[LibraryImport("kernel32.dll", SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static partial bool GetProcessTimes(SafeProcessHandle a_process, out long a_created, out long a_ended, out long a_kernel, out long a_user);

	// The process under a_pid held open - when it is the very process that started at a_startedUtc, else null. Windows
	// frees a process's number only together with the process object, and that object lives for as long as anyone holds a
	// handle to it: while this one is held the number is nobody else's, also after the process has ended (it then reads as
	// gone to StartTime, Alive and the process list). The handle can ask when the process started and whether it has
	// ended, nothing more.
	public static IDisposable? Pin(int a_pid, DateTime a_startedUtc)
	{
		var pin = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION | SYNCHRONIZE, false, (uint)a_pid);
		if (!pin.IsInvalid && GetProcessTimes(pin, out var created, out _, out _, out _) && Stamp(created) == a_startedUtc) {
			return pin;
		}
		pin.Dispose();
		return null;
	}

	[LibraryImport("kernel32.dll")]
	private static partial void GetSystemTimeAsFileTime(out long a_time);

	// The clock Windows stamps a process's start with: the system time as of its last timer tick. DateTime.UtcNow reads the
	// precise time, which runs up to a tick ahead of that - a process started right after such a reading can carry a start
	// time from before it. Read from this clock, no process created after the reading has a start time before it.
	public static DateTime StartClock()
	{
		GetSystemTimeAsFileTime(out var time);
		return DateTime.FromFileTimeUtc(time);
	}

	// the process's image name as Windows lists it, "ModOrganizer.exe" ("" when gone): asked of the process itself through a
	// handle that reads nothing else, and off the process list for one this user may not open
	public static string Image(int a_pid)
	{
		if (PathOf(a_pid) is { } path) {
			return Path.GetFileName(path);
		}
		var found = "";
		Walk((pid, _, image) => {
			if (pid != a_pid) {
				return true;
			}
			found = image.ToString();
			return false;
		});
		return found != "" && Alive(a_pid) ? found : "";
	}

	// the same without its ".exe" (null when gone) - the name a program is known by
	public static string? Name(int a_pid) => Image(a_pid) is { Length: > 0 } image ? Bare(image).ToString() : null;

	const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000, PROCESS_VM_READ = 0x0010, SYNCHRONIZE = 0x00100000;

	[LibraryImport("kernel32.dll", SetLastError = true)]
	private static partial SafeProcessHandle OpenProcess(uint a_access, [MarshalAs(UnmanagedType.Bool)] bool a_inherit, uint a_pid);

	[LibraryImport("kernel32.dll", EntryPoint = "QueryFullProcessImageNameW", SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static unsafe partial bool QueryFullProcessImageName(SafeProcessHandle a_process, uint a_flags, char* a_path, ref uint a_size);

	[LibraryImport("kernel32.dll")]
	private static partial uint WaitForSingleObject(SafeProcessHandle a_handle, uint a_ms);

	// a running process's program file (null: gone, ended, or closed to this user)
	public static unsafe string? PathOf(int a_pid)
	{
		using var h = Living(a_pid);
		const int Max = 1024;
		var buf = stackalloc char[Max];
		uint n = Max;
		return h != null && QueryFullProcessImageName(h, 0, buf, ref n) ? new string(buf, 0, (int)n) : null;
	}

	// the command line a process was started with (null: it is gone, or may not be asked)
	public static unsafe string? CommandLine(int a_pid)
	{
		const int ProcessCommandLineInformation = 60;
		using var h = Living(a_pid);
		if (h == null) {
			return null;
		}
		// a UNICODE_STRING with its text behind it: a command line is at most 32,767 characters
		var room = new byte[16 + 2 * 32768];
		fixed (byte* at = room) {
			return NtQueryInformationProcess(h, ProcessCommandLineInformation, at, (uint)room.Length, out _) == 0 ?
				new string(*(char**)(at + 8), 0, *(ushort*)at / 2) :
				Wine.Here ? CommandLineInside(a_pid) : null;
		}
	}

	// Wine has no answer to that question (seen in Wine 9): there it is read where the program itself finds it, by the way every
	// 64-bit Windows keeps - the process block, its start parameters, the command line in them. Never done on Windows, where no
	// program's memory is anyone's to read
	static unsafe string? CommandLineInside(int a_pid)
	{
		const int ProcessBasicInformation = 0, BlockAt = 8, ParametersAt = 0x20, CommandLineAt = 0x70;
		using var h = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION | PROCESS_VM_READ, false, (uint)a_pid);
		var basic = stackalloc byte[48];
		if (h.IsInvalid || NtQueryInformationProcess(h, ProcessBasicInformation, basic, 48, out _) != 0 || *(nint*)(basic + BlockAt) is var block && block == 0) {
			return null;
		}
		nint parameters;
		var text = stackalloc byte[16];
		if (!ReadProcessMemory(h, block + ParametersAt, &parameters, 8, out _) || parameters == 0 || !ReadProcessMemory(h, parameters + CommandLineAt, text, 16, out _)) {
			return null;
		}
		var line = new char[*(ushort*)text / 2];
		fixed (char* to = line) {
			return line.Length == 0 || ReadProcessMemory(h, *(nint*)(text + 8), to, (nuint)(line.Length * 2), out _) ? new string(line) : null;
		}
	}

	[LibraryImport("kernel32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static unsafe partial bool ReadProcessMemory(SafeProcessHandle a_process, nint a_from, void* a_to, nuint a_size, out nuint a_read);

	[LibraryImport("ntdll.dll")]
	private static unsafe partial int NtQueryInformationProcess(SafeProcessHandle a_process, int a_class, void* a_out, uint a_size, out uint a_needed);

	// A process this user may not open is never one of ours (a PID reused by a protected one): not ours alive - a leak guard that
	// kept following it would read that stranger's children as the tool's. Asked through one handle, as StartTime is
	public static bool Alive(int a_pid)
	{
		using var h = Living(a_pid);
		return h != null;
	}

	const int MaxImage = 260;

	// the name is read where Windows wrote it: no string is made for the hundreds of processes a look passes over
	[StructLayout(LayoutKind.Sequential)]
	unsafe struct PROCESSENTRY32W
	{
		public uint dwSize, cntUsage, th32ProcessID;
		public nint th32DefaultHeapID;
		public uint th32ModuleID, cntThreads, th32ParentProcessID;
		public int pcPriClassBase;
		public uint dwFlags;
		public fixed char szExeFile[MaxImage];
	}

	[LibraryImport("kernel32.dll", SetLastError = true)]
	private static partial nint CreateToolhelp32Snapshot(uint a_flags, uint a_pid);

	[LibraryImport("kernel32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static partial bool Process32FirstW(nint a_snap, ref PROCESSENTRY32W a_entry);

	[LibraryImport("kernel32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static partial bool Process32NextW(nint a_snap, ref PROCESSENTRY32W a_entry);

	[LibraryImport("kernel32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static partial bool CloseHandle(nint a_h);

	// one process of a look: its id, its parent's, its image name ("ModOrganizer.exe"); false ends the look
	delegate bool Visit(int a_pid, int a_parent, ReadOnlySpan<char> a_image);

	[ThreadStatic]
	static bool t_lookFailed;

	// Windows would not give its list of processes at this thread's last look (after its tries): what was asked for came back
	// empty, which is no answer. Whoever takes "not running" as leave to write something asks this right after its look - it
	// is kept per thread, so another thread's look that worked never hides it
	public static bool LookFailed => t_lookFailed;

	// the offline tests make this many of the next looks fail
	public static int FailLooks { get; set; }

	static unsafe void Walk(Visit a_visit)
	{
		const uint TH32CS_SNAPPROCESS = 2;
		nint snap = -1;
		if (FailLooks > 0) {
			--FailLooks;
		} else {
			snap = CreateToolhelp32Snapshot(TH32CS_SNAPPROCESS, 0);
			for (var again = 0; snap == -1 && again < 3; ++again) {
				Thread.Sleep(15);
				snap = CreateToolhelp32Snapshot(TH32CS_SNAPPROCESS, 0);
			}
		}
		t_lookFailed = snap == -1;
		if (snap == -1) {
			return;
		}
		try {
			var e = new PROCESSENTRY32W { dwSize = (uint)sizeof(PROCESSENTRY32W) };
			if (Process32FirstW(snap, ref e)) {
				do {
					var image = new ReadOnlySpan<char>(e.szExeFile, MaxImage);
					var end = image.IndexOf('\0');
					if (!a_visit((int)e.th32ProcessID, (int)e.th32ParentProcessID, end < 0 ? image : image[..end])) {
						break;
					}
				} while (Process32NextW(snap, ref e));
			}
		} finally {
			CloseHandle(snap);
		}
	}

	public static List<(int Pid, int Parent)> Snapshot()
	{
		var outList = new List<(int, int)>();
		Walk((pid, parent, _) => {
			outList.Add((pid, parent));
			return true;
		});
		return outList;
	}
}
