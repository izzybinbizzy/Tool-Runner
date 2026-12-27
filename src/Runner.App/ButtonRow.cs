// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
using System.Windows;
using System.Windows.Controls;

namespace ToolRunner.App;

// Buttons side by side, and on a second line where their words need more room than there is (large text, a language of long words):
// a plain row goes on past the window's edge, and its last button can neither be read nor pressed
public sealed class ButtonRow : WrapPanel
{
	// the room between two lines: held below each button, and taken off below the row, so one line stands where a plain row did
	const double Between = 8;

	public ButtonRow(Thickness a_margin) => Margin = new Thickness(a_margin.Left, a_margin.Top, a_margin.Right, a_margin.Bottom - Between);

	protected override void OnVisualChildrenChanged(DependencyObject a_added, DependencyObject a_removed)
	{
		base.OnVisualChildrenChanged(a_added, a_removed);
		if (a_added is FrameworkElement f) {
			f.Margin = new Thickness(f.Margin.Left, f.Margin.Top, f.Margin.Right, f.Margin.Bottom + Between);
		}
	}
}
