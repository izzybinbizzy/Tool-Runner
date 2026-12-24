using System.Text.RegularExpressions;

namespace ToolRunner;

// A Mod Organizer 2 instance read off its ModOrganizer.ini: where the mods, profiles, overwrite and downloads are, the game
// folder, and the Executables list (title -> program) the runner starts tools through.
public sealed partial record Mo2Executable(string Title, string Binary, string Arguments, string WorkingDirectory);

public sealed partial class Mo2Instance
{
	public string Exe { get; }
	public string IniPath { get; }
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
	// Root Builder there with its automatic build on: before each program Mod Organizer starts it copies every ticked mod's Root folder into
	// the game folder, and when the program ends it takes them out again
	public bool RootBuilderBuilds { get; }
	// a global instance's name (its folder under %LOCALAPPDATA%\ModOrganizer) - passed to MO2 as -i; null for a portable one
	public string? GlobalName { get; }
	public IReadOnlyList<Mo2Executable> Executables { get; }

	// never opened yet (Mod Organizer writes "false" once its first questions are answered; no word of it reads as true to it),
	// and the version that opened this instance last ("": not said)
	public bool NeverOpened { get; }
	public string LastOpenedWith { get; }

	Mo2Instance(string a_exe, string a_ini, Dictionary<string, Dictionary<string, string>> a_sections)
	{
		Exe = a_exe;
		IniPath = a_ini;
		string Get(string a_section, string a_key) =>
			a_sections.TryGetValue(a_section, out var s) && s.TryGetValue(a_key, out var v) ? v : "";
		var iniDir = Path.GetDirectoryName(a_ini)!;
		var globalRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ModOrganizer");
		GlobalName = string.Equals(Path.GetDirectoryName(Path.GetFullPath(iniDir)), globalRoot, StringComparison.OrdinalIgnoreCase) ? Path.GetFileName(iniDir) : null;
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
		// on unless the ini says otherwise: Mod Organizer writes a plugin's setting only once it has changed, and Root Builder's own default is on.
		// A plugin switched off in Mod Organizer's plugin list is kept in [PluginPersistance] under its name (a space written %20): Root
		// Builder itself, or its Autobuild part, which builds before a program and clears after it (ReadQtIni has undone the %20)
		bool Off(string a_section, string a_key) => Get(a_section, a_key).Equals("false", StringComparison.OrdinalIgnoreCase);
		RootBuilderBuilds = Directory.Exists(Path.Combine(Path.GetDirectoryName(a_exe)!, "plugins", "rootbuilder")) &&
			!Off("Plugins", @"RootBuilder\autobuild") && !Off("Plugins", @"RootBuilder\enabled") &&
			!Off("PluginPersistance", @"RootBuilder\enabled") && !Off("PluginPersistance", @"RootBuilder Autobuild\enabled");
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
					n = (n << 4 | Convert.ToInt32(a_v[++i].ToString(), 16)) & 0xFFFF;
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

	public Mo2Executable? Executable(string a_title) =>
		Executables.FirstOrDefault(e => string.Equals(e.Title, a_title, StringComparison.OrdinalIgnoreCase));

	public IEnumerable<string> Profiles() =>
		Directory.Exists(ProfilesDir) ? Directory.GetDirectories(ProfilesDir).Select(Path.GetFileName).OfType<string>().Order() : [];

	// how Root Builder names a folder for a path or a version (the add-on's path_safe says the same)
	public static string RootBuilderFolderName(string a_text)
	{
		var name = a_text.Replace(' ', '_').Replace('.', '_');
		foreach (var unsafeChar in "<>:|*\\/?\"") {
			name = name.Replace(unsafeChar.ToString(), "", StringComparison.Ordinal);
		}
		return name;
	}

	// its files in the game folder now? Root Builder keeps BuildData.json in its data folder from a build until its clear. a_sinceUtc:
	// only a mark written since then counts (a build made for a program started after it)
	public bool RootBuilderDeployed(DateTime? a_sinceUtc = null)
	{
		bool Counts(string a_mark) => File.Exists(a_mark) && (a_sinceUtc is not { } since || File.GetLastWriteTimeUtc(a_mark) >= since);
		var data = Path.Combine(Path.GetDirectoryName(Exe)!, "plugins", "data", "RootBuilder");
		try {
			if (!Directory.Exists(data)) {
				return false;
			}
			// its folder for this game and version: a mark left by another copy or version says nothing about this one
			var game = Path.Combine(GameDir, "SkyrimSE.exe");
			var version = File.Exists(game) ? System.Diagnostics.FileVersionInfo.GetVersionInfo(game).FileVersion ?? "" : "";
			var mine = Path.Combine(data, RootBuilderFolderName(GameDir), RootBuilderFolderName(version));
			return Directory.Exists(mine) ? Counts(Path.Combine(mine, "BuildData.json")) : Directory.EnumerateFiles(data, "BuildData.json", SearchOption.AllDirectories).Any(Counts);
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			// not known: never read as cleared, so the wait runs to its limit and says so
			return true;
		}
	}

	// The instance of ModOrganizer.exe: the instance folder the setup names (a_instanceDir); with none named, a ModOrganizer.ini
	// beside the exe (portable)
	public static Mo2Instance Load(string a_mo2Exe, string? a_instanceDir = null)
	{
		if (!File.Exists(a_mo2Exe)) {
			throw new FileNotFoundException("Mod Organizer was not found at " + a_mo2Exe);
		}
		var exeDir = Path.GetDirectoryName(Path.GetFullPath(a_mo2Exe))!;
		string? ini = null;
		if (!string.IsNullOrWhiteSpace(a_instanceDir)) {
			// the instance the setup names, or none: with its file gone (the folder moved or renamed), the instance beside the
			// program is never read in its place - a profile of the same name there is another player's load order
			ini = Path.Combine(a_instanceDir, "ModOrganizer.ini");
			if (!File.Exists(ini)) {
				throw new FileNotFoundException($"No ModOrganizer.ini in the instance folder {a_instanceDir} - pick the instance folder again in the setup");
			}
		} else if (File.Exists(Path.Combine(exeDir, "ModOrganizer.ini"))) {
			ini = Path.Combine(exeDir, "ModOrganizer.ini");
		}
		if (ini == null) {
			throw new FileNotFoundException("No ModOrganizer.ini beside Mod Organizer or in the instance folder - pick the instance folder in the setup");
		}
		return new Mo2Instance(Path.GetFullPath(a_mo2Exe), ini, ReadQtIni(Files.ReadSharedText(ini)));
	}

	// the global instances MO2 keeps under %LOCALAPPDATA%\ModOrganizer (for the setup's instance picker)
	public static IEnumerable<string> GlobalInstances()
	{
		var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ModOrganizer");
		try {
			return Directory.Exists(root) ? Directory.GetDirectories(root).Where(d => File.Exists(Path.Combine(d, "ModOrganizer.ini"))).ToList() : [];
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			// a folder that cannot be listed holds no instance this program could use
			return [];
		}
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
		if (text.Any(c => c > 0x7F) && text.All(c => c <= 0xFF)) {
			try {
				return new System.Text.UTF8Encoding(false, true).GetString(System.Text.Encoding.Latin1.GetBytes(text));
			} catch (System.Text.DecoderFallbackException) {
				// bytes that are no UTF-8 text (a window's saved place): as they were read
			}
		}
		return text;
	}

	[GeneratedRegex(@"^@ByteArray\((.*)\)$")]
	private static partial Regex ByteArray();
}
