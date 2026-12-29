// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using ToolRunner;

namespace ToolRunner.Tests;

// Every window of the program looked over as it is drawn for its pictures: "--snapshot <folder> [--theme <name>] [--language <name>] [--text <size>]", the
// program's own words for it (its window reads them off the command line). What
// a person who cannot see the screen, who sees little contrast, or who reads a longer language than English would run into:
//   unnamed   a control the keyboard reaches that a screen reader has no name for
//   faint     a text with less contrast to what is behind it than WCAG AA asks (4.5 to 1; 3 to 1 for a large one)
//   cut       a text that has less room than it needs, with nothing (dots, a tip) that says so
//   beyond    a text or a control that reaches past what it stands in, sideways, where nothing scrolls to it
//   over      two texts drawn over each other
//   box       a letter its font has no drawing for: an empty box, or nothing at all
//   parted    a word longer than its line, which WPF breaks wherever the line ends
//   thin      a text a few letters wide and many lines high, which takes the room of everything beside it
//   unreached a control the Tab key never comes to, from the window's first one round to it again
//   small     a control to click that is smaller than 24 x 24 (WCAG 2.2, target size)
public static partial class Program
{
	static int LookOver(string[] a_args)
	{
		var found = new SortedDictionary<string, (int Times, string First)>(StringComparer.Ordinal);
		var (windows, texts, controls, tabs) = (0, 0, 0, 0);
		void Say(string a_what, string a_where) => found[a_what] = found.TryGetValue(a_what, out var had) ? (had.Times + 1, had.First) : (1, a_where);
		ToolRunner.App.Pictures.Drawn = (w, name) => {
			++windows;
			var places = new List<(Rect At, string Words, TextBlock Block)>();
			var root = (FrameworkElement)w.Content;
			var reached = TabRound(w);
			tabs += reached.Count;
			foreach (var e in Visuals(w).OfType<FrameworkElement>().Where(e => e.IsVisible && e.ActualWidth > 0 && e.ActualHeight > 0)) {
				if (e is Control { Focusable: true } c && KeyboardStop(c)) {
					++controls;
					// (a list is one stop, and the arrow keys go through its rows; what stands in a row is reached from it)
					if (reached.Count > 0 && !reached.Contains(c) && c is not (ListBoxItem or RadioButton) && !InARow(c)) {
						Say($"unreached {Spot(c)}", name);
					}
					if (Beyond(c, root) is { } past) {
						Say($"beyond   {past}  {Spot(c)}", name);
					}
					if (string.IsNullOrWhiteSpace(UIElementAutomationPeer.CreatePeerForElement(c)?.GetName())) {
						Say($"unnamed  {Spot(c)}", name);
					}
					if (c is ButtonBase or ComboBox or TextBoxBase && c is not DataGridColumnHeader && (c.ActualWidth < 23.5 || c.ActualHeight < 23.5) && c is not RepeatButton) {
						Say($"small    {c.ActualWidth:0} x {c.ActualHeight:0}  {Spot(c)}", name);
					}
				}
				// (a scroll bar's arrows show under the mouse alone)
				if (e is TextBlock t && VisualTreeHelper.GetParent(t) is not Border { TemplatedParent: RepeatButton } && t.Name != "ChevronIcon" && Words(t) is { Length: > 0 } words) {
					++texts;
					var said = words.Length > 60 ? words[..60] + "..." : words;
					if (t.IsEnabled && Contrast(t) is var (ratio, fore, behind) && ratio < (Resting(t) || t.FontSize >= 24 || (t.FontSize >= 18.6 && t.FontWeight.ToOpenTypeWeight() >= 700) ? 3 : 4.5) - 0.05) {
						Say($"faint    {ratio.ToString("0.0", CultureInfo.InvariantCulture)} to 1 ({fore} on {behind})  \"{said}\"  {Spot(t)}", name);
					}
					if (t.TextWrapping != TextWrapping.NoWrap && LongWord(t, words) is { } word) {
						Say($"parted   \"{word}\" in {t.ActualWidth:0}  \"{said}\"  {Spot(t)}", name);
					}
					// (words left so little room that they stand a few letters a line)
					if (t.TextWrapping != TextWrapping.NoWrap && words.Length > 20 && t.ActualWidth < 5 * t.FontSize && t.ActualHeight > 6 * t.FontSize) {
						Say($"thin     {t.ActualWidth:0} wide and {t.ActualHeight:0} high  \"{said}\"  {Spot(t)}", name);
					}
					if (NotDrawn(t) is { Length: > 0 } boxes) {
						Say($"box      {boxes}  \"{said}\"  {Spot(t)}", name);
					}
					if (Beyond(t, root) is { } past && !HasTip(t)) {
						Say($"beyond   {past}  \"{said}\"  {Spot(t)}", name);
					}
					if (Seen(t, root) is { Width: > 1, Height: > 1 } at) {
						foreach (var other in places.Where(o => Rect.Intersect(o.At, at) is { IsEmpty: false, Width: > 2, Height: > 4 })) {
							Say($"over     \"{said}\" and \"{(other.Words.Length > 60 ? other.Words[..60] : other.Words)}\"  {Spot(t)}", name);
						}
						places.Add((at, words, t));
					}
					var clip = LayoutInformation.GetLayoutClip(t)?.Bounds;
					var cut = clip is { } b && (b.Width < t.ActualWidth - 1 || b.Height < t.ActualHeight - 1);
					var dots = t.TextTrimming != TextTrimming.None && t.TextWrapping == TextWrapping.NoWrap && Wide(t, words) > t.ActualWidth + 1.5;
					if ((cut || dots) && !HasTip(t)) {
						Say($"cut      {(dots ? "dots and no tip" : "without a sign")}  \"{said}\"  {Spot(t)}", name);
					}
				}
			}
		};
		// (a setup to draw, where these tests have none yet)
		if (!Directory.Exists(ToolRunner.App.AppPaths.Setups) || Directory.GetFiles(ToolRunner.App.AppPaths.Setups, "*.json").Length == 0) {
			MakeSetup(ToolRunner.App.AppPaths.Data);
		}
		var ended = -1;
		var shown = new Thread(() => ended = ToolRunner.App.Program.Main(a_args));
		shown.SetApartmentState(ApartmentState.STA);
		shown.Start();
		shown.Join();
		// (WPF's own way round the window is not there any more: nothing was looked at, which is no pass)
		if (windows > 0 && tabs == 0) {
			Say("unreached the way of the Tab key could not be asked of WPF", "every window");
		}
		foreach (var (what, (times, first)) in found) {
			Console.WriteLine($"{what}  [{times} x, first in: {first}]");
		}
		Console.WriteLine($"{windows} windows, {controls} controls ({tabs} stops of the Tab key), {texts} texts: {found.Count} to look at; drawing ended with {ended}");
		return ended != 0 ? ended : found.Count == 0 ? 0 : 1;
	}

