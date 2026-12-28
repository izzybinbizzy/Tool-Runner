// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
using System.Diagnostics;
using ToolRunner.Steps;

namespace ToolRunner;

// Everything that would stop a run, found before anything is touched (every Start, and the window's Check): a blocking issue
// refuses the run; the others are told and the run goes on.
public static class Preflight
{
	// which game processes run now (the offline tests answer "none": a game may be running on the PC they run on)
	public static Func<List<string>> GameCheck { get; set; } = () => Mo2Control.GameRunning();

	// Two tools set to write into one mod. Each moves what its output mod holds into the run's backup before it fills it: the one
	// that runs later would put the earlier one's new output away, and the run would say both were built. (The terrain LOD and the
	// roads painted into it are one output, made by two steps.) A pattern for the output names without {output} in it gives every
	// tool the same mod; so does a name typed twice in Settings
	public static IEnumerable<Issue> SharedOutputs(Setup a_setup, IReadOnlyCollection<string> a_steps) =>
		a_setup.EnabledSteps.Where(s => a_steps.Contains(s.Key)).SelectMany(OutputsOf)
			.GroupBy(x => x.Mod, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1 && !g.All(x => x.Key is "xlodgen" or "acmos"))
			.Select(g => new Issue("", true, $"{string.Join(" and ", g.Select(x => StepCatalog.Name(x.Key)).Distinct())} have the same output mod, \"{g.Key}\" - " +
				"the one that runs later would move the other's new output into the backup: give each a separate output mod"));

	// the mods a step builds: its output mod, and each shader cache's own (the shader step keeps them in its list of caches)
	static IEnumerable<(string Key, string Mod)> OutputsOf(Setup.StepEntry a_s)
	{
		// (the shader step builds the caches it reads: a list of caches makes an older single output_mod beside it no output
		// of its own, and one cache named both ways is one output, never two that share a mod)
		if (a_s.Key == "shaders") {
			// (each cache once, as the step builds it: two caches given one mod still share it, and are refused)
			foreach (var cacheMod in ShaderStep.Caches(new StepSettings(a_s.Settings)).Select(c => c.OutputMod)) {
				yield return (a_s.Key, cacheMod);
			}
			yield break;
		}
		if (new StepSettings(a_s.Settings).OutputMod is { } mod) {
			yield return (a_s.Key, mod);
		}
		if (a_s.Settings["caches"] is System.Text.Json.Nodes.JsonArray caches) {
			foreach (var cache in caches.OfType<System.Text.Json.Nodes.JsonObject>()) {
				if (Setup.Str(cache, "output_mod") is { } own) {
					yield return (a_s.Key, own);
				}
			}
		}
	}

	// xLODGen's output kept in its folder, with the LOD tools after it that build on it (said, never refused: a player may move it
	// in by hand between the two)
	public static string XLodGenLeftOut(IReadOnlyList<string> a_after) =>
		$"xLODGen's output is set to stay in its folder, so {string.Join(" and ", a_after)} after it would build without the new terrain LOD " +
		"(DynDOLOD makes its occlusion from it) - let xLODGen move its output into its mod, or move it in by hand before then";

	// the check asked for by hand (F5, the check command): what is wrong with the setup itself first, which refuses a start before
	// anything else is looked at, then every check of the steps it would run
	public static List<Issue> Whole(Setup a_setup, Mo2Instance a_mo2) =>
		[.. a_setup.Problems().Select(p => new Issue("", true, p)), .. Run(a_setup, a_mo2, [.. a_setup.EnabledSteps.Select(s => s.Key)])];

	// The check by itself (the window's Check, the command line's): what is wrong with the setup comes first, as at a start. Left
	// out, a setup with no step switched on, or one step listed twice, was "Ready" - and START refused it
	public static List<Issue> Whole(Setup a_setup)
	{
		var found = a_setup.Problems().Select(p => new Issue("", true, p)).ToList();
		try {
			found.AddRange(Run(a_setup, Mo2Instance.Load(a_setup.Mo2Exe, a_setup.Mo2Instance), a_setup.EnabledSteps.Select(s => s.Key).ToList()));
		} catch (Exception e) when (found.Count > 0 && e is IOException or UnauthorizedAccessException or ArgumentException or InvalidDataException or InvalidOperationException) {
			// (a setup that names no Mod Organizer has nothing to look at: what is wrong with it is said)
		}
		return found;
	}

