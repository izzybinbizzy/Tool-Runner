// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
using ToolRunner.Steps;

namespace ToolRunner;

// A tool's update can rename or move the buttons this program presses. Each release names the versions it was proven with, and the
// pre-check says when a player's tool is newer.
public static class ToolProof
{
	// the versions of the last real runs (PGPatcher, Pandora, Synthesis and EasyLod: the live test, Runner.Tests/Live.cs)
	public static readonly IReadOnlyDictionary<string, string> ProvenWith = new Dictionary<string, string>(StringComparer.Ordinal) {
		["synthesis"] = "0.37.1",
		["landscapefixer"] = "2.0.3.0",
		["pgpatcher"] = "2.6.0",
		["xlodgen"] = "4.1.5",
		["texgen"] = "3.0.0.218",
		["dyndolod"] = "3.0.0.218",
		["easylod"] = "0.7.2",
		["pandora"] = "5.0.0",
		["grass"] = "1.6.0",
	};

	public static Issue? Newer(string a_step, string a_yours) =>
		a_yours != "" && ProvenWith.TryGetValue(a_step, out var proven) && ToolInfo.IsNewer(proven, a_yours) ?
			new Issue(a_step, false, $"the installed version is {a_yours}, newer than the {proven} this version was proven with: if a run stops at its window, its newer version may have moved what the run presses") : null;
}
