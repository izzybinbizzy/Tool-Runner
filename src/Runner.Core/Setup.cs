// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace ToolRunner;

public enum ShaderRebuild
{
	WhenChanged,
	Always,
	Never,
}

// One setup = one MO2 profile and how the runner treats it: which steps, in which order, each step's own settings, and the
// run-wide options. Stored as JSON; keys the runner does not know (and every "_note" key) are kept as they are on save.
public sealed class Setup
{
	public const int Schema = 2;

	public string File { get; private set; } = "";
	public JsonObject Root { get; private set; } = new();

	public string Name => Str(Root, "name") ?? Path.GetFileNameWithoutExtension(File);
	public string Mo2Exe => Str(Obj("mo2"), "exe") ?? "";
	public string? Mo2Instance => Str(Obj("mo2"), "instance");
	public string Profile => Str(Obj("mo2"), "profile") ?? "";
	public string BackupDir => Str(Root, "backups") ?? "";
	public int IdleMinutes => Int(Root, "idleMinutes") ?? 2;
	public bool AlertNotification => Bool(Obj("alerts"), "notification") ?? true;
	public bool AlertSound => Bool(Obj("alerts"), "sound") ?? true;
	public bool AlertFlash => Bool(Obj("alerts"), "flash") ?? false;

	public ShaderRebuild ShaderRebuild => Str(Root, "shaderRebuild")?.ToLowerInvariant() switch {
		"always" => ShaderRebuild.Always,
		"never" => ShaderRebuild.Never,
		_ => ShaderRebuild.WhenChanged,
	};

	public IReadOnlyList<string> LodOutputs => List(Root, "lodOutputs");
	public IReadOnlyList<string> BeforeRun => List(Root, "beforeRun");
	public IReadOnlyList<string> AfterRun => List(Root, "afterRun");

	// what is left out of what is told of Mod Organizer's changes (a profile only tests use, test mods)
	public IReadOnlyList<string> ChangesHideProfiles => List(Obj("changes"), "hideProfiles");
	public IReadOnlyList<string> ChangesHideMods => List(Obj("changes"), "hideModsStartingWith");

	// (a plugin named twice in other letters - a file edited by hand - counts once, the first time: a dictionary that ignores
	// letter case throws on it, and it is read after each step, where a run puts the profile back)
	public IReadOnlyDictionary<string, string> PlaceAfter
	{
		get {
			var after = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
			foreach (var p in (Root["placeAfter"] as JsonObject ?? []).Where(p => p.Value is JsonValue)) {
				after.TryAdd(p.Key, p.Value!.ToString());
			}
			return after;
		}
	}

	public IReadOnlyList<Profile.PlaceRule> Placement =>
		// (a setup file comes from anywhere: an entry whose two names are not both given is no rule, and the check names it)
		(Root["placement"] as JsonArray)?.OfType<JsonArray>().Where(IsPlace)
			.Select(a => new Profile.PlaceRule(a[0]!.ToString(), a[1]!.ToString(), a.Count > 2 && a[2]?.ToString() == "active")).ToList() ?? [];

	// a plugin place: two plugin names, each a string with something in it (a number, a true or "" names no plugin)
	static bool IsPlace(JsonArray a_entry) => a_entry.Count >= 2 && PluginName(a_entry[0]) && PluginName(a_entry[1]);

	static bool PluginName(JsonNode? a_n) => a_n is JsonValue v && v.TryGetValue<string>(out var s) && !string.IsNullOrWhiteSpace(s);

	// UseOld: the step is not run and the output it made before is used (OldOutput) - it counts only for a step that is on.
	// Hidden: the player hid the step from the list; a hidden step never runs, keeps its place and its settings
	public sealed record StepEntry(string Key, bool On, JsonObject Settings, bool UseOld = false, bool Hidden = false);

	public const string HiddenKey = "hidden";

	public List<StepEntry> Steps =>
		(Root["steps"] as JsonArray)?.OfType<JsonObject>().Select(o => new StepEntry(Str(o, "step") ?? "", Bool(o, "on") ?? true,
			o["settings"] as JsonObject ?? new JsonObject(), Bool(o, OldOutput.Key) ?? false, Bool(o, HiddenKey) ?? false)).Where(s => s.Key != "").ToList() ?? [];

	// Deleting steps that come with the program stays off until it is decided otherwise; a step another author's add-on brought
	// can always be deleted (Settings adds it again)
	public static readonly bool DeletesOurSteps;  // false (its default; CA1805 refuses writing it out)

	public static bool CanDelete(string a_key) => a_key.StartsWith(AddOns.KeyPrefix, StringComparison.Ordinal) || DeletesOurSteps;

	// a new game (the player starts a new character after the run): there is no save of theirs to keep clean or to bring
	// back, so the clean save and the final save are left out of every run while it is on (dyndolod.info/Help/Clean-Save)
	public bool NewGame => Bool(Root, "newGame") ?? false;