	public static List<Issue> Run(Setup a_setup, Mo2Instance a_mo2, IReadOnlyList<string> a_steps)
	{
		var found = Look(a_setup, a_mo2, a_steps);
		return a_mo2.Vortex is not { } vortex ? found : [.. vortex.Check(a_setup.Profile, a_steps), .. found.Select(i => i with { Text = Vortex.Words(i.Text) })];
	}

	static List<Issue> Look(Setup a_setup, Mo2Instance a_mo2, IReadOnlyList<string> a_steps)
	{
		var outList = new List<Issue>();
		// steps an older version had (or a name this program never knew): left out, and said - here, so F5, the window's check, the
		// check command and a start all say it
		if (a_setup.NotKnown is { Count: > 0 } notKnown) {
			outList.Add(new Issue("", false, $"this setup names step(s) this version does not have, left out of the run: {string.Join(", ", notKnown)} - take them out of the setup to stop this note"));
		}
		// DynDOLOD and AnvilLOD make the same LOD, and each keeps the other's output off for good: run together, the second throws
		// the first one's work away - or, each naming the other, both outputs end switched off
		if (a_steps.Contains("dyndolod") && a_steps.Contains("anvillod")) {
			outList.Add(new Issue("", true, "DynDOLOD and AnvilLOD are both switched on - each makes the LOD the other makes: untick one of the two"));
		}
		// EasyLod makes the LOD either of them makes, and the terrain LOD and LOD textures too, and its files win over every other mod's
		if (a_steps.Contains("easylod") && a_steps.Contains("dyndolod")) {
			outList.Add(new Issue("", true, "EasyLod and DynDOLOD are both switched on - each makes the LOD the other makes: untick one of the two"));
		}
		if (a_steps.Contains("easylod") && a_steps.Contains("anvillod")) {
			outList.Add(new Issue("", true, "EasyLod and AnvilLOD are both switched on - each makes the LOD the other makes: untick one of the two"));
		}
		if (a_steps.Contains("easylod") && ToolRunner.Steps.EasyLodStep.Doubles.Where(a_steps.Contains).Select(StepCatalog.Name).ToList() is { Count: > 0 } doubles) {
			outList.Add(new Issue("easylod", false, $"EasyLod makes terrain LOD, tree LOD and LOD textures too, and its files win - the work of {string.Join(" and ", doubles)} would not show in the game"));
		}
		// Pandora and Nemesis make the same behaviour files: the second would throw the first one's away. One set to use its old
		// output counts too: that output is switched on at its place in the run, and Nemesis would read it as the game's own files.
		// A run of only the shader caches or the Final save switches no outputs, so two old outputs are not met there
		var switches = a_steps.Any(k => k is not "shaders" and not "playsave");
		var engines = a_steps.Concat(switches ? a_setup.KeptSteps.Select(s => s.Key) : []).ToList();
		if (engines.Contains("pandora") && engines.Contains("nemesis")) {
			outList.Add(new Issue("", true, "Pandora and Nemesis are both switched on - each makes the behaviour files the other makes: untick one of the two"));
		}
		// xLODGen's terrain LOD kept in its folder is the very LOD ACMOS paints and then moves into a mod of its own
		if (a_steps.Contains("acmos") && a_steps.Contains("xlodgen") && a_setup.Steps.FirstOrDefault(s => s.Key == "xlodgen") is { } xl &&
		    Setup.Bool(xl.Settings, ToolRunner.Steps.XLodGenStep.IntoModSetting) == false) {
			outList.Add(new Issue("", true, "xLODGen's output is set to stay in its folder, and ACMOS would move it into a mod - switch ACMOS off, or let xLODGen move its output into its mod"));
		}
		// the LOD tools after it build on the terrain LOD in the load order (DynDOLOD makes its occlusion from it): one kept in
		// xLODGen's folder is not there for them
		if (a_steps.ToList().IndexOf("xlodgen") is >= 0 and var xAt && a_setup.Steps.FirstOrDefault(s => s.Key == "xlodgen") is { } xlod &&
		    Setup.Bool(xlod.Settings, ToolRunner.Steps.XLodGenStep.IntoModSetting) == false &&
		    a_steps.Skip(xAt + 1).Where(k => k is "dyndolod" or "anvillod").Select(StepCatalog.Name).ToList() is { Count: > 0 } after) {
			outList.Add(new Issue("xlodgen", false, XLodGenLeftOut(after)));
		}
		outList.AddRange(SharedOutputs(a_setup, a_steps));
		// a folder on a drive that is unplugged or was never there: the first tool would end before its old output could be put away
		foreach (var (what, dir) in a_setup.Folders(a_steps).Where(f => Path.IsPathFullyQualified(f.Dir) && Path.GetPathRoot(f.Dir) is { Length: > 0 } root && !Directory.Exists(root))) {
			outList.Add(new Issue("", true, $"{what} is on a drive that is not there: {dir}"));
		}
		var control = new Mo2Control(a_mo2, a_setup.Profile, RunLog.Null);
		var profile = new Profile(a_mo2, a_setup.Profile, () => control.Running);
		if (!profile.Exists) {
			outList.Add(new Issue("", true, Reasons.Of(Reasons.NoProfile, a_setup.Profile)));
			return outList;
		}
		if (a_mo2.DamagedLists(a_setup.Profile).ToList() is { Count: > 0 } damaged) {
			outList.AddRange(damaged.Select(d => new Issue("", true, d)));
			return outList;
		}
		if (InsideMo2()) {
			outList.Add(new Issue("", true, "Tool Runner was started from inside Mod Organizer - start it by itself (it closes and opens Mod Organizer itself)"));
		}
		// Skyrim Special Edition (the Anniversary Edition is the same game) and nothing else: a Mod Organizer that manages Skyrim VR,
		// Enderal, the 2011 game or Fallout is told so before a tool is pointed at a game it was not made for
		if (OtherGame(a_mo2) is { } other) {
			outList.Add(new Issue("", true, $"this Mod Organizer manages another game ({other}) - Tool Runner works with Skyrim Special Edition and its Anniversary Edition only"));
		}
		// the game folder comes from Mod Organizer's own settings, and the checks and steps after this look into it (the game's
		// plugins, its version): with none named, they would look into a folder "Data" wherever the program happens to stand
		if (a_mo2.GameDir == "" || !Directory.Exists(a_mo2.GameDir)) {
			outList.Add(new Issue("", true, a_mo2.GameDir == ""
				? "Mod Organizer names no game folder (gamePath in its ModOrganizer.ini is empty) - open Mod Organizer once and pick the game"
				: $"the game folder Mod Organizer names is not there: {a_mo2.GameDir}"));
			return outList;
		}
		if (GameCheck() is { Count: > 0 } game) {
			outList.Add(new Issue("", true, "the game is running (" + string.Join(", ", game) + ") - close it first"));
		}
		var downloads = Mo2Control.Downloads(a_mo2.DownloadsDir);
		if (downloads.Active is { Count: > 0 } dl) {
			outList.Add(new Issue("", true, "Mod Organizer is downloading (" + string.Join(", ", dl.Take(3)) + ") - wait for it"));
		}
		if (downloads.Stale is { Count: > 0 } stale) {
			outList.Add(new Issue("", false, $"Mod Organizer keeps {stale.Count} download(s) that already finished as \"unfinished\" (" + string.Join(", ", stale.Take(3)) +
				") - each is the same as the finished file beside it; remove its row in Mod Organizer's Downloads tab, or MO2 resumes it at every start"));
		}
		var pc = SystemChecks.Run(a_mo2, profile, new[] { ("the game's folder", a_mo2.GameDir), ("Mod Organizer's instance", a_mo2.BaseDir), ("Mod Organizer's mods", a_mo2.ModsDir),
			("Mod Organizer's overwrite", a_mo2.OverwriteDir) }.Concat(a_setup.Folders(a_steps)),
			[.. a_setup.EnabledSteps.Where(s => a_steps.Contains(s.Key)).Select(s => new StepSettings(s.Settings).OutputMod).OfType<string>()]);
		if (control.Running && !pc.Any(i => i.Blocking && i.Text.StartsWith(SystemChecks.UnreadableText, StringComparison.Ordinal))) {
			outList.Add(OpenNote(a_setup, a_mo2));
		}
		outList.AddRange(pc);
		// what the run is about to remake, added up per disk - the one look at the room a run needs (a flat floor knew nothing of
		// how big this setup's outputs are)
		try {
			var todo = a_setup.EnabledSteps.Where(s => a_steps.Contains(s.Key)).ToList();
			outList.AddRange(DiskForecast.Build(a_setup, a_mo2, todo).Issues(Setup.Bool(a_setup.Root, "diskForecastStops") != false));
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) {
			outList.Add(new Issue("", false, "the room this run needs could not be worked out: " + e.Message));
		}
		var ow = Files.CountFiles(a_mo2.OverwriteDir);
		if (ow > 0) {
			outList.Add(new Issue("", false, $"Mod Organizer's overwrite folder holds {ow} file(s) - the tools will read them as part of the load order"));
		}
		// two mods that put a window of their own in front of a game start (GameMods.cs)
		outList.AddRange(new[] { FasterArchives.Check(a_setup, profile), Crdw.Check(a_setup, profile) }.OfType<Issue>());
		var order = a_setup.EnabledSteps.Select(s => s.Key).ToList();
		foreach (var w in StepCatalog.OrderWarnings(order)) {
			outList.Add(new Issue("", false, "out of the recommended order: " + w));
		}
		var c = new CheckContext { Setup = a_setup, Mo2 = a_mo2, Profile = profile, States = profile.States() };
		// The steps that are not run because their old output is used: one that cannot be used stops the start. Only for a run that
		// uses them - one of only the shader caches or the final save switches no output off and none back on (as the run itself
		// and its preview have it)
		var selected = a_setup.EnabledSteps.Where(s => a_steps.Contains(s.Key)).ToList();
		if (selected.Any(s => s.Key is not "shaders" and not "playsave")) {
			outList.AddRange(OldOutput.Check(a_setup, a_mo2, c.States, selected));
			outList.AddRange(RunPreview.NeedTheReplaced(a_mo2, c.States, selected).Select(m => new Issue("", false, $"\"{m.Mod}\" stays off after this run: {m.Why}, which this run replaces")));
		}
		HashSet<string>? rivalsOff = null;
		foreach (var key in a_steps) {
			var step = StepRegistry.For(key);
			if (step == null) {
				outList.Add(new Issue(key, true, "this step is not available in this version"));
				continue;
			}
			var s = new StepSettings(a_setup.StepSettings(key) ?? []);
			// the tool's program and its version, looked up once for the two notes below (a version is read off the file)
			(string? Exe, string Version)? yours = null;
			try {
				outList.AddRange(step.Check(c, s));
				outList.AddRange(StepKit.CheckModsExist(c, key, s));
				yours = ToolInfo.Yours(a_mo2, s);
				// a note, never a stop
				if (ToolProof.Newer(key, yours.Value.Version) is { } newer) {
					outList.Add(newer);
				}
			} catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Text.Json.JsonException) {
				outList.Add(new Issue(key, true, "its check could not read a file: " + e.Message));
			} catch (Exception e) when (e is InvalidOperationException or FormatException) {
				// a settings file that reads but holds a value of the wrong kind ("pglitemode": "yes") is the step's problem too
				outList.Add(new Issue(key, true, "its check found a setting of the wrong kind: " + e.Message));
			}
			outList.AddRange(ToolVersions.Check(a_setup, a_mo2, key, s));
			rivalsOff ??= Duplicates.Off(a_setup, c.States, selected);
			outList.AddRange(Duplicates.Check(a_setup, a_mo2, c.States, key, rivalsOff));
			if (Duplicates.HoldsTheTool(a_mo2, key, s, yours?.Exe) is { } itself) {
				outList.Add(itself);
			} else if (Duplicates.NotAnOutput(a_mo2, key, s) is { } another) {
				outList.Add(another);
			}
			// the settings learned from the tool's own window: a tool updated since may have changed what they mean
			if (ToolSettings.CanLearn(s) && ToolSettings.Load(a_setup, key) is { } l) {
				// learned for a tool that has moved since (or a record edited by hand): said here, before the run, not at its step
				if (ToolSettings.Outside(l, a_mo2, s, key) is { } outside) {
					outList.Add(new Issue(key, true, $"its learned settings name a file outside their folder: {outside} is in none of the folders this tool's settings are " +
						"learned from (has the tool moved?) - set the tool up again"));
				} else if (ToolSettings.Gone(a_setup, key, l) is { } gone) {
					outList.Add(new Issue(key, true, ToolSettings.GoneText(gone)));
				} else if ((yours ?? ToolInfo.Yours(a_mo2, s)).Exe is { } exe && File.GetLastWriteTimeUtc(exe) > l.At) {
					outList.Add(new Issue(key, false, "the tool was updated after its settings were kept - set the tool up again (Tools, on the left of the window) to check them"));
				}
			}
		}
		return outList;
	}

	// the game a Mod Organizer says it manages when that is not Skyrim Special Edition, else null (an instance that names no game is not judged)
	public static string? OtherGame(Mo2Instance a_mo2) =>
		a_mo2.GameName.Trim() is { Length: > 0 } name && !name.Equals("Skyrim Special Edition", StringComparison.OrdinalIgnoreCase) ? name : null;

	// started as one of Mod Organizer's executables: it hooks its virtual folder into those. A window its Tools menu opened is only
	// its child, and runs as any other (its hook library is asked for by name. A list of everything this program has loaded takes
	// over a second at every check with the window
	// open, where Wine makes it)
	// (what a run asks for with "Keep MO2 open during a run": Runner's CompanionOn)
	public static Issue OpenNote(Setup a_setup, Mo2Instance a_mo2) => new("", false, Setup.Bool(a_setup.Root, "keepMo2Open") == true && Mo2MenuEntry.Present(a_mo2)
		? "Mod Organizer is open - it stays open during the run" : "Mod Organizer is open - the run will close it");

	static bool InsideMo2() => Native.HasLoaded("usvfs_x64.dll") || Native.HasLoaded("usvfs_x86.dll");
}

