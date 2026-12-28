// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace ToolRunner.Steps;

// Landscape Fixer's launcher (Cl3mus): its settings are saved in the tool, one button starts it, a box says "complete". Its settings
// are pointed at the output mod for the run, emptied first (its folder "LandscapeFixer Output", which every profile shares, is left alone)
public abstract class LauncherStep : IStep
{
	public abstract string Key { get; }
	protected abstract string TitleRx { get; }
	protected abstract string[] StartNames { get; }
	protected abstract string SettingsFile(RunContext a_ctx);
	// the settings the tool itself starts from where that file is not there yet
	protected virtual string? FirstSettings => null;

	// the tool keeps one Mod Organizer, profile and output in its own settings, whatever it was last pointed at: without this it
	// builds from that other profile and writes into that other mods folder. The file goes back after the step
	// a_instance null: the mods are in Vortex, whose deployed game folder the tool reads as any game (its "None / Vortex")
	public static string PointedAt(string? a_settings, string? a_instance, string a_profile, string a_game, string a_output)
	{
		var json = a_settings is { Length: > 0 } ? JsonNode.Parse(a_settings, documentOptions: JsonRead.Plain)?.AsObject() ?? [] : [];
		json["ModManager"] = a_instance == null ? 0 : 1;
		json["Mo2InstancePath"] = a_instance ?? "";
		json["Mo2ProfileName"] = a_instance == null ? "" : a_profile;
		json["GameLocation"] = a_game;
		json["OutputLocation"] = a_output;
		return json.ToJsonString(JsonWrite.Indented);
	}

	// The tool's window and its settings file are its author's and may change in any version, with no word to this program: a
	// failure that comes from reading them is this program's to fix, and says so - its author is never sent the report
	public static string OursToFix(string a_name) =>
		$" This is Tool Runner's to fix, not {a_name}'s: a newer {a_name} may have changed its window or its settings file. Report it on Tool Runner's GitHub page, never on {a_name}'s Mod Page.";

	// the fields that decide what the tool reads and where it writes: one renamed in its settings file would leave this
	// program's value unread, and the tool would build from whatever profile and into whatever folder it was last pointed at
	// (the game's folder too: renamed, the tool would read its own new key and build for a game folder it was given before)
	static readonly string[] Pointing = ["Mo2InstancePath", "Mo2ProfileName", "GameLocation", "OutputLocation"];

	// and the field that tells it which mod manager the mods are in (PointedAt writes it as Mod Organizer's every run)
	const string Manager = "ModManager";

	// the first of those fields a settings file the tool already wrote does not hold (null: all there, or no file yet - a new
	// one gets them all). A file that holds no object, or an empty one, holds none of them
	public static string? MissingField(string? a_settings)
	{
		if (a_settings == null) {
			return null;
		}
		if (a_settings.Trim().Length == 0) {
			return Pointing[0];
		}
		var held = JsonNode.Parse(a_settings, documentOptions: JsonRead.Plain) as JsonObject;
		return held == null ? Pointing[0] : Pointing.Append(Manager).FirstOrDefault(k => !held.ContainsKey(k));
	}

	// What stops the step in the tool's settings file before anything of it changes (null: nothing - no file yet is fine, a new
	// one gets every field): a file that is there but blank, one that does not read as settings, one that lost a field this
	// program points
	public static string? SettingsProblem(string? a_settings, string a_name)
	{
		if (a_settings != null && a_settings.Trim().Length == 0) {
			return $"{a_name}'s settings file is empty - nothing was changed and {a_name} was not started. Open {a_name} once through Mod Organizer, let it save its settings, then run the step again.";
		}
		string? gone;
		try {
			gone = MissingField(a_settings);
		} catch (JsonException) {
			return $"{a_name}'s settings file does not read as settings - nothing was changed and {a_name} was not started." + OursToFix(a_name);
		}
		var why = gone == Manager ? "tell it which mod manager holds the mods" : "point it at this profile and this output";
		return gone == null ? null : $"{a_name}'s settings file no longer holds \"{gone}\", which Tool Runner sets to {why} - nothing was changed and {a_name} was not started." + OursToFix(a_name);
	}

	// the tool's settings file still holds every field this program points: looked at before anything of the step is changed
	void CheckSettings(RunContext a_ctx)
	{
		var file = SettingsFile(a_ctx);
		if (SettingsProblem(File.Exists(file) ? Files.ReadSharedText(file) : null, StepCatalog.Name(Key)) is { } why) {
			throw new StepFailedException(why);
		}
	}

	void PointAtThisRun(RunContext a_ctx, string a_output)
	{
		var file = SettingsFile(a_ctx);
		// the instance is the folder that holds ModOrganizer.ini (its base folder can point elsewhere - a mods folder moved off it)
		var text = PointedAt(File.Exists(file) ? Files.ReadSharedText(file) : StartsFrom(FirstSettings), a_ctx.Mo2.Vortex != null ? null : Path.GetDirectoryName(a_ctx.Mo2.IniPath)!, a_ctx.Profile.Name, a_ctx.Mo2.GameDir, a_output);
		StepKit.KeepFile(a_ctx, file);
		Directory.CreateDirectory(Path.GetDirectoryName(file)!);
		Files.WriteAtomic(file, text);
		a_ctx.Log.Detail($"{StepCatalog.Name(Key)}: pointed at this profile and {Path.GetFileName(a_output)}");
	}

	// (one that does not read is none to the tool either)
	static string? StartsFrom(string? a_file)
	{
		try {
			return a_file != null && File.Exists(a_file) && Files.ReadSharedText(a_file) is var text && JsonNode.Parse(text, documentOptions: JsonRead.Plain) is JsonObject ? text : null;
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) {
			return null;
		}
	}

	public IEnumerable<Issue> Check(CheckContext a_c, StepSettings a_s)
	{
		foreach (var i in StepKit.CheckExecutable(a_c, Key, a_s.Str("executable"), a_s.Str("args"))) yield return i;
		if (a_s.OutputMod == null) yield return new Issue(Key, true, "no output mod is set");
	}

	// the folder beside its program that holds its translations (each a JSON file with its button's words), or null
	protected virtual string? TranslationFolder => null;

	// The argument that has the program at a_exe do its whole run by itself and end (null: that version has none, so its button is
	// pressed), and the file such a run leaves its words in
	protected virtual string? WorksAlone(string? a_exe) => null;
	protected virtual string? OwnLog => null;

	// the plugin a finished run writes last (null = none known)
	protected virtual string? OutputPlugin => null;

	// the names its start button may carry: its own words in every language it ships ("run" > "generate" in each translation file
	// - a tool set to another language is understood too), then the English ones
	public static List<string> StartButtonNames(string? a_translations, IEnumerable<string> a_english) =>
		InEveryLanguage(a_translations, "run", "generate").Concat(a_english).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

	// one text of the tool's (where it stands in each of its translation files) in every language it has
	protected static List<string> InEveryLanguage(string? a_translations, params string[] a_path)
	{
		var names = new List<string>();
		if (a_translations != null && Directory.Exists(a_translations)) {
			foreach (var f in Directory.EnumerateFiles(a_translations, "*.json")) {
				try {
					// a file of another shape (a list, a plain value) is passed over - indexing it by name would throw and stop the step
					JsonNode? at = JsonNode.Parse(Files.ReadSharedText(f), documentOptions: JsonRead.Plain);
					foreach (var part in a_path) {
						at = (at as JsonObject)?[part];
					}
					if (at is JsonValue v && v.TryGetValue<string>(out var n) && n.Trim() != "") {
						names.Add(n.Trim());
					}
				} catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException) {
				}
			}
		}
		return names;
	}

	static bool Exited(System.Diagnostics.Process a_p)
	{
		try {
			return a_p.HasExited;
		} catch (InvalidOperationException) {
			return true;
		}
	}

	static string Short(string a_t) => a_t.Length > 400 ? "..." + a_t[^400..] : a_t;

	// what its window says, for a failure: its text boxes (Landscape Fixer's run log) last, the labels before them
	static string WindowSays(System.Windows.Automation.AutomationElement a_w)
	{
		var log = Uia.EditTexts(a_w).OrderBy(t => t.Length).LastOrDefault() ?? "";
		return Short(Uia.TextOf(a_w, 1500) + (log.Trim() == "" ? "" : " | its log: " + log.Trim()));
	}

	public void Run(RunContext a_ctx, StepSettings a_s)
	{
		var mod = a_s.OutputMod!;
		var name = StepCatalog.Name(Key);
		// the process to watch: the setup's own, else the program MO2's entry starts (its title need not be the file's name)
		var image = a_s.Str("image") ?? (a_ctx.Mo2.Executable(a_s.Req("executable"))?.Binary is { Length: > 0 } binary ? Path.GetFileName(binary) : a_s.Req("executable") + ".exe");
		CheckSettings(a_ctx);
		StepKit.ParkMod(a_ctx, Key, mod);
		var outDir = a_ctx.Mo2.ModDir(mod);
		var t0 = DateTime.UtcNow;
		PointAtThisRun(a_ctx, outDir);
		var exeDir = a_ctx.Mo2.Executable(a_s.Req("executable"))?.Binary is { Length: > 0 } bin ? Path.GetDirectoryName(bin) : null;
		var words = exeDir != null && TranslationFolder != null ? Path.Combine(exeDir, TranslationFolder) : null;
		var names = StartButtonNames(words, StartNames).ToArray();
		var entry = a_ctx.Mo2.Executable(a_s.Req("executable"));
		var alone = WorksAlone(entry?.Binary);
		// (the output mod stays off meanwhile: the tool looks for every mesh in the mods that are on, and would find those it has just made)
		using (new Toggle(a_ctx, [.. a_s.List("enable_during"), .. StepKit.ToolMods(a_ctx, a_s)], a_s.List("disable_during"), name, a_ctx.Cancel)) {
			try {
				if (alone != null) {
					RunAlone(a_ctx, a_s, image, $"{a_s.Str("args") ?? entry?.Arguments} {alone}".Trim(), words, outDir, t0);
				} else {
					RunInItsWindow(a_ctx, a_s, image, names, outDir, t0);
				}
				a_ctx.Log.Detail($"{name} finished its run");
			} finally {
				StepKit.CloseTool(a_ctx, image);
			}
		}
		var n = Files.CountFiles(outDir);
		a_ctx.Log.Detail($"{mod} holds {n} file(s)");
		if (n < a_s.Int("min_files", 3)) {
			throw new StepFailedException($"{mod} came out empty");
		}
		a_ctx.SetAfter(mod);
	}

	// Started with the argument that has it do its whole run by itself: how it went is its exit code, its words are in its own log
	// (a run that found PBR textures and no tick for them says so there alone: its window asks)
	void RunAlone(RunContext a_ctx, StepSettings a_s, string a_image, string a_args, string? a_words, string a_outDir, DateTime a_since)
	{
		var name = StepCatalog.Name(Key);
		using var proc = a_ctx.Control.RunToItsEnd(a_s.Req("executable"), a_image, a_args, a_ctx.Cancel);
		a_ctx.Activity(Key, Reasons.Of(Doings.Patches, name));
		var code = Waits.Exit(a_ctx, Key, proc, a_s.Deadline(60));
		var said = "";
		try {
			if (OwnLog is { } log && File.Exists(log) && File.GetLastWriteTimeUtc(log) >= a_since) {
				said = Files.ReadSharedText(log);
				Files.WriteAtomic(Path.Combine(a_ctx.Journal.Folder, name + BugReport.ToolOutput), said);
			}
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			// (how it went is its exit code's to say)
		}
		// (its first line is the time and that code)
		var lines = said.Split('\n').Skip(1).Select(l => l.Trim()).Where(l => l != "").ToList();
		var why = lines.Count == 0 ? "it left no word why" : Short(string.Join(" | ", lines.Take(4)));
		if (code is not 0) {
			throw new StepFailedException((code == 2 ? $"{name} did not start its run" : $"{name} stopped on an error") + $" (it ended with exit code {Procs.CodeWords(code ?? -1)}): {why}");
		}
		if (OutputPlugin is { } plugin && !(File.Exists(Path.Combine(a_outDir, plugin)) && File.GetLastWriteTimeUtc(Path.Combine(a_outDir, plugin)) > a_since)) {
			throw new StepFailedException($"{name} ended as done and did not write {plugin}: {why}");
		}
		if (lines.FirstOrDefault(InEveryLanguage(a_words, "launcher", "generatePbrSlots", "unattended").Contains) is { } missed) {
			a_ctx.Log.Warn($"{name}: {missed}");
		}
	}

	// ... and without: its button pressed, and the run over when it can be pressed again
	void RunInItsWindow(RunContext a_ctx, StepSettings a_s, string a_image, string[] a_names, string a_outDir, DateTime a_since)
	{
		var name = StepCatalog.Name(Key);
		using var proc = a_ctx.Control.RunExecutable(a_s.Req("executable"), a_image, a_s.Str("args"), a_ctx.Cancel);
		// (its window is known by its title: one renamed in a newer version is this program's to follow)
		var w = Uia.WaitWindow(StepKit.PidsOf(a_image), t => Regex.IsMatch(t, TitleRx), TimeSpan.FromMinutes(3), a_ctx.Cancel) ??
			throw new StepFailedException($"{name}'s window did not appear within 3 minutes." + OursToFix(name));
		// its button, once its window has finished laying itself out (usable, on screen)
		System.Windows.Automation.AutomationElement? go = null;
		for (var wait = new StepKit.Patience(StepKit.Says(w), TimeSpan.FromMinutes(1)); go == null; a_ctx.Pause(TimeSpan.FromSeconds(1))) {
			a_ctx.Cancel.ThrowIfCancellationRequested();
			Uia.Up(w);
			go = Uia.Button(w, a_names) is { } b && Uia.Usable(b) ? b : null;
			if (go == null && (Exited(proc) || wait.Over())) {
				throw new StepFailedException($"{name} shows no usable {StartNames[0]} button. Its window shows: {WindowSays(w)}." + OursToFix(name));
			}
		}
		Uia.Press(go);
		// it started = its button goes grey while it works. Landscape Fixer refuses a run it cannot do (no game, no profile)
		// only on its status line - never a box - so that line is what the step names
		// (enabled is what tells it, not on screen: in a window the player has minimized a finished run never looked done)
		for (var wait = new StepKit.Patience(StepKit.Says(w), TimeSpan.FromSeconds(30)); Uia.CanBePressed(go) != false; a_ctx.Pause(TimeSpan.FromMilliseconds(500))) {
			a_ctx.Cancel.ThrowIfCancellationRequested();
			UnknownBox(name, a_image);
			// a run so short its button went grey and back between two looks has still written its output
			if (Files.NewestWrite(a_outDir) > a_since) {
				break;
			}
			if (Exited(proc)) {
				throw new StepFailedException($"{name} closed when {Uia.Name(go)} was pressed");
			}
			if (wait.Over()) {
				throw new StepFailedException($"{name} did not start working when {Uia.Name(go)} was pressed. Its window shows: {WindowSays(w)}." + OursToFix(name));
			}
		}
		a_ctx.Activity(Key, Reasons.Of(Doings.Patches, name));
		// done = its button usable again (its run ended) or it closed; a box during a run is none it shows on its own way, so
		// it is named and left for the player (an unknown box is never read as something known)
		Waits.Tool(a_ctx, Key, proc, a_s.Deadline(60), () => {
			UnknownBox(name, a_image);
			return Exited(proc) || Uia.Enabled(go) ? Waits.Poll.Done : Waits.Poll.Wait;
		});
		// a run that ended without writing anything stopped on an error, which its own log box holds
		if (Files.NewestWrite(a_outDir) <= a_since) {
			throw new StepFailedException($"{name} ended without writing anything into {Path.GetFileName(a_outDir)}. " +
				(Exited(proc) ? "It closed." : "Its window shows: " + WindowSays(w)));
		}
		// its plugin is the last thing it writes: meshes without a fresh plugin are a run that stopped part way (they never
		// replace the last good output)
		if (OutputPlugin is { } plugin && !(File.Exists(Path.Combine(a_outDir, plugin)) && File.GetLastWriteTimeUtc(Path.Combine(a_outDir, plugin)) > a_since)) {
			throw new StepFailedException($"{name} stopped before it wrote {plugin} - its run did not finish. " +
				(Exited(proc) ? "It closed." : "Its window shows: " + WindowSays(w)));
		}
	}

	static void UnknownBox(string a_name, string a_image)
	{
		if (Uia.Boxes(StepKit.PidsOf(a_image)()).FirstOrDefault() is { } box) {
			// its whole text goes into the log (the failure line keeps it too); the tool is then closed so the profile can be put back
			throw new StepFailedException($"{a_name} showed a box this step does not know, so the step stopped without answering it (the tool is closed " +
				$"so the profile can be put back; run {a_name} by hand to see the box again). It said: {box.Text.Trim()}");
		}
	}
}

