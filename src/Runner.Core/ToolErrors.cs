// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
namespace ToolRunner;

// A tool's known error turned into what it means and what to do, with the tool's own help page. Read off each tool's own
// documentation:
// sheson's tools (TexGen, DynDOLOD, xLODGen, TreeLODGen) list their exceptions at dyndolod.info/Messages/Exceptions and their
// memory advice in dyndolod.info/FAQ ("High memory usage / Out of memory"); Synthesis keeps its questions in its GitHub
// Discussions; EasyLod's are read in its source. Only what a page names is here; anything else keeps the tool's own words.
public static class ToolErrors
{
	public sealed record Explanation(string What, string Todo, string? Help);

	sealed record Known(string[] Steps, string[] Any, Explanation Says);

	const string Exceptions = "https://dyndolod.info/Messages/Exceptions";
	const string EasyLodPage = "https://github.com/YoucefNabil/lodlite";
	static readonly string[] Sheson = ["texgen", "dyndolod", "xlodgen", "treelodgen"];

	static readonly Known[] Table = [
		new(Sheson, ["Out of memory", "EOutOfMemory"], new("The tool ran out of memory.",
			"Use its x64 version and let Windows manage the page file, close other programs, and run it again. TexGen and DynDOLOD also take the -memory argument and TextureCache=10 in their INI (their FAQ explains both).",
			"https://dyndolod.info/FAQ")),
		new(Sheson, ["Access violation"], new("The tool crashed (an access violation).",
			"Use its newest version. Broken plugins or assets, low memory, unstable hardware or an antivirus can cause it: clean and error-check the plugins with xEdit, then run it again.",
			Exceptions)),
		new(Sheson, ["Can not create path", "The system cannot find the path specified"], new("The tool could not write its files.",
			"Let it write past Windows' protection and the antivirus, close programs that may hold its files, keep its output path short, and run it again.",
			Exceptions)),
		new(Sheson, ["can not be mapped to file FileID"], new("The load order is not settled.",
			"Finish the load order (sort it, no missing masters), clean and error-check the plugins with xEdit, then run it again.",
			Exceptions)),
		new(Sheson, ["Error reading grass", "Unknown grass data file format"], new("A grass cache file is broken.",
			"Delete that grass cache file in Data\\Grass (or in its mod) and make the grass cache again with the grass step.",
			Exceptions)),
		new(Sheson, ["Plugin limit", "too many plugins"], new("There are more plugins than the game and the tool can load.",
			"Untick plugins that are not needed, or make small ones light (ESL), until the count is under the limit.",
			"https://dyndolod.info/Messages/Plugin-Limit")),
		// (their author's pages: what each message means and what mends it)
		new(["texgen", "dyndolod"], ["Wrong papyrus scripts found"], new("The game scripts of DynDOLOD DLL are not the ones the game would load.",
			"Let the mod DynDOLOD DLL NG win over DynDOLOD Resources SE (place it lower in Mod Organizer's left pane), see that no other mod overwrites its scripts, then run again from this step.",
			"https://dyndolod.info/Help/DynDOLOD-DLL")),
		new(["texgen", "dyndolod"], ["OpenGL version too low"], new("The tool cannot draw with the graphics driver Windows uses.",
			"Install the newest driver from the graphics card's maker (the plain one of Windows cannot draw what the tool needs), restart the PC, then run again from this step.",
			"https://dyndolod.info/Messages/OpenGL")),
		new(Sheson, ["unresolved Form ID"], new("A plugin points at a record that is not there.",
			"Check the plugin the message names in xEdit (right-click it, Check for Errors). Update its mod, fix the error or leave the plugin out for good, then run again from this step.",
			"https://dyndolod.info/Messages/Unresolved-Form-ID")),
		new(["dyndolod"], ["LODGen failed to generate object LOD"], new("LODGen, which builds the objects' LOD for DynDOLOD, stopped on an error.",
			"Open the LODGen log of the world the message names (in the Logs folder beside DynDOLOD's program): its last lines name what it stopped at, most often a broken model of one mod. Install that mod again or leave it out, then run again from this step.",
			"https://dyndolod.info/Messages/LODGen-Failed-To-Generate-Object-LOD")),
		new(Sheson, ["Could not find ini"], new("The tool found no INI files of the game.",
			"Start the game's launcher once, so that the game's INI files are made, and close it again. Then run again from this step.",
			"https://dyndolod.info/Messages/INI-Files")),
		new(["synthesis"], ["Blocking Error"], new("A patcher in Synthesis could not run.",
			"Open Synthesis, read that patcher's error, then update it or switch it off, and run the step again.",
			"https://github.com/Mutagen-Modding/Synthesis/discussions")),
		// (read in its source: Gpu.cpp and LodOutput.cpp)
		new(["easylod"], ["D3D11CreateDevice failed"], new("EasyLod draws its trees and packs its textures on the graphics card, and Windows gave it none it can use.",
			"Update the graphics card's driver, restart the PC and run again from this step. EasyLod needs a card with DirectX 11.",
			EasyLodPage)),
		new(["easylod"], ["holds other files and no lodlite output"], new("EasyLod builds only into an empty mod or one it built into before, and the step's output mod is another one.",
			"Open Settings > Steps > EasyLod and name a separate mod as the output mod (\"lodlite - Output\" is the one its plugin uses).",
			EasyLodPage)),
		new([], ["missing master", "requires master", "masters missing", "missing masters"], new("A plugin needs a master plugin that is not loaded.",
			"Install and tick the missing master in Mod Organizer, or untick the plugin that needs it, then run the step again.",
			null)),
	];

	public static IEnumerable<string> Advice => Table.Select(k => k.Says.Todo);

	// what a step's failure text means (any letter case), or null when no tool page names it
	public static Explanation? Explain(string a_step, string a_text) =>
		Table.FirstOrDefault(k => (k.Steps.Length == 0 || k.Steps.Contains(a_step)) && k.Any.Any(a => a_text.Contains(a, StringComparison.OrdinalIgnoreCase)))?.Says;

	// the simple log's lines for a step that did not finish
	public static List<string> Simple(string a_name, StepState a_state, string a_note, Explanation? a_why)
	{
		if (a_state == StepState.Stopped) {
			return [$"{a_name} was stopped."];
		}
		var lines = new List<string> { $"{a_name} did not finish: {a_why?.What ?? a_note}" };
		if (a_why != null) {
			lines.Add("What to do: " + a_why.Todo);
			if (a_why.Help != null) {
				lines.Add("Help: " + a_why.Help);
			}
			lines.Add("The tool's words: " + a_note);
		} else {
			lines.Add("Read the tool's last lines in the detailed log first (tick Detailed above the log), then run the step again.");
		}
		return lines;
	}
}