// a second, older output of the same tool still ticked (an earlier manual run, another tool's output under
// another name). The lower one in Mod Organizer's left pane wins: an old copy below the output hides the fresh build, and one above
// it still gives the game every file the fresh build no longer has - each is named before the run. Only files nothing but that tool writes count (measured on a 1,200-mod
// testing setup: Pandora's and Nemesis's engine folders are also in 50 ordinary animation mods, so they are not used)
public static class Duplicates
{
	public static readonly IReadOnlyDictionary<string, string[]> Signatures = new Dictionary<string, string[]>(StringComparer.Ordinal) {
		["dyndolod"] = ["DynDOLOD.esm", "DynDOLOD.esp", "Occlusion.esp"],
		["texgen"] = [@"textures\DynDOLOD\LOD\TexGen_SSE.ini"],
		["treelodgen"] = ["TreeLODGen_report.csv"],
		["easylod"] = [@"lodlite\output", @"lodlite\worlds"],
		["pgpatcher"] = ["PGPatcher.esp", "PG_1.esp"],
		["synthesis"] = ["Synthesis.esp"],
		["landscapefixer"] = ["LandscapeFixer.esp"],
	};

	// what in a mod folder shows it holds a step's output: one of its own files, or (grass cache, terrain LOD) a file of its kind
	public static string? Holds(string a_modDir, string a_step)
	{
		if (Signatures.TryGetValue(a_step, out var files)) {
			return files.FirstOrDefault(f => File.Exists(Path.Combine(a_modDir, f)));
		}
		try {
			if (a_step == "grass" && Directory.Exists(Path.Combine(a_modDir, "grass")) &&
			    Directory.EnumerateFiles(Path.Combine(a_modDir, "grass"), "*.cgid").FirstOrDefault() is { } cgid) {
				return Path.GetRelativePath(a_modDir, cgid);
			}
			// (of Skyrim's own world: a mod that adds a land of its own brings that one's, and is no output to untick)
			if (a_step == "xlodgen" && Directory.Exists(Path.Combine(a_modDir, "meshes", "terrain", "Tamriel")) &&
			    Directory.EnumerateFiles(Path.Combine(a_modDir, "meshes", "terrain", "Tamriel"), "*.btr", SearchOption.AllDirectories).FirstOrDefault() is { } btr) {
				return Path.GetRelativePath(a_modDir, btr);
			}
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
		}
		return null;
	}

