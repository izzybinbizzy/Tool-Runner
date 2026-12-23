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

	public static string Folder => Path.Combine(AppContext.BaseDirectory, ProgramUpdate.FontsFolder);

	// every font on offer by its name (the shipped ones first), and the family that draws it
	public static List<(string Name, FontFamily Family)> Offered()
	{
		var list = new List<(string Name, FontFamily Family)>();
		try {
			if (Directory.Exists(Folder)) {
				foreach (var f in Fonts.GetFontFamilies(new Uri(Folder.TrimEnd('\\') + "\\")).OrderBy(f => Name(f), StringComparer.OrdinalIgnoreCase)) {
					list.Add((Name(f), f));
				}
			}
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException or UriFormatException or ArgumentException) {
			// a Fonts folder that cannot be read offers none of its fonts; the installed ones are still offered
		}
		var installed = Fonts.SystemFontFamilies.Select(Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
		foreach (var name in Community.Where(installed.Contains)) {
			if (!list.Any(x => string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase))) {
				list.Add((name, new FontFamily(name)));
			}
		}
		return list;
	}

	static string Name(FontFamily a_f) => a_f.FamilyNames.TryGetValue(System.Windows.Markup.XmlLanguage.GetLanguage("en-us"), out var n) ? n : a_f.Source.Split('#')[^1];

	public static string Picked => UiState.Text(Key);

	// the pick into the window's fonts (called after every theme, which sets its own); a pick no longer on offer is left alone
	public static void Apply()
	{
		if (Application.Current is not { } app || Picked is not { Length: > 0 } name) {
			return;
		}
		if (Offered().FirstOrDefault(x => string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase)) is { Family: { } family }) {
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
