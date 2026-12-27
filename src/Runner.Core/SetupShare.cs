// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace ToolRunner;

// Shareable setups: a copy of a setup another player can import - its steps, their order and their options
// kept, everything that belongs to this PC taken out: the Mod Organizer it points at, the backup folder, every value that holds a
// path of this PC, and the commands it runs before and after a run (a shared file must never run something on another PC). The
// player's Windows and PC names are masked in what is left. The copy says what the importing player sets themselves.
public static partial class SetupShare
{
	// a drive path (C:\... or a bare C:), a UNC path (\\server\... or //server/...), a %VARIABLE% path (%ProgramFiles(x86)% too) or a
	// home path (~\...), anywhere in a value - a web address (https://...) is none. And what Windows follows without a drive in
	// front of it: from the drive's root (\Users\..., /Users/...), from the folder a drive stands in (C:tool), and up out of a
	// folder (..\)
	[GeneratedRegex(@"(?i)(\b[a-z]:([\\/]|$|\s)|\\\\[^\\\s]+\\|(^|[\s""'=])//[^/\s]+/|%[a-z0-9_()]+%[\\/]|(^|\s|"")~[\\/]|(^|[\s""'=:])\\[^\\\s""]|^\s*/[^/\s]+/|^\s*[a-z]:[^\s]|(^|[\s""'=:\\/])\.\.([\\/]|$))")]
	private static partial Regex PathLike();

	public static bool HoldsPath(string a_value) => PathLike().IsMatch(a_value);

	public sealed record Result(JsonObject Setup, List<string> Removed);

	public static Result Share(Setup a_setup, string a_version, List<(string Name, string Mask)>? a_names = null)
	{
		var root = (JsonObject)a_setup.Root.DeepClone();
		var removed = new List<string>();
		if (root["mo2"] is JsonObject mo2) {
			if (mo2.ContainsKey("exe")) {
				mo2["exe"] = "";
				removed.Add(Shares.Mo2);
			}
			if (mo2.Remove("instance")) {
				removed.Add(Shares.Mo2Instance);
			}
		}
		if (root.Remove("backups")) {
			removed.Add(Shares.Backups);
		}
		foreach (var key in new[] { "beforeRun", "afterRun" }) {
			if (Setup.List(root, key).Count > 0) {
				removed.Add(key == "beforeRun" ? Shares.CommandsBefore : Shares.CommandsAfter);
			}
			root.Remove(key);
		}
		var before = removed.Count;
		Scrub(root, "", removed);
		NameSteps(root, removed, before);
		// a PGPatcher settings set is a file beside the setup, not in it: the other player makes their own of that name
		foreach (var set in a_setup.Steps.Where(s => s.Key == "pgpatcher").Select(s => new StepSettings(s.Settings).Str("settings")).OfType<string>()
			         .Where(s => s.Trim() != "").Distinct(StringComparer.OrdinalIgnoreCase)) {
			removed.Add(Reasons.Of(Shares.PgSettings, set));
		}
		// the player's names masked in the values only - a key is the setup's own wording, and a name equal to one ("Steps") must
		// not rename it; nor is a step's own key a name
		var names = a_names ?? BugReport.Names();
		MaskValues(root, names);
		root["shared"] = new JsonObject {
			["by"] = $"{Brand.Name} {a_version}",
			["on"] = DateTime.Now.ToString("yyyy-MM-dd", InvariantCulture),
			["setYourself"] = new JsonArray(removed.Select(r => (JsonNode)JsonValue.Create(BugReport.Mask(r, names))!).ToArray()),
		};
		return new Result(root, removed);
	}

	static void MaskValues(JsonNode? a_node, List<(string Name, string Mask)> a_names)
	{
		switch (a_node) {
		case JsonObject o:
			foreach (var (key, value) in o.ToList()) {
				if (value is JsonValue v && v.TryGetValue<string>(out var s)) {
					if (key != "step") {
						o[key] = BugReport.Mask(s, a_names);
					}
				} else {
					MaskValues(value, a_names);
				}
			}
			break;
		case JsonArray a:
			for (var i = 0; i < a.Count; ++i) {
				if (a[i] is JsonValue v && v.TryGetValue<string>(out var s)) {
					a[i] = BugReport.Mask(s, a_names);
				} else {
					MaskValues(a[i], a_names);
				}
			}
			break;
		}
	}