	// the tools whose output always holds something nobody else's mod does (PGPatcher's, Synthesis's and the behaviour engines' may not)
	static readonly string[] Telling = ["dyndolod", "texgen", "treelodgen", "easylod", "landscapefixer", "grass", "xlodgen"];

	// Another mod under the name of a step's output: a run moves all that is in it into its backup, and backups go after a few runs. One that came
	// from Nexus is refused before anything moves ("DynDOLOD Resources SE" picked for DynDOLOD's output; a setup from elsewhere that names a mod
	// of the player's), any other is said. An older output of the tool is told by what is in it, and one this program made by its mark
	public static Issue? NotAnOutput(Mo2Instance a_mo2, string a_step, StepSettings a_s)
	{
		if (a_s.OutputMod is not { } mod || !Telling.Contains(a_step) || (a_step == "xlodgen" && !a_s.Bool(XLodGenStep.IntoModSetting, true))) {
			return null;
		}
		var dir = a_mo2.ModDir(mod);
		try {
			if (!Directory.Exists(dir) || !Directory.EnumerateFileSystemEntries(dir).Any(e => !Path.GetFileName(e).Equals("meta.ini", StringComparison.OrdinalIgnoreCase)) || Holds(dir, a_step) != null ||
			    (a_step == "xlodgen" && Directory.Exists(Path.Combine(dir, "meshes", "terrain")))) {
				return null;
			}
			var meta = Path.Combine(dir, "meta.ini");
			if (File.Exists(meta) && Profile.MadeByUs(Files.ReadSharedText(meta))) {
				return null;
			}
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			// (what cannot be looked at is not judged)
			return null;
		}
		var name = StepCatalog.Name(a_step);
		return LodGuide.NexusPage(a_mo2, mod) is { } page
			? new Issue(a_step, true, $"{name}'s output mod \"{mod}\" is another mod, downloaded from Nexus ({page}), and nothing in it was made by {name} - a run would move all of it into the backup")
			: new Issue(a_step, false, $"{name}'s output mod \"{mod}\" holds files, and none that {name} makes - a run moves all of it into the backup and puts {name}'s output in its place");
	}