// Landscape Fixer (Cl3mus, GPL-3.0) replaced their SnowFixer and AutoBlend: one run, one output, one plugin
public sealed class LandscapeFixerStep : LauncherStep
{
	public override string Key => "landscapefixer";
	protected override string TitleRx => "^Landscape Fixer";
	protected override string[] StartNames => ["Generate", "Start"];
	protected override string? TranslationFolder => "LandscapeFixer_translations";
	protected override string? OutputPlugin => "LandscapeFixer.esp";

	// 2.0.4 and newer (its changelog and source). Their window will not do: 2.0.6 asks a question first where PBR textures lie
	// loose, 2.0.7 stands a window of its own over a finished run
	protected override string? WorksAlone(string? a_exe)
	{
		try {
			return a_exe is { Length: > 0 } && KnowsAutostart(System.Diagnostics.FileVersionInfo.GetVersionInfo(a_exe).FileVersion) ? "--autostart" : null;
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			return null;
		}
	}

	public static bool KnowsAutostart(string? a_version) => Version.TryParse(a_version, out var v) && v >= new Version(2, 0, 4);

	static string Settings => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "LandscapeFixer");

	protected override string? OwnLog => Path.Combine(Settings, "autostart.log");

	// it keeps one settings file per Mod Organizer instance, named after the folder holding that instance's ModOrganizer.ini, and
	// one shared file where no Mod Organizer started it (its SettingsStore)
	protected override string SettingsFile(RunContext a_ctx) => SettingsFileOf(a_ctx.Mo2);
	// (it begins an instance's file from the one it kept for all of them before: its lists and options carry over)
	protected override string? FirstSettings => Path.Combine(Settings, "settings.json");

	// (its window saves there too: what Set up the tools keeps of it)
	public static string SettingsFileOf(Mo2Instance a_mo2) => SettingsFileIn(a_mo2.Vortex != null ? null : a_mo2.IniPath);

	public static string SettingsFileIn(string? a_ini) => a_ini == null ? Path.Combine(Settings, "settings.json") : Path.Combine(Settings, "instances", InstanceFile(a_ini));

	public static string InstanceFile(string a_ini) =>
		string.Concat(Path.GetFileName(Path.GetDirectoryName(Path.GetFullPath(a_ini)))!.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c)) + ".json";
}

// PGPatcher --autostart. A setup may keep several settings sets (ENB / PBR / Vanilla) beside its file and pick one; the live
// settings file goes back as it was after the run. Done = its own log, its last box or a new PGPatcher.esp says so, with new files in its output.
public sealed class PgPatcherStep : IStep
{
	public string Key => "pgpatcher";

	// It ended with 0 and began no log. Its log begins once its settings have passed its own check; one they do not pass ends it
	// there, with the reason on a console nobody sees (its source: mainRunner)
	public const string Invalid = "PGPatcher found its settings or the game not valid and closed at once (it wrote no log)";

	static string? SettingsSet(Setup a_setup, StepSettings a_s) =>
		a_s.Str("settings") is { Length: > 0 } set ? Path.Combine(Path.GetDirectoryName(a_setup.File) ?? "", "pgpatcher settings", set + ".json") : null;

	// PGLite, the in-game patcher, does PGPatcher's work while the game runs. DynDOLOD is built ahead, so for PBR it still needs
	// PGPatcher's DynDOLOD files, and a full PGPatcher output beside PGLite makes PGLite switch itself off (PGPatcher's wiki, its
	// PGLite page). So with PGLite ticked the run's PGPatcher makes only those files - its "Only Generate DynDOLOD Files" mode,
	// which PGPatcher keeps to its TruePBR patcher (its main.cpp) - and without PGLite a full output
	public static bool PgLiteRoute(bool a_pgLiteTicked, JsonObject a_params) =>
		a_pgLiteTicked && a_params["shaderpatcher"]?["truepbr"] is JsonValue v && v.TryGetValue<bool>(out var pbr) && pbr;

	// PGLite Mode's name in PGPatcher's window from 2.4 on (its settings file still calls it pglitemode)
	const string PgLiteModeNow = "Only Generate DynDOLOD Files";

	// The settings file a PGPatcher that starts by itself needs and does not have, or null. With none it finds its own defaults
	// not valid (no game, no output), says so to a console nobody sees, and closes with no log and no box (its source: mainRunner,
	// 1.0 to 2.6). Before 0.9.14 it kept them in user.json. With other arguments it may open its window, which makes them
	public static string? NeverSetUp(Mo2Instance a_mo2, Profile a_profile, StepSettings a_s)
	{
		if (a_s.Str("args") is { } args && !args.Contains("--autostart", StringComparison.OrdinalIgnoreCase)) {
			return null;
		}
		var live = LiveSettings(a_mo2, a_profile, a_s);
		if (live == "" || File.Exists(live)) {
			return null;
		}
		return BesideProgram(a_mo2, a_s) is { Length: > 0 } file && File.Exists(StepKit.Shown(a_mo2, a_profile, Path.Combine(Path.GetDirectoryName(file)!, "user.json"))) ? null : live;
	}

	// PGPatcher's settings ask for its PGLite mode with no PGLite ticked: that output alone would leave the game unpatched
	public const string PgLiteModeOverruled = $"PGPatcher's settings have its PGLite mode (\"{PgLiteModeNow}\" since PGPatcher 2.4) on, and PGLite is not ticked in this profile: this run makes PGPatcher's full output. " +
		"Tick PGLite to use its mode, or switch on \"Stop when PGLite's tick and PGLite Mode disagree\" (Settings > Steps > PGPatcher) to be stopped instead";

	// PGPatcher reads <its exe folder>\cfg\settings.json as Mod Organizer shows it. It comes with no such file: the first one it
	// saves goes to the overwrite, and a player who makes a mod of that has it there. Looked for in its own mod alone, it is not
	// found, and PGPatcher would build into whatever folder the player has set in it. (A file the setup names is asked for the same
	// way: once PGPatcher's window has saved another copy, the named one in its mod is not the one it reads)
	public static string LiveSettings(Mo2Instance a_mo2, Profile a_profile, StepSettings a_s) =>
		(a_s.Str("live_settings") ?? BesideProgram(a_mo2, a_s)) is { Length: > 0 } file ? StepKit.Shown(a_mo2, a_profile, file) : "";

	// PGPatcher's own log says when a run of it is over ("PGPatcher took 412 seconds to complete"), in English whatever language
	// its window is in: its box says it in the player's (it comes in five), and "has completed generating output" is only one
	public static bool LogSaysDone(string a_log, DateTime a_sinceUtc) => Regex.Matches(a_log, @"^\[(\d{4}-\d\d-\d\d \d\d:\d\d:\d\d)[^\]]*\].*PGPatcher took \d+ seconds to complete", RegexOptions.Multiline)
		.Any(m => DateTime.TryParseExact(m.Groups[1].Value, "yyyy-MM-dd HH:mm:ss", InvariantCulture, System.Globalization.DateTimeStyles.AssumeLocal | System.Globalization.DateTimeStyles.AdjustToUniversal, out var at) &&
			at >= a_sinceUtc.AddSeconds(-1));

	// Its settings' output section for a run: into the output mod, as files. With "zip" on, PGPatcher packs all it made into one
	// PGPatcher_Output.zip and deletes the files (its main.cpp): the mod would then hold a zip the game never opens, in the place
	// of the output it had. True: it was on
	public static bool PointAt(JsonObject a_output, string a_modDir)
	{
		a_output["dir"] = a_modDir;
		var zipped = a_output["zip"] is JsonValue z && z.TryGetValue<bool>(out var on) && on;
		if (zipped) {
			a_output["zip"] = false;
		}
		return zipped;
	}

	// whether a window of its own is the one that shows how far it is, in any language: "5 / 6 [ 83% ]", and a button to stop it
	public static bool AtWork(string a_box) => a_box.Contains("Stop Generation", StringComparison.Ordinal) || Regex.IsMatch(a_box, @"\d+ / \d+ \[ *\d+ ?% *\]");

	// the counts on its last box, "(1)" and "(0)": warnings, then errors, in every language it has (Chinese has wide brackets)
	public static (string Warnings, string Errors) Counts(string a_box) =>
		Regex.Match(a_box, @"Show Warnings \((\d+)\).*?Show Errors \((\d+)\)", RegexOptions.Singleline) is { Success: true } m ? (m.Groups[1].Value, m.Groups[2].Value) :
		Regex.Matches(a_box, @"[(\uFF08](\d+)[)\uFF09]") is { Count: >= 2 } n ? (n[^2].Groups[1].Value, n[^1].Groups[1].Value) : ("?", "?");

	static string BesideProgram(Mo2Instance a_mo2, StepSettings a_s) =>
		(a_s.Str("pgpatcher_mod") is { } mod ? Path.Combine(a_mo2.ModDir(mod), "PGPatcher", "cfg", "settings.json") : null) ??
		(a_mo2.Executable(a_s.Str("executable") ?? "")?.Binary is { Length: > 0 } bin ? Path.Combine(Path.GetDirectoryName(bin)!, "cfg", "settings.json") : "");

	// where the step's own settings say PGPatcher's settings file is, and its twin in the overwrite folder, where a PGPatcher
	// opened through Mod Organizer saves it: the files learned for the step ("Set up the tools")
	public static List<string> SettingsPlaces(Mo2Instance a_mo2, StepSettings a_s)
	{
		var own = a_s.Str("live_settings") ?? BesideProgram(a_mo2, a_s);
		return own == "" ? [] : InOverwrite(a_mo2, own) is { Length: > 0 } over && File.Exists(over) ? [own, over] : [own];
	}

	// a file inside a mod's folder, at the same place in Mod Organizer's overwrite folder: where a tool opened through Mod Organizer
	// saves a file its own folder did not have ("" for a file outside the mods)
	static string InOverwrite(Mo2Instance a_mo2, string a_file)
	{
		var mods = Path.GetFullPath(a_mo2.ModsDir).TrimEnd('\\') + "\\";
		var full = Path.GetFullPath(a_file);
		if (!full.StartsWith(mods, StringComparison.OrdinalIgnoreCase)) {
			return "";
		}
		var inMod = full[mods.Length..];
		var cut = inMod.IndexOf('\\');
		return cut < 0 ? "" : a_mo2.Kept(inMod[(cut + 1)..]);
	}

	// settings kept with the setup (Set up the tools) for that very file: the run puts them in place before PGPatcher starts
	static bool LearnedHere(Setup a_setup, params string[] a_files)
	{
		try {
			return ToolSettings.Load(a_setup, "pgpatcher") is { } learned &&
			       learned.Files.Any(f => a_files.Any(p => p != "" && Files.SamePath(f.Live, p)));
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			// (kept settings that cannot be read now are no settings the run could put in place)
			return false;
		}
	}

