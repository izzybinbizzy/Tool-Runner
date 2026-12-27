// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
using System.Text.Json.Nodes;
using ToolRunner.Steps;

namespace ToolRunner;

// A new setup for a player's MO2 profile: every step whose tool is in MO2's Executables list (or in the profile) gets its
// settings filled in, in the researched order; outputs are named by the pattern ("{output} - {profile}" by default, so each
// profile's outputs are its own).
public static class SetupMaker
{
	// The entry of a tool in Mod Organizer's list. Of several, one whose program is there comes before one left over from an older copy,
	// then the name given first (the x64 program before the 32-bit one), then the list's own order
	static Mo2Executable? ByBinary(Mo2Instance a_mo2, params string[] a_names) =>
		a_mo2.Executables.Select(e => (Entry: e, Name: Array.FindIndex(a_names, n => string.Equals(Path.GetFileName(e.Binary), n, StringComparison.OrdinalIgnoreCase)))).Where(x => x.Name >= 0)
			.OrderBy(x => File.Exists(x.Entry.Binary) ? 0 : 1).ThenBy(x => x.Name).Select(x => x.Entry).FirstOrDefault();

	static string? FindInMods(Mo2Instance a_mo2, Profile a_profile, string a_file)
	{
		// (a ticked mod's copy before one in a mod that is switched off)
		foreach (var (mod, _) in a_profile.States().Where(s => s.Value != '*').OrderBy(s => s.Value == '+' ? 0 : 1)) {
			var d = a_mo2.ModDir(mod);
			if (!Directory.Exists(d)) {
				continue;
			}
			try {
				if (Files.Named(d, [a_file], 3, false).FirstOrDefault() is { } hit) {
					return hit;
				}
			} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
				// a mod that does not list holds nothing it can name
			}
		}
		return null;
	}

	// (a profile called "Main backup" gave names Mod Organizer reads as backup copies: a word after it makes them mods)
	public static string OutputName(string a_pattern, string a_output, string a_profile)
	{
		var name = a_pattern.Replace("{output}", a_output, StringComparison.OrdinalIgnoreCase).Replace("{profile}", a_profile, StringComparison.OrdinalIgnoreCase);
		return Setup.NeverAMod(name) ? name + IsAMod : name;
	}

	public const string IsAMod = " output";
	const string LandscapesOwn = "LandscapeFixer Output";

	public static Setup Make(string a_mo2Exe, string? a_instance, string a_profile, string a_name, string a_dataDir, string a_pattern = "{output} - {profile}")
	{
		var mo2 = Mo2Instance.Load(a_mo2Exe, a_instance);
		var profile = new Profile(mo2, a_profile, () => false);
		var states = profile.States();
		// what is looked for by its name is a mod, never one of the list's separators: with a separator "xLODGen Resources" in the
		// list, the xLODGen step switched that on, and the mod itself stayed off
		var mods = states.Keys.Where(k => !Mo2Changes.IsSeparator(k)).ToList();
		string Out(string a_o) => OutputName(a_pattern, a_o, a_profile);
		var scratch = Path.Combine(a_dataDir, "Scratch", a_name);
		var steps = new JsonArray();
		void Add(string a_key, bool a_on, JsonObject a_settings) => steps.Add(new JsonObject { ["step"] = a_key, ["on"] = a_on, ["settings"] = a_settings });
		var skse = ByBinary(mo2, "skse64_loader.exe")?.Title ?? "SKSE";

		// shader caches: every mod of the profile that ships a Community Shaders-type DLL
		var caches = new JsonArray();
		var plainTaken = false;
		foreach (var (mod, flag) in states.Where(s => s.Value != '*')) {
			var plugins = Path.Combine(mo2.ModDir(mod), "SKSE", "Plugins");
			if (Directory.Exists(plugins) && Directory.GetFiles(plugins, "*.dll").Any(f => InGame.IsShaderDll(Path.GetFileName(f)))) {
				// one cache mod per shader mod: the first ticked one gets the plain name, every other its shader mod's name added
				var plain = flag == '+' && !plainTaken;
				plainTaken |= plain;
				caches.Add(new JsonObject { ["shader_mod"] = mod, ["output_mod"] = plain ? Out("Shader Cache") : Out("Shader Cache") + " - " + mod });
			}
		}
		if (caches.Count > 0) {
			Add("shaders", true, new JsonObject { ["launch_executable"] = skse, ["caches"] = caches, ["deadline_min"] = 180 });
		}
		var dynDll = states.Any(s => s.Value == '+' && Directory.Exists(mo2.ModDir(s.Key)) && File.Exists(Path.Combine(mo2.ModDir(s.Key), "SKSE", "Plugins", "DynDOLOD.dll")));
		Add("cleansave", false, new JsonObject { ["launch_executable"] = skse, ["interior_cell"] = "QASmoke", ["wait_s"] = 60, ["dyndolod_wait_s"] = 30, ["dyndolod_off"] = dynDll, ["save"] = "" });
		if (ByBinary(mo2, "Synthesis.exe") is { } syn) {
			Add("synthesis", true, new JsonObject { ["executable"] = syn.Title, ["output_mod"] = Out("Synthesis"), ["deadline_min"] = 90 });
		}
		if (ByBinary(mo2, "LandscapeFixer.exe") is { } lf) {
			var o = new JsonObject { ["executable"] = lf.Title, ["image"] = Path.GetFileName(lf.Binary), ["output_mod"] = Out("LandscapeFixer Output"), ["deadline_min"] = 60 };
			// (the mod it builds into by itself, whatever the profile: one started by hand before is an old output here)
			if (!Out(LandscapesOwn).Equals(LandscapesOwn, StringComparison.OrdinalIgnoreCase)) o["replaces"] = new JsonArray(LandscapesOwn);
			Add("landscapefixer", true, o);
		}
		var dyn = ByBinary(mo2, "DynDOLODx64.exe", "DynDOLOD.exe");
		var tex = ByBinary(mo2, "TexGenx64.exe", "TexGen.exe");
		var lodOff = new JsonArray();
		if (dyn != null) lodOff.Add(Out("DynDOLOD Output"));
		if (tex != null) lodOff.Add(Out("TexGen Output"));
		if (ByBinary(mo2, "PGPatcher.exe") is { } pg) {
			Add("pgpatcher", true, new JsonObject { ["executable"] = pg.Title, ["args"] = "--autostart", ["output_mod"] = Out("PG Patch"), ["disable_during"] = lodOff.DeepClone(), ["deadline_min"] = 60 });
		}
		var acmos = ByBinary(mo2, "ACMOS Road Generator.exe");
		if (ByBinary(mo2, "xLODGenx64.exe", "xLODGen.exe") is { } xl) {
			var o = new JsonObject { ["executable"] = xl.Title, ["output_dir"] = Path.Combine(scratch, "Terrain LOD"), ["worldspaces"] = new JsonArray("all"), ["deadline_min"] = 120 };
			var res = mods.FirstOrDefault(k => k.StartsWith("xLODGen Resource", StringComparison.OrdinalIgnoreCase));
			if (res != null) o["enable_during"] = new JsonArray(res);
			if (acmos == null) o["output_mod"] = Out("xLODGen Output");
			Add("xlodgen", true, o);
			if (acmos != null) {
				Add("acmos", true, new JsonObject { ["executable"] = acmos.Title, ["reads"] = Path.Combine(scratch, "Terrain LOD"), ["then_move_to_mod"] = Out("xLODGen Output"), ["deadline_min"] = 60 });
			}
		}
		// (Mod Organizer's own list first: a big modlist is looked through only for a program it does not name)
		var ngio = ByBinary(mo2, "FasterNGIO.exe") is { } listed && File.Exists(listed.Binary) ? listed.Binary : FindInMods(mo2, profile, "FasterNGIO.exe");
		if (ngio != null || mods.Exists(k => k.Contains("Grass Cache", StringComparison.OrdinalIgnoreCase) || k.Contains("NGIO", StringComparison.OrdinalIgnoreCase))) {
			var o = new JsonObject { ["output_mod"] = Out("Grass Cache"), ["deadline_min"] = ngio != null ? 30 : 360, ["launch_executable"] = skse };
			o["by"] = ngio != null ? "fasterngio" : "game";
			if (ngio != null) o["fasterngio_exe"] = ngio;
			// the game route writes NGIO's flag into the game folder and starts the game up to 40 times: only on a player's choice
			Add("grass", ngio != null, o);
		}
		if (ByBinary(mo2, "TreeLODGen.exe") is { } tl) {
			Add("treelodgen", true, new JsonObject { ["exe"] = tl.Binary, ["output_mod"] = Out("TreeLODGen Output"),
				["dyndolod"] = dyn != null ? Path.GetDirectoryName(dyn.Binary) : null, ["deadline_min"] = 60 });
		}
		if (tex != null) {
			var root = Path.GetDirectoryName(tex.Binary)!;
			Add("texgen", true, new JsonObject { ["executable"] = tex.Title, ["output_dir"] = Path.Combine(root, "TexGen_Output"), ["output_mod"] = Out("TexGen Output"),
				["disable_during"] = lodOff.DeepClone(), ["deadline_min"] = 30 });
		}
		// AnvilLOD makes the LOD DynDOLOD makes: a profile runs one of the two. With both on the PC DynDOLOD's step is the one
		// switched on, and each step keeps the other's output off for good once it is the one that runs
		var anvil = ByBinary(mo2, "AnvilLOD.exe");
		if (dyn != null) {
			var root = Path.GetDirectoryName(dyn.Binary)!;
			var o = new JsonObject { ["executable"] = dyn.Title, ["output_dir"] = Path.Combine(root, "DynDOLOD_Output"), ["output_mod"] = Out("DynDOLOD Output"),
				["enable_during"] = tex != null ? new JsonArray(Out("TexGen Output")) : new JsonArray(), ["disable_during"] = new JsonArray(Out("DynDOLOD Output")),
				["worldspaces"] = new JsonArray("all"), ["deadline_min"] = 120 };
			if (anvil != null) o["replaces"] = new JsonArray(Out("AnvilLOD Output"));
			Add("dyndolod", true, o);
		}
		if (anvil != null) {
			var o = new JsonObject { ["exe"] = anvil.Binary, ["output_mod"] = Out("AnvilLOD Output"), ["deadline_min"] = 60 };
			if (dyn != null) {
				o["dyndolod"] = Path.GetDirectoryName(dyn.Binary);
				o["replaces"] = new JsonArray(Out("DynDOLOD Output"));
			}
			// AnvilLOD reads DynDOLOD's rule files: without a DynDOLOD on Mod Organizer's list its folder is not known, and the
			// step stays off until it is set in Settings (switched on, every start of the setup stopped on it); with DynDOLOD
			// there, DynDOLOD's step is the one switched on
			Add("anvillod", false, o);
		}
		// EasyLod is no entry of Mod Organizer's list: its program comes inside its Mod Organizer plugin, and it builds into the one mod
		// that plugin looks after. It makes the LOD all the others make: with one of those on the PC its step stays off until it is picked
		if (EasyLod.Program(mo2) is { } easy) {
			var its = EasyLod.Output(mo2);
			var others = new JsonArray();
			foreach (var (there, output) in new[] { (dyn, "DynDOLOD Output"), (tex, "TexGen Output"), (anvil, "AnvilLOD Output"), (ByBinary(mo2, "xLODGenx64.exe", "xLODGen.exe"), "xLODGen Output"),
				         (ByBinary(mo2, "TreeLODGen.exe"), "TreeLODGen Output") }) {
				if (there != null) others.Add(Out(output));
			}
			foreach (var step in steps.OfType<JsonObject>().Where(s => Setup.Str(s, "step") is "dyndolod" or "anvillod")) {
				var set = (JsonObject)step["settings"]!;
				set["replaces"] = new JsonArray([.. (set["replaces"] as JsonArray ?? []).Select(r => r!.DeepClone()), JsonValue.Create(its)]);
			}
			var o = new JsonObject { ["exe"] = easy, ["output_mod"] = its, ["deadline_min"] = 120 };
			if (others.Count > 0) o["replaces"] = others;
			Add("easylod", others.Count == 0, o);
			// (off with the other LOD before the first tool, whoever builds it: left on, its plugin would build it for half a load order
			// at every start of the game during the run)
			lodOff.Add(its);
		}
		// Pandora and Nemesis make the same behaviour files: a profile runs one of the two. With both on the PC Pandora's step is the
		// one switched on, and each keeps the other's output off for good once it is the one that runs
		var pan = ByBinary(mo2, "Pandora Behaviour Engine+.exe", "Pandora Behaviour Engine.exe");
		var nem = ByBinary(mo2, "Nemesis Unlimited Behavior Engine.exe");
		// the one switched on is one whose program is there: an entry Mod Organizer still lists after its program was taken away
		// never switches off the other
		var panThere = pan != null && File.Exists(pan.Binary);
		var nemThere = nem != null && File.Exists(nem.Binary);
		if (pan != null) {
			var o = new JsonObject { ["executable"] = pan.Title, ["args"] = "--auto_run --auto_close", ["output_dir"] = Path.Combine(scratch, "Pandora"),
				["output_mod"] = Out("Pandora Output"), ["deadline_min"] = 20 };
			if (nem != null) o["replaces"] = new JsonArray(Out("Nemesis Output"));
			Add("pandora", panThere || !nemThere, o);
		}
		if (nem != null) {
			var o = new JsonObject { ["executable"] = nem.Title, ["output_mod"] = Out("Nemesis Output"), ["deadline_min"] = 30 };
			if (pan != null) o["replaces"] = new JsonArray(Out("Pandora Output"));
			Add("nemesis", pan == null || nemThere && !panThere, o);
		}
		Add("playsave", false, new JsonObject { ["launch_executable"] = skse });

		// An output of the same tool from before this setup, by the plain name the pattern is filled with (a modlist brings them so): left on, every tool of a run
		// would read it. Told by that name and by what is in it. Any other mod that holds such files is the player's to judge, and the check names it
		foreach (var (step, plain) in new[] { ("synthesis", "Synthesis"), ("pgpatcher", "PG Patch"), ("xlodgen", "xLODGen Output"), ("acmos", "xLODGen Output"), ("grass", "Grass Cache"),
			         ("treelodgen", "TreeLODGen Output"), ("texgen", "TexGen Output"), ("dyndolod", "DynDOLOD Output") }) {
			if (steps.OfType<JsonObject>().FirstOrDefault(s => Setup.Str(s, "step") == step)?["settings"] is JsonObject set && new StepSettings(set).OutputMod is { } own &&
			    !own.Equals(plain, StringComparison.OrdinalIgnoreCase) && states.FirstOrDefault(s => s.Value == '+' && s.Key.Equals(plain, StringComparison.OrdinalIgnoreCase)).Key is { } older &&
			    Duplicates.Holds(mo2.ModDir(older), step == "acmos" ? "xlodgen" : step) != null) {
				set["replaces"] = new JsonArray([.. (set["replaces"] as JsonArray ?? []).Select(r => r!.DeepClone()), JsonValue.Create(older)]);
			}
		}

		var root2 = new JsonObject {
			["schema"] = Setup.Schema,
			["name"] = a_name,
			["mo2"] = new JsonObject { ["exe"] = Path.GetFullPath(a_mo2Exe), ["instance"] = a_instance ?? Path.GetDirectoryName(mo2.IniPath), ["profile"] = a_profile },
			["backups"] = Path.Combine(a_dataDir, "Backups"),
			["scratch"] = Path.Combine(a_dataDir, "Scratch"),
			["outputPattern"] = a_pattern,
			["shaderRebuild"] = "whenChanged",
			["idleMinutes"] = 2,
			["gameFolderWrites"] = false,
			["alerts"] = new JsonObject { ["notification"] = true, ["sound"] = true, ["flash"] = false },
			["lodOutputs"] = lodOff,
			["placeAfter"] = new JsonObject { ["DynDOLOD.esm"] = "PGPatcher.esp" },
			["placement"] = new JsonArray(new JsonArray("PGPatcher.esp", "last_master"), new JsonArray("DynDOLOD.esm", "after:PGPatcher.esp"),
				new JsonArray("DynDOLOD.esp", "end"), new JsonArray("Occlusion.esp", "end")),
			["beforeRun"] = new JsonArray(),
			["afterRun"] = new JsonArray(),
			["steps"] = steps,
		};
		var made = Setup.FromJson(root2, Path.Combine(a_dataDir, "Setups", a_name + ".json"));
		// (where the tool's preset says it writes: the check refuses a step that takes its output from anywhere else)
		foreach (var s in made.Steps.Where(s => s.Key is "texgen" or "dyndolod")) {
			try {
				if (DynDolodFamily.WritesInto(made, mo2, profile, s.Key, new StepSettings(s.Settings)) is { } into) {
					s.Settings["output_dir"] = into;
				}
			} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
				// (a preset that is held right now: the folder beside the program stands, and the check looks again)
			}
		}
		return made;
	}
}
