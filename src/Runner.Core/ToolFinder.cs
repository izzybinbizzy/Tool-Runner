// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
namespace ToolRunner;

// The first-start helper. Which of the tools a setup can run are in Mod Organizer's Executables list, which sit on the
// PC without being listed, and which are missing, with where to get each and where to put it; the ones found are added to the list for the
// player, with Mod Organizer closed (it writes its ini when it closes, over anything written meanwhile). A step exists only for a tool the
// list holds, so this comes before a setup is made. FasterNGIO and EasyLod are left out: they are found without a list entry.
public static class ToolFinder
{
	public sealed record Tool(string Step, string Name, IReadOnlyList<string> Binaries, string Arguments, string Page, string Where);

	public enum Found { Listed, NotListed, Missing }

	public sealed record Row(Tool Tool, Found State, string? Binary);

	const string OwnFolder = "unpack it into a separate folder beside Mod Organizer - not inside Program Files, the game's folder or Mod Organizer's mods folder";
	const string AsMod = "install it with Mod Organizer, as a mod";
	const string InDynDolodsPlace = "only when used in place of DynDOLOD: unpacked into a separate folder beside Mod Organizer";
	const string InPandorasPlace = "only when used in place of Pandora: installed with Mod Organizer, as a mod";

	// every "where it goes" a missing tool is told with (a shipped language must hold each)
	public static IReadOnlyList<string> WhereTexts => [OwnFolder, AsMod, InDynDolodsPlace, InPandorasPlace];
	const string XLodGenPage = "https://stepmodifications.org/forum/topic/13451-xlodgen-terrain-lod-beta/";

	static string PageOf(string a_step) => ToolInfo.Pages[a_step];

	// in the order a run uses them; the xEdit family needs its game named on its command line
	public static readonly IReadOnlyList<Tool> Tools = [
		new("synthesis", "Synthesis", ["Synthesis.exe"], "", PageOf("synthesis"), OwnFolder),
		new("landscapefixer", "Landscape Fixer", ["LandscapeFixer.exe"], "", PageOf("landscapefixer"), AsMod),
		new("pgpatcher", "PGPatcher", ["PGPatcher.exe"], "", PageOf("pgpatcher"), AsMod),
		new("xlodgen", "xLODGen", ["xLODGenx64.exe", "xLODGen.exe"], "-sse", XLodGenPage, OwnFolder),
		new("acmos", "ACMOS Road Generator", ["ACMOS Road Generator.exe"], "", PageOf("acmos"), AsMod),
		new("treelodgen", "TreeLODGen", ["TreeLODGen.exe"], "", PageOf("treelodgen"), OwnFolder),
		new("texgen", "TexGen", ["TexGenx64.exe", "TexGen.exe"], "-sse", PageOf("texgen"), OwnFolder),
		new("dyndolod", "DynDOLOD", ["DynDOLODx64.exe", "DynDOLOD.exe"], "-sse", PageOf("dyndolod"), OwnFolder),
		new("anvillod", "AnvilLOD", ["AnvilLOD.exe"], "", PageOf("anvillod"), InDynDolodsPlace),
		new("pandora", "Pandora Behaviour Engine", ["Pandora Behaviour Engine+.exe", "Pandora Behaviour Engine.exe"], "", PageOf("pandora"), AsMod),
		new("nemesis", "Nemesis Unlimited Behavior Engine", ["Nemesis Unlimited Behavior Engine.exe"], "", PageOf("nemesis"), InPandorasPlace),
	];

	// the two folders a whole drive has for tools count too (never in the offline tests: what lies there is the PC's they run on)
	public static bool OnTheDrive { get; set; } = true;