	// the mod a tool is installed in named as its output mod: emptied into the backup, the program would be gone with the rest
	public static Issue? HoldsTheTool(Mo2Instance a_mo2, string a_step, StepSettings a_s, string? a_program) =>
		a_program != null && a_s.OutputMod is { } mod && !(a_step == "xlodgen" && !a_s.Bool(XLodGenStep.IntoModSetting, true)) && Files.IsUnder(a_program, a_mo2.ModDir(mod))
			? new Issue(a_step, true, $"{StepCatalog.Name(a_step)}'s output mod \"{mod}\" is the mod its program is in - a run would move the program into the backup with all the rest") : null;

	// the mods the run itself switches off are no rivals: every output of the setup, every mod a step replaces, its LOD outputs -
	// the same for every step, so the pre-check works it out once
	// a_todo: the steps the run runs - a run from a later step keeps the earlier outputs on, and those are rivals then
	public static HashSet<string> Off(Setup a_setup, IReadOnlyDictionary<string, char> a_states, IReadOnlyList<Setup.StepEntry>? a_todo = null) =>
		Runner.OutputsToTurnOff(a_setup, a_states, a_todo).Select(o => o.Mod).ToHashSet(StringComparer.OrdinalIgnoreCase);

	const int OneByOne = 3;

	public static IEnumerable<Issue> Check(Setup a_setup, Mo2Instance a_mo2, IReadOnlyDictionary<string, char> a_states, string a_step, IReadOnlySet<string>? a_off = null)
	{
		var s = new StepSettings(a_setup.StepSettings(a_step) ?? []);
		if (s.OutputMod is not { } own) {
			yield break;
		}
		var off = a_off ?? Off(a_setup, a_states);
		var rivals = new List<(string Mod, string File)>();
		foreach (var (mod, flag) in a_states) {
			if (flag != '+' || off.Contains(mod) || string.Equals(mod, own, StringComparison.OrdinalIgnoreCase)) {
				continue;
			}
			if (Holds(a_mo2.ModDir(mod), a_step) is { } file) {
				rivals.Add((mod, file));
			}
		}
		const string wins = "with both ticked, the one LOWER in Mod Organizer's left pane (higher priority) wins wherever their files overlap, so the two can mix or hide the new output";
		// (a few are named one by one. A long modlist can have dozens, and a line for each hid every other finding)
		if (rivals.Count > OneByOne) {
			yield return new Issue(a_step, false, $"{rivals.Count} mods also hold files {StepCatalog.Name(a_step)} makes, like {rivals[0].File}: {string.Join(", ", rivals.Take(8).Select(r => $"\"{r.Mod}\""))}" +
				$"{(rivals.Count > 8 ? ", ..." : "")} - {wins}. Untick those that are old outputs, or add them to the step's \"Mods it replaces\" so every run keeps them off");
			yield break;
		}
		foreach (var (mod, file) in rivals) {
			yield return new Issue(a_step, false, $"\"{mod}\" also holds {file}, which {StepCatalog.Name(a_step)} makes - {wins}. Untick it, or add it to the step's \"Mods it replaces\" so every run keeps it off");
		}
	}
}

