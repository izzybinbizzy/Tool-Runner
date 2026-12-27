// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace ToolRunner.App;

// The marks the window writes - a tick, a cross, an arrow, a square, a dot - are in few fonts, and WPF looks for a letter its font lacks only in fonts
// that Windows has. On Linux each was an empty box: there the program's own drawing of a mark is used, for the mark alone. (Standing behind
// the window's fonts as one more of them, it took every letter where "Segoe UI" is missing, and drew none)
public static class Marks
{
	// the resource that names the font (App.Symbols makes it, on Linux alone)
	public const string Font = "MarkFont";

	const string Drawn = "\u2714\u2716\u25CF\u25A0\u25B6";

	// a text block's text, each mark in it in that font
	public static readonly DependencyProperty TextProperty = DependencyProperty.RegisterAttached("Text", typeof(string), typeof(Marks),
		new PropertyMetadata("", (a_o, a_e) => Show((TextBlock)a_o, a_e.NewValue as string ?? "")));

	public static string GetText(DependencyObject a_of) => (string)a_of.GetValue(TextProperty);
	public static void SetText(DependencyObject a_of, string a_text) => a_of.SetValue(TextProperty, a_text);

	static void Show(TextBlock a_in, string a_text)
	{
		if (a_in.TryFindResource(Font) is not FontFamily own || !a_text.Any(c => Drawn.Contains(c, StringComparison.Ordinal))) {
			a_in.Text = a_text;
			return;
		}
		a_in.Inlines.Clear();
		var from = 0;
		for (var i = 0; i < a_text.Length; ++i) {
			if (Drawn.Contains(a_text[i], StringComparison.Ordinal)) {
				if (i > from) {
					a_in.Inlines.Add(new Run(a_text[from..i]));
				}
				a_in.Inlines.Add(new Run(a_text[i].ToString()) { FontFamily = own });
				from = i + 1;
			}
		}
		if (from < a_text.Length) {
			a_in.Inlines.Add(new Run(a_text[from..]));
		}
	}
}
