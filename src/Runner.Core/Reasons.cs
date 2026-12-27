// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
using System.Runtime.CompilerServices;

namespace ToolRunner;

// Why a run switches a mod off, what it needs room for and what changed in Mod Organizer: worked out in one place and shown in
// another, so each is kept as an English text made from one of these forms. The window finds the form again by its words and says
// it in its own language; the log and the command line say it as it stands
public static class Reasons
{
	public const string MadeBy = "made by {0}", ReplacedBy = "replaced by {0}", LodOutput = "a LOD output of this setup",
		UsedAgain = "the old output of {0}, used again: back on at that step's place in the order",
		NeedsFrom = "{0} needs {1} from {2}",
		NeedsGone = "{0} needs {1}, which is no longer in the load order",
		NeedsReplaced = "{0} needs {1}, which is in \"{2}\" - a mod this run replaces and leaves switched off",
		NeedsBuiltLater = "{0} needs {1}: it is built again only later in this run, by {2}",
		NeedsOldOutput = "{0} needs {1}: it is in the old output of {2}, which comes back on only later in the order",
		NeedsOffIn = "{0} needs {1}: it is in \"{2}\", which is switched off while the run's tools work ({3})",
		NeedsOff = "{0} needs {1}: it is switched off while the run's tools work";

	public const string Fills = "what {0} writes, about the size of {1}", OldKept = "the old {0}, kept in the run's backup", NewWritten = "the new {0}, as {1} writes it",
		NewMovedIn = "the new {0}, moved in beside the old one in the run's backup", NewBeforeMove = "the new {0}, for the moment before the old one has moved to the backup",
		NewBeside = "the new {0}, beside the old one in the run's backup", Packing = "packing the old outputs into one file at the end",
		SavesCopied = "the copy of the saves made before the game starts";

	public const string NoSection = "no section", AddedOn = "added (ticked, under {0})", AddedOff = "added (unticked, under {0})", Removed = "removed (was under {0})",
		Ticked = "ticked", Unticked = "unticked", MovedWithin = "moved within {0}", MovedTo = "moved from {0} to {1}", Updated = "updated (now {0})";

	// why the window did not do what was asked of it
	public const string SetupChanged = "this setup's file was changed outside this window (by a run, in another window of the program, or in an editor) - it has been read again; make the change once more",
		DataMoved = "the program's data has moved to {0} - start Tool Runner again, then save there", DataMovedOut = "the program's data has moved out of {0} - start Tool Runner again, then save there",
		DataGone = "the program's data is no longer in {0} - start Tool Runner again",
		RenameInRun = "a run is going - rename the setup when it has ended",
		RenameUnfinished = "the run of {0} did not finish - put the profile back first (the window's banner), then rename the setup",
		LearnedThere = "learned tool settings for \"{0}\" are there already ({1}) - pick another name",
		RecordsUnread = "the run records could not be read ({0}), so it is not known whether a run is using this setup - try again",
		CloseFirst = "close Mod Organizer first - it writes this list when it closes (one started as administrator counts too, its path cannot be read)",
		NameEmpty = "Type a name.", NameLetters = "A name cannot hold \\ / : * ? \" < > | or end with a dot.", NameWindows = "Windows keeps the name \"{0}\" for itself.",
		NameOurs = "That name is one of Tool Runner's files.", NameTaken = "A setup named \"{0}\" is there already.", NotThereYet = "it is not there yet: {0}";

	// what keeps a tool from opening
	public const string Downloading = "Mod Organizer is downloading ({0})", GameRuns = "the game is running ({0})", TheirsRuns = "a program started by hand runs under Mod Organizer ({0})",
		RepackOpen = "Faster Archives' program is still open (it repacks the game's archives, or waits for a choice in its window)",
		NotListed = "Windows would not list the running programs, so a game, a repack or a program started by hand may run under Mod Organizer",
		WaitEnded = "stopped waiting - it was not opened", WaitEndedOpen = "stopped waiting for it - its window stays open, and nothing it saves is kept with this setup";

