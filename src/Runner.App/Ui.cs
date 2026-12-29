// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
using System.Windows;
using System.Windows.Controls;

namespace ToolRunner.App;

// What the boxes made in code are made of, each in the window's look
public static class Ui
{
	public static Style Style(string a_name) => (Style)Application.Current.FindResource(a_name);

	// A box over a window, its sizes held to the screen (a least size above the screen's would win over the size it is given). With no height
	// it is as tall as what it holds
	public static Window Box(Window a_owner, string a_title, double a_width, double a_leastWidth, double a_height = 0, double a_leastHeight = 0)
	{
		var room = Screens.WorkArea(a_owner);
		var w = new Window {
			Owner = a_owner, Title = a_title, Width = Math.Min(a_width, room.Width), MinWidth = UiState.Least(a_leastWidth, room.Width), MinHeight = UiState.Least(a_leastHeight, room.Height),
			Background = Brushes2.Get("Panel"), Foreground = Brushes2.Get("Text"), WindowStartupLocation = WindowStartupLocation.CenterOwner, ResizeMode = ResizeMode.CanResize, ShowInTaskbar = false,
			FontFamily = (System.Windows.Media.FontFamily)a_owner.FindResource("UiFont"), FontSize = (double)a_owner.FindResource("SizeBody"),
		};
		if (a_height > 0) {
			w.Height = Math.Min(a_height, room.Height);
		} else {
			w.SizeToContent = SizeToContent.Height;
		}
		return w;
	}

	public static TextBlock Heading(string a_text, double a_below) =>
		new() { Text = a_text, Style = Style("H1"), Margin = new Thickness(0, 0, 0, a_below), FontSize = (double)Application.Current.FindResource("SizeHeading1") };
}