	public static readonly IReadOnlyList<string> SaveSteps = ["cleansave", "playsave"];

	public bool LeftOutForNewGame(string a_key) => NewGame && SaveSteps.Contains(a_key);

	// every output mod of the setup, in the order of its steps: a later one is built from the earlier ones, and its files win
	public IReadOnlyList<string> Outputs => [.. Steps.SelectMany(s => ((s.Settings["caches"] as JsonArray)?.OfType<JsonObject>().Select(c => Str(c, "output_mod")) ?? [])
		.Append(new StepSettings(s.Settings).OutputMod)).OfType<string>().Where(m => m != "").Distinct(StringComparer.OrdinalIgnoreCase)];

	// a step that is on, is not left out, and is set to use the output it made before: its tool does not run (OldOutput)
	public bool UsesOld(StepEntry a_s) => a_s.On && a_s.UseOld && !LeftOutForNewGame(a_s.Key) && OldOutput.CanKeep(a_s.Key, new StepSettings(a_s.Settings));

	// the steps that are switched on (and not left out for a new game), whether a run runs them or uses their old output. A step
	// this program does not have (one an older version had, or a name it never knew) is left out of every run: an older setup
	// file still loads, and the check says what it leaves out (NotKnown)
	public List<StepEntry> OnSteps => Steps.Where(s => s.On && !s.Hidden && !LeftOutForNewGame(s.Key) && (StepCatalog.Known(s.Key) || s.Key is "snowfixer" or "autoblend")).ToList();

	// the steps the setup names that this program does not have, each once
	public List<string> NotKnown => Steps.Select(s => s.Key).Where(k => !StepCatalog.Known(k) && k is not "snowfixer" and not "autoblend").Distinct().ToList();

	// the steps a run runs
	public List<StepEntry> EnabledSteps => OnSteps.Where(s => !UsesOld(s)).ToList();

	// the steps a run does not run, because the output each made before is used
	// (only of steps this version has: a removed step's old output is not managed)
	public List<StepEntry> KeptSteps => OnSteps.Where(UsesOld).ToList();

	public const string PgLiteMod = "PGLite";

	// PG Lite does while the game runs what PGPatcher builds ahead, so with PGLite ticked the PGPatcher step is switched off once
	// and runs only when the player ticks it back; that tick is kept as their choice until PGLite is unticked. Returns null when
	// nothing changed, "" for a quiet change, else the notice to show
	public string? ApplyPgLiteRule(bool a_pgLiteTicked)
	{
		if ((Root["steps"] as JsonArray)?.OfType<JsonObject>().FirstOrDefault(o => Str(o, "step") == "pgpatcher") is not { } step) {
			return null;
		}
		var settings = step["settings"] as JsonObject;
		if (settings == null) {
			settings = new JsonObject();
			step["settings"] = settings;
		}
		var on = Bool(step, "on") ?? true;
		if (!a_pgLiteTicked) {
			// switched off by this rule and not touched since: its reason is gone, so the step is on again, and said - left off, a
			// player who takes PGLite out would lose PGPatcher without ever having unticked it
			if (Bool(settings, "pglite_unticked") == true && !on) {
				settings.Remove("pglite_unticked");
				step["on"] = true;
				return "PGLite is no longer ticked in this profile, so the PGPatcher step is switched on again.";
			}
			var had = settings.Remove("pglite_unticked") | settings.Remove("with_pglite");
			return had ? "" : null;
		}
		if (Bool(settings, "with_pglite") == true || !on) {
			return null;
		}
		if (Bool(settings, "pglite_unticked") == true) {
			settings.Remove("pglite_unticked");
			settings["with_pglite"] = true;
			return "";
		}
		step["on"] = false;
		settings["pglite_unticked"] = true;
		return "PGLite is ticked in this profile, so the PGPatcher step was switched off (PGLite does that work in the game). With PBR textures and DynDOLOD, tick it again: it then makes only the files DynDOLOD needs.";
	}

	public JsonObject? StepSettings(string a_key) => Steps.FirstOrDefault(s => s.Key == a_key)?.Settings;

	JsonObject Obj(string a_key) => Root[a_key] as JsonObject ?? new JsonObject();

	// an emptied setting counts as not set (its default applies) - "" never runs PGPatcher without --autostart
	public static string? Str(JsonObject a_o, string a_key) =>
		a_o[a_key] is JsonValue v && v.TryGetValue<string>(out var s) && !string.IsNullOrWhiteSpace(s) ? s : null;

	public static int? Int(JsonObject a_o, string a_key) =>
		Num(a_o, a_key) is { } d && d >= int.MinValue && d <= int.MaxValue ? (int)d : null;

