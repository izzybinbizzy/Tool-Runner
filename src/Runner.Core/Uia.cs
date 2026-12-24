using System.Windows.Automation;

namespace ToolRunner;

// UI Automation over the tools' own windows. Pressing = the control's Invoke pattern (no mouse, no focus); text = the
// element names (and WM_GETTEXT for edit controls, which UIA cuts short).
public static class Uia
{
	// Answers: those of a question of Mod Organizer's own making, in their order (IsMo2Question); empty for every other box
	public sealed record Box(AutomationElement Element, nint Hwnd, string Title, string Text, IReadOnlyList<AutomationElement> Buttons)
	{
		public bool Mo2Question { get; init; }

		public IReadOnlyList<AutomationElement> Answers => Mo2Question ? All(Element, ControlType.Button).Where(b => ClassName(b) == "QCommandLinkButton").ToList() : [];

		// the question itself, in its large letters (the text beside it explains)
		public string Asked => All(Element, ControlType.Text).FirstOrDefault(t => AutomationId(t).EndsWith(".main", StringComparison.Ordinal)) is { } main ? Name(main) : "";
	}

	// Mod Organizer asks and tells most things in a window of its own making, no message box by any class: "Launch Steam",
	// "Elevation required", "Cannot launch program", a plugin that failed the last time (its source, uibase 2.5.2: TaskDialog).
	// Known by the name its form carries in every language. Not seen as a box, each of them held a run for its whole limit, and
	// the run then named something else
	static bool IsMo2Question(AutomationElement a_e) => ClassName(a_e) == "QDialog" && AutomationId(a_e).EndsWith("TaskDialog", StringComparison.Ordinal);

	// an element that went away while it was read: UI Automation says so with ElementNotAvailableException, or - while a
	// window is being destroyed - with a raw COM error (xLODGen's options window closing after Generate threw E_UNEXPECTED
	// in a real run, and the step failed on it)
	// - only the COM errors that mean "that window / element is gone"; any other provider failure is a real fault and is reported.
	// One that does not answer in time (UI Automation waits up to 20 s) says as little as one that is gone: a tool at full load
	// draws nothing and answers nothing for a while, and is asked again at the next look. Taken for a fault, it ended the step
	public static bool Gone(Exception a_e) => a_e is ElementNotAvailableException || TimedOut(a_e) ||
		a_e is System.Runtime.InteropServices.COMException c && GoneCodes.Contains(unchecked((uint)c.HResult));

	// no answer in time: UIA_E_TIMEOUT, as UI Automation hands it on (seen), or as .NET words the same
	public static bool TimedOut(Exception a_e) => a_e is TimeoutException || a_e.HResult == unchecked((int)0x80131505);

	// E_UNEXPECTED (seen), UIA_E_ELEMENTNOTAVAILABLE, RPC_E_DISCONNECTED, RPC_S_SERVER_UNAVAILABLE, RPC_S_CALL_FAILED
	static readonly HashSet<uint> GoneCodes = [0x8000FFFF, 0x80040201, 0x80010108, 0x800706BA, 0x800706BE];

	public static AutomationElement? FromHandle(nint a_hwnd)
	{
		try {
			return AutomationElement.FromHandle(a_hwnd);
		} catch (Exception gone) when (Gone(gone)) {
			return null;
		} catch (ArgumentException) {
			return null;
		}
	}

	public static string Name(AutomationElement a_e)
	{
		try {
			return a_e.Current.Name ?? "";
		} catch (Exception gone) when (Gone(gone)) {
			return "";
		}
	}

	public static string ClassName(AutomationElement a_e)
	{
		try {
			return a_e.Current.ClassName ?? "";
		} catch (Exception gone) when (Gone(gone)) {
			return "";
		}
	}

	public static string AutomationId(AutomationElement a_e)
	{
		try {
			return a_e.Current.AutomationId ?? "";
		} catch (Exception gone) when (Gone(gone)) {
			return "";
		}
	}

