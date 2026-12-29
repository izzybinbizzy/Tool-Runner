// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
using System.Diagnostics;
using System.Text.RegularExpressions;

namespace ToolRunner;

// What the program knows of a step's tool without asking anyone: its Mod Page, and the version of the player's copy - MO2's own
// record of the mod the tool is installed in (meta.ini), else the program's file version. Nothing here goes on the network: a Mod
// Page opens in the player's own browser, and only when the player clicks it.
public static partial class ToolInfo
{
	// each step's tool and its Mod Page
	public static readonly Dictionary<string, string> Pages = new(StringComparer.Ordinal) {
		["dyndolod"] = "https://www.nexusmods.com/skyrimspecialedition/mods/68518?tab=files",
		["texgen"] = "https://www.nexusmods.com/skyrimspecialedition/mods/68518?tab=files",
		["treelodgen"] = "https://www.nexusmods.com/skyrimspecialedition/mods/195679?tab=files",
		["pgpatcher"] = "https://www.nexusmods.com/skyrimspecialedition/mods/120946?tab=files",
		["pandora"] = "https://www.nexusmods.com/skyrimspecialedition/mods/133232?tab=files",
		["nemesis"] = "https://www.nexusmods.com/skyrimspecialedition/mods/60033?tab=files",
		["landscapefixer"] = "https://www.nexusmods.com/skyrimspecialedition/mods/198142?tab=files",
		["acmos"] = "https://www.nexusmods.com/skyrimspecialedition/mods/79205?tab=files",
		["grass"] = "https://www.nexusmods.com/skyrimspecialedition/mods/194151?tab=files",
		["anvillod"] = "https://www.nexusmods.com/skyrimspecialedition/mods/194477?tab=files",
		["easylod"] = "https://www.nexusmods.com/skyrimspecialedition/mods/203500?tab=files",
		["synthesis"] = "https://github.com/Mutagen-Modding/Synthesis/releases",
	};

	// the player's copy of a step's tool: its program file and the version read off it (or off its MO2 mod's meta.ini)
	public static (string? Exe, string Version) Yours(Mo2Instance a_mo2, StepSettings a_s)
	{
		var exe = ToolVersions.ProgramOf(a_mo2, a_s);
		if (string.IsNullOrEmpty(exe) || !File.Exists(exe)) {
			return (null, "");
		}
		// Java's own version says nothing of the program it runs, and a version that cannot be read stops nothing: it is only not known
		if (Mo2Control.IsJava(Path.GetFileName(exe))) {
			return (exe, "");
		}
		return Files.Or((exe, ""), () => (exe, VersionOf(a_mo2, exe)));
	}

	static string VersionOf(Mo2Instance a_mo2, string exe)
	{
		if (EasyLod.Program(a_mo2) is { } easy && Files.SamePath(easy, exe)) {
			return EasyLod.Version(a_mo2);
		}
		// a tool installed as a Mod Organizer mod: MO2's own record of the version it installed
		if (a_mo2.PlaceOf(exe) is var (mod, _) && Mo2Instance.Recorded(a_mo2.ModDir(mod), "version") is { Length: > 0 } v) {
			return v;
		}
		var info = FileVersionInfo.GetVersionInfo(exe);
		return info.FileVersion ?? info.ProductVersion ?? "";
	}

	[GeneratedRegex(@"\d+")]
	private static partial Regex Numbers();

	// a version's numbers, the zeros at its end left out ("1.1.0.0" is 1.1). Two of them compare number by number, the shorter one first
	// where one begins with the other
	public static int[] Parts(string a_v)
	{
		int[] all = [.. Numbers().Matches(a_v).Select(m => int.TryParse(m.Value, out var n) ? n : 0)];
		return all[..Math.Min(all.Length, Math.Max(1, Array.FindLastIndex(all, n => n != 0) + 1))];
	}

	// is "newest" newer than "yours"? Versions are written many ways ("2.3.1.0" / "2.3.1", "3.0.0.217" / "Alpha-217"): equal
	// numbers count as the same; a version written as one number alone is held against the program's last number; else the
	// numbers compare left to right. Unsure (no numbers) = not called newer.
	public static bool IsNewer(string a_yours, string a_newest)
	{
		var y = Parts(a_yours);
		var n = Parts(a_newest);
		if (y.Length == 0 || n.Length == 0) {
			return false;
		}
		// One number alone ("Alpha-218") against a full version: the last part decides. Only for a version written as one
		// number, never one shortened by its zeros ("2.0") - and never for two numbers or more: "1.2" ends "1.1.2"
		// and is still the newer version
		return n.Length == 1 && y.Length > 1 && Numbers().Count(a_newest) == 1 ? n[0] > y[^1] : y.AsSpan().SequenceCompareTo(n) < 0;
	}
}