	// A number read from a file answers as any kind of number; one put into a setup in memory answers only as the kind it was made
	// with. Settings keeps a whole number typed there as a long: asked for as an int or a double alone it reads as not set, and the
	// window works with the default until the setup is loaded again. A setup file is also written by hand: a number or a switch in
	// quotes ("90", "false") says what it says without them, and one name where a list is read is a list of that one. Read as not
	// set, the step runs with its default while Settings shows what the file says
	// (a number past what a number holds - 1e400 - reads as endless: none)
	public static double? Num(JsonObject a_o, string a_key) =>
		a_o[a_key] is JsonValue v && (v.TryGetValue<double>(out var d) ? d : v.TryGetValue<long>(out var l) ? l : v.TryGetValue<int>(out var i) ? i :
			v.TryGetValue<string>(out var s) && double.TryParse(s.Trim(), System.Globalization.NumberStyles.Float, InvariantCulture, out var typed) ? typed : double.NaN) is var n &&
		double.IsFinite(n) ? n : null;

	public static bool? Bool(JsonObject a_o, string a_key) =>
		a_o[a_key] is JsonValue v ? (v.TryGetValue<bool>(out var b) ? b : v.TryGetValue<string>(out var s) && bool.TryParse(s, out var typed) ? typed : null) : null;

	public static List<string> List(JsonObject a_o, string a_key) => a_o[a_key] switch {
		JsonArray many => many.Select(n => n?.ToString() ?? "").Where(s => s != "").ToList(),
		JsonValue v when v.TryGetValue<string>(out var one) && !string.IsNullOrWhiteSpace(one) => [one],
		_ => [],
	};

	static readonly JsonDocumentOptions ReadOptions = JsonRead.ByHand;
	static readonly JsonSerializerOptions WriteOptions = JsonWrite.IndentedLetters;

	// what the program keeps beside the setups (the tools' versions, the outputs' sizes): files of its own in that folder, never
	// setups - a list of setups leaves them out
	public static readonly IReadOnlyList<string> StoreNames = ["tool versions.json", "output sizes.json"];

	public static bool IsStore(string a_file) => StoreNames.Contains(Path.GetFileName(a_file), StringComparer.OrdinalIgnoreCase);

	public static Setup Load(string a_file) => FromText(Files.DecodeText(Files.ReadPatiently(a_file)), a_file);

	// The file's text as this setup was read from it, or last written to it (null: neither)
	public string? OnFile { get; set; }

	// The file holds something else than this setup was read from: another window of the program saved it, or an editor. A whole
	// setup written over it from memory would take that change back out with no word
	public bool ChangedOutside()
	{
		// (not to be read this moment: the write itself says what is wrong)
		return Files.Or(false, () => OnFile != null && System.IO.File.Exists(File) && Files.ReadSharedText(File) != OnFile);
	}

	public const string ChangedOutsideText = Reasons.SetupChanged;

	// a setup file's text as its object, read as Load reads it (comments and a last comma allowed); null when it holds no object
	public static JsonObject? RootOf(string a_text) => JsonNode.Parse(a_text, documentOptions: ReadOptions) as JsonObject;

	// ... and written as Save writes it
	public static string TextOf(JsonNode a_root) => a_root.ToJsonString(WriteOptions);

	// the setup as these bytes say, read as Load reads them (the preview reads the file once and shows exactly what then runs)
	public static Setup Parse(byte[] a_bytes, string a_file) => FromText(Files.DecodeText(a_bytes), a_file);

	static Setup FromText(string a_text, string a_file)
	{
		var node = JsonNode.Parse(a_text, documentOptions: ReadOptions) as JsonObject ??
		           throw new InvalidDataException(Reasons.Of(Reasons.NoSetupFile, a_file));
		// (no path, name or command of Windows' can hold one: each place that opened such a path ended with an error of its own)
		if (HoldsNull(node)) {
			throw new InvalidDataException(Reasons.Of(Reasons.SetupHoldsNull, a_file));
		}
		TakeInFolders(node);
		return new Setup { File = a_file, Root = node, OnFile = a_text };
	}

	// An older setup names in "tool_writes" the mod Landscape Fixer filled on its way to the output mod, emptied at every run - also
	// where it was the output of another profile. It builds straight into the output mod now: what stands there is an old output, and
	// off for this profile
	static void TakeInFolders(JsonObject a_root)
	{
		foreach (var s in (a_root["steps"] as JsonArray ?? []).OfType<JsonObject>().Select(o => o["settings"]).OfType<JsonObject>().Where(s => s.ContainsKey("tool_writes"))) {
			var (folder, off) = (Str(s, "tool_writes"), List(s, "replaces"));
			s.Remove("tool_writes");
			if (folder != null && !folder.Equals(new StepSettings(s).OutputMod, StringComparison.OrdinalIgnoreCase) && !off.Contains(folder, StringComparer.OrdinalIgnoreCase)) {
				s["replaces"] = new JsonArray([.. off.Append(folder).Select(m => JsonValue.Create(m))]);
			}
		}
	}