	// A setup brought in from elsewhere keeps no path of the PC it came from: a folder a step empties into the run's backup, a
	// file it writes over, a program it starts - each named there is the other PC's, and on this one it can be any folder of
	// the player's. Taken out as the sharing side takes them out; returns what went, in words
	public static List<string> TakeOutPaths(JsonObject a_root)
	{
		var removed = new List<string>();
		Scrub(a_root, "", removed, Shares.PathThere);
		NameSteps(a_root, removed, 0);
		return removed;
	}

	// what went from a step's settings, by the step's name: "steps[1].settings.preset" tells nobody which tool to look at
	static void NameSteps(JsonObject a_root, List<string> a_removed, int a_from)
	{
		var steps = a_root["steps"] as JsonArray;
		for (var i = a_from; i < a_removed.Count; ++i) {
			a_removed[i] = InStep().Replace(a_removed[i], m => int.TryParse(m.Groups[1].Value, InvariantCulture, out var n) && n < steps?.Count && steps[n] is JsonObject step && Setup.Str(step, "step") is { } key
				? $"({StepCatalog.Name(key)}: " : m.Value);
		}
	}

	[GeneratedRegex(@"\(steps\[(\d+)\]\.(?:settings\.)?")]
	private static partial Regex InStep();

	// every string value that holds a path of this PC is taken out (a list keeps its other items); what went is named
	static void Scrub(JsonNode a_node, string a_where, List<string> a_removed, string a_whose = Shares.PathHere)
	{
		switch (a_node) {
		case JsonObject o:
			foreach (var (key, value) in o.ToList()) {
				var where = a_where == "" ? key : a_where + "." + key;
				if (value is JsonValue v && v.TryGetValue<string>(out var s) && HoldsPath(s)) {
					o.Remove(key);
					a_removed.Add(Reasons.Of(a_whose, where));
				} else if (value != null) {
					Scrub(value, where, a_removed, a_whose);
				}
			}
			break;
		case JsonArray a:
			for (var i = a.Count - 1; i >= 0; --i) {
				if (a[i] is JsonValue v && v.TryGetValue<string>(out var s) && HoldsPath(s)) {
					a.RemoveAt(i);
					a_removed.Add(Reasons.Of(a_whose, $"{a_where}[{i}]"));
				} else if (a[i] is { } child) {
					Scrub(child, a_where + $"[{i}]", a_removed, a_whose);
				}
			}
			break;
		}
	}