// each tool's program version against the last run that finished with it: a changed tool is named before the run (a tool's
// update can break a run that worked before it)
public static class ToolVersions
{
	public static string? ProgramOf(Mo2Instance a_mo2, StepSettings a_s) =>
		a_s.Str("exe") ?? a_s.Str("fasterngio_exe") ?? (a_s.Str("executable") is { } t ? a_mo2.Executable(t)?.Binary : null);

	public static string Version(string a_exe)
	{
		try {
			var v = FileVersionInfo.GetVersionInfo(a_exe);
			var ver = v.ProductVersion ?? v.FileVersion;
			return string.IsNullOrWhiteSpace(ver) ? File.GetLastWriteTimeUtc(a_exe).ToString("yyyy-MM-dd HH:mm", InvariantCulture) : ver.Trim();
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			// not there, or not to be read right now (a scanner holds it): no version is known
			return "";
		}
	}

	static string StoreFile(Setup a_setup) => Path.Combine(Path.GetDirectoryName(a_setup.File) ?? "", "tool versions.json");

	public static IEnumerable<Issue> Check(Setup a_setup, Mo2Instance a_mo2, string a_key, StepSettings a_s)
	{
		var exe = ProgramOf(a_mo2, a_s);
		if (exe == null || !File.Exists(exe)) {
			yield break;
		}
		var now = Version(exe);
		if (now == "") {
			yield break;
		}
		var known = Load(a_setup);
		if (known.TryGetValue(KeyOf(a_key, exe), out var was) && was != now) {
			yield return new Issue(a_key, false, $"{StepCatalog.Name(a_key)} changed since the last run that finished ({was} -> {now}) - read its update notes if it fails");
		}
	}