	static bool HoldsNull(JsonNode? a_node) => a_node switch {
		JsonObject o => o.Any(p => p.Key.Contains('\0', StringComparison.Ordinal) || HoldsNull(p.Value)),
		JsonArray a => a.Any(HoldsNull),
		JsonValue v => v.TryGetValue<string>(out var text) && text.Contains('\0', StringComparison.Ordinal),
		_ => false,
	};

	public static Setup FromJson(JsonObject a_root, string a_file = "") => new() { Root = a_root, File = a_file };

	// a step's key names its one row everywhere (its settings, a run of it alone, its place): a file with two rows of a key, a hidden
	// one among them, is refused whole (null: each stands once)
	public string? Twice => Steps.GroupBy(s => s.Key).Where(g => g.Count() > 1).Select(g => g.Key).ToList() is { Count: > 0 } twice ? "a step is listed twice: " + string.Join(", ", twice) : null;

	// what is wrong with it, in plain words (empty = fine)
	public List<string> Problems()
	{
		var p = new List<string>();
		if (Mo2Exe == "") p.Add("Mod Organizer's program is not set");
		if (Profile == "") p.Add(Reasons.ProfileUnset);
		if (BackupDir == "") p.Add("the backup folder is not set");
		// whole local paths only: a relative one would follow whatever folder the run was started from
		// (and the folder ACMOS reads: what it holds is moved into a mod); a hidden step never runs: what it names is judged when it
		// is shown again
		foreach (var (what, dir) in Folders([.. Steps.Where(s => !s.Hidden).Select(s => s.Key)]).Concat(Steps.Where(s => !s.Hidden).Select(s => ($"the folder {StepCatalog.Name(s.Key)} reads", Str(s.Settings, "reads") ?? "")))) {
			if (dir != "" && (!Path.IsPathFullyQualified(dir) || dir.StartsWith(@"\\", StringComparison.Ordinal))) {
				p.Add($"{what} must be a whole path on this PC (starting with its drive, like D:\\...): {dir}");
			}
		}
		if (Steps.Count == 0) p.Add("the setup has no steps");
		if (EnabledSteps.Count == 0) p.Add(KeptSteps.Count > 0 ? "every step that is switched on uses its old output - nothing would run" :
			Steps.Any(s => s.On) && Steps.Where(s => s.On).All(s => NotKnown.Contains(s.Key)) ? "none of the steps it has switched on is one this version has: " + string.Join(", ", NotKnown) :
			Steps.Any(s => s.On && s.Hidden) && Steps.Where(s => s.On && !s.Hidden).All(s => LeftOutForNewGame(s.Key) || NotKnown.Contains(s.Key)) ?
				"nothing would run: the other steps that are switched on are hidden, and a hidden step does not run" :
			Steps.Any(s => s.On) ? "only the save steps are switched on, and they are left out for a new game" : "every step is switched off");
		if (Twice is { } twice) p.Add(twice);
		// SnowFixer and AutoBlend are no longer supported: Landscape Fixer, by the same author, replaced both (hidden, such a step
		// is out of every run already)
		foreach (var gone in Steps.Where(s => !s.Hidden).Select(s => s.Key).Where(k => k is "snowfixer" or "autoblend").Distinct()) {
			p.Add($"{(gone == "snowfixer" ? "SnowFixer" : "AutoBlend")} is no longer supported - Landscape Fixer replaced it: add Landscape Fixer and take this step out");
		}
		// A setup file comes from anywhere (a guide, a Discord). What it gives as a mod's name is joined to Mod Organizer's mods
		// folder as it stands: with a folder part in it ("..\..\profiles\Default") or a whole path, a meta.ini was written there,
		// a line put into the mod list and everything in that folder moved into the run's backup. Only a plain folder name is a mod
		foreach (var (where, name) in ModNames(false).Where(m => !PlainName(m.Name)).DistinctBy(m => m.Name).Take(5)) {
			p.Add($"{where} is not a mod's name (one plain folder name: no \\ / : and no \"..\", and none Windows keeps for a device, like CON or NUL): {name}");
		}
		foreach (var (where, name) in ModNames().Where(m => FilledKeys.Any(k => m.Where.EndsWith($"\"{k}\"", StringComparison.Ordinal)) && NeverAMod(m.Name)).DistinctBy(m => m.Name).Take(5)) {
			p.Add($"{where} is not a mod's name to Mod Organizer: a folder whose name ends in \"backup\" (with a number after it or not) is a backup copy to it, one that ends in \"_separator\" a separator, " +
				$"and one called \"overwrite\" is taken already. What is built there would never reach the game - rename the mod in Mod Organizer and give its new name here: {name}");
		}
		// its own name names the run's folder and its backup: with a folder part in it those landed outside the program's data
		if (Str(Root, "name") is { } own && !PlainName(own)) {
			p.Add($"the setup's name is not a plain name (one folder name: no \\ / : * ? \" < > | and no \"..\", and none Windows keeps for a device, like CON or NUL): {own}");
		}
		if (Root["placement"] is JsonArray places && places.Any(e => e is not JsonArray a || !IsPlace(a))) {
			p.Add("the setup's \"placement\" holds an entry that is not [plugin, place]");
		}
		// a place that is none of the three was read as "end": a slip of the hand ("afer:Skyrim.esm") moved the plugin to the very end
		foreach (var odd in Placement.Where(r => r.Where is not ("last_master" or "end") && !(r.Where.StartsWith("after:", StringComparison.OrdinalIgnoreCase) && r.Where.Length > 6)).Take(3)) {
			p.Add($"the setup's \"placement\" gives {odd.Plugin} the place \"{odd.Where}\" - a place is last_master, after:<plugin> or end");
		}
		return p;
	}