	public static ControlType? Type(AutomationElement a_e)
	{
		try {
			return a_e.Current.ControlType;
		} catch (Exception gone) when (Gone(gone)) {
			return null;
		}
	}

	public static List<AutomationElement> All(AutomationElement a_root, ControlType? a_type = null)
	{
		try {
			var cond = a_type == null ? Condition.TrueCondition : new PropertyCondition(AutomationElement.ControlTypeProperty, a_type);
			return a_root.FindAll(TreeScope.Descendants, cond).Cast<AutomationElement>().ToList();
		} catch (Exception gone) when (Gone(gone)) {
			return [];
		}
	}

	public static List<AutomationElement> Children(AutomationElement a_root, ControlType? a_type = null)
	{
		try {
			var cond = a_type == null ? Condition.TrueCondition : new PropertyCondition(AutomationElement.ControlTypeProperty, a_type);
			return a_root.FindAll(TreeScope.Children, cond).Cast<AutomationElement>().ToList();
		} catch (Exception gone) when (Gone(gone)) {
			return [];
		}
	}

	static bool InTitleBar(AutomationElement a_e)
	{
		try {
			var parent = TreeWalker.ControlViewWalker.GetParent(a_e);
			return parent != null && Type(parent) == ControlType.TitleBar;
		} catch (Exception gone) when (Gone(gone)) {
			return false;
		}
	}

	// is it (or does it sit) inside a control of this type
	public static bool Inside(AutomationElement a_e, ControlType a_type)
	{
		try {
			for (var up = TreeWalker.ControlViewWalker.GetParent(a_e); up != null; up = TreeWalker.ControlViewWalker.GetParent(up)) {
				if (up.Current.ControlType == a_type) {
					return true;
				}
			}
		} catch (Exception gone) when (Gone(gone)) {
		}
		return false;
	}

	// a real button with one of these names (never the title bar's Close / Minimize - pressing a progress box's title-bar Close
	// every 5 s closed the box under its tool)
	public static AutomationElement? Button(AutomationElement a_root, params string[] a_names)
	{
		var buttons = All(a_root, ControlType.Button).Where(b => !InTitleBar(b)).ToList();
		foreach (var n in a_names) {
			var hit = buttons.FirstOrDefault(b => string.Equals(Name(b).Trim(), n, StringComparison.OrdinalIgnoreCase)) ??
				// a Windows message box in another language ("Ja", "Nein"): its standard buttons by their control id and Windows' own words
				buttons.FirstOrDefault(b => string.Equals(StandardName(AutomationId(b), Name(b)), n, StringComparison.OrdinalIgnoreCase));
			if (hit != null) {
				return hit;
			}
		}
		return null;
	}

	static readonly string[] StandardNames = ["OK", "Cancel", "Abort", "Retry", "Ignore", "Yes", "No", "Close"];
	const string TaskDialogButton = "CommandButton_";

	// which standard Windows button a control id belongs to (a task dialog's carries a prefix) - the id alone, which a program's
	// own button can carry too: what a button IS takes its words as well (the overload below)
	public static string? StandardName(string a_id)
	{
		var id = a_id.StartsWith(TaskDialogButton, StringComparison.Ordinal) ? a_id[TaskDialogButton.Length..] : a_id;
		return int.TryParse(id, System.Globalization.NumberStyles.None, InvariantCulture, out var n) && n >= 1 && n <= StandardNames.Length ? StandardNames[n - 1] : null;
	}

	// What a standard Windows button is, whatever Windows' language calls it: its control id names it, and its words must be the
	// ones Windows itself puts on that button, here or in English. A program gives buttons of its own the same ids under words
	// of its own - TexGen's last question keeps "Restart" and "Zip and Exit" under the ids of No and OK. By the id alone that
	// box read as a question with a No, and the step stopped on a TexGen that had finished; one of its buttons could as well
	// have been pressed for a notice's OK.
	// a_windowsWord: Windows' own word for a standard button, by its English name (the offline tests answer for it)
	public static string? StandardName(string a_id, string a_words, Func<string, string>? a_windowsWord = null) =>
		StandardName(a_id) is { } standard && SaysSo(standard, a_words.Replace("&", "", StringComparison.Ordinal).Trim(), a_windowsWord ?? WindowsWord) ? standard : null;

