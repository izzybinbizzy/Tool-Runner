using System.Windows;
using System.Windows.Controls;

namespace ToolRunner.App;

// cards side by side, two to a row where the room allows it, one under the other where it does not; a row is as tall as its taller card
public sealed class CardColumns : Panel
{
	const double Gap = 12, Narrowest = 250;

	static int Columns(double a_width) => a_width >= 2 * Narrowest + Gap ? 2 : 1;

	protected override Size MeasureOverride(Size a_room)
	{
		var columns = Columns(a_room.Width);
		var wide = double.IsInfinity(a_room.Width) ? a_room.Width : Math.Max(0, (a_room.Width - (columns - 1) * Gap) / columns);
		var (high, row, widest) = (0.0, 0.0, 0.0);
		for (var i = 0; i < InternalChildren.Count; ++i) {
			InternalChildren[i].Measure(new Size(wide, double.PositiveInfinity));
			row = Math.Max(row, InternalChildren[i].DesiredSize.Height);
			widest = Math.Max(widest, InternalChildren[i].DesiredSize.Width);
			if (i % columns == columns - 1 || i == InternalChildren.Count - 1) {
				high += row + (high > 0 ? Gap : 0);
				row = 0;
			}
		}
		return new Size(double.IsInfinity(a_room.Width) ? columns * widest + (columns - 1) * Gap : a_room.Width, high);
	}

	protected override Size ArrangeOverride(Size a_size)
	{
		var columns = Columns(a_size.Width);
		var wide = Math.Max(0, (a_size.Width - (columns - 1) * Gap) / columns);
		var y = 0.0;
		for (var i = 0; i < InternalChildren.Count; i += columns) {
			var row = InternalChildren.Cast<UIElement>().Skip(i).Take(columns).ToList();
			var high = row.Max(c => c.DesiredSize.Height);
			for (var c = 0; c < row.Count; ++c) {
				row[c].Arrange(new Rect(c * (wide + Gap), y, wide, high));
			}
			y += high + Gap;
		}
		return a_size;
	}
}