	// the settings whose value the engine takes as a mod's name (or, "settings", as a file's own name in a fixed folder)
	static readonly string[] NameKeys = ["output_mod", "then_move_to_mod", "pgpatcher_mod", "shader_mod", "settings_mod", "settings",
		"replaces", "enable_during", "disable_during"];

	// ... those of them a run builds into
	static readonly string[] FilledKeys = ["output_mod", "then_move_to_mod", "pgpatcher_mod"];

	// A folder Mod Organizer reads as something else than a mod, by its name alone (its source, 2.5.2: ModInfo::isBackupName and
	// isSeparatorName, letter case and all): it gets no line in the mod list, and one written there is taken out again
	public static bool NeverAMod(string a_name) => System.Text.RegularExpressions.Regex.IsMatch(a_name, @"(backup[0-9]*|_separator)\z", System.Text.RegularExpressions.RegexOptions.CultureInvariant) ||
		a_name.Equals("overwrite", StringComparison.OrdinalIgnoreCase);

	// every such value in the setup (a cache list's too), with where it stands (a_hiddenToo: the hidden steps' too)
	public IEnumerable<(string Where, string Name)> ModNames(bool a_hiddenToo = true)
	{
		static IEnumerable<(string, string)> Walk(JsonNode? a_node, string a_step)
		{
			if (a_node is JsonArray list) {
				foreach (var x in list.SelectMany(e => Walk(e, a_step))) {
					yield return x;
				}
			} else if (a_node is JsonObject o) {
				foreach (var (key, value) in o) {
					if (!NameKeys.Contains(key)) {
						foreach (var x in Walk(value, a_step)) {
							yield return x;
						}
						continue;
					}
					foreach (var one in value is JsonArray many ? many.ToList() : [value]) {
						if (one is JsonValue v && v.TryGetValue<string>(out var name) && name != "") {
							yield return ($"{StepCatalog.Name(a_step)}, \"{key}\"", name);
						}
					}
				}
			}
		}
		return List(Root, "lodOutputs").Select(m => ("\"lodOutputs\"", m)).Concat(Steps.Where(s => a_hiddenToo || !s.Hidden).SelectMany(s => Walk(s.Settings, s.Key)));
	}

	// one plain folder (or file) name, as Windows takes one
	public static bool PlainName(string a_name) =>
		a_name.Trim() != "" && a_name is not "." and not ".." && !a_name.EndsWith('.') && !a_name.EndsWith(' ') &&
		a_name.IndexOfAny(['\\', '/', ':', '*', '?', '"', '<', '>', '|']) < 0 && !a_name.Any(char.IsControl) && !IsDeviceName(a_name);

	// the names Windows keeps for its devices: a file or folder called one of them, with an ending too ("NUL.txt"), is that device
	static readonly string[] DeviceNames = ["CON", "PRN", "AUX", "NUL", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
		"LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
		// (Windows reads the small raised digits as the digits)
		"COM\u00B9", "COM\u00B2", "COM\u00B3", "LPT\u00B9", "LPT\u00B2", "LPT\u00B3", "CONIN$", "CONOUT$"];

	public static bool IsDeviceName(string a_name) => DeviceNames.Contains(a_name.Split('.')[0].Trim(), StringComparer.OrdinalIgnoreCase);

	// A setup that came from somewhere else never runs a command on this PC: its own commands before and after a run are taken
	// out (the sharing side takes them out too, but a file passed around need not have come through it). Returns how many went
	public int TakeOutCommands()
	{
		var n = BeforeRun.Count + AfterRun.Count;
		Root.Remove("beforeRun");
		Root.Remove("afterRun");
		return n;
	}

	// the files Windows starts as a program
	static readonly string[] ProgramKinds = [".exe", ".bat", ".cmd", ".com", ".scr", ".pif", ".ps1", ".vbs"];

