// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
using System.Text.RegularExpressions;

namespace ToolRunner;

// What a run asks the player to do, and what it tells them while it waits for them: a line for each thing, made from one of these
// forms. The run's record keeps the English; the window finds a line's form again by its words and says it in its own language
public static class Asks
{
	public const string LoadNamed = "Load the save \"{0}\".", LoadNewestOf = "Load the newest save of {0}.", LoadNewest = "Load the newest save.",
		MissingFiles = "Answer its warnings about missing files with Yes / continue.",
		Settle = "Wait a full minute.",
		DynDolodOff = "Open DynDOLOD's menu (MCM), switch DynDOLOD off and wait half a minute.",
		NotePlace = "Note exactly where the character stands: the last step goes back there.",
		GoToCell = "Open the console and type: coc {0}",
		SaveThere = "Save once there, with the followers caught up.",
		GoBack = "Go back to the place noted at the start (in the console: coc and that place) and let the followers catch up.",
		DynDolodOn = "Check that DynDOLOD is on in its menu (MCM).",
		Save = "Save.",
		QuitAndDone = "Quit the game, then press Done.",
		ShadersKept = "The shaders compiled so far are kept.",
		CarryOn = "Press Done to start the game again and carry on, or Stop to end the run.",
		CarriesOn = "With no answer in {0} minutes the game starts again by itself.",
		CloseTheirs = "Close the Mod Organizer opened meanwhile: the run goes on by itself.",
		CloseGame = "The game is running ({0}). Close it, and the run goes on by itself.",
		CloseProgram = "A program started by hand runs under Mod Organizer ({0}). Close it, and the run goes on by itself.",
		Repack = "Faster Archives asks what to do with the archives it can repack. Choose in Faster Archives' window (Cancel there puts it off): the run goes on by itself once that window has closed.";

	public static readonly IReadOnlyList<string> Forms = [LoadNamed, LoadNewestOf, LoadNewest, MissingFiles, Settle, DynDolodOff, NotePlace, GoToCell, SaveThere, GoBack, DynDolodOn, Save, QuitAndDone,
		ShadersKept, CarryOn, CarriesOn, CloseTheirs, CloseGame, CloseProgram, Repack];

	public static string Of(string a_form, params object[] a_values) => string.Format(InvariantCulture, a_form, a_values);

	public static string Lines(params string?[] a_lines) => string.Join("\n", a_lines.Where(l => !string.IsNullOrEmpty(l)));

	public static (string Form, string[] Values)? FormOf(string a_line) => TextForm.Of(a_line, Forms);
}

// a text found again by the form it was made from ("Load the save \"{0}\"."), its values numbered in the order they stand in it
public static partial class TextForm
{
	[GeneratedRegex(@"\{\d\}")]
	private static partial Regex Holes();

	// (each form's pattern made once: the History list asks for a hundred runs at a time)
	static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Regex> s_shapes = new(StringComparer.Ordinal);

	static Regex Shape(string a_form) => new("^" + string.Join("(.+?)", Regex.Split(a_form, @"\{\d\}").Select(Regex.Escape)) + "$", RegexOptions.Singleline | RegexOptions.CultureInvariant);

	// (null: it was made from none of a_forms. The first that fits is it: one whose words another holds too stands after that one)
	public static (string Form, string[] Values)? Of(string a_text, IReadOnlyList<string> a_forms)
	{
		if (a_forms.Contains(a_text)) {
			return (a_text, []);
		}
		foreach (var form in a_forms.Where(f => f.Contains("{0}", StringComparison.Ordinal))) {
			if (s_shapes.GetOrAdd(form, Shape).Match(a_text) is { Success: true } m) {
				// (a value a form says twice is the same both times, and counts once)
				var values = new SortedDictionary<int, string>();
				if (Holes().Matches(form).Select((h, i) => values.TryAdd(h.Value[1] - '0', m.Groups[i + 1].Value) || values[h.Value[1] - '0'] == m.Groups[i + 1].Value).ToList().TrueForAll(same => same)) {
					return (form, [.. values.Values]);
				}
			}
		}
		return null;
	}
}
