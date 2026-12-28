// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
using System.Text.Json;
using System.Text.RegularExpressions;
using ToolRunner.Steps;

namespace ToolRunner;

// The tools' own settings, never their windows. "Learn": the tool's OWN window opens through Mod Organizer, the player sets
// it up and closes it, and every settings file it wrote is kept with the setup. Every run puts those files in place before
// the tool starts (each live file kept in the run record first) and the player's own back after. Nothing of a tool's window
// is copied.
public static partial class ToolSettings
{
	public sealed class LearnedFile
	{
		public string Live { get; set; } = "";
		public string Stored { get; set; } = "";
		// when the tool last wrote it (UTC), so a file kept again unchanged keeps its own age (null: a record from before)
		public DateTime? Written { get; set; }
	}

	public sealed class Learned
	{
		public string Step { get; set; } = "";
		public string Tool { get; set; } = "";
		public DateTime At { get; set; }
		public List<LearnedFile> Files { get; set; } = [];
		// what the tool's own window was set to, read off its debug log (TexGen / DynDOLOD keep no file of them); a later run
		// that used other values is said in the run's notes
		public Dictionary<string, string> Values { get; set; } = [];
		// the earlier tools whose output was not built yet when this tool was set up: its window could not offer what needs them
		// (DynDOLOD's Grass LOD a grass cache and TexGen's grass billboards), so once they are built it is set up again
		public List<string> NotBuilt { get; set; } = [];
	}

	// a tool that writes every value of its window into its debug log as "[ListVars] <Debug: Name: Value>" (DynDOLOD's tools):
	// that log, the newest "<Tool>_*_Debug_log.txt" in its Logs folder
	public static string? VarsLog(string a_exe, string a_step)
	{
		var prefix = a_step switch { "texgen" => "TexGen_", "dyndolod" => "DynDOLOD_", _ => null };
		var logs = Path.Combine(Path.GetDirectoryName(a_exe) ?? "", "Logs");
		if (prefix == null || !Directory.Exists(logs)) {
			return null;
		}
		return new DirectoryInfo(logs).EnumerateFiles(prefix + "*_Debug_log.txt").OrderByDescending(f => f.LastWriteTimeUtc).FirstOrDefault()?.FullName;
	}

	[GeneratedRegex(@"\[ListVars\] <Debug: (?<n>[^:<>]+): (?<v>.*)>\s*$")]
	private static partial Regex ListVar();

	// The values of the LAST run in that log (a name seen again later wins). Read line by line, never the whole log at once:
	// DynDOLOD's debug log of a large load order is hundreds of megabytes: never held in memory whole
	public static Dictionary<string, string> ReadVars(string a_log)
	{
		var outMap = new Dictionary<string, string>(StringComparer.Ordinal);
		using var fs = new FileStream(a_log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16, FileOptions.SequentialScan);
		// how it is written, judged by its beginning (up to the last whole line of the first 64 KB)
		var head = new byte[(int)Math.Min(fs.Length, 1 << 16)];
		var got = fs.ReadAtLeast(head, head.Length, false);
		var cut = got == fs.Length ? got : Math.Max(0, Array.LastIndexOf(head, (byte)'\n', Math.Max(0, got - 1)) + 1);
		Files.DecodeText(head[..(cut == 0 ? got : cut)], out var how);
		fs.Position = 0;
		using var reader = new StreamReader(fs, how, detectEncodingFromByteOrderMarks: true);
		while (reader.ReadLine() is { } line) {
			if (!line.Contains("[ListVars]", StringComparison.Ordinal)) {
				continue;
			}
			var m = ListVar().Match(line);
			if (m.Success) {
				outMap[m.Groups["n"].Value.Trim()] = m.Groups["v"].Value.Trim();
			}
		}
		return outMap;
	}

	// after a run of the step: the values its window ran with against the ones learned - a difference is said, never a failure
	public static List<string> CheckValues(RunContext a_ctx, string a_step, DateTime a_since)
	{
		var l = Load(a_ctx.Setup, a_step);
		var s = new StepSettings(a_ctx.Setup.StepSettings(a_step) ?? []);
		var exe = s.Str("exe") ?? a_ctx.Mo2.Executable(s.Str("executable") ?? "")?.Binary;
		if (l == null || l.Values.Count == 0 || exe == null || VarsLog(exe, a_step) is not { } log || File.GetLastWriteTimeUtc(log) < a_since.ToUniversalTime()) {
			return [];
		}
		Dictionary<string, string> now;
		try {
			now = ReadVars(log);
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			a_ctx.Log.Warn($"{l.Tool}'s values could not be compared with the learned ones - its log did not read ({e.Message})");
			return [];
		}
		var diff = l.Values.Where(kv => now.TryGetValue(kv.Key, out var v) && v != kv.Value)
			.Select(kv => $"{kv.Key} {now[kv.Key]} (learned {kv.Value})").ToList();
		if (diff.Count > 0) {
			var text = $"{l.Tool} ran with values other than the ones learned from its window: {string.Join(", ", diff.Take(10))}{(diff.Count > 10 ? $" and {diff.Count - 10} more" : "")}" +
				" - set them in the tool's window and set the tool up again (Tools, on the left of the window) if that is not intended";
			a_ctx.Log.Warn(text);
			a_ctx.Journal.Notes.Add(text);
		}
		return diff;
	}

	// what a settings file looks like (a tool's logs, caches and outputs are not)
	static readonly string[] Kinds = [".ini", ".json", ".xml", ".cfg", ".toml", ".yaml", ".yml", ".conf"];
	static readonly string[] SkipDirs = ["logs", "log", "cache", "temp", "tmp", "backup", "backups", "shadercache", "meshes", "textures"];
	static readonly JsonSerializerOptions Pretty = JsonWrite.Indented;

	// The Configs folder: every tool setting kept from a tool's window, one folder per setup and one per step in it. It stands
	// beside the Setups folder in the program's data folder. A setup kept in any other folder has a "Setup Configs" folder inside
	// that folder: named "Configs" too, a setup kept in the data folder itself would share its folder with the setup of the same
	// name in Setups, and each one's Keep would replace the other's settings
	public const string ConfigsName = "Configs";
	public const string OtherConfigsName = "Setup Configs";
	const string OldConfigsName = "learned settings";

	public static string ConfigsDir(string a_setupsDir) => DataOf(a_setupsDir) is { } data ? Path.Combine(data, ConfigsName) : Path.Combine(a_setupsDir, OtherConfigsName);