	// a step's setting that names a program: by its key ("exe", "fasterngio_exe", Synthesis's "exe_path" - whatever the
	// value ends with, since the step starts it), or by what its value ends with
	static bool NamesProgram(string a_key, string a_value) =>
		a_key is "exe" || a_key.EndsWith("_exe", StringComparison.Ordinal) || a_key.StartsWith("exe_", StringComparison.Ordinal) ||
		ProgramKinds.Any(x => a_value.Trim().Trim('"').EndsWith(x, StringComparison.OrdinalIgnoreCase));

	// A letter that makes a shown text read as another one: a line break and the other control letters, and those that turn the text after them round
	public static bool Misleads(char a_c) => char.IsControl(a_c) || a_c is '\u2028' or '\u2029' or (>= '\u202A' and <= '\u202E') or (>= '\u2066' and <= '\u2069') or '\u200E' or '\u200F' or '\u061C';

	// What the setup starts on this PC by itself, one line each, in words: Mod Organizer, its own commands before and after
	// a run, and every program a step names - what is taken out of a setup that is brought in from elsewhere. A step that is
	// switched off counts too: switching it on is one click, and asks nothing
	public List<string> Starts()
	{
		var lines = new List<string>();
		if (Mo2Exe != "") {
			lines.Add("Mod Organizer: " + Mo2Exe);
		}
		lines.AddRange(BeforeRun.Select(c => Reasons.Of(Shares.BeforeRun, c)));
		lines.AddRange(AfterRun.Select(c => Reasons.Of(Shares.AfterRun, c)));
		if (Bool(Root, AddOns.NoAskSetting) == true) {
			lines.Add(Shares.AddOnsUnasked);
		}
		if (Bool(Root, AiSetting) == true) {
			lines.Add(Shares.Assistant);
		}
		foreach (var s in Steps) {
			if (s.Key.StartsWith(AddOns.KeyPrefix, StringComparison.Ordinal)) {
				// (the program is the mod's, named by its add-on file: what the setup says is that this very file was allowed. One
				// nobody has allowed starts nothing)
				if (Str(s.Settings, "sha") is { Length: > 0 } sha) {
					lines.Add(Reasons.Of(Shares.AddOnAllowed, StepCatalog.Name(s.Key), sha[..Math.Min(12, sha.Length)]));
				}
			}
			foreach (var (key, value) in s.Settings) {
				// ("image" is the name the tool's process runs under, which the step waits for: it starts nothing)
				if (key != "image" && value is JsonValue v && v.TryGetValue<string>(out var text) && text.Trim() != "" && NamesProgram(key, text)) {
					lines.Add($"{StepCatalog.Name(s.Key)} ({key}): {text}");
				} else if (key == "executable" && value is JsonValue e && e.TryGetValue<string>(out var entry) && entry.Trim() != "") {
					// (the entry of Mod Organizer's own list the step starts: only a program the player put on that list, but a
					// started one all the same - a changed entry asks again)
					lines.Add(Reasons.Of(Shares.Entry, StepCatalog.Name(s.Key), entry));
				}
			}
		}
		// (each in one line, whatever a value of the file holds)
		return [.. lines.Select(l => l.Any(Misleads) ? string.Concat(l.Select(c => Misleads(c) ? '\uFFFD' : c)) : l)];
	}

