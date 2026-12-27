// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json.Nodes;
using ToolRunner;
using ToolRunner.Steps;

namespace ToolRunner.Tests;

// The program itself against the real Mod Organizer, on a Windows that has neither the game nor any mod: a game folder and a
// portable instance are made up around an unpacked Mod Organizer, and the finished program is run from its command line.
//   Runner.Tests.exe -live <folder with ModOrganizer.exe> <Tool Runner.exe> [<folder with PGPatcher.exe> <folder with Pandora's program>]
//   Runner.Tests.exe -livesynthesis <folder with ModOrganizer.exe> <Tool Runner.exe> <folder with Synthesis.exe>
//   Runner.Tests.exe -liveinstalled <folder with ModOrganizer.exe> <Tool Runner.exe>
//   Runner.Tests.exe -liverootbuilder <folder with ModOrganizer.exe> <Tool Runner.exe> <folder with the unpacked Root Builder>
//   Runner.Tests.exe -livebig <folder with ModOrganizer.exe> <Tool Runner.exe>
//   Runner.Tests.exe -liveeasylod <folder with ModOrganizer.exe> <Tool Runner.exe> <folder with EasyLod's unpacked Mod Organizer plugin>
// The two tools it runs are inside a mod, started by Mod Organizer in its virtual folder: Windows' own command line under
// another name, and this test program (a .NET program crashes as it starts there, with this Mod Organizer and .NET 9 and newer,
// unless it is built with CETCompat off as this one is). Each writes down what it sees in Data and makes a plugin there.
public static partial class Program
{
	// <Data folder> <plugin it makes>
	static int LiveTool(string[] a_args)
	{
		if (a_args[0].StartsWith('-')) {
			File.WriteAllText(LiveTold, string.Join("|", a_args));
			Thread.Sleep(3000);
			return 0;
		}
		var data = a_args[0];
		var seen = string.Join("\r\n", Directory.GetFiles(data, "*.es?").Select(Path.GetFileName).Order(StringComparer.OrdinalIgnoreCase));
		Thread.Sleep(3000);
		File.WriteAllText(Path.Combine(data, "seen by " + a_args[1] + ".txt"), seen);
		FakeMo2.Plugin(Path.Combine(data, a_args[1]), false, "Skyrim.esm");
		return 0;
	}

	// what a tool was told whose arguments begin like options of Mod Organizer's own
	static string LiveTold => Path.Combine(Path.GetTempPath(), "tool runner live told.txt");

	// A patcher as Synthesis starts one that is a program of its own ("run-patcher --SourcePath ... --OutputPath ..."): it hands on
	// the plugin it was given, and writes down what it was asked and which plugins it sees in Data
	static int LivePatcher(string[] a_args)
	{
		string After(string a_name) => Array.FindIndex(a_args, a => a.Equals("--" + a_name, StringComparison.OrdinalIgnoreCase)) is >= 0 and var at ? a_args[at + 1] : "";
		var to = After("OutputPath");
		File.WriteAllLines(Path.Combine(AppContext.BaseDirectory, "ran for " + After("ModKey") + ".txt"),
			[string.Join(" ", a_args), .. Directory.GetFiles(After("DataFolderPath"), "*.es?").Select(f => Path.GetFileName(f)!).Order(StringComparer.OrdinalIgnoreCase)]);
		Thread.Sleep(2000);
		Directory.CreateDirectory(Path.GetDirectoryName(to)!);
		File.Copy(After("SourcePath"), to, true);
		return 0;
	}

	static byte[] Unpacked(string a_packed)
	{
		using var from = new System.IO.Compression.GZipStream(new MemoryStream(Convert.FromBase64String(a_packed)), System.IO.Compression.CompressionMode.Decompress);
		using var to = new MemoryStream();
		from.CopyTo(to);
		return to.ToArray();
	}

	// A square of four points with a parallax height map, made by hand: something for PGPatcher to patch. Its settings as its own
	// window saves them (2.6.0), with another game, instance and output in them than this run's
	const string LiveRock = "H4sIAAAAAAAC/3NPzE1NKqrMV3DLzElVcMsvyk0s0VEISy0qzszPUzAy0DPSM9Az52JnYBJh5GFgYGAB4hQgZgRDFgYuINsp2C0xJdUvPyUVwgspygzOSCxIlQDzfDLTM0oy89KBQimpRQFF+QWpRSWVQmA5iFhIakVJaVFqcGoJyFwmBmaGEKDsF6hNAUDMBMRsUNuD8pOz2aC0lQEDEvgPBHwM6KDBnjC/wR6klxHsLwhgpJKZIG9CMRBYOIHEmKDmsrOkMjBsAPmYhaGGATuorwcqrK+vB5rnhCJhgy6HJG/DYIOQA7sHWS+SHCM4ZEEhjhyGMJqR2aGJsQHTX8xYwoMZJRwWOMHUwvCsmTPtgBIOnEBCGIhLIHFeHFMSUwSMSL2UlGJRTOH4PJAEAx4AiycAENl6WMgCAAA=";
	const string LiveRockDds = "H4sIAAAAAAAC/+3LsQmAQBAEwLUCLeFLUbADM4uwAiMbf4VHEEzMTObY4W6Dm+el7En6IRnTpEse6/OUy/S4k3qnleH9s25HBQAAAAAAAAAAAAAAAAAAAP51AtzoX4CAQAAA";
	const string LiveRockNormal = "H4sIAAAAAAAC/+3LwQmAMBAEwLUCU0JKUbAD2/GRzqMQBMGPPz9z7HC3j9u2vR5J5pIsGTIlj/V56mV93Em/M0p5//TWOgAAAAAAAAAAAAAAAAAAAPCvE/9r2GGAQAAA";
	const string LiveRockHeight = "H4sIAAAAAAAC/+3LwQmAMBAEwLUCU4KlKKQD2/GRzqMgQsCPPz9z7HC3j6t1X44kc0nW3DIlw/o8y2Ub7qQ/uUt5/7TWOgAAAAAAAAAAAAAAAAAAAPCvE20hwQyAQAAA";
	const string LiveSettings = "H4sIAAAAAAAC/51VbW/aMBD+K1E+Tqxq6cumfsuAAmtCopC9takqkxyJhxNHttPBqv733QUCrBIS4kuenJ97zvb5fH61K6ZYoe3bVztjBRCmXNm39sNtHOeygDiuNag4ZnXKTRwXsquAiTgeknfHNqsKRedvHTsTcsZExUySg6I4ChImklowAzNZlylOMmdCA/oWMi1YybK1I8bkpTasTOC4uT2/a1OQLtJCSg1zLkCqlMIZVUO7rC5OJWtT1eb4fXkrKxhaG1XHrkSd8VKwMkPtoMwE1zkO/+XVbjeV1GZv3ynXbCagUrAexK0aUByd29XN+VLrNh0dO2dczYX8U7D9oK28iYmKAnQueJYbTmvZuckEtG7GXm0mMAxOKFMQmH5MCSUCZ3q0nV40xoU7nucTTMYNhN4GnAYisr4EUZ/A9+8Reo43JXC9iMCfEPR9P0QY/AxchDu3se6+hROEYeiQYOQ8UJRRPyDBuO96BEGPLMftjciaDEl3P/hFnPvdJbk7HhLnOc1avPG0RzCNSBeE/leEaS+kaafukHTTyCEucprQUTgYIPwYOIH91FknBM8MC+ARzZmQyWJj2h/iOMEiVkzH8QfUoJ2uylQKmW4Hdv/P+Pu8/Tvb8AVTC1BNAAyfwgulfnuwUFIhpDCr8XJk2e7gWsoolsB7qqiF4SbHckzbgqmw7gz8F9vA0tQKsGbo8mIlvLCSC8FmmrUbnC5WihfWRyta++rzM2QpZe+Ji0NE9xBxeYi4OkRcHyJuDhGfDhGfN0Sg5G9IjNUTTHGzspyxb42YmFshaCtgyQLS4z334h8vOj9JdXGSqnuS6vIk1dVJquuTVDfvVU9YzTpn2M73OmAii0rAsu2l25uBzxdW/XLb+PFbzdSuQa4D4UUr9Vyq9UvXioxMitYTXWtOJPX6Gp8m7PdQ0guXA72Ltl5pvIL229s/xWKPRDQHAAA=";

	// a plugin with one thing in it: the rock whose mesh lies beside it (PGPatcher patches the meshes that plugins use)
	static void RockPlugin(string a_path)
	{
		static byte[] Join(params byte[][] a_parts) => [.. a_parts.SelectMany(p => p)];
		static byte[] Tag(string a_t) => System.Text.Encoding.ASCII.GetBytes(a_t);
		static byte[] Field(string a_t, byte[] a_b) => Join(Tag(a_t), BitConverter.GetBytes((ushort)a_b.Length), a_b);
		static byte[] Record(string a_t, uint a_id, params byte[][] a_b) => Join(a_b) is var b ?
			Join(Tag(a_t), BitConverter.GetBytes(b.Length), new byte[4], BitConverter.GetBytes(a_id), new byte[4], BitConverter.GetBytes((ushort)44), new byte[2], b) : [];
		var rock = Record("STAT", 0x01000800, Field("EDID", Tag("BetterRock\0")), Field("OBND", new byte[12]), Field("MODL", Tag("t\\rock.nif\0")), Field("DNAM", Join(BitConverter.GetBytes(90f), new byte[4])));
		File.WriteAllBytes(a_path, Join(
			Record("TES4", 0, Field("HEDR", Join(BitConverter.GetBytes(1.7f), BitConverter.GetBytes(2), BitConverter.GetBytes(0x801))), Field("CNAM", Tag("made up\0")), Field("MAST", Tag("Skyrim.esm\0")), Field("DATA", new byte[8])),
			Tag("GRUP"), BitConverter.GetBytes(24 + rock.Length), Tag("STAT"), new byte[12], rock));
	}

	// The same PC made ready for the guide's video: a player's small mod list under names of its own (all made up), the tools beside Mod Organizer
	// and not in its list yet, and no setup made
	static void Stage(string a_home, string a_setups)
	{
		string Mod(string a_name) => Path.Combine(a_home, "mods", a_name);
		Directory.Move(Mod("Base Mod"), Mod("Better Rocks"));
		foreach (var gone in new[] { "Live Tools", "Off Mod" }) {
			Directory.Delete(Mod(gone), true);
		}
		var others = new[] { "Cozy Taverns", "Brighter Lanterns", "Winding Roads", "Old Forest Trees", "Quiet Waters" };
		foreach (var name in others) {
			Directory.CreateDirectory(Mod(name));
			File.WriteAllText(Path.Combine(Mod(name), "meta.ini"), "[General]\r\n");
			FakeMo2.Plugin(Path.Combine(Mod(name), name.Replace(" ", "", StringComparison.Ordinal) + ".esp"), false, "Skyrim.esm");
		}
		File.Delete(Path.Combine(Mod("Better Rocks"), "Base.esp"));
		RockPlugin(Path.Combine(Mod("Better Rocks"), "BetterRocks.esp"));
		var profile = Path.Combine(a_home, "profiles", "My Modlist");
		Directory.Move(Path.Combine(a_home, "profiles", "Live"), profile);
		const string Head = "# This file was automatically generated by Mod Organizer.\r\n";
		var plugins = others.Select(o => o.Replace(" ", "", StringComparison.Ordinal) + ".esp").Prepend("BetterRocks.esp").Prepend("TinyWorld.esm").ToList();
		File.WriteAllText(Path.Combine(profile, "modlist.txt"), Head + string.Concat(others.Reverse().Append("Better Rocks").Select(m => $"+{m}\r\n")));
		File.WriteAllText(Path.Combine(profile, "plugins.txt"), Head + string.Concat(plugins.Select(p => $"*{p}\r\n")));
		File.WriteAllText(Path.Combine(profile, "loadorder.txt"), Head + string.Concat(new[] { "Skyrim.esm", "Update.esm", "Dawnguard.esm", "HearthFires.esm", "Dragonborn.esm" }.Concat(plugins).Select(p => p + "\r\n")));
		var ini = Path.Combine(a_home, "ModOrganizer.ini");
		File.WriteAllText(ini, File.ReadAllText(ini).Replace("@ByteArray(Live)", "@ByteArray(My Modlist)", StringComparison.Ordinal));
		foreach (var file in Directory.GetFiles(a_setups)) {
			File.Delete(file);
		}
	}

	// The Mod Organizer or the setups that are somebody's: a live run makes the lists and settings of the one anew, and the stage empties the other
	static string? Somebodys(string a_instance, string a_setups, bool a_stage)
	{
		var ini = Path.Combine(a_instance, "ModOrganizer.ini");
		return File.Exists(ini) && !File.ReadAllText(ini).Contains("selected_profile=@ByteArray(Live)", StringComparison.Ordinal) ? ini :
			a_stage && Directory.Exists(a_setups) ? Directory.GetFiles(a_setups).FirstOrDefault(f => !Path.GetFileName(f).StartsWith("Live", StringComparison.Ordinal)) : null;
	}

