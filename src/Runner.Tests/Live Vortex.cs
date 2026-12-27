// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
using System.Diagnostics;
using System.IO;
using System.Text.Json.Nodes;

namespace ToolRunner.Tests;

// The finished program and the real Vortex, on a made-up game:
//   Runner.Tests.exe --live-vortex <Vortex.exe> <Tool Runner.exe> [arguments for Vortex]
// Vortex gets a data folder and a user folder of the test's own (VORTEX_E2E, ELECTRON_USERDATA), so the player's own Vortex is not
// touched. Two small tools of a mod write into Data; the second holds a file the first one and a mod of the player's hold too. Then: a run
// and its undo; the program ended in the middle of a tool, and Vortex with it, as when the PC goes down; Vortex alone ended under a run.
// After each the game folder, the mods and what is on in Vortex are compared with what was there before
public static partial class Program
{
	static int LiveVortex(string a_vortex, string a_program, string a_args)
	{
		if (Procs.Running(Vortex.Program)) {
			Console.WriteLine("Vortex is open on this PC - close it first: a second one of the same user is not started");
			return 2;
		}
		// (short and plain: a tool's command line goes through cmd)
		var root = Path.Combine(Path.GetTempPath(), "TRV" + Guid.NewGuid().ToString("N")[..6]);
		string Dir(params string[] a_parts) => Directory.CreateDirectory(Path.Combine([root, .. a_parts])).FullName;
		var (game, data, mods, user) = (Dir("Game"), Dir("Game", "Data"), Dir("Mods"), Dir("User"));
		var roaming = Dir("User", "AppData", "Roaming");
		var vortexData = Dir("User", "AppData", "Roaming", "vortex");
		foreach (var d in new[] { Dir("User", "AppData", "Local"), Dir("User", "Documents"), Dir("User", "Desktop") }) {
			_ = d;
		}
		foreach (var (name, value) in new[] { ("USERPROFILE", user), ("APPDATA", roaming), ("LOCALAPPDATA", Path.Combine(user, "AppData", "Local")), ("VORTEX_E2E", "1"), ("ELECTRON_USERDATA", vortexData), ("ELECTRON_APPDATA", roaming) }) {
			Environment.SetEnvironmentVariable(name, value);
		}
		var head = new byte[512];
		"MZ"u8.CopyTo(head);
		head[0x3C] = 0x40;
		"PE\0\0"u8.CopyTo(head.AsSpan(0x40));
		(head[0x44], head[0x45]) = (0x64, 0x86);
		foreach (var name in new[] { "SkyrimSE.exe", "SkyrimSELauncher.exe" }) {
			File.WriteAllBytes(Path.Combine(game, name), head);
		}
		foreach (var name in new[] { "binkw64.dll", "steam_api64.dll" }) {
			File.WriteAllText(Path.Combine(game, name), "");
		}
		foreach (var name in new[] { "Skyrim.esm", "Update.esm", "Dawnguard.esm", "HearthFires.esm", "Dragonborn.esm" }) {
			FakeMo2.Plugin(Path.Combine(data, name), true);
		}
		File.WriteAllText(Path.Combine(data, "the player's own.txt"), "mine");
		void Put(string a_mod, string a_rel, string a_text)
		{
			var file = Path.Combine(mods, a_mod, a_rel);
			Directory.CreateDirectory(Path.GetDirectoryName(file)!);
			File.WriteAllText(file, a_text);
		}
		Put("Base Mod", @"textures\shared.txt", "the mod's");
		FakeMo2.Plugin(Path.Combine(mods, "Base Mod", "Base.esp"), false, "Skyrim.esm");
		Put("Zebra Mod", @"textures\only Zebra's.txt", "Zebra's");
		File.WriteAllText(Path.Combine(mods, "__vortex_staging_folder"), "{\"instance\":\"toolrunner\",\"game\":\"skyrimse\"}");
		var tools = Dir("Mods", "Live Tools");
		File.Copy(Path.Combine(Environment.SystemDirectory, "cmd.exe"), Path.Combine(tools, "LiveTool.exe"), true);
		var addOns = Dir("Mods", "Live Tools", "Tool Runner");

		var programDir = Path.GetDirectoryName(Path.GetFullPath(a_program))!;
		var setups = Directory.CreateDirectory(Path.Combine(programDir, Brand.Name + " Data", "Setups")).FullName;
		var setup = new JsonObject {
			["schema"] = 2, ["name"] = "Live", ["mo2"] = new JsonObject { ["exe"] = a_vortex, ["instance"] = vortexData, ["profile"] = "Test" },
			["backups"] = Path.Combine(root, "Backups"), ["minFreeGb"] = 0, ["idleMinutes"] = 2, ["steps"] = new JsonArray(),
		};
		foreach (var name in new[] { "One", "Two" }) {
			var file = Path.Combine(addOns, name + ".json");
			// (the wait stands between the first file and the rest: a cut-off in it leaves a half-done tool)
			var line = $"/d /c mkdir \"{data}\\textures\" 2> nul & type \"{data}\\textures\\shared.txt\" > \"{data}\\seen by {name}.txt\" & ping -n 6 127.0.0.1 > nul & " +
				$"del /f \"{data}\\textures\\shared.txt\" & echo {name}> \"{data}\\textures\\shared.txt\" & copy /b \"{data}\\Base.esp\" \"{data}\\{name}.esp\"";
			File.WriteAllText(file, new JsonObject { ["schema"] = 1, ["name"] = name, ["author"] = "tests", ["program"] = "LiveTool.exe", ["arguments"] = line, ["output"] = "Out " + name, ["makes"] = name + ".esp" }.ToJsonString());
			Check(AddOns.AddToSetup(setup, AddOns.Read(file, tools)!, "Live") is null, "the add-on is taken into the setup");
		}
		var setupFile = Path.Combine(setups, "Live.json");
		File.WriteAllText(setupFile, setup.ToJsonString(new() { WriteIndented = true }));

		static JsonObject Of(params (string Key, JsonNode? Value)[] a_values) => new(a_values.Select(v => KeyValuePair.Create(v.Key, v.Value)));
		string[] all = ["Base Mod", "Zebra Mod", "Live Tools"];
		var had = Path.Combine(root, "state.json");
		File.WriteAllText(had, Of(
			("app", Of(("instanceId", "toolrunner"))),
			("settings", Of(
				("nexus", Of(("associateNXM", false))), ("update", Of(("channel", "none"))), ("automation", Of(("deploy", false))), ("plugins", Of(("autoSort", true))),
				("profiles", Of(("activeProfileId", "p1"), ("nextProfileId", "p1"), ("lastActiveProfile", Of(("skyrimse", "p1"))))),
				("gameMode", Of(("discovered", Of(("skyrimse", Of(("path", game), ("pathSetManually", true), ("store", "steam"), ("tools", Of()))))))),
				("mods", Of(("installPath", Of(("skyrimse", mods))), ("activator", Of(("skyrimse", "hardlink_activator"))))))),
			("persistent", Of(
				("profiles", Of(("p1", Of(("id", "p1"), ("gameId", "skyrimse"), ("name", "Test"), ("lastActivated", 1),
					("modState", Of([.. all.Select(m => (m, (JsonNode?)Of(("enabled", true), ("enabledTime", 1))))])))))),
				("mods", Of(("skyrimse", Of([.. all.Select(m => (m, (JsonNode?)Of(("id", m), ("state", "installed"), ("type", ""), ("installationPath", m), ("attributes", Of(("name", m))))))]))))))).ToJsonString());
		Vortex.Extension.Add(vortexData, a_program);

		var shared = Path.Combine(vortexData, "tool runner");
		var stateFile = Path.Combine(shared, "state.json");
		using var desk = new HiddenDesktop("Tool-Runner-live-vortex");
		Process? vortex = null;
		var fails = 0;
		void Say(string a_text) => Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] {a_text}");
		void Must(bool a_ok, string a_what)
		{
			Say((a_ok ? "  ok    " : "  FAIL  ") + a_what);
			fails += a_ok ? 0 : 1;
		}
		// (Vortex 2 takes its folder from the surroundings, and opens its database twice when it is named the same again)
		var byName = FileVersionInfo.GetVersionInfo(a_vortex).FileMajorPart < 2 ? " --user-data " + Mo2Control.Quote(vortexData) : "";
		void OpenVortex(string a_more = "")
		{
			var from = DateTime.UtcNow;
			File.Delete(stateFile);
			vortex = desk.Start(Mo2Control.Quote(a_vortex) + " " + a_args + byName + a_more, Path.GetDirectoryName(a_vortex)!);
			for (var sw = Stopwatch.StartNew(); !File.Exists(stateFile); Thread.Sleep(250)) {
				Check(!vortex.HasExited && sw.Elapsed < TimeSpan.FromMinutes(3), "Vortex opened and wrote its state: " + string.Join(" | ", desk.Windows().Where(Native.IsWindowVisible).Select(Native.WindowText)));
			}
			Say($"Vortex is open after {(DateTime.UtcNow - from).TotalSeconds:0} s");
			Thread.Sleep(3000);
		}
		void EndVortex()
		{
			Procs.KillTree(vortex!.Id);
			// (a helper of it that outlived it carries the test's own folder in its command line: the player's own Vortex does not)
			foreach (var p in Procs.ByImage(Vortex.Program)) {
				using (p) {
					if (Procs.CommandLine(p.Id)?.Contains(root, StringComparison.OrdinalIgnoreCase) == true) {
						p.Kill(true);
					}
				}
			}
			Thread.Sleep(2000);
		}
		// (the program starts nothing beside a game: one that is open on this PC, another test's as well, is waited for)
		void NoGame()
		{
			for (var told = TimeSpan.Zero; InGame.AnyGame(); Thread.Sleep(5000), told -= TimeSpan.FromSeconds(5)) {
				if (told <= TimeSpan.Zero) {
					Say("a game is open: waiting for it to be closed");
					told = TimeSpan.FromMinutes(5);
				}
			}
		}
		(int Exit, string Out) Ask(string a_line, Action<Process>? a_meanwhile = null, int a_minutes = 10)
		{
			NoGame();
			Say(">>> " + a_line);
			using var p = Process.Start(new ProcessStartInfo(a_program, a_line) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = programDir })!;
			var (reading, errors) = (p.StandardOutput.ReadToEndAsync(), p.StandardError.ReadToEndAsync());
			a_meanwhile?.Invoke(p);
			if (!p.WaitForExit(a_minutes * 60_000)) {
				p.Kill(true);
				Must(false, $"it ended within {a_minutes} minutes");
			}
			var text = Task.WaitAll([reading, errors], 20_000) ? reading.Result + errors.Result : "";
			Console.WriteLine(text.TrimEnd());
			Say($">>> exit {p.ExitCode}");
			return (p.ExitCode, text);
		}
		// what the player has: each file of Data and of the mods with what it holds, the mods that are on, the plugins that are ticked
		SortedDictionary<string, string> Now()
		{
			var found = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
			foreach (var (dir, name) in new[] { (data, "Data"), (mods, "Mods") }) {
				foreach (var f in Files.Under(dir).Where(f => !f.Name.StartsWith("vortex.deployment", StringComparison.OrdinalIgnoreCase) && !f.Name.StartsWith("__", StringComparison.Ordinal))) {
					found[name + "\\" + Path.GetRelativePath(dir, f.FullName)] = f.Length > 100_000 ? f.Length.ToString(System.Globalization.CultureInfo.InvariantCulture) : Convert.ToHexString(File.ReadAllBytes(f.FullName));
				}
			}
			var state = JsonNode.Parse(Files.ReadSharedText(stateFile))!;
			foreach (var m in state["mods"]!.AsArray()) {
				found["Vortex: " + (string)m!["id"]!] = (bool)m["on"]! ? "on" : "off";
			}
			foreach (var l in Files.ReadSharedText((string)state["pluginsTxt"]!).Split('\n').Select(l => l.TrimEnd('\r')).Where(l => l.StartsWith('*'))) {
				found["ticked: " + l[1..]] = "";
			}
			return found;
		}
		void Same(SortedDictionary<string, string> a_was, string a_when)
		{
			var now = Now();
			var differ = a_was.Keys.Union(now.Keys, StringComparer.OrdinalIgnoreCase).Where(k => a_was.GetValueOrDefault(k) != now.GetValueOrDefault(k))
				.Select(k => k + (now.ContainsKey(k) ? a_was.ContainsKey(k) ? " (other)" : " (new)" : " (gone)")).ToList();
			Must(differ.Count == 0, $"{a_when}: all is as it was before{(differ.Count > 0 ? " - " + string.Join(", ", differ.Take(12)) : "")}");
		}
		string Text(string a_rel) => File.Exists(Path.Combine(data, a_rel)) ? File.ReadAllText(Path.Combine(data, a_rel)).Trim() : "(none)";
		// a tool of the run is at work, for the a_nth time
		void AtTool(int a_nth, Process a_run)
		{
			var (seen, on) = (0, false);
			for (var sw = Stopwatch.StartNew(); seen < a_nth && sw.Elapsed < TimeSpan.FromMinutes(5) && !a_run.HasExited; Thread.Sleep(100)) {
				var now = Procs.Pids("LiveTool.exe").Any();
				seen += now && !on ? 1 : 0;
				on = now;
			}
			Must(seen == a_nth, $"tool {a_nth} of the run is at work");
			Thread.Sleep(1500);
		}
		try {
			OpenVortex(" --merge " + Mo2Control.Quote(had));
			// Vortex's first deploy, and the player's own tick
			var own = Mo2Instance.Load(a_vortex, vortexData);
			own.Vortex!.Push("Test", RunLog.Null, CancellationToken.None);
			own.Vortex.Pull("Test");
			new Profile(own, "Test", () => false).ActivatePlugins(["Base Mod"]);
			own.Vortex.Push("Test", RunLog.Null, CancellationToken.None);
			own.Vortex.Ended();
			var before = Now();
			Must(before.ContainsKey("ticked: Base.esp") && before.ContainsKey(@"Data\textures\shared.txt"), "Vortex deployed the mods, Base.esp is ticked: " + string.Join(", ", before.Keys.Where(k => !k.StartsWith("Mods", StringComparison.Ordinal))));

			Must(Ask($"check --setup \"{setupFile}\"").Exit == 0, "the check finds nothing in the way");

			Say("=== a run");
			Must(Ask($"run --setup \"{setupFile}\"").Exit == 0, "it ended well");
			var after = Now();
			Must(Text(@"textures\shared.txt") == "Two", "the later step's file is the one in the game: " + Text(@"textures\shared.txt"));
			Must(Text(@"textures\only Zebra's.txt") == "Zebra's" && Text("the player's own.txt") == "mine", "the other mods' files and the player's own are there");
			Must(after.GetValueOrDefault("Vortex: Out One - Live") == "on" && after.GetValueOrDefault("Vortex: Out Two - Live") == "on", "both outputs are mods of Vortex's, on");
			Must(after.ContainsKey("ticked: One.esp") && after.ContainsKey("ticked: Two.esp"), "their plugins are ticked");
			Must(File.Exists(Path.Combine(mods, "Out Two - Live", "seen by Two.txt")) && File.ReadAllText(Path.Combine(mods, "Out Two - Live", "seen by Two.txt")).Trim() == "One", "the second tool worked on what the first had made");
			Must(File.ReadAllText(Path.Combine(mods, "Base Mod", "textures", "shared.txt")) == "the mod's", "the mod's own copy is untouched");

			Say("=== its undo");
			Must(Ask($"undo --setup \"{setupFile}\"").Exit == 0, "it ended well");
			Same(before, "after the undo");

			Say("=== the PC goes down while the second tool works: the program and Vortex are gone at once");
			_ = Ask($"run --setup \"{setupFile}\"", p => {
				AtTool(2, p);
				p.Kill(true);
				EndVortex();
			});
			OpenVortex();
			Must(Ask("restore").Exit == 0, "the profile is put back");
			Must(Ask($"undo --setup \"{setupFile}\"").Exit == 0, "what the first step had built is undone");
			Same(before, "after the cut-off run");

			Say("=== Vortex alone is ended while the first tool works");
			var (exit, said) = Ask($"run --setup \"{setupFile}\"", p => {
				AtTool(1, p);
				EndVortex();
			});
			Must(exit != 0 && said.Contains("Vortex", StringComparison.Ordinal), "the run stops and says so");
			OpenVortex();
			Must(Ask("restore").Exit == 0, "put back once Vortex is open again");
			_ = Ask($"undo --setup \"{setupFile}\"");
			Same(before, "after the run without Vortex");

			Say("=== and a whole run after all that");
			Must(Ask($"run --setup \"{setupFile}\"").Exit == 0 && Text(@"textures\shared.txt") == "Two", "it ended well");
			Must(desk.Leak == null, "nothing showed on the player's screen: " + desk.Leak);
		} catch (Exception e) {
			Must(false, e.ToString());
		} finally {
			if (vortex != null) {
				if (fails > 0) {
					foreach (var log in Directory.GetFiles(vortexData, "vortex*.log")) {
						Console.WriteLine(string.Join("\n", Files.ReadSharedText(log).Split('\n').Where(l => l.Contains("[WARN]", StringComparison.Ordinal) || l.Contains("[ERRO]", StringComparison.Ordinal)).TakeLast(30)));
					}
				}
				EndVortex();
			}
			try {
				Files.DeleteDir(root);
				File.Delete(setupFile);
			} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
				Say("left behind: " + root);
			}
		}
		Console.WriteLine(fails == 0 ? "=== LIVE WITH VORTEX: ALL WELL ===" : $"=== LIVE WITH VORTEX: {fails} FAILED ===");
		return fails == 0 ? 0 : 1;
	}
}