	static bool KeyboardStop(Control a_c) => a_c is { IsTabStop: true, IsEnabled: true } and not (ScrollViewer or Window or ScrollBar or Thumb or ToolTip);

	static bool InARow(DependencyObject a_e)
	{
		for (var at = VisualTreeHelper.GetParent(a_e); at != null; at = VisualTreeHelper.GetParent(at)) {
			if (at is ListBoxItem) {
				return true;
			}
		}
		return false;
	}

	// every control Tab goes through in this window, as WPF works out the next one (its own method: a window that was never in front has no keyboard)
	static HashSet<DependencyObject> TabRound(Window a_w)
	{
		var round = new HashSet<DependencyObject>();
		var type = typeof(System.Windows.Input.KeyboardNavigation);
		const System.Reflection.BindingFlags any = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;
		var navigation = type.GetProperty("Current", any)?.GetValue(null);
		var next = type.GetMethod("GetNextTab", any, [typeof(DependencyObject), typeof(DependencyObject), typeof(bool)]);
		var group = type.GetMethod("GetGroupParent", any, [typeof(DependencyObject), typeof(bool)]);
		if (navigation == null || next == null || group == null) {
			return round;
		}
		type.GetField("_navigationProperty", any)?.SetValue(navigation, System.Windows.Input.KeyboardNavigation.TabNavigationProperty);
		DependencyObject? at = null;
		for (var i = 0; i < 2000; ++i) {
			at = next.Invoke(navigation, at == null ? [null, a_w, true] : [at, group.Invoke(navigation, [at, true]), false]) as DependencyObject;
			if (at == null || !round.Add(at)) {
				break;
			}
		}
		return round;
	}

