// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
using System.Diagnostics;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace ToolRunner;

// "Bug report" in the history: one zip holding what a bug report needs - the run's record and both its logs, the
// setup it ran, the crash notes, and the versions of the program, Windows, Mod Organizer, the game and each step's tool - with the
// player's own names masked (their Windows user name and the PC's name), ready to attach to an issue. Nothing is sent anywhere:
// the zip is the player's to post or not.
public static class BugReport
{
	public const string Issues = "https://github.com/izzybinbizzy/Tool-Runner/issues/new/choose";

	// a log can be long (a DynDOLOD run): only its last part goes in
	const int MaxBytes = 8 * 1024 * 1024;

	// the names a report never carries, longest first (so "Sam-PC" is masked before "Sam"); too short a name is left alone,
	// since it would mask parts of ordinary words
	public static List<(string Name, string Mask)> Names()
	{
		var outList = new List<(string, string)>();
		void Add(string? a_name, string a_mask)
		{
			if (a_name is { Length: >= 3 } && !outList.Any(o => string.Equals(o.Item1, a_name, StringComparison.OrdinalIgnoreCase))) {
				outList.Add((a_name, a_mask));
			}
		}
		Add(Environment.MachineName, "<this PC>");
		Add(Path.GetFileName(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)), "<player>");
		Add(Environment.UserName, "<player>");
		// (root's is an ordinary word)
		foreach (var home in LinuxHomes.Where(h => h != "/root")) {
			Add(home[(home.LastIndexOf('/') + 1)..], "<player>");
		}
		return outList.OrderByDescending(o => o.Item1.Length).ToList();
	}

	// the player's own user folder, however short its name ("C:\Users\Li" too) - masked before the names
	public static string UserFolder { get; set; } = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

	// ... and on Linux the one that is really theirs ("/home/sam"): under Proton Windows' own is called "steamuser", and every path
	// of the player's would go into the report with their name in it. As it is named, and where it really is ("/var/home/sam")
	public static IReadOnlyList<string> LinuxHomes { get; set; } = Wine.Here ? Wine.Homes() : [];

	static IEnumerable<string> UserFolders() => new[] { UserFolder, Files.ShortPath(UserFolder) }.OfType<string>()
		.Concat(LinuxHomes.SelectMany(h => new[] { "Z:" + h.Replace('/', '\\'), h })).Where(f => f.Length > 3);

	// every whole-word use of each name (any letter case) replaced by its mask - as written, and as a JSON file writes it (a run
	// record escapes letters such as "é" as \u00E9); the user folder itself first, in any of the ways a path is written: as it
	// is, as a JSON file writes it, with "/", as a web address has it (file:///C:/Users/Some%20One), and by the short name Windows keeps
	// beside a long one (C:\Users\SOMEON~1). And the player's name on Nexus, which Mod Organizer has in its title bar
	public static string Mask(string a_text, IEnumerable<(string Name, string Mask)> a_names)
	{
		foreach (var form in UserFolders().SelectMany(p => new[] {
			         p, p.Replace(@"\", @"\\"), System.Text.Json.JsonEncodedText.Encode(p).ToString(), p.Replace('\\', '/'),
			         string.Join('/', p.Split('\\', '/').Select((part, i) => i == 0 ? part : Uri.EscapeDataString(part))) }).Distinct().OrderByDescending(f => f.Length)) {
			// (a Linux path begins with its "/": the same letters further along in another path are not it)
			a_text = Regex.Replace(a_text, (form[0] == '/' ? @"(?<![\p{L}\p{N}])" : "") + Regex.Escape(form) + @"(?![\p{L}\p{N}])", "<user folder>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
		}
		foreach (var (name, mask) in a_names) {
			// (a player called "Tool" or "Runner": this program's own name says nothing of them, and has to stay readable)
			var ours = Brand.Name.Contains(name, StringComparison.OrdinalIgnoreCase) ? Regex.Escape(Brand.Name) + @"(?![\p{L}\p{N}])|" : "";
			foreach (var form in new[] { name, System.Text.Json.JsonEncodedText.Encode(name).ToString(), Uri.EscapeDataString(name) }.Distinct()) {
				a_text = Regex.Replace(a_text, @"(?<![\p{L}\p{N}])(?:" + ours + "(?<theirs>" + Regex.Escape(form) + @")(?![\p{L}\p{N}]))", m => m.Groups["theirs"].Success ? mask : m.Value,
					RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
			}
		}
		return Regex.Replace(a_text, @"(Mod Organizer v\d[\w.]*) \([^()\r\n]{1,80}\)", "$1 (<Nexus name>)", RegexOptions.CultureInvariant);
	}

	// only the last MaxBytes are read off the disk (a log of many gigabytes never comes into memory whole)
	static string ReadTail(string a_path)
	{
		using var fs = new FileStream(a_path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
		if (fs.Length <= MaxBytes) {
			var all = new byte[fs.Length];
			fs.ReadExactly(all);
			return Files.DecodeText(all);
		}
		fs.Seek(-MaxBytes, SeekOrigin.End);
		var bytes = new byte[MaxBytes];
		fs.ReadExactly(bytes);
		var tail = Encoding.UTF8.GetString(bytes);
		return "(only the last part of this file is here)\n" + tail[(tail.IndexOf('\n') + 1)..];
	}

	// A file of the report that is there but will not be read (Windows denied it, another program holds it whole): the report is
	// made without it, and says why in its place - a report about a setup Windows will not let be read is still made
	static string TailOrWhy(string a_path)
	{
		try {
			return ReadTail(a_path);
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			return "(this file could not be read: " + e.Message + ")";
		}
	}

	static string FileVersion(string? a_exe)
	{
		try {
			return a_exe != null && File.Exists(a_exe) ? FileVersionInfo.GetVersionInfo(a_exe) is { } v && !string.IsNullOrWhiteSpace(v.FileVersion) ? v.FileVersion! : "(no version)" : "(not found)";
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) {
			return "(not readable)";
		}
	}

	// the versions a report needs to be answered at all
	public static string About(string a_version, Setup? a_setup)
	{
		var lines = new List<string> {
			$"{Brand.Name} {a_version}",
			$"Windows: {RuntimeInformation.OSDescription} ({RuntimeInformation.OSArchitecture}), language {System.Globalization.CultureInfo.CurrentUICulture.Name}",
			$".NET: {RuntimeInformation.FrameworkDescription}",
			"Run as administrator: " + (Environment.IsPrivilegedProcess ? "yes" : "no"),
		};
		if (Wine.Here) {
			lines.Insert(1, "Linux: " + Wine.About());
		}
		if (a_setup != null) {
			// the setup file as it is now (a run keeps no copy of it): said so, since it may have been changed after the run
			lines.Add($"Setup: {a_setup.Name} (profile {a_setup.Profile}) - as it is now; it may have been changed since the run");
			lines.Add("Mod Organizer: " + FileVersion(a_setup.Mo2Exe));
			try {
				var mo2 = Mo2Instance.Load(a_setup.Mo2Exe, a_setup.Mo2Instance);
				lines.Add($"Game: {FileVersion(Path.Combine(mo2.GameDir, "SkyrimSE.exe"))} ({(Mo2Control.IsSteamGame(mo2.GameDir) ? "Steam" : "not Steam - GOG or another copy")})");
				lines.Add("Steps (on / off / hid = hidden, the tool's version):");
				foreach (var s in a_setup.Steps) {
					var (exe, version) = ToolInfo.Yours(mo2, new StepSettings(s.Settings));
					lines.Add($"  {(s.Hidden ? "hid" : s.On ? "on " : "off")} {StepCatalog.Name(s.Key)}: {(exe == null ? "(its program is not found)" : version == "" ? "(no version)" : version)}");
				}
			} catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException) {
				lines.Add("Mod Organizer's instance could not be read: " + e.Message);
			}
		}
		return string.Join(Environment.NewLine, lines) + Environment.NewLine;
	}

	// the zip, made in a_outDir; returns its path. a_run: the run it is about (null = only the program's own notes)
	public static string Make(string a_dataDir, Journal? a_run, string a_outDir, string a_version)
	{
		var names = Names();
		Setup? setup = null;
		var setupFile = a_run?.SetupFile;
		if (setupFile != null && File.Exists(setupFile)) {
			try {
				setup = Setup.Load(setupFile);
			} catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidDataException) {
				// (a setup that does not read is what the report may be about: it is made without it)
			}
		}
		var entries = new List<(string Name, string Text)> { ("about.txt", About(a_version, setup)) };
		if (a_run != null) {
			foreach (var f in new[] { "journal.json", "log.txt", RunLog.SimpleName }.Concat(ToolOutputs(a_run.Folder))) {
				var p = Path.Combine(a_run.Folder, f);
				if (File.Exists(p)) {
					entries.Add(("run\\" + f, TailOrWhy(p)));
				}
			}
		}
		if (setupFile != null && File.Exists(setupFile)) {
			entries.Add(("setup.json", TailOrWhy(setupFile)));
		}
		var crash = Path.Combine(a_dataDir, "crash.txt");
		if (File.Exists(crash)) {
			entries.Add(("crash.txt", TailOrWhy(crash)));
		}
		Directory.CreateDirectory(a_outDir);
		var zip = Path.Combine(a_outDir, $"{Brand.Name} bug report {DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss", InvariantCulture)}.zip");
		var tmp = zip + ".tmp";
		try {
			using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
			using (var z = new ZipArchive(fs, ZipArchiveMode.Create)) {
				foreach (var (name, text) in entries) {
					using var w = new StreamWriter(z.CreateEntry(name.Replace('\\', '/'), CompressionLevel.Optimal).Open(), new UTF8Encoding(false));
					w.Write(Mask(text, names));
				}
			}
			Files.Move(tmp, zip, true);
		} catch {
			Files.TryDelete(tmp);
			throw;
		}
		Tidy(a_outDir, zip);
		return zip;
	}

	// how the run keeps what one of its tools printed: "TreeLODGen output.txt"
	public const string ToolOutput = " output.txt";

	// what the tools printed is what tells why one of them failed
	static List<string> ToolOutputs(string a_folder)
	{
		try {
			return [.. Directory.GetFiles(a_folder, "*" + ToolOutput).Select(f => Path.GetFileName(f)).Order(StringComparer.OrdinalIgnoreCase)];
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			return [];
		}
	}

	// how many of its own zips stay in the folder (each holds megabytes of log, and nobody empties a folder they never open)
	public const int Kept = 10;

	// all but the newest Kept bug reports the program made (under any of its names) removed; a file of another name is never
	// touched, and a zip that will not go is left for the next time
	static void Tidy(string a_outDir, string a_new)
	{
		try {
			var own = new Regex("^(?:" + string.Join("|", Brand.AllNames.Select(Regex.Escape)) + @") bug report \d{4}-\d\d-\d\d \d\d-\d\d-\d\d\.zip$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
			foreach (var old in new DirectoryInfo(a_outDir).GetFiles("*.zip").Where(f => own.IsMatch(f.Name) && !Files.SamePath(f.FullName, a_new))
				         .OrderByDescending(f => f.LastWriteTimeUtc).Skip(Kept - 1)) {
				Files.TryDelete(old.FullName);
			}
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
		}
	}
}
