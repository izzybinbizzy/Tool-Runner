// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
using System.Windows.Automation;

namespace ToolRunner;

// UI Automation over the tools' own windows. Pressing = a click message posted to a Win32 button (no mouse, no focus), the
// control's Invoke pattern for any other; text = the element names (and WM_GETTEXT for edit controls, which UIA cuts short).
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
	// Known by the name its form carries in every language. Not seen as a box, each of them holds a run for its whole limit, and
	// the run then names something else
	static bool IsMo2Question(AutomationElement a_e) => ClassName(a_e) == "QDialog" && AutomationId(a_e).EndsWith("TaskDialog", StringComparison.Ordinal);

	// an element that went away while it was read: UI Automation says so with ElementNotAvailableException, or - while a window is
	// being destroyed - with a raw COM error (E_UNEXPECTED from xLODGen's options window as it closes after Generate) - only the
	// COM errors that mean "that window / element is gone"; any other provider failure is a real fault and is reported.
	// One that does not answer in time (UI Automation waits up to 20 s) says as little as one that is gone: a tool at full load
	// draws nothing and answers nothing for a while, and is asked again at the next look. Taken for a fault, it would end the step
	public static bool Gone(Exception a_e) => a_e is ElementNotAvailableException || TimedOut(a_e) ||
		a_e is System.Runtime.InteropServices.COMException c && GoneCodes.Contains(unchecked((uint)c.HResult));

	// no answer in time: UIA_E_TIMEOUT, as UI Automation hands it on (seen), or as .NET words the same
	public static bool TimedOut(Exception a_e) => a_e is TimeoutException || a_e.HResult == unchecked((int)0x80131505);

	// E_UNEXPECTED (seen), UIA_E_ELEMENTNOTAVAILABLE, RPC_E_DISCONNECTED, RPC_S_SERVER_UNAVAILABLE, RPC_S_CALL_FAILED, RPC_S_CALL_FAILED_DNE (seen,
	// under Wine), RPC_E_SERVER_DIED, RPC_E_SERVER_DIED_DNE, CO_E_OBJNOTCONNECTED, ERROR_INVALID_WINDOW_HANDLE
	static readonly HashSet<uint> GoneCodes = [0x8000FFFF, 0x80040201, 0x80010108, 0x800706BA, 0x800706BE, 0x800706BF, 0x80010007, 0x80010012, 0x800401FD, 0x80070578];

	// Every question to another program's window goes through here. Windows ends one that is not answered after 20 s, but not always (seen:
	// a press that never came back); Wine never does. So each has a thread of its own, left behind when nothing comes
	static T Ask<T>(Func<T> a_ask) => Wine.InTime(a_ask, Wine.Here ? null : AskLimit);

	// longer than UI Automation's own limit for an answer
	static readonly TimeSpan AskLimit = TimeSpan.FromSeconds(30);

	public static AutomationElement? FromHandle(nint a_hwnd)
	{
		try {
			return Ask(() => AutomationElement.FromHandle(a_hwnd));
		} catch (Exception gone) when (Gone(gone)) {
			return null;
		} catch (ArgumentException) {
			return null;
		}
	}

	public static string Name(AutomationElement a_e)
	{
		try {
			if (Wine.Here && Ask(() => (nint)a_e.Current.NativeWindowHandle) is var h && ControlOf(h) is { } control) {
				// (what is typed into a text box is no name of it)
				return control == ControlType.Edit ? "" : Native.WindowText(h).Replace("&", "", StringComparison.Ordinal);
			}
			return Ask(() => a_e.Current.Name) ?? "";
		} catch (Exception gone) when (Gone(gone)) {
			return "";
		}
	}

	public static string ClassName(AutomationElement a_e)
	{
		try {
			return Ask(() => a_e.Current.ClassName) ?? "";
		} catch (Exception gone) when (Gone(gone)) {
			return "";
		}
	}

	public static string AutomationId(AutomationElement a_e)
	{
		try {
			return Ask(() => a_e.Current.AutomationId) ?? "";
		} catch (Exception gone) when (Gone(gone)) {
			return "";
		}
	}

	public static ControlType? Type(AutomationElement a_e)
	{
		try {
			if (Wine.Here && ControlOf(Ask(() => a_e.Current.NativeWindowHandle)) is { } control) {
				return control;
			}
			return Ask(() => a_e.Current.ControlType);
		} catch (Exception gone) when (Gone(gone)) {
			return null;
		}
	}

	// Windows that draw their parts themselves and tell UI Automation of them (Qt's, WPF's, Avalonia's)
	static bool DrawsItsOwn(string a_class) => a_class.StartsWith("Qt", StringComparison.Ordinal) || a_class.StartsWith("HwndWrapper[", StringComparison.Ordinal) ||
		a_class.StartsWith("Avalonia", StringComparison.Ordinal);

	// Under Wine, a window made of Windows' own controls (Delphi's xLODGen, TexGen and DynDOLOD, message boxes) is read by those: each
	// control is a window with a class and a text of its own. Wine's UI Automation takes minutes over such a tree or never comes
	// back from it (seen with TexGen's), and knows none of Delphi's controls for what they are. Null: no such window
	// The windows opened in front of it are among its parts, as Windows shows them
	static List<AutomationElement>? Controls(AutomationElement a_root, TreeScope a_scope)
	{
		if (Ask(() => (nint)a_root.Current.NativeWindowHandle) is var root && (root == 0 || DrawsItsOwn(Native.ClassName(root)))) {
			return null;
		}
		var within = a_scope == TreeScope.Children ? Native.ChildWindows(root).Where(h => Native.ParentOf(h) == root) : Native.ChildWindows(root);
		var front = Native.OwnedBy(root);
		return [.. within.Where(Native.IsWindowVisible).Concat(a_scope == TreeScope.Children ? front : front.SelectMany(f => Native.ChildWindows(f).Where(Native.IsWindowVisible).Prepend(f)))
			.Select(FromHandle).OfType<AutomationElement>()];
	}

	// what such a control is, by its window class (null: not one of these). "TButton" is Delphi's, "Button" Windows' own - which can
	// also be a tick box or the frame of a group
	static ControlType? ControlOf(nint a_hwnd)
	{
		if (a_hwnd == 0 || Native.ClassName(a_hwnd) is not { Length: > 0 } cls || DrawsItsOwn(cls)) {
			return null;
		}
		return Native.ParentOf(a_hwnd) == 0 ? ControlType.Window :
			cls.EndsWith("BitBtn", StringComparison.OrdinalIgnoreCase) || cls.Contains("Button", StringComparison.OrdinalIgnoreCase) && Native.IsPushButton(a_hwnd) ? ControlType.Button :
			cls.Contains("ListBox", StringComparison.OrdinalIgnoreCase) ? ControlType.List :
			cls.Contains("Edit", StringComparison.OrdinalIgnoreCase) || cls.Contains("Memo", StringComparison.OrdinalIgnoreCase) ? ControlType.Edit :
			cls.Contains("Static", StringComparison.OrdinalIgnoreCase) || cls.Contains("Label", StringComparison.OrdinalIgnoreCase) ? ControlType.Text : ControlType.Pane;
	}

	// the window of an element that must have one (one that is gone is a fault here)
	public static nint WindowOf(AutomationElement a_e) => Ask(() => (nint)a_e.Current.NativeWindowHandle);

	// 0: it has no window of its own, or is gone
	static nint HandleOf(AutomationElement a_e)
	{
		try {
			return Ask(() => (nint)a_e.Current.NativeWindowHandle);
		} catch (Exception gone) when (Gone(gone)) {
			return 0;
		}
	}

	// a window that is no longer there; one that gives no answer in time may be
	public static bool Closed(AutomationElement a_window)
	{
		try {
			var h = Ask(() => (nint)a_window.Current.NativeWindowHandle);
			return h != 0 && !Native.IsWindow(h);
		} catch (Exception gone) when (Gone(gone)) {
			return !TimedOut(gone);
		}
	}

	// the texts of a list's rows. Under Wine asked of the list itself: it has no parts there
	public static List<string> Rows(AutomationElement a_list) =>
		Wine.Here && ControlOf(HandleOf(a_list)) == ControlType.List ? Native.ListRows(HandleOf(a_list)) : [.. All(a_list, ControlType.ListItem).Select(Name)];

	// (Wine compares no control type and refuses the whole search, so there the ones asked for are picked out here)
	static List<AutomationElement> Find(AutomationElement a_root, TreeScope a_scope, ControlType? a_type)
	{
		if (Wine.Here && Controls(a_root, a_scope) is { } controls) {
			return a_type == null ? controls : [.. controls.Where(e => Type(e) == a_type)];
		}
		var cond = a_type == null || Wine.Here ? Condition.TrueCondition : new PropertyCondition(AutomationElement.ControlTypeProperty, a_type);
		var found = Ask(() => a_root.FindAll(a_scope, cond)).Cast<AutomationElement>();
		return [.. a_type != null && Wine.Here ? found.Where(e => Type(e) == a_type) : found];
	}

	public static List<AutomationElement> All(AutomationElement a_root, ControlType? a_type = null)
	{
		try {
			return Find(a_root, TreeScope.Descendants, a_type);
		} catch (Exception gone) when (Gone(gone)) {
			return [];
		}
	}

	public static List<AutomationElement> Children(AutomationElement a_root, ControlType? a_type = null)
	{
		try {
			return Find(a_root, TreeScope.Children, a_type);
		} catch (Exception gone) when (Gone(gone)) {
			return [];
		}
	}

	static bool InTitleBar(AutomationElement a_e)
	{
		// (Wine shows none of a title bar's parts)
		if (Wine.Here) {
			return false;
		}
		try {
			var parent = Ask(() => TreeWalker.ControlViewWalker.GetParent(a_e));
			return parent != null && Type(parent) == ControlType.TitleBar;
		} catch (Exception gone) when (Gone(gone)) {
			return false;
		}
	}

	// is it (or does it sit) inside a control of this type
	public static bool Inside(AutomationElement a_e, ControlType a_type)
	{
		try {
			for (var up = Ask(() => TreeWalker.ControlViewWalker.GetParent(a_e)); up != null; up = Ask(() => TreeWalker.ControlViewWalker.GetParent(up))) {
				if (Ask(() => up.Current.ControlType) == a_type) {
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
		// each button's words and id asked of the tool's process once, never again for every name looked for (the looks that wait on
		// a tool ask for a button every few seconds)
		var buttons = All(a_root, ControlType.Button).Where(b => !InTitleBar(b)).Select(b => (Element: b, Words: Name(b), Id: AutomationId(b))).ToList();
		foreach (var n in a_names) {
			var hit = buttons.FirstOrDefault(b => string.Equals(b.Words.Trim(), n, StringComparison.OrdinalIgnoreCase)).Element ??
				// a Windows message box in another language ("Ja", "Nein"): its standard buttons by their control id and Windows' own words
				buttons.FirstOrDefault(b => string.Equals(StandardName(b.Id, b.Words), n, StringComparison.OrdinalIgnoreCase)).Element;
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
	// ones Windows itself puts on that button, here or in English. A program gives buttons of its own the same ids under words of
	// its own - TexGen's last question keeps "Restart" and "Zip and Exit" under the ids of No and OK. By the id alone that box
	// reads as a question with a No, and one of its buttons could be pressed for a notice's OK.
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
			var order = ReadingOrder([.. a_buttons.Select(b => Ask(() => (b.Current.BoundingRectangle.Left, b.Current.BoundingRectangle.Top)))]);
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
	// screen. The step finds no button, no options and no last question then, for as long as it waits
	public static void Up(AutomationElement a_window)
	{
		try {
			Native.Unminimize(WindowOf(a_window));
		} catch (Exception gone) when (Gone(gone)) {
		}
	}

	// can it be pressed, wherever its window is (minimized, behind others)
	public static bool Enabled(AutomationElement a_e) => CanBePressed(a_e) == true;

	// (null: no answer in time. Its tool is busy, and that is not a button gone grey)
	public static bool? CanBePressed(AutomationElement a_e) => Answered(() => Ask(() => a_e.Current.IsEnabled));

	public static bool? Answered(Func<bool> a_ask)
	{
		try {
			return a_ask();
		} catch (Exception gone) when (Gone(gone)) {
			return TimedOut(gone) ? null : false;
		}
	}

	// enabled and on screen (a collapsed group's button is neither)
	public static bool Usable(AutomationElement a_e)
	{
		try {
			return Ask(() => a_e.Current.IsEnabled && !a_e.Current.IsOffscreen);
		} catch (Exception gone) when (Gone(gone)) {
			return false;
		}
	}

	// a Win32 button, under whatever class name, gets a posted click message. Invoke can wait inside a click handler that runs a
	// modal loop, is refused on a hidden desktop, and first gives the button the focus: that takes the front from what the player
	// does, and it can fail with "Hot key is already registered" (Windows forces the front with a hot key of its own; TexGen's Start
	// ended a run with it). Any other button Invoke, else the message. Never the real mouse. False: there was nothing to press any more
	// (known by its class: Windows says of xLODGen's, TexGen's and DynDOLOD's TButton that it is made of no control of its own)
	public static bool Press(AutomationElement a_e)
	{
		var pressed = false;
		Native.Pressing(() => pressed = PressIt(a_e));
		return pressed;
	}

	static bool PressIt(AutomationElement a_e)
	{
		nint handle = 0;
		try {
			var h = Ask(() => a_e.Current.NativeWindowHandle);
			if (h != 0 && (Native.RealClassName(h).Equals("Button", StringComparison.OrdinalIgnoreCase) || ControlOf(h) == ControlType.Button)) {
				// (false when its window is gone by now: UI Automation goes on naming a button that is no longer there)
				return Native.PostMessage(h, Native.BM_CLICK, 0, 0);
			}
			handle = h;
		} catch (Exception gone) when (Gone(gone)) {
			return false;
		}
		if (Wine.Here) {
			return Click(a_e);
		}
		// (a button UI Automation still names though its window has gone: asked to press that one, it can wait for good)
		if (handle != 0 && !Native.IsWindow(handle)) {
			return false;
		}
		var pressing = false;
		try {
			if (Ask(() => {
				if (!a_e.TryGetCurrentPattern(InvokePattern.Pattern, out var p)) {
					return false;
				}
				pressing = true;
				((InvokePattern)p).Invoke();
				return true;
			})) {
				return true;
			}
		} catch (Exception late) when (pressing && TimedOut(late)) {
			// pressed: what it started (a question of its own, the work itself) keeps it from answering
			return true;
		} catch (Exception gone) when (Gone(gone)) {
			return false;
		} catch (Exception refused) when (refused is InvalidOperationException or System.ComponentModel.Win32Exception) {
			// (Windows would not give it the focus: not pressed)
		}
		try {
			var h = Ask(() => a_e.Current.NativeWindowHandle);
			if (h != 0) {
				// (false when its window is gone by now: UI Automation goes on naming a button that is no longer there)
				return Native.PostMessage(h, Native.BM_CLICK, 0, 0);
			}
		} catch (Exception gone) when (Gone(gone)) {
		}
		return false;
	}

	// The same under Wine. It reads other programs' windows (names, places, what is enabled), but the part of UI Automation that
	// acts on them is not written there: asking for a pattern ends the program that asks (Wine 9 to 11.23, read in its source and
	// seen). So a button without a window of its own (Qt's, WPF's, Avalonia's) gets the messages a click on its middle makes, posted
	// to the window that draws it: no mouse moves and nothing takes the front here either
	static bool Click(AutomationElement a_e)
	{
		try {
			var host = a_e;
			var hwnd = HandleOf(host);
			while (hwnd == 0) {
				if (Ask(() => TreeWalker.RawViewWalker.GetParent(host)) is not { } up) {
					return false;
				}
				host = up;
				hwnd = HandleOf(host);
			}
			if (!Enabled(a_e)) {
				return false;
			}
			var at = Ask(() => a_e.Current.BoundingRectangle);
			return !at.IsEmpty && at.Width > 0 && at.Height > 0 && Native.PostClick(hwnd, (int)(at.X + at.Width / 2), (int)(at.Y + at.Height / 2));
		} catch (Exception gone) when (Gone(gone)) {
			return false;
		}
	}

	// the names in a window, its title among them, without what Windows itself puts into every title bar ("System Menu Bar",
	// "System", "Close", in this Windows' language): no word of the program's
	public static string TextOf(AutomationElement a_root, int a_max = 2000)
	{
		var parts = new List<string>();
		// (Wine shows no title bar among a window's parts)
		if (Wine.Here && HandleOf(a_root) is var h and not 0 && Native.WindowText(h) is { Length: > 0 } title) {
			parts.Add(title);
		}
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
				// (under Wine as a property: asking for the pattern ends the program there, see Click)
				var v = Wine.Here ? ControlOf(HandleOf(e)) == ControlType.Edit ? Native.FullText(HandleOf(e)) : Ask(() => e.GetCurrentPropertyValue(ValuePattern.ValueProperty)) as string :
					Ask(() => e.TryGetCurrentPattern(ValuePattern.Pattern, out var p) ? ((ValuePattern)p).Current.Value : null);
				if (v is { Length: > 0 }) {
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
			// 1 KB a call, growing without end, when every window of a tool was read every two seconds). An owned window is left
			// out as well: it never becomes a box (a box is told by its class below), so each look would make its element for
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
			// (under Wine a window's tree ends at the window itself: a box in front of it is one of the top windows, looked at in
			// its own turn. And each look into a tree costs the program looked at a while of work there - Mod Organizer would never
			// come to rest under them)
			if (!Wine.Here) {
				candidates.AddRange(Children(e).Where(c => Type(c) == ControlType.Window && ClassName(c) is "#32770" or "QMessageBox"));
			}
			foreach (var c in candidates) {
				outList.Add(new Box(c, h, Name(c), TextOf(c, 800), RealButtons(c)));
			}
		}
		return outList;
	}

	// The windows a program has open in front of its main one. Windows' UI Automation shows them in the main window's tree; Wine's
	// does not, and there that tree (every row and column of a mod list) can take minutes to read
	public static List<AutomationElement> InFrontOf(nint a_main, IReadOnlyCollection<int> a_pids) =>
		Wine.Here ? [.. Native.TopWindowsOf(a_pids).Where(h => h != a_main).Select(FromHandle).OfType<AutomationElement>()] :
		FromHandle(a_main) is { } e ? All(e, ControlType.Window) : [];

	public static AutomationElement? WaitWindow(Func<IReadOnlyCollection<int>> a_pids, Func<string, bool> a_title, TimeSpan a_timeout,
		CancellationToken a_ct, Func<bool>? a_gone = null)
	{
		// a_gone: has the program whose window it is ended? Then nothing more is waited for
		var waited = AwakeClock.Begin();
		while (waited.Elapsed < a_timeout) {
			a_ct.ThrowIfCancellationRequested();
			if (a_gone?.Invoke() == true) {
				return null;
			}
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
