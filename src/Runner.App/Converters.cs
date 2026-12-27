// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;

namespace ToolRunner.App;

// shown when the value has something in it (text, a count above 0, an object)
public sealed class NotEmptyToVisibility : IValueConverter
{
	public object Convert(object? a_v, Type a_t, object? a_p, CultureInfo a_c) => a_v switch {
		null => Visibility.Collapsed,
		string s => s.Length > 0 ? Visibility.Visible : Visibility.Collapsed,
		int i => i > 0 ? Visibility.Visible : Visibility.Collapsed,
		bool b => b ? Visibility.Visible : Visibility.Collapsed,
		_ => Visibility.Visible,
	};

	public object ConvertBack(object? a_v, Type a_t, object? a_p, CultureInfo a_c) => throw new NotSupportedException();
}

// shown when the count is 0 (an empty list's hint)
public sealed class ZeroToVisibility : IValueConverter
{
	public object Convert(object? a_v, Type a_t, object? a_p, CultureInfo a_c) => a_v is 0 ? Visibility.Visible : Visibility.Collapsed;

	public object ConvertBack(object? a_v, Type a_t, object? a_p, CultureInfo a_c) => throw new NotSupportedException();
}

// true while the count is above 0 (a button that needs something in the list)
public sealed class AboveZero : IValueConverter
{
	public object Convert(object? a_v, Type a_t, object? a_p, CultureInfo a_c) => a_v is > 0;

	public object ConvertBack(object? a_v, Type a_t, object? a_p, CultureInfo a_c) => throw new NotSupportedException();
}

public sealed class InvertBool : IValueConverter
{
	public object Convert(object? a_v, Type a_t, object? a_p, CultureInfo a_c) => a_v is not true;
	public object ConvertBack(object? a_v, Type a_t, object? a_p, CultureInfo a_c) => a_v is not true;
}

// shown while the value is not true
public sealed class HideWhenTrue : IValueConverter
{
	public object Convert(object? a_v, Type a_t, object? a_p, CultureInfo a_c) => a_v is true ? Visibility.Collapsed : Visibility.Visible;
	public object ConvertBack(object? a_v, Type a_t, object? a_p, CultureInfo a_c) => throw new NotSupportedException();
}

// how the run stands -> the ring's color
public sealed class KindToRing : IValueConverter
{
	public object Convert(object? a_v, Type a_t, object? a_p, CultureInfo a_c) => Brushes2.Get((a_v as string) switch {
		"good" => "Good",
		"bad" => "Bad",
		"warn" => "Warn",
		_ => "Accent",
	});

	public object ConvertBack(object? a_v, Type a_t, object? a_p, CultureInfo a_c) => throw new NotSupportedException();
}

static class Brushes2
{
	// the theme's brush as it is this moment: for a box that is answered before a theme can change under it
	public static Brush Get(string a_key) => (Brush)Application.Current.Resources[a_key];

	// a theme's value as a live reference: a theme picked while the element shows repaints it (a theme puts new brushes in
	// place of the old ones, so one taken with Get keeps the look that was in use when it was taken)
	public static T Live<T>(this T a_element, DependencyProperty a_property, string a_key) where T : FrameworkElement
	{
		a_element.SetResourceReference(a_property, a_key);
		return a_element;
	}
}

public static class Switches
{
	// what a check box does when it changes, however it was changed: a click, Space, or a screen reader's toggle - which switches
	// it without a Click
	public static System.Windows.Controls.CheckBox OnSwitch(this System.Windows.Controls.CheckBox a_box, Action a_do)
	{
		a_box.Checked += (_, _) => a_do();
		a_box.Unchecked += (_, _) => a_do();
		return a_box;
	}
}

// A check box in a list whose rows are heard by their Click (a value set by the program itself is none). A screen reader's toggle switches a
// plain one without a Click: a step switched off that way looked off, and the setup still ran it. Here it is a click like any other
public sealed class ClickedBox : System.Windows.Controls.CheckBox
{
	protected override System.Windows.Automation.Peers.AutomationPeer OnCreateAutomationPeer() => new Peer(this);

	sealed class Peer(ClickedBox a_box) : System.Windows.Automation.Peers.CheckBoxAutomationPeer(a_box), System.Windows.Automation.Provider.IToggleProvider
	{
		void System.Windows.Automation.Provider.IToggleProvider.Toggle()
		{
			if (!IsEnabled()) {
				throw new System.Windows.Automation.ElementNotEnabledException();
			}
			a_box.OnClick();
		}

		System.Windows.Automation.ToggleState System.Windows.Automation.Provider.IToggleProvider.ToggleState =>
			a_box.IsChecked == true ? System.Windows.Automation.ToggleState.On : System.Windows.Automation.ToggleState.Off;
	}
}

// "good" / "bad" / "warn" -> its color
public sealed class KindToBrush : IValueConverter
{
	public object Convert(object? a_v, Type a_t, object? a_p, CultureInfo a_c) => (a_v as string) switch {
		"good" => Brushes2.Get("Good"),
		"bad" => Brushes2.Get("Bad"),
		"warn" => Brushes2.Get("Warn"),
		"muted" => Brushes2.Get("Muted"),
		"accent" => Brushes2.Get("AccentLight"),
		_ => Brushes2.Get("Text"),
	};

	public object ConvertBack(object? a_v, Type a_t, object? a_p, CultureInfo a_c) => throw new NotSupportedException();
}

// a step's state, or a yes / no (with the parameter's color for yes), -> its color
public sealed class StateToBrush : IValueConverter
{
	public object Convert(object? a_v, Type a_t, object? a_p, CultureInfo a_c) => a_v switch {
		bool b => b ? Brushes2.Get(a_p as string == "bad" ? "Bad" : "Warn") : Brushes2.Get("Muted"),
		StepState.Running => Brushes2.Get("AccentLight"),
		StepState.Done => Brushes2.Get("Good"),
		StepState.Failed => Brushes2.Get("Bad"),
		StepState.Stopped => Brushes2.Get("Warn"),
		_ => Brushes2.Get("Muted"),
	};

	public object ConvertBack(object? a_v, Type a_t, object? a_p, CultureInfo a_c) => throw new NotSupportedException();
}