	static IEnumerable<DependencyObject> Visuals(DependencyObject a_of)
	{
		for (var i = 0; i < VisualTreeHelper.GetChildrenCount(a_of); ++i) {
			var child = VisualTreeHelper.GetChild(a_of, i);
			yield return child;
			foreach (var x in Visuals(child)) {
				yield return x;
			}
		}
	}

	// the fonts in which some letter of this text came out as "no such letter"
	static string NotDrawn(TextBlock a_t)
	{
		var fonts = new SortedSet<string>(StringComparer.Ordinal);
		void In(Drawing? a_d)
		{
			if (a_d is DrawingGroup group) {
				foreach (var one in group.Children) {
					In(one);
				}
			} else if (a_d is GlyphRunDrawing { GlyphRun: { } run } && run.GlyphIndices.Where((g, i) => g == 0 && run.AdvanceWidths[i] > 0.1).Count() is > 0 and var many) {
				// (one with no width is a joiner nobody sees)
				fonts.Add($"{many} letter(s) not in {run.GlyphTypeface.FamilyNames.Values.FirstOrDefault()}");
			}
		}
		In(VisualTreeHelper.GetDrawing(a_t));
		return string.Join(", ", fonts);
	}

	// the first word that is longer than its line (Chinese and Japanese part between any two signs; a path parts at its strokes)
	static string? LongWord(TextBlock a_t, string a_words)
	{
		static bool OfAWord(char a_c) => a_c is (char)39 or (char)0x2019 or (char)0x2060 || char.IsLetter(a_c) && a_c is < (char)0x2000 or >= (char)0xAC00 and < (char)0xD7B0;
		var from = 0;
		for (var i = 0; i <= a_words.Length; ++i) {
			if (i < a_words.Length && OfAWord(a_words[i])) {
				continue;
			}
			if (i - from >= 5 && Wide(a_t, a_words[from..i]) > a_t.ActualWidth - a_t.Padding.Left - a_t.Padding.Right + 0.5) {
				return a_words[from..i];
			}
			from = i + 1;
		}
		return null;
	}

	// how far something reaches past the nearest part that holds it, sideways (null: it does not)
	static string? Beyond(FrameworkElement a_e, FrameworkElement a_root)
	{
		for (var at = VisualTreeHelper.GetParent(a_e); at != null; at = VisualTreeHelper.GetParent(at)) {
			if (at is not FrameworkElement f || f is not (ScrollContentPresenter or Border or Window) && f != a_root) {
				continue;
			}
			var here = a_e.TransformToAncestor(f).TransformBounds(new Rect(a_e.RenderSize));
			if (here.Right > f.ActualWidth + 1.5 || here.Left < -1.5) {
				// (a row of a text box, or of a list that scrolls sideways, is reached there)
				return f is ScrollContentPresenter { ScrollOwner: { ComputedHorizontalScrollBarVisibility: Visibility.Visible } owner } && owner.TemplatedParent is not ListBox || f is ScrollContentPresenter { TemplatedParent: ScrollViewer { TemplatedParent: TextBoxBase } }
					? null : $"by {Math.Max(here.Right - f.ActualWidth, -here.Left):0}";
			}
			if (f == a_root) {
				return null;
			}
		}
		return null;
	}

	// what of a text can be seen: its place in the window, less what a part that scrolls hides (its words' own room, not the whole row's)
	static Rect Seen(TextBlock a_t, FrameworkElement a_root)
	{
		var size = a_t.TextWrapping == TextWrapping.NoWrap ? new Size(Math.Min(a_t.ActualWidth, Wide(a_t, Words(a_t))), a_t.ActualHeight) : a_t.RenderSize;
		var left = a_t.TextWrapping != TextWrapping.NoWrap || a_t.TextAlignment is TextAlignment.Left or TextAlignment.Justify ? 0 : a_t.TextAlignment == TextAlignment.Right ? a_t.ActualWidth - size.Width : (a_t.ActualWidth - size.Width) / 2;
		var place = new Rect(new Point(left, 0), size);
		var seen = a_t.TransformToAncestor(a_root).TransformBounds(place);
		for (var at = VisualTreeHelper.GetParent(a_t); at != null && at != a_root; at = VisualTreeHelper.GetParent(at)) {
			if (at is ScrollContentPresenter s) {
				seen.Intersect(s.TransformToAncestor(a_root).TransformBounds(new Rect(s.RenderSize)));
			}
		}
		return seen;
	}

