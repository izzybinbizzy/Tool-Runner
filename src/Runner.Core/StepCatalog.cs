// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
namespace ToolRunner;

// Every step the runner knows: its key in a setup, its plain name, what it is for, and the researched default order
// (its sources: dyndolod.info and the Landscape Fixer / PGPatcher authors).
public sealed record StepInfo(string Key, string Name, string About, bool InGame = false);

public static class StepCatalog
{
	public static readonly IReadOnlyList<StepInfo> All = [
		new("shaders", "Shader caches", "The game compiles each shader mod's cache at its main menu (Community Shaders and its forks).", InGame: true),
		new("cleansave", "Clean save", "DynDOLOD's clean save: switched off in game, the character's place noted, to QASmoke, saved; the old outputs off; loaded, saved.", InGame: true),
		new("synthesis", "Synthesis", "Runs the saved Synthesis pipeline."),
		new("landscapefixer", "Landscape Fixer", "Snow and blend fixes for the game's landscape meshes, in one plugin."),
		new("pgpatcher", "PGPatcher", "Patches meshes and plugins for parallax, complex material and PBR textures."),
		new("xlodgen", "xLODGen", "Terrain LOD for every worldspace."),
		new("acmos", "ACMOS Road Generator", "Paints roads into the fresh terrain LOD."),
		new("grass", "Grass cache", "The grass cache NGIO and DynDOLOD read: made by FasterNGIO in seconds, or by NGIO in the game, as its Mod Organizer button does."),
		new("treelodgen", "TreeLODGen", "3D tree LOD models for DynDOLOD's ultra tree LOD."),
		new("texgen", "TexGen", "Billboards and LOD textures for DynDOLOD."),
		new("dyndolod", "DynDOLOD", "Object, tree and grass LOD."),
		new("anvillod", "AnvilLOD", "Object, tree and grass LOD in place of DynDOLOD."),
		new("easylod", "EasyLod", "Object, tree and terrain LOD in place of xLODGen, TexGen and DynDOLOD; only what changed is built again."),
		new("pandora", "Pandora Behaviour Engine+", "Behaviour files for animation mods."),
		new("nemesis", "Nemesis", "Behaviour files for animation mods, made by Nemesis in Pandora's place."),
		new("playsave", "Final save", "The clean save loaded with every new output on, the character taken back to the place noted, DynDOLOD on again, saved.", InGame: true),
	];

	public static readonly IReadOnlyList<string> DefaultOrder = All.Select(s => s.Key).ToList();

	public static bool Known(string a_key) => a_key.StartsWith(AddOns.KeyPrefix, StringComparison.Ordinal) || All.Any(s => s.Key == a_key);

	public static StepInfo Info(string a_key) => All.FirstOrDefault(s => s.Key == a_key) ??
		(a_key.StartsWith(AddOns.KeyPrefix, StringComparison.Ordinal) ? new StepInfo(a_key, a_key[AddOns.KeyPrefix.Length..], "An add-on, from its author's mod.") : new StepInfo(a_key, a_key, ""));

	public static string Name(string a_key) => Info(a_key).Name;

	// steps that must come before another for the outputs to be right - a setup that breaks one gets the warning window
	public static readonly IReadOnlyList<(string Before, string After, string Why)> MustPrecede = [
		// (a new DynDOLOD.esp switched on before it would be in the save that is to be clean of the old one)
		("cleansave", "xlodgen", "the clean save is made before any output is rebuilt"),
		("cleansave", "dyndolod", "the clean save is made before any output is rebuilt"),
		("cleansave", "anvillod", "the clean save is made before any output is rebuilt"),
		("cleansave", "easylod", "the clean save is made before any output is rebuilt"),
		("synthesis", "dyndolod", "DynDOLOD should be generated after every other patch (dyndolod.info)"),
		("landscapefixer", "pgpatcher", "Landscape Fixer's author: run it before PGPatcher, xLODGen, TexGen and DynDOLOD"),
		("landscapefixer", "dyndolod", "Landscape Fixer's author: run it before PGPatcher, xLODGen, TexGen and DynDOLOD"),
		("landscapefixer", "xlodgen", "Landscape Fixer's author: run it before PGPatcher, xLODGen, TexGen and DynDOLOD"),
		("landscapefixer", "texgen", "Landscape Fixer's author: run it before PGPatcher, xLODGen, TexGen and DynDOLOD"),
		("pgpatcher", "texgen", "PGPatcher must run before TexGen and DynDOLOD (dyndolod.info)"),
		("pgpatcher", "dyndolod", "PGPatcher must run before TexGen and DynDOLOD (dyndolod.info)"),
		("pgpatcher", "treelodgen", "TreeLODGen names its models by what PGPatcher changed"),
		("xlodgen", "acmos", "ACMOS paints roads into the terrain LOD xLODGen just made"),
		("xlodgen", "dyndolod", "terrain LOD before DynDOLOD (dyndolod.info)"),
		("grass", "texgen", "grass LOD needs a current grass cache (dyndolod.info)"),
		("grass", "dyndolod", "grass LOD needs a current grass cache (dyndolod.info)"),
		("treelodgen", "texgen", "TexGen renders billboards from TreeLODGen's stand-ins"),
		("texgen", "dyndolod", "TexGen's output is DynDOLOD's input"),
		("texgen", "anvillod", "TexGen's output is AnvilLOD's input"),
		("dyndolod", "playsave", "the final save loads every new output"),
		// AnvilLOD stands in DynDOLOD's place, and what must come before the one must come before the other
		("synthesis", "anvillod", "AnvilLOD builds its LOD from the load order, so every other patch comes first"),
		("landscapefixer", "anvillod", "AnvilLOD builds its LOD from the load order, so every other patch comes first"),
		("pgpatcher", "anvillod", "AnvilLOD builds its LOD from the load order, so every other patch comes first"),
		("grass", "anvillod", "grass LOD needs a current grass cache (dyndolod.info)"),
		("anvillod", "playsave", "the final save loads every new output"),
		// EasyLod reads every plugin, mesh and texture of the profile (its source); it builds no grass LOD
		("synthesis", "easylod", "EasyLod builds its LOD from the load order, so every other patch comes first"),
		("landscapefixer", "easylod", "EasyLod builds its LOD from the load order, so every other patch comes first"),
		("pgpatcher", "easylod", "EasyLod builds its LOD from the load order, so every other patch comes first"),
		("easylod", "playsave", "the final save loads every new output"),
	];

	// the words of a broken rule as a text with places for its three parts: the window says them in its own language
	// (OrderWarnings writes the same words out for the check and the log)
	public const string RunsAfter = "{0} runs after {1} - {2}.";

	// the order rules a setup breaks (an empty list = the order is safe)
	public static List<string> OrderWarnings(IReadOnlyList<string> a_order) =>
		[.. OrderBreaks(a_order).Select(b => $"{Name(b.Before)} runs after {Name(b.After)} - {b.Why}.")];

	// the rules themselves that an order breaks
	public static List<(string Before, string After, string Why)> OrderBreaks(IReadOnlyList<string> a_order)
	{
		var outList = new List<(string Before, string After, string Why)>();
		foreach (var rule in MustPrecede) {
			int i = IndexOf(a_order, rule.Before), j = IndexOf(a_order, rule.After);
			if (i >= 0 && j >= 0 && i > j) {
				outList.Add(rule);
			}
		}
		return outList;
	}

	static int IndexOf(IReadOnlyList<string> a_list, string a_key)
	{
		for (int i = 0; i < a_list.Count; ++i) {
			if (a_list[i] == a_key) {
				return i;
			}
		}
		return -1;
	}
}