	// A mark of what the setup starts: the same for as long as none of it changes, whatever else in the setup does - its steps put
	// in another order included
	public string StartsMark() =>
		Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(string.Join("\n", Starts().Order(StringComparer.Ordinal)))));

	// the player's leave for an AI assistant to drive the setup (Runner.App's Mcp): never brought in with a setup from elsewhere
	public const string AiSetting = "aiControl";

	// A setup that came from somewhere else never starts a program on this PC that the player did not point it at, and never
	// allows an add-on for them: every program path it names is taken out (Mod Organizer's and each step's), and with it every
	// add-on step's approval and the setting that turns the add-on question off. Returns what went, in words
	public List<string> TakeOutWhatStartsPrograms()
	{
		var gone = new List<string>();
		if (Root["mo2"] is JsonObject mo2 && Str(mo2, "exe") is { Length: > 0 }) {
			mo2["exe"] = "";
			gone.Add(Shares.Mo2Started);
		}
		if (Root.Remove(AddOns.NoAskSetting)) {
			gone.Add(Reasons.Of(Shares.Unasked, AddOns.NoAskSetting));
		}
		if (Root.Remove(AiSetting)) {
			gone.Add(Reasons.Of(Shares.AssistantAllowed, AiSetting));
		}
		foreach (var s in Steps) {
			foreach (var (key, value) in s.Settings.ToList()) {
				if (value is JsonValue v && v.TryGetValue<string>(out var text) && text.Trim() != "" && NamesProgram(key, text)) {
					s.Settings.Remove(key);
					gone.Add(Reasons.Of(Shares.ProgramStarted, StepCatalog.Name(s.Key), key));
				}
			}
			if (s.Key.StartsWith(AddOns.KeyPrefix, StringComparison.Ordinal) && s.Settings.Remove("sha")) {
				gone.Add(Reasons.Of(Shares.Approval, s.Key[AddOns.KeyPrefix.Length..]));
			}
		}
		return gone;
	}

	// the folders the setup itself names (empty ones included): its backups, its scratch, each step's output (a_steps: of those
	// steps only)
	public IEnumerable<(string What, string Dir)> Folders(IReadOnlyCollection<string>? a_steps = null) =>
		new[] { ("the backup folder", BackupDir), ("the scratch folder", Str(Root, "scratch") ?? "") }
			.Concat(Steps.Where(s => a_steps == null || a_steps.Contains(s.Key)).Select(s => ($"{StepCatalog.Name(s.Key)}'s output folder", Str(s.Settings, "output_dir") ?? "")));

	public void Save(string? a_file = null)
	{
		File = a_file ?? File;
		var text = Text();
		Files.WriteAtomic(File, text);
		OnFile = text;
	}

	// the setup as its file holds it
	public string Text()
	{
		Root["schema"] = Schema;
		return Root.ToJsonString(WriteOptions);
	}

	// this setup's own copies: its name, the time, and for the later ones of one second a number
	static System.Text.RegularExpressions.Regex CopyOf(string a_file) => new("^" + System.Text.RegularExpressions.Regex.Escape(Path.GetFileNameWithoutExtension(a_file)) +
		@" (\d{4}-\d\d-\d\d \d\d-\d\d-\d\d)(?: (\d{1,9}))?\.json$");

	// the copies of a renamed setup take its new name, so they are still found as its own (one that will not, or whose name is
	// taken, stays under the old one: it is only a copy)
	public static void RenameCopies(string a_from, string a_to, string a_copies)
	{
		try {
			if (!Directory.Exists(a_copies)) {
				return;
			}
			var (own, was, now) = (CopyOf(a_from), Path.GetFileNameWithoutExtension(a_from), Path.GetFileNameWithoutExtension(a_to));
			foreach (var f in Directory.GetFiles(a_copies, "*.json").Where(f => own.IsMatch(Path.GetFileName(f)))) {
				try {
					System.IO.File.Move(f, Path.Combine(a_copies, now + Path.GetFileName(f)[was.Length..]), false);
				} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
				}
			}
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
		}
	}

	// The newest copy of a setup that reads as one, with the time it was made; null when there is none. For a setup file that was
	// damaged (edited by hand, cut off by another program): writing its text back is a save like any other, which keeps the
	// damaged file among the copies
	public static (string Text, DateTime At)? NewestCopyThatReads(string a_file, string a_copies)
	{
		if (!Directory.Exists(a_copies)) {
			return null;
		}
		var own = CopyOf(a_file);
		foreach (var (path, match) in Directory.GetFiles(a_copies, "*.json").Select(f => (f, own.Match(Path.GetFileName(f)))).Where(c => c.Item2.Success)
			         .OrderByDescending(c => c.Item2.Groups[1].Value, StringComparer.Ordinal).ThenByDescending(c => c.Item2.Groups[2].Success ? int.Parse(c.Item2.Groups[2].Value, InvariantCulture) : 1)) {
			try {
				if (Load(path).Steps.Count > 0) {
					return (Files.ReadSharedText(path), DateTime.ParseExact(match.Groups[1].Value, "yyyy-MM-dd HH-mm-ss", InvariantCulture));
				}
			} catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidDataException or InvalidOperationException or FormatException) {
				// (the damaged file itself may be the newest: the one before it)
			}
		}
		return null;
	}

	// how many copies of a setup's earlier files are kept beside the data (the newest ones)
	public const int CopiesKept = 20;

	// A setup's text written to its file, with the file as it stood copied into a_copies first (under the setup's name and
	// the time; only the newest CopiesKept of that setup stay). Disk work alone, on text made beforehand: the window calls
	// it away from its own thread, where a slow disk held up every click. Returns why it was not written, or null when it was
	// a_now: the time the copy is named after (the offline tests name one; else now)
	public static string? WriteKeepingACopy(string a_file, string a_text, string a_copies, DateTime? a_now = null)
	{
		try {
			Directory.CreateDirectory(a_copies);
			if (System.IO.File.Exists(a_file)) {
				var name = Path.GetFileNameWithoutExtension(a_file);
				var stamp = (a_now ?? DateTime.Now).ToString("yyyy-MM-dd HH-mm-ss", InvariantCulture);
				var own = CopyOf(a_file);
				List<(FileInfo File, string Stamp, int Number)> Own() => [.. new DirectoryInfo(a_copies).GetFiles("*.json").Select(f => (File: f, Is: own.Match(f.Name))).Where(c => c.Is.Success)
					.Select(c => (c.File, c.Is.Groups[1].Value, c.Is.Groups[2].Success ? int.Parse(c.Is.Groups[2].Value, InvariantCulture) : 1))];
				// A copy is never written over: two saves within one second each keep the file as it stood before them (the later
				// ones carry a number after the time). The number is one above the highest of that second that is still there,
				// never a free one below it: once the tidy below has taken the oldest of that second away, its name reads as the
				// oldest again and the copy just made under it would be the next one tidied away
				var number = Own().Where(c => c.Stamp == stamp).Select(c => c.Number).DefaultIfEmpty(0).Max() + 1;
				var made = Path.Combine(a_copies, $"{name} {stamp}{(number == 1 ? "" : " " + number.ToString(InvariantCulture))}.json");
				Files.Copy(a_file, made);
				// The copy just made always stays, and the newest of the others with it: by their time, then by the number of those
				// made in one second. (With the PC's clock set back, the others all read newer than it - tidied by time alone, the
				// copy of the version this save replaces would be the one that goes)
				foreach (var old in Own().Where(c => !Files.SamePath(c.File.FullName, made)).OrderByDescending(c => c.Stamp, StringComparer.Ordinal).ThenByDescending(c => c.Number).Skip(CopiesKept - 1)) {
					// (one that will not go stays for the next save: an old copy never stops the setup itself from being saved)
					Files.TryDelete(old.File.FullName);
				}
			}
			Files.WriteAtomic(a_file, a_text);
			return null;
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			return e.Message;
		}
	}

	// every setting as a_from has it, and none besides
	public void Become(JsonObject a_from)
	{
		Root.Clear();
		foreach (var (key, value) in a_from) {
			Root[key] = value?.DeepClone();
		}
	}

	public Setup Clone() => FromJson((JsonObject)Root.DeepClone(), File);

	// What an editor changed (a_edited, opened on a_base) laid over the setup as it is now (a_now): a value the editor changed
	// takes the editor's, a value it left alone keeps the one it has now - so a step hidden, deleted, moved or switched in the
	// main window while Settings stood open stays so. Objects are merged key by key; a step entry is found by its step and its
	// place among the entries of that step, and an entry deleted meanwhile takes the editor's changes to it along. An editor
	// whose list of steps has another shape than the one it opened on (it never adds or takes one) gives its own list
	public static JsonObject MergeEdits(JsonObject a_base, JsonObject a_edited, JsonObject a_now)
	{
		var merged = (JsonObject)a_now.DeepClone();
		MergeInto(a_base, a_edited, merged, true);
		return merged;
	}

	static void MergeInto(JsonObject a_base, JsonObject a_edited, JsonObject a_into, bool a_top)
	{
		foreach (var key in a_base.Select(p => p.Key).Union(a_edited.Select(p => p.Key)).ToList()) {
			var had = a_base.TryGetPropertyValue(key, out var was);
			var has = a_edited.TryGetPropertyValue(key, out var now);
			if (had == has && JsonNode.DeepEquals(was, now)) {
				continue;
			}
			if (!has) {
				a_into.Remove(key);
			} else if (a_top && key == "steps" && was is JsonArray baseSteps && now is JsonArray editedSteps && a_into[key] is JsonArray steps) {
				MergeSteps(baseSteps, editedSteps, steps, a_into);
			} else if (was is JsonObject wasObj && now is JsonObject nowObj && a_into[key] is JsonObject intoObj) {
				MergeInto(wasObj, nowObj, intoObj, false);
			} else {
				a_into[key] = now?.DeepClone();
			}
		}
	}

	static void MergeSteps(JsonArray a_base, JsonArray a_edited, JsonArray a_steps, JsonObject a_into)
	{
		string? Key(JsonNode? a_n) => a_n is JsonObject o ? Str(o, "step") : null;
		var sameShape = a_base.Count == a_edited.Count && a_base.Zip(a_edited).All(p => p.First is JsonObject == p.Second is JsonObject && Key(p.First) == Key(p.Second));
		if (!sameShape) {
			a_into["steps"] = a_edited.DeepClone();
			return;
		}
		for (var i = 0; i < a_base.Count; ++i) {
			if (JsonNode.DeepEquals(a_base[i], a_edited[i])) {
				continue;
			}
			if (a_base[i] is not JsonObject was || a_edited[i] is not JsonObject now || Key(was) is not { } step) {
				continue;
			}
			// (a file that lists a step twice is refused at a start, and can still be put right here: its row is the one that stands as this
			// one was opened, wherever it was moved meanwhile; else the one at its place)
			var same = a_steps.Where(n => Key(n) == step).ToList();
			var place = same.ElementAtOrDefault(a_base.Take(i).Count(n => Key(n) == step));
			if ((JsonNode.DeepEquals(place, was) ? place : same.FirstOrDefault(n => JsonNode.DeepEquals(n, was)) ?? place) is JsonObject target) {
				MergeInto(was, now, target, false);
			}
		}
	}
}