	static bool SaysSo(string a_standard, string a_words, Func<string, string> a_windowsWord) =>
		a_words.Equals(a_standard, StringComparison.OrdinalIgnoreCase) ||
		(a_windowsWord(a_standard) is { Length: > 0 } here && a_words.Equals(here, StringComparison.OrdinalIgnoreCase));

	// Windows' own word for a standard button in this Windows' language ("" when it does not say): its message-box words go in
	// the order of the control ids
	static string WindowsWord(string a_standard) => Array.IndexOf(StandardNames, a_standard) is >= 0 and var i ? Native.ButtonWord((uint)i) : "";

	static string OwnWords(AutomationElement a_b) => Name(a_b).Replace("&", "", StringComparison.Ordinal).Trim();

	// A box's buttons as the checks know them. Its ONE button under Cancel's control id is a special case: Windows gives the
	// lone OK of a plain notice that id (so that Esc closes the box), and the lone Cancel of a progress window has it too -
	// only the words tell a notice to acknowledge from a button that must not be pressed
	public static List<string> BoxNames(IReadOnlyList<AutomationElement> a_buttons) =>
		BoxNames([.. a_buttons.Select(b => (StandardName(AutomationId(b)), OwnWords(b)))], Native.ButtonWord(Native.CancelButton), Native.AcknowledgeWords(), WindowsWord);

	// what a notice's one button reads when all it does is acknowledge
	static readonly string[] Acknowledges = ["OK", "Okay", "Close", "Continue"];

	// a_cancelWord: what Windows' own Cancel button reads in this Windows' language ("" when it would not say);
	// a_acknowledge: what its own OK, Close and Continue read there;
	// a_windowsWord: Windows' own word for a standard button, by its English name (not given: only its Cancel word is known)
	public static List<string> BoxNames(IReadOnlyList<(string? Standard, string Own)> a_buttons, string a_cancelWord, IReadOnlyCollection<string>? a_acknowledge = null,
		Func<string, string>? a_windowsWord = null)
	{
		static bool Is(string a_words, string a_word) => a_word != "" && a_words.Equals(a_word, StringComparison.OrdinalIgnoreCase);
		var word = a_windowsWord ?? (s => s == "Cancel" ? a_cancelWord : "");
		// a button is the standard one its id names only when its words say so too (StandardName): else it goes by its own words
		string Named((string? Standard, string Own) a_b) => a_b.Standard != null && SaysSo(a_b.Standard, a_b.Own, word) ? a_b.Standard : a_b.Own;
		if (a_buttons is [var (standard, own)]) {
			// its words first: a Cancel in English or in Windows' own language, whatever its control id
			if (Is(own, "Cancel") || Is(own, a_cancelWord)) {
				return ["Cancel"];
			}
			if (standard == "Cancel") {
				// Cancel's id under other words: a notice's button only when those words are known to acknowledge, in English or
				// as Windows itself words them. Any other words stay a Cancel - a program's language need not be Windows', and
				// its progress window's Cancel must never be pressed for a notice's OK (the step then stops, naming the box)
				return [Acknowledges.Any(a => Is(own, a)) || (a_acknowledge ?? []).Any(a => Is(own, a)) ? own : "Cancel"];
			}
			return [Named((standard, own))];
		}
		return [.. a_buttons.Select(Named)];
	}

	// the order a box lays its buttons out in: top to bottom, left to right
	public static List<int> ReadingOrder(IReadOnlyList<(double Left, double Top)> a_at) =>
		[.. Enumerable.Range(0, a_at.Count).OrderBy(i => a_at[i].Top).ThenBy(i => a_at[i].Left)];