	static int Live(string a_mo2, string a_program, string? a_pgPatcher = null, string? a_pandora = null, string? a_synthesis = null, string? a_rootBuilder = null, bool a_installed = false, string? a_easyLod = null, int a_big = 0, string? a_acmos = null, bool a_night = false, bool a_stage = false, bool a_commands = false)
	{
		// (it ends every program of these names: never on a PC where the player has one open)
		if (new[] { "ModOrganizer.exe", "SkyrimSE.exe" }.FirstOrDefault(n => Procs.Pids(n).Count > 0) is { } open) {
			Console.WriteLine($"{open} is open on this PC - close it first");
			return 1;
		}
		// Mod Organizer's program; its instance (settings, logs) and the folder of that one's mods, profiles and overwrite. All one
		// place for a portable Mod Organizer. An installed one keeps the instance in the user's app data, and here its mods on a
		// folder of their own (its base directory), as a player with a small system drive has them
		var home = Path.GetFullPath(a_mo2);
		var root = Path.GetDirectoryName(home)!;
		var instance = a_installed ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ModOrganizer", "Live one") : home;
		var mo2Dir = a_installed ? Path.Combine(root, "Live base") : home;
		var programDir = Path.GetDirectoryName(Path.GetFullPath(a_program))!;
		var setups = Path.Combine(programDir, Brand.Name + " Data", "Setups");
		if (Somebodys(instance, setups, a_stage) is { } theirs) {
			Console.WriteLine($"{theirs} is not of a live run - give it a Mod Organizer and a Tool Runner just unpacked");
			return 1;
		}
		Directory.CreateDirectory(instance);
		Directory.CreateDirectory(mo2Dir);
		var game = Path.Combine(root, "Game");
		var data = Path.Combine(game, "Data");
		Directory.CreateDirectory(data);
		foreach (var esm in new[] { "Skyrim", "Update", "Dawnguard", "HearthFires", "Dragonborn" }) {
			FakeMo2.Plugin(Path.Combine(data, esm + ".esm"), true);
		}
		foreach (var exe in new[] { "SkyrimSE.exe", "SkyrimSELauncher.exe", "skse64_loader.exe" }) {
			File.Copy(Environment.ProcessPath!, Path.Combine(game, exe), true);
		}
		// what a PC has once the game was started: its folders with its own settings and load order
		var appData = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Skyrim Special Edition");
		var myGames = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "My Games", "Skyrim Special Edition");
		foreach (var (dir, file, text) in new[] { (appData, "plugins.txt", "# \r\n"), (myGames, "Skyrim.ini", "[General]\r\nsLanguage=ENGLISH\r\n"), (myGames, "SkyrimPrefs.ini", "[Launcher]\r\n") }) {
			Directory.CreateDirectory(dir);
			if (!File.Exists(Path.Combine(dir, file))) {
				File.WriteAllText(Path.Combine(dir, file), text);
			}
		}
		static string Slashes(string a_path) => a_path.Replace('\\', '/');
		File.WriteAllText(Path.Combine(instance, "ModOrganizer.ini"), $"""
			[General]
			gameName=Skyrim Special Edition
			gamePath=@ByteArray({game.Replace("\\", "\\\\", StringComparison.Ordinal)})
			selected_profile=@ByteArray(Live)
			first_start=false
			version=2.5.2
			game_edition=Steam

			[Settings]
			language=en{(a_installed ? "\r\n" + $"base_directory={Slashes(mo2Dir)}" : "")}
			check_for_updates=false

			[customExecutables]
			size=1
			1\arguments=
			1\binary={Slashes(Path.Combine(game, "skse64_loader.exe"))}
			1\title=SKSE
			1\workingDirectory={Slashes(game)}

			""");
		var profile = Path.Combine(mo2Dir, "profiles", "Live");
		Directory.CreateDirectory(profile);
		string Mod(string a_name)
		{
			var dir = Path.Combine(mo2Dir, "mods", a_name);
			Directory.CreateDirectory(dir);
			File.WriteAllText(Path.Combine(dir, "meta.ini"), "[General]\r\n");
			return dir;
		}
		FakeMo2.Plugin(Path.Combine(Mod("Base Mod"), "Base.esp"), false, "Skyrim.esm");
		FakeMo2.Plugin(Path.Combine(Mod("Off Mod"), "Off.esp"), false, "Skyrim.esm");
		var tools = Mod("Live Tools");
		File.Copy(Path.Combine(Environment.SystemDirectory, "cmd.exe"), Path.Combine(tools, "LiveTool.exe"), true);
		foreach (var file in Directory.GetFiles(AppContext.BaseDirectory)) {
			File.Copy(file, Path.Combine(tools, Path.GetFileName(file)), true);
		}
		File.Copy(Environment.ProcessPath!, Path.Combine(tools, "LiveNetTool.exe"), true);
		File.WriteAllText(Path.Combine(profile, "modlist.txt"), "# This file was automatically generated by Mod Organizer.\r\n-Off Mod\r\n+Live Tools\r\n+Base Mod\r\n");
		File.WriteAllText(Path.Combine(profile, "plugins.txt"), "# This file was automatically generated by Mod Organizer.\r\n*Base.esp\r\n");
		File.WriteAllText(Path.Combine(profile, "loadorder.txt"), "# This file was automatically generated by Mod Organizer.\r\nSkyrim.esm\r\nUpdate.esm\r\nDawnguard.esm\r\nHearthFires.esm\r\nDragonborn.esm\r\nBase.esp\r\n");

