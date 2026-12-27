// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
using System.Windows;
using System.Windows.Controls;

namespace ToolRunner.App;

// The window's stage: the run's card, the tabs' line, what the picked tab shows - its three children, top to bottom. The tabs'
// line is as tall as it needs and never the part that gives way. The card takes what it needs of the rest (what it holds beyond
// that scrolls), but leaves the tab a least height where the column is tall enough to give both some room.
public sealed class CardsOverLog : Panel
{
	const double TabLeast = 130;

	UIElement? At(int a_place) => a_place < InternalChildren.Count ? InternalChildren[a_place] : null;

	// the most the card may take of what the tabs' line leaves
	public static double CardMost(double a_rest) => Math.Max(a_rest - TabLeast, a_rest * 0.6);

	protected override Size MeasureOverride(Size a_room)
	{
		var (cards, head, log) = (At(0), At(1), At(2));
		head?.Measure(new Size(a_room.Width, double.PositiveInfinity));
		var headHigh = head?.DesiredSize.Height ?? 0;
		var rest = Math.Max(0, a_room.Height - headHigh);
		cards?.Measure(new Size(a_room.Width, CardMost(rest)));
		var cardsHigh = cards?.DesiredSize.Height ?? 0;
		log?.Measure(new Size(a_room.Width, Math.Max(0, rest - cardsHigh)));
		var wide = Math.Max(cards?.DesiredSize.Width ?? 0, Math.Max(head?.DesiredSize.Width ?? 0, log?.DesiredSize.Width ?? 0));
		var high = headHigh + cardsHigh + (log?.DesiredSize.Height ?? 0);
		return new Size(Math.Min(wide, a_room.Width), Math.Min(high, a_room.Height));
	}

	protected override Size ArrangeOverride(Size a_size)
	{
		var (cards, head, log) = (At(0), At(1), At(2));
		var headHigh = Math.Min(head?.DesiredSize.Height ?? 0, a_size.Height);
		var rest = a_size.Height - headHigh;
		var cardsHigh = Math.Min(cards?.DesiredSize.Height ?? 0, CardMost(rest));
		cards?.Arrange(new Rect(0, 0, a_size.Width, cardsHigh));
		head?.Arrange(new Rect(0, cardsHigh, a_size.Width, headHigh));
		log?.Arrange(new Rect(0, cardsHigh + headHigh, a_size.Width, rest - cardsHigh));
		return a_size;
	}
}
