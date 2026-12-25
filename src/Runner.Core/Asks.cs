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
		CloseTheirs = "Close the Mod Organizer opened meanwhile: the run goes on by itself.",
		CloseGame = "The game is running ({0}). Close it, and the run goes on by itself.",
		CloseProgram = "A program started by hand runs under Mod Organizer ({0}). Close it, and the run goes on by itself.",
		Repack = "Faster Archives asks what to do with the archives it can repack. Choose in Faster Archives' window (Cancel there puts it off): the run goes on by itself once that window has closed.";

	public static readonly IReadOnlyList<string> Forms = [LoadNamed, LoadNewestOf, LoadNewest, MissingFiles, Settle, DynDolodOff, NotePlace, GoToCell, SaveThere, GoBack, DynDolodOn, Save, QuitAndDone,
		ShadersKept, CarryOn, CloseTheirs, CloseGame, CloseProgram, Repack];

	public static string Of(string a_form, params object[] a_values) => string.Format(InvariantCulture, a_form, a_values);

	public static string Lines(params string?[] a_lines) => string.Join("\n", a_lines.Where(l => !string.IsNullOrEmpty(l)));

	// the form a line was made from, with the values in it (null: none of these)
	public static (string Form, string[] Values)? FormOf(string a_line)
	{
		if (Forms.Contains(a_line)) {
			return (a_line, []);
		}
		foreach (var form in Forms.Where(f => f.Contains("{0}", StringComparison.Ordinal))) {
			var at = form.IndexOf("{0}", StringComparison.Ordinal);
			if (Regex.Match(a_line, "^" + Regex.Escape(form[..at]) + "(.+)" + Regex.Escape(form[(at + 3)..]) + "$") is { Success: true } m) {
				return (form, [m.Groups[1].Value]);
			}
		}
		return null;
	}
}