		// the setup: two add-ons of that mod, the second to see what the first made (the first long enough at work for the commands tried meanwhile)
		var exePath = Path.Combine(home, "ModOrganizer.exe");
		Directory.CreateDirectory(setups);
		var addOns = Path.Combine(tools, "Tool Runner");
		Directory.CreateDirectory(addOns);
		var setup = new JsonObject {
			["schema"] = 2, ["name"] = "Live", ["mo2"] = new JsonObject { ["exe"] = exePath, ["instance"] = instance, ["profile"] = "Live" },
			["backups"] = Path.Combine(root, "Backups"), ["minFreeGb"] = 0, ["idleMinutes"] = 2, ["steps"] = new JsonArray(), ["aiControl"] = true, ["keepMo2Open"] = false,
		};
		// (while this file is there, the first is at work for a minute longer: a dozen commands one after another, on a PC of any speed)
		var longer = Path.Combine(root, "at work for longer.txt");
		foreach (var (name, tool, plugin, arguments) in new[] {
			("One", "LiveTool.exe", "One.esp", $"/d /c dir /b \"{data}\\*.es?\" > \"{data}\\seen by One.esp.txt\" & ping -n {(a_commands ? 25 : 4)} 127.0.0.1 > nul & (if exist \"{longer}\" ping -n 65 127.0.0.1 > nul) & copy /b \"{data}\\Base.esp\" \"{data}\\One.esp\""),
			("Two", "LiveNetTool.exe", "Two.esp", $"\"{data}\" Two.esp"),
		}) {
			var file = Path.Combine(addOns, name + ".json");
			File.WriteAllText(file, new JsonObject { ["schema"] = 1, ["name"] = name, ["author"] = "tests", ["program"] = tool,
				["arguments"] = arguments, ["output"] = "Out " + name, ["makes"] = plugin }.ToJsonString());
			var said = AddOns.AddToSetup(setup, AddOns.Read(file, tools)!, "Live");
			Check(said == null, "its add-on taken into the setup: " + said);
		}
		void Save(bool a_keepOpen)
		{
			setup["keepMo2Open"] = a_keepOpen;
			File.WriteAllText(Path.Combine(setups, "Live.json"), setup.ToJsonString(new() { WriteIndented = true }));
		}
		(int Exit, string Out) Ask(string a_line, int a_minutes = 8, Action<Process>? a_meanwhile = null)
		{
			Console.WriteLine("\n>>> " + a_line);
			using var p = Process.Start(new ProcessStartInfo(a_program, a_line) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = programDir })!;
			var reading = p.StandardOutput.ReadToEndAsync();
			var errors = p.StandardError.ReadToEndAsync();
			a_meanwhile?.Invoke(p);
			if (!p.WaitForExit(a_minutes * 60_000)) {
				Procs.KillWhole(p);
				Console.WriteLine("(still running after " + a_minutes + " minutes)");
			}
			var text = reading.Result + errors.Result;
			Console.WriteLine(text.TrimEnd());
			Console.WriteLine($">>> exit {p.ExitCode}");
			return (p.ExitCode, text);
		}
		string LastLog() => Directory.GetDirectories(Path.Combine(programDir, Brand.Name + " Data", "Runs"), "2*").Order(StringComparer.Ordinal).Last();
		string Lists() => string.Join("\n--\n", new[] { "modlist.txt", "plugins.txt" }.Select(f => string.Join("\n", File.ReadAllLines(Path.Combine(profile, f)).Where(l => !l.StartsWith('#') && l != ""))));
		string Out(string a_mod, string a_file) => Path.Combine(mo2Dir, "mods", a_mod, a_file);
		var one = setup["steps"]![0]!["settings"]!["output_mod"]!.ToString();
		var two = setup["steps"]![1]!["settings"]!["output_mod"]!.ToString();
		void Whole(string a_when)
		{
			Check(File.Exists(Out(one, "One.esp")) && File.Exists(Out(two, "Two.esp")), a_when + ": both outputs in their mods");
			var first = File.ReadAllText(Out(one, "seen by One.esp.txt"));
			var second = File.ReadAllText(Out(two, "seen by Two.esp.txt"));
			Check(first.Contains("Base.esp", StringComparison.Ordinal) && !first.Contains("Off.esp", StringComparison.Ordinal), a_when + ": the first tool saw the ticked mods, not the one that is off: " + first);
			Check(!first.Contains("One.esp", StringComparison.Ordinal) && !first.Contains("Two.esp", StringComparison.Ordinal), a_when + ": and no old output");
			Check(second.Contains("One.esp", StringComparison.Ordinal) && !second.Contains("Two.esp", StringComparison.Ordinal), a_when + ": the second saw what the first had made: " + second);
			Check(!File.Exists(Path.Combine(data, "One.esp")) && Directory.GetFiles(Path.Combine(mo2Dir, "overwrite"), "*", SearchOption.AllDirectories).Length == 0, a_when + ": nothing left in the game's folder or in overwrite");
			var lists = Lists();
			Check(lists.Contains("+" + one, StringComparison.Ordinal) && lists.Contains("+" + two, StringComparison.Ordinal) && lists.Contains("-Off Mod", StringComparison.Ordinal) && lists.Contains("+Base Mod", StringComparison.Ordinal), a_when + ": the mod list: " + lists);
			Check(lists.Contains("*One.esp", StringComparison.Ordinal) && lists.Contains("*Two.esp", StringComparison.Ordinal), a_when + ": the plugins on: " + lists);
			Check(Process.GetProcessesByName("ModOrganizer").Length == 0, a_when + ": Mod Organizer closed");
		}
		// The questions Mod Organizer asks in windows of its own making: seen, told apart and answered in the real thing
		void Questions()
		{
			var file = Mo2Instance.Load(exePath, instance);
			void End()
			{
				foreach (var m in Process.GetProcessesByName("ModOrganizer")) {
					Procs.End(m);
				}
			}
			void Plugin() => File.WriteAllText(Path.Combine(instance, "plugin_loadcheck.tmp"), "basic_games\ninstaller_omod\n");
			// a start that was cut off among the plugins: the question as it is, then a close that has to get past it
			Plugin();
			using (var p = Process.Start(new ProcessStartInfo(exePath, "-p Live") { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = home })!) {
				Uia.Box? asks = null;
				Soon(() => (asks = Uia.Boxes([p.Id]).FirstOrDefault(b => b.Mo2Question)) != null ? "" : null, "its question about the plugin", 60);
				Console.WriteLine($"it asks: {asks!.Asked} | {string.Join(" | ", asks.Answers.Select(Uia.Name))} | {Uia.AutomationId(asks.Element)}");
				Check(asks.Asked.Contains("installer_omod", StringComparison.Ordinal) && asks.Answers.Count == 3, "its words and its three answers");
				new Mo2Control(file, "Live", RunLog.Null) { AllowCloseTheirs = true }.Close(TimeSpan.FromSeconds(90));
				Check(p.WaitForExit(2000), "closed, past its question");
			}
			// and a run after such a start, and after one that was cut off while it started Python
			Plugin();
			var settings = Path.Combine(instance, "ModOrganizer.ini");
			const string python = @"Python%20Proxy\tryInit=";
			var had = File.ReadAllText(settings);
			Check(had.Contains(python, StringComparison.Ordinal), "Mod Organizer keeps the mark about Python where this test looks for it");
			File.WriteAllText(settings, had.Replace(python + "false", python + "true", StringComparison.Ordinal));
			Check(Ask("run --setup Live").Exit == 0, "a run after a start that was cut off among the plugins");
			var told = File.ReadAllText(Path.Combine(LastLog(), "log.txt"));
			Check(told.Contains("it loads them all, as always", StringComparison.Ordinal) && told.Contains("while it started Python", StringComparison.Ordinal), "and it says so");
			// a copy of the game from Steam, with Steam closed
			var steam = Path.Combine(game, "steam_api64.dll");
			File.WriteAllText(steam, "");
			try {
				Check(Ask("run --setup Live").Exit == 0, "a run with Steam closed");
				Whole("Steam closed");
				Check(File.ReadAllText(Path.Combine(LastLog(), "log.txt")).Contains("asks about Steam", StringComparison.Ordinal), "its question was answered");
			} finally {
				File.Delete(steam);
			}
			// this program started as one of Mod Organizer's: refused, since the run would close the Mod Organizer it stands in
			var refusal = Path.Combine(programDir, Brand.Name + " Data", "Runs", "last refusal.txt");
			File.Delete(refusal);
			var plain = File.ReadAllText(Path.Combine(instance, "ModOrganizer.ini"));
			File.WriteAllText(Path.Combine(instance, "ModOrganizer.ini"), ToolFinder.WithExecutable(plain, "Itself", a_program, "run --setup Live"));
			try {
				// (through the program's own hand on Mod Organizer, which answers what that asks as it opens)
				var control = new Mo2Control(Mo2Instance.Load(exePath, instance), "Live", RunLog.Null) { AllowCloseTheirs = true };
				try {
					using var itself = control.RunExecutable("Itself", Path.GetFileName(a_program), null, default, TimeSpan.FromMinutes(1));
				} catch (StepFailedException e) {
					// (over before it was seen)
					Console.WriteLine(e.Message);
				}
				var says = "";
				Soon(() => (says = File.Exists(refusal) ? File.ReadAllText(refusal) : "") != "" ? "" : null, "its refusal from inside Mod Organizer", 60);
				Console.WriteLine("from inside Mod Organizer: " + says);
				Check(says.Contains("started from inside Mod Organizer", StringComparison.Ordinal), "it knows where it was started: " + says);
				control.Close(TimeSpan.FromSeconds(60));
			} finally {
				End();
				File.WriteAllText(Path.Combine(instance, "ModOrganizer.ini"), plain);
			}
			// a program Mod Organizer cannot start: said within seconds, and Mod Organizer closes
			var iniFile = Path.Combine(instance, "ModOrganizer.ini");
			var was = File.ReadAllText(iniFile);
			var broken = Path.Combine(root, "Broken.exe");
			File.WriteAllText(broken, "no program at all");
			File.WriteAllText(iniFile, ToolFinder.WithExecutable(was, "Broken", broken, ""));
			try {
				var control = new Mo2Control(Mo2Instance.Load(exePath, instance), "Live", RunLog.Null);
				var clock = Stopwatch.StartNew();
				var said = "";
				try {
					control.RunExecutable("Broken", "Broken.exe", null, default, TimeSpan.FromMinutes(2));
				} catch (StepFailedException e) {
					said = e.Message;
				}
				Console.WriteLine($"a broken program, after {clock.Elapsed.TotalSeconds:0} s: {said}");
				control.Close(TimeSpan.FromSeconds(90));
				// a tool inside a mod, its own name too, with arguments that read like options of Mod Organizer's
				// (Mod Organizer starts one there through a second copy of itself, which reads them too)
				File.WriteAllText(iniFile, ToolFinder.WithExecutable(was, "- Told", Path.Combine(tools, "LiveNetTool.exe"), ""));
				File.Delete(LiveTold);
				control = new Mo2Control(Mo2Instance.Load(exePath, instance), "Live", RunLog.Null);
				using (var tool = control.RunExecutable("- Told", "LiveNetTool.exe", "-p:x -i --logs --help \"--NAME=a b\"", default, TimeSpan.FromMinutes(2))) {
					tool.WaitForExit(60_000);
				}
				// two it reads as the same option of its own: that copy gives up without a word, and the run says so at once
				clock.Restart();
				var gaveUp = Thrown<StepFailedException>(() => control.RunExecutable("- Told", "LiveNetTool.exe", "-p:x \"-profile other\"", default, TimeSpan.FromMinutes(2)).Dispose(), "arguments its second copy gives up over").Message;
				Console.WriteLine($"arguments its second copy gives up over, after {clock.Elapsed.TotalSeconds:0} s: {gaveUp}");
				Check(gaveUp.Contains("gives up over \"-profile other\"", StringComparison.Ordinal), "told as that");
				control.Close(TimeSpan.FromSeconds(90));
				Equal("-p:x|-i|--logs|--help|--NAME=a b", File.Exists(LiveTold) ? File.ReadAllText(LiveTold) : "(nothing)", "arguments that read like Mod Organizer's own reach the tool");
				Check(said.Contains("cannot start the program", StringComparison.Ordinal), "a program that cannot be started is told as that");
				Check(!said.Contains("System", StringComparison.Ordinal) && (said.Contains("Broken.exe is not compatible with", StringComparison.Ordinal) ||
					// (Wine's words for the same)
					said.Contains("Bad EXE format for Broken.exe", StringComparison.Ordinal)), "in words that can be read");
			} finally {
				End();
				File.WriteAllText(iniFile, was);
			}
		}

		// Runs cut off at moments that differ (the same ones each time): the program, Mod Organizer or both ended hard. A run that
		// goes on without Mod Organizer finishes by itself; one that is gone is put back. Either way the profile is as it was,
		// both outputs stand whole, and nothing is left over
		void CutOff()
		{
			var random = new Random(20261224);
			var before = Lists();
			for (var n = 1; n <= 12; ++n) {
				Save(n % 2 == 0);
				var (at, who) = (random.Next(1000, 26_000), random.Next(3));
				var name = $"cut off {n} ({new[] { "the program", "Mod Organizer", "both" }[who]} after {at / 1000.0:0.0} s{(n % 2 == 0 ? ", kept open" : "")})";
				Console.WriteLine("\n--- " + name);
				var run = Ask("run --setup Live", 6, p => {
					p.WaitForExit(at);
					if (who != 1 && !p.HasExited) {
						p.Kill();
					}
					if (who != 0) {
						foreach (var m in Process.GetProcessesByName("ModOrganizer")) {
							Procs.End(m);
						}
					}
				});
				Check(Ask("restore", 6).Exit == 0, name + ": put back, or nothing to put back");
				// (a tool that starts in the very moment its Mod Organizer goes never gets into the virtual folder: what it writes
				// lands in the game's own Data, where nobody can tell whose it is)
				foreach (var stray in Directory.GetFiles(data).Where(x => !x.EndsWith(".esm", StringComparison.OrdinalIgnoreCase))) {
					Console.WriteLine("(in the game's own Data: " + Path.GetFileName(stray) + ")");
					File.Delete(stray);
				}
				Equal(before, Lists(), name + ": the lists");
				Check(File.Exists(Out(one, "One.esp")) && File.Exists(Out(two, "Two.esp")) && File.Exists(Out(one, "seen by One.esp.txt")) && File.Exists(Out(two, "seen by Two.esp.txt")), name + ": both outputs whole");
				Equal(0, Directory.GetFiles(Path.Combine(mo2Dir, "overwrite"), "*", SearchOption.AllDirectories).Length, name + ": files left in overwrite");
				Check(!new[] { "ModOrganizer", "LiveTool", "LiveNetTool" }.Any(x => Process.GetProcessesByName(x).Length > 0), name + ": a program left open");
			}
			Save(false);
		}

		// Mod Organizer closed at many moments of its own start: first by a bare message (told, not judged: what Mod Organizer
		// makes of it), then by the program's own close, which has to see it gone every time
		void ClosedAsItStarts(int[] a_moments)
		{
			var file = Mo2Instance.Load(exePath, instance);
			static string Windows(Process a_p) => string.Join(" | ", Native.TopWindowsOf([a_p.Id], false).Select(h => $"{Native.WindowText(h)} ({(Native.IsWindowVisible(h) ? "shown" : "hidden")}{(Native.IsWindowEnabled(h) ? "" : ", disabled")}{(Native.Responds(h) ? "" : ", hangs")})"));
			Process Open(int a_after, out nint a_window)
			{
				foreach (var h in Process.GetProcessesByName("nxmhandler")) {
					h.Kill();
				}
				var p = Process.Start(new ProcessStartInfo(exePath, "-p Live") { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = home })!;
				nint found = 0;
				for (var sw = Stopwatch.StartNew(); found == 0 && sw.Elapsed < TimeSpan.FromSeconds(60);) {
					Thread.Sleep(3);
					found = Native.TopWindowsOf([p.Id]).FirstOrDefault(h => Native.WindowText(h).Contains("Mod Organizer v2", StringComparison.Ordinal));
				}
				Thread.Sleep(a_after);
				a_window = found;
				return p;
			}
			foreach (var after in a_moments) {
				using var p = Open(after, out var w);
				Native.PostMessage(w, Native.WM_CLOSE, 0, 0);
				var gone = p.WaitForExit(12_000);
				var said = gone ? "gone" : "still there, its windows: " + Windows(p);
				if (!gone) {
					said += $", {Procs.Cpu(p.Id).TotalSeconds:0.0} s of work";
					Thread.Sleep(3000);
					said += $", then {Procs.Cpu(p.Id).TotalSeconds:0.0}; its log ends: " + string.Join(" / ", Files.ReadSharedText(Path.Combine(instance, "logs", "mo_interface.log")).TrimEnd().Split('\n').TakeLast(8).Select(l => l.Trim()));
					Native.PostMessage(w, Native.WM_CLOSE, 0, 0);
					said += p.WaitForExit(8000) ? "; gone after a second close" : "; still there after a second close, its windows: " + Windows(p);
				}
				Console.WriteLine($"a bare close {after} ms after its window came: {said}");
				if (!p.HasExited) {
					Procs.End(p);
				}
			}
			foreach (var after in a_moments) {
				using var p = Open(after, out _);
				var sw = Stopwatch.StartNew();
				new Mo2Control(file, "Live", RunLog.Null) { AllowCloseTheirs = true }.Close(TimeSpan.FromSeconds(70));
				Check(p.WaitForExit(2000), $"closed {after} ms after its window came");
				Console.WriteLine($"the program's close {after} ms after its window came: gone after {sw.Elapsed.TotalSeconds:0.0} s");
			}
		}

		// PGPatcher and Pandora themselves, in folders of their own
		void Rock()
		{
			var rock = Path.Combine(mo2Dir, "mods", "Base Mod");
			Directory.CreateDirectory(Path.Combine(rock, "meshes", "t"));
			Directory.CreateDirectory(Path.Combine(rock, "textures", "t"));
			File.WriteAllBytes(Path.Combine(rock, "meshes", "t", "rock.nif"), Unpacked(LiveRock));
			File.WriteAllBytes(Path.Combine(rock, "textures", "t", "rock.dds"), Unpacked(LiveRockDds));
			File.WriteAllBytes(Path.Combine(rock, "textures", "t", "rock_n.dds"), Unpacked(LiveRockNormal));
			File.WriteAllBytes(Path.Combine(rock, "textures", "t", "rock_p.dds"), Unpacked(LiveRockHeight));
		}
		static JsonObject SynthesisSettings(params (string Group, string Patcher)[] a_groups) => new() { ["Version"] = 2, ["Profiles"] = new JsonArray(new JsonObject { ["Nickname"] = "Live", ["ID"] = "live", ["TargetRelease"] = "SkyrimSE",
			["Groups"] = new JsonArray([.. a_groups.Select(g => new JsonObject { ["On"] = true, ["Name"] = g.Group, ["Expanded"] = true, ["BlacklistedMods"] = new JsonArray(),
				["Patchers"] = new JsonArray(new JsonObject { ["$type"] = "Synthesis.Bethesda.Execution.Settings.CliPatcherSettings, Synthesis.Bethesda.Execution", ["PathToExecutable"] = g.Patcher, ["On"] = true, ["Nickname"] = "Live patcher" }) })]) }) };
		// A patcher of these tests' own, in a folder of its own
		string Patcher()
		{
			var patcher = Path.Combine(root, "Live patcher");
			Directory.CreateDirectory(patcher);
			foreach (var file in Directory.GetFiles(AppContext.BaseDirectory)) {
				File.Copy(file, Path.Combine(patcher, Path.GetFileName(file)), true);
			}
			File.Copy(Environment.ProcessPath!, Path.Combine(patcher, "LivePatcher.exe"), true);
			return patcher;
		}
		// A whole night's run: Synthesis, PGPatcher, EasyLod and Pandora themselves, one after the other, and two tools of the tests' after them
		// that write down what they see. With Mod Organizer closed at its end and with it kept open, stopped in the middle, and undone
		void RealNight()
		{
			Rock();
			TinyWorld(Path.Combine(mo2Dir, "mods", "Base Mod"), 0, a_stage ? 12 : 4);
			File.AppendAllText(Path.Combine(profile, "plugins.txt"), "*TinyWorld.esm\r\n");
			var order = Path.Combine(profile, "loadorder.txt");
			File.WriteAllText(order, File.ReadAllText(order).Replace("Base.esp", "TinyWorld.esm\r\nBase.esp", StringComparison.Ordinal));
			var synthesis = Path.GetFullPath(a_synthesis!);
			var pipeline = Path.Combine(synthesis, "PipelineSettings.json");
			File.WriteAllText(pipeline, SynthesisSettings(("Synthesis", Path.Combine(Patcher(), "LivePatcher.exe"))).ToJsonString(new() { WriteIndented = true }));
			File.WriteAllText(Path.Combine(synthesis, "GuiSettings.json"), new JsonObject { ["Version"] = 2, ["SelectedProfile"] = "live", ["HasSeenMo2Prompt"] = true }.ToJsonString());
			var pg = Path.Combine(Path.GetFullPath(a_pgPatcher!), "PGPatcher.exe");
			var pgSettings = Path.Combine(Path.GetDirectoryName(pg)!, "cfg", "settings.json");
			Directory.CreateDirectory(Path.GetDirectoryName(pgSettings)!);
			if (a_stage) {
				Stage(home, setups);
				if (Environment.GetEnvironmentVariable("ToolRunnerStage") == "tools set up") {
					File.WriteAllBytes(pgSettings, Unpacked(LiveSettings));
				}
				return;
			}
			File.WriteAllBytes(pgSettings, Unpacked(LiveSettings));
			var iniFile = Path.Combine(instance, "ModOrganizer.ini");
			var listed = File.ReadAllText(iniFile);
			foreach (var (title, exe) in new[] { ("Synthesis", Path.Combine(synthesis, "Synthesis.exe")), ("PGPatcher", pg), ("Pandora", Directory.GetFiles(Path.GetFullPath(a_pandora!), "Pandora Behaviour Engine*.exe").Single()) }) {
				listed = ToolFinder.WithExecutable(listed, title, exe, "");
			}
			File.WriteAllText(iniFile, listed);
			static JsonObject Step(string a_key, JsonObject a_settings) => new() { ["step"] = a_key, ["on"] = true, ["settings"] = a_settings };
			setup["name"] = "Live night";
			setup["steps"] = new JsonArray(
				Step("synthesis", new() { ["executable"] = "Synthesis", ["output_mod"] = "Synthesis Output - Live", ["build_min"] = 4, ["deadline_min"] = 8 }),
				Step("pgpatcher", new() { ["executable"] = "PGPatcher", ["args"] = "--autostart --consider-allmeshes", ["output_mod"] = "PG Patch - Live", ["deadline_min"] = 6 }),
				Step("easylod", new() { ["exe"] = Path.Combine(Path.GetFullPath(a_easyLod!), "lodlite", "lodlite_cli.exe"), ["output_mod"] = EasyLod.UsualOutput, ["min_files"] = 10, ["deadline_min"] = 10 }),
				Step("pandora", new() { ["executable"] = "Pandora", ["args"] = "--auto_run --auto_close", ["output_dir"] = Path.Combine(root, "Scratch", "Pandora"), ["output_mod"] = "Pandora Output - Live", ["deadline_min"] = 6 }),
				setup["steps"]![0]!.DeepClone(), setup["steps"]![1]!.DeepClone());
			void Night(bool a_keepOpen)
			{
				setup["keepMo2Open"] = a_keepOpen;
				File.WriteAllText(Path.Combine(setups, "Live night.json"), setup.ToJsonString(new() { WriteIndented = true }));
			}
			var lod = Path.Combine(mo2Dir, "mods", EasyLod.UsualOutput, "meshes", "terrain", "tinyworld", "TinyWorld.4.0.0.btr");
			void All(string a_when)
			{
				Check(File.Exists(Out("Synthesis Output - Live", "Synthesis.esp")) && File.Exists(Out("PG Patch - Live", @"meshes\t\rock.nif")) && File.Exists(lod) && File.Exists(Out(one, "One.esp")) && File.Exists(Out(two, "Two.esp")) &&
					Directory.GetFiles(Path.Combine(mo2Dir, "mods", "Pandora Output - Live"), "*", SearchOption.AllDirectories).Length > 1, a_when + ": every tool's output in its mod");
				Equal(0, Directory.GetFiles(Path.Combine(mo2Dir, "overwrite"), "*", SearchOption.AllDirectories).Length, a_when + ": files left in overwrite");
				Check(!new[] { "ModOrganizer", "Synthesis", "LivePatcher", "PGPatcher", "lodlite_cli", "LiveTool", "LiveNetTool" }.Any(x => Process.GetProcessesByName(x).Length > 0) &&
					!Process.GetProcesses().Any(x => x.ProcessName.StartsWith("Pandora Behaviour", StringComparison.Ordinal)), a_when + ": everything closed");
				Check(File.ReadAllBytes(pgSettings).AsSpan().SequenceEqual(Unpacked(LiveSettings)) && !File.ReadAllText(pipeline).Contains(game.Replace("\\", "\\\\", StringComparison.Ordinal), StringComparison.OrdinalIgnoreCase),
					a_when + ": the tools' own settings as they were");
			}
			void Ran(string a_when)
			{
				All(a_when);
				var lists = Lists();
				foreach (var mod in new[] { "Synthesis Output - Live", "PG Patch - Live", EasyLod.UsualOutput, "Pandora Output - Live", one, two }) {
					Check(lists.Contains("+" + mod, StringComparison.Ordinal), $"{a_when}: {mod} is on: " + lists);
				}
				var seen = File.ReadAllText(Out(two, "seen by Two.esp.txt"));
				Check(seen.Contains("Synthesis.esp", StringComparison.Ordinal) && seen.Contains("One.esp", StringComparison.Ordinal) && !seen.Contains("Off.esp", StringComparison.Ordinal), a_when + ": the last tool saw what the ones before it made: " + seen);
			}
			Night(false);
			Check(Ask("check --setup \"Live night\"").Exit == 0, "ready");
			Check(Ask("run --setup \"Live night\"", 20).Exit == 0, "the whole night");
			Ran("the whole night");
			var settled = Lists();
			Mo2MenuEntry.Add(Mo2Instance.Load(exePath, instance), a_program);
			Night(true);
			var kept = Ask("run --setup \"Live night\"", 20);
			Check(kept.Exit == 0, "with Mod Organizer kept open");
			Console.WriteLine($"(starts of Mod Organizer in it: {File.ReadAllText(Path.Combine(LastLog(), "log.txt")).Split("starting Mod Organizer").Length - 1})");
			Ran("kept open");
			Equal(settled, Lists(), "the lists as after the first");
			var stopped = Ask("run --setup \"Live night\"", 12, p => {
				Soon(() => p.HasExited || Process.GetProcesses().Any(x => x.ProcessName.StartsWith("Pandora Behaviour", StringComparison.Ordinal)) ? "" : null, "Pandora at work", 600);
				Commands.Send(LastLog(), "stop");
			});
			Equal(2, stopped.Exit, "stopped at the fourth of six");
			All("stopped");
			Equal(settled, Lists(), "the lists after the Stop");
			// the next morning: on from the step it stopped at, the ones before it as they are
			var synthesized = File.GetLastWriteTimeUtc(Out("Synthesis Output - Live", "Synthesis.esp"));
			var on = Ask("run --setup \"Live night\" --from pandora", 20);
			Check(on.Exit == 0 && !on.Out.Contains("=== Synthesis ===", StringComparison.Ordinal) && on.Out.Contains("=== Two ===", StringComparison.Ordinal), "carried on from Pandora, and nothing before it built again");
			Equal(synthesized, File.GetLastWriteTimeUtc(Out("Synthesis Output - Live", "Synthesis.esp")), "Synthesis's plugin is the one from before");
			Ran("carried on");
			Equal(settled, Lists(), "the lists after carrying on");
			Check(Ask("undo --setup \"Live night\"").Exit == 0, "undone");
			All("undone");
			Equal(settled, Lists(), "the lists after the undo");
		}
		void RealTools()
		{
			Rock();
			var pg = Path.Combine(Path.GetFullPath(a_pgPatcher!), "PGPatcher.exe");
			var pandora = Directory.GetFiles(Path.GetFullPath(a_pandora!), "Pandora Behaviour Engine*.exe").Single();
			var iniFile = Path.Combine(instance, "ModOrganizer.ini");
			File.WriteAllText(iniFile, ToolFinder.WithExecutable(ToolFinder.WithExecutable(File.ReadAllText(iniFile), "PGPatcher", pg, ""), "Pandora", pandora, ""));
			setup["name"] = "Live tools";
			setup["steps"] = new JsonArray(
				new JsonObject { ["step"] = "pgpatcher", ["on"] = true, ["settings"] = new JsonObject { ["executable"] = "PGPatcher", ["args"] = "--autostart --consider-allmeshes", ["output_mod"] = "PG Patch - Live", ["deadline_min"] = 6 } },
				new JsonObject { ["step"] = "pandora", ["on"] = true, ["settings"] = new JsonObject { ["executable"] = "Pandora", ["args"] = "--auto_run --auto_close", ["output_dir"] = Path.Combine(root, "Scratch", "Pandora"),
					["output_mod"] = "Pandora Output - Live", ["deadline_min"] = 6 } });
			setup["keepMo2Open"] = false;
			File.WriteAllText(Path.Combine(setups, "Live tools.json"), setup.ToJsonString(new() { WriteIndented = true }));
			Check(Ask("check --setup \"Live tools\"") is { Exit: 1 } no && no.Out.Contains("never set up", StringComparison.Ordinal), "a PGPatcher that was never set up is refused");
			var settings = Path.Combine(Path.GetDirectoryName(pg)!, "cfg", "settings.json");
			Directory.CreateDirectory(Path.GetDirectoryName(settings)!);
			File.WriteAllBytes(settings, Unpacked(LiveSettings));
			var ran = Ask("run --setup \"Live tools\"", 20);
			Console.WriteLine(string.Join("\n", File.ReadAllLines(Path.Combine(LastLog(), "log.txt")).Where(l => l.Contains("a box is open", StringComparison.Ordinal) || l.Contains("could not look", StringComparison.Ordinal))));
			Check(ran.Exit == 0, "PGPatcher and Pandora");
			Check(File.Exists(Out("PG Patch - Live", @"meshes\t\rock.nif")), "PGPatcher's mesh in its mod");
			Check(Directory.GetFiles(Path.Combine(mo2Dir, "mods", "Pandora Output - Live"), "*", SearchOption.AllDirectories).Length > 1, "Pandora's files in its mod");
			Check(File.ReadAllBytes(settings).AsSpan().SequenceEqual(Unpacked(LiveSettings)), "PGPatcher's settings as they were");
			Check(Process.GetProcessesByName("PGPatcher").Length == 0 && Process.GetProcessesByName("ModOrganizer").Length == 0, "everything closed");
			// PGPatcher with its window in another language: its end is seen as soon, and its counts are read
			setup["steps"] = new JsonArray(setup["steps"]![0]!.DeepClone());
			File.WriteAllText(Path.Combine(setups, "Live tools.json"), setup.ToJsonString(new() { WriteIndented = true }));
			foreach (var language in new[] { "ru", "zh_cn" }) {
				var spoken = (JsonObject)JsonNode.Parse(Unpacked(LiveSettings))!;
				spoken["ui"] = new JsonObject { ["language"] = language };
				// (and set to pack its output into a zip, as a player who installs it by hand has it: the run wants the files)
				spoken["params"]!["output"]!["zip"] = true;
				File.WriteAllText(settings, spoken.ToJsonString());
				var clock = Stopwatch.StartNew();
				var own = Ask("run --setup \"Live tools\"", 10);
				clock.Stop();
				Check(own.Exit == 0 && File.Exists(Out("PG Patch - Live", @"meshes\t\rock.nif")), "PGPatcher in " + language);
				Check(System.Text.RegularExpressions.Regex.IsMatch(own.Out, @"PGPatcher: \d+ warning\(s\), \d+ error\(s\)"), language + ": what its last box counts");
				var its = File.ReadAllLines(Path.Combine(LastLog(), "log.txt"));
				Console.WriteLine(string.Join("\n", its.Where(l => l.Contains("a box is open", StringComparison.Ordinal) || l.Contains("PGPatcher", StringComparison.Ordinal))));
				Check(Process.GetProcessesByName("PGPatcher").Length == 0, language + ": closed");
				Equal(1, own.Out.Split("Note: PGPatcher:").Length - 1, language + ": counted once");
				Check(clock.Elapsed < TimeSpan.FromSeconds(55), $"{language}: over when it is over ({clock.Elapsed.TotalSeconds:0} s)");
				Check(!File.Exists(Out("PG Patch - Live", "PGPatcher_Output.zip")) && File.ReadAllText(settings) == spoken.ToJsonString(), language + ": no zip in its place, and its settings as they were");
			}
		}
		// EasyLod itself, its program and its plugin in Mod Organizer, with a small world to build. Each has to take the other's build
		// for its own: the step goes on from what the plugin built, and the plugin, which looks before every start of the game (here:
		// before every program), finds nothing to do after the step
		void RealEasyLod()
		{
			var plugin = Path.Combine(home, "plugins", "lodlite");
			Files.CopyTree(Path.Combine(Path.GetFullPath(a_easyLod!), "lodlite"), plugin, default);
			TinyWorld(Path.Combine(mo2Dir, "mods", "Base Mod"), 0);
			File.AppendAllText(Path.Combine(profile, "plugins.txt"), "*TinyWorld.esm\r\n");
			var order = Path.Combine(profile, "loadorder.txt");
			File.WriteAllText(order, File.ReadAllText(order).Replace("Base.esp", "TinyWorld.esm\r\nBase.esp", StringComparison.Ordinal));
			File.AppendAllText(Path.Combine(instance, "ModOrganizer.ini"), "\r\n[Plugins]\r\nlodlite\\executables=\"cmd.exe;LiveTool.exe\"\r\n");
			var tool = setup["steps"]![0]!.DeepClone();
			const string mod = EasyLod.UsualOutput;
			void Write(string a_name, params JsonNode[] a_steps)
			{
				setup["name"] = a_name;
				setup["steps"] = new JsonArray(a_steps);
				setup["keepMo2Open"] = false;
				File.WriteAllText(Path.Combine(setups, a_name + ".json"), setup.ToJsonString(new() { WriteIndented = true }));
			}
			Write("Live LOD", new JsonObject { ["step"] = "easylod", ["on"] = true, ["settings"] = new JsonObject { ["exe"] = Path.Combine(plugin, "lodlite_cli.exe"), ["output_mod"] = mod, ["min_files"] = 10, ["deadline_min"] = 10 } }, tool);
			Write("Live plugin", tool.DeepClone());
			string Looked()
			{
				var log = File.ReadAllText(Path.Combine(instance, "logs", "lodlite.log"));
				Console.WriteLine("the plugin's own log:\n" + log);
				File.Delete(Path.Combine(instance, "logs", "lodlite.log"));
				return log;
			}
			string Run(string a_name, string a_what)
			{
				var (exit, said) = Ask($"run --setup \"{a_name}\"", 15);
				Check(exit == 0, a_what);
				Check(Process.GetProcessesByName("ModOrganizer").Length == 0 && Process.GetProcessesByName("lodlite_cli").Length == 0, a_what + ": everything closed");
				// (the notes are in what it prints at its end, not in the log)
				return said;
			}
			var built = Path.Combine(mo2Dir, "mods", mod, "meshes", "terrain", "tinyworld", "TinyWorld.4.0.0.btr");
			var first = Run("Live LOD", "EasyLod, and a tool after it");
			Check(File.Exists(built) && first.Contains("1 of 1 world(s) built", StringComparison.Ordinal), "its LOD is in its mod");
			Check(Lists().Contains("+" + mod, StringComparison.Ordinal), "which is on: " + Lists());
			var looked = Looked();
			Check(looked.Contains("TinyWorld: up to date", StringComparison.Ordinal) && looked.Contains("exit 0", StringComparison.Ordinal), "its plugin has nothing left to build: the step told it all as the plugin does");
			Check(first.Contains("EasyLod's plugin in Mod Organizer says", StringComparison.Ordinal), "and what the plugin tells about its missing mod was read and closed");
			// the land changed, and only the plugin there to see it: the tool's start is held back while it builds
			var was = File.ReadAllBytes(built);
			TinyWorld(Path.Combine(mo2Dir, "mods", "Base Mod"), 300);
			var held = Run("Live plugin", "a tool the plugin holds back");
			Check(Looked().Contains("--- TinyWorld", StringComparison.Ordinal) && !File.ReadAllBytes(built).AsSpan().SequenceEqual(was), "the plugin built it again");
			Console.WriteLine("it was " + (held.Contains(EasyLod.Busy, StringComparison.Ordinal) ? "seen at work" : "over before it was looked for (so small a world takes it a third of a second)"));
			Check(Run("Live LOD", "EasyLod after its plugin").Contains("nothing had changed", StringComparison.Ordinal), "and the step goes on from what the plugin built");
			Looked();
			// a Stop while the plugin builds (a bigger world, so there is time for it): its builder ends, the tool never starts
			TinyWorld(Path.Combine(mo2Dir, "mods", "Base Mod"), 0, 64);
			var seen = Path.Combine(mo2Dir, "mods", one, "seen by One.esp.txt");
			var before = File.GetLastWriteTimeUtc(seen);
			var clock = new Stopwatch();
			var stopped = Ask("run --setup \"Live plugin\"", 8, p => {
				Soon(() => Process.GetProcessesByName("lodlite_cli") is { Length: > 0 } ? "" : null, "the plugin at work", 240);
				Thread.Sleep(3000);
				clock.Start();
				// (as the window sends it: the command is a program of its own, and this PC, whose processor does the graphics card's work
				// for the builder, hardly starts one meanwhile. For the same reason the Stop has its time here)
				Commands.Send(LastLog(), "stop");
				p.WaitForExit(180_000);
				clock.Stop();
			});
			Console.WriteLine($"stopped after {clock.Elapsed.TotalSeconds:0} s");
			// (the Stop may come before the program has said that the plugin is at work: it says then that its look was called off)
			Check(stopped.Out.Contains(EasyLod.Busy, StringComparison.Ordinal) || stopped.Out.Contains("EasyLod's look called off", StringComparison.Ordinal), "the plugin was seen at work, or its look called off");
			Console.WriteLine("its builder was " + (stopped.Out.Contains("called off: Stop was pressed", StringComparison.Ordinal) ? "ended" : "done by itself before the Stop was heard"));
			Check(stopped.Exit == 2 && clock.Elapsed < TimeSpan.FromSeconds(75), "a Stop while the plugin holds the start back");
			Check(!stopped.Out.Contains("a program started by hand", StringComparison.Ordinal) && !stopped.Out.Contains("is in use", StringComparison.Ordinal), "nothing of the run's own is taken for the player's");
			Check(File.Exists(seen) && File.GetLastWriteTimeUtc(seen) == before, "the tool it held back never started");
			Check(!new[] { "ModOrganizer", "lodlite_cli", "LiveTool" }.Any(x => Process.GetProcessesByName(x).Length > 0), "nothing left open");
		}
		// Synthesis itself, with a pipeline of two groups. No game is known to this Windows, as on a PC whose modlist runs a copy of
		// the game of its own: Synthesis finds none by itself, neither as it builds outside Mod Organizer nor as it runs inside
		void RealSynthesis()
		{
			var home = Path.GetFullPath(a_synthesis!);
			var patcher = Patcher();
			var pipeline = Path.Combine(home, "PipelineSettings.json");
			var gui = Path.Combine(home, "GuiSettings.json");
			void Settings(bool a_answered)
			{
				File.WriteAllText(pipeline, SynthesisSettings(("Synthesis", Path.Combine(patcher, "LivePatcher.exe")), ("Second", Path.Combine(patcher, "LivePatcher.exe"))).ToJsonString(new() { WriteIndented = true }));
				File.WriteAllText(gui, new JsonObject { ["Version"] = 2, ["SelectedProfile"] = "live", ["HasSeenMo2Prompt"] = a_answered }.ToJsonString());
			}
			var iniFile = Path.Combine(instance, "ModOrganizer.ini");
			File.WriteAllText(iniFile, ToolFinder.WithExecutable(File.ReadAllText(iniFile), "Synthesis", Path.Combine(home, "Synthesis.exe"), ""));
			setup["name"] = "Live Synthesis";
			setup["steps"] = new JsonArray(new JsonObject { ["step"] = "synthesis", ["on"] = true, ["settings"] = new JsonObject { ["executable"] = "Synthesis", ["output_mod"] = "Synthesis Output - Live", ["build_min"] = 4, ["deadline_min"] = 8 } });
			setup["keepMo2Open"] = false;
			File.WriteAllText(Path.Combine(setups, "Live Synthesis.json"), setup.ToJsonString(new() { WriteIndented = true }));
			Settings(false);
			Check(Ask("check --setup \"Live Synthesis\"") is { Exit: 1 } no && no.Out.Contains("asks once", StringComparison.Ordinal), "a Synthesis that has its first question left is refused");
			// a plugin on the list outside Mod Organizer that the game's own Data does not hold, as an older way of modding leaves one:
			// what Synthesis itself makes of that, and of a PC without a game (told, not judged)
			File.WriteAllText(Path.Combine(appData, "plugins.txt"), "*Gone.esp\r\n");
			foreach (var given in new[] { false, true }) {
				Settings(true);
				if (given) {
					File.WriteAllText(pipeline, SynthesisStep.WithDataFolder(File.ReadAllText(pipeline), data));
				}
				using var alone = Process.Start(new ProcessStartInfo(Path.Combine(home, "Synthesis.exe")) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = home })!;
				alone.WaitForExit(40_000);
				var words = Uia.WaitWindow(() => [alone.Id], t => t.Contains("Synthesis", StringComparison.Ordinal), TimeSpan.FromSeconds(5), default) is { } shown ? Uia.TextOf(shown, 600) : "";
				Procs.End(alone);
				alone.WaitForExit(10_000);
				var log = new DirectoryInfo(Path.Combine(home, "logs")).GetFiles("*.log").Where(x => x.Name != "Current.log").OrderBy(x => x.CreationTimeUtc).Last();
				Console.WriteLine($"Synthesis by itself, {(given ? "the game given" : "no game known")}: blocked by: {SynthesisStep.Blocked(Files.ReadSharedText(log.FullName)) ?? "nothing"}; its window: {words}");
			}
			Settings(true);
			for (var n = 1; n <= 3; ++n) {
				if (n == 3) {
					// "Start in" of its entry names another folder: it goes to its own all the same, and has its settings there
					var starts = Path.Combine(root, "Synthesis starts here");
					Directory.CreateDirectory(starts);
					var ini = File.ReadAllText(iniFile);
					var its = System.Text.RegularExpressions.Regex.Match(ini, @"(?m)^(\d+)\\title=Synthesis\r?$").Groups[1].Value;
					Check(its != "", "its entry in Mod Organizer");
					File.WriteAllText(iniFile, System.Text.RegularExpressions.Regex.Replace(ini, $@"(?m)^{its}\\workingDirectory=[^\r\n]*", $@"{its}\workingDirectory={starts.Replace('\\', '/')}"));
					Equal(starts, Mo2Instance.Load(exePath, instance).Executable("Synthesis")!.WorkingDirectory.Replace('/', '\\'), "which starts it there");
					File.Delete(Path.Combine(patcher, "ran for Second.esp.txt"));
				}
				var ran = Ask("run --setup \"Live Synthesis\"", 20);
				foreach (var file in Directory.GetFiles(patcher, "ran for *.txt")) {
					Console.WriteLine(Path.GetFileName(file) + ": " + string.Join(" / ", File.ReadAllLines(file)));
				}
				Check(ran.Exit == 0, $"Synthesis, run {n}");
				Check(!ran.Out.Contains("names an error", StringComparison.Ordinal), $"run {n}: and no error told of it");
				Check(File.Exists(Out("Synthesis Output - Live", "Synthesis.esp")) && File.Exists(Out("Synthesis Output - Live", "Second.esp")), $"run {n}: the plugin of each group in its mod");
				var seen = File.ReadAllText(Path.Combine(patcher, "ran for Second.esp.txt"));
				Check(seen.Contains("Base.esp", StringComparison.Ordinal) && !seen.Contains("Off.esp", StringComparison.Ordinal), $"run {n}: its patchers saw the ticked mods, not the one that is off");
				var lists = Lists();
				Check(lists.Contains("*Synthesis.esp", StringComparison.Ordinal) && lists.Contains("*Second.esp", StringComparison.Ordinal), $"run {n}: both on: " + lists);
				Equal(0, Directory.GetFiles(Path.Combine(mo2Dir, "overwrite"), "*", SearchOption.AllDirectories).Length, $"run {n}: files left in overwrite");
				Check(!new[] { "Synthesis", "LivePatcher", "ModOrganizer" }.Any(x => Process.GetProcessesByName(x).Length > 0), $"run {n}: everything closed");
				Check(!File.ReadAllText(pipeline).Contains(game.Replace("\\", "\\\\", StringComparison.Ordinal), StringComparison.OrdinalIgnoreCase), $"run {n}: the game folder is out of its settings again");
			}
		}
		// ACMOS itself (made from its source), on the hidden desktop, with its window in each language it has: what it paints replaces the
		// plain terrain LOD in the mod. Then a LOD it cannot use: its error, in a box nobody can press away, is told at once
		void RealAcmos()
		{
			var exe = Path.Combine(Path.GetFullPath(a_acmos!), "ACMOS Road Generator.exe");
			var iniFile = Path.Combine(instance, "ModOrganizer.ini");
			File.WriteAllText(iniFile, ToolFinder.WithExecutable(File.ReadAllText(iniFile), "ACMOS", exe, ""));
			var lod = Path.Combine(root, "Scratch LOD", "Terrain LOD");
			const string mod = "Terrain LOD - Live";
			const string world = @"textures\terrain\tamriel\";
			setup["name"] = "Live roads";
			setup["steps"] = new JsonArray(new JsonObject { ["step"] = "acmos", ["on"] = true, ["settings"] = new JsonObject { ["executable"] = "ACMOS", ["reads"] = lod, ["then_move_to_mod"] = mod, ["min_files"] = 1, ["deadline_min"] = 10 } });
			File.WriteAllText(Path.Combine(setups, "Live roads.json"), setup.ToJsonString(new() { WriteIndented = true }));
			var (plain, normal) = (Unpacked(LiveRockDds), Unpacked(LiveRockNormal));
			void Built(bool a_whole)
			{
				Directory.CreateDirectory(Path.Combine(lod, world));
				File.WriteAllBytes(Path.Combine(lod, world, "tamriel.4.0.0.dds"), plain);
				File.WriteAllBytes(Path.Combine(lod, world, "tamriel.32.0.0.dds"), plain);
				if (a_whole) {
					File.WriteAllBytes(Path.Combine(lod, world, "tamriel.32.0.0_n.dds"), normal);
				}
			}
			void Picked(string a_language) =>
				File.WriteAllText(Path.Combine(Path.GetDirectoryName(exe)!, "config.ini"), $"[DEFAULT]\r\nlanguage = {a_language}\r\nroads = Paths Only\r\nlod_path = x\r\noutput = y\r\n\r\n");
			foreach (var language in new[] { "English", "Deutsch", "Italiano" }) {
				Picked(language);
				Built(true);
				Check(Ask("run --setup \"Live roads\"").Exit == 0, "ACMOS in " + language);
				Check(!File.ReadAllBytes(Out(mod, world + "tamriel.32.0.0.dds")).AsSpan().SequenceEqual(plain) && !File.ReadAllBytes(Out(mod, world + "tamriel.32.0.0_n.dds")).AsSpan().SequenceEqual(normal), language + ": the roads are painted");
				Check(File.ReadAllBytes(Out(mod, world + "tamriel.4.0.0.dds")).AsSpan().SequenceEqual(plain), language + ": the near LOD is as xLODGen made it");
				Check(Lists().Contains("+" + mod, StringComparison.Ordinal), language + ": and the mod is on");
			}
			var painted = File.ReadAllBytes(Out(mod, world + "tamriel.32.0.0.dds"));
			Built(false);
			var clock = Stopwatch.StartNew();
			var broken = Ask("run --setup \"Live roads\"");
			Check(broken.Exit != 0 && broken.Out.Contains("No default LOD exists for tamriel", StringComparison.Ordinal), "its error in its own words");
			Check(clock.Elapsed < TimeSpan.FromMinutes(1.5), $"and at once: {clock.Elapsed.TotalSeconds:0} s");
			Check(File.ReadAllBytes(Out(mod, world + "tamriel.32.0.0.dds")).AsSpan().SequenceEqual(painted), "what was there before stays");
			Check(Process.GetProcessesByName("ACMOS Road Generator").Length == 0, "nothing of it left open");
		}
		// A download going in Mod Organizer itself (a plugin starts one there, from a server that lets it trickle): said before anything is done, never
		// closed under, its own question about it declined - and closed as ever once the download is whole
		void Downloading()
		{
			const int size = 24 * 1024 * 1024;
			const string archive = "Big Mod-1234-1-0.7z";
			var quick = false;
			using var server = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
			server.Start();
			var port = ((System.Net.IPEndPoint)server.LocalEndpoint).Port;
			void Give(System.Net.Sockets.TcpClient a_to)
			{
				try {
					using (a_to) {
						using var stream = a_to.GetStream();
						var asked = new StringBuilder();
						for (int b; !asked.ToString().EndsWith("\r\n\r\n", StringComparison.Ordinal) && (b = stream.ReadByte()) >= 0;) {
							asked.Append((char)b);
						}
						stream.Write(Encoding.ASCII.GetBytes($"HTTP/1.1 200 OK\r\nContent-Type: application/octet-stream\r\nContent-Length: {size}\r\nContent-Disposition: attachment; filename=\"{archive}\"\r\nConnection: close\r\n\r\n"));
						if (asked.ToString().StartsWith("HEAD", StringComparison.Ordinal)) {
							return;
						}
						var piece = new byte[16 * 1024];
						for (var sent = 0; sent < size; sent += piece.Length) {
							stream.Write(piece);
							if (!Volatile.Read(ref quick)) {
								Thread.Sleep(60);
							}
						}
					}
				} catch (Exception e) when (e is IOException or System.Net.Sockets.SocketException) {
					Console.WriteLine("(the server's end: " + e.Message + ")");
				}
			}
			_ = Task.Run(() => {
				try {
					while (true) {
						var to = server.AcceptTcpClient();
						_ = Task.Run(() => Give(to));
					}
				} catch (Exception e) when (e is System.Net.Sockets.SocketException or ObjectDisposedException or InvalidOperationException) {
					// (over)
				}
			});
			var plugin = Path.Combine(home, "plugins", "live_download.py");
			File.WriteAllText(plugin, $$"""
				import mobase

				class Download(mobase.IPlugin):
				    def __init__(self):
				        super().__init__()
				    def init(self, organizer):
				        organizer.onUserInterfaceInitialized(lambda window: organizer.downloadManager().startDownloadURLs(["http://127.0.0.1:{{port}}/Big%20Mod-1234-1-0.7z"]))
				        return True
				    def name(self):
				        return "Live download"
				    def author(self):
				        return "tests"
				    def description(self):
				        return "starts a download"
				    def version(self):
				        return mobase.VersionInfo(1, 0, 0)
				    def settings(self):
				        return []

				def createPlugin():
				    return Download()
				""");
			var file = Mo2Instance.Load(exePath, instance);
			var busy = Mo2Control.BusyWait;
			using var p = Process.Start(new ProcessStartInfo(exePath, "-p Live") { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = home })!;
			try {
				long Length() => Directory.Exists(file.DownloadsDir) ? Directory.GetFiles(file.DownloadsDir, "Big Mod*").Where(x => !x.EndsWith(".meta", StringComparison.OrdinalIgnoreCase)).Select(x => new FileInfo(x).Length).DefaultIfEmpty(0).Max() : 0;
				Soon(() => Length() > 0 ? "" : null, "the download under way", 90);
				Thread.Sleep(2000);
				Console.WriteLine("in its downloads: " + string.Join(", ", Directory.GetFiles(file.DownloadsDir).Select(x => $"{Path.GetFileName(x)} ({new FileInfo(x).Length})")));
				var checks = Ask("check --setup Live");
				Check(checks.Exit == 1 && checks.Out.Contains("Mod Organizer is downloading (", StringComparison.Ordinal) && checks.Out.Contains("Big Mod", StringComparison.Ordinal), "the check names it");
				Check(Ask("run --setup Live").Exit == 1 && !p.HasExited, "no run starts over it, and Mod Organizer stays");
				// (what a close that began before the download comes to)
				Mo2Control.BusyWait = TimeSpan.FromSeconds(8);
				var held = "";
				try {
					new Mo2Control(file, "Live", RunLog.Null) { AllowCloseTheirs = true }.Close(TimeSpan.FromSeconds(30));
				} catch (Mo2BusyException e) {
					held = e.Message;
				}
				Console.WriteLine("closing it meanwhile: " + held);
				Check(held.Contains("never closed under it", StringComparison.Ordinal) && !p.HasExited, "never closed under a download: " + held);
				// its own question, as it is
				var before = Length();
				Native.PostMessage(Native.TopWindowsOf([p.Id]).First(h => Native.WindowText(h).Contains("Mod Organizer v2", StringComparison.Ordinal)), Native.WM_CLOSE, 0, 0);
				Uia.Box? asks = null;
				Soon(() => (asks = Uia.Boxes([p.Id]).FirstOrDefault(b => b.Text.Contains("download", StringComparison.OrdinalIgnoreCase))) != null ? "" : null, "its question about the download", 30);
				Console.WriteLine($"it asks: {asks!.Text} | {string.Join(" | ", asks.Buttons.Select(Uia.Name))}");
				var no = Uia.Button(asks.Element, "Cancel", "No");
				Check(no != null && Uia.Press(no), "declined");
				Thread.Sleep(3000);
				Check(!p.HasExited && Length() > before, $"and the download went on: {before} bytes, now {Length()}");
				Volatile.Write(ref quick, true);
				Soon(() => Directory.GetFiles(file.DownloadsDir, "Big Mod*.7z") is [var whole] && new FileInfo(whole).Length == size ? "" : null, "the whole file", 120);
				Mo2Control.BusyWait = busy;
				new Mo2Control(file, "Live", RunLog.Null) { AllowCloseTheirs = true }.Close(TimeSpan.FromSeconds(90));
				Check(p.WaitForExit(2000), "closed once it was whole");
				Check(Ask("check --setup Live").Exit == 0, "and ready");
			} finally {
				Mo2Control.BusyWait = busy;
				if (!p.HasExited) {
					Procs.End(p);
				}
				File.Delete(plugin);
				server.Stop();
			}
		}
		// Root Builder itself in that Mod Organizer: a mod's Root folder is in the game folder while a tool runs and out of it after, and
		// a new file the tool leaves there is not left in the game folder
		void RealRootBuilder()
		{
			static void CopyTree(string a_from, string a_to)
			{
				foreach (var file in Directory.GetFiles(a_from, "*", SearchOption.AllDirectories)) {
					var to = Path.Combine(a_to, Path.GetRelativePath(a_from, file));
					Directory.CreateDirectory(Path.GetDirectoryName(to)!);
					File.Copy(file, to, true);
				}
			}
			CopyTree(Path.Combine(Path.GetFullPath(a_rootBuilder!), "rootbuilder"), Path.Combine(home, "plugins", "rootbuilder"));
			var there = Mo2Instance.Load(exePath, instance);
			Check(there.RootBuilderOn, "Root Builder is seen, its automatic build on as it comes");
			var root1 = Path.Combine(mo2Dir, "mods", "Base Mod", "Root");
			Directory.CreateDirectory(root1);
			File.WriteAllText(Path.Combine(root1, "from the mod.txt"), "from the mod");
			var (deployed, written) = (Path.Combine(game, "from the mod.txt"), Path.Combine(game, "written by the tool.txt"));
			var before = Directory.GetFiles(game).Select(f => Path.GetFileName(f)!).Order(StringComparer.Ordinal).ToList();
			var file = Path.Combine(addOns, "Root.json");
			File.WriteAllText(file, new JsonObject { ["schema"] = 1, ["name"] = "Root", ["author"] = "tests", ["program"] = "LiveTool.exe",
				["arguments"] = $"/d /c dir /b \"{game}\\*.txt\" > \"{data}\\seen in the game folder.txt\" & echo new> \"{written}\" & ping -n 6 127.0.0.1 > nul & copy /b \"{data}\\Base.esp\" \"{data}\\Root.esp\"",
				["output"] = "Out Root", ["makes"] = "Root.esp" }.ToJsonString());
			setup["name"] = "Live root";
			setup["steps"] = new JsonArray();
			Check(AddOns.AddToSetup(setup, AddOns.Read(file, tools)!, "Live") == null, "its add-on taken into the setup");
			setup["keepMo2Open"] = false;
			File.WriteAllText(Path.Combine(setups, "Live root.json"), setup.ToJsonString(new() { WriteIndented = true }));
			var output = setup["steps"]![0]!["settings"]!["output_mod"]!.ToString();
			var changes = Path.Combine(mo2Dir, "overwrite", "Root", "written by the tool.txt");
			void Cleared(string a_when)
			{
				Equal(string.Join(", ", before), string.Join(", ", Directory.GetFiles(game).Select(f => Path.GetFileName(f)!).Order(StringComparer.Ordinal)), a_when + ": the game folder as it was");
				Check(File.ReadAllText(Path.Combine(mo2Dir, "mods", output, "seen in the game folder.txt")).Contains("from the mod.txt", StringComparison.Ordinal), a_when + ": the mod's Root file was there while the tool ran");
				Check(File.Exists(changes), a_when + ": what the tool left in the game folder is in the overwrite's Root folder");
			}
			Check(Ask("run --setup \"Live root\"", 10).Exit == 0, "a run with Root Builder");
			Cleared("a run");
			// cut off while its files are in the game folder: they are Root Builder's to take out, and it does when the next program closes
			Ask("run --setup \"Live root\"", 6, p => {
				Soon(() => Process.GetProcessesByName("LiveTool") is { Length: > 0 } ? "" : null, "the tool at work", 180);
				Thread.Sleep(1500);
				p.Kill();
				foreach (var m in Process.GetProcessesByName("ModOrganizer")) {
					m.Kill();
				}
			});
			Check(File.Exists(deployed), "(cut off with the build in the game folder)");
			Check(Ask("restore", 6).Exit == 0, "put back");
			Console.WriteLine("after the put-back the mod's Root file is " + (File.Exists(deployed) ? "still in the game folder" : "out of the game folder"));
			Check(Ask("run --setup \"Live root\"", 10).Exit == 0, "a run after the one that was cut off");
			Cleared("the run after it");
			// each way it can be switched: what this program says of it, against whether the mod's file is in the game folder while a tool runs
			var iniFile = Path.Combine(instance, "ModOrganizer.ini");
			var asItCame = File.ReadAllText(iniFile);
			static string With(string a_ini, string a_section, string a_key, string a_value)
			{
				var lines = a_ini.Replace("\r\n", "\n", StringComparison.Ordinal).TrimEnd('\n').Split('\n').ToList();
				var at = lines.IndexOf($"[{a_section}]");
				if (at < 0) {
					lines.AddRange(["", $"[{a_section}]"]);
					at = lines.Count - 1;
				}
				var end = lines.FindIndex(at + 1, l => l.StartsWith('['));
				var own = lines.FindIndex(at + 1, (end < 0 ? lines.Count : end) - at - 1, l => l.StartsWith(a_key + "=", StringComparison.OrdinalIgnoreCase));
				if (own >= 0) {
					lines[own] = a_key + "=" + a_value;
				} else {
					lines.Insert(at + 1, a_key + "=" + a_value);
				}
				return string.Join("\r\n", lines) + "\r\n";
			}
			var wrong = new List<string>();
			foreach (var (section, key) in new[] { ("Plugins", @"RootBuilder\autobuild"), ("Plugins", @"RootBuilder\enabled"), ("PluginPersistance", @"RootBuilder\enabled"),
				("PluginPersistance", @"RootBuilder%20Autobuild\enabled"), ("PluginPersistance", @"RootBuilder%20Build%20Tool\enabled"), ("PluginPersistance", @"Python%20Proxy\enabled") }) {
				File.WriteAllText(iniFile, With(asItCame, section, key, "false"));
				File.Delete(Path.Combine(mo2Dir, "mods", output, "seen in the game folder.txt"));
				var says = Mo2Instance.Load(exePath, instance).RootBuilderOn;
				var ran = Ask("run --setup \"Live root\"", 10).Exit;
				var seen = Path.Combine(mo2Dir, "mods", output, "seen in the game folder.txt");
				var placed = ran != 0 ? "(the run failed)" : File.ReadAllText(seen).Contains("from the mod.txt", StringComparison.Ordinal) ? "True" : "False";
				Console.WriteLine($"ROOT BUILDER with [{section}] {key}=false: put in {placed}, this program says {says}");
				if (placed != says.ToString()) {
					wrong.Add($"[{section}] {key}");
				}
				File.Delete(written);
				File.Delete(deployed);
				File.Delete(changes);
			}
			// and a program that lies in a Root folder alone, as a game starter can: started by an entry that names its place in the game folder,
			// in each of the three ways Root Builder puts a file there
			File.Copy(Path.Combine(Environment.SystemDirectory, "cmd.exe"), Path.Combine(root1, "RootOnly.exe"), true);
			var rooted = Path.Combine(game, "RootOnly.exe");
			foreach (var way in new[] { "copyfiles", "linkfiles", "usvfsfiles" }) {
				var set = ToolFinder.WithExecutable(asItCame, "Rooted", rooted, "/d /c ping -n 5 127.0.0.1");
				foreach (var key in new[] { "copyfiles", "linkfiles", "usvfsfiles" }) {
					set = With(set, "Plugins", "RootBuilder\\" + key, key == way ? "**" : "");
				}
				File.WriteAllText(iniFile, With(set, "Plugins", @"RootBuilder\migrated", "true"));
				var its = Mo2Instance.Load(exePath, instance);
				var control = new Mo2Control(its, "Live", RunLog.Null) { AllowCloseTheirs = true };
				var how = "started";
				try {
					using var p = control.RunExecutable("Rooted", "RootOnly.exe", null, default, TimeSpan.FromMinutes(2));
					how += File.Exists(rooted) ? ", its file on the disk" : ", no file on the disk";
					p.WaitForExit(30_000);
				} catch (StepFailedException e) {
					how = "not started: " + e.Message;
				}
				control.Close(TimeSpan.FromSeconds(90));
				Console.WriteLine($"ROOT BUILDER by {way}: {(how.Length > 300 ? how[..300] : how)}; this program says it will be there: {its.RootOnDisk("RootOnly.exe")}; left over: {File.Exists(rooted)}");
				if (how.StartsWith("started", StringComparison.Ordinal) != its.RootOnDisk("RootOnly.exe")) {
					wrong.Add("a program in a Root folder, by " + way);
				}
				File.Delete(rooted);
			}
			File.WriteAllText(iniFile, asItCame);
			Check(wrong.Count == 0, "told wrong: " + string.Join(", ", wrong));
		}
		// Every command that starts, stops, repeats or takes back a run, with each of its options: its exit code, its words, the one JSON
		// object it promises, and how Mod Organizer's lists stand after it. The same again while a run goes, from a second copy of the program
		void EveryCommand()
		{
			var (first, second) = (setup["steps"]![0]!["step"]!.ToString(), setup["steps"]![1]!["step"]!.ToString());
			// (every run is undone at the end: each keeps its backup)
			setup["keepBackups"] = 0;
			Save(false);
			var untouched = Lists();
			var runs = Path.Combine(programDir, Brand.Name + " Data", "Runs");
			int Made() => Directory.Exists(runs) ? Directory.GetDirectories(runs, "2*").Length : 0;
			// what it says, and never a stack trace
			string Said(string a_line, int a_exit, string a_words)
			{
				var (exit, text) = Ask(a_line);
				Check(exit == a_exit && text.Contains(a_words, StringComparison.OrdinalIgnoreCase), $"{a_line}: exit {a_exit} and \"{a_words}\"");
				Check(!text.Contains("   at ", StringComparison.Ordinal) && !text.Contains("something went wrong", StringComparison.Ordinal), a_line + ": in plain words");
				return text;
			}
			// one JSON object and nothing else
			JsonObject Object(string a_line, int a_exit, Action<Process>? a_meanwhile = null)
			{
				var (exit, text) = Ask(a_line + " --json", 8, a_meanwhile);
				var o = JsonNode.Parse(text)!.AsObject();
				Check(exit == a_exit && o["schema"]!.GetValue<int>() == Reports.Schema && o["program"]!.ToString() == Brand.Name && o["command"]!.ToString() == a_line.Split(' ')[0], $"{a_line} --json: exit {a_exit}, one object of that command");
				return o;
			}
			// a run that ended, and which of the two steps it did
			void Ran(string a_line, params string[] a_done)
			{
				var o = Object(a_line, 0);
				Equal(string.Join(",", a_done), string.Join(",", o["run"]!["steps"]!.AsArray().Where(s => s!["state"]!.ToString() == "done").Select(s => s!["key"]!.ToString())), a_line + ": the steps it did");
				Equal("finished", o["state"]!.ToString(), a_line);
			}

			// nothing has run yet
			Said("retry --setup Live", 1, "no run to start again");
			Said("undo --setup Live", 0, "nothing to undo");
			foreach (var line in new[] { "restore", "restore --setup Live", "restore --late-start-settled" }) {
				Said(line, 0, "nothing to put back");
			}
			foreach (var line in new[] { "stop", "stop-after" }) {
				Said(line, 0, "no run is going");
				Said($"{line} --run \"{Path.Combine(runs, "20260101 000000")}\"", 0, "no longer going");
			}
			Said("status", 0, "");

			// what is typed wrong starts nothing and changes nothing
			File.WriteAllText(Path.Combine(setups, "Damaged.json"), "{ \"steps\": 5 ");
			foreach (var line in new[] { "run", "run --setup", "run --setup --json", "run --setup \"Not There\"", $"run --setup \"{Path.Combine(root, "Größer & 'anders' дом", "x.json")}\"", "run --setup Live --only", "run --setup Live --only nothing",
				$"run --setup Live --only {first} --from {second}", "run --setup Live --setup Live", "run --setup Live --look", "run Live", $"run --setup Live --from {second} --until {first}", "retry", "retry --setup \"Not There\"", "retry --setup Live --from x",
				"undo", "undo --setup \"Not There\"", "undo --setup Live --json", "restore --setup", "restore --look", "stop now", "stop --run", "stop-after --run", "stop --setup Live", "--setup Live" }) {
				var (exit, text) = Ask(line);
				Check(exit is 1 or 3 && text.Trim().Length > 10 && !text.Contains("   at ", StringComparison.Ordinal), line + ": refused in words");
			}
			foreach (var line in new[] { "run --setup Damaged", "retry --setup Damaged" }) {
				var (exit, text) = Ask(line);
				Check(exit is 1 or 3 && text.Trim().Length > 10 && !text.Contains("   at ", StringComparison.Ordinal), line + ": refused in words");
			}
			Check(Object("run --setup \"Not There\"", 3)["error"]!.ToString().Length > 10 && Object("retry --setup Live", 1)["error"]!.ToString().Contains("no run", StringComparison.Ordinal), "a refusal as the one object too");
			File.Delete(Path.Combine(setups, "Damaged.json"));
			Check(Made() == 0 && Lists() == untouched, "nothing was started by any of it");

			// each choice of steps, by a step's key and as the window names it; the setup by its name and by its file
			Ran($"run --setup Live --only {first}", first);
			Ran($"run --setup Live --only Two", second);
			Ran($"run --setup Live --from {second}", second);
			Ran($"run --setup Live --until {first}", first);
			Ran($"run --setup Live --from {first} --until {second}", first, second);
			Ran($"run --setup \"{Path.Combine(setups, "Live.json")}\"", first, second);
			Whole("each choice of steps");
			var settled = Lists();
			Said("retry --setup Live", 1, "");
			Equal(settled, Lists(), "a run that ended well is not run again");

			// while a run goes: every other command answers, none gets in its way; and a stop by the folder of another run is none
			void AtWork(string a_tool) => Soon(() => Process.GetProcessesByName(a_tool) is { Length: > 0 } ? "" : null, a_tool + " at work", 180);
			File.WriteAllText(longer, "");
			var stopped = Ask("run --setup Live", 8, p => {
				AtWork("LiveTool");
				Equal(5, Ask("status").Exit, "status: a run is going");
				Object("status", 5);
				Said("run --setup Live", 1, "another run is going");
				Check(!Object("run --setup Live", 1)["started"]!.GetValue<bool>(), "nor as JSON");
				Said("retry --setup Live", 1, "another run is going");
				Said("undo --setup Live", 1, "");
				Said("restore", 0, "nothing to put back");
				Said($"stop --run \"{Path.Combine(runs, "20260101 000000")}\"", 0, "no longer going");
				Check(!p.HasExited, "and it goes on");
				Said($"stop-after --run \"{LastLog()}\"", 0, "after the running step");
				File.Delete(longer);
			});
			Check(stopped.Exit == 2, "stopped after the step in hand: exit 2");
			Equal(settled, Lists(), "with the lists as they were");
			// on from the step that did not come any more
			Ran("retry --setup Live", second);
			foreach (var (line, tool, steps) in new[] { ("stop", "LiveTool", 2), ("stop-after", "LiveTool", 1), ("stop --run", "LiveNetTool", 1) }) {
				var ended = Object("run --setup Live", 2, _ => {
					AtWork(tool);
					Said(line.EndsWith("--run", StringComparison.Ordinal) ? $"{line} \"{LastLog()}\"" : line, 0, "asked to stop");
				});
				Equal("stopped", ended["state"]!.ToString(), line);
				Equal(settled, Lists(), line + ": the lists as they were");
				Ran("retry --setup Live", steps == 2 ? [first, second] : [second]);
			}
			Whole("after the stops");

			// cut off: nothing starts over it and nothing takes it back, it is told, and the put-back brings the lists back
			foreach (var back in new[] { "restore", "restore --setup Live --late-start-settled" }) {
				settled = Lists();
				Ask("run --setup Live", 4, p => {
					AtWork("LiveTool");
					Thread.Sleep(1500);
					p.Kill();
					foreach (var m in Process.GetProcessesByName("ModOrganizer")) {
						m.Kill();
					}
				});
				Check(Lists() != settled, "(cut off with outputs switched off)");
				Said("status", 1, "");
				Said("run --setup Live", 1, "put the profile back first");
				Said("retry --setup Live", 1, "put the profile back first");
				Said("undo --setup Live", 1, "put the profile back first");
				Said(back, 0, "");
				Equal(settled, Lists(), back + ": the lists as before it");
				Said("status", 0, "");
			}
			// and every run taken back, the last one first, until none is left
			for (var i = 0; ; ++i) {
				var (exit, text) = Ask("undo --setup Live");
				Check(exit == 0 && i < 40, "undone");
				if (text.Contains("nothing to undo", StringComparison.Ordinal)) {
					Console.WriteLine($"{i} runs undone");
					break;
				}
			}
			Equal(untouched, Lists(), "every run undone: the lists as before the first");

			// the window, from the program alone; a second start brings that one up and ends; closed, it ends well
			using (var window = Process.Start(new ProcessStartInfo(a_program) { UseShellExecute = false, WorkingDirectory = programDir })!) {
				nint Shown() => Native.TopWindowsOf([window.Id]).FirstOrDefault(h => Native.WindowText(h).Contains(Brand.Name, StringComparison.Ordinal));
				Soon(() => Shown() != 0 ? "" : null, "its window", 90);
				Thread.Sleep(3000);
				foreach (var line in new[] { "", $"--for-profile Live --mo2 \"{exePath}\" --base \"{instance}\"" }) {
					using var again = Process.Start(new ProcessStartInfo(a_program, line) { UseShellExecute = false, WorkingDirectory = programDir })!;
					Check(again.WaitForExit(60_000) && again.ExitCode == 0 && !window.HasExited, $"a second start ({line}) hands over to the first");
				}
				Native.PostMessage(Shown(), Native.WM_CLOSE, 0, 0);
				Check(window.WaitForExit(60_000) && window.ExitCode == 0, "closed, it ends with 0");
			}
			Check(!File.Exists(Path.Combine(programDir, Brand.Name + " Data", "crash.txt")), "and no error of its own was written down");
			// the page's pictures, drawn with no window: the folder named, or a refusal
			var pictures = Path.Combine(root, "Page pictures");
			Directory.CreateDirectory(pictures);
			var drawn = Ask($"--page \"{pictures}\"");
			Check(drawn.Exit == 0 && Directory.GetFiles(pictures, "*.png", SearchOption.AllDirectories).Length > 0, "the page's pictures are drawn: " + Directory.GetFiles(pictures).Length);
			Check(Ask("--page --states").Exit == 1, "no folder named: refused");
		}
		// The same runs on an instance of an installed Mod Organizer: named on every start, whichever instance this Windows user
		// opened last, its lists and outputs where its settings say
		void Installed()
		{
			Check(Mo2Instance.GlobalInstances().Any(i => Files.SamePath(i, instance)), "the instance is offered for a new setup");
			Check(Mo2Instance.Load(exePath, instance).GlobalName == "Live one", "and known by its name");
			Check(Ask("check --setup Live").Exit == 0, "ready");
			Check(Ask("run --setup Live").Exit == 0, "a run");
			Whole("a run");
			var settled = Lists();
			Mo2MenuEntry.Add(Mo2Instance.Load(exePath, instance), a_program);
			Save(true);
			using var key = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(@"Software\Mod Organizer Team\Mod Organizer");
			var was = key.GetValue("CurrentInstance");
			key.SetValue("CurrentInstance", "Another");
			try {
				Check(Ask("run --setup Live").Exit == 0, "a run that keeps Mod Organizer open, with another instance opened last");
				Whole("kept open");
				Equal(1, File.ReadAllText(Path.Combine(LastLog(), "log.txt")).Split("starting Mod Organizer").Length - 1, "one start of Mod Organizer for both tools");
				Equal("Another", key.GetValue("CurrentInstance") as string ?? "", "the instance opened last is still that one");
			} finally {
				if (was == null) {
					key.DeleteValue("CurrentInstance", false);
				} else {
					key.SetValue("CurrentInstance", was);
				}
			}
			Equal(settled, Lists(), "the lists as before it");
			Save(false);
			Ask("run --setup Live", 4, p => {
				Soon(() => Process.GetProcessesByName("LiveTool") is { Length: > 0 } ? "" : null, "the tool at work", 180);
				Thread.Sleep(1500);
				p.Kill();
				foreach (var m in Process.GetProcessesByName("ModOrganizer")) {
					m.Kill();
				}
			});
			Check(Ask("restore").Exit == 0, "put back");
			Equal(settled, Lists(), "the lists as before the run that was cut off");
			Check(Ask("undo --setup Live").Exit == 0, "the last run undone");
			Equal(settled, Lists(), "the lists after an undo");
			Check(!Directory.Exists(Path.Combine(home, "mods")) && !Directory.Exists(Path.Combine(home, "profiles")) && !File.Exists(Path.Combine(home, "ModOrganizer.ini")), "nothing made beside the program, as if it were portable");
		}
		// A modlist of thousands in the real Mod Organizer, with the names players give (separators, other alphabets, brackets and signs):
		// what a run of two tools takes there, and that the lists are the player's after it, after a Stop and after an undo
		void Thousands()
		{
			var clock = Stopwatch.StartNew();
			var any = new Random(4788);
			string[] first = ["Skyrim", "Whiterun", "Embers", "Lux", "JK's", "Nordic", "Better", "Realistic", "[NoDelete]", "Größere", "Морфал", "魔法", "Rally's", "(-Onur-)", "Çelik", "4K", "3BA"];
			string[] second = ["Dragons", "Overhaul", "Patch", "Textures", "Hub", "Interiors", "& Clutter", "Resources", "SE - Main", "UI", "鎧", "Клятвы", "50% Less", "Voices", "x Lux Patch", "Retexture"];
			var (mods, on, off) = (new List<string>(), new List<string>(), new List<string>());
			for (var n = 0; n < a_big; ++n) {
				var separator = n % 30 == 0;
				var name = separator ? $"##-= {first[any.Next(first.Length)]} {n} =-_separator" : $"{first[any.Next(first.Length)]} {second[any.Next(second.Length)]} {n}" + (n % 97 == 0 ? new string('x', 90) : "");
				var dir = Path.Combine(mo2Dir, "mods", name);
				Directory.CreateDirectory(dir);
				File.WriteAllText(Path.Combine(dir, "meta.ini"), "[General]\r\nmodid=" + n + "\r\nversion=1.0\r\n");
				var ticked = !separator && n % 9 != 0;
				mods.Add((ticked ? "+" : "-") + name);
				if (separator) {
					continue;
				}
				for (var file = any.Next(1, 30); file > 0; --file) {
					var at = Path.Combine(dir, file % 3 == 0 ? "meshes" : "textures", "set " + (n % 50));
					Directory.CreateDirectory(at);
					File.WriteAllBytes(Path.Combine(at, $"{n} {file}.{(file % 3 == 0 ? "nif" : "dds")}"), [1, 2, 3]);
				}
				if (n % 3 != 0) {
					var plugin = $"Mod {n} {second[n % 4]}.esp";
					BigPlugin(Path.Combine(dir, plugin), false, true, on.Count > 5 && n % 2 == 0 ? ["Skyrim.esm", on[any.Next(on.Count)]] : ["Skyrim.esm"]);
					(ticked ? on : off).Add(plugin);
				}
			}
			var list = Path.Combine(profile, "modlist.txt");
			File.WriteAllText(list, File.ReadAllText(list) + string.Join("\r\n", mods) + "\r\n");
			File.AppendAllText(Path.Combine(profile, "plugins.txt"), string.Join("\r\n", on.Select(x => "*" + x)) + "\r\n");
			File.AppendAllText(Path.Combine(profile, "loadorder.txt"), string.Join("\r\n", on) + "\r\n");
			Console.WriteLine($"{mods.Count} mods and {on.Count} plugins made in {clock.Elapsed.TotalSeconds:0} s");
			(int Exit, string Out) Took(string a_line, Action<Process>? a_meanwhile = null)
			{
				clock.Restart();
				var r = Ask(a_line, 25, a_meanwhile);
				Console.WriteLine($"TOOK {clock.Elapsed.TotalSeconds:0} s: {a_line}");
				return r;
			}
			Check(Took("check --setup Live").Exit == 0, "ready");
			Check(Took("run --setup Live").Exit == 0, "a run");
			Whole("a run");
			string Players() => string.Join("\n", Lists().Split('\n').Where(l => !l.Contains("Out One", StringComparison.Ordinal) && !l.Contains("Out Two", StringComparison.Ordinal) && l is not ("*One.esp" or "*Two.esp")));
			var settled = Players();
			Equal(mods.Count, settled.Split('\n').Count(l => mods.Contains(l)), "every mod stands in the list as it was made, ticked or not");
			Check(on.All(x => settled.Contains("*" + x, StringComparison.Ordinal)), "and every plugin is ticked");
			Check(Took("run --setup Live").Exit == 0, "a second run");
			Whole("a second run");
			Equal(settled, Players(), "nothing of the player's has moved");
			var before = Lists();
			var stopped = Took("run --setup Live", p => {
				Soon(() => Process.GetProcessesByName("LiveTool") is { Length: > 0 } ? "" : null, "the tool at work", 300);
				Commands.Send(LastLog(), "stop");
			});
			Equal(2, stopped.Exit, "stopped");
			Equal(before, Lists(), "all as it was after a Stop");
			Check(Took("undo --setup Live").Exit == 0, "undone");
			Equal(settled, Players(), "and nothing of the player's moved by it");
			Check(Took("dryrun --setup Live").Exit == 0, "a dry run");
			Mo2MenuEntry.Add(Mo2Instance.Load(exePath, instance), a_program);
			Save(true);
			Check(Took("run --setup Live").Exit == 0, "a run that keeps Mod Organizer open");
			Equal(settled, Players(), "nor by one that keeps it open");
			Check(!new[] { "ModOrganizer", "LiveTool", "LiveNetTool" }.Any(x => Process.GetProcessesByName(x).Length > 0), "nothing left open");
		}
		try {
			Save(false);
			if (a_installed) {
				Installed();
				Console.WriteLine("\n=== LIVE, INSTALLED: ALL AS IT SHOULD BE ===");
				return 0;
			}
			if (a_big > 0) {
				Thousands();
				Console.WriteLine("\n=== LIVE, THOUSANDS OF MODS: ALL AS IT SHOULD BE ===");
				return 0;
			}
			if (a_commands) {
				EveryCommand();
				Console.WriteLine("\n=== LIVE, EVERY COMMAND: ALL AS IT SHOULD BE ===");
				return 0;
			}
			if (a_night) {
				RealNight();
				Console.WriteLine("\n=== LIVE, A WHOLE NIGHT: ALL AS IT SHOULD BE ===");
				return 0;
			}
			if (a_easyLod != null) {
				RealEasyLod();
				Console.WriteLine("\n=== LIVE, EASYLOD: ALL AS IT SHOULD BE ===");
				return 0;
			}
			if (a_acmos != null) {
				RealAcmos();
				Console.WriteLine("\n=== LIVE, ACMOS: ALL AS IT SHOULD BE ===");
				return 0;
			}
			if (a_rootBuilder != null) {
				Downloading();
				RealRootBuilder();
				Console.WriteLine("\n=== LIVE, ROOT BUILDER: ALL AS IT SHOULD BE ===");
				return 0;
			}
			if (a_synthesis != null) {
				// (the list outside Mod Organizer is the one of this Windows' user)
				var outside = Path.Combine(appData, "plugins.txt");
				var before = File.ReadAllBytes(outside);
				try {
					RealSynthesis();
				} finally {
					File.WriteAllBytes(outside, before);
				}
				Console.WriteLine("\n=== LIVE, SYNTHESIS: ALL AS IT SHOULD BE ===");
				return 0;
			}
			Check(Ask("check --setup Live").Exit == 0, "ready");
			Check(Ask("run --setup Live").Exit == 0, "a run");
			Whole("a run");
			Questions();
			// once more, over its own outputs
			Check(Ask("run --setup Live").Exit == 0, "a second run");
			Whole("a second run");
			var settled = Lists();
			// Mod Organizer kept open, with the companion in it
			Mo2MenuEntry.Add(Mo2Instance.Load(exePath, instance), a_program);
			ClosedAsItStarts([0, 40, 150, 400, 1000, 2200]);
			Save(true);
			var kept = Ask("run --setup Live");
			Check(kept.Exit == 0, "a run that keeps Mod Organizer open");
			Whole("kept open");
			Equal(settled, Lists(), "the lists as before it");
			var log = File.ReadAllText(Path.Combine(LastLog(), "log.txt"));
			Equal(1, log.Split("starting Mod Organizer").Length - 1, "one start of Mod Organizer for both tools");
			// cut off in the middle of a tool: the program and Mod Organizer both ended hard, then put back
			Save(false);
			Ask("run --setup Live", 4, p => {
				Soon(() => Process.GetProcessesByName("LiveTool") is { Length: > 0 } ? "" : null, "the tool at work", 180);
				// (at work, not at its very start: one whose Mod Organizer goes as it starts never gets into the virtual folder)
				Thread.Sleep(1500);
				p.Kill();
				foreach (var m in Process.GetProcessesByName("ModOrganizer")) {
					m.Kill();
				}
			});
			Check(Lists() != settled, "(the run was cut off with outputs switched off)");
			Check(Ask("restore").Exit == 0, "put back");
			Console.WriteLine(string.Join("\n", File.ReadAllLines(Path.Combine(LastLog(), "log.txt")).TakeLast(14)));
			Check(Directory.GetFiles(Path.Combine(mo2Dir, "overwrite"), "*", SearchOption.AllDirectories).Length == 0, "nothing of the tool that was cut off left in overwrite");
			Equal(settled, Lists(), "the lists as before the run that was cut off");
			Check(File.Exists(Out(one, "One.esp")) && File.Exists(Out(two, "Two.esp")), "and the old outputs are there");
			// another instance entered as the current one of this Windows user
			using (var key = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(@"Software\Mod Organizer Team\Mod Organizer")) {
				var was = key.GetValue("CurrentInstance");
				key.SetValue("CurrentInstance", "Another");
				try {
					Check(Ask("run --setup Live").Exit == 0, "a run with another instance as the current one");
					Whole("another instance");
					Check(!File.Exists(Path.Combine(home, "portable.txt")), "and its lock is gone");
				} finally {
					if (was == null) {
						key.DeleteValue("CurrentInstance", false);
					} else {
						key.SetValue("CurrentInstance", was);
					}
				}
			}
			Check(Ask("undo --setup Live").Exit == 0, "the last run undone");
			Equal(settled, Lists(), "the lists after an undo");
			CutOff();
			if (a_pgPatcher != null && a_pandora != null) {
				RealTools();
			}
			Console.WriteLine("\n=== LIVE: ALL AS IT SHOULD BE ===");
			return 0;
		} catch (Exception e) when (e is InvalidOperationException or IOException) {
			Console.WriteLine("\n=== LIVE FAILED: " + e.Message + " ===");
			foreach (var dir in new[] { data, Path.Combine(mo2Dir, "overwrite"), Path.Combine(mo2Dir, "mods", one), Path.Combine(mo2Dir, "mods", two) }.Where(Directory.Exists)) {
				Console.WriteLine(dir + ": " + string.Join(", ", Directory.GetFiles(dir, "*", SearchOption.AllDirectories).Select(x => Path.GetRelativePath(dir, x))));
			}
			var more = new[] { a_pgPatcher, a_pandora, a_synthesis }.OfType<string>().Where(Directory.Exists).SelectMany(d => Directory.GetFiles(d, "*.log", SearchOption.AllDirectories));
			foreach (var log in new[] { Path.Combine(LastLog(), "log.txt"), Path.Combine(instance, "logs", "mo_interface.log") }.Concat(more).Where(File.Exists)) {
				Console.WriteLine($"\n--- {log}\n" + string.Join("\n", Files.ReadSharedText(log).Split('\n').TakeLast(120)));
			}
			return 1;
		}
	}

	// A setup with every tool in the program's data folder, for the pictures of its window: "-setup <data folder>". The Mod
	// Organizer behind it is a made-up one, and stays where it is
	static int MakeSetup(string a_data)
	{
#pragma warning disable CA2000 // left there on purpose: the pictures are drawn after this has ended
		var f = new FakeMo2();
#pragma warning restore CA2000
		var ini = Path.Combine(f.Instance, "ModOrganizer.ini");
		var text = File.ReadAllText(ini);
		foreach (var tool in new[] { "Synthesis.exe", "PGPatcher.exe", "xLODGenx64.exe", "TexGenx64.exe", "DynDOLODx64.exe", "Pandora Behaviour Engine+.exe" }) {
			var file = Path.Combine(f.Root, "Tools", tool);
			Directory.CreateDirectory(Path.GetDirectoryName(file)!);
			File.WriteAllText(file, "");
			text = ToolFinder.WithExecutable(text, Path.GetFileNameWithoutExtension(tool).Replace("x64", "", StringComparison.Ordinal), file, "");
		}
		File.WriteAllText(ini, text);
		Directory.CreateDirectory(Path.Combine(a_data, "Setups"));
		var made = SetupMaker.Make(f.Exe, f.Instance, "Test", "My setup", a_data);
		File.WriteAllText(Path.Combine(a_data, "Setups", "My setup.json"), made.Root.ToJsonString(new() { WriteIndented = true }));
		Console.WriteLine("steps: " + string.Join(", ", made.Steps.Select(s => s.Key)));
		return 0;
	}
}