	public IEnumerable<Issue> Check(CheckContext a_c, StepSettings a_s)
	{
		foreach (var i in StepKit.CheckExecutable(a_c, Key, a_s.Str("executable"), a_s.Str("args"))) yield return i;
		if (a_s.OutputMod == null) yield return new Issue(Key, true, "no output mod is set");
		var set = SettingsSet(a_c.Setup, a_s);
		if (set != null && !File.Exists(set)) {
			yield return new Issue(Key, true, "the PGPatcher settings set is missing: " + set);
		} else if (set == null && a_c.Mo2.Executable(a_s.Str("executable") ?? "")?.Binary is { Length: > 0 } && NeverSetUp(a_c.Mo2, a_c.Profile, a_s) is { } file &&
		           !LearnedHere(a_c.Setup, file, InOverwrite(a_c.Mo2, file))) {
			yield return new Issue(Key, true, $"PGPatcher was never set up: it has no settings yet ({file} is not there), and closes at once when it is started without its window");
		} else if (set != null && a_s.Bool("pglite_check", false)) {
			var conf = JsonNode.Parse(Files.ReadSharedText(set), documentOptions: JsonRead.Plain) as JsonObject;
			var mode = conf?["params"]?["processing"]?["pglitemode"]?.GetValue<bool>() == true;
			var ticked = Runner.PgLiteTicked(a_c.Profile);
			if (mode != ticked) {
				yield return new Issue(Key, true, $"PGLite is {(ticked ? "ticked" : "not ticked")} in this profile but the PGPatcher settings have PGLite Mode {(mode ? "on" : "off")} (\"{PgLiteModeNow}\" since PGPatcher 2.4)");
			}
		}
	}

	public void Run(RunContext a_ctx, StepSettings a_s)
	{
		var mod = a_s.OutputMod!;
		var image = StepKit.Image(a_ctx.Mo2, a_s, "PGPatcher", "PGPatcher.exe");
		var t0 = DateTime.UtcNow;
		var live = LiveSettings(a_ctx.Mo2, a_ctx.Profile, a_s);
		var set = SettingsSet(a_ctx.Setup, a_s);
		// its output pointed at the output mod for the run: a stored settings set (ENB / PBR ...) or PGPatcher's own file
		var source = set ?? (File.Exists(live) ? live : null);
		// the old output to the backup first (PGPatcher stopped half way would leave a half output and nothing to put back)
		StepKit.ParkMod(a_ctx, Key, mod);
		try {
			if (source != null) {
				StepKit.KeepFile(a_ctx, live);
				// (a file that is no JSON at all left the step as an error of the reader's, with no word on what to do)
				JsonObject? conf;
				try {
					conf = JsonNode.Parse(Files.ReadSharedText(source), documentOptions: JsonRead.Plain) as JsonObject;
				} catch (System.Text.Json.JsonException e) {
					throw new StepFailedException($"PGPatcher's settings do not read ({Path.GetFileName(source)}: {e.Message})");
				}
				if (conf == null) {
					throw new StepFailedException($"PGPatcher's settings do not read ({Path.GetFileName(source)} holds no settings)");
				}
				if (conf["params"]?["output"] is not JsonObject output) {
					throw new StepFailedException("PGPatcher's settings have no output section - run PGPatcher once by hand to make them");
				}
				if (PointAt(output, a_ctx.Mo2.ModDir(mod))) {
					a_ctx.Log.Detail("PGPatcher's settings pack its output into a zip: switched off for this run, so the files themselves go into the mod");
				}
				if (conf["params"]?["game"] is JsonObject game) {
					game["dir"] = a_ctx.Mo2.GameDir;
				}
				if (conf["params"]?["modmanager"] is JsonObject manager && manager.ContainsKey("mo2instancedir")) {
					if (a_ctx.Mo2.Vortex != null) {
						// (its number for Vortex, whose own record of the deploy it reads)
						manager["type"] = 1;
					} else {
						manager["mo2instancedir"] = Path.GetDirectoryName(a_ctx.Mo2.IniPath)!;
					}
				}
				// the PGLite route: its mode follows PGLite's tick (a player who asked to be stopped on a mismatch is, in Check)
				if (!a_s.Bool("pglite_check", false) && conf["params"] is JsonObject pars) {
					var ticked = Runner.PgLiteTicked(a_ctx.Profile);
					var lite = PgLiteRoute(ticked, pars);
					var processing = pars["processing"] as JsonObject ?? (JsonObject)(pars["processing"] = new JsonObject());
					var wasLite = processing["pglitemode"] is JsonValue was && was.TryGetValue<bool>(out var on) && on;
					processing["pglitemode"] = lite;
					if (lite) {
						a_ctx.Log.Detail("PGLite is ticked: PGPatcher makes only the files DynDOLOD needs, and PGLite does the rest in the game");
					} else if (ticked) {
						a_ctx.Log.Warn("PGLite is ticked, and PGPatcher's settings have no PBR: its full output switches PGLite off in the game - untick PGLite or this step");
					} else if (wasLite) {
						// the player's own setting changed for this run: said where they read, never done silently
						var text = PgLiteModeOverruled;
						a_ctx.Log.Warn(text);
						a_ctx.Note(text);
					}
				}
				Files.WriteAtomic(live, conf.ToJsonString(JsonWrite.Indented));
				a_ctx.Log.Detail($"PGPatcher settings: {a_s.Str("settings") ?? "the ones saved in PGPatcher"} (output {mod})");
			}
			using (new Toggle(a_ctx, [.. a_s.List("enable_during"), .. StepKit.ToolMods(a_ctx, a_s)], [mod, .. a_s.List("disable_during")], "PGPatcher", a_ctx.Cancel)) {
				try {
					// PGPatcher.esp is written last, and only when the patches need new texture sets: a run that changed meshes alone,
					// or records that go into PG_1.esp, has none (its source: PGMutagen's Finalize). So what says that it is over is
					// that plugin, its own log or its last box - and that it worked, any new file in its output
					var esp = Path.Combine(a_ctx.Mo2.ModDir(mod), "PGPatcher.esp");
					// its output's newest write, walked at most every 10 s: a PBR setup's output is tens of thousands of files, and
					// the done-look below comes every 2 s for the minute it waits on that output to stay quiet
					var outputWrote = DateTime.MinValue;
					var walked = AwakeClock.Begin();
					var walkedOnce = false;
					// a_fresh: walked now whatever the time since the last walk (a write in those seconds must never pass as quiet)
					DateTime OutputWrote(bool a_fresh = false)
					{
						if (a_fresh || !walkedOnce || walked.Elapsed >= TimeSpan.FromSeconds(10)) {
							outputWrote = Files.NewestWrite(a_ctx.Mo2.ModDir(mod));
							walked.Restart();
							walkedOnce = true;
						}
						return outputWrote;
					}
					bool Plugin() => File.Exists(esp) && File.GetLastWriteTimeUtc(esp) > t0;
					var log = BesideProgram(a_ctx.Mo2, a_s) is { Length: > 0 } beside ? Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(beside))!, "log", "PGPatcher.log") : "";
					var over = false;
					bool Over()
					{
						if (over || log == "") {
							return over;
						}
						try {
							var shown = StepKit.Shown(a_ctx.Mo2, a_ctx.Profile, log);
							return over = File.Exists(shown) && File.GetLastWriteTimeUtc(shown) > t0 && LogSaysDone(Files.ReadSharedText(shown), t0);
						} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
							return false;
						}
					}
					bool Made(bool a_fresh = false) => OutputWrote(a_fresh) > t0;
					// what it left when it closed with nothing made (a_how: how it ended, "" for no fault)
					StepFailedException Closed(string a_how)
					{
						var last = StepKit.LastLine(log == "" ? "" : StepKit.Shown(a_ctx.Mo2, a_ctx.Profile, log), t0);
						return new(Over() ? "PGPatcher finished and found nothing to patch - it wrote no file" : log != "" && a_how == "" && last == "" ? Invalid : "PGPatcher closed before it finished" + a_how + last);
					}
					// (one that does not take its settings is over within a moment, on a busy PC before it was seen: why is told all the same, never
					// "started and ended at once")
					System.Diagnostics.Process Begun()
					{
						try {
							return a_ctx.Control.RunToItsEnd(a_s.Req("executable"), image, a_s.Str("args") ?? "--autostart", a_ctx.Cancel);
						} catch (StepFailedException e) when (e.AtOnce == 0 && log != "") {
							throw Closed("");
						}
					}
					using var proc = Begun();
					var counted = false;
					var open = new OpenQuestions();
					a_ctx.Activity(Key, Reasons.Of(Doings.Patches, "PGPatcher"));
					Waits.Tool(a_ctx, Key, proc, a_s.Deadline(60), () => {
						foreach (var box in Uia.Boxes(StepKit.PidsOf(image)())) {
							if (AtWork(box.Text)) {
								continue;
							}
							if (Regex.IsMatch(box.Text, "must be disabled prior to running")) {
								throw new StepFailedException("PGPatcher refused to run: " + box.Text);
							}
							var last = Regex.IsMatch(box.Text, "has completed generating output");
							if (last || (Over() && box.Text.Contains("PGPatcher", StringComparison.Ordinal) && Counts(box.Text).Errors != "?")) {
								(over, last) = (true, true);
								if (!counted) {
									counted = true;
									var (warnings, errors) = Counts(box.Text);
									a_ctx.Note($"PGPatcher: {warnings} warning(s), {errors} error(s)");
								}
							} else if (Regex.IsMatch(box.Text.Split("collapsiblePane")[0], "error|failed|exception", RegexOptions.IgnoreCase)) {
								throw new StepFailedException("PGPatcher: " + box.Text);
							}
							// a notice gets OK; a question it does not know (Yes / No) stops the step with its text
							if (Uia.Button(box.Element, "No") != null && !last) {
								if (!open.Stands(box.Text)) {
									continue;
								}
								throw new StepFailedException("PGPatcher asks a question this step does not answer: " + box.Text.Split("collapsiblePane")[0].Trim());
							}
							if (Uia.Button(box.Element, "OK", "Close") is { } ok) {
								Uia.Press(ok);
							} else if (last) {
								// (its OK is "Tamam" in Turkish, and has no number of its own: closed as its X closes it. Left
								// open, every run of a PGPatcher that is not in English would sit out a minute more)
								Native.PostMessage(Uia.WindowOf(box.Element), Native.WM_CLOSE, 0, 0);
							}
						}
						// (closed: nothing more is written, so its output is judged as it stands - never after minutes of waiting for more)
						if (proc.HasExited && StepKit.StartedRunning(a_ctx.Control, image).Count == 0) {
							if (Plugin() || (Over() && Made(true))) {
								return Waits.Poll.Done;
							}
							throw Closed(StepKit.EndedWith(proc));
						}
						// quiet by the last walk: walked once more before it counts as done, so only a full quiet minute ends the step
						var quiet = TimeSpan.FromSeconds(60);
						return (Plugin() || (Over() && Made())) && DateTime.UtcNow - OutputWrote() > quiet && DateTime.UtcNow - OutputWrote(true) > quiet ? Waits.Poll.Done : Waits.Poll.Wait;
					}, a_onIdle: () => Plugin() || (Over() && Made()));
					a_ctx.Log.Detail($"PGPatcher finished ({(Plugin() ? "a new PGPatcher.esp" : "its output is made; it needed no PGPatcher.esp")}, and it closed or its output was quiet for a minute)");
				} finally {
					StepKit.CloseTool(a_ctx, image);
				}
			}
		} finally {
			if (source != null) {
				StepKit.PutFilesBack(a_ctx, live);
			}
		}
		if (Files.NewestWrite(a_ctx.Mo2.ModDir(mod)) < t0) {
			throw new StepFailedException($"PGPatcher did not write its output into {mod}");
		}
		a_ctx.SetAfter(mod);
	}
}

// Synthesis: it will not build its patchers inside MO2 (its own setting), so it is opened OUTSIDE MO2 first to build, then
// run inside MO2. Done = its own log says the run is over and every group it started has written its plugin (in overwrite or in
// the output mod): a pipeline's groups run one after another, and each one's plugin is written as that group ends
public sealed class SynthesisStep : IStep
{
	public string Key => "synthesis";

	public IEnumerable<Issue> Check(CheckContext a_c, StepSettings a_s)
	{
		foreach (var i in StepKit.CheckExecutable(a_c, Key, a_s.Str("executable"))) yield return i;
		if (a_s.OutputMod == null) yield return new Issue(Key, true, "no output mod is set");
		if (a_s.Str("exe_path") is { } own && !File.Exists(own)) yield return new Issue(Key, true, "Synthesis's program is not found: " + own);
		if (AsksFirst(a_c.Mo2, a_c.Profile, a_s)) yield return new Issue(Key, true, Asks);
	}

	const string Asks = "Synthesis asks once, at its first start inside Mod Organizer, whether to use its MO2 mode, and has no answer yet";

	// From 0.36 its first start inside Mod Organizer shows a page of its own ("Detected Mod Organizer 2") in place of its Run
	// button, until the player has answered it. Its settings say whether they have; an older version's say nothing of it. They are
	// beside its program, whatever "Start in" its entry has: it goes to its own folder as it starts (its App.xaml.cs, since 0.22)
	public static bool AsksFirst(Mo2Instance a_mo2, Profile a_profile, StepSettings a_s)
	{
		if (a_mo2.Executable(a_s.Str("executable") ?? "") is not { Binary.Length: > 0 } e) {
			return false;
		}
		var file = StepKit.Shown(a_mo2, a_profile, Path.Combine(Path.GetDirectoryName(e.Binary)!, "GuiSettings.json"));
		try {
			return File.Exists(file) && JsonNode.Parse(Files.ReadSharedText(file), documentOptions: JsonRead.Plain) is JsonObject gui && Setup.Bool(gui, "HasSeenMo2Prompt") == false;
		} catch (Exception x) when (x is IOException or UnauthorizedAccessException or System.Text.Json.JsonException) {
			return false;
		}
	}