	// a Qt box's buttons carry neither English words nor a control id in another language, but Qt lays them out by what they do: on
	// Windows no / cancel last (QDialogButtonBox's Windows layout)
	static AutomationElement? AtEnd(IReadOnlyList<AutomationElement> a_buttons, bool a_first)
	{
		try {
			var order = ReadingOrder([.. a_buttons.Select(b => (b.Current.BoundingRectangle.Left, b.Current.BoundingRectangle.Top))]);
			return order.Count == 0 ? null : a_buttons[a_first ? order[0] : order[^1]];
		} catch (Exception gone) when (Gone(gone)) {
			return null;
		}
	}

	public static AutomationElement? NoByPlace(IReadOnlyList<AutomationElement> a_buttons) => AtEnd(a_buttons, false);

	public static List<AutomationElement> RealButtons(AutomationElement a_root) =>
		All(a_root, ControlType.Button).Where(b => !InTitleBar(b) && Name(b).Trim() != "").ToList();

	// A tool's window the player has minimized, brought back without taking the front from what they do (Native.Unminimize). For
	// the moments a step works in it: Windows hides every dialog of a minimized window with it, and nothing in it counts as on
	// screen. The step found no button, no options and no last question then, for as long as it waited
	public static void Up(AutomationElement a_window)
	{
		try {
			Native.Unminimize((nint)a_window.Current.NativeWindowHandle);
		} catch (Exception gone) when (Gone(gone)) {
		}
	}

	// can it be pressed, wherever its window is (minimized, behind others)
	public static bool Enabled(AutomationElement a_e)
	{
		try {
			return a_e.Current.IsEnabled;
		} catch (Exception gone) when (Gone(gone)) {
			return false;
		}
	}

	// enabled and on screen (a collapsed group's button is neither)
	public static bool Usable(AutomationElement a_e)
	{
		try {
			return a_e.Current.IsEnabled && !a_e.Current.IsOffscreen;
		} catch (Exception gone) when (Gone(gone)) {
			return false;
		}
	}

	// a Win32 button gets a posted click message (Invoke can wait inside a click handler that runs a modal loop, and is refused
	// on a hidden desktop - measured); any other button Invoke, else the message. Never the real mouse. False: there was nothing to
	// press any more
	public static bool Press(AutomationElement a_e)
	{
		try {
			var h = a_e.Current.NativeWindowHandle;
			if (h != 0 && Native.ClassName(h).Equals("Button", StringComparison.OrdinalIgnoreCase)) {
				// (false when its window is gone by now: UI Automation goes on naming a button that is no longer there)
				return Native.PostMessage(h, Native.BM_CLICK, 0, 0);
			}
		} catch (Exception gone) when (Gone(gone)) {
			return false;
		}
		try {
			if (a_e.TryGetCurrentPattern(InvokePattern.Pattern, out var p)) {
				try {
					((InvokePattern)p).Invoke();
				} catch (Exception late) when (TimedOut(late)) {
					// pressed: what it started (a question of its own, the work itself) keeps it from answering
				}
				return true;
			}
		} catch (Exception gone) when (Gone(gone)) {
			return false;
		} catch (InvalidOperationException) {
		}
		try {
			var h = a_e.Current.NativeWindowHandle;
			if (h != 0) {
				// (false when its window is gone by now: UI Automation goes on naming a button that is no longer there)
				return Native.PostMessage(h, Native.BM_CLICK, 0, 0);
			}
		} catch (Exception gone) when (Gone(gone)) {
		}
		return false;
	}

	// the names in a window, its title among them, without what Windows itself puts into every title bar ("System Menu Bar",
	// "System", "Close", in this Windows' language): no word of the program's
	public static string TextOf(AutomationElement a_root, int a_max = 2000)
	{
		var parts = new List<string>();
		var frame = Children(a_root, ControlType.TitleBar).SelectMany(b => All(b)).ToHashSet();
		foreach (var e in All(a_root)) {
			var n = frame.Contains(e) ? "" : Name(e);
			if (n != "") {
				parts.Add(n);
			}
		}
		var s = string.Join(" | ", parts);
		return s.Length > a_max ? s[..a_max] : s;
	}

