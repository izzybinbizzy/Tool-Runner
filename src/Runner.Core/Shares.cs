// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
namespace ToolRunner;

// What a setup starts on this PC, what is left out of one that is shared, and what was taken out of one that came from elsewhere:
// a line each, made from one of these forms. The window says them in its own language, the command line and the shared file in
// English (Reasons.cs has the how)
public static class Shares
{
	// what it starts
	public const string BeforeRun = "a command before each run: {0}", AfterRun = "a command after each run: {0}",
		AddOnsUnasked = "every add-on step, also after its mod changed it, without asking first", Assistant = "what an AI assistant connected to this program asks of it",
		AddOnAllowed = "{0} (an add-on): the program its mod brings, allowed as {1}", Entry = "{0} (Mod Organizer's entry): {1}";

	// what a shared copy leaves to the other player
	public const string Mo2 = "which Mod Organizer it runs (mo2.exe)", Mo2Instance = "the Mod Organizer instance (mo2.instance)", Backups = "the backup folder (backups)",
		CommandsBefore = "the commands run before a run (beforeRun) - a shared setup never runs a command on another PC",
		CommandsAfter = "the commands run after a run (afterRun) - a shared setup never runs a command on another PC",
		PgSettings = "the PGPatcher settings set \"{0}\" it names - its file is not in the copy: make one of that name beside the setup (pgpatcher settings\\{0}.json), or name another set",
		PathHere = "a path of the sharing PC ({0})";

	// what was taken out of one brought in, and how it stands now
	public const string PathThere = "a path of the PC it came from ({0})", Mo2Started = "which Mod Organizer it starts (mo2.exe)",
		Unasked = "the setting that allows every add-on without asking ({0})", AssistantAllowed = "the setting that lets an AI assistant use the setup ({0})",
		ProgramStarted = "the program {0} starts ({1})", Approval = "the approval of the add-on {0} (allow it again in Settings > Tools > ADD-ONS)",
		Written = "setup written: {0}", RunsHere = "it runs this Mod Organizer ({0}) and the profile {1}",
		Renamed = "{0} output mod name(s) made for the profile \"{1}\" are named after {2} now",
		SetHere = "{0} setting(s) of its steps (folders, programs, Mod Organizer's entries) are set for this PC, as in a new setup",
		KeptIn = "its backups and its scratch folder are kept where a new setup keeps them: {0}",
		CommandsOut = "the setup's {0} command(s) to run before or after a run were taken out - a setup from elsewhere runs no command on this PC; add any wanted in Settings",
		TakenOut = "taken out - set them in Settings: {0}";

	// why one was not brought in
	public const string NoSetup = "not a setup file (no steps list, no Mod Organizer): {0}", NoName = "the setup's name is not a plain name",
		OursName = "\"{0}\" is the name of one of Tool Runner's files", NameThere = "a setup with that name exists: {0}",
		NoModNames = "not brought in - these are not mod names (a plain folder name each): {0}";

	// (one that begins with a value of its own stands after those that begin with their words: a value never passes for another line)
	public static readonly IReadOnlyList<string> Forms = [BeforeRun, AfterRun, AddOnsUnasked, Assistant, Mo2, Mo2Instance, Backups, CommandsBefore, CommandsAfter, PgSettings, PathHere, PathThere, Mo2Started,
		Unasked, AssistantAllowed, ProgramStarted, Approval, Written, RunsHere, KeptIn, CommandsOut, TakenOut, NoSetup, NoName, OursName, NameThere, NoModNames, Renamed, SetHere, AddOnAllowed, Entry];

	const string Between = "; ";

	public static string Together(IEnumerable<string> a_lines) => string.Join(Between, a_lines);

	// a_text as a_say has it; what was taken out is a list of such lines
	public static string In(Func<FormattableString, string> a_say, string a_text) => TextForm.Of(a_text, Forms) is not { } f ? a_text :
		a_say(System.Runtime.CompilerServices.FormattableStringFactory.Create(f.Form, [.. f.Form == TakenOut ? [string.Join(Between, f.Values[0].Split(Between).Select(l => In(a_say, l)))] : f.Values]));
}
