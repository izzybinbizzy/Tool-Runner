// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
using System.Text.RegularExpressions;

namespace ToolRunner;

// A Mod Organizer 2 instance read off its ModOrganizer.ini: where the mods, profiles, overwrite and downloads are, the game
// folder, and the Executables list (title -> program) the runner starts tools through.
public sealed partial record Mo2Executable(string Title, string Binary, string Arguments, string WorkingDirectory);

public sealed partial class Mo2Instance
{
	public string Exe { get; }
	public string IniPath { get; }
	// the instance's folder, where its ModOrganizer.ini is (the base folder holds the mods and can be another)
	public string IniDir => Path.GetDirectoryName(IniPath)!;
	public string BaseDir { get; }
	public string ModsDir { get; }
	public string ProfilesDir { get; }
	public string OverwriteDir { get; }
	public string DownloadsDir { get; }
	public string GameDir { get; }
	public string GameName { get; }
	public string SelectedProfile { get; }
	// the language picked in its settings ("" = it follows Windows')
	public string Language { get; }
	// a global instance's name (its folder under %LOCALAPPDATA%\ModOrganizer) - passed to MO2 as -i; null for a portable one
	public string? GlobalName { get; }
	// where Mod Organizer keeps its global instances (the tests point it at a folder of their own)
	public static Func<string> GlobalRoot { get; set; } = () => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ModOrganizer");
	// Root Builder installed in this Mod Organizer and not switched off: it copies the ticked mods' Root folders into the game
	// folder itself when Mod Organizer starts the game (a launcher in a Root folder is found that way)
	public bool RootBuilderOn { get; }
	// Whether it puts this file (by its place under a Root folder) into the game folder itself as a program starts: copied or linked. One it
	// only maps is seen by the program that runs, never by Mod Organizer, which then cannot start it ("does not exist": asked of the real
	// one). A file goes the way of the lowest number among those whose patterns hold it, copying before linking before mapping
	// (its rootbuilder_data.py and rootbuilder_paths.py, 5.1.1)
	public bool RootOnDisk(string a_rel)
	{
		if (!RootBuilderOn) {
			return false;
		}
		int? Way(string a_files, string a_usual, string a_priority, int a_number) => (PluginSetting("RootBuilder", a_files) ?? a_usual).Split(',').Any(p => RootMatches(p, a_rel)) ?
			int.TryParse(PluginSetting("RootBuilder", a_priority), out var n) ? n : a_number : null;
		var best = new[] { Way("copyfiles", "**", "copypriority", 1), Way("linkfiles", "", "linkpriority", 2) }.OfType<int>().DefaultIfEmpty(int.MaxValue).Min();
		return best != int.MaxValue && !(Way("usvfsfiles", "", "usvfspriority", 3) is { } mapped && mapped < best) && !(PluginSetting("RootBuilder", "exclusions") ?? "").Split(',').Any(p => RootMatches(p, a_rel));
	}