	public void Run(RunContext a_ctx, StepSettings a_s)
	{
		var mod = a_s.OutputMod!;
		var image = StepKit.Image(a_ctx.Mo2, a_s, "Synthesis", "Synthesis.exe");
		var exePath = a_s.Str("exe_path") ?? a_ctx.Mo2.Executable(a_s.Req("executable"))?.Binary ?? throw new StepFailedException("Synthesis's program is not found");
		var t0 = DateTime.UtcNow;
		var (ow, modDir) = (a_ctx.Mo2.OverwriteDir, a_ctx.Mo2.ModDir(mod));
		// a Synthesis Mod Organizer sends straight into the mod rewrites its plugins where they stand, and one of the player's in
		// overwrite is written over: each is kept first - those that are there, and those its groups will make
		var kept = Plugins.InMod(modDir).Concat(GroupPlugins(exePath)).Append("Synthesis.esp").Distinct(StringComparer.OrdinalIgnoreCase).Select(p => Path.Combine(modDir, p))
			.Concat(Plugins.InMod(ow).Select(p => Path.Combine(ow, p))).ToList();
		foreach (var file in kept) {
			StepKit.KeepFile(a_ctx, file);
		}
		var asSet = Build(a_ctx, a_s, image, exePath);
		var before = Runner.OverwriteFiles(a_ctx);
		var tRun = DateTime.UtcNow;
		using (new Toggle(a_ctx, [.. a_s.List("enable_during"), .. StepKit.ToolMods(a_ctx, a_s)], a_s.List("disable_during"), "Synthesis", a_ctx.Cancel)) {
			try {
				// (its logs folder is made where it is started in: Mod Organizer's entry may name another folder than the program's)
				var logs = new[] { Path.GetDirectoryName(exePath), a_ctx.Mo2.Executable(a_s.Req("executable"))?.WorkingDirectory }.Where(d => !string.IsNullOrWhiteSpace(d)).Select(d => Path.Combine(d!, "logs")).ToList();
				string? runLog = null;
				UseMo2Game(a_ctx, exePath, asSet);
				using var proc = a_ctx.Control.RunExecutable(a_s.Req("executable"), image, null, a_ctx.Cancel);
				// the first look waits for its window to come. A later one waits as long as that window's program is there: it can
				// be too busy with itself to answer
				var found = false;
				System.Windows.Automation.AutomationElement Win()
				{
					if (!found) {
						var first = Window(a_ctx, image, TimeSpan.FromMinutes(10));
						found = true;
						return first;
					}
					return Uia.WaitWindow(StepKit.PidsOf(image), IsWindow, TimeSpan.FromMinutes(Math.Max(5, a_ctx.Setup.IdleMinutes)), a_ctx.Cancel, () => Exited(proc)) ??
						throw new StepFailedException(Exited(proc) ? "Synthesis's window closed before its patchers ran" : "Synthesis's window stopped answering");
				}
				Press(a_ctx, Win, proc);
				a_ctx.Activity(Key, Doings.SynthesisRuns);
				// judged by its window (its timers and patcher states change while it works), never by its CPU alone; how the run
				// ended is read off Synthesis's own log
				DateTime? exitedAt = null;
				var grown = new GrowingText { KeepAll = false };
				var said = new LogDigest();
				Waits.Tool(a_ctx, Key, proc, a_s.Deadline(90), () => {
					// (the log before the plugins: what stands on the disk is then never older than what the log says was written)
					runLog ??= RunLog(logs, tRun);
					var log = runLog != null ? Read(runLog, grown, said) : null;
					if (Exited(proc)) {
						exitedAt ??= DateTime.UtcNow;
					}
					var (done, why) = Judge(log, [.. a_ctx.Mo2.ToolWrites("").SelectMany(d => Written(d, t0)), .. Written(modDir, t0)], DateTime.UtcNow, DateTime.UtcNow - exitedAt);
					if (why != null) {
						var where = runLog != null ? $" (its log: {runLog})" : "";
						throw new StepFailedException(why + where);
					}
					if (done && log?.Failure is { } error) {
						a_ctx.Log.Warn($"Synthesis wrote every plugin of its run, and its log names an error all the same: {error} (its log: {runLog})");
					}
					return done ? Waits.Poll.Done : Waits.Poll.Wait;
				}, a_progress: () => Uia.WaitWindow(StepKit.PidsOf(image), t => t.Contains("Synthesis", StringComparison.Ordinal), TimeSpan.FromSeconds(2), a_ctx.Cancel) is { } open ? Uia.TextOf(open, int.MaxValue) : "");
			} finally {
				StepKit.CloseTool(a_ctx, image);
			}
		}
		Collect(a_ctx, mod, before, t0, tRun);
		StepKit.Settled(a_ctx, mod, kept);
		a_ctx.SetAfter(mod);
	}

	// Everything the run made in overwrite goes into the output mod, each file at its own place: the plugin of every group, the
	// further plugins of one split over the master limit, its string files, and what a patcher writes beside its records. Left
	// in overwrite, a file won over the output of every later run
	public static void Collect(RunContext a_ctx, string a_mod, IReadOnlyDictionary<string, DateTime> a_before, DateTime a_stepBegan, DateTime a_runBegan)
	{
		var (ow, modDir) = (a_ctx.Mo2.OverwriteDir, a_ctx.Mo2.ModDir(a_mod));
		// (overwrite\Root is Root Builder's, whatever ran)
		var made = Runner.NewInOverwrite(a_before, Runner.OverwriteFiles(a_ctx), a_runBegan).Made.Where(f => !Files.IsUnder(f, Path.Combine(ow, "Root"))).ToList();
		var inMod = Written(modDir, a_stepBegan);
		if (inMod.Count == 0 && !made.Any(f => Plugins.IsPlugin(f))) {
			throw new StepFailedException("Synthesis wrote no new plugin");
		}
		// (plugins written straight into the mod: the mod is this run's already, and its old plugins were kept one by one)
		if (inMod.Count == 0) {
			StepKit.ParkMod(a_ctx, "synthesis", a_mod);
		}
		foreach (var f in made) {
			var to = Path.Combine(modDir, Path.GetRelativePath(ow, f));
			if (inMod.Count > 0) {
				StepKit.KeepFile(a_ctx, to);
			}
			Directory.CreateDirectory(Path.GetDirectoryName(to)!);
			Files.Move(f, to, true);
		}
		if (inMod.Count > 0) {
			StepKit.Settled(a_ctx, a_mod, [.. made.Select(f => Path.Combine(modDir, Path.GetRelativePath(ow, f)))]);
		}
		if (made.Count > 0) {
			a_ctx.Log.Detail($"{string.Join(", ", made.Take(6).Select(f => Path.GetRelativePath(ow, f)))}{(made.Count > 6 ? $" and {made.Count - 6} more" : "")} moved from overwrite into {a_mod}");
		}
	}

	// the plugins at the top of a folder written since a_since, with their times
	static List<(string Name, DateTime Written)> Written(string a_dir, DateTime a_since) =>
		[.. Plugins.InMod(a_dir).Select(p => (Name: p, Written: File.GetLastWriteTimeUtc(Path.Combine(a_dir, p)))).Where(p => p.Written > a_since)];

	// The plugins the groups of a pipeline make: each is named by its group, as a master file where the profile asks for one
	// (of every profile, on or off: which one runs is Synthesis's to know). None when its settings do not read
	static List<string> GroupPlugins(string a_exe)
	{
		var file = Path.Combine(Path.GetDirectoryName(a_exe)!, "PipelineSettings.json");
		try {
			return File.Exists(file) ? GroupPluginsOf(Files.ReadSharedText(file)) : [];
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			return [];
		}
	}

