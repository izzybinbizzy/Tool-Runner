// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace ToolRunner.App;

// One of the window's panels in a window of its own: History, Settings, Themes, the log. It belongs to the main window (it
// stays above it and closes with it), can be sized and moved, and the main window stays usable beside it - a run can be
// watched with History or the log open on a second screen. Its size is remembered for the next time.
public sealed class PanelWindow : Window
{
	readonly string _key;
	readonly ContentControl _body = new() { Focusable = false };
	readonly TextBlock _head;
	readonly TextBlock _said = new() { TextWrapping = TextWrapping.Wrap };
	readonly Border _strip = new() { Padding = new Thickness(10, 6, 10, 6), Margin = new Thickness(0, 12, 0, 0), Visibility = Visibility.Collapsed };

	public const double Least = 420;

	// a_key: the name its size is kept under. a_title: its heading, in capitals as the window's other headings
	public PanelWindow(Window a_owner, string a_key, string a_title, double a_width, double a_height)
	{
		_key = a_key;
		Owner = a_owner;
		ShowInTaskbar = false;
		ResizeMode = ResizeMode.CanResize;
		var room = Screens.WorkArea(a_owner);
		MinWidth = Math.Min(Least, room.Width);
		MinHeight = Math.Min(320, room.Height);
		Width = UiState.Fit(UiState.Number(a_key + ".width"), a_width, MinWidth, room.Width);
		Height = UiState.Fit(UiState.Number(a_key + ".height"), a_height, MinHeight, room.Height);
		WindowStartupLocation = WindowStartupLocation.CenterOwner;
		// the theme's own values as live references: a theme picked while it is open repaints it too
		SetResourceReference(BackgroundProperty, "Panel");
		SetResourceReference(ForegroundProperty, "Text");
		SetResourceReference(FontFamilyProperty, "UiFont");
		SetResourceReference(FontSizeProperty, "SizeBody");
		if (a_owner.Icon is { } icon) {
			Icon = icon;
		}
		// the off-screen pictures: drawn where nobody sees it, never in front
		if (App.Headless) {
			ShowActivated = false;
			WindowStartupLocation = WindowStartupLocation.Manual;
			Left = -30000;
			Top = -30000;
		}
		_head = new TextBlock { Style = (Style)a_owner.FindResource("H1") };
		var close = new Button { Content = "Close", Style = (Style)a_owner.FindResource("Ghost"), ToolTip = "Esc" };
		close.Click += (_, _) => Close();
		var top = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
		DockPanel.SetDock(close, Dock.Right);
		top.Children.Add(close);
		top.Children.Add(_head);
		var dock = new DockPanel { Margin = new Thickness(20) };
		DockPanel.SetDock(top, Dock.Top);
		dock.Children.Add(top);
		_strip.Child = _said;
		_strip.SetResourceReference(Border.BackgroundProperty, "Panel2");
		DockPanel.SetDock(_strip, Dock.Bottom);
		dock.Children.Add(_strip);
		dock.Children.Add(_body);
		var root = new Border { Child = dock };
		root.SetResourceReference(Border.BackgroundProperty, "Panel");
		Content = root;
		Head(a_title);
		PreviewKeyDown += (_, e) => {
			if (e.Key == Key.Escape) {
				e.Handled = true;
				Close();
			}
		};
		Closed += (_, _) => {
			if (WindowState == WindowState.Normal) {
				UiState.Set(_key + ".width", ActualWidth);
				UiState.Set(_key + ".height", ActualHeight);
			}
		};
	}

	// What the program says while this window is the one in front stands here as well. The main window's line lies behind it: a
	// button of History that could not do its work answered where nobody looked, and seemed to do nothing
	// (in front: the last of the program's windows the player was in. A question it asked counts as itself, and a look at
	// another program changes nothing)
	public void Hears(MainViewModel a_vm)
	{
		Activated += (_, _) => s_front = this;
		var owner = Owner;
		owner.Activated += OwnerInFront;
		void Say()
		{
			var here = s_front == this && a_vm.Message != "";
			_said.Text = here ? a_vm.Message : "";
			if (here && new KindToBrush().Convert(a_vm.MessageKind, typeof(System.Windows.Media.Brush), null!, System.Globalization.CultureInfo.InvariantCulture) is System.Windows.Media.Brush brush) {
				_said.Foreground = brush;
			}
			_strip.Visibility = here ? Visibility.Visible : Visibility.Collapsed;
		}
		a_vm.Said += Say;
		Closed += (_, _) => {
			a_vm.Said -= Say;
			owner.Activated -= OwnerInFront;
			if (s_front == this) {
				s_front = null;
			}
		};
	}

	static PanelWindow? s_front;

	static void OwnerInFront(object? a_s, EventArgs a_e) => s_front = null;

	// what stands in that line now (the offline tests read it)
	public string Heard => _strip.Visibility == Visibility.Visible ? _said.Text : "";

	public FrameworkElement? Body
	{
		get => _body.Content as FrameworkElement;
		set => _body.Content = value;
	}

	// Both in the window's language, here: a heading changed after the window opened (another view, the settings drawn again)
	// is past the walk that translates a window as it loads
	public void Head(string a_title)
	{
		_head.Text = WindowWords.Word(a_title);
		Title = WindowWords.Word(Plain(a_title));
		System.Windows.Automation.AutomationProperties.SetName(this, Title);
	}

	// the title bar in plain case: "HISTORY" -> "History" (a word with a digit in it stays whole)
	public static string Plain(string a_heading) =>
		string.Join(' ', a_heading.Split(' ').Select(w => w.Length < 2 || w.Any(char.IsDigit) ? w : w[..1] + w[1..].ToLowerInvariant()));

	// the keyboard into the panel: what a_first focuses, else the first control in its own content, else its Close button. Tried
	// again when the window is activated, in case it was not yet when this ran
	public void TakeKeyboard(Action? a_first = null)
	{
		// (never for the off-screen pictures: a keyboard focus asks Windows for its own focus, which activates the window)
		if (App.Headless) {
			return;
		}
		void Take()
		{
			a_first?.Invoke();
			// (a window that opens takes the keyboard itself, so "focus within" is already true: only a control of the panel's
			// counts)
			if ((!IsKeyboardFocusWithin || IsKeyboardFocused) && (FirstStop(_body) ?? FirstStop(this)) is { } first) {
				Keyboard.Focus(first);
			}
		}
		Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input, Take);
		if (!IsActive) {
			void Once(object? a_s, EventArgs a_e)
			{
				Activated -= Once;
				Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input, Take);
			}
			Activated += Once;
		}
	}

	// the first control in a_root that Tab stops on: focusable, switched on and shown (in the order the content is laid out)
	public static IInputElement? FirstStop(DependencyObject a_root)
	{
		for (var i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(a_root); ++i) {
			var c = System.Windows.Media.VisualTreeHelper.GetChild(a_root, i);
			if (c is UIElement { Focusable: true, IsEnabled: true, IsVisible: true } u && KeyboardNavigation.GetIsTabStop(u)) {
				return u;
			}
			if (FirstStop(c) is { } inner) {
				return inner;
			}
		}
		return null;
	}
}