	// writes the shared copy into a_outDir as "<name> (shared).json" - the name masked as the copy is, and never over the setup
	// itself (a setup already named "... (shared)" shared into its own folder); returns its path and what was taken out
	public static (string File, List<string> Removed) Write(Setup a_setup, string a_outDir, string a_version, List<(string Name, string Mask)>? a_names = null)
	{
		var names = a_names ?? BugReport.Names();
		var r = Share(a_setup, a_version, names);
		Directory.CreateDirectory(a_outDir);
		var name = string.Concat(BugReport.Mask(a_setup.Name, names).Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '-' : c)).Trim();
		name = name == "" ? "setup" : name;
		var file = Path.Combine(a_outDir, $"{name} (shared).json");
		if (a_setup.File != "" && Files.SamePath(file, a_setup.File)) {
			file = Path.Combine(a_outDir, $"{name} (shared copy).json");
		}
		Files.WriteAtomic(file, Setup.TextOf(r.Setup));
		return (file, r.Removed);
	}

	// the Mod Organizer and the profile a setup that is brought in is made for
	public sealed record ForProfile(string Mo2Exe, string Instance, string Profile);

	// the settings that name an output mod of a run (its own, or another step's that is switched for it)
	static readonly string[] OutputKeys = ["output_mod", "then_move_to_mod", "replaces", "enable_during", "disable_during"];

	// Every output mod name the setup made from its pattern and the profile it was made for ("{output} - {profile}":
	// "TexGen Output - Their Profile") becomes that output's name for a_profile; a name that is not of that shape - a mod of
	// the player's - stays. Each profile keeps outputs of its own that way, as a new setup's do. Returns how many changed
	static int NameOutputsFor(Setup a_setup, string a_profile)
	{
		var pattern = Setup.Str(a_setup.Root, "outputPattern") ?? "{output} - {profile}";
		var (old, at) = (a_setup.Profile, pattern.IndexOf("{output}", StringComparison.OrdinalIgnoreCase));
		if (old == "" || at < 0 || !pattern.Contains("{profile}", StringComparison.OrdinalIgnoreCase) || string.Equals(old, a_profile, StringComparison.OrdinalIgnoreCase)) {
			return 0;
		}
		var before = pattern[..at].Replace("{profile}", old, StringComparison.OrdinalIgnoreCase);
		var after = pattern[(at + "{output}".Length)..].Replace("{profile}", old, StringComparison.OrdinalIgnoreCase);
		// (a name that would have ended in "backup" was given a word after it: SetupMaker.OutputName)
		string? Named(string a_name) => NamedBare(a_name.EndsWith(SetupMaker.IsAMod, StringComparison.Ordinal) && Setup.NeverAMod(a_name[..^SetupMaker.IsAMod.Length]) ? a_name[..^SetupMaker.IsAMod.Length] : a_name);
		string? NamedBare(string a_name) =>
			a_name.Length > before.Length + after.Length && a_name.StartsWith(before, StringComparison.OrdinalIgnoreCase) && a_name.EndsWith(after, StringComparison.OrdinalIgnoreCase)
				? SetupMaker.OutputName(pattern, a_name[before.Length..^after.Length], a_profile) : null;
		int In(JsonArray a_list)
		{
			var n = 0;
			for (var i = 0; i < a_list.Count; ++i) {
				if (a_list[i] is JsonValue v && v.TryGetValue<string>(out var name) && Named(name) is { } to) {
					a_list[i] = to;
					++n;
				}
			}
			return n;
		}
		int Under(JsonNode? a_node)
		{
			var n = 0;
			if (a_node is JsonArray list) {
				n += list.Sum(Under);
			} else if (a_node is JsonObject o) {
				foreach (var (key, value) in o.ToList()) {
					if (!OutputKeys.Contains(key)) {
						n += Under(value);
					} else if (value is JsonArray many) {
						n += In(many);
					} else if (value is JsonValue v && v.TryGetValue<string>(out var name) && Named(name) is { } to) {
						o[key] = to;
						++n;
					}
				}
			}
			return n;
		}
		// (lodOutputs is read as a list or as one name, as Setup.List reads it: either form is named after the profile)
		var lodOutputs = 0;
		if (a_setup.Root["lodOutputs"] is JsonArray lod) {
			lodOutputs = In(lod);
		} else if (a_setup.Root["lodOutputs"] is JsonValue one && one.TryGetValue<string>(out var single) && Named(single) is { } renamed) {
			a_setup.Root["lodOutputs"] = renamed;
			lodOutputs = 1;
		}
		return a_setup.Steps.Sum(s => Under(s.Settings)) + lodOutputs;
	}

	// what a new setup works out for this PC, a step at a time: the folders a step works in, the programs that are no entry of Mod Organizer's list
	static readonly string[] OfThisPc = ["output_dir", "reads", "exe", "fasterngio_exe", "dyndolod"];
	static readonly string[] EntryKeys = ["executable", "launch_executable"];

	// The other PC's folders and programs went, and its names for Mod Organizer's entries need not be the names here: each step gets
	// what a new setup would have given it, or the start stops on one step after another. Returns the settings it set.
	// a_out: what was taken out (an entry named like a program file, "DynDOLODx64.exe", went as a program)
	static List<(string Step, string Key)> SetForThisPc(Setup a_setup, ForProfile a_for, string a_data, List<string> a_out)
	{
		var set = new List<(string, string)>();
		Setup here;
		Mo2Instance mo2;
		try {
			mo2 = Mo2Instance.Load(a_for.Mo2Exe, a_for.Instance);
			here = SetupMaker.Make(a_for.Mo2Exe, a_for.Instance, a_for.Profile, a_setup.Name, a_data);
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or InvalidDataException or InvalidOperationException) {
			// (one that does not read: the check before a run says so, and names what is not set)
			return set;
		}
		foreach (var s in a_setup.Steps) {
			if (here.StepSettings(s.Key) is not { } its) {
				continue;
			}
			foreach (var key in OfThisPc.Where(k => Setup.Str(s.Settings, k) == null && (k != "fasterngio_exe" || Steps.GrassStep.ByFasterNgio(new StepSettings(s.Settings))))
				         .Concat(EntryKeys.Where(k => Setup.Str(s.Settings, k) is { } title ? mo2.Executable(title) == null : a_out.Contains(Reasons.Of(Shares.ProgramStarted, StepCatalog.Name(s.Key), k))))) {
				if (Setup.Str(its, key) is { Length: > 0 } value) {
					s.Settings[key] = value;
					set.Add((s.Key, key));
				}
			}
		}
		return set;
	}

	// What bringing a setup in came to. File: where it was written (null: it was not brought in); Lines: what to tell the
	// player; NoName: the name it was to take is no setup's name; NotASetup: the file itself is no setup that can be brought in
	// (what was named is wrong, not something found on this PC - the command line tells the two apart by its exit code)
	public sealed record Brought(string? File, List<string> Lines, bool NoName = false, bool NotASetup = false);

	// The name a setup from elsewhere is kept under. It becomes a file name in the Setups folder and the name of its run
	// folders: no folder parts, no characters Windows refuses, no dot or space at its end (Windows drops those from a folder's
	// name). What is left passes the test a setup's name must pass before a run; null when nothing plain is left
	public static string? PlainNameOf(string a_given)
	{
		var name = string.Concat(Path.GetFileName(a_given).Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '-' : c)).Trim().TrimEnd('.', ' ');
		return Setup.PlainName(name) ? name : null;
	}

	// A setup file from elsewhere written into a_setups under a_name (its own name when none is given, its file's when that
	// is no name), with everything taken out that would start something on this PC: its commands, every program it names,
	// every path of the PC it came from, every add-on approval. a_freeName: a name that is taken gets a number after it
	// ("Name (2)") - the window, which asks for no name; else that is said and nothing is written. a_data: the program's
	// data folder - the setup's backups and scratch are kept in it, where a new setup keeps them (the other PC's folders
	// were taken out, and without a backup folder no run of it starts). a_for: the Mod Organizer and profile the player
	// picked for it - the setup is made for them, its outputs are named after that profile, and its steps get this PC's folders
	public static Brought BringIn(string a_file, string? a_name, string a_setups, bool a_freeName = false, string? a_data = null, ForProfile? a_for = null)
	{
		var s = Setup.Load(Path.GetFullPath(a_file));
		if (s.Root["steps"] is not JsonArray || s.Root["mo2"] is not JsonObject) {
			return new(null, [Reasons.Of(Shares.NoSetup, a_file)], NotASetup: true);
		}
		if ((PlainNameOf(a_name ?? s.Name) ?? (a_name == null ? PlainNameOf(Path.GetFileNameWithoutExtension(a_file)) : null)) is not { } given) {
			return new(null, [Shares.NoName], true);
		}
		// the name's check and the write as one: the data's write lock, which every setup save holds (in every copy of the
		// program, the command line's included), is held from here until the setup is written - two imports of one name never
		// both find it free
		using var writes = DataFolder.HoldWrites();
		// (a move of the data that was waited for: nothing is written where it stood)
		if (a_data != null && DataFolder.WhyNotWritable(a_data) is { } gone) {
			throw new IOException(gone);
		}
		var name = given;
		var dst = Path.Combine(a_setups, name + ".json");
		for (var n = 2; a_freeName && (File.Exists(dst) || Setup.IsStore(dst)); ++n) {
			name = $"{given} ({n.ToString(InvariantCulture)})";
			dst = Path.Combine(a_setups, name + ".json");
		}
		// (the program keeps files of its own beside the setups: a setup under one of their names is never listed, and would be
		// written over when a step next finishes)
		if (Setup.IsStore(dst)) {
			return new(null, [Reasons.Of(Shares.OursName, name)], true);
		}
		if (File.Exists(dst)) {
			return new(null, [Reasons.Of(Shares.NameThere, dst)]);
		}
		s.Root["name"] = name;
		// a file from elsewhere: what it gives as a mod's name must be one, and it brings no command of its own to run here
		var wrong = s.ModNames().Where(m => !Setup.PlainName(m.Name)).Select(m => $"{m.Where}: {m.Name}").Distinct().ToList();
		if (wrong.Count > 0) {
			return new(null, [Reasons.Of(Shares.NoModNames, string.Join("; ", wrong.Take(8)))], NotASetup: true);
		}
		var commands = s.TakeOutCommands();
		var programs = s.TakeOutWhatStartsPrograms();
		programs.AddRange(TakeOutPaths(s.Root));
		if (a_data != null) {
			s.Root["backups"] = Path.Combine(a_data, "Backups");
			s.Root["scratch"] = Path.Combine(a_data, "Scratch");
		}
		var (was, renamed) = (s.Profile, 0);
		List<(string Step, string Key)> set = [];
		if (a_for != null) {
			renamed = NameOutputsFor(s, a_for.Profile);
			s.Root["mo2"] = new JsonObject { ["exe"] = a_for.Mo2Exe, ["instance"] = a_for.Instance, ["profile"] = a_for.Profile };
			programs.RemoveAll(p => p == Shares.Mo2Started || p == Reasons.Of(Shares.PathThere, "mo2.instance"));
			if (a_data != null) {
				set = SetForThisPc(s, a_for, a_data, programs);
			}
		}
		// (nor is the name a tool runs under anything to set: without one it is the name of the step's program)
		programs.RemoveAll(p => s.Steps.Any(x => p == Reasons.Of(Shares.ProgramStarted, StepCatalog.Name(x.Key), "image")));
		// (what is set again is nothing the player has to set)
		programs.RemoveAll(p => a_data != null && (p == Reasons.Of(Shares.PathThere, "backups") || p == Reasons.Of(Shares.PathThere, "scratch")) ||
			set.Exists(x => p == Reasons.Of(Shares.PathThere, $"{StepCatalog.Name(x.Step)}: {x.Key}") || p == Reasons.Of(Shares.ProgramStarted, StepCatalog.Name(x.Step), x.Key)));
		Directory.CreateDirectory(a_setups);
		s.Save(dst);
		var lines = new List<string> { Reasons.Of(Shares.Written, dst) };
		if (a_for != null) {
			lines.Add(Reasons.Of(Shares.RunsHere, a_for.Mo2Exe, a_for.Profile));
		}
		if (renamed > 0) {
			lines.Add(Reasons.Of(Shares.Renamed, renamed, was, a_for!.Profile));
		}
		if (set.Count > 0) {
			lines.Add(Reasons.Of(Shares.SetHere, set.Count));
		}
		if (a_data != null) {
			lines.Add(Reasons.Of(Shares.KeptIn, a_data));
		}
		if (commands > 0) {
			lines.Add(Reasons.Of(Shares.CommandsOut, commands));
		}
		if (programs.Count > 0) {
			// a setup from elsewhere starts no program the player did not point it at, and allows no add-on for them
			lines.Add(Reasons.Of(Shares.TakenOut, Shares.Together(programs)));
		}
		return new(dst, lines);
	}
}