	public static List<string> GroupPluginsOf(string a_settings)
	{
		try {
			return [.. ((JsonNode.Parse(a_settings, documentOptions: JsonRead.Plain) as JsonObject)?["Profiles"] as JsonArray ?? []).OfType<JsonObject>()
				.SelectMany(p => (p["Groups"] as JsonArray ?? []).OfType<JsonObject>().Select(g => Setup.Str(g, "Name") is { } name && name.Trim() != "" && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0
					? name + (Setup.Bool(p, "ExportAsMasterFiles") == true ? ".esm" : ".esp") : null)).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase)];
		} catch (System.Text.Json.JsonException) {
			return [];
		}
	}

	// The log Synthesis started for this run (it keeps one per start, plus Current.log)
	static string? RunLog(IEnumerable<string> a_dirs, DateTime a_since) => a_dirs.Where(Directory.Exists)
		.SelectMany(d => new DirectoryInfo(d).GetFiles("*.log")).Where(f => !f.Name.Equals("Current.log", StringComparison.OrdinalIgnoreCase) && f.CreationTimeUtc >= a_since)
		.OrderByDescending(f => f.CreationTimeUtc).Select(f => f.FullName).FirstOrDefault();

	// a plugin a group made: named as the group, or as one split off it over the master limit ("Synthesis_2")
	static bool IsOf(string a_plugin, string a_group) => Path.GetFileNameWithoutExtension(a_plugin) is var stem && (stem.Equals(a_group, StringComparison.OrdinalIgnoreCase) ||
		(stem.StartsWith(a_group + "_", StringComparison.OrdinalIgnoreCase) && stem.Length > a_group.Length + 1 && stem[(a_group.Length + 1)..].All(char.IsAsciiDigit)));

	// How the run stands, by what Synthesis's log says (null: no log of it was found) and the plugins written since the step
	// began: done, failed with why, or neither - still going. a_closed: how long its window has been closed (null: it is open).
	// Synthesis writes each group's plugin as that group ends and goes on with the next: a plugin that has gone quiet says
	// nothing of the groups after it - taken for the end, the later groups were cut off and their plugins never made
	public static (bool Done, string? Why) Judge(LogDigest? a_log, IReadOnlyCollection<(string Name, DateTime Written)> a_fresh, DateTime a_nowUtc, TimeSpan? a_closed)
	{
		bool Quiet(int a_seconds) => a_fresh.Count > 0 && a_fresh.All(f => a_nowUtc - f.Written > TimeSpan.FromSeconds(a_seconds));
		if (a_log is { Finished: true }) {
			var missing = a_log.Groups.Where(g => !a_fresh.Any(f => IsOf(f.Name, g))).ToList();
			if (a_fresh.Count > 0 && missing.Count == 0) {
				return (Quiet(3), null);
			}
			var none = missing.Count == 0 ? "no plugin at all" : "no plugin for " + (missing.Count == 1 ? "its group " : "its groups ") + string.Join(", ", missing.Select(m => $"\"{m}\""));
			return (false, a_log.Failure is { } error ? $"Synthesis: {error} - it wrote {none}" : $"Synthesis ended its run and wrote {none}; its log names no error");
		}
		// (no log to read: a plugin that has stopped changing is all there is to go by)
		if (a_log == null && Quiet(20)) {
			return (true, null);
		}
		// a Synthesis that closed is given a moment for its last write, then the step ends - never the 90-minute deadline
		return (false, a_closed > TimeSpan.FromSeconds(30) ? a_fresh.Count == 0 ? "Synthesis closed without writing a plugin" :
			$"Synthesis closed before its run was over (written so far: {string.Join(", ", a_fresh.Select(f => f.Name))})" : null);
	}

	// a finished run whose log holds an error: which patcher failed and why; null while it runs or when nothing failed
	public static string? Failure(string a_log)
	{
		var all = new LogDigest();
		all.Take(a_log);
		return all.Failure;
	}

	// The same, of a log taken as it grows: what the verdict needs is kept from each addition. The wait read and searched the
	// whole log at every look - megabytes of it, every two seconds, in a long run
	public sealed class LogDigest
	{
		// It looks for newer library versions beside its run, over the network, and logs as an error when that does not go (once
		// more after "Purging and trying again"): of no patcher, and of no run
		const string VersionLook = "Error querying for latest nuget versions";

		// _running: a group or a patcher has started. An error from before that is none of the run's
		bool _finished, _running;
		// the patcher that last started, the first error, and the patcher that had started when it came
		string? _patcher, _error, _failed;
		// the groups started, in their order (a new list at each: a copy taken for an unfinished line never adds to this one's)
		List<string> _groups = [];

		public bool Finished => _finished;

		public IReadOnlyList<string> Groups => _groups;

		public void Restart() => (_finished, _running, _patcher, _error, _failed, _groups) = (false, false, null, null, null, []);

		// lines the log gained
		public void Take(string a_added)
		{
			foreach (var line in a_added.Split('\n')) {
				Line(line);
			}
		}

		void Line(string a_line)
		{
			_finished |= a_line.Contains("Finished patcher run", StringComparison.Ordinal);
			// (while it loads its settings, Synthesis logs as an error that it found no game, before it has read which one it was
			// given. Kept, it would stand in for what really goes wrong in the run, and be told of runs that go well)
			if (!_running && (a_line.Contains("= Starting Group Run: ", StringComparison.Ordinal) || a_line.Contains("Starting Patcher ", StringComparison.Ordinal))) {
				(_running, _error, _failed) = (true, null, null);
			}
			if (a_line.Contains("= Starting Group Run: ", StringComparison.Ordinal) && Regex.Match(a_line, @"= Starting Group Run: (?<g>.+?) =+\s*$") is { Success: true } group) {
				_groups = [.. _groups, group.Groups["g"].Value];
			}
			if (_error != null) {
				return;
			}
			if (a_line.Contains("[ERR] [T", StringComparison.Ordinal) && Regex.Match(a_line, @"\[ERR\] \[T\d+\] (?<m>.+)") is { Success: true } m &&
			    m.Groups["m"].Value.Trim() is { Length: > 0 } said && !said.StartsWith("Error while running", StringComparison.Ordinal) && !said.StartsWith(VersionLook, StringComparison.Ordinal)) {
				(_error, _failed) = (said, _patcher);
			} else if (a_line.Contains("Starting Patcher ", StringComparison.Ordinal) && Regex.Matches(a_line, @"Starting Patcher (?<p>.+?) Run").LastOrDefault() is { } start) {
				_patcher = start.Groups["p"].Value;
			}
		}

		public string? Failure => !_finished || _error == null ? null :
			(_failed != null ? $"its patcher \"{_failed}\" failed: " : "a patcher failed: ") + (_error.Length > 300 ? _error[..300] : _error);

		// the same, with the line the log is still writing counted in
		public LogDigest With(string a_unfinished)
		{
			if (a_unfinished.Length == 0) {
				return this;
			}
			var with = (LogDigest)MemberwiseClone();
			with.Line(a_unfinished);
			return with;
		}

		public string? FailureWith(string a_unfinished) => With(a_unfinished).Failure;
	}

	// what the run's log says so far, read by what it gained since the last look
	static LogDigest Read(string a_file, GrowingText a_log, LogDigest a_said)
	{
		a_log.Read(a_file);
		if (a_log.Restarted) {
			a_said.Restart();
		}
		a_said.Take(a_log.Added);
		return a_said.With(a_log.Unfinished);
	}

	public const string GoRx = @"^GoButton|\bRun\b|RunPatchers";

	// The buttons that run the whole pipeline. Every group in its list has a "GoButton" of its own, which runs that group alone
	// (its source: GroupVm.RunPatchersCommand), and they come before the one below the list, which runs them all. Pressed first, a
	// group's button builds that one group, and the step would be done with the plugins of the others never made
	static List<System.Windows.Automation.AutomationElement> GoButtons(System.Windows.Automation.AutomationElement a_w)
	{
		var all = Uia.All(a_w, System.Windows.Automation.ControlType.Button).Where(b => Regex.IsMatch(Uia.AutomationId(b) + " " + Uia.Name(b), GoRx, RegexOptions.IgnoreCase)).ToList();
		return [.. all.Where(b => !Uia.Inside(b, System.Windows.Automation.ControlType.ListItem))];
	}

	// its Run button: an enabled one on screen, pressed, and the run proven started by its window changing; else another one, else
	// the step fails naming what the window shows - never a window left open doing nothing
	static void Press(RunContext a_ctx, Func<System.Windows.Automation.AutomationElement> a_w, System.Diagnostics.Process a_proc)
	{
		var idle = TimeSpan.FromMinutes(Math.Max(1, a_ctx.Setup.IdleMinutes));
		var txt = "";
		var wait = new StepKit.Patience(() => txt, idle);
		List<System.Windows.Automation.AutomationElement> Buttons()
		{
			var w = a_w();
			Uia.Up(w);
			return [.. GoButtons(w).Where(Uia.Usable)];
		}
		// a window that went away reads as "no buttons, new text" - so a closed Synthesis is caught first, never taken for a start
		void StillOpen(string a_when)
		{
			if (Exited(a_proc)) {
				throw new StepFailedException($"Synthesis's window closed {a_when}");
			}
		}
		static string Short(string a_t) => a_t.Length > 300 ? a_t[..300] + " ..." : a_t;
		var go = Buttons();
		DateTime? blockedSince = null;
		while (go.Count == 0) {
			a_ctx.Cancel.ThrowIfCancellationRequested();
			StillOpen("before its Run button showed");
			// the whole window is searched; only the message is cut short
			txt = Uia.TextOf(a_w(), int.MaxValue);
			if (txt.Contains("Detected Mod Organizer 2", StringComparison.Ordinal)) {
				throw new StepFailedException(Asks);
			}
			if (StillBlocked(ref blockedSince, Regex.IsMatch(txt, "Build required|Blocking Error"), DateTime.UtcNow)) {
				throw new StepFailedException("Synthesis still wants a build inside Mod Organizer: " + Short(txt));
			}
			if (wait.Over()) {
				throw new StepFailedException($"Synthesis showed no usable Run button within {idle.TotalMinutes:0} minutes. Its window shows: {Short(txt)}");
			}
			a_ctx.Pause(TimeSpan.FromSeconds(2));
			go = Buttons();
		}
		foreach (var b in go) {
			// the whole window, so a change far down a big pipeline still counts as the start
			var before = Uia.TextOf(a_w(), int.MaxValue);
			if (!Uia.Press(b)) {
				continue;
			}
			var sincePress = AwakeClock.Begin();
			while (sincePress.Elapsed < TimeSpan.FromSeconds(45)) {
				a_ctx.Pause(TimeSpan.FromMilliseconds(1500));
				StillOpen("right after Run was pressed");
				if (Uia.TextOf(a_w(), int.MaxValue) != before || Buttons().Count == 0) {
					a_ctx.Log.Detail("Synthesis: Run pressed, its patchers started");
					return;
				}
			}
			a_ctx.Log.Warn("Synthesis: a Run button pressed, nothing changed in 45 s - trying the next one");
		}
		throw new StepFailedException("Synthesis did not start its patchers when Run was pressed. Its window shows: " + Short(Uia.TextOf(a_w(), int.MaxValue)));
	}

	static string Pipeline(string a_exe) => Path.Combine(Path.GetDirectoryName(a_exe)!, "PipelineSettings.json");

	// Synthesis finds the game through Steam; with a game copy of Mod Organizer's own that is a folder MO2 does not map, every plugin
	// "could not be found". The file goes back after the step; a data folder the player set is left alone
	// a_asSet: the settings as the player has them (null: there are none); what the build alone needed goes back to theirs
	static void UseMo2Game(RunContext a_ctx, string a_exe, string? a_asSet)
	{
		var file = Pipeline(a_exe);
		if (!File.Exists(file)) {
			return;
		}
		var text = Files.ReadSharedText(file);
		var set = WithDataFolder(a_asSet == null ? text : AfterBuild(text, a_asSet), Path.Combine(a_ctx.Mo2.GameDir, "Data"));
		if (set != text) {
			StepKit.KeepFile(a_ctx, file);
			Files.WriteAtomic(file, set);
			a_ctx.Log.Detail("Synthesis: pointed at the game Mod Organizer runs for this step");
		}
	}

	// The settings for the copy that builds outside Mod Organizer. Synthesis blocks every group, and builds nothing for a run, when
	// it finds no game (a PC whose modlist runs a game copy of its own has none on record in Windows), and when the plugin list
	// outside Mod Organizer names plugins the game's own Data does not hold; with none of them there it shows a page about that in
	// place of its groups (each seen with 0.37.1). None of it is anything to a build: it is given Mod Organizer's game, and
	// opened in its MO2 mode, in which a copy outside Mod Organizer is there to build alone and asks for no plugin (its source:
	// Mo2PrepModeProvider). A version from before that mode passes over missing plugins by its other switch
	public static string ForBuild(string a_settings, string a_data) => Changed(WithDataFolder(a_settings, a_data), root => {
		var changed = Switch(root, Mo2Mode, true);
		foreach (var p in Profiles(root)) {
			changed |= Switch(p, Ignore, true);
		}
		return changed;
	});

	const string Mo2Mode = "BlockBuildingWithinMo2", Ignore = "IgnoreMissingMods";

	// ... and both switches as the player has them again, for the run (the building copy saved its settings as it closed)
	public static string AfterBuild(string a_now, string a_asSet)
	{
		if (Read(a_asSet) is not { } was) {
			return a_now;
		}
		var theirs = Profiles(was).ToList();
		return Changed(a_now, root => {
			var changed = Switch(root, Mo2Mode, Setup.Bool(was, Mo2Mode) == true);
			foreach (var (p, i) in Profiles(root).Select((p, i) => (p, i))) {
				var id = Setup.Str(p, "ID");
				var its = (id is { Length: > 0 } ? theirs.Find(t => Setup.Str(t, "ID") == id) : null) ?? theirs.ElementAtOrDefault(i);
				changed |= Switch(p, Ignore, its != null && Setup.Bool(its, Ignore) == true);
			}
			return changed;
		});
	}

	// (one that is not there is off)
	static bool Switch(JsonObject a_in, string a_key, bool a_on)
	{
		if ((Setup.Bool(a_in, a_key) == true) == a_on) {
			return false;
		}
		a_in[a_key] = a_on;
		return true;
	}

	static IEnumerable<JsonObject> Profiles(JsonObject a_root) => (a_root["Profiles"] as JsonArray ?? []).OfType<JsonObject>();

	static JsonObject? Read(string a_settings)
	{
		try {
			return JsonNode.Parse(a_settings, documentOptions: JsonRead.Plain) as JsonObject;
		} catch (System.Text.Json.JsonException) {
			return null;
		}
	}

	// the settings with a change made (a_change: true = it did); a file that does not read, or needs no change, as it is
	static string Changed(string a_settings, Func<JsonObject, bool> a_change) =>
		Read(a_settings) is { } root && a_change(root) ? root.ToJsonString(JsonWrite.Indented) : a_settings;

	// Why Synthesis would run nothing, by its log (its window says "Blocking Error" alone, among the names of its parts): the last
	// reason it gave, unless it took it back; null: none
	public static string? Blocked(string a_log)
	{
		string? why = null;
		foreach (var line in a_log.Split('\n')) {
			if (line.Contains("] No global error", StringComparison.Ordinal)) {
				why = null;
			} else if (Regex.Match(line, @"\] Encountered blocking overall error: (?<m>.+)") is { Success: true } m) {
				why = Regex.Replace(m.Groups["m"].Value.Trim(), @"^(?<who>"".*?"") has a blocking error: \(Fail, (?<why>.*)\), Halting: \w+$", "its group ${who} is blocked - ${why}");
			}
		}
		return why;
	}

	// every profile whose data folder is unset (null or left out) gets the game MO2 runs; one the player set is kept
	public static string WithDataFolder(string a_settings, string a_data)
	{
		JsonNode? root;
		try {
			root = JsonNode.Parse(a_settings, documentOptions: JsonRead.Plain);
		} catch (System.Text.Json.JsonException) {
			return a_settings;
		}
		// (a file of another layout keeps the old way: every unset value named in it is set)
		if (root is not JsonObject top || top["Profiles"] is not JsonArray profiles) {
			return Regex.Replace(a_settings, @"""DataPathOverride""\s*:\s*null", m => "\"DataPathOverride\": " + System.Text.Json.JsonSerializer.Serialize(a_data));
		}
		var changed = false;
		foreach (var p in profiles.OfType<JsonObject>()) {
			if (p["DataPathOverride"] is null) {
				p["DataPathOverride"] = a_data;
				changed = true;
			}
		}
		return changed ? top.ToJsonString(JsonWrite.Indented) : a_settings;
	}

	// found again each time: the window seen first can be its start-up window, gone a moment later, and a gone window reads as empty
	static System.Windows.Automation.AutomationElement Window(RunContext a_ctx, string a_image, TimeSpan a_wait) =>
		StepKit.WaitWindow(a_ctx, a_image, IsWindow, a_wait, "Synthesis's window");

	static bool IsWindow(string a_title) => a_title.Contains("Synthesis", StringComparison.Ordinal);

	static bool Exited(System.Diagnostics.Process a_p)
	{
		try {
			return a_p.HasExited;
		} catch (InvalidOperationException) {
			return true;
		}
	}

	// Synthesis shows a blocking error for a few seconds while it loads its settings ("no enabled groups to run",
	// then "No global error" 5 s later), so only one that stays 30 s is real
	public static bool StillBlocked(ref DateTime? a_since, bool a_blockedNow, DateTime a_now)
	{
		if (!a_blockedNow) {
			a_since = null;
			return false;
		}
		a_since ??= a_now;
		return a_now - a_since.Value >= TimeSpan.FromSeconds(30);
	}

	// Synthesis builds its patchers with Microsoft's .NET SDK. With none, its window shows a page for that alone, there for a
	// moment too while it still asks which one is installed, so only one that stays counts. One that is too old passes that page
	// (it takes any from 5 on), and the build of a patcher made for a newer .NET fails (its 0.37 builds for .NET 11): that is
	// told on the patcher, from 0.36 as ".NET SDK Out of Date", else in the compiler's own words. What is missing, or null
	public static string? NoSdk(string a_window)
	{
		const string Says = "Synthesis finds no .NET SDK it can build its patchers with";
		if (Regex.IsMatch(a_window, @"\.NET SDK Out of Date|current \.NET SDK does not support targeting")) {
			var target = Regex.Match(a_window, @"(?:Targeted: |does not support targeting )\.NET(?: Core)?\s+(?<v>\d+(?:\.\d+)*)");
			return Says + (target.Success ? $" (one of them is made for .NET {target.Groups["v"].Value}, newer than the SDK on this PC)" : " (the one on this PC is too old)");
		}
		return Regex.IsMatch(a_window, "Desired SDK not found|Install DotNet SDK") ? Says : null;
	}

	// returns the pipeline's settings as the player has them (null: there are none)
	static string? Build(RunContext a_ctx, StepSettings a_s, string a_image, string a_exe)
	{
		// (closed first: a Synthesis the player left open saves its settings as it goes)
		StepKit.CloseTool(a_ctx, a_image);
		var file = Pipeline(a_exe);
		var asSet = File.Exists(file) ? Files.ReadSharedText(file) : null;
		if (asSet != null && ForBuild(asSet, Path.Combine(a_ctx.Mo2.GameDir, "Data")) is var set && set != asSet) {
			StepKit.KeepFile(a_ctx, file);
			Files.WriteAtomic(file, set);
		}
		var began = DateTime.UtcNow;
		a_ctx.Log.Detail("Synthesis: building its patchers outside Mod Organizer first");
		a_ctx.Activity("synthesis", Doings.SynthesisBuilds);
		// the build copy is the run's own: closed by its PID after the build (else the run inside MO2 finds Synthesis running)
		Func<string, string, int> start = a_ctx.Mo2.Vortex == null ? Mo2Control.StartDetached : a_ctx.Control.Launch;
		a_ctx.Control.Started.Add(start(Mo2Control.Quote(a_exe), Path.GetDirectoryName(a_exe)!));
		var sw = AwakeClock.Begin();
		var last = "";
		try {
			// the build copy shows the same loading-time blocking error as the run: it counts only once it stays 30 s; a "failed" at once
			DateTime? blockedSince = null;
			var ready = 0;
			while (sw.Elapsed < TimeSpan.FromMinutes(a_s.Int("build_min", 15))) {
				a_ctx.Cancel.ThrowIfCancellationRequested();
				var window = Window(a_ctx, a_image, TimeSpan.FromMinutes(5));
				Uia.Up(window);
				// (the whole window: what it says of its build stands below the list of patchers, however long that is)
				var txt = last = Uia.TextOf(window, int.MaxValue);
				if (txt.Contains("Building complete", StringComparison.Ordinal)) {
					a_ctx.Log.Detail("Synthesis: building complete");
					return asSet;
				}
				var preparing = txt.Contains("Preparing", StringComparison.Ordinal);
				var noSdk = NoSdk(txt);
				var blocked = noSdk != null || (!preparing && Regex.IsMatch(txt, "Blocking Error", RegexOptions.IgnoreCase));
				var stays = StillBlocked(ref blockedSince, blocked, DateTime.UtcNow);
				if (stays && noSdk != null) {
					throw new StepFailedException(noSdk);
				}
				if (stays || (!preparing && Regex.IsMatch(txt.Length > 2000 ? txt[..2000] : txt, "failed", RegexOptions.IgnoreCase))) {
					var log = RunLog([Path.Combine(Path.GetDirectoryName(a_exe)!, "logs")], began);
					throw new StepFailedException("Synthesis could not build its patchers: " + ((log == null ? null : Blocked(Files.ReadSharedText(log))) ?? (txt.Length > 300 ? txt[^300..] : txt)));
				}
				// Only a Synthesis in its MO2 mode says "Building complete" (0.36.3 and newer, and the mode can be off). Else its
				// Run button tells: it can be pressed once every patcher is built. Three looks running: while its settings load,
				// it can for a moment
				ready = !preparing && !blocked && GoButtons(window).Where(b => Uia.AutomationId(b) == "GoButton").ToList() is { Count: > 0 } go && go.TrueForAll(Uia.Usable) ? ready + 1 : 0;
				if (ready == 3) {
					a_ctx.Log.Detail("Synthesis: its patchers are built (its Run button is ready)");
					return asSet;
				}
				a_ctx.Pause(TimeSpan.FromSeconds(3));
			}
			// (its window can stand there with nothing in it to be read. What windows it has tells more)
			a_ctx.Log.Detail("Synthesis's windows then: " + string.Join("; ", Native.TopWindowsOf(StepKit.PidsOf(a_image)(), false)
				.Select(h => $"\"{Native.WindowText(h)}\" ({Native.ClassName(h)}, {(Native.IsWindowVisible(h) ? "shown" : "hidden")}, {Native.ChildWindows(h).Count} part(s))")));
			throw new StepFailedException($"Synthesis did not finish building within {a_s.Int("build_min", 15)} minutes. Its window shows: {(last.Length > 300 ? last[^300..] : last)}");
		} finally {
			StepKit.CloseTool(a_ctx, a_image);
		}
	}
}

// Pandora Behaviour Engine+ through MO2 with --auto_run --auto_close. Its command line's output option was never read (4.4,
// read in its source): the output folder is games.SkyrimSE.outputPath in the Settings.json MO2 shows it (the
// overwrite copy wins), so that file points at an empty folder for the run and goes back byte for byte after.
public sealed class PandoraStep : IStep
{
	public string Key => "pandora";

	public IEnumerable<Issue> Check(CheckContext a_c, StepSettings a_s)
	{
		foreach (var i in StepKit.CheckExecutable(a_c, Key, a_s.Str("executable"))) yield return i;
		if (a_s.OutputMod == null) yield return new Issue(Key, true, "no output mod is set");
		if (a_s.Str("output_dir") is not { Length: > 0 }) yield return new Issue(Key, true, "no output folder is set");
		foreach (var i in StepKit.CheckOutputDir(a_c, Key, a_s.Str("output_dir"))) yield return i;
	}

	// Pandora reads its settings beside the program it was started as (its ApplicationPaths). As a mod that is Data, which gets the overwrite
	// folder's files; with Vortex, one that stands outside the mods is started where it stands
	public static string SettingsOf(Mo2Instance a_mo2, string a_title)
	{
		var dir = a_mo2.Vortex != null && a_mo2.Executable(a_title)?.Binary is { Length: > 0 } exe ? Path.GetDirectoryName(Path.GetFullPath(exe))! : null;
		return dir == null ? Path.Combine(a_mo2.OverwriteDir, "Settings.json") : !Files.IsUnder(dir, a_mo2.ModsDir) ? Path.Combine(dir, "Settings.json") :
			a_mo2.Kept(Path.Combine([.. Path.GetRelativePath(a_mo2.ModsDir, dir).Split('\\').Skip(1), "Settings.json"]));
	}

	// Pandora keeps the patches it is set to (each on or off, their order) in this file of the folder it builds into, and saves it
	// once a build has finished (its source: OutputPaths, ModSettingsService.LoadAsync, LaunchElementViewModel). With no such
	// file there it takes every patch in name order
	public static string Picks(string a_dir) => Path.Combine(a_dir, "Pandora_Engine", "ActiveMods.json");

	// A run points Pandora at the step's folder, emptied first, so the patches the player set were never there: the newest of
	// what was saved is put there first - the set Set up the tools kept, the last run's (in the output mod), the one Pandora
	// saved building into the game's Data (Mod Organizer's overwrite). Null: none saved anywhere
	public static string? NewestPicks(IEnumerable<(string File, DateTime AtUtc)> a_saved) =>
		a_saved.Where(s => File.Exists(s.File)).OrderByDescending(s => s.AtUtc).Select(s => s.File).FirstOrDefault();

	// a_ownOutput: the folder the player's own settings have it build into (null: they name none)
	public static List<(string File, DateTime AtUtc)> SavedPicks(RunContext a_ctx, string a_mod, string? a_ownOutput = null)
	{
		var saved = new List<(string, DateTime)>();
		if (ToolSettings.Load(a_ctx.Setup, "pandora") is { } learned &&
		    learned.Files.FirstOrDefault(f => Path.GetFileName(f.Live).Equals("ActiveMods.json", StringComparison.OrdinalIgnoreCase)) is { } kept) {
			var stored = Path.Combine(ToolSettings.Folder(a_ctx.Setup, "pandora"), kept.Stored);
			if (Files.IsUnder(stored, ToolSettings.Folder(a_ctx.Setup, "pandora"))) {
				saved.Add((stored, kept.Written ?? learned.At.ToUniversalTime()));
			}
		}
		var places = new List<string> { Picks(a_ctx.Mo2.ModDir(a_mod)), a_ctx.Mo2.Kept(Picks("")) };
		if (!string.IsNullOrWhiteSpace(a_ownOutput) && Path.IsPathFullyQualified(a_ownOutput)) {
			places.Add(Picks(a_ownOutput));
		}
		foreach (var f in places.Distinct(StringComparer.OrdinalIgnoreCase)) {
			// one the run already changed (the kept set put in place before the step) counts as it stood before the run: its copy in
			// the run's backup, which keeps its time - none when there was none. The file there now is the kept set again, stamped
			// now, and would win over a newer list saved before the run
			var changed = a_ctx.Journal.Kept.LastOrDefault(k => !k.Done && Files.SamePath(k.Path, f));
			if ((changed == null ? f : changed.Backup) is { } was) {
				saved.Add((was, File.Exists(was) ? File.GetLastWriteTimeUtc(was) : DateTime.MinValue));
			}
		}
		return saved;
	}

	// Where Pandora reads its settings: beside its own program (its source, version 5: ApplicationPaths.ConfigFile). One that is
	// installed as a mod sees itself in the game's Data folder, where Mod Organizer shows that mod, and what is written there lies
	// in the overwrite, which wins over every mod. One in a folder of its own, outside the mods, reads the file of that folder:
	// written into the overwrite all the same, the file is never read, and Pandora sits asking for the game
	public static string SettingsFile(Mo2Instance a_mo2, string? a_program)
	{
		const string name = "Settings.json";
		if (string.IsNullOrEmpty(a_program)) {
			return Path.Combine(a_mo2.OverwriteDir, name);
		}
		var dir = Path.GetDirectoryName(Path.GetFullPath(a_program))!;
		string Shown(string a_inData) => Path.GetFullPath(Path.Combine(a_mo2.OverwriteDir, a_inData, name));
		if (Files.IsUnder(dir, a_mo2.ModsDir)) {
			// (the first part is the mod's own folder: what is inside it stands in Data)
			return Shown(Path.Combine([.. Path.GetRelativePath(a_mo2.ModsDir, dir).Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).Skip(1).Prepend(".")]));
		}
		foreach (var data in new[] { a_mo2.OverwriteDir, Path.Combine(a_mo2.GameDir, "Data") }) {
			if (Files.IsUnder(dir, data)) {
				return Shown(Path.GetRelativePath(data, dir));
			}
		}
		return Path.Combine(dir, name);
	}

	public void Run(RunContext a_ctx, StepSettings a_s)
	{
		var outDir = a_s.Req("output_dir");
		var image = StepKit.Image(a_ctx.Mo2, a_s, "Pandora", "Pandora Behaviour Engine+.exe");
		var mod = a_s.OutputMod!;
		var settings = a_ctx.Mo2.Vortex != null ? SettingsOf(a_ctx.Mo2, a_s.Req("executable")) : SettingsFile(a_ctx.Mo2, a_ctx.Mo2.Executable(a_s.Req("executable"))?.Binary);
		var before = File.Exists(settings) ? Files.ReadShared(settings) : null;
		JsonObject conf;
		try {
			conf = before == null ? [] : JsonNode.Parse(Files.DecodeText(before), documentOptions: JsonRead.Plain) as JsonObject ?? [];
		} catch (JsonException) {
			throw new StepFailedException($"Pandora's Settings.json does not read - fix or move it first ({settings})");
		}
		var games = conf["games"] as JsonObject ?? (JsonObject)(conf["games"] = new JsonObject());
		var game = games["SkyrimSE"] as JsonObject ?? (JsonObject)(games["SkyrimSE"] = new JsonObject());
		var picksFrom = NewestPicks(SavedPicks(a_ctx, mod, Setup.Str(game, "outputPath")));
		var picks = picksFrom != null ? Files.ReadShared(picksFrom) : null;
		StepKit.ParkDir(a_ctx, outDir, "Pandora output");
		if (picks != null) {
			Directory.CreateDirectory(Path.GetDirectoryName(Picks(outDir))!);
			Files.WriteAtomic(Picks(outDir), picks);
			a_ctx.Log.Detail($"Pandora: the patches it was set to, from {picksFrom}");
		}
		var t0 = DateTime.UtcNow;
		// (always this Mod Organizer's game: Pandora saves its own folder for it at a first start that found no game, and with that
		// in the file it asks where the game is at every start - in a run, with nobody there to answer)
		game["gameDataPath"] = Path.Combine(a_ctx.Mo2.GameDir, "Data");
		game["outputPath"] = Path.GetFullPath(outDir);
		var stray = Path.Combine(a_ctx.Mo2.OverwriteDir, "Engine.log");
		StepKit.KeepFile(a_ctx, settings);
		try {
			Directory.CreateDirectory(Path.GetDirectoryName(settings)!);
			Files.WriteAtomic(settings, conf.ToJsonString(JsonWrite.Indented));
			using (new Toggle(a_ctx, [.. a_s.List("enable_during"), .. StepKit.ToolMods(a_ctx, a_s)], a_s.List("disable_during"), "Pandora", a_ctx.Cancel)) {
				try {
					using var proc = a_ctx.Control.RunToItsEnd(a_s.Req("executable"), image, a_s.Str("args") ?? "--auto_run --auto_close", a_ctx.Cancel);
					a_ctx.Activity(Key, Reasons.Of(Doings.Behaviours, "Pandora"));
					Waits.Tool(a_ctx, Key, proc, a_s.Deadline(20), () => {
						foreach (var box in Uia.Boxes(StepKit.PidsOf(image)())) {
							a_ctx.Log.Detail("Pandora says: " + box.Text);
							if (Regex.IsMatch(box.Text, "error|failed|exception", RegexOptions.IgnoreCase)) {
								throw new StepFailedException("Pandora: " + box.Text);
							}
							if (Uia.Button(box.Element, "OK", "Close") is { } b) {
								Uia.Press(b);
							}
						}
						return proc.HasExited ? Waits.Poll.Done : Waits.Poll.Wait;
					});
				} finally {
					StepKit.CloseTool(a_ctx, image);
				}
			}
		} finally {
			StepKit.PutFilesBack(a_ctx, settings);
		}
		if (File.Exists(stray) && File.GetLastWriteTimeUtc(stray) >= t0) {
			throw new StepFailedException("Pandora wrote into Mod Organizer's overwrite folder instead of its output folder - its settings' output path was not used; its files there are this run's");
		}
		var log = Path.Combine(outDir, "Engine.log");
		if (!File.Exists(log) || File.GetLastWriteTimeUtc(log) < t0) {
			throw new StepFailedException("Pandora wrote no new Engine.log - it did not run, or it did not read its output path");
		}
		var lines = Files.ReadSharedText(log).Split('\n');
		var errs = lines.Where(l => Regex.IsMatch(l, @"^(ERROR|FATAL)\b")).ToList();
		a_ctx.Note($"Pandora: {lines.Count(l => l.StartsWith("WARN", StringComparison.Ordinal))} warning(s), {errs.Count} error(s)");
		if (errs.Count > 0) {
			throw new StepFailedException("Pandora logged errors: " + string.Join(" | ", errs.Take(3)));
		}
		var keepSettings = Path.Combine(a_ctx.Mo2.ModDir(mod), "Settings.json");
		var own = File.Exists(keepSettings) ? File.ReadAllBytes(keepSettings) : null;
		StepKit.IntoMod(a_ctx, Key, outDir, mod, 3);
		if (own != null && !File.Exists(keepSettings)) {
			Files.WriteAtomic(keepSettings, own);
		}
		a_ctx.SetAfter(mod);
	}
}

// Nemesis Unlimited Behavior Engine (ShikyoKira, GPL-3.0; its last release, v0.84) through Mod Organizer, in Pandora's place for
// a player who keeps Nemesis. Worked through its window, since its command line never builds (see UpdateButton below). Read in its
// source: an error is a line "ERROR(<code>): ..." in its log beside the program (CriticalLog.txt, UpdateLog.txt, PatchLog.txt)
// and a box. It writes into the game's Data through Mod Organizer. A file it makes new lands in Mod Organizer's overwrite folder (the step's
// output mod is emptied first); a file it writes over that stands loose in a ticked mod is written into THAT mod (Mod Organizer
// writes a change to a file where the file stands), so those are kept before it starts and put back after, and what it wrote
// over them goes into the output mod with the rest.
public sealed class NemesisStep : IStep
{
	public string Key => "nemesis";

	// the folders its output goes to (the behaviour files, and the scripts it puts beside them for some patches)
	static readonly string[] OutputFolders = ["meshes", "scripts"];

	// the plugin of its PCEA patch, at the top of the game's Data: Nemesis writes its animation list into it where it stands
	public const string PceaPlugin = "Nemesis PCEA.esp";

	public const string NoneTicked = "Nemesis has no patches ticked - set it up once: tick the patches in use in its window, press Launch and let it finish";

	public const string OverwriteHolds = "Mod Organizer's overwrite folder holds behaviour files of an earlier Nemesis run";

	// Nemesis's files standing in Mod Organizer's overwrite folder: they win over every mod in the game, so a new build moved into
	// the output mod would never be the one the game reads
	public static List<string> InOverwrite(string a_overwrite) =>
		[.. Snapshot(a_overwrite).Keys.Where(f => IsItsFile(Path.GetRelativePath(a_overwrite, f))).Order(StringComparer.OrdinalIgnoreCase)];

	public static string OverwriteRefusal(int a_count) =>
		$"{OverwriteHolds} ({a_count} file(s)): they would win over the new build in the game - in Mod Organizer, move them out of overwrite " +
		"into a separate mod (or delete them), then start again";

	public IEnumerable<Issue> Check(CheckContext a_c, StepSettings a_s)
	{
		foreach (var i in StepKit.CheckExecutable(a_c, Key, a_s.Str("executable"))) yield return i;
		if (a_s.OutputMod == null) yield return new Issue(Key, true, "no output mod is set");
		List<string>? stale = null;
		string? owUnread = null;
		try {
			stale = InOverwrite(a_c.Mo2.OverwriteDir);
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			owUnread = e.Message;
		}
		if (owUnread != null) {
			yield return new Issue(Key, false, $"Mod Organizer's overwrite folder could not be looked through ({owUnread}) - the run looks again before Nemesis starts");
		} else if (stale is { Count: > 0 }) {
			yield return new Issue(Key, true, OverwriteRefusal(stale.Count));
		}
		// the patches it would build, read as the run reads them: none ticked stops the run here, before anything is touched (the
		// run reads them again, for a change made after the check)
		if (a_s.Str("executable") is not { Length: > 0 } title) {
			yield break;
		}
		List<string>? ticked = null;
		string? unread = null;
		try {
			ticked = Picked(a_c.Setup, a_c.Mo2, a_c.Profile, StepKit.ToolMod(a_c.Mo2, a_c.Profile, title), a_s.List("enable_during"), a_s.List("disable_during"));
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			unread = e.Message;
		}
		if (unread != null) {
			yield return new Issue(Key, false, $"the patches ticked in Nemesis's window could not be read ({unread}) - the run reads them again when it starts");
		} else if (ticked is { Count: 0 }) {
			yield return new Issue(Key, true, NoneTicked);
		}
	}

	// the patches ticked in its window as a run builds them: the newer of what Nemesis has now and what Set up the tools kept.
	// a_on / a_off: the mods the step switches on / off for its start, counted as the run will have them (the check reads the
	// profile before they are switched)
	public static List<string> Picked(Setup a_setup, Mo2Instance a_mo2, Profile a_profile, string? a_own, IReadOnlyCollection<string>? a_on = null, IReadOnlyCollection<string>? a_off = null)
	{
		var file = NewestPicks(a_setup, EngineFile(a_mo2, a_profile, a_own, Path.Combine("cache", PicksFile), a_on, a_off), PicksFile);
		return Ticked(file == null ? null : Files.ReadSharedText(file));
	}

	const string PicksFile = "mod settings";

	// The patches ticked in its window, one a line and each as its list shows it: the patch's name with its page behind it ("The
	// Ultimate Dodge Mod (https://www.nexusmods.com/skyrim/mods/12345)" - seen with the real one). Taken for the patches' short
	// codes, every one of them would be dropped for its spaces, and the step say nothing is ticked
	public static List<string> Ticked(string? a_text) =>
		[.. (a_text ?? "").Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase)];

	// a file of Nemesis's own folder as its program sees it: Mod Organizer's overwrite first, then the ticked mods by their place,
	// then its own mod (off in the profile, switched on for the run)
	public static string? EngineFile(Mo2Instance a_mo2, Profile a_profile, string? a_ownMod, string a_rel, IReadOnlyCollection<string>? a_on = null, IReadOnlyCollection<string>? a_off = null)
	{
		var rel = Path.Combine("Nemesis_Engine", a_rel);
		var states = a_profile.States();
		bool On(string a_m) => a_off?.Contains(a_m, StringComparer.OrdinalIgnoreCase) != true &&
			((states.TryGetValue(a_m, out var f) && f == '+') || a_on?.Contains(a_m, StringComparer.OrdinalIgnoreCase) == true);
		var mods = a_profile.ModOrder().Where(On).ToList();
		if (a_ownMod != null && !mods.Contains(a_ownMod, StringComparer.OrdinalIgnoreCase)) {
			mods.Add(a_ownMod);
		}
		// (with Vortex, one Nemesis left in Data itself when the player ran it by hand)
		return new[] { Path.Combine(a_mo2.OverwriteDir, rel), a_mo2.Vortex?.Seen(rel) }.OfType<string>().Concat(mods.Select(m => Path.Combine(a_mo2.ModDir(m), rel))).FirstOrDefault(File.Exists);
	}

	// the newer of a cache file as Nemesis has it now and the copy Set up the tools kept with the setup (null: neither)
	public static string? NewestPicks(Setup a_setup, string? a_live, string a_name)
	{
		var saved = new List<(string File, DateTime AtUtc)>();
		if (a_live != null) {
			saved.Add((a_live, File.GetLastWriteTimeUtc(a_live)));
		}
		if (ToolSettings.Load(a_setup, "nemesis") is { } learned &&
		    learned.Files.FirstOrDefault(f => Path.GetFileName(f.Live).Equals(a_name, StringComparison.OrdinalIgnoreCase)) is { } kept) {
			var stored = Path.Combine(ToolSettings.Folder(a_setup, "nemesis"), kept.Stored);
			if (Files.IsUnder(stored, ToolSettings.Folder(a_setup, "nemesis"))) {
				saved.Add((stored, kept.Written ?? learned.At.ToUniversalTime()));
			}
		}
		return PandoraStep.NewestPicks(saved);
	}

	// what the overwrite folder holds where Nemesis writes: each file with its time and size, to tell what it wrote from what
	// was there before
	public static Dictionary<string, (DateTime, long)> Snapshot(string a_overwrite)
	{
		var outList = new Dictionary<string, (DateTime, long)>(StringComparer.OrdinalIgnoreCase);
		foreach (var d in OutputFolders.Select(f => Path.Combine(a_overwrite, f)).Where(Directory.Exists)) {
			foreach (var i in Files.Under(d)) {
				outList[i.FullName] = (i.LastWriteTimeUtc, i.Length);
			}
		}
		var pcea = Path.Combine(a_overwrite, PceaPlugin);
		if (new FileInfo(pcea) is { Exists: true } i2) {
			outList[pcea] = (i2.LastWriteTimeUtc, i2.Length);
		}
		return outList;
	}

	// A file Nemesis writes, by its path under a mod's folder: the behaviour graphs and character files under meshes\actors, the
	// two animation lists at the top of meshes, the scripts it writes for mods with alternate animations (FNIS*.pex and its own
	// Nemesis_AA_Core.pex, which those call), and what its PCEA patch writes (the animations it copies in, its script, and the
	// animation list in its plugin). A graph goes beside the "Nemesis_<name>.txt" it is made from, and a creature's folders can carry
	// a word behind the usual one ("characters female"): Nemesis itself goes by how the name begins (all read in v0.84's source)
	public static bool IsItsFile(string a_rel)
	{
		var parts = a_rel.Replace('/', '\\').Split('\\', StringSplitOptions.RemoveEmptyEntries);
		static bool Is(string a_a, string a_b) => a_a.Equals(a_b, StringComparison.OrdinalIgnoreCase);
		if (parts.Length == 1) {
			return Is(parts[0], PceaPlugin);
		}
		if (parts.Length < 2) {
			return false;
		}
		var name = parts[^1];
		if (Is(parts[0], "meshes")) {
			if (parts.Length == 2) {
				return Is(name, "animationdatasinglefile.txt") || Is(name, "animationsetdatasinglefile.txt");
			}
			string[] pcea = ["actors", "character", "animations", "nemesis_pcea", "pcea_animations"];
			if (parts.Length > pcea.Length + 1 && pcea.Select((d, i) => Is(parts[i + 1], d)).All(x => x)) {
				return true;
			}
			return Is(parts[1], "actors") && name.EndsWith(".hkx", StringComparison.OrdinalIgnoreCase) &&
				parts[2..^1].Any(d => d.StartsWith("behaviors", StringComparison.OrdinalIgnoreCase) || d.StartsWith("characters", StringComparison.OrdinalIgnoreCase));
		}
		return parts.Length == 2 && Is(parts[0], "scripts") &&
			((name.StartsWith("FNIS", StringComparison.OrdinalIgnoreCase) && name.EndsWith(".pex", StringComparison.OrdinalIgnoreCase)) || Is(name, "Nemesis_AA_Core.pex") || Is(name, "Nemesis_PCEA_Core.pex"));
	}

	// A file Nemesis deletes before it compiles its scripts: the source of the same name, in whichever mod it stands (FNIS brings one)
	public static bool TakesAway(string a_rel) =>
		Regex.IsMatch(a_rel, @"^scripts[\\/]source[\\/](FNIS_aa|Nemesis_AA_Core|Nemesis_PCEA_Core)\.psc$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	// Nemesis's files that stand loose in the ticked mods (a_skip: mods that are not read for it), and those it deletes, each with its
	// path under its mod's folder. A folder that cannot be listed stops the step before Nemesis starts: a file in it may still be one Nemesis
	// reads and writes over by its exact path, and one never kept could not be put back
	public static List<(string File, string Rel)> LooseInMods(Mo2Instance a_mo2, Profile a_profile, IReadOnlyCollection<string> a_skip)
	{
		var states = a_profile.States();
		var outList = new List<(string, string)>();
		foreach (var m in a_profile.ModOrder().Where(m => states.TryGetValue(m, out var f) && f == '+' && !a_skip.Contains(m, StringComparer.OrdinalIgnoreCase))) {
			var dir = a_mo2.ModDir(m);
			try {
				foreach (var top in OutputFolders.Select(f => Path.Combine(dir, f)).Where(Directory.Exists)) {
					outList.AddRange(Directory.EnumerateFiles(top, "*", SearchOption.AllDirectories).Select(f => (f, Path.GetRelativePath(dir, f))).Where(x => IsItsFile(x.Item2) || TakesAway(x.Item2)));
				}
			} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
				throw new StepFailedException($"the mod \"{m}\" could not be read through ({e.Message}) - Nemesis may write over a file in it that could not be kept first; " +
					"close what holds that mod's folder, then start again");
			}
			if (File.Exists(Path.Combine(dir, PceaPlugin))) {
				outList.Add((Path.Combine(dir, PceaPlugin), PceaPlugin));
			}
		}
		return outList;
	}

	// each file with its time and size
	static Dictionary<string, (DateTime, long)> Stamps(IEnumerable<string> a_files)
	{
		var outList = new Dictionary<string, (DateTime, long)>(StringComparer.OrdinalIgnoreCase);
		foreach (var f in a_files.Where(File.Exists)) {
			var i = new FileInfo(f);
			outList[f] = (i.LastWriteTimeUtc, i.Length);
		}
		return outList;
	}

	// the files that are new or changed since the snapshot (a file it copies keeps its old time, so a time alone misses it). With
	// a_bytes, a file whose time and size are as before counts too when its content is not (a copied-in animation of the same
	// size keeps the time of the one it replaced)
	public static List<string> Written(Dictionary<string, (DateTime, long)> a_before, Dictionary<string, (DateTime, long)> a_after, IReadOnlyDictionary<string, string>? a_bytes = null) =>
		[.. a_after.Where(a => !a_before.TryGetValue(a.Key, out var b) || b != a.Value ||
			(a_bytes != null && a_bytes.TryGetValue(a.Key, out var c) && Content(a.Key) != c)).Select(a => a.Key).Order(StringComparer.OrdinalIgnoreCase)];

	// a file's content as a fingerprint
	static string Content(string a_file)
	{
		using var s = new FileStream(a_file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
		return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(s));
	}

	// each file's content, to tell a rewrite that kept its time and size
	public static Dictionary<string, string> Contents(IEnumerable<string> a_files)
	{
		var outList = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		foreach (var f in a_files.Where(File.Exists)) {
			outList[f] = Content(f);
		}
		return outList;
	}

	// With "auto", as it comes, Nemesis takes the game folder the registry names. Where Mod Organizer runs another copy of the game (a
	// modlist's own) it stops with ERROR(6010), so it is told that folder for the run; its own file comes back after
	static void TellTheGame(RunContext a_ctx, string? a_own)
	{
		const string key = @"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Bethesda Softworks\Skyrim Special Edition";
		if (EngineFile(a_ctx.Mo2, a_ctx.Profile, a_own, "nemesis.ini") is not { } ini ||
			(Microsoft.Win32.Registry.GetValue(key, "Installed Path", null) is string named && Files.SamePath(named, a_ctx.Mo2.GameDir))) {
			return;
		}
		var was = Files.ReadSharedText(ini);
		var told = WithGame(was, a_ctx.Mo2.GameDir);
		if (told == was) {
			return;
		}
		StepKit.KeepFile(a_ctx, ini);
		Files.WriteAtomic(ini, told);
		a_ctx.Log.Detail($"Nemesis: told the game folder Mod Organizer runs ({a_ctx.Mo2.GameDir}) for this run");
	}

	// its settings with "auto" replaced by the game's Data folder; a folder the player set is left as it is
	public static string WithGame(string a_ini, string a_gameDir) =>
		Regex.Replace(a_ini, @"(?im)^([ \t]*SkyrimDataDirectory[ \t]*=[ \t]*)auto[ \t]*(?=\r?$)", m => m.Groups[1].Value + Path.Combine(a_gameDir, "Data"));

	// the first error line of one of its logs written since the step began (null: none, or no new log)
	public static string? ErrorIn(string? a_log, DateTime a_sinceUtc)
	{
		if (a_log == null || !File.Exists(a_log) || File.GetLastWriteTimeUtc(a_log) < a_sinceUtc) {
			return null;
		}
		return Files.ReadSharedText(a_log).Split('\n').Select(l => l.Trim()).FirstOrDefault(l => Regex.IsMatch(l, @"\bERROR\(\d+\)"));
	}

	// Nemesis is worked through its window, as a player does it. It has a command line for the same two jobs, and the second of them
	// never ends and never builds: "-generate" asks a part of the program for work by a name that part no longer has (v0.84, the last
	// one out: read in its source, found in the shipped program, and run - no log, no file, no end). Its buttons are known by
	// the names its author gave them, which no language changes
	public const string UpdateButton = "buttonUpdate", LaunchButton = "buttonLaunch", CheckButton = "buttonCheck";

	const string WindowClass = "NemesisEngine";

	static System.Windows.Automation.AutomationElement? MainWindow(string a_image) =>
		Native.TopWindowsOf(StepKit.PidsOf(a_image)()).Select(Uia.FromHandle).FirstOrDefault(w => w != null && Uia.ClassName(w) == WindowClass);

	// (its buttons stand in the window itself: its list, with a row for every patch, is not gone through for them)
	static System.Windows.Automation.AutomationElement? Button(string a_image, string a_name) =>
		MainWindow(a_image) is { } w ? Uia.Children(w, System.Windows.Automation.ControlType.Button).FirstOrDefault(b => Uia.AutomationId(b).EndsWith("." + a_name, StringComparison.Ordinal)) : null;

	// how long a press may take to show, and how often it is made
	public static TimeSpan PressShows { get; set; } = TimeSpan.FromSeconds(10);
	const int PressTries = 3;

	// One of its two jobs: its button pressed, and waited for to the end. While Nemesis works none of its buttons can be pressed;
	// Update Engine can be again after either job, however it ended
	static void Press(RunContext a_ctx, System.Diagnostics.Process a_proc, string a_image, string a_button, string a_doing, Func<string?> a_log, TimeSpan a_deadline, AwakeClock a_clock)
	{
		var (presses, working) = (0, false);
		string? said = null;
		var pressedAt = DateTime.MinValue;
		a_ctx.Activity("nemesis", a_doing);
		Waits.Tool(a_ctx, "nemesis", a_proc, a_deadline, () => {
			said = Boxes(a_ctx, a_image) ?? said;
			if (a_proc.HasExited) {
				throw new StepFailedException($"Nemesis closed before it was done ({a_doing.Replace("Nemesis is ", "", StringComparison.Ordinal)}){StepKit.EndedWith(a_proc)}" +
					(said != null ? $" - it had said: {said}" : ""));
			}
			if (Button(a_image, UpdateButton) is not { } update) {
				return Waits.Poll.Wait;
			}
			// (no answer is no grey button: taken for one, a job that has not begun would be called over at the next look)
			if (Uia.CanBePressed(update) is not { } idle) {
				return Waits.Poll.Wait;
			}
			// (a job can be over between two looks: its log, begun anew, shows that it was done)
			working |= presses > 0 && (!idle || a_log() is { } log && File.GetLastWriteTimeUtc(log) >= pressedAt);
			if (working) {
				return idle ? Waits.Poll.Done : Waits.Poll.Wait;
			}
			if (DateTime.UtcNow - pressedAt < PressShows || Button(a_image, a_button) is not { } button || Uia.CanBePressed(button) is not { } free) {
				return Waits.Poll.Wait;
			}
			if (!free) {
				throw new StepFailedException($"Nemesis lets its \"{Uia.Name(button)}\" button not be pressed - start it once by hand, press Update Engine and then Launch, and see what it says");
			}
			if (presses == PressTries) {
				throw new StepFailedException($"Nemesis did nothing when its \"{Uia.Name(button)}\" button was pressed");
			}
			++presses;
			pressedAt = DateTime.UtcNow;
			a_ctx.Log.Detail($"Nemesis: \"{Uia.Name(button)}\" pressed");
			Uia.Press(button);
			return Waits.Poll.Wait;
		}, a_clock: a_clock);
	}

	// Its messages: an error ends the step, and so does the word that it could not read which patches are ticked (it would build none
	// of them); anything else is acknowledged, and handed back. ("CRITITAL" is how it spells it)
	static string? Boxes(RunContext a_ctx, string a_image)
	{
		string? said = null;
		foreach (var box in Uia.Boxes(StepKit.PidsOf(a_image)())) {
			said = box.Text;
			a_ctx.Log.Detail("Nemesis says: " + box.Text);
			if (Regex.IsMatch(box.Title + " " + box.Text, @"error|critical|critital|exception|already running|read mod cache|failed to generate", RegexOptions.IgnoreCase)) {
				throw new StepFailedException("Nemesis: " + box.Text);
			}
			if ((Uia.Button(box.Element, "OK", "Close") ?? (box.Buttons is [var only] ? only : null)) is { } b) {
				Uia.Press(b);
			}
		}
		return said;
	}
	public void Run(RunContext a_ctx, StepSettings a_s)
	{
		var image = StepKit.Image(a_ctx.Mo2, a_s, "Nemesis", "Nemesis Unlimited Behavior Engine.exe");
		var title = a_s.Req("executable");
		var mod = a_s.OutputMod!;
		var own = StepKit.ToolMod(a_ctx.Mo2, a_ctx.Profile, title);
		var ow = a_ctx.Mo2.OverwriteDir;
		bool Its(string a_file) => IsItsFile(Path.GetRelativePath(ow, a_file));
		// its files standing in Mod Organizer's overwrite folder from before (a Nemesis run of the player's own) would win over the
		// new build in the game: the step stops before anything is touched, as the check does
		if (InOverwrite(ow) is { Count: > 0 } stale) {
			throw new StepFailedException(OverwriteRefusal(stale.Count));
		}
		// its old output out of the way first: Nemesis reads the game's behaviour files, and an old output on would be read as one
		StepKit.ParkMod(a_ctx, Key, mod);
		var deadline = a_s.Deadline(30);
		var t0 = DateTime.UtcNow;
		var before = Snapshot(ow);
		List<(string File, string Rel)> loose = [];
		var looseBefore = new Dictionary<string, (DateTime, long)>(StringComparer.OrdinalIgnoreCase);
		var bytesBefore = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		try {
			using (new Toggle(a_ctx, [.. a_s.List("enable_during"), .. StepKit.ToolMods(a_ctx, a_s)], a_s.List("disable_during"), "Nemesis", a_ctx.Cancel)) {
				// its files loose in the mods it sees - its own mod too, switched on for the run: kept first, so what it writes over
				// them is taken out of those mods again. Only its old output is not read (moved away above)
				loose = LooseInMods(a_ctx.Mo2, a_ctx.Profile, [mod]);
				// (with Vortex, those of a Nemesis the player ran by hand stand in Data in no mod: written over there, they are output too)
				loose.AddRange((a_ctx.Mo2.Vortex?.Loose(OutputFolders, PceaPlugin) ?? []).Where(f => IsItsFile(f.Rel)));
				foreach (var (file, _) in loose) {
					StepKit.KeepFile(a_ctx, file);
				}
				looseBefore = Stamps(loose.Select(l => l.File));
				bytesBefore = Contents(loose.Select(l => l.File));
				if (loose.Count > 0) {
					a_ctx.Log.Detail($"Nemesis: {loose.Count} of its files stand loose in ticked mods{(a_ctx.Mo2.Vortex != null ? " or in the game's Data folder" : "")} - kept, and put back after it");
				}
				var ticked = Picked(a_ctx.Setup, a_ctx.Mo2, a_ctx.Profile, own);
				if (ticked.Count == 0) {
					throw new StepFailedException(NoneTicked);
				}
				a_ctx.Log.Detail($"Nemesis: the patches ticked in its window: {string.Join(" | ", ticked)}");
				TellTheGame(a_ctx, own);
				string? LogFile(string a_name) => EngineFile(a_ctx.Mo2, a_ctx.Profile, own, a_name);
				try {
					using var proc = a_ctx.Control.RunExecutable(title, image, null, a_ctx.Cancel);
					var clock = AwakeClock.Begin();
					Press(a_ctx, proc, image, UpdateButton, Doings.NemesisUpdates, () => LogFile("UpdateLog.txt"), deadline, clock);
					Errors("UpdateLog.txt");
					Press(a_ctx, proc, image, LaunchButton, Reasons.Of(Doings.Behaviours, "Nemesis"), () => LogFile("PatchLog.txt"), deadline, clock);
					Errors("PatchLog.txt");
					// (its Warning Check can be pressed from the end of a build that went well, and not before - whatever its
					// language)
					// (it lets its buttons go one by one, and answers nothing for a while on a busy PC: looked at for as long as a
					// press may take to show. One look that comes too early would call a build that went well a failed one)
					AwakeClock? grey = null;
					for (var sw = AwakeClock.Begin();; a_ctx.Pause(TimeSpan.FromMilliseconds(500))) {
						var free = Button(image, CheckButton) is { } check ? Uia.CanBePressed(check) : null;
						if (free == true) {
							break;
						}
						grey ??= free == false ? AwakeClock.Begin() : null;
						if (proc.HasExited || grey?.Elapsed > PressShows || sw.Elapsed > TimeSpan.FromMinutes(10)) {
							throw new StepFailedException("Nemesis ended without building its behaviour files, and wrote no error line - start it once by hand and press Launch to see what it says");
						}
					}
				} finally {
					StepKit.CloseTool(a_ctx, image);
				}
				void Errors(string a_log)
				{
					foreach (var name in new[] { "CriticalLog.txt", a_log }) {
						if (ErrorIn(LogFile(name), t0) is { } err) {
							throw new StepFailedException("Nemesis logged errors: " + err);
						}
					}
				}
				var patchLog = EngineFile(a_ctx.Mo2, a_ctx.Profile, own, "PatchLog.txt");
				if (patchLog == null || File.GetLastWriteTimeUtc(patchLog) < t0) {
					throw new StepFailedException("Nemesis wrote no new PatchLog.txt - it did not build its behaviour files");
				}
			}
			// only the files Nemesis writes, by their paths: anything else that came into overwrite meanwhile (a file of the player's,
			// another program's) stays where it is
			var written = Written(before, Snapshot(ow)).Where(Its).ToList();
			var overLoose = Written(looseBefore, Stamps(loose.Select(l => l.File)), bytesBefore).ToHashSet(StringComparer.OrdinalIgnoreCase);
			if (!written.Any(f => Files.IsUnder(f, Path.Combine(ow, "meshes"))) && overLoose.Count == 0) {
				throw new StepFailedException("Nemesis wrote nothing new into Mod Organizer's overwrite folder - its behaviour files went somewhere else");
			}
			var dst = a_ctx.Mo2.ModDir(mod);
			foreach (var f in written) {
				var to = Path.Combine(dst, Path.GetRelativePath(ow, f));
				Directory.CreateDirectory(Path.GetDirectoryName(to)!);
				Files.Move(f, to, true);
			}
			// (the folders they stood in, empty now: Mod Organizer shows them as something left in overwrite)
			foreach (var dir in OutputFolders.Select(d => Path.Combine(ow, d)).Where(Directory.Exists)) {
				Files.DeleteEmptyDirs(dir);
			}
			// what it wrote over a mod's file is its output too: copied into the output mod, and the mod gets its own file back below
			foreach (var (file, rel) in loose.Where(l => overLoose.Contains(l.File))) {
				var to = Path.Combine(dst, rel);
				Directory.CreateDirectory(Path.GetDirectoryName(to)!);
				Files.Copy(file, to, true);
			}
			if (overLoose.Count > 0) {
				a_ctx.Log.Detail($"Nemesis wrote over {overLoose.Count} file(s) of ticked mods{(a_ctx.Mo2.Vortex != null ? " or of the game's Data folder" : "")}: those are in {mod} now, and each file is back as it was");
			}
			a_ctx.Log.Detail($"{mod} now holds the {written.Count + overLoose.Count} file(s) Nemesis made");
			a_ctx.Note($"Nemesis: {written.Count + overLoose.Count} file(s) built");
		} finally {
			// the mods' own files back as they were, after a failure or a Stop too
			foreach (var file in loose.Select(l => l.File)) {
				StepKit.PutFilesBack(a_ctx, file);
			}
		}
		a_ctx.SetAfter(mod);
	}
}