	// where a player keeps tools: the mods, and the usual folders beside Mod Organizer
	public static List<string> Places(Mo2Instance a_mo2)
	{
		var exeDir = Path.GetDirectoryName(a_mo2.Exe)!;
		var places = new List<string> { a_mo2.ModsDir, Path.Combine(exeDir, "tools"), Path.Combine(a_mo2.BaseDir, "tools") };
		var parent = Path.GetDirectoryName(exeDir);
		if (parent != null && Path.GetDirectoryName(parent) != null) {
			try {
				places.AddRange(Directory.EnumerateDirectories(parent).Where(d => !Files.SamePath(d, exeDir)));
			} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
				// a folder that cannot be listed holds nothing it can name
			}
		}
		if (OnTheDrive) {
			var root = Path.GetPathRoot(exeDir)!;
			places.Add(Path.Combine(root, "Tools"));
			places.Add(Path.Combine(root, "Modding", "Tools"));
		}
		return [.. places.Distinct(StringComparer.OrdinalIgnoreCase)];
	}

	// the deepest a tool sits under a place: a mod's own folder, and two more
	const int LookDeep = 3;

	// every wanted program under the places; of two copies, the newer
	static Dictionary<string, string> OnDisk(IEnumerable<string> a_places)
	{
		var want = Tools.SelectMany(t => t.Binaries).ToHashSet(StringComparer.OrdinalIgnoreCase);

		var found = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		foreach (var place in a_places.Where(Directory.Exists)) {
			try {
				foreach (var f in Files.Named(place, want, LookDeep, true)) {
					var name = Path.GetFileName(f);
					if (!found.TryGetValue(name, out var had) || File.GetLastWriteTimeUtc(f) > File.GetLastWriteTimeUtc(had)) {
						found[name] = f;
					}
				}
			} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
				// a folder that stops answering holds nothing it can name
			}
		}
		return found;
	}

	public static List<Row> Find(Mo2Instance a_mo2, IEnumerable<string>? a_places = null)
	{
		var found = OnDisk(a_places ?? Places(a_mo2));
		return [.. Tools.Select(t => {
			var listed = a_mo2.Executables.FirstOrDefault(e => File.Exists(e.Binary) && t.Binaries.Any(b => string.Equals(Path.GetFileName(e.Binary), b, StringComparison.OrdinalIgnoreCase)));
			if (listed != null) {
				return new Row(t, Found.Listed, listed.Binary);
			}
			var there = t.Binaries.Select(b => found.GetValueOrDefault(b)).OfType<string>().FirstOrDefault();
			return there != null ? new Row(t, Found.NotListed, there) : new Row(t, Found.Missing, null);
		})];
	}

	// two tools for one job: a setup needs one of them
	static readonly (string One, string Other)[] s_either = [("dyndolod", "anvillod"), ("pandora", "nemesis")];

	// the tools that are on this PC and not in Mod Organizer's list, by their names: a setup made now gets no step for them. One whose job a
	// listed tool does is not missed
	public static List<string> Unlisted(Mo2Instance a_mo2, IEnumerable<string>? a_places = null)
	{
		var rows = Find(a_mo2, a_places);
		var listed = rows.Where(r => r.State == Found.Listed).Select(r => r.Tool.Step).ToHashSet(StringComparer.Ordinal);
		return [.. rows.Where(r => r.State == Found.NotListed && !s_either.Any(e => e.One == r.Tool.Step && listed.Contains(e.Other) || e.Other == r.Tool.Step && listed.Contains(e.One))).Select(r => r.Tool.Name)];
	}

	// A Qt ini value: backslashes and quotes escaped, quoted where Qt would read it as a list, and every character outside plain
	// ASCII written as \x and its number in hex - which every Mod Organizer reads back the same (written as it is, a path with
	// an accent was read as other letters by a Mod Organizer built on Qt 5). The character after such an escape is written
	// as one too when it is a hex digit, or Qt would read it into the number: Qt's own rule
	public static string QtText(string a_value)
	{
		var sb = new System.Text.StringBuilder(a_value.Length + 8);
		var afterHex = false;
		foreach (var c in a_value) {
			if (c is '\\' or '"') {
				sb.Append('\\').Append(c);
				afterHex = false;
			} else if (c < 0x20 || c > 0x7E || (afterHex && Uri.IsHexDigit(c))) {
				sb.Append("\\x").Append(((int)c).ToString("x", InvariantCulture));
				afterHex = true;
			} else {
				sb.Append(c);
				afterHex = false;
			}
		}
		var s = sb.ToString();
		return s.IndexOfAny([',', ';', '=']) >= 0 || s != s.Trim() ? "\"" + s + "\"" : s;
	}

	const string Section = "[customExecutables]";

	// the ini's text with the entry of that number started from this place, with these arguments
	public static string WithStart(string a_ini, string a_entry, string a_binary, string a_arguments)
	{
		var binary = Path.GetFullPath(a_binary).Replace('\\', '/');
		var nl = a_ini.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
		return string.Join(nl, a_ini.Split(nl).Select(l => l.StartsWith($@"{a_entry}\binary=", StringComparison.Ordinal) ? $@"{a_entry}\binary={QtText(binary)}" :
			l.StartsWith($@"{a_entry}\workingDirectory=", StringComparison.Ordinal) ? $@"{a_entry}\workingDirectory={QtText(Path.GetDirectoryName(binary)!.Replace('\\', '/'))}" :
			l.StartsWith($@"{a_entry}\arguments=", StringComparison.Ordinal) ? $@"{a_entry}\arguments={QtText(a_arguments)}" : l));
	}

	// the ini's text with one more executable at the end of its list, every other line as it was
	public static string WithExecutable(string a_ini, string a_title, string a_binary, string a_arguments)
	{
		var nl = a_ini.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
		var lines = a_ini.Split(nl).ToList();
		var head = lines.IndexOf(Section);
		if (head < 0) {
			while (lines.Count > 0 && lines[^1] == "") {
				lines.RemoveAt(lines.Count - 1);
			}
			head = lines.Count;
			lines.AddRange([Section, "size=0", ""]);
		}
		var end = lines.FindIndex(head + 1, l => l.StartsWith('['));
		end = end < 0 ? lines.Count : end;
		while (end > head + 1 && lines[end - 1] == "") {
			--end;
		}
		var sizeAt = lines.FindIndex(head + 1, end - head - 1, l => l.StartsWith("size=", StringComparison.Ordinal));
		var size = sizeAt >= 0 && int.TryParse(lines[sizeAt].AsSpan(5), System.Globalization.NumberStyles.None, InvariantCulture, out var n) ? n : 0;
		var at = size + 1;
		var binary = Path.GetFullPath(a_binary).Replace('\\', '/');
		lines.InsertRange(end, [
			$@"{at}\arguments={QtText(a_arguments)}",
			$@"{at}\binary={QtText(binary)}",
			$@"{at}\hide=false",
			$@"{at}\ownicon=false",
			$@"{at}\steamAppID=",
			$@"{at}\title={QtText(a_title)}",
			$@"{at}\toolbar=false",
			$@"{at}\workingDirectory={QtText(Path.GetDirectoryName(binary)!.Replace('\\', '/'))}",
		]);
		if (sizeAt >= 0) {
			lines[sizeAt] = "size=" + at.ToString(InvariantCulture);
		} else {
			lines.Insert(head + 1, "size=" + at.ToString(InvariantCulture));
		}
		return string.Join(nl, lines);
	}

	// a title the list does not use yet
	static string FreeTitle(string a_name, HashSet<string> a_taken)
	{
		var title = a_name;
		for (var i = 2; a_taken.Contains(title); ++i) {
			title = $"{a_name} ({i})";
		}
		return title;
	}

	public static string BackupOf(Mo2Instance a_mo2) => a_mo2.IniPath + ".before tools were added";

	// the tools found but not listed, into Mod Organizer's list; returns their titles. Its ini as it was is kept beside it
	public static List<string> AddFound(Mo2Instance a_mo2, IEnumerable<Row> a_rows)
	{
		// every path read first (each process object let go), then asked: Any stops at the first match and would leave the rest held
		var running = Procs.ByImage("ModOrganizer.exe").Select(p => {
			using (p) {
				return Procs.ExePath(p);
			}
		}).ToList().Any(p => p == null || Files.SamePlace(p, a_mo2.Exe));
		// (with Vortex the list is this program's own)
		if (running && a_mo2.Vortex == null) {
			throw new Mo2BusyException(Reasons.CloseFirst);
		}
		var taken = a_mo2.Executables.Select(e => e.Title).ToHashSet(StringComparer.OrdinalIgnoreCase);
		var text = Files.ReadSharedText(a_mo2.IniPath);
		var added = new List<string>();
		foreach (var r in a_rows.Where(r => r.State == Found.NotListed && r.Binary != null)) {
			var title = FreeTitle(r.Tool.Name, taken);
			text = WithExecutable(text, title, r.Binary!, r.Tool.Arguments);
			taken.Add(title);
			added.Add(title);
		}
		if (added.Count > 0) {
			// a later add keeps the first copy too: never written over, so the ini as it was before any add stays
			Files.Copy(a_mo2.IniPath, Files.FreeFile(BackupOf(a_mo2)), false);
			Files.WriteAtomic(a_mo2.IniPath, text);
		}
		return added;
	}
}