	// what the text boxes of a window hold (a log box's content is its value, never its name)
	public static List<string> EditTexts(AutomationElement a_root)
	{
		var outList = new List<string>();
		foreach (var e in All(a_root, ControlType.Edit).Concat(All(a_root, ControlType.Document))) {
			try {
				if (e.TryGetCurrentPattern(ValuePattern.Pattern, out var p) && ((ValuePattern)p).Current.Value is { Length: > 0 } v) {
					outList.Add(v);
				}
			} catch (Exception gone) when (Gone(gone) || gone is InvalidOperationException) {
			}
		}
		return outList;
	}

	// a window class that is only ever a message box: Windows' dialogs and task dialogs, Qt's message box, Delphi's own message
	// form (what its tools show when Windows' task dialog is not used)
	public static bool BoxClass(string a_class) =>
		a_class is "#32770" or "QMessageBox" or "TMessageForm" || a_class.Contains("MessageBox", StringComparison.OrdinalIgnoreCase);

	// The windows of a tool that another of its windows owns and that are no message box by their class: a Delphi form, a WPF or
	// WinForms window used as a dialog, an options window. They are NAMED when a tool sits idle (their title, read from Windows
	// itself) and never answered: which button of such a window is safe to press cannot be known (DynDOLOD's and xLODGen's
	// options windows are owned too).
	public static List<string> OwnedWindows(IReadOnlyCollection<int> a_pids) =>
		Native.TopWindowsOf(a_pids).Where(h => Native.IsOwned(h) && !BoxClass(Native.ClassName(h))).Select(Native.WindowText).Where(t => t.Trim() != "").Distinct().ToList();

	// the small boxes a tool shows (Windows' #32770 dialogs and task dialogs, Qt message boxes), with their text and buttons
	public static List<Box> Boxes(IReadOnlyCollection<int> a_pids)
	{
		var outList = new List<Box>();
		foreach (var h in Native.TopWindowsOf(a_pids)) {
			var cls = Native.ClassName(h);
			// Only a window that can be a box, or hold one, becomes a UI Automation element: the message-box classes, and Qt
			// windows (a Qt box shows inside its window's tree). Every other window is left out, a tool's main window and the
			// windows it owns alike: .NET's UI Automation client keeps every element it ever made (measured: about
			// 1 KB a call, growing without end, when every window of a tool was read every two seconds). An owned window used to
			// be let in here and then never became a box (a box is told by its class below), so each look made its element for
			// nothing - OwnedWindows names those without one
			if (!(BoxClass(cls) || cls.StartsWith("Qt", StringComparison.Ordinal))) {
				continue;
			}
			var e = FromHandle(h);
			if (e == null) {
				continue;
			}
			if (cls.StartsWith("Qt", StringComparison.Ordinal) && IsMo2Question(e)) {
				outList.Add(new Box(e, h, Name(e), TextOf(e, 800), RealButtons(e)) { Mo2Question = true });
				continue;
			}
			var candidates = new List<AutomationElement>();
			// a Qt message box that is its own top window carries a Qt window class - its UI Automation class names it
			if (BoxClass(cls) || ClassName(e) == "QMessageBox") {
				candidates.Add(e);
			}
			candidates.AddRange(Children(e).Where(c => Type(c) == ControlType.Window && ClassName(c) is "#32770" or "QMessageBox"));
			foreach (var c in candidates) {
				outList.Add(new Box(c, h, Name(c), TextOf(c, 800), RealButtons(c)));
			}
		}
		return outList;
	}

	public static AutomationElement? WaitWindow(Func<IReadOnlyCollection<int>> a_pids, Func<string, bool> a_title, TimeSpan a_timeout,
		CancellationToken a_ct)
	{
		var waited = System.Diagnostics.Stopwatch.StartNew();
		while (waited.Elapsed < a_timeout) {
			a_ct.ThrowIfCancellationRequested();
			foreach (var h in Native.TopWindowsOf(a_pids())) {
				if (a_title(Native.WindowText(h)) && FromHandle(h) is { } e) {
					return e;
				}
			}
			a_ct.WaitHandle.WaitOne(1000);
		}
		return null;
	}
}
