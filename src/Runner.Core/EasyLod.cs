// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
using System.Text.RegularExpressions;

namespace ToolRunner;

// EasyLod (its files call it lodlite): a program that builds object, tree and terrain LOD straight from Mod Organizer's profile, a
// plugin of Mod Organizer's that starts it before every start of the game, and a mod for the game that shows what it built. Read in
// its source (0.7.2-alpha: mo2/lodlite/__init__.py, src/cli/World.cpp, src/lod/LodOutput.cpp) and run.
public static class EasyLod
{
	const string Plugin = "lodlite";
	public const string ProgramFile = "lodlite_cli.exe";

	// the mod its plugin builds into unless its settings name another, and the setting's name
	public const string UsualOutput = "lodlite - Output";
	const string OutputSetting = "output_mod";

	static string Folder(Mo2Instance a_mo2) => Path.Combine(Path.GetDirectoryName(a_mo2.Exe)!, "plugins", Plugin);

	// its program, which comes inside its Mod Organizer plugin (null: it is not installed)
	public static string? Program(Mo2Instance a_mo2) => Path.Combine(Folder(a_mo2), ProgramFile) is var exe && File.Exists(exe) ? exe : null;

	// The program a step starts: the setup's, or where that one is gone the one in this Mod Organizer's plugin, which is the same (Mod
	// Organizer was moved, its drive got another letter, the setup came from another PC). Null: there is neither
	public static string? Program(Mo2Instance a_mo2, string? a_set) => a_set is { Length: > 0 } && File.Exists(a_set) ? a_set : Program(a_mo2);

	// its plugin is there and not switched off in Mod Organizer: it looks at the LOD before every start of the game
	public static bool Watches(Mo2Instance a_mo2) => File.Exists(Path.Combine(Folder(a_mo2), "__init__.py")) && a_mo2.PluginOn(Plugin);

	// the one mod its plugin builds into, whatever the profile
	public static string Output(Mo2Instance a_mo2) => a_mo2.PluginSetting(Plugin, OutputSetting) is { Length: > 0 } named ? named : UsualOutput;

	// the version its plugin gives itself ("": not known) - its program carries none
	public static string Version(Mo2Instance a_mo2)
	{
		try {
			return Path.Combine(Folder(a_mo2), "__init__.py") is var file && File.Exists(file) &&
			       Regex.Match(Files.ReadSharedText(file), @"VersionInfo\((\d+),\s*(\d+),\s*(\d+)") is { Success: true } m ? $"{m.Groups[1].Value}.{m.Groups[2].Value}.{m.Groups[3].Value}" : "";
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			return "";
		}
	}

	// What it is started with: word for word what its plugin gives it. It keeps what a build was made from beside the build, and one
	// thing given another way (the folder it looks in for Mod Organizer's settings, the ini, the land's colors) is another build to it:
	// the plugin would then build all of it a second time at the next start of the game
	public static List<string> Arguments(Mo2Instance a_mo2, Profile a_profile, string a_out)
	{
		var args = new List<string> { "world", "--instance", a_mo2.BaseDir, "--profile", a_profile.Name, "--out", a_out, "--world", "all", "--mods", a_mo2.ModsDir,
			"--overwrite", a_mo2.OverwriteDir, "--profile-dir", a_profile.Dir, "--game", a_mo2.GameDir, "--data", Path.Combine(a_mo2.GameDir, "Data"),
			"--skyrim-ini", Path.Combine(QuietGame.IniFolder(a_profile), "Skyrim.ini") };
		if (a_mo2.PluginSetting(Plugin, "terrain_vertex_colors") is { } colors && colors.Trim().ToLowerInvariant() is "0" or "false" or "no" or "off") {
			args.AddRange(["--terrain-vertex-colors", "0"]);
		}
		return args;
	}

	// a folder it built into before: what it holds is what the next build goes on from
	public static bool IsItsOutput(string a_dir) => File.Exists(Path.Combine(a_dir, Plugin, "output")) || File.Exists(Path.Combine(a_dir, Plugin, "worlds"));

	// How a run of it went, by what it printed. Worlds: how many it looked at (null: it never came to its last line); Built: how many of
	// them it built, the rest being as they were; Failed: textures and trees it could not make; Error: its own words for why it stopped
	public sealed record Outcome(int? Worlds, int Built, int Failed, string? Error);

	public static Outcome Read(IEnumerable<string> a_lines)
	{
		int? worlds = null;
		var (built, failed) = (0, 0);
		string? error = null;
		foreach (var line in a_lines) {
			if (line.StartsWith("--- ", StringComparison.Ordinal)) {
				++built;
			} else if (line.StartsWith("error: ", StringComparison.Ordinal)) {
				error = line["error: ".Length..].Trim();
			} else if (Regex.Match(line, @"^(\d+) worlds, \d+ not found; ") is { Success: true } end) {
				worlds = int.TryParse(end.Groups[1].Value, InvariantCulture, out var n) ? n : null;
			} else if (Regex.Match(line, @"^(?:PBR albedo LOD copies|stitched LOD textures|tiling LOD textures.*?|tree impostors): .*?\b(\d+) failed\b") is { Success: true } some) {
				failed += int.TryParse(some.Groups[1].Value, InvariantCulture, out var n) ? n : 0;
			}
		}
		return new(worlds, built, failed, error);
	}

	// ---- its plugin's windows, between a request and the start of the game (their titles are English whatever Mod Organizer speaks)
	// what the log and this program's window say while it works
	public const string Busy = Doings.EasyLodBusy;
	const string AsksTitle = "lodlite", TellsTitle = "lodlite preflight";

	// The button to press on a box of its plugin's (null: the box is not one of them). It asks one thing, whether the game is to start
	// although its LOD could not be brought up to date: yes, a game the run starts is there for something else - but not after a Stop
	// (a_calledOff). The rest it only tells
	public static string? Answer(string a_title, string a_text, bool a_calledOff = false) =>
		a_title == TellsTitle ? "OK" : a_title != AsksTitle ? null : a_text.Contains("Start the game anyway?", StringComparison.Ordinal) ? a_calledOff ? "No" : "Yes" : "OK";
}
