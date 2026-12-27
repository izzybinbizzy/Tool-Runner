// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Input;

namespace ToolRunner.App;

// Screen readers: what changes on its own - a message, the step that runs, a
// guided step waiting, the verdict - is said through UI Automation's notification event, which Narrator, NVDA and JAWS read
// out. WPF's LiveSetting alone says nothing: the program has to raise the event itself.
public static class A11y
{
	// the offline tests read what would have been said (null = say it)
	public static Action<string, bool>? Heard { get; set; }

	// The order Tab goes through the parts of a panel, as they are read. A dock panel takes what is docked first, and the part that
	// fills it last:
	public static void TabOrder(DependencyObject a_panel, params DependencyObject[] a_parts)
	{
		KeyboardNavigation.SetTabNavigation(a_panel, KeyboardNavigationMode.Local);
		for (var i = 0; i < a_parts.Length; ++i) {
			KeyboardNavigation.SetTabIndex(a_parts[i], i);
			// (a part that only holds others is gone through whole before the next one)
			if (a_parts[i] is System.Windows.Controls.Panel or System.Windows.Controls.ScrollViewer or System.Windows.Controls.Decorator) {
				KeyboardNavigation.SetTabNavigation(a_parts[i], KeyboardNavigationMode.Local);
			}
		}
	}

	// A scroll bar's own buttons (a page each way) carry no name in the theme's template, so a screen reader met each as "button":
	// every one is named by the command it gives once its scroll bar is laid out. (Loaded is no hook for them: WPF hands Loaded only
	// to parts of the tree that have a handler of their own, and a class handler is none - the buttons were never named that way)
	public static void NameScrollButtons() =>
		EventManager.RegisterClassHandler(typeof(System.Windows.Controls.Primitives.ScrollBar), FrameworkElement.SizeChangedEvent, new SizeChangedEventHandler((a_s, _) => {
			if (a_s is DependencyObject bar) {
				NameIn(bar);
			}
		}));

