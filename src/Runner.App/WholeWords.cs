// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace ToolRunner.App;

// The words of a narrow button on as many lines as they need, and never parted inside a word: WPF breaks one that is longer than its line
// wherever the line ends ("Einstellung-en" with large text). With such a word the button is as wide as the word
public sealed class WholeWords : Decorator
{
	// the width at which the words go on to the next line
	public double Most { get; set; }

	protected override Size MeasureOverride(Size a_constraint)
	{
		if (Child == null) {
			return default;
		}
		var said = ((TemplatedParent as ContentControl)?.Content as string ?? "").Replace("_", "", StringComparison.Ordinal);
		var font = new Typeface(TextElement.GetFontFamily(this), TextElement.GetFontStyle(this), TextElement.GetFontWeight(this), TextElement.GetFontStretch(this));
		var longest = said.Split(' ').Max(w => new FormattedText(w, System.Globalization.CultureInfo.CurrentUICulture, FlowDirection, font, TextElement.GetFontSize(this), Brushes.Black,
			VisualTreeHelper.GetDpi(this).PixelsPerDip).Width);
		Child.Measure(new Size(Math.Min(a_constraint.Width, Math.Max(Most, Math.Ceiling(longest) + 1)), a_constraint.Height));
		return Child.DesiredSize;
	}
}
