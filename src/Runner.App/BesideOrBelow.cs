// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
using System.Windows;
using System.Windows.Controls;

namespace ToolRunner.App;

// A button at the right and the words that belong to it: beside it while there is room for a line of them, else above it. Beside a
// long button (large text, a wide font, a language of long words) the words are left a few letters a line, and a hint of two lines
// grows so tall that the step list above it has no room. First child: the words; second: the button
public sealed class BesideOrBelow : Panel
{
	// the least room for the words beside the button, in letters
	const double Letters = 14;

	bool _below;

	protected override Size MeasureOverride(Size a_room)
	{
		if (InternalChildren is not [var words, var button]) {
			return default;
		}
		button.Measure(a_room);
		var left = a_room.Width - button.DesiredSize.Width;
		_below = left < Letters * System.Windows.Documents.TextElement.GetFontSize(words);
		words.Measure(new Size(Math.Max(0, _below ? a_room.Width : left), a_room.Height));
		var (w, b) = (words.DesiredSize, button.DesiredSize);
		return _below ? new Size(Math.Max(w.Width, b.Width), w.Height + b.Height) : new Size(w.Width + b.Width, Math.Max(w.Height, b.Height));
	}

	protected override Size ArrangeOverride(Size a_room)
	{
		if (InternalChildren is [var words, var button]) {
			var b = button.DesiredSize;
			var top = _below ? words.DesiredSize.Height : 0;
			words.Arrange(new Rect(0, 0, _below ? a_room.Width : Math.Max(0, a_room.Width - b.Width), _below ? top : a_room.Height));
			button.Arrange(new Rect(Math.Max(0, a_room.Width - b.Width), top, Math.Min(b.Width, a_room.Width), Math.Max(0, a_room.Height - top)));
		}
		return a_room;
	}
}