	// (a row greyed because it is not in use: WCAG asks nothing of it, here it has to be read all the same)
	static bool Resting(DependencyObject a_e)
	{
		for (var at = a_e; at != null; at = VisualTreeHelper.GetParent(at)) {
			if (at is ListBoxItem { Opacity: < 1 }) {
				return true;
			}
		}
		return false;
	}

	static string Words(TextBlock a_t) => (a_t.Text.Length > 0 ? a_t.Text : new System.Windows.Documents.TextRange(a_t.ContentStart, a_t.ContentEnd).Text).Trim();

	static double Wide(TextBlock a_t, string a_words) => new FormattedText(a_words, CultureInfo.InvariantCulture, a_t.FlowDirection,
		new Typeface(a_t.FontFamily, a_t.FontStyle, a_t.FontWeight, a_t.FontStretch), a_t.FontSize, Brushes.Black, 1).WidthIncludingTrailingWhitespace;

	static bool HasTip(FrameworkElement a_e)
	{
		for (DependencyObject? at = a_e; at != null; at = VisualTreeHelper.GetParent(at)) {
			if (at is FrameworkElement { ToolTip: not null }) {
				return true;
			}
		}
		return false;
	}

	// where in the window: the names of what it stands in, the nearest last
	static string Spot(DependencyObject a_e)
	{
		var parts = new List<string>();
		for (DependencyObject? at = a_e; at != null && parts.Count < 5; at = VisualTreeHelper.GetParent(at)) {
			if (at is FrameworkElement f && (parts.Count == 0 || f.Name.Length > 0 || at is ButtonBase or ComboBox or TextBoxBase or ListBoxItem or Window)) {
				parts.Add(at.GetType().Name + (f.Name.Length > 0 ? "#" + f.Name : ""));
			}
		}
		parts.Reverse();
		return string.Join(" > ", parts);
	}

	static double Light(Color a_c)
	{
		static double One(byte a_v) => a_v / 255.0 is var v && v <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
		return 0.2126 * One(a_c.R) + 0.7152 * One(a_c.G) + 0.0722 * One(a_c.B);
	}

	static Color Over(Color a_top, double a_much, Color a_under)
	{
		var a = a_top.A / 255.0 * a_much;
		byte Mix(byte a_t, byte a_u) => (byte)Math.Round(a_t * a + a_u * (1 - a));
		return Color.FromRgb(Mix(a_top.R, a_under.R), Mix(a_top.G, a_under.G), Mix(a_top.B, a_under.B));
	}

	// the contrast of a text to what it stands on: every filled part above it, the farthest first (null: a picture or a blend, not to be told)
	static (double Ratio, Color Fore, Color Behind)? Contrast(TextBlock a_t)
	{
		if (a_t.Foreground is not SolidColorBrush fore) {
			return null;
		}
		var fills = new List<(Color Color, double Much)>();
		var much = 1.0;
		for (DependencyObject? at = a_t; at != null; at = VisualTreeHelper.GetParent(at)) {
			var brush = at switch { Border b => b.Background, Panel p => p.Background, TextBlock t => t.Background, Window w => w.Background, _ => null };
			if (brush is SolidColorBrush s) {
				fills.Add((s.Color, s.Opacity));
			} else if (brush != null) {
				return null;
			}
			much *= at is UIElement u ? u.Opacity : 1;
		}
		var behind = Colors.Black;
		for (var i = fills.Count - 1; i >= 0; --i) {
			behind = Over(fills[i].Color, fills[i].Much, behind);
		}
		var front = Over(fore.Color, fore.Opacity * much, behind);
		var (a, c) = (Light(front), Light(behind));
		return ((Math.Max(a, c) + 0.05) / (Math.Min(a, c) + 0.05), front, behind);
	}
}