	// One store serves every setup in the folder, so a version is kept under the step AND the program's own place: two setups
	// whose step runs two copies of a tool (two Mod Organizers) keep a version each, and a run of one never reads as the
	// other's tool having changed
	static string KeyOf(string a_step, string a_exe) => a_step + " | " + Path.GetFullPath(a_exe).ToUpperInvariant();

	public static Dictionary<string, string> Load(Setup a_setup)
	{
		try {
			return Read(a_setup, Files.ReadShared);
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			// a store that does not read is no store: a notice the check would have added is never what stops a start
			return [];
		}
	}

	static Dictionary<string, string> Read(Setup a_setup, Func<string, byte[]> a_read)
	{
		var f = StoreFile(a_setup);
		try {
			return File.Exists(f) ? System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string>>(a_read(f)) ?? [] : [];
		} catch (System.Text.Json.JsonException) {
			// (a damaged one is made anew)
			return [];
		}
	}

	public static void Remember(Setup a_setup, Mo2Instance a_mo2, IEnumerable<string> a_doneSteps)
	{
		// (held by another program it is waited for, and then left as it is: written over unread, every other setup's versions were gone)
		var known = Read(a_setup, Files.ReadPatiently);
		foreach (var k in a_doneSteps) {
			var s = new StepSettings(a_setup.StepSettings(k) ?? []);
			if (ProgramOf(a_mo2, s) is { } exe && File.Exists(exe) && Version(exe) is { Length: > 0 } version) {
				known[KeyOf(k, exe)] = version;
				// (a version an earlier build kept under the step alone)
				known.Remove(k);
			}
		}
		Files.WriteAtomic(StoreFile(a_setup), System.Text.Json.JsonSerializer.Serialize(known, JsonWrite.Indented));
	}
}
