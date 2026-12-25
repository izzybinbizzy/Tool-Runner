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

	public static readonly IReadOnlyList<string> Forms = [NeedsGone, NeedsReplaced, NeedsBuiltLater, NeedsOldOutput, NeedsOffIn, NeedsOff, NeedsFrom, UsedAgain, MadeBy, ReplacedBy, LodOutput,
		Fills, OldKept, NewWritten, NewMovedIn, NewBeforeMove, NewBeside, Packing, SavesCopied, NoSection, AddedOn, AddedOff, Removed, Ticked, Unticked, MovedWithin, MovedTo, Updated];

	public static string Of(string a_form, params object[] a_values) => string.Format(InvariantCulture, a_form, a_values);

	// the text as a_say has it; one made from no form (a tool's own words) stays as it is
	public static string In(Func<FormattableString, string> a_say, string a_text) =>
		TextForm.Of(a_text, Forms) is not { } f ? a_text :
		// (a mod's name stays a name, whatever it reads like: only these two hold another reason, or no name at all)
		a_say(FormattableStringFactory.Create(f.Form, [.. f.Values.Select((v, i) => f.Form == NeedsOffIn && i == 3 || v == NoSection ? In(a_say, v) : v)]));

	// a sentence that holds no value, kept in a table
	public static string Plain(Func<FormattableString, string> a_say, string a_text) => a_say(FormattableStringFactory.Create(a_text));

	public static string English(FormattableString a_text) => a_text.ToString(System.Globalization.CultureInfo.CurrentCulture);
}
