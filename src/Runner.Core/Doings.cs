// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
namespace ToolRunner;

// What a step is doing right now, in one line: the window shows it the whole run in its own language, the log and the command line
// in English (Reasons.cs has the how). A line of a tool's own log, shown while it works, stays as the tool wrote it
public static class Doings
{
	public const string Works = "{0} is working", ReadsLoadOrder = "{0} is reading the load order", Generates = "{0} is generating", Patches = "{0} is patching",
		Behaviours = "{0} is building behaviour files", NemesisUpdates = "Nemesis is updating its engine",
		SynthesisBuilds = "building Synthesis's patchers", SynthesisRuns = "Synthesis is running its patchers",
		Terrain = "generating terrain LOD", TerrainOf = "generating terrain LOD: {0}, {1} of {2}", Roads = "painting roads into the terrain LOD", Trees = "making the trees' LOD models",
		CopiesOld = "copying the old output, so only what changed is built again",
		GrassByTool = "FasterNGIO is building the grass cache", GrassByGame = "the game builds the grass cache - start {0} ({1} files so far)",
		ShadersAtMenu = "{0}: the game compiles the shader cache at its main menu", ShadersMade = "{0}: {1} shader(s) compiled",
		ShadersReady = "waiting for the game's shaders to be ready", ShadersCompile = "waiting for the game's shaders to compile";

	public const string SaveSettles = "letting the save settle ({0} s)", CleanSaveSettles = "letting the clean save settle ({0} s)",
		DynDolodOff = "DynDOLOD switched off - waiting for it ({0} s)", DynDolodOn = "DynDOLOD switched on again ({0} s)", BackThere = "back at the noted place ({0} s)",
		Loads = "loading \"{0}\"", GameAgain = "starting the game again", RepackAsks = "Faster Archives asks for a choice in its window";

	public const string EasyLodBusy = "EasyLod is bringing its LOD up to date in Mod Organizer - the game starts when it is done",
		Mo2InUse = "Mod Organizer is in use - the run closes it once it was left alone for {0} seconds (or switched to another window)",
		Mo2Held = "{0} - waiting for it to end before closing Mod Organizer (up to {1} minutes)",
		CommandAfter = "the setup's command after the run", Packing = "packing the old outputs into one file", PackingAt = "packing the old outputs into one file: {0} %",
		CheckingAt = "checking the packed old outputs: {0} %";

	public static readonly IReadOnlyList<string> Forms = [NemesisUpdates, SynthesisBuilds, SynthesisRuns, Terrain, TerrainOf, Roads, Trees, CopiesOld, GrassByTool, GrassByGame, ShadersAtMenu,
		ShadersMade, ShadersReady, ShadersCompile, SaveSettles, CleanSaveSettles, DynDolodOff, DynDolodOn, BackThere, Loads, GameAgain, RepackAsks, EasyLodBusy, Mo2InUse, Mo2Held, CommandAfter, Packing,
		PackingAt, CheckingAt, ReadsLoadOrder, Behaviours, Generates, Patches, Works];

	// a_text as a_say has it; what holds Mod Organizer open is a reason of its own
	public static string In(Func<FormattableString, string> a_say, string a_text) => TextForm.Of(a_text, Forms) is not { } f ? a_text :
		a_say(System.Runtime.CompilerServices.FormattableStringFactory.Create(f.Form, [.. f.Values.Select((v, i) => f.Form == Mo2Held && i == 0 ? Reasons.In(a_say, v) : v)]));
}
