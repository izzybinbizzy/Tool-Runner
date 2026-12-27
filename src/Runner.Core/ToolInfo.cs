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
		var exe = a_s.Str("exe") ?? a_s.Str("fasterngio_exe") ?? a_mo2.Executable(a_s.Str("executable") ?? "")?.Binary;
		if (string.IsNullOrEmpty(exe) || !File.Exists(exe)) {
			return (null, "");
		}
		// Java's own version says nothing of the program it runs, and a version that cannot be read stops nothing: it is only not known
		if (Mo2Control.IsJava(Path.GetFileName(exe))) {
			return (exe, "");
		}
		try {
			return (exe, VersionOf(a_mo2, exe));
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			return (exe, "");
		}
	}

	static string VersionOf(Mo2Instance a_mo2, string exe)
	{
		if (EasyLod.Program(a_mo2) is { } easy && Files.SamePath(easy, exe)) {
			return EasyLod.Version(a_mo2);
		}
		// a tool installed as a Mod Organizer mod: MO2's own record of the version it installed
		if (Files.IsUnder(exe, a_mo2.ModsDir)) {
			var modDir = Path.Combine(a_mo2.ModsDir, Path.GetRelativePath(a_mo2.ModsDir, exe).Split(Path.DirectorySeparatorChar)[0]);
			var meta = Path.Combine(modDir, "meta.ini");
			if (File.Exists(meta) && Files.ReadSharedText(meta).Split('\n').Select(l => l.Trim())
				    .FirstOrDefault(l => l.StartsWith("version=", StringComparison.OrdinalIgnoreCase)) is { } v && v.Length > "version=".Length) {
				return v["version=".Length..];
			}
		}
		var info = FileVersionInfo.GetVersionInfo(exe);
		return info.FileVersion ?? info.ProductVersion ?? "";
	}

	[GeneratedRegex(@"\d+")]
	private static partial Regex Numbers();

	static List<int> Parts(string a_v) => TrimZeros(Numbers().Matches(a_v).Select(m => int.TryParse(m.Value, out var n) ? n : 0).ToList());

	static List<int> TrimZeros(List<int> a_l)
	{
		while (a_l.Count > 1 && a_l[^1] == 0) {
			a_l.RemoveAt(a_l.Count - 1);
		}
		return a_l;
	}

	// is "newest" newer than "yours"? Versions are written many ways ("2.3.1.0" / "2.3.1", "3.0.0.217" / "Alpha-217"): equal
	// numbers count as the same; a version written as one number alone is held against the program's last number; else the
	// numbers compare left to right. Unsure (no numbers) = not called newer.
	public static bool IsNewer(string a_yours, string a_newest)
	{
		var y = Parts(a_yours);
		var n = Parts(a_newest);
		if (y.Count == 0 || n.Count == 0 || y.SequenceEqual(n)) {
			return false;
		}
		// One number alone ("Alpha-218") against a full version: the last part decides. Only for a version written as one
		// number, never one shortened by its zeros ("2.0") - and never for two numbers or more: "1.2" ends "1.1.2"
		// and is still the newer version
		if (n.Count == 1 && y.Count > 1 && Numbers().Count(a_newest) == 1) {
			return n[0] > y[^1];
		}
		for (var i = 0; i < Math.Max(y.Count, n.Count); ++i) {
			var a = i < y.Count ? y[i] : 0;
			var b = i < n.Count ? n[i] : 0;
			if (a != b) {
				return b > a;
			}
		}
		return false;
	}
}