	// one of its patterns against a place: "**" any depth, "*" and "?" within a name, a folder all that is in it, or "r:" and a regular expression
	public static bool RootMatches(string a_pattern, string a_rel)
	{
		var rel = a_rel.Replace('/', '\\');
		try {
			if (a_pattern.StartsWith("r:", StringComparison.Ordinal)) {
				return Regex.IsMatch(rel, "^(?:" + a_pattern.Replace("r:", "", StringComparison.Ordinal) + ")", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
			}
			var parts = a_pattern.Split('/', '\\').Where(p => p is not ("" or ".")).ToList();
			if (parts.Count == 0) {
				return false;
			}
			var last = parts[^1] == "**";
			var said = string.Concat(parts.Take(last ? parts.Count - 1 : parts.Count).Select((p, i) => p == "**" ? @"(?:[^\\]+\\)*" :
				Regex.Replace(Regex.Escape(p), @"\\\*|\\\?", m => m.Value == @"\*" ? @"[^\\]*" : @"[^\\]") + (last || i < parts.Count - 1 ? @"\\" : "")));
			return Regex.IsMatch(rel, "^" + said + (last ? "" : @"(?:\\|$)"), RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
		} catch (Exception e) when (e is ArgumentException or RegexMatchTimeoutException) {
			return false;
		}
	}
	// a plugin of Mod Organizer's is not switched off, nor its Python plugin loader (every plugin asked about here is a Python one)
	public bool PluginOn(string a_plugin) => !Off(a_plugin) && !Off("Python Proxy");
	// one setting of a plugin, as Mod Organizer keeps it (null: it stands as the plugin made it)
	public string? PluginSetting(string a_plugin, string a_key) => _sections.TryGetValue("Plugins", out var s) ? s.GetValueOrDefault(a_plugin + "\\" + a_key) : null;
	bool Off(string a_plugin) => _sections.TryGetValue("PluginPersistance", out var s) && s.GetValueOrDefault(a_plugin + @"\enabled") is { } v && v.Equals("false", StringComparison.OrdinalIgnoreCase);
	readonly Dictionary<string, Dictionary<string, string>> _sections;
	public IReadOnlyList<Mo2Executable> Executables { get; }
	// the setup's mod manager is Vortex: this instance is the folder kept level with it (Vortex.cs). Null for Mod Organizer
	public Vortex? Vortex { get; private init; }

	// this instance for the runs of a_setup: Vortex is told which mods are its outputs, and in which order they win
	public Mo2Instance Making(Setup a_setup)
	{
		if (Vortex is { } vortex) {
			vortex.Outputs = a_setup.Outputs;
		}
		return this;
	}

	// where a tool that is still open may have written a file of the game's Data folder: the overwrite, with Vortex Data itself
	public IEnumerable<string> ToolWrites(string a_rel) =>
		Vortex == null ? [Path.Combine(OverwriteDir, a_rel)] : [Path.Combine(OverwriteDir, a_rel), Path.Combine(GameDir, "Data", a_rel)];

	// Where a tool's own file under Data stands, which it makes and finds again: in the overwrite. With Vortex, one from the tool's
	// starts by hand stands in Data itself, in no mod, and that is the one it goes on reading and writing
	public string Kept(string a_rel) => Path.Combine(OverwriteDir, a_rel) is var over && Vortex is { } vortex && !File.Exists(over) && vortex.Seen(a_rel) is { } seen &&
		!Files.IsUnder(seen, ModsDir) ? seen : over;

	// how many files the game has put into a folder of Data since the step began (a mod of the player's that holds that folder too keeps
	// Vortex's from standing in the overwrite at once)
	public int CountWritten(string a_folder) => Files.CountFiles(Path.Combine(OverwriteDir, a_folder)) + (Vortex?.Written(a_folder).Count() ?? 0);

	// never opened yet (Mod Organizer writes "false" once its first questions are answered; no word of it reads as true to it),
	// and the version that opened this instance last ("": not said)
	public bool NeverOpened { get; }
	public string LastOpenedWith { get; }

	Mo2Instance(string a_exe, string a_ini, Dictionary<string, Dictionary<string, string>> a_sections)
	{
		Exe = a_exe;
		IniPath = a_ini;
		_sections = a_sections;
		string Get(string a_section, string a_key) =>
			a_sections.TryGetValue(a_section, out var s) && s.TryGetValue(a_key, out var v) ? v : "";
		var iniDir = Path.GetDirectoryName(a_ini)!;
		GlobalName = string.Equals(Path.GetDirectoryName(Path.GetFullPath(iniDir)), Path.TrimEndingDirectorySeparator(Path.GetFullPath(GlobalRoot())), StringComparison.OrdinalIgnoreCase) ? Path.GetFileName(iniDir) : null;
		var baseDir = Get("Settings", "base_directory");
		BaseDir = Full(baseDir == "" ? iniDir : baseDir, iniDir);
		string Dir(string a_key, string a_default)
		{
			var v = Get("Settings", a_key);
			v = v == "" ? a_default : v;
			return Full(v.Replace("%BASE_DIR%", BaseDir, StringComparison.OrdinalIgnoreCase), BaseDir);
		}
		ModsDir = Dir("mod_directory", "%BASE_DIR%/mods");
		ProfilesDir = Dir("profiles_directory", "%BASE_DIR%/profiles");
		OverwriteDir = Dir("overwrite_directory", "%BASE_DIR%/overwrite");
		DownloadsDir = Dir("download_directory", "%BASE_DIR%/downloads");
		GameDir = Full(Get("General", "gamePath"), iniDir);
		GameName = Get("General", "gameName");
		SelectedProfile = Get("General", "selected_profile");
		Language = Get("Settings", "language");
		NeverOpened = !Get("General", "first_start").Equals("false", StringComparison.OrdinalIgnoreCase);
		LastOpenedWith = Get("General", "version");
		// A plugin switched off in Mod Organizer's plugin list is kept in [PluginPersistance] under its name (ReadQtIni undoes the
		// %20); its own settings in [Plugins]. Root Builder's parts go by its main switch alone (Mod Organizer asks a plugin's master, never
		// the part), and it puts files in at a start only with its "autobuild" on. Each asked of the real one: Runner.Tests/Live.cs
		var plugins = Path.Combine(Path.GetDirectoryName(a_exe)!, "plugins");
		bool Never(string a_setting) => Get("Plugins", @"RootBuilder\" + a_setting) is var v && (v == "0" || v.Equals("false", StringComparison.OrdinalIgnoreCase));
		RootBuilderOn = (Directory.Exists(Path.Combine(plugins, "rootbuilder")) || File.Exists(Path.Combine(plugins, "rootbuilder.py"))) &&
			PluginOn("RootBuilder") && !Never("enabled") && !Never("autobuild");
		var exes = new List<Mo2Executable>();
		if (a_sections.TryGetValue("customExecutables", out var ce)) {
			_ = int.TryParse(ce.GetValueOrDefault("size"), out var n);
			// (never more rows than the section has keys: a damaged "size" is not counted to)
			for (int i = 1; i <= Math.Min(n, ce.Count); ++i) {
				var title = ce.GetValueOrDefault($"{i}\\title") ?? "";
				if (title != "") {
					exes.Add(new Mo2Executable(title, Full(ce.GetValueOrDefault($"{i}\\binary") ?? "", iniDir),
						ce.GetValueOrDefault($"{i}\\arguments") ?? "", ce.GetValueOrDefault($"{i}\\workingDirectory") ?? ""));
				}
			}
		}
		Executables = exes;
	}

	static string Full(string a_path, string a_relativeTo)
	{
		if (a_path == "") {
			return "";
		}
		var p = a_path.Replace('/', '\\');
		return Path.GetFullPath(Path.IsPathRooted(p) ? p : Path.Combine(a_relativeTo, p));
	}

	// A value as MO2 (Qt) writes it into its ini: \" for a quote, \\ for a backslash, \n \t \0 and their like, and every
	// character it will not write plainly as \x and its number in hex - as many hex digits as follow, which is how Qt reads
	// them back (it writes the next character as an escape too when that one is a hex digit). Read off a real ModOrganizer.ini:
	// "\0l\0o\0g\0\x44\0o\0\x63\0k". Without this a game or a tool in a folder with an accent or a non-Latin letter read as a
	// path nobody typed, and the pre-check found no game.
	public static string Unescape(string a_v)
	{
		var sb = new System.Text.StringBuilder(a_v.Length);
		for (int i = 0; i < a_v.Length; ++i) {
			if (a_v[i] != '\\' || i + 1 >= a_v.Length) {
				sb.Append(a_v[i]);
				continue;
			}
			var c = a_v[++i];
			if (c == 'x') {
				var n = 0;
				var any = false;
				while (i + 1 < a_v.Length && Uri.IsHexDigit(a_v[i + 1])) {
					var d = a_v[++i];
					n = (n << 4 | (d <= '9' ? d - '0' : (d | 0x20) - 'a' + 10)) & 0xFFFF;
					any = true;
				}
				sb.Append(any ? (char)n : 'x');
			} else if (c is >= '0' and <= '7') {
				var n = c - '0';
				while (i + 1 < a_v.Length && a_v[i + 1] is >= '0' and <= '7') {
					n = (n << 3 | (a_v[++i] - '0')) & 0xFFFF;
				}
				sb.Append((char)n);
			} else {
				sb.Append(c switch {
					'n' => '\n', 'r' => '\r', 't' => '\t', 'a' => '\a', 'b' => '\b', 'f' => '\f', 'v' => '\v',
					_ => c,
				});
			}
		}
		return sb.ToString();
	}

	public string ProfileDir(string a_profile) => Path.Combine(ProfilesDir, a_profile);
	public string ModDir(string a_mod) => Path.Combine(ModsDir, a_mod);

	// The mod a file or a folder is in, and its place in it (its place in the game's Data folder, too). Null: in none
	public (string Mod, string Inside)? PlaceOf(string a_path)
	{
		if (!Files.IsUnder(a_path, ModsDir)) {
			return null;
		}
		var parts = Path.GetRelativePath(ModsDir, a_path).Split(Path.DirectorySeparatorChar, 2);
		return (parts[0], parts.ElementAtOrDefault(1) ?? "");
	}

	// what Mod Organizer keeps of a mod in the mod's own meta.ini (null: nothing under that key)
	public static string? Recorded(string a_modDir, string a_key)
	{
		var meta = Path.Combine(a_modDir, "meta.ini");
		return !File.Exists(meta) ? null : Files.ReadSharedText(meta).Split('\n').Select(l => l.Trim())
			.FirstOrDefault(l => l.StartsWith(a_key + "=", StringComparison.OrdinalIgnoreCase))?[(a_key.Length + 1)..];
	}

	public Mo2Executable? Executable(string a_title) =>
		Executables.FirstOrDefault(e => string.Equals(e.Title, a_title, StringComparison.OrdinalIgnoreCase));

	public IEnumerable<string> Profiles() =>
		Directory.Exists(ProfilesDir) ? Directory.GetDirectories(ProfilesDir).Select(Path.GetFileName).OfType<string>().Order() : [];

	// The instance of ModOrganizer.exe: the instance folder the setup names (a_instanceDir); with none named, a ModOrganizer.ini
	// beside the exe (portable). For a Vortex.exe a_instanceDir is Vortex's data folder (none named: its usual one)
	public static Mo2Instance Load(string a_mo2Exe, string? a_instanceDir = null)
	{
		if (!File.Exists(a_mo2Exe)) {
			// (a setup just brought in names none yet)
			throw new FileNotFoundException(string.IsNullOrWhiteSpace(a_mo2Exe) ? Reasons.Mo2Unset : Reasons.Of(Reasons.Mo2NotThere, a_mo2Exe));
		}
		if (Vortex.Is(a_mo2Exe)) {
			var (vortex, own) = Vortex.Open(a_instanceDir);
			return new Mo2Instance(Path.GetFullPath(a_mo2Exe), own, ReadQtIni(Files.ReadSharedText(own))) { Vortex = vortex };
		}
		var exeDir = Path.GetDirectoryName(Path.GetFullPath(a_mo2Exe))!;
		string? ini = null;
		if (!string.IsNullOrWhiteSpace(a_instanceDir)) {
			// the instance the setup names, or none: with its file gone (the folder moved or renamed), the instance beside the
			// program is never read in its place - a profile of the same name there is another player's load order
			ini = Path.Combine(a_instanceDir, "ModOrganizer.ini");
			if (!File.Exists(ini)) {
				throw new FileNotFoundException(Reasons.Of(Reasons.NoIniIn, a_instanceDir));
			}
		} else if (File.Exists(Path.Combine(exeDir, "ModOrganizer.ini"))) {
			ini = Path.Combine(exeDir, "ModOrganizer.ini");
		}
		if (ini == null) {
			throw new FileNotFoundException(Reasons.NoIni);
		}
		var bytes = Files.ReadPatiently(ini);
		if (Files.Damage(bytes) is { } how) {
			throw new IOException(DamagedText(ini, how));
		}
		var sections = ReadQtIni(Files.DecodeText(bytes));
		try {
			return new Mo2Instance(Path.GetFullPath(a_mo2Exe), ini, sections);
		} catch (ArgumentException e) {
			// ("\0" is how the file writes a null character: in a path of its it is damage, and .NET names neither the file nor the path)
			throw new IOException(DamagedText(ini, Reasons.BadPath), e);
		}
	}

	// (read as it stands, a mod list of zeros is one without mods, and hours of LOD were built for that)
	public static string DamagedText(string a_file, string a_how) => Reasons.Of(Reasons.Damaged, Path.GetFileName(a_file), a_how, a_file);

	// the lists of a profile that are damaged, in words: nothing is built from them, and nothing written into them. (archives.txt and
	// the others may well be empty: Mod Organizer puts its own line at the top of these three)
	static readonly string[] s_lists = ["modlist.txt", "plugins.txt", "loadorder.txt"];

	public IEnumerable<string> DamagedLists(string a_profile)
	{
		foreach (var file in s_lists.Select(n => Path.Combine(ProfileDir(a_profile), n)).Where(File.Exists)) {
			if (Files.Damage(Files.ReadPatiently(file)) is { } how) {
				yield return DamagedText(file, how);
			}
		}
	}

	// the global instances MO2 keeps under %LOCALAPPDATA%\ModOrganizer (for the setup's instance picker)
	public static IEnumerable<string> GlobalInstances()
	{
		var root = GlobalRoot();
		// a folder that cannot be listed holds no instance this program could use
		return Files.Or([], () => Directory.Exists(root) ? Directory.GetDirectories(root).Where(d => File.Exists(Path.Combine(d, "ModOrganizer.ini"))).ToList() : []);
	}

	// Qt's INI flavour: [section], key=value, values may be @ByteArray(...) with backslashes doubled, keys may hold %20
	public static Dictionary<string, Dictionary<string, string>> ReadQtIni(string a_text)
	{
		var sections = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
		var current = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		sections["General"] = current;
		foreach (var raw in a_text.Split('\n')) {
			var line = raw.TrimEnd('\r');
			if (line.Length == 0 || line[0] == ';' || line[0] == '#') {
				continue;
			}
			if (line[0] == '[' && line.EndsWith(']')) {
				var name = Uri.UnescapeDataString(line[1..^1]);
				if (!sections.TryGetValue(name, out current!)) {
					current = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
					sections[name] = current;
				}
				continue;
			}
			var eq = line.IndexOf('=');
			if (eq <= 0) {
				continue;
			}
			current[Uri.UnescapeDataString(line[..eq].Trim())] = QtValue(line[(eq + 1)..].Trim());
		}
		return sections;
	}

	// A value as Qt reads it (its QSettings: iniEscapedString and variantToString). The quotes come off first: Qt puts them
	// round the WHOLE value when it holds a comma, a semicolon or an equals sign, "@ByteArray(" included - looked for inside
	// it, a game in "D:\Games, Mods" was read as a folder called "@ByteArray(D:". Then the escapes are undone once, in one pass
	// (a second pass turned an argument's \\server into \server). An @ByteArray holds bytes - each character written stands
	// for one - and the text in it (the game's folder) is UTF-8; "@Invalid()" is no value, and a text that begins with "@" was
	// written with a second one before it
	static string QtValue(string a_v)
	{
		var v = a_v.Length >= 2 && a_v[0] == '"' && a_v[^1] == '"' ? a_v[1..^1] : a_v;
		var m = ByteArray().Match(v);
		if (!m.Success) {
			return v == "@Invalid()" ? "" : Unescape(v.StartsWith("@@", StringComparison.Ordinal) ? v[1..] : v);
		}
		var text = Unescape(m.Groups[1].Value);
		// (bytes that are no UTF-8 text - a window's saved place - stay as they were read)
		return text.All(c => c <= 0xFF) ? Files.DecodeName(System.Text.Encoding.Latin1.GetBytes(text), System.Text.Encoding.Latin1) : text;
	}

	[GeneratedRegex(@"^@ByteArray\((.*)\)$")]
	private static partial Regex ByteArray();
}