	// A window of the program that closes while it has the keyboard hands it back to the window it belongs to. Windows gives the
	// activation to the next window it finds, which is not always the owner: the keyboard is then in no control of the program, and
	// a keyboard or screen-reader player is left nowhere
	public static void HandFocusBackOnClose() =>
		EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent, new RoutedEventHandler((a_s, _) => {
			if (a_s is not Window { Owner: not null } w) {
				return;
			}
			var had = false;
			w.Closing += (_, _) => had = w.IsActive;
			w.Closed += (_, _) => {
				if (!had || w.Owner is not { } owner) {
					return;
				}
				// looked at once the close has settled: a window the closing one opened as it went (the command box's "Log in a
				// separate window", Themes) keeps the keyboard; only when no window of the program has it does the owner take it
				owner.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, () => {
					if (Application.Current?.Windows.OfType<Window>().Any(x => x.IsActive) != true && owner is { IsVisible: true, WindowState: not WindowState.Minimized }) {
						owner.Activate();
					}
				});
			};
		}));

	static void NameIn(DependencyObject a_v)
	{
		if (a_v is System.Windows.Controls.Primitives.RepeatButton b && string.IsNullOrEmpty(AutomationProperties.GetName(b)) && ScrollButtonName(b.Command) is { } name) {
			AutomationProperties.SetName(b, WindowWords.Plain(name));
		}
		for (var i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(a_v); ++i) {
			NameIn(System.Windows.Media.VisualTreeHelper.GetChild(a_v, i));
		}
	}

	// null: no command of a scroll bar
	static string? ScrollButtonName(ICommand? a_command)
	{
		var c = a_command;
		return c == System.Windows.Controls.Primitives.ScrollBar.LineUpCommand ? WindowWords.Word("Line up") :
			c == System.Windows.Controls.Primitives.ScrollBar.LineDownCommand ? WindowWords.Word("Line down") :
			c == System.Windows.Controls.Primitives.ScrollBar.PageUpCommand ? WindowWords.Word("Page up") :
			c == System.Windows.Controls.Primitives.ScrollBar.PageDownCommand ? WindowWords.Word("Page down") :
			c == System.Windows.Controls.Primitives.ScrollBar.LineLeftCommand ? WindowWords.Word("Line left") :
			c == System.Windows.Controls.Primitives.ScrollBar.LineRightCommand ? WindowWords.Word("Line right") :
			c == System.Windows.Controls.Primitives.ScrollBar.PageLeftCommand ? WindowWords.Word("Page left") :
			c == System.Windows.Controls.Primitives.ScrollBar.PageRightCommand ? WindowWords.Word("Page right") : null;
	}

	public static void Say(UIElement a_anchor, string? a_text, bool a_important = false)
	{
		if (string.IsNullOrWhiteSpace(a_text)) {
			return;
		}
		// a long message keeps its start and its end (what to do comes last - a list of files sits in the middle)
		var plain = WindowWords.Plain(a_text);
		var text = plain.Length > 600 ? plain[..400] + " ... " + plain[^190..] : plain;
		if (Heard != null) {
			Heard(text, a_important);
			return;
		}
		try {
			var peer = UIElementAutomationPeer.FromElement(a_anchor) ?? UIElementAutomationPeer.CreatePeerForElement(a_anchor);
			peer?.RaiseNotificationEvent(AutomationNotificationKind.Other,
				a_important ? AutomationNotificationProcessing.ImportantMostRecent : AutomationNotificationProcessing.MostRecent,
				text, a_important ? "Tool Runner alert" : "Tool Runner status");
		} catch (Exception e) when (e is InvalidOperationException or ElementNotAvailableException or ArgumentException) {
			// nothing listens, or the element went away: nothing to say it to
		}
	}

	// The keyboard never falls out of a window. A button switched off while its work goes on drops it, and with it on nothing the
	// window heard no key at all - Esc and every shortcut were dead until something was clicked (History after an undo). The window
	// itself takes it then, and the button has it back when it is switched on again and nothing else took it meanwhile
	public static void KeepTheKeyboard()
	{
		EventManager.RegisterClassHandler(typeof(Window), Keyboard.LostKeyboardFocusEvent, new KeyboardFocusChangedEventHandler((a_s, a_e) => {
			var w = (Window)a_s;
			if (a_e.NewFocus != null) {
				return;
			}
			if (a_e.OldFocus is UIElement { IsEnabled: false } off) {
				void Back(object a_b, DependencyPropertyChangedEventArgs a_on)
				{
					off.IsEnabledChanged -= Back;
					if (w.IsActive && (Keyboard.FocusedElement == null || Keyboard.FocusedElement == w)) {
						off.Focus();
					}
				}
				off.IsEnabledChanged += Back;
			}
			Catch(w);
		}), true);
		EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent, new RoutedEventHandler((a_s, _) => {
			var w = (Window)a_s;
			w.Activated -= Woken;
			w.Activated += Woken;
		}));
	}

	static void Woken(object? a_s, EventArgs a_e) => Catch((Window)a_s!);

	static void Catch(Window a_w) => a_w.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input, () => {
		if (a_w.IsActive && Keyboard.FocusedElement == null) {
			Keyboard.Focus(a_w);
		}
	});

	// a whole step in one sentence, for the step list's screen-reader status (its glyph and color say it to the eye)
	public static string StepStatus(bool a_on, bool a_leftOut, StepState? a_state, string a_elapsed, string a_usual, string a_note, bool a_usesOld = false, string a_needs = "", bool a_hidden = false)
	{
		var parts = new List<string>();
		if (a_hidden) {
			parts.Add(WindowWords.Word("hidden"));
		} else if (!a_on) {
			parts.Add(WindowWords.Word("switched off"));
		} else if (a_leftOut) {
			parts.Add(WindowWords.Word("left out for a new game"));
		} else if (a_usesOld) {
			parts.Add(WindowWords.Word("not run, its old output is used"));
		}
		parts.Add(a_state switch {
			StepState.Running => a_elapsed == "" ? WindowWords.Word("running") : WindowWords.Format("running for {0}", a_elapsed),
			StepState.Done => a_elapsed == "" ? WindowWords.Word("done") : WindowWords.Format("done in {0}", a_elapsed),
			StepState.Failed => WindowWords.Word("failed"),
			StepState.Stopped => WindowWords.Word("stopped"),
			StepState.Skipped => WindowWords.Word("skipped"),
			StepState.Pending => WindowWords.Word("waiting its turn"),
			_ => a_usual == "" ? "" : WindowWords.Format("usually takes {0}", a_usual),
		});
		if (a_note != "") {
			parts.Add(a_note);
		}
		if (a_needs != "") {
			parts.Add(a_needs);
		}
		return string.Join(", ", parts.Where(p => p != ""));
	}
}