	// why the program's data was not moved or not removed, and what is left of it
	public const string MoveLink = "{0} inside the data folder is a link to another folder - move it out of the data folder, then try again",
		MoveHolds = "{0} holds files already - move them away, then try again", MoveInWay = "{0} is in the way - move it away, then try again",
		MoveOthers = "{0} holds files that are not part of the data - move them away, then try again",
		MoveToNetwork = "{0} is a network folder - pick a folder on this PC",
		MoveFromNetwork = "the data is in a network folder ({0}) - its relation to {1} cannot be told; move it by hand",
		MoveFailed = "the data could not be moved ({0}) - it is still where it was",
		MoveStuck = "the data could not be moved ({0}), and the part already copied could not be removed again ({1}) - delete that folder by hand; the data is still where it was",
		MoveMixed = "the data could not be moved ({0}) - it is still where it was; the part copied was taken away, and what another program put in {1} stays there",
		CopyStuck = "{0} - and the part of its learned settings already copied could not be removed ({1}): delete that folder, then copy again", MoveUnmarked = "the old folder could not be marked as moved ({0}) - it is still where it was",
		MoveUnchosen = "The new folder could not be marked yet ({0}); the next start does it and removes {1}.",
		MoveLeft = "The old folder could not all be removed ({0}); the next start removes what is left of {1}.";
	public const string RemoveStarted = "a run started - nothing was removed", RemoveRecords = "the run records could not be listed: {0}",
		RemoveRecord = "the run record in \"{0}\" could not be read ({1}) - it may be a run that still needs its profile put back",
		RemoveSetup = "the setup \"{0}\" could not be read ({1}) - its backups could not be found", RemoveSetups = "the Setups folder could not be listed: {0}",
		RemoveBackups = "the backup folder \"{0}\" could not be listed ({1})",
		RemoveVortexOpen = "Vortex is open, and Tool Runner's extension in it writes its files anew - close Vortex first",
		KeptNetwork = "{0}: on a network drive, where Windows would delete it for good instead of recycling it - left in place",
		KeptNoBin = "{0}: its drive keeps no Recycle Bin, so Windows would delete it for good - left in place, to be deleted by hand",
		KeptTooBig = "{0}: {1} MB is more than its drive's Recycle Bin takes ({2} MB), so Windows would delete it for good - left in place, to be deleted by hand",
		KeptUnmeasured = "{0}: it could not be measured ({1}) - left in place", Still = "it is still there", KeptStill = "{0}: " + Still;

	// a file of Mod Organizer's without what was in it, and how it looks
	public const string Damaged = "{0} is damaged: {1}, as a power cut leaves a file ({2})", Empty = "it is empty", Zeros = "it holds nothing but zeros",
		SomeZeros = "a part of it holds nothing but zeros", BadPath = "a path in it holds a character that no path can have";

	// what a setup names that is not there, and a file that is no setup
	public const string Mo2Unset = "Mod Organizer's program is not set in this setup", Mo2NotThere = "Mod Organizer was not found at {0}",
		NoIniIn = "No ModOrganizer.ini in the instance folder {0} - pick the instance folder again in the setup",
		NoIni = "No ModOrganizer.ini beside Mod Organizer or in the instance folder - pick the instance folder in the setup",
		ProfileUnset = "the MO2 profile is not set", NoProfile = "Mod Organizer has no profile \"{0}\"",
		NoSetupFile = "not a setup file (no JSON object): {0}", SetupHoldsNull = "not a setup file (a text in it holds a null character, as damage leaves one): {0}",
		RunsMo2Gone = "the Mod Organizer this run worked in is no longer where its record says ({0}) - put it back there to put the run's profile back; another Mod Organizer's profile is never written in its place";

	// a folder picked for the data that cannot hold it, and a write that did not come through
	public const string PickedLink = "{0} is a link to another folder - pick the folder itself",
		PickedUnplaced = "where {0} really is could not be told apart from the data folder - pick a folder on this PC",
		PickedSame = "the data is in that folder already", PickedInside = "{0} is inside the data folder, or holds it - pick a folder apart from it",
		NotWhole = "{0} could not be written whole ({1} of {2} bytes) - is the disk full?",
		RenameNotWhole = "it could not be renamed whole ({0}) - the setup keeps its old name",
		RenameUnsure = "the run record in \"{0}\" could not be read ({1}), so it is not known whether that run still needs this setup - close what holds it, then rename again";

