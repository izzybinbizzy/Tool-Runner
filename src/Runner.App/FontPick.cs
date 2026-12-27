// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
using System.Windows;
using System.Windows.Media;

namespace ToolRunner.App;

// The window's font, picked in Settings over the theme's: the fonts shipped in the Fonts folder beside the program (each under
// its open font licence, which ships beside it), and the fonts the Skyrim community uses that are installed on this PC (they
// cannot be shipped; a player who has one installed can pick it). Kept for the whole program; "" = the theme's own font.
public static class FontPick
{
	public const string Key = "font.window";

	// the name the list shows for "no pick": the theme decides
	public const string ThemesFont = "The theme's font";

	// fonts made for Skyrim or long used in its mods and pages, offered when Windows has them installed
	static readonly string[] Community = [
		"Futura Condensed", "Futura Std Condensed", "Futura Condensed PT", "Sovngarde", "Sovngarde Bold", "Sovngarde Light", "Skyrim Books", "Magic Cards",
		"Morris Roman", "Kingthings Petrock", "Planewalker", "Trajan Pro", "Dragon Script", "Daedric",
	];

	// the one folder of the program's download: the fonts on offer, beside the program
	public const string FolderName = "Fonts";

	public static string Folder => Path.Combine(AppContext.BaseDirectory, FolderName);

	// every font on offer by its name (the shipped ones first), and the family that draws it
	public static List<(string Name, FontFamily Family)> Offered()
	{
		var list = Shipped();
		var installed = Named(Fonts.SystemFontFamilies).Select(x => x.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
		foreach (var name in Community.Where(installed.Contains)) {
			if (!list.Any(x => string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase))) {
				list.Add((name, new FontFamily(name)));
			}
		}
		return list;
	}

	// the fonts in the Fonts folder beside the program, by name; a folder that cannot be read offers none
	static List<(string Name, FontFamily Family)> Shipped()
	{
		try {
			return Directory.Exists(Folder) ? [.. Named(Fonts.GetFontFamilies(new Uri(Folder.TrimEnd('\\') + "\\"))).OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase)] : [];
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException or UriFormatException or ArgumentException) {
			return [];
		}
	}

	// Each font by its name. WPF opens a font file only when it is first asked about, and a file that is damaged, cut off or
	// no font at all answers with errors of several kinds: that one font is left out, so it never takes the list or the
	// window's start with it
	static List<(string Name, FontFamily Family)> Named(IEnumerable<FontFamily> a_fonts)
	{
		var list = new List<(string Name, FontFamily Family)>();
		foreach (var f in a_fonts) {
			try {
				list.Add((Name(f), f));
			} catch (Exception e) when (e is IOException or UnauthorizedAccessException or FormatException or ArgumentException or NotSupportedException or System.Runtime.InteropServices.COMException) {
			}
		}
		return list;
	}

	static string Name(FontFamily a_f) => a_f.FamilyNames.TryGetValue(System.Windows.Markup.XmlLanguage.GetLanguage("en-us"), out var n) ? n : a_f.Source.Split('#')[^1];

	// (the off-screen pictures read and keep no setting: the font they are asked for)
	public static string ForPictures { get; set; } = "";

	public static string Picked => ForPictures is { Length: > 0 } asked ? asked : UiState.Text(Key);

	// the pick into the window's fonts (called after every theme, which sets its own); a pick no longer on offer is left alone
	public static void Apply()
	{
		if (Application.Current is not { } app) {
			return;
		}
		app.Resources["PlainFont"] = app.FindResource("UiFont");
		if (Picked is not { Length: > 0 } name) {
			return;
		}
		// (the shipped fonts first: Windows' installed fonts are listed only for a pick that is not one of them)
		var family = Shipped().FirstOrDefault(x => string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase)).Family
			?? Offered().FirstOrDefault(x => string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase)).Family;
		if (family != null) {
			app.Resources["UiFont"] = family;
			app.Resources["HeadFont"] = family;
		}
	}

	// a_name: a font of the list, or ThemesFont / "" for the theme's own. The theme in use is applied again so its own fonts come
	// back - its file read off the window's thread; a look applied meanwhile (a theme, Windows' high contrast) has taken the font
	public static Task Pick(string a_name)
	{
		UiState.Set(Key, a_name == ThemesFont ? "" : a_name);
		return Theme.ReapplyAsync();
	}
}