	// the program's data folder a Setups folder stands in (null: the setup is kept somewhere else)
	static string? DataOf(string a_setupsDir) => Path.GetFileName(Path.TrimEndingDirectorySeparator(a_setupsDir)).Equals("Setups", StringComparison.OrdinalIgnoreCase)
		? Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(a_setupsDir)) : null;

	// A setup's own folder in Configs. One kept by an older version ("learned settings" beside the setups) moves in the first
	// time it is asked for; one that cannot move is used where it is, so nothing kept is ever lost
	public static string SetupConfigs(string a_setupFile)
	{
		var setups = Path.GetDirectoryName(a_setupFile) ?? "";
		var stem = Path.GetFileNameWithoutExtension(a_setupFile);
		var now = Path.Combine(ConfigsDir(setups), stem);
		var oldRoot = Path.Combine(setups, OldConfigsName);
		var old = Path.Combine(oldRoot, stem);
		if (Directory.Exists(now) || !Directory.Exists(old)) {
			return now;
		}
		// moved whole or not at all: one rename on the same volume; across volumes a whole copy beside it first, which takes the
		// new name in one rename only once every file is in (a move file by file that stops half way leaves a part set under the
		// new name, and every later look takes that part for the whole)
		// The copy's folder is this move's alone, by a name made for it: one named after the setup ("<name> (moving in)") is also
		// the folder of a setup that has that name, and clearing it away would take that setup's settings with it
		var staging = Path.Combine(ConfigsDir(setups), $".moving in {Guid.NewGuid():N}");
		// it writes in the program's data: under the same hold as every save, and never in a data folder that has moved away
		// meanwhile (a folder made there would bring the old data folder back)
		using var hold = DataFolder.HoldWrites();
		if (Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(setups)) is { } data && DataFolder.WhyNotWritable(data) != null) {
			return old;
		}
		try {
			Directory.CreateDirectory(ConfigsDir(setups));
			try {
				Directory.Move(old, now);
				return Tidy(oldRoot, now);
			} catch (IOException) when (Directory.Exists(old) && !Directory.Exists(now)) {
				// another volume (or one reached under two names): copied below
			}
			SetupFiles.CopyTree(old, staging);
			Directory.Move(staging, now);
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			try {
				if (Directory.Exists(staging)) {
					Files.DeleteDir(staging);
				}
			} catch (Exception e2) when (e2 is IOException or UnauthorizedAccessException) {
				// a part copy left under its own name is never read as a set
			}
			return Directory.Exists(now) ? now : old;
		}
		try {
			// the old set goes only once the whole copy stands under the new name; one that cannot go yet is never read again
			Files.DeleteDir(old);
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			// left beside the new set, it only takes room
		}
		return Tidy(oldRoot, now);
	}

	// the old "learned settings" folder goes once nothing is left in it
	static string Tidy(string a_oldRoot, string a_now)
	{
		try {
			if (!Directory.EnumerateFileSystemEntries(a_oldRoot).Any()) {
				Directory.Delete(a_oldRoot);
			}
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			// an empty old folder left only takes a name
		}
		return a_now;
	}

	public static string Folder(Setup a_setup, string a_step) => Path.Combine(SetupConfigs(a_setup.File), a_step);

	public static Learned? Load(Setup a_setup, string a_step)
	{
		var dir = Folder(a_setup, a_step);
		var f = Path.Combine(dir, "learned.json");
		// a Keep cut off between its two renames left no set under the step's own name: the whole new one beside it (its
		// learned.json is written last) is the set, else the old one stands again
		// (never in the middle of a Keep of this program's own: between its two renames there is no set under the step's name
		// either, and taking its new set up here made its second rename fail - the settings kept, and called not kept)
		if (!Directory.Exists(dir)) {
			lock (SetGate) {
				foreach (var spare in new[] { dir + " new", dir + " old" }.Where(s => !Directory.Exists(dir) && File.Exists(Path.Combine(s, "learned.json")))) {
					try {
						Directory.Move(spare, dir);
						break;
					} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
						// held for a moment, or another look just did it: read what stands
					}
				}
			}
		}
		try {
			if (!File.Exists(f) || JsonSerializer.Deserialize<Learned>(Files.ReadShared(f)) is not { } l) {
				return null;
			}
			// a record that names a list as null (edited by hand) reads as one with none
			l.Files = [.. (l.Files ?? []).Where(x => x != null)];
			l.Values ??= [];
			l.NotBuilt ??= [];
			return l;
		} catch (JsonException) {
			return null;
		}
	}

	// a step whose tool has a window to set it up in: one that runs through MO2's Executables list, or FasterNGIO (the grass
	// step's program, started by its path)
	public static bool CanLearn(StepSettings a_s) => a_s.Str("executable") != null || IsFasterNgio(a_s);

	// the grass step building its cache with FasterNGIO (its default way) and naming the program
	public static bool IsFasterNgio(StepSettings a_s) => a_s.Str("executable") == null && Steps.GrassStep.ByFasterNgio(a_s) && a_s.Str("fasterngio_exe") is { Length: > 0 };

	// where FasterNGIO keeps what its window was set to (its source: Platform::UserSettings::DefaultPath, "settings.ini" there)
	public static string FasterNgioSettingsDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FasterNGIO");

	// The tool's window, as Learn opens it: by its MO2 Executables entry (Title), or by its program path through the small
	// command file the grass step uses for FasterNGIO (MO2 does not start it straight)
	public sealed record ToolWindow(string? Title, string Exe, string Image);

	public static ToolWindow? WindowOf(Mo2Instance a_mo2, StepSettings a_s)
	{
		if (a_s.Str("executable") is { } title) {
			var exe = a_mo2.Executable(title)?.Binary ?? throw new StepFailedException($"Mod Organizer has no executable called \"{title}\"");
			return new ToolWindow(title, exe, a_s.Str("image") ?? Path.GetFileName(exe));
		}
		if (IsFasterNgio(a_s)) {
			var exe = a_s.Str("fasterngio_exe")!;
			if (!File.Exists(exe)) {
				throw new StepFailedException($"FasterNGIO's program is not found: {exe} - set it on the grass step's settings");
			}
			return new ToolWindow(null, exe, Path.GetFileName(exe));
		}
		return null;
	}

	// the folders a tool's settings are learned from: its program's folder (and below), MO2's overwrite (a tool inside a mod
	// writes new files there), any folder the step names, FasterNGIO's settings folder for FasterNGIO, and the files a tool
	// keeps in a place of its choosing (SavedElsewhere)
	public static List<string> Roots(Mo2Instance a_mo2, StepSettings a_s, string? a_exe, string a_step)
	{
		var roots = new List<string> { a_mo2.OverwriteDir };
		if (a_exe is { Length: > 0 }) {
			roots.Insert(0, Path.GetDirectoryName(a_exe)!);
		}
		roots.AddRange(a_s.List("settings_dirs"));
		if (IsFasterNgio(a_s)) {
			roots.Add(FasterNgioSettingsDir);
		}
		roots.AddRange(SavedElsewhere(a_mo2, a_step, a_exe));
		roots.AddRange(NamedByTheStep(a_mo2, a_s, a_step));
		return roots;
	}

	// the settings file a step's own settings say the tool reads (PGPatcher's "live_settings", or the mod "pgpatcher_mod" names,
	// its twin in the overwrite folder when that stands, as the run reads it): learned, checked and put back there like the files
	// of its program's folder, whatever program its entry starts
	static List<string> NamedByTheStep(Mo2Instance a_mo2, StepSettings a_s, string a_step) =>
		a_step == "pgpatcher" && (a_s.Str("live_settings") ?? a_s.Str("pgpatcher_mod")) != null ? Steps.PgPatcherStep.SettingsPlaces(a_mo2, a_s) : [];

	// The settings file a tool writes outside its program's folder, by the tool's own source and logs: Landscape Fixer keeps one
	// per Mod Organizer instance in its app-data folder; xLODGen, an xEdit program, keeps its LOD options in xEdit's
	// "Plugins.sseviewsettings" beside the game's plugins.txt in the local app-data folder (the file its log names under "Using
	// settings file:" too). Neither was looked at, so whatever the player saved there was "nothing new"
	public static List<string> SavedElsewhere(Mo2Instance a_mo2, string a_step, string? a_exe) => a_step switch {
		"landscapefixer" => [Steps.LandscapeFixerStep.SettingsFileOf(a_mo2)],
		"xlodgen" => XEditSettings(a_mo2, a_exe),
		_ => [],
	};

	// xEdit's settings file for this game (xEdit names it after the plugins.txt it reads, in the game's folder of the local
	// app-data folder - the GOG copy's has its own folder name), and every one a log of the tool beside its program names
	public static List<string> XEditSettings(Mo2Instance a_mo2, string? a_exe)
	{
		var game = QuietGame.IsGog(a_mo2.GameDir) ? "Skyrim Special Edition GOG" : "Skyrim Special Edition";
		var outList = new List<string> { Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), game, "Plugins.sseviewsettings") };
		var dir = a_exe is { Length: > 0 } ? Path.GetDirectoryName(a_exe) : null;
		if (dir == null || !Directory.Exists(dir)) {
			return outList;
		}
		try {
			foreach (var log in Directory.EnumerateFiles(dir, "*_log.txt")) {
				// (only xEdit's settings file by its name: a line of a log is no licence to write anywhere else)
				if (UsedSettingsFile(log) is { } named && named.EndsWith("viewsettings", StringComparison.OrdinalIgnoreCase) && !outList.Contains(named, StringComparer.OrdinalIgnoreCase)) {
					outList.Add(named);
				}
			}
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			// a folder that cannot be listed adds nothing: the game's own file still stands
		}
		return outList;
	}

	// what an xEdit program's log says it used ("Using settings file: <path>", among its first lines - its log of a large load
	// order runs to megabytes, so only the head is read); null when it names none
	public static string? UsedSettingsFile(string a_log)
	{
		try {
			using var fs = new FileStream(a_log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
			// its first 64 KB at most (a log with no line breaks is never read whole)
			var head = new byte[(int)Math.Min(fs.Length, 1 << 16)];
			var got = fs.ReadAtLeast(head, head.Length, false);
			foreach (var line in Files.DecodeText(head[..got], out _).Split('\n').Take(60)) {
				const string Mark = "Using settings file: ";
				var at = line.IndexOf(Mark, StringComparison.Ordinal);
				if (at >= 0 && line[(at + Mark.Length)..].Trim() is { Length: > 0 } path && Path.IsPathFullyQualified(path)) {
					return path;
				}
			}
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
		}
		return null;
	}

	// Mod Organizer's own record of a mod (meta.ini right inside a mod's folder) is never a tool's setting: Mod Organizer rewrites
	// it at its update checks while the tool is open, and put back by a run it would undo what Mod Organizer wrote since
	public static bool IsModRecord(Mo2Instance a_mo2, string a_file) =>
		Path.GetFileName(a_file).Equals("meta.ini", StringComparison.OrdinalIgnoreCase) &&
		Path.GetDirectoryName(Path.GetDirectoryName(Path.GetFullPath(a_file))) is { } parent && Files.SamePath(parent, a_mo2.ModsDir);

	// what Learn says of a tool whose window closed with nothing new written, and no settings file of it known
	public const string SavedNothing = "saved no settings file while it was open";
	public const string NoKnownFile = "it keeps no settings file this program knows, so every run starts it with what its window last had";

	// The settings files a tool keeps where they are known (each as it was learned from the real tool): when its window closes
	// with nothing new written, these are kept as they stand - a tool set up before, and left alone, keeps what it saved then.
	// PGPatcher started inside Mod Organizer writes its settings into the overwrite under its own folder's name
	public static List<string> KnownFiles(Mo2Instance a_mo2, StepSettings a_s, string? a_exe, string a_step)
	{
		var dir = a_exe is { Length: > 0 } ? Path.GetDirectoryName(a_exe) : null;
		var dyn = dir == null ? null : Path.Combine(dir, "Edit Scripts", "DynDOLOD");
		var list = new List<string>();
		void In(string? a_dir, params string[] a_names)
		{
			if (a_dir != null) {
				list.AddRange(a_names.Select(n => Path.Combine(a_dir, n)));
			}
		}
		switch (a_step) {
			case "pgpatcher":
				In(dir, Path.Combine("cfg", "settings.json"));
				if (dir != null) {
					In(Path.Combine(a_mo2.OverwriteDir, Path.GetFileName(dir)), Path.Combine("cfg", "settings.json"));
				}
				break;
			case "synthesis":
				In(dir, "GuiSettings.json", "PipelineSettings.json");
				break;
			case "acmos":
				In(dir, "config.ini");
				break;
			case "texgen":
				In(dyn, "TexGen.ini", "TexGen_SSE.ini");
				break;
			case "dyndolod":
				In(dyn, "DynDOLOD.ini", "DynDOLOD_SSE.ini");
				break;
		}
		if (IsFasterNgio(a_s)) {
			list.Add(Path.Combine(FasterNgioSettingsDir, "settings.ini"));
		}
		list.AddRange(SavedElsewhere(a_mo2, a_step, a_exe));
		list.AddRange(NamedByTheStep(a_mo2, a_s, a_step));
		// what a tool inside a mod saves anew lands in the overwrite, under its path in that mod
		list.AddRange(list.Where(f => Files.IsUnder(f, a_mo2.ModsDir)).Select(f => Path.GetRelativePath(a_mo2.ModsDir, f).Split(Path.DirectorySeparatorChar, 2))
			.Where(p => p.Length == 2).Select(p => Path.Combine(a_mo2.OverwriteDir, p[1])).ToList());
		return [.. list.Distinct(StringComparer.OrdinalIgnoreCase).Where(File.Exists)];
	}

	// a tool of the setup the player can set up in its own window: its step, its name, what is kept of it so far
	// a_commandLineOnly: the tool reads nothing of its window's file when a run starts it (FasterNGIO): until it is set up here, a
	// run gives it the step's command-line options alone
	// a_notBuilt: the earlier tools whose output is not built yet (NotBuiltBefore); a_built: those whose output is built. Both null
	// when Mod Organizer or the profile could not be read: nothing is said of them then
	public sealed record ToSet(string Step, string Name, Learned? Learned, bool CommandLineOnly = false, IReadOnlyList<string>? NotBuilt = null,
		IReadOnlyList<string>? Built = null)
	{
		// The folder to give the tool where its window will not save without one (a PGPatcher that was never set up: "Output Location is
		// required"). A run sets its own each time, so any would do; this is the step's own output mod. Not written into its settings for it:
		// PGPatcher takes what a file of its does not hold as empty, its lists of meshes to leave alone among them
		public string? AsksFor { get; init; }
	}

	// Every switched-on step of the setup whose tool has a window of its own, in the setup's order (each
	// patcher set up by hand before the first run, and again whenever wanted). A step listed twice is one tool. One that
	// uses its old output for now is switched on all the same: its tool is set up here for the run that builds it again
	public static List<ToSet> ToSetUp(Setup a_setup)
	{
		var (mo2, profile) = Read(a_setup);
		return [.. a_setup.OnSteps.Where(s => CanLearn(new StepSettings(s.Settings))).DistinctBy(s => s.Key).Select(s => {
			var earlier = mo2 == null || profile == null ? null : EarlierBuilt(a_setup, s.Key, mo2, profile);
			return new ToSet(s.Key, ToolName(s.Key, new StepSettings(s.Settings)), Load(a_setup, s.Key), IsFasterNgio(new StepSettings(s.Settings)),
				earlier?.NotBuilt, earlier?.Built) {
				AsksFor = s.Key == "pgpatcher" && mo2 != null && profile != null && new StepSettings(s.Settings) is { OutputMod: { } its } own && Steps.PgPatcherStep.NeverSetUp(mo2, profile, own) != null ? mo2.ModDir(its) : null,
			};
		})];
	}

	// the setup's Mod Organizer and profile, or nulls when they cannot be read (the box still lists the tools)
	static (Mo2Instance? Mo2, Profile? Profile) Read(Setup a_setup)
	{
		try {
			var mo2 = Mo2Instance.Load(a_setup.Mo2Exe, a_setup.Mo2Instance).Making(a_setup);
			var profile = new Profile(mo2, a_setup.Profile, () => true);
			profile.States();
			return (mo2, profile);
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException or StepFailedException or InvalidDataException or InvalidOperationException or ArgumentException or NotSupportedException) {
			return (null, null);
		}
	}

	// The earlier tools' outputs, as a run has them when it reaches this step: every switched-on step before it in the setup's
	// order (the shader caches aside) and its output mod
	static IEnumerable<(string Key, string Mod)> EarlierOutputs(Setup a_setup, string a_step)
	{
		var steps = a_setup.OnSteps;
		var at = steps.FindIndex(s => s.Key == a_step);
		return steps.Take(Math.Max(at, 0)).Where(s => s.Key != "shaders").Select(s => (s.Key, Mod: new StepSettings(s.Settings).OutputMod))
			.Where(x => x.Mod != null).Select(x => (x.Key, x.Mod!)).DistinctBy(x => x.Item2, StringComparer.OrdinalIgnoreCase);
	}

	// whether a mod's folder holds a plugin (one that cannot be listed counts as holding one: it is never switched on blind)
	static bool HoldsPlugin(Mo2Instance a_mo2, string a_mod)
	{
		try {
			return Directory.EnumerateFiles(a_mo2.ModDir(a_mod)).Any(f => Plugins.IsPlugin(Path.GetFileName(f)));
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			return true;
		}
	}

	// The earlier tools' outputs that are there and switched off now, holding no plugin: switched on while a tool's window is open,
	// so the window sees what the step sees in a run (DynDOLOD offers Grass LOD only with a grass cache and TexGen's grass
	// billboards in the load order - dyndolod.info/Help/Grass-LOD). One that holds a plugin is left to the player (a_withPlugin)
	public static List<string> EarlierOff(Setup a_setup, string a_step, Mo2Instance a_mo2, Profile a_profile, List<string>? a_withPlugin = null)
	{
		var states = a_profile.States();
		var outList = new List<string>();
		foreach (var (_, mod) in EarlierOutputs(a_setup, a_step)) {
			// (an empty one - not built yet - changes nothing in the load order and is left as it is)
			if (!states.TryGetValue(mod, out var state) || state != '-' || !Built(a_mo2, mod)) {
				continue;
			}
			if (HoldsPlugin(a_mo2, mod)) {
				a_withPlugin?.Add(mod);
			} else {
				outList.Add(mod);
			}
		}
		return outList;
	}

	// The earlier tools whose output is not built yet (no such mod in the profile, or an empty one), by their names: the tool's
	// window cannot offer what needs them until a run has built them
	public static List<string> NotBuiltBefore(Setup a_setup, string a_step, Mo2Instance a_mo2, Profile a_profile) =>
		EarlierBuilt(a_setup, a_step, a_mo2, a_profile)?.NotBuilt ?? [];

	// The earlier tools, by their names, split into those whose output is not built yet and those whose output is built; null when
	// the profile cannot be read (what is built is then unknown, never "nothing")
	public static (List<string> NotBuilt, List<string> Built)? EarlierBuilt(Setup a_setup, string a_step, Mo2Instance a_mo2, Profile a_profile)
	{
		Dictionary<string, char> states;
		try {
			states = a_profile.States();
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			return null;
		}
		var earlier = EarlierOutputs(a_setup, a_step).Select(x => (Name: StepCatalog.Name(x.Key), Built: states.ContainsKey(x.Mod) && Built(a_mo2, x.Mod))).ToList();
		var notBuilt = earlier.Where(x => !x.Built).Select(x => x.Name).Distinct().ToList();
		return (notBuilt, [.. earlier.Where(x => x.Built).Select(x => x.Name).Distinct().Except(notBuilt)]);
	}

	// a mod folder that holds more than its meta.ini (one that cannot be listed counts as built: it is said nothing of)
	static bool Built(Mo2Instance a_mo2, string a_mod)
	{
		try {
			var dir = a_mo2.ModDir(a_mod);
			return Directory.Exists(dir) && Directory.EnumerateFileSystemEntries(dir).Any(e => !Path.GetFileName(e).Equals("meta.ini", StringComparison.OrdinalIgnoreCase));
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			return true;
		}
	}

	// the tool a player sets up, by its own name: FasterNGIO for the grass step it builds, else the step's
	public static string ToolName(string a_step, StepSettings a_s) => IsFasterNgio(a_s) ? "FasterNGIO" : StepCatalog.Name(a_step);

	// The box that lists them shows by itself once, before a setup's first run: not for a setup that has run, not again once
	// the player went on from it, and not with nothing to set up.
	public static bool OfferFirst(bool a_everRan, bool a_offered, int a_tools) => !a_everRan && !a_offered && a_tools > 0;

	// every settings-like file under these folders (4 levels), with its time and size; a root that is a file is that settings
	// file itself, whatever its name ends in
	public static Dictionary<string, (DateTime Time, long Size)> Scan(IEnumerable<string> a_roots, IReadOnlyCollection<string> a_skip)
	{
		var outList = new Dictionary<string, (DateTime, long)>(StringComparer.OrdinalIgnoreCase);
		void Walk(string a_dir, int a_depth)
		{
			if (a_depth > 4 || a_skip.Any(s => Files.IsUnder(a_dir, s)) || SkipDirs.Contains(Path.GetFileName(a_dir).ToLowerInvariant()) ||
			    Path.GetFileName(a_dir).Contains("Output", StringComparison.OrdinalIgnoreCase)) {
				return;
			}
			try {
				foreach (var f in Directory.EnumerateFiles(a_dir)) {
					if (Kinds.Contains(Path.GetExtension(f).ToLowerInvariant())) {
						var fi = new FileInfo(f);
						if (fi.Length < 2_000_000) {
							outList[f] = (fi.LastWriteTimeUtc, fi.Length);
						}
					}
				}
				foreach (var d in Directory.EnumerateDirectories(a_dir)) {
					Walk(d, a_depth + 1);
				}
			} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			}
		}
		foreach (var r in a_roots.Distinct(StringComparer.OrdinalIgnoreCase)) {
			if (Directory.Exists(r)) {
				Walk(r, 0);
				continue;
			}
			// (a file in a folder left out - the step's output - is left out as well)
			if (a_skip.Any(s => Files.IsUnder(r, s))) {
				continue;
			}
			try {
				var fi = new FileInfo(r);
				if (fi.Exists && fi.Length < 2_000_000) {
					outList[r] = (fi.LastWriteTimeUtc, fi.Length);
				}
			} catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) {
			}
		}
		return outList;
	}

	// the files a tool's window wrote between two scans (new, or changed in time or size)
	public static List<string> Changed(Dictionary<string, (DateTime Time, long Size)> a_before, Dictionary<string, (DateTime Time, long Size)> a_after) =>
		a_after.Where(kv => !a_before.TryGetValue(kv.Key, out var b) || b != kv.Value).Select(kv => kv.Key).Order(StringComparer.OrdinalIgnoreCase).ToList();

	// a Keep's two renames and Load's taking up of a set a Keep was cut off on: never both at once in this program
	static readonly Lock SetGate = new();

	// keeps these files as the step's learned settings (the old learned set replaced as a whole)
	public static Learned Keep(Setup a_setup, string a_step, string a_tool, IReadOnlyList<string> a_files, Dictionary<string, string>? a_values = null, List<string>? a_notBuilt = null)
	{
		var dir = Folder(a_setup, a_step);
		var fresh = dir + " new";
		if (Directory.Exists(fresh)) {
			Files.DeleteDir(fresh);
		}
		Directory.CreateDirectory(Path.Combine(fresh, "files"));
		var l = new Learned { Step = a_step, Tool = a_tool, At = DateTime.UtcNow, Values = a_values ?? [], NotBuilt = a_notBuilt ?? [] };
		for (var i = 0; i < a_files.Count; ++i) {
			var stored = Path.Combine("files", $"{i + 1} {Path.GetFileName(a_files[i])}");
			Files.Copy(a_files[i], Path.Combine(fresh, stored));
			l.Files.Add(new LearnedFile { Live = a_files[i], Stored = stored, Written = File.GetLastWriteTimeUtc(a_files[i]) });
		}
		Files.WriteAtomic(Path.Combine(fresh, "learned.json"), JsonSerializer.SerializeToUtf8Bytes(l, Pretty));
		// The old set steps aside under another name (one rename), the new one moves in, and only then the old one goes. At no
		// moment is there no whole set: deleted first, a crash or a file held open half way would leave none - and the next run
		// would run the tool with whatever its window was last left at, without a word (Load takes up a set this was cut off on)
		var old = dir + " old";
		lock (SetGate) {
			if (Directory.Exists(old)) {
				Files.DeleteDir(old);
			}
			if (Directory.Exists(dir)) {
				Files.MoveDirectory(dir, old);
			}
			Files.MoveDirectory(fresh, dir);
		}
		try {
			Files.DeleteDir(old);
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			// the old set left beside the new one only takes room; the next Keep takes it away
		}
		return l;
	}

	// the mod a tool's set-up (Learn) switched on for the tool's window, named until it is off again: a crash in between leaves this for the next look
	public static string SwitchRecord(Setup a_setup) => a_setup.File + ".tool on";

	// with Vortex, the lists and the files of a tool's set-up handed back to it once what the tool saved is kept
	sealed class LevelAtEnd(Mo2Control a_control, RunLog a_log) : IDisposable
	{
		public bool On { get; set; } = true;

		public void Dispose()
		{
			try {
				if (!On) {
					// (what was noted of the files as the window opened says nothing of those the player edits until the next run)
					a_control.Mo2.Vortex?.Ended();
					return;
				}
				a_control.HandBack();
			} catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException) {
				a_log.Warn("Vortex could not be brought level after the tool closed (" + e.Message + ") - deploy there once");
			}
		}
	}

	// The mod switched on for the tool's window stays on after a Stop only while the tool may be open under it: once the tool
	// was started. A Stop before that puts it back
	public static bool KeepsModOn(bool a_toolStarted, bool a_stopped) => a_toolStarted && a_stopped;

	// how long putting that mod back may wait for Mod Organizer to close after a Stop (the offline tests shorten it)
	public static TimeSpan PutBackWait { get; set; } = TimeSpan.FromSeconds(30);
	// how long a mod switched inside an open Mod Organizer may take to reach the profile's file (its delayed writer)
	public static TimeSpan SwitchWritten { get; set; } = TimeSpan.FromSeconds(15);

	// what a record holds: the mod, then the Mod Organizer and the profile it was switched on in (an older record holds the mod
	// alone - it is its own setup's)
	public static string SwitchText(string a_mod, Mo2Instance a_mo2, string a_profile) => a_mod + "\n" + a_mo2.BaseDir + "\n" + a_profile;

	// several mods: the first as above, every other on a line of its own after the profile
	public static string SwitchText(IReadOnlyList<string> a_mods, Mo2Instance a_mo2, string a_profile) =>
		SwitchText(a_mods[0], a_mo2, a_profile) + string.Concat(a_mods.Skip(1).Select(m => "\n" + m));

	// the setup's record rewritten to the mods still switched for a tool's window; none left = no record
	static void WriteSwitch(Setup a_setup, List<string> a_mods, Mo2Instance a_mo2)
	{
		if (a_mods.Count == 0) {
			Files.Delete(SwitchRecord(a_setup));
		} else {
			Files.WriteAtomic(SwitchRecord(a_setup), SwitchText(a_mods, a_mo2, a_setup.Profile));
		}
	}

	static (List<string> Mods, string? Instance, string? Profile) ReadSwitch(string a_record)
	{
		var lines = Files.ReadSharedText(a_record).Split('\n').Select(l => l.Trim()).Where(l => l != "").ToList();
		List<string> mods = [.. new[] { lines.ElementAtOrDefault(0) ?? "" }.Concat(lines.Skip(3))];
		return (mods, lines.ElementAtOrDefault(1), lines.ElementAtOrDefault(2));
	}

	// With Mod Organizer closed, before a run or a Learn reads the profile as the player's. Every record beside this setup that
	// names this Mod Organizer and profile counts: two setups can share a profile, and a mod one of them left on would be read
	// by the other as the player's own tick and kept on at every put-back. A record that cannot be undone stops what asked,
	// for the same reason - and so that a later Learn never writes over a record that still stands.
	// a_readBack: with Mod Organizer held open, what was switched off is read back into it BEFORE any record goes - a read back
	// that fails leaves Mod Organizer holding the mod on, and only the record switches it off later. a_switchOff: the mod is
	// switched off inside the open Mod Organizer instead (nothing written under it); its record goes once Mod Organizer did it
	public static void UndoLeftSwitch(Setup a_setup, Profile a_profile, RunLog a_log, Action? a_readBack = null, Func<string, bool>? a_switchOff = null)
	{
		var own = SwitchRecord(a_setup);
		List<string> records;
		try {
			// a setup that is no file on disk has no record beside it
			if (string.IsNullOrEmpty(a_setup.File)) {
				return;
			}
			// listed without asking first whether the folder is there: "is it there" answers no for a folder that cannot be
			// looked at as well, and the listing itself says which of the two it is
			records = [.. Directory.EnumerateFiles(Path.GetDirectoryName(Path.GetFullPath(a_setup.File))!, "*.tool on")];
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			// looked at through this setup's own record alone, another setup's would be missed and its mod read as the player's tick
			throw new StepFailedException($"the setups folder could not be looked through for a mod that learning a tool's settings left on ({e.Message}) - make the folder readable, then start again");
		}
		var undone = new List<string>();
		var wrote = false;
		foreach (var record in records) {
			try {
				// read without asking first whether it is there: "is it there" answers no for a record that cannot be looked
				// at as well, and passed over on that answer its mod stayed on as the player's tick. Only a record that is
				// truly gone (another setup's start undid it between the listing and this read) is passed over
				(List<string> Mods, string? Instance, string? Profile) read;
				try {
					read = ReadSwitch(record);
				} catch (FileNotFoundException) {
					continue;
				} catch (DirectoryNotFoundException) {
					continue;
				}
				var (mods, instance, profile) = read;
				var here = instance != null && profile != null ? Files.SamePath(instance, a_profile.Mo2.BaseDir) && profile.Equals(a_profile.Name, StringComparison.OrdinalIgnoreCase)
					: Files.SamePath(record, own);
				if (!here) {
					continue;
				}
				// each mod that is off for sure leaves the record at once: one later in it that fails keeps the record, and a retry
				// would switch an earlier one off again after the player had ticked it since. Off for sure = Mod Organizer's own
				// answer read in the file (a_switchOff), or written with Mod Organizer closed; written under a held Mod Organizer it
				// is off for sure only after the read back, so that record stays whole until then
				var left = mods.Where(m => m != "").ToList();
				var progress = a_switchOff != null || a_readBack == null;
				foreach (var mod in mods.Where(m => m != "")) {
					// switched off inside an open Mod Organizer whatever the file says: the file can still read off while Mod Organizer
					// holds the mod on and has not written it yet (a set up cut off right after the switch) - switching it off there is
					// harmless when it is off already, and settles both its list and its file
					var wasOn = a_profile.IsOn(mod);
					if (a_switchOff == null && !wasOn) {
						left.Remove(mod);
						continue;
					}
					if (a_switchOff != null) {
						if (!a_switchOff(mod)) {
							throw new IOException("Mod Organizer did not switch it off");
						}
					} else {
						a_profile.SetMods([], [mod], a_log);
						wrote = true;
					}
					if (wasOn) {
						a_log.Warn($"the mod \"{mod}\" was left on when learning a tool's settings was cut off - it is off again");
					}
					left.Remove(mod);
					if (progress && left.Count > 0) {
						Files.WriteAtomic(record, instance != null && profile != null ? SwitchText(left, a_profile.Mo2, a_profile.Name) : left[0]);
					}
				}
				undone.Add(record);
			} catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException or KeyNotFoundException) {
				throw new StepFailedException($"a mod left on when learning a tool's settings was cut off could not be switched off ({e.Message}) - " +
					$"close what holds the profile's files and start again (or untick it in Mod Organizer by hand and delete \"{Path.GetFileName(record)}\" beside the setups)");
			}
		}
		if (wrote) {
			a_readBack?.Invoke();
		}
		foreach (var record in undone) {
			try {
				Files.Delete(record);
			} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
				throw new StepFailedException($"a mod left on when learning a tool's settings was cut off could not be switched off ({e.Message}) - " +
					$"close what holds the profile's files and start again (or untick it in Mod Organizer by hand and delete \"{Path.GetFileName(record)}\" beside the setups)");
			}
		}
	}

	// A record of a mod a cut-off Learn left on that names this Mod Organizer and profile (or is this setup's own, from before
	// records named them): it has to be undone, and that writes the profile
	static bool LeftSwitchHere(Setup a_setup, Mo2Instance a_mo2)
	{
		if (string.IsNullOrEmpty(a_setup.File)) {
			return false;
		}
		try {
			var own = SwitchRecord(a_setup);
			foreach (var record in Directory.EnumerateFiles(Path.GetDirectoryName(Path.GetFullPath(a_setup.File))!, "*.tool on")) {
				var (_, instance, profile) = ReadSwitch(record);
				if (instance != null && profile != null ? Files.SamePath(instance, a_mo2.BaseDir) && profile.Equals(a_setup.Profile, StringComparison.OrdinalIgnoreCase) : Files.SamePath(record, own)) {
					return true;
				}
			}
			return false;
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			// not readable: counted as there, so Mod Organizer is closed and UndoLeftSwitch says what it cannot read
			return true;
		}
	}

	// Whether a tool's window opens through the Mod Organizer the player has open now, without closing it: always when "Keep MO2
	// open" is on and its Tools menu entry is there (the companion reads a changed mod list back in), else only when nothing in
	// the profile has to change for it (the tool is in no switched-off mod and no earlier Learn left one on)
	// a_step: the step whose tool opens (its earlier tools' outputs that are switched off are switched on for it - a change too)
	public static bool KeepsOpen(Setup a_setup, Mo2Instance a_mo2, StepSettings a_s, Mo2Control a_control, out bool a_companion, string? a_step = null)
	{
		a_companion = Setup.Bool(a_setup.Root, "keepMo2Open") == true && Mo2MenuEntry.Present(a_mo2);
		if (!a_control.Running) {
			return false;
		}
		return a_companion || NothingToWrite(a_setup, a_mo2, a_s, a_step);
	}

	// Mod Organizer shows this setup's profile (it keeps the one it shows in its ini; one open on another profile would start the
	// tool in that profile's virtual folder - the companion checks the same itself, by its answer)
	static bool ShowsThisProfile(Setup a_setup, Mo2Instance a_mo2) => a_mo2.SelectedProfile.Equals(a_setup.Profile, StringComparison.OrdinalIgnoreCase) && !Mo2Control.ShowsAnotherInstance(a_mo2);

	// nothing in the profile has to change to open the tool: it is in no switched-off mod, no earlier tool's output is to be
	// switched on for it, and no earlier Learn left one on
	static bool NothingToWrite(Setup a_setup, Mo2Instance a_mo2, StepSettings a_s, string? a_step) => ShowsThisProfile(a_setup, a_mo2) &&
		(a_s.Str("executable") is not { } title || StepKit.ToolMod(a_mo2, new Profile(a_mo2, a_setup.Profile, () => true), title) == null) &&
		(a_step == null || EarlierOff(a_setup, a_step, a_mo2, new Profile(a_mo2, a_setup.Profile, () => true)).Count == 0) && !LeftSwitchHere(a_setup, a_mo2);

	// What would make a tool's set-up (Learn) wait before the tool's window opens (null: nothing - it opens at once): this setup's
	// Mod Organizer is open, has to close for the tool, and cannot be closed under a game, a download, a repack or a program of the
	// player's. One that stays open for the tool (KeepsOpen) holds nothing up.
	public static string? WhyNotNow(Setup a_setup, string a_step, CancellationToken a_ct = default)
	{
		var mo2 = Mo2Instance.Load(a_setup.Mo2Exe, a_setup.Mo2Instance).Making(a_setup);
		var control = new Mo2Control(mo2, a_setup.Profile, RunLog.Null) { AllowCloseTheirs = true };
		if (!control.Running) {
			return null;
		}
		var s = new StepSettings(a_setup.StepSettings(a_step) ?? []);
		return KeepsOpen(a_setup, mo2, s, control, out _, a_step) ? null : control.WhyNotClosable(a_ct);
	}

	// FasterNGIO's window, opened inside Mod Organizer's virtual folder through a small command file (as the grass step starts
	// it: Mod Organizer does not start it straight), so the window reads the profile's load order. "start" leaves FasterNGIO
	// running on its own; the command file ends a few seconds after it - a program whose starter is gone by the first look
	// cannot be told from one that a second open Mod Organizer started
	static int OpenFasterNgio(Mo2Control a_control, ToolWindow a_w, CancellationToken a_ct)
	{
		if (Steps.GrassStep.WrapperRefuses(a_w.Exe, null) is { } refused) {
			throw new StepFailedException(refused);
		}
		static string In(string a_path) => Files.ForCommandFile(a_path).Replace("%", "%%", StringComparison.Ordinal);
		var (cmd, over) = Steps.GrassStep.StartFiles("window");
		Files.WriteAtomic(cmd, $"@chcp 65001 >nul\r\n@start \"FasterNGIO\" \"{In(a_w.Exe)}\" --gui\r\n@ping -n 6 127.0.0.1 >nul\r\n@echo over> \"{In(over)}\"\r\n", new System.Text.UTF8Encoding(false));
		var start = Quiet.For(cmd, a_control.Mo2);
		var before = new RanBefore(a_w.Image);
		int? pid = null;
		try {
			pid = a_control.RunInside(start.Program, start.Args, a_w.Image, a_ct, () => File.Exists(over));
			// (one that came since and cannot be told as this Mod Organizer's has not ended; one that was open before says nothing of this start)
			return pid ?? throw (Mo2Control.FreshPid(a_w.Image, before) != 0
				? new StepFailedException("a FasterNGIO is open that was not started through this Mod Organizer - close it, then try again")
				: File.Exists(over) ? Mo2Control.EndedAtOnce("FasterNGIO") : new StepFailedException(
					$"Mod Organizer did not start FasterNGIO's window within {Mo2Control.ToolStart.TotalMinutes:0} minutes - look at Mod Organizer for a box it shows, then try again"));
		} finally {
			if (pid == null) {
				// the wait was stopped or given up: a Mod Organizer that comes to the request later opens no window nobody waits for
				Files.TryDelete(cmd);
			}
		}
	}

	// The tool's own window, opened through Mod Organizer for the player; once it is closed, every settings file it wrote is kept.
	// a_stillOn: told the mod that was switched on for the tool's window when it could not be switched off again (the log
	// says so too - a window that shows no log says it with this). a_opened: told once the tool's window is up (before that,
	// a_ct ends the wait at once; after it, a cancel stops waiting for the tool and keeps nothing of it)
	public static Learned Learn(Setup a_setup, string a_step, RunLog a_log, CancellationToken a_ct, Action<string>? a_stillOn = null, Action? a_opened = null)
	{
		var data = DataOf(Path.GetDirectoryName(a_setup.File) ?? "");
		using var hold = (data == null ? Runner.HoldIfFree() : Runner.HoldSoon(data, a_ct)) ?? throw new StepFailedException("a run is going - learn a tool's settings when it is done");
		// (as a start: the tool would see a profile left half switched, and what the cut-off tool left behind would pass for this one's)
		if (data != null && Runner.NotPutBack(data) is { } unfinished) {
			throw new StepFailedException(unfinished);
		}
		var s = new StepSettings(a_setup.StepSettings(a_step) ?? throw new StepFailedException("this setup has no such step"));
		var mo2 = Mo2Instance.Load(a_setup.Mo2Exe, a_setup.Mo2Instance).Making(a_setup);
		var window = WindowOf(mo2, s) ?? throw new StepFailedException("this step's tool has no window to set it up in - its settings are on the step's settings page");
		var (title, exe, image) = (window.Title, window.Exe, window.Image);
		var tool = ToolName(a_step, s);
		// never its output folder
		var roots = Roots(mo2, s, exe, a_step);
		var skip = new[] { s.Str("output_dir") }.OfType<string>().ToList();
		var before = Scan(roots, skip);
		var opened = DateTime.UtcNow;
		// The player pressed "Set it up". A Mod Organizer they have open stays open when it can (KeepsOpen): the tool is started
		// through it. Otherwise it closes the way Start closes it, never waited on for half an hour
		var control = new Mo2Control(mo2, a_setup.Profile, a_log) { AllowCloseTheirs = true };
		using var level = new LevelAtEnd(control, a_log);
		var keepOpen = KeepsOpen(a_setup, mo2, s, control, out var companion, a_step);
		if (keepOpen && companion) {
			// a mod the tool needs is switched inside the open Mod Organizer by the companion: Mod Organizer itself sets it, nothing
			// is written into the profile's files under it, and a tick the player makes meanwhile is never written over. A
			// companion that does not answer (Mod Organizer started before its menu entry was added) leaves the plain rule
			control.CompanionOn = true;
			if (!Companion.Ask(mo2, a_setup.Profile, "ping", Mo2Control.CompanionPing, a_ct)) {
				control.CompanionOn = false;
				companion = false;
				keepOpen = NothingToWrite(a_setup, mo2, s, a_step);
				a_log.Warn("Mod Organizer's companion does not answer (start Mod Organizer once after adding the Tools menu entry)" + (keepOpen ? "" : " - Mod Organizer closes for the tool"));
			}
		}
		if (!keepOpen) {
			control.Close(null, a_ct);
		}
		if (keepOpen) {
			a_log.Detail($"Mod Organizer is open: {tool} opens through it{(companion ? " (a mod it needs is switched inside Mod Organizer)" : "")}");
		}
		// a tool inside a switched-off mod: Mod Organizer cannot start it from there, so that mod is on while the tool is open (one
		// holding a plugin is left to the player, as in a run). So are the earlier tools' outputs a run has on at this step
		// (EarlierOff), so the window sees what the step will see. Only those mods are unticked after: what the player changed in
		// Mod Organizer meanwhile stays
		var profile = new Profile(mo2, a_setup.Profile, () => control.Running);
		var toolMods = new List<string>();
		var pending = new List<string>();
		var inside = keepOpen && companion;
		// a mod switched inside the open Mod Organizer; when its companion does not do it (an older Tools menu entry), the plain
		// rule: Mod Organizer closes and the profile's file is written (false: written that way)
		// Mod Organizer's answer is its list in memory; the profile's file follows through its delayed writer. Done only once the
		// file says so too: a Mod Organizer that closed or crashed before writing it would leave the record gone and the tick kept
		bool OnDisk(string a_mod, bool a_on, CancellationToken a_token)
		{
			var clock = System.Diagnostics.Stopwatch.StartNew();
			while (clock.Elapsed < SwitchWritten) {
				try {
					if (profile.IsOn(a_mod) == a_on) {
						return true;
					}
				} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
					// (Mod Organizer writing it this moment)
				}
				a_token.WaitHandle.WaitOne(200);
				a_token.ThrowIfCancellationRequested();
			}
			return false;
		}
		// a_answered: whether Mod Organizer's list held the mod on before the switch (a tick it had not written to the profile's
		// file yet), as the companion answered - told the moment it answers, before the wait for the file, so a Stop during that
		// wait still knows whose tick it is; not called with no such answer
		bool Inside(string a_mod, bool a_on, CancellationToken a_token, Action<bool>? a_answered = null)
		{
			if (inside && control.SwitchInside(a_mod, a_on, a_token, out var was)) {
				a_answered?.Invoke(was);
				if (OnDisk(a_mod, a_on, a_token)) {
					return true;
				}
			}
			if (inside) {
				a_log.Warn($"Mod Organizer's companion did not switch \"{a_mod}\" (add the Tools menu entry again in Settings > Tools, then start Mod Organizer once) - Mod Organizer closes for it");
				inside = false;
				control.CompanionOn = false;
				control.Close(null, a_token);
			}
			return false;
		}
		if (!keepOpen || companion) {
			UndoLeftSwitch(a_setup, profile, a_log, a_switchOff: inside ? mod => {
				if (!Inside(mod, false, a_ct)) {
					profile.SetMods([], [mod], a_log);
				}
				return true;
			} : null);
			if ((title == null ? null : StepKit.ToolMod(mo2, profile, title)) is { } own) {
				StepKit.NoPluginIn(mo2, own, tool);
				pending.Add(own);
			}
			var withPlugin = new List<string>();
			var earlier = EarlierOff(a_setup, a_step, mo2, profile, withPlugin).Where(m => !pending.Contains(m, StringComparer.OrdinalIgnoreCase)).ToList();
			pending.AddRange(earlier);
			if (earlier.Count > 0) {
				a_log.Detail($"switched on while {tool} is open, as a run has them at its step: {string.Join(", ", earlier)}");
			}
			if (withPlugin.Count > 0) {
				a_log.Warn($"{tool} opens without {string.Join(", ", withPlugin)}, which a run has on at its step: it holds a plugin, so it is not switched on - tick it in Mod Organizer if {tool}'s window needs it");
			}
		}
		var started = false;
		try {
			// the mods switched on inside the put-back's reach: a Stop or a failure while they are switched (or after) still
			// switches them off again below, and the record is written first so a cut-off put-back leaves them to the next run
			// read again right before the switch: a player who ticked a mod since the first read keeps it, and the put-back
			// never switches off a tick that was not this attempt's. An open Mod Organizer holds a tick in its list before its
			// delayed writer puts it in the file: the companion says how the mod stood there, and a Mod Organizer closed for the
			// switch has written its list by then
			pending.RemoveAll(profile.IsOn);
			var toWrite = new List<string>();
			foreach (var mod in pending) {
				// One mod at a time: each is named on record right before its own switch (a crash after it leaves it to the next
				// run) and joins the put-back only once it is known to have been off - a mod not reached yet is on no record and
				// in no put-back, so a Stop or failure meanwhile never switches off a tick of the player's it never read
				WriteSwitch(a_setup, [.. toolMods, mod], mo2);
				bool? wasOn = null;
				bool switched;
				try {
					switched = Inside(mod, true, a_ct, was => wasOn = was);
				} catch (Exception e) {
					if (wasOn == false) {
						// switched on by this attempt (the wait for the file was cut short): the put-back switches it off
						toolMods.Add(mod);
					} else {
						// The player's tick, or not switched at all (a Stop before the companion took the question takes it back,
						// and an answer it was already giving is waited for): never switched off by this attempt or a later run.
						// Only a companion that took the question and never answered leaves it unknown - the player is told
						WriteSwitch(a_setup, toolMods, mo2);
						if (wasOn == null && e is Companion.UnansweredException) {
							a_log.Warn($"the mod \"{mod}\" may be switched on in Mod Organizer - untick it there unless it was ticked by hand");
							a_stillOn?.Invoke(mod);
						}
					}
					throw;
				}
				// (no answer of the companion: Mod Organizer is closed by now, and its file holds what its list held)
				if (wasOn ?? profile.IsOn(mod)) {
					a_log.Detail($"the mod \"{mod}\" was switched on in Mod Organizer already - it stays on after the tool closes");
					// the player's tick leaves the record before the next mod is switched: a crash in between would otherwise
					// leave a record that switches it off at the next run
					WriteSwitch(a_setup, toolMods, mo2);
					continue;
				}
				toolMods.Add(mod);
				if (!switched) {
					toWrite.Add(mod);
				}
			}
			if (toWrite.Count > 0) {
				profile.SetMods(toWrite, [], a_log);
			}
			System.Diagnostics.Process Opened()
			{
				if (title != null) {
					return control.RunExecutable(title, image, null, a_ct, TimeSpan.FromMinutes(5));
				}
				return Mo2Control.Open(OpenFasterNgio(control, window, a_ct), image);
			}
			using var proc = Opened();
			started = true;
			// (told before it is said: whoever hears the line asks whether the tool is open, and hears nothing more until it is closed)
			a_opened?.Invoke();
			a_log.Say($"{tool} is open - set it up, save, and close it");
			var shown = false;
			var up = AwakeClock.Begin();
			while (!proc.HasExited) {
				a_ct.ThrowIfCancellationRequested();
				// (looked for a minute: a big tool takes its time to draw its window)
				shown = shown || up.Elapsed > TimeSpan.FromMinutes(1) || Native.ShowAsked([proc.Id, .. Procs.ByImage(image).Select(p => { using (p) { return p.Id; } })]);
				a_ct.WaitHandle.WaitOne(1000);
			}
			// a packed tool keeps its window in a child after its launcher ends: wait for the launcher's whole tree
			var root = proc.Id;
			while (Procs.Tree(root).Any(pid => pid != root && Procs.StartTime(pid) != null)) {
				a_ct.ThrowIfCancellationRequested();
				a_ct.WaitHandle.WaitOne(1000);
			}
		} finally {
			try {
				// (several mods are named together: "A", "B")
				var names = string.Join("\", \"", toolMods);
				// (a tool that may still be open keeps Vortex's mods as they are too: the next run brings them level)
				level.On = !KeepsModOn(started, a_ct.IsCancellationRequested);
				if (level.On) {
					control.ToolEnded();
				}
				if (toolMods.Count > 0 && KeepsModOn(started, a_ct.IsCancellationRequested)) {
					// the player stopped waiting: closing Mod Organizer now would wait on the very tool still open under it. The
					// mods stay on record (SwitchRecord) and the next run, or the next tool set up, switches them off
					a_log.Warn($"the mod \"{names}\" stays on until the next run or the next tool set up here - or untick it in Mod Organizer");
					a_stillOn?.Invoke(names);
				} else if (toolMods.Count > 0) {
					// One that cannot go back is named, never left unsaid. A Stop pressed during this close ends its wait (a game or a
					// download can hold it for half an hour): the mod stays on record, as above. A Stop that came before the tool was
					// up leaves nothing open that needs the mod: it goes back with a wait of its own, PutBackWait at most, so the
					// Stop is never held up by Mod Organizer
					using var quick = a_ct.IsCancellationRequested ? new CancellationTokenSource(PutBackWait) : null;
					try {
						// kept open with the companion: switched off inside Mod Organizer; else (or when Mod Organizer was closed meanwhile,
						// or its companion does not do it) Mod Organizer closes first and the profile's file is written. The record goes
						// only once the mod is off
						// a mod Mod Organizer switched off (its answer read in the file) leaves the record at once: a later one that
						// fails keeps the record, and the next run would otherwise switch this one off again after the player ticked it
						var left = new List<string>();
						var onRecord = new List<string>(toolMods);
						foreach (var mod in toolMods) {
							if (!(inside && control.Running && Inside(mod, false, quick?.Token ?? a_ct))) {
								left.Add(mod);
							} else {
								onRecord.Remove(mod);
								WriteSwitch(a_setup, onRecord, mo2);
							}
						}
						if (left.Count > 0) {
							control.CompanionOn = false;
							control.Close(quick == null ? null : PutBackWait, quick?.Token ?? a_ct);
							profile.SetMods([], left, a_log);
						}
						Files.Delete(SwitchRecord(a_setup));
					} catch (OperationCanceledException) {
						a_log.Warn($"the mod \"{names}\" stays on until the next run or the next tool set up here - or untick it in Mod Organizer");
						a_stillOn?.Invoke(names);
					} catch (Exception e) when (e is Mo2BusyException or StepFailedException or IOException or UnauthorizedAccessException or InvalidOperationException or KeyNotFoundException) {
						// (StepFailedException: Mod Organizer would not close - a box of its own nobody answered. Left to fly, it
						// would hide that the mod is still on, and the settings the tool has just saved would not be kept)
						a_log.Warn($"the mod \"{names}\" could not be switched off again ({e.Message}) - untick it in Mod Organizer");
						a_stillOn?.Invoke(names);
					}
				}
			} finally {
				// the tool and the Mod Organizer it was opened through are no longer held open
				control.ReleaseOwned();
			}
		}
		// a Stop that came while the tool ended (between two looks) keeps nothing of it, as one a moment earlier would have
		a_ct.ThrowIfCancellationRequested();
		// the places asked again: a log the tool wrote while it was open can name its settings file for the first time
		var changed = Changed(before, Scan(Roots(mo2, s, exe, a_step), skip)).Where(f => !f.EndsWith("_Debug_log.txt", StringComparison.OrdinalIgnoreCase) && !IsModRecord(mo2, f)).ToList();
		// a tool that keeps its window's values in no file (TexGen, DynDOLOD) still writes them into its debug log when it runs
		var values = VarsLog(exe, a_step) is { } vl && File.GetLastWriteTimeUtc(vl) >= opened ? ReadVars(vl) : [];
		// what the window could not see yet: said on the tool's row until it is set up again after a run built it. A profile that
		// cannot be read now says nothing of it: what was known before is kept, never turned into "nothing"
		// What was learned before. Held a moment by another program, it is needed only where nothing new was written (what is
		// kept then is what it holds): there the Learn stops as it always did; new settings are learned without it
		Learned? had = null;
		Exception? hadUnread = null;
		try {
			had = Load(a_setup, a_step);
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			hadUnread = e;
		}
		List<string>? read;
		try {
			read = EarlierBuilt(a_setup, a_step, mo2, new Profile(mo2, a_setup.Profile, () => true))?.NotBuilt;
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			read = null;
		}
		var notBuilt = read ?? had?.NotBuilt ?? [];
		if (changed.Count == 0 && values.Count == 0) {
			if (hadUnread != null) {
				System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(hadUnread);
			}
			// nothing new written: the settings the tool saved before are the ones it has, and they are kept as they stand - the
			// files this program knows the tool keeps, and every file learned before that still stands where the tool's settings
			// are learned from (a file found in a folder the step names is in no list of known files)
			var nowRoots = Roots(mo2, s, exe, a_step);
			var known = KnownFiles(mo2, s, exe, a_step)
				.Concat(had?.Files.Select(f => f.Live).Where(f => File.Exists(f) && nowRoots.Any(r => Files.IsUnder(f, r))) ?? [])
				.Where(f => !skip.Any(k => Files.IsUnder(f, k)) && !IsModRecord(mo2, f))
				.DistinctBy(f => Path.GetFullPath(f), StringComparer.OrdinalIgnoreCase).ToList();
			if (known.Count > 0) {
				var kept = Keep(a_setup, a_step, tool, known, had?.Values, notBuilt);
				a_log.Say($"{tool}: nothing new was saved, so the settings it had are kept ({known.Count} settings file(s))");
				return kept;
			}
			if (had != null) {
				// its files and values stay; what its window could not see is said as it stands now
				if (!had.NotBuilt.SequenceEqual(notBuilt, StringComparer.OrdinalIgnoreCase)) {
					had.NotBuilt = notBuilt;
					Files.WriteAtomic(Path.Combine(Folder(a_setup, a_step), "learned.json"), JsonSerializer.SerializeToUtf8Bytes(had, Pretty));
				}
				a_log.Say($"{tool}: nothing new was saved, so the settings kept before stay in use");
				return had;
			}
			// (written out in full: a failure is found in the catalog by its own words; NoKnownFile holds the same words)
			throw new StepFailedException($"{tool} {SavedNothing} - " + "it keeps no settings file this program knows, so every run starts it with what its window last had");
		}
		// the files it keeps that did not change this time stay in the set too (PGPatcher's own settings in the overwrite
		// beside a changed file elsewhere): a run puts back the whole set the tool had, never only what changed
		var rootsAfter = Roots(mo2, s, exe, a_step);
		var unchanged = KnownFiles(mo2, s, exe, a_step)
			.Concat(had?.Files.Select(f => f.Live).Where(f => rootsAfter.Any(r => Files.IsUnder(f, r))) ?? [])
			.Where(f => File.Exists(f) && !skip.Any(k => Files.IsUnder(f, k)) && !IsModRecord(mo2, f));
		changed = [.. changed.Concat(unchanged).DistinctBy(f => Path.GetFullPath(f), StringComparer.OrdinalIgnoreCase)];
		var l = Keep(a_setup, a_step, tool, changed, values, notBuilt);
		a_log.Say($"{tool}: {changed.Count} settings file(s) kept{(values.Count > 0 ? $", {values.Count} values of its window read off its log" : "")}");
		return l;
	}

	// The first file of a learned record that lies in none of the folders this tool's settings are learned from - the tool's own
	// folder, Mod Organizer's overwrite, a folder the step names, the file the tool keeps elsewhere - or null. Such a record was
	// edited by hand, or learned before the tool moved to another folder: a run would write a file there every time, and the
	// tool where it is now reads none of it
	public static string? Outside(Learned a_learned, Mo2Instance a_mo2, StepSettings a_s, string a_step)
	{
		var exe = a_s.Str("executable") is { } title ? a_mo2.Executable(title)?.Binary : IsFasterNgio(a_s) ? a_s.Str("fasterngio_exe") : null;
		var roots = Roots(a_mo2, a_s, exe, a_step);
		return a_learned.Files.FirstOrDefault(f => !roots.Any(r => Files.IsUnder(f.Live, r)))?.Live;
	}

	// a file of a learned set that is no longer in its folder (cleared away by hand, a data folder copied in part), or null
	public static string? Gone(Setup a_setup, string a_step, Learned a_learned) =>
		a_learned.Files.Select(f => Path.Combine(Folder(a_setup, a_step), f.Stored)).FirstOrDefault(f => !File.Exists(f));

	public static string GoneText(string a_file) => $"its learned settings are no longer whole: {a_file} is gone - set the tool up again";

	// a run: the learned settings in place before the tool starts (each live file in the run record first, so a crash puts the
	// player's own back); returns the live files, which the step puts back after
	public static List<string> Apply(RunContext a_ctx, string a_step)
	{
		var l = Load(a_ctx.Setup, a_step);
		if (l == null) {
			return [];
		}
		var dir = Folder(a_ctx.Setup, a_step);
		// a damaged or hand-edited record never reads a file from outside its own folder
		var bad = l.Files.FirstOrDefault(f => !Files.IsUnder(Path.Combine(dir, f.Stored), dir) || !Path.IsPathFullyQualified(f.Live));
		if (bad != null) {
			throw new StepFailedException($"its learned settings name a file outside their folder ({bad.Stored}) - set the tool up again");
		}
		// ... and never writes one anywhere but where this tool's settings are learned from (the check before a run says so first)
		if (Outside(l, a_ctx.Mo2, new StepSettings(a_ctx.Setup.StepSettings(a_step) ?? []), a_step) is { } outside) {
			throw new StepFailedException($"its learned settings name a file outside their folder: {outside} is in none of the folders this tool's settings are learned from " +
				"(has the tool moved?) - set the tool up again");
		}
		if (Gone(a_ctx.Setup, a_step, l) is { } gone) {
			throw new StepFailedException(GoneText(gone));
		}
		foreach (var f in l.Files) {
			StepKit.KeepFile(a_ctx, f.Live);
			Directory.CreateDirectory(Path.GetDirectoryName(f.Live)!);
			Files.WriteAtomic(f.Live, Files.ReadPatiently(Path.Combine(dir, f.Stored)));
		}
		a_ctx.Log.Detail($"{l.Tool}: its learned settings in place ({l.Files.Count} file(s), learned {l.At.ToLocalTime().ToString("MMM d HH:mm", InvariantCulture)})");
		return l.Files.Select(f => f.Live).ToList();
	}
}
