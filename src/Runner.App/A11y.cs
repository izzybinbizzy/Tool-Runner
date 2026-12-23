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

	public static void Say(UIElement a_anchor, string? a_text, bool a_important = false)
	{
		if (string.IsNullOrWhiteSpace(a_text)) {
			return;
		}
		// a long message keeps its start and its end (what to do comes last - a list of files sits in the middle)
		var text = a_text.Length > 600 ? a_text[..400] + " ... " + a_text[^190..] : a_text;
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
	public static string StepStatus(bool a_on, bool a_leftOut, StepState? a_state, string a_elapsed, string a_usual, string a_note, bool a_usesOld = false, string a_needs = "")
	{
		var parts = new List<string>();
		if (!a_on) {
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