	public static readonly IReadOnlyList<string> Forms = [NeedsGone, NeedsReplaced, NeedsBuiltLater, NeedsOldOutput, NeedsOffIn, NeedsOff, NeedsFrom, UsedAgain, MadeBy, ReplacedBy, LodOutput,
		Fills, OldKept, NewWritten, NewMovedIn, NewBeforeMove, NewBeside, Packing, SavesCopied, NoSection, AddedOn, AddedOff, Removed, Ticked, Unticked, MovedWithin, MovedTo, Updated,
		SetupChanged, RecordsUnread, DataMoved, DataMovedOut, DataGone, RenameInRun, RenameUnfinished, LearnedThere, CloseFirst, NameEmpty, NameLetters, NameWindows, NameOurs, NameTaken, NotThereYet,
		Downloading, GameRuns, TheirsRuns, RepackOpen, NotListed, WaitEnded, WaitEndedOpen,
		MoveLink, MoveHolds, MoveInWay, MoveOthers, MoveToNetwork, MoveFromNetwork, MoveStuck, MoveMixed, MoveFailed, CopyStuck, MoveUnmarked, MoveUnchosen, MoveLeft,
		DataRemoval.RunGoing, DataRemoval.RunUnfinished, RemoveStarted, RemoveRecords, RemoveRecord, RemoveSetup, RemoveSetups, RemoveBackups, RemoveVortexOpen,
		KeptNetwork, KeptNoBin, KeptTooBig, KeptUnmeasured, KeptStill, Damaged, Empty, Zeros, SomeZeros, BadPath,
		Mo2Unset, Mo2NotThere, NoIniIn, NoIni, ProfileUnset, NoProfile, NoSetupFile, SetupHoldsNull, RunsMo2Gone,
		PickedLink, PickedUnplaced, PickedSame, PickedInside, NotWhole, RenameNotWhole, RenameUnsure];

	public static string Of(string a_form, params object[] a_values) => string.Format(InvariantCulture, a_form, a_values);

	// The window's: a sentence of the engine's found again among those its language has (what the check finds, why a start was refused).
	// Null while the window speaks English
	public static Func<string, (string Form, string[] Values)?>? Learned { get; set; }

	const string Behind = "{0} - {1}", Next = "{0}. {1}";
	// (longer than any reason of the engine's: a whole log or list a box shows)
	const int LongestSaid = 1500;

	// the text as a_say has it; one made from no form (a tool's own words) stays as it is
	public static string In(Func<FormattableString, string> a_say, string a_text)
	{
		// (two sentences, or one with the last line of a log or what a window shows behind it, each found by itself. Two known ones go before
		// one whose last value would hold the other. Each place is only looked at here: said is what was found, once)
		string? Two(bool a_bothKnown)
		{
			foreach (var (mark, form) in Learned == null || a_text.Length > LongestSaid ? [] : new[] { (" - ", Behind), (". ", Next) }) {
				for (var at = a_text.IndexOf(mark, StringComparison.Ordinal); at > 0; at = a_text.IndexOf(mark, at + 1, StringComparison.Ordinal)) {
					var (head, tail) = (a_text[..at], a_text[(at + mark.Length)..]);
					if ((Known(head) || Bracket(head) > 0) && (!a_bothKnown || Known(tail))) {
						return a_say(FormattableStringFactory.Create(form, Whole(a_say, head) ?? InFront(a_say, head), In(a_say, tail)));
					}
				}
			}
			return null;
		}
		// (one the language has word for word is that one, however many sentences it is)
		if (((Learned?.Invoke(a_text) is { Values.Length: 0 } ? Whole(a_say, a_text) : null) ?? Two(true) ?? Whole(a_say, a_text) ?? Two(false)) is { } said) {
			return said;
		}
		if (Learned != null && a_text.EndsWith('.') && Whole(a_say, a_text[..^1]) is { } alone) {
			return a_say(FormattableStringFactory.Create(Next, alone, "")).TrimEnd();
		}
		return InFront(a_say, a_text) ?? (Learned != null && StepCatalog.DefaultOrder.Select(StepCatalog.Name).FirstOrDefault(n => a_text.StartsWith(n + ": ", StringComparison.Ordinal)) is { } step ?
			step + ": " + In(a_say, a_text[(step.Length + 2)..]) : a_text);
	}

