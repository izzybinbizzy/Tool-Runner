// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
namespace ToolRunner;

// The program's name, and the names it had before: a save, a cache stamp, a data folder, a run lock, an add-on folder or a Windows task made
// under an old name is still its own. The one place a rename is made: the name here, the old one added to OldNames (and its compact form to
// OldCompact), and the window project's AssemblyName (a test holds the two equal).
public static class Brand
{
	public const string Name = "Tool Runner";

	// what whoever uses this code keeps (CREDIT.txt); the window says it too, so a work made from it goes on saying it
	public const string Author = "izzydoingit", Credit = Name + " by " + Author + " - https://github.com/izzybinbizzy/Tool-Runner",
		Notice = Credit + " - GPL-3.0-or-later";

	// newest first. The name now is the tail of the oldest one ("MO2 Tool Runner"): every match below is on a whole name or a whole
	// start, never a part, so a thing made under that old name is taken as its old self
	public static readonly string[] OldNames = ["Output Manager", "Skyrim Utility Patcher", "Patcher Unification Project", "MO2 Tool Runner"];

	public static IEnumerable<string> AllNames => OldNames.Prepend(Name);

	// the name with no space in it, for a folder or a file whose name must have none (ProgramData, Mod Organizer's plugins folder)
	public const string Compact = "ToolRunner";

	// the compact names it used before; "PatcherUnificationProject" never named a folder
	public static readonly string[] OldCompact = ["OutputManager", "SkyrimUtilityPatcher", "MO2ToolRunner"];

	// its folder in ProgramData, for the one tool route that needs a path with no space in it (FasterNGIO's wrapper); a folder under an
	// old name is still its own (the clean removal takes them all). Every user of the PC may make folders there: one of that name
	// that is another user's is left to them (they could change what is started from it), and this user's gets a number of its own
	public static string WorkRoot
	{
		get {
			if (WorkRootForTests is { } own) {
				return own;
			}
			var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), Compact);
			return Files.IsSomeoneElses(root) ? root + "-" + Files.UserNumber : root;
		}
	}

	// (the offline tests give a folder of their own: a real run's is never touched)
	public static string? WorkRootForTests { get; set; }

	public static IEnumerable<string> OldWorkRoots => OldCompact.Select(n => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), n));

	// "<name> - ..." under the new name or an old one
	public static bool Made(string a_text) => AllNames.Any(n => a_text.StartsWith(n + " - ", StringComparison.OrdinalIgnoreCase));

	// exactly one of its names, any case (a folder a modder named after the program, a process)
	public static bool Is(string? a_text) => a_text != null && AllNames.Any(n => string.Equals(a_text, n, StringComparison.OrdinalIgnoreCase));
}
