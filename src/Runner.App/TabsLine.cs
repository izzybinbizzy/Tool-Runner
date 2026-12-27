// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
using System.Windows;
using System.Windows.Controls;

namespace ToolRunner.App;

// The stage's line of tabs: its two children, the tabs on the left and what belongs to the shown tab on the right. Where the line
// is too short for both - a small window, a long language, a bigger text - the second goes under the first, still on the right
public sealed class TabsLine : Panel
{
	const double Gap = 8;

	// how it was measured is how it is arranged: the width may come a rounding smaller the second time
	bool _one = true;

	UIElement? At(int a_place) => a_place < InternalChildren.Count ? InternalChildren[a_place] : null;

	public static bool OneLine(double a_tabs, double a_tools, double a_room) => a_tools <= 0 || a_tabs + Gap + a_tools <= a_room;

	protected override Size MeasureOverride(Size a_room)
	{
		foreach (UIElement child in InternalChildren) {
			child.Measure(new Size(a_room.Width, double.PositiveInfinity));
		}
		var (tabs, tools) = (At(0)?.DesiredSize ?? default, At(1)?.DesiredSize ?? default);
		_one = OneLine(tabs.Width, tools.Width, a_room.Width);
		return _one ? new Size(tabs.Width + (tools.Width > 0 ? Gap + tools.Width : 0), Math.Max(tabs.Height, tools.Height))
			: new Size(Math.Max(tabs.Width, tools.Width), tabs.Height + tools.Height);
	}

	protected override Size ArrangeOverride(Size a_size)
	{
		var (tabs, tools) = (At(0)?.DesiredSize ?? default, At(1)?.DesiredSize ?? default);
		At(0)?.Arrange(new Rect(0, _one ? Math.Max(0, a_size.Height - tabs.Height) : 0, Math.Min(tabs.Width, a_size.Width), tabs.Height));
		At(1)?.Arrange(new Rect(Math.Max(0, a_size.Width - tools.Width), _one ? 0 : tabs.Height, Math.Min(tools.Width, a_size.Width), tools.Height));
		return a_size;
	}
}