	static bool Known(string a_text) => Kept(a_text) != null || Learned?.Invoke(a_text) != null;

	// (three small words fit half of all sentences: "needs" and "from" count only between two plugins)
	static readonly List<string> s_sure = [.. Forms.Where(f => f != NeedsFrom)];

	static (string Form, string[] Values)? Kept(string a_text) => TextForm.Of(a_text, s_sure) ??
		(TextForm.Of(a_text, [NeedsFrom]) is { } f && Plugins.IsPlugin(f.Values[0]) && Plugins.IsPlugin(f.Values[1]) ? f : null);

	static string? Whole(Func<FormattableString, string> a_say, string a_text) =>
		Kept(a_text) is not { } f ? Learned?.Invoke(a_text) is not { } l ? null :
			a_say(FormattableStringFactory.Create(l.Form, [.. l.Values.Select(v => Value(a_say, v))])) :
		// (a mod's name stays a name, whatever it reads like: only these hold another reason, or no name at all)
		a_say(FormattableStringFactory.Create(f.Form, [.. f.Values.Select((v, i) => f.Form == NeedsOffIn && i == 3 || f.Form == Damaged && i == 1 || f.Form == CopyStuck && i == 0 || v == NoSection ? In(a_say, v) : v)]));

	// such a sentence with a size, a path or a code behind it in brackets: where they begin, 0 for none (a path may hold a bracket too: the
	// first one with a sentence before it counts)
	static int Bracket(string a_text)
	{
		for (var at = a_text.EndsWith(')') ? a_text.IndexOf(" (", StringComparison.Ordinal) : -1; at > 0; at = a_text.IndexOf(" (", at + 1, StringComparison.Ordinal)) {
			if (Known(a_text[..at])) {
				return at;
			}
		}
		return 0;
	}

	static string? InFront(Func<FormattableString, string> a_say, string a_text) => Bracket(a_text) is > 0 and var at ? $"{Whole(a_say, a_text[..at])} ({Value(a_say, a_text[(at + 2)..^1])})" : null;

	// A value can be such a sentence itself, one with a size or a path behind it in brackets, or several with "; " between them. A word or a name
	// put in stays what it is
	static string Value(Func<FormattableString, string> a_say, string a_text)
	{
		if (a_text.EndsWith(" min", StringComparison.Ordinal) && double.TryParse(a_text[..^4], System.Globalization.NumberStyles.AllowDecimalPoint, InvariantCulture, out _)) {
			return a_say(FormattableStringFactory.Create("{0} min", a_text[..^4]));
		}
		if (a_text.Length < 15 || !a_text.Contains(' ', StringComparison.Ordinal)) {
			return a_text;
		}
		// (a program's path, and why it did not start in brackets behind it)
		if (a_text.EndsWith(')') && a_text.LastIndexOf(" (", StringComparison.Ordinal) is > 0 and var at && Known(a_text[(at + 2)..^1])) {
			return $"{Value(a_say, a_text[..at])} ({Value(a_say, a_text[(at + 2)..^1])})";
		}
		return Whole(a_say, a_text) ?? (a_text.Contains("; ", StringComparison.Ordinal) ? string.Join("; ", a_text.Split("; ").Select(p => Value(a_say, p))) : In(a_say, a_text));
	}

	// a sentence that holds no value, kept in a table
	public static string Plain(Func<FormattableString, string> a_say, string a_text) => a_say(FormattableStringFactory.Create(a_text));

	// (of the mod manager the setup in use has)
	public static string English(FormattableString a_text) => Vortex.Own(a_text.ToString(System.Globalization.CultureInfo.CurrentCulture));
}
