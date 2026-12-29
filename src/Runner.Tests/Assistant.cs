// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json.Nodes;
using ToolRunner;
using ToolRunner.Steps;

namespace ToolRunner.Tests;

// An assistant that drives the program, add-ons, the quiet game window, the companion in Mod Organizer
public static partial class Program
{
	// over the log the wheel scrolls the cards on until the pointer has rested there - unless the cards cannot move that way; and a
	// rewrite of Mod Organizer's ini is news only when its Executables list changed
	static void T_TheLogWheelAndModOrganizersChanges()
	{
		Check(ToolRunner.App.MainWindow.PassWheel(TimeSpan.Zero) && !ToolRunner.App.MainWindow.PassWheel(ToolRunner.App.MainWindow.LogWheelWait), "passed on only before the rest");
		Check(ToolRunner.App.MainWindow.CardsCanMove(100, 300, -120) && ToolRunner.App.MainWindow.CardsCanMove(100, 300, 120), "cards in the middle move both ways");
		Check(!ToolRunner.App.MainWindow.CardsCanMove(0, 0, -120) && !ToolRunner.App.MainWindow.CardsCanMove(0, 0, 120), "cards that all fit move no way: the log takes the wheel");
		Check(!ToolRunner.App.MainWindow.CardsCanMove(0, 300, 120) && !ToolRunner.App.MainWindow.CardsCanMove(300, 300, -120), "at their end that way neither");
		const string ini = "[General]\r\ngeometry=@ByteArray(1)\r\nselected_profile=@ByteArray(Main)\r\n[customExecutables]\r\nsize=1\r\n1\\title=xLODGen\r\n[Settings]\r\nstyle=dark\r\n";
		Equal("size=1\n1\\title=xLODGen", ToolRunner.App.Mo2Watch.Executables(ini), "the Executables list alone");
		Equal(ToolRunner.App.Mo2Watch.Executables(ini), ToolRunner.App.Mo2Watch.Executables(ini.Replace("geometry=@ByteArray(1)", "geometry=@ByteArray(2)", StringComparison.Ordinal).Replace("(Main)", "(Other)", StringComparison.Ordinal)),
			"the window's place and the profile shown are no change");
		Check(ToolRunner.App.Mo2Watch.Executables(ini) != ToolRunner.App.Mo2Watch.Executables(ini.Replace("size=1", "size=2\r\n2\\title=TexGen", StringComparison.Ordinal)), "a program added is");
		Equal("", ToolRunner.App.Mo2Watch.Executables("[General]\r\n"), "none listed");
	}

	// the PGLite route of the PGPatcher step: with PGLite ticked PGPatcher makes only DynDOLOD's files (its PGLite mode, which it
	// keeps to its TruePBR patcher), without it a full output
	static void T_PgPatcherFollowsPgLite()
	{
		JsonObject Params(bool a_pbr) => new() { ["shaderpatcher"] = new JsonObject { ["truepbr"] = a_pbr }, ["processing"] = new JsonObject { ["pglitemode"] = !a_pbr } };
		Check(ToolRunner.Steps.PgPatcherStep.PgLiteRoute(true, Params(true)), "PGLite ticked, PBR on: only DynDOLOD's files");
		Check(!ToolRunner.Steps.PgPatcherStep.PgLiteRoute(true, Params(false)), "PGLite ticked, no PBR: PGPatcher has no such mode");
		Check(!ToolRunner.Steps.PgPatcherStep.PgLiteRoute(false, Params(true)), "PGLite not ticked: a full output");
		Check(!ToolRunner.Steps.PgPatcherStep.PgLiteRoute(true, new JsonObject()), "settings without a shader section: a full output");
		Check(!ToolRunner.Steps.PgPatcherStep.PgLiteRoute(true, new JsonObject { ["shaderpatcher"] = new JsonObject { ["truepbr"] = "yes" } }), "a value of the wrong kind is no PBR");
	}

	// the settings only a setup file holds (or a line few players touch): where PGPatcher's settings file is looked for, the stop on
	// a PGLite mismatch, one more folder a tool's settings are learned from, a step's Nexus page, the words of a start button
	static void T_TheRareSettingsOfAStepAreUsed()
	{
		using var f = new FakeMo2();
		var mo2 = Mo2Instance.Load(f.Exe, f.Instance);
		string Live(JsonObject a_settings) => ToolRunner.Steps.PgPatcherStep.LiveSettings(mo2, ProfileOf(f), new StepSettings(a_settings));
		Equal(@"X:\PG\settings.json", Live(new JsonObject { ["live_settings"] = @"X:\PG\settings.json", ["pgpatcher_mod"] = "Base Mod", ["executable"] = "SKSE" }), "the file the setup names comes first");
		Equal(Path.Combine(f.Mods, "Base Mod", "PGPatcher", "cfg", "settings.json"), Live(new JsonObject { ["pgpatcher_mod"] = "Base Mod", ["executable"] = "SKSE" }), "then the mod it names");
		Equal(Path.Combine(f.Game, "cfg", "settings.json"), Path.GetFullPath(Live(new JsonObject { ["executable"] = "SKSE" })), "else beside the program of its entry");
		Equal("", Live(new JsonObject { ["executable"] = "Nothing" }), "and with no such entry there is none");

		// the settings set says PGLite mode, PGLite is not ticked: stopped only where the setup asks for it
		var s = f.WriteSetup(("pgpatcher", new JsonObject { ["settings"] = "Lite" }));
		var set = Path.Combine(Path.GetDirectoryName(f.SetupFile)!, "pgpatcher settings", "Lite.json");
		Directory.CreateDirectory(Path.GetDirectoryName(set)!);
		List<string> Said(bool a_mode, bool a_check)
		{
			File.WriteAllText(set, new JsonObject { ["params"] = new JsonObject { ["processing"] = new JsonObject { ["pglitemode"] = a_mode } } }.ToJsonString());
			var c = new CheckContext { Setup = Setup.Load(f.SetupFile), Mo2 = mo2, Profile = ProfileOf(f), States = ProfileOf(f).States() };
			return [.. new ToolRunner.Steps.PgPatcherStep().Check(c, new StepSettings(new JsonObject { ["settings"] = "Lite", ["output_mod"] = "Output B", ["pglite_check"] = a_check }))
				.Where(i => i.Blocking && i.Text.Contains("PGLite Mode", StringComparison.Ordinal)).Select(i => i.Text)];
		}
		Equal(1, Said(true, true).Count, "asked to stop, and the two do not fit");
		Equal(0, Said(false, true).Count, "asked to stop, and they fit");
		Equal(0, Said(true, false).Count, "not asked: the run follows PGLite's tick by itself");
		Check(s.Steps.Count == 1, "one step");

		// No settings set and no settings of PGPatcher's own: PGPatcher started with --autostart would close at once (its settings
		// not valid, said only on a console nobody sees) - the check says so first. Saved through Mod Organizer, they stand in the
		// overwrite folder at the same place, and that counts
		var noSet = new StepSettings(new JsonObject { ["pgpatcher_mod"] = "Base Mod", ["executable"] = "SKSE", ["output_mod"] = "Output B" });
		List<Issue> NoSet() => [.. new ToolRunner.Steps.PgPatcherStep().Check(new CheckContext { Setup = Setup.Load(f.SetupFile), Mo2 = mo2, Profile = ProfileOf(f), States = ProfileOf(f).States() }, noSet)
			.Where(i => i.Blocking && i.Text.Contains("no settings yet", StringComparison.Ordinal))];
		Equal("TR-332", RunnerErrors.Find(NoSet().Single().Text)?.Code, "none anywhere: stopped before the run, with what to do");
		var inOverwrite = Path.Combine(f.Overwrite, "PGPatcher", "cfg", "settings.json");
		Directory.CreateDirectory(Path.GetDirectoryName(inOverwrite)!);
		File.WriteAllText(inOverwrite, "{}");
		Equal(0, NoSet().Count, "saved in the overwrite folder: those are its settings");
		File.Delete(inOverwrite);
		var inMod = Live(new JsonObject { ["pgpatcher_mod"] = "Base Mod" });
		Directory.CreateDirectory(Path.GetDirectoryName(inMod)!);
		File.WriteAllText(inMod, "{}");
		Equal(0, NoSet().Count, "in its own folder: the same");
		// kept with the setup (Set up the tools) and gone from the tool's folder since: the run puts the kept copy in place first
		f.WriteSetup(("pgpatcher", new JsonObject { ["pgpatcher_mod"] = "Base Mod", ["executable"] = "SKSE", ["output_mod"] = "Output B" }));
		ToolSettings.Keep(Setup.Load(f.SetupFile), "pgpatcher", "PGPatcher", [inMod]);
		File.Delete(inMod);
		Equal(0, NoSet().Count, "kept with the setup for that very file: no refusal");
		var before = Preflight.Run(Setup.Load(f.SetupFile), mo2, ["pgpatcher"]);
		Check(!before.Any(i => i.Blocking && (i.Text.Contains("no settings yet", StringComparison.Ordinal) || i.Text.Contains("outside their folder", StringComparison.Ordinal))),
			"the check before a run takes the kept settings as they are: " + string.Join(" | ", before.Select(i => i.Text)));
		var pgRun = StepContext(f, "pgpatcher");
		using (pgRun.Log) {
			Equal(inMod, ToolSettings.Apply(pgRun, "pgpatcher").Single(), "the run puts the kept file back where PGPatcher reads it");
		}
		Equal("{}", File.ReadAllText(inMod), "with what was kept");
		// its twin standing in the overwrite folder (saved through Mod Organizer) is the file PGPatcher reads: the one a run uses and
		// the one learned with the setup, beside the mod's own, whatever program the entry starts
		File.WriteAllText(inOverwrite, "{\"twin\": 1}");
		var named = new StepSettings(new JsonObject { ["pgpatcher_mod"] = "Base Mod", ["executable"] = "SKSE" });
		Check(Files.SamePath(inOverwrite, ToolRunner.Steps.PgPatcherStep.LiveSettings(mo2, ProfileOf(f), named)), "the twin is the file PGPatcher reads");
		var learnedFrom = ToolSettings.KnownFiles(mo2, named, Path.Combine(f.Root, "Launchers", "pg.exe"), "pgpatcher");
		Check(learnedFrom.Any(x => Files.SamePath(x, inOverwrite)) && learnedFrom.Any(x => Files.SamePath(x, inMod)), "and both are learned: " + string.Join(" | ", learnedFrom));
		File.Delete(inOverwrite);

		var roots = ToolSettings.Roots(mo2, new StepSettings(new JsonObject { ["settings_dirs"] = new JsonArray(@"X:\Tool settings") }), @"X:\Tool\Tool.exe", "synthesis");
		Check(roots.Contains(@"X:\Tool settings") && roots.Contains(@"X:\Tool") && roots.Contains(mo2.OverwriteDir), "the folder the step names is looked through beside the usual ones: " + string.Join(" | ", roots));

		// a step setting earlier versions offered (a Nexus number for a look on the web) is neither offered nor shown, and a setup
		// that still holds it, or the old switch for that look, loads and runs as before
		Check(!ToolRunner.App.SettingsPanel.OfferedKeys("pandora").Contains("nexus_id") && !ToolRunner.App.SettingsPanel.OfferedKeys("synthesis").Contains("nexus_id"),
			"no step offers a Nexus number any more");
		f.WriteSetup(("pandora", new JsonObject { ["nexus_id"] = "12x" }));
		// (both keys in the file itself, read through the loader a start reads it with)
		var old = Setup.Load(f.SetupFile);
		old.Root["checkUpdates"] = true;
		old.Save();
		Check(File.ReadAllText(f.SetupFile).Contains("checkUpdates", StringComparison.Ordinal) && File.ReadAllText(f.SetupFile).Contains("nexus_id", StringComparison.Ordinal), "the file holds both old keys");
		var again = Setup.Load(f.SetupFile);
		Check(again.EnabledSteps.Any(s => s.Key == "pandora"), "an old setup with both keys still loads, its step on");

		// a mod named to be on or off during a step, and not in the profile: told by the check at every step that has the setting,
		// each once - but no output of the setup, which may not be built yet
		foreach (var key in new[] { "landscapefixer", "texgen", "pandora", "grass" }) {
			var lists = f.WriteSetup((key, new JsonObject { ["output_mod"] = "Output B", ["enable_during"] = new JsonArray("A Mod That Is Gone", "Base Mod", "LOD Output"),
				["disable_during"] = new JsonArray("a mod that is gone", "Output B", "Another That Is Gone") }));
			lists.Root["lodOutputs"] = new JsonArray("LOD Output");
			lists.Save();
			Equal("\"A Mod That Is Gone\" is not in this profile's mod list (skipped)|\"Another That Is Gone\" is not in this profile's mod list (skipped)",
				string.Join("|", Preflight.Run(Setup.Load(f.SetupFile), mo2, [key]).Where(i => !i.Blocking && i.Step == key && i.Text.Contains("mod list", StringComparison.Ordinal)).Select(i => i.Text)), key);
		}

		// the cache of a shader mod that is switched off is built only when asked for: only then does the check look at what starts the game
		foreach (var asked in new[] { false, true }) {
			var shaders = new JsonObject { ["caches"] = new JsonArray(new JsonObject { ["shader_mod"] = "Off Shaders", ["output_mod"] = "Off Cache" }), ["launch_executable"] = "No Such Entry", ["build_for_off"] = asked };
			f.WriteSetup(("shaders", shaders));
			var states = new Dictionary<string, char>(StringComparer.OrdinalIgnoreCase) { ["Off Shaders"] = '-' };
			var said = new ShaderStep().Check(new CheckContext { Setup = Setup.Load(f.SetupFile), Mo2 = mo2, Profile = ProfileOf(f), States = states }, new StepSettings(shaders)).ToList();
			Check(asked == said.Any(i => i.Text.Contains("No Such Entry", StringComparison.Ordinal)), $"asked for: {asked}: " + string.Join(" | ", said.Select(i => i.Text)));
		}

		Equal("Start|OK", string.Join("|", ToolRunner.Steps.DynDolodFamily.StartButtons(new StepSettings([]))), "the usual words");
		Equal("Starten|Los|OK", string.Join("|", ToolRunner.Steps.DynDolodFamily.StartButtons(new StepSettings(new JsonObject { ["start_buttons"] = new JsonArray("Starten", "Los") }))), "a setup's words in their place");
	}

	// xLODGen's terrain LOD may stay in the folder it was built into (to be installed by hand), and then ACMOS cannot run after it
	static void T_XLodGenMayLeaveItsOutputInItsFolder()
	{
		using var f = new FakeMo2();
		var setup = Setup.FromJson(new JsonObject {
			["mo2"] = new JsonObject { ["exe"] = f.Exe, ["instance"] = f.Instance, ["profile"] = "Test" },
			["steps"] = new JsonArray(
				new JsonObject { ["step"] = "xlodgen", ["settings"] = new JsonObject { ["output_dir"] = Path.Combine(f.Root, "Terrain LOD"), [ToolRunner.Steps.XLodGenStep.IntoModSetting] = false } },
				new JsonObject { ["step"] = "acmos", ["settings"] = new JsonObject { ["reads"] = Path.Combine(f.Root, "Terrain LOD"), ["then_move_to_mod"] = "Terrain Output" } }),
		});
		var mo2 = Mo2Instance.Load(f.Exe, f.Instance);
		var refused = Preflight.Run(setup, mo2, ["xlodgen", "acmos"]).Where(i => i.Blocking && i.Text.Contains("stay in its folder", StringComparison.Ordinal)).ToList();
		Check(refused.Count == 1 && RunnerErrors.Find(refused[0].Text)?.Code == "TR-327", "kept in its folder, with ACMOS after it: refused - " + string.Join(" | ", refused.Select(i => i.Text)));
		Check(!Preflight.Run(setup, mo2, ["xlodgen"]).Any(i => i.Text.Contains("stay in its folder", StringComparison.Ordinal)), "without ACMOS it may");
		var told = Preflight.Run(setup, mo2, ["xlodgen", "texgen", "dyndolod"]).Where(i => i.Text.Contains("stay in its folder", StringComparison.Ordinal)).ToList();
		Check(told.Count == 1 && !told[0].Blocking && told[0].Text == Preflight.XLodGenLeftOut(["DynDOLOD"]), "with DynDOLOD after it, the player is told: " + string.Join(" | ", told.Select(i => i.Text)));
		Check(!Preflight.Run(setup, mo2, ["dyndolod", "xlodgen"]).Any(i => i.Text.Contains("stay in its folder", StringComparison.Ordinal)), "DynDOLOD before it builds on nothing of it");
		setup.Steps[0].Settings.Remove(ToolRunner.Steps.XLodGenStep.IntoModSetting);
		Check(!Preflight.Run(setup, mo2, ["xlodgen", "acmos"]).Any(i => i.Text.Contains("stay in its folder", StringComparison.Ordinal)), "not set: it moves into its mod, as before");
		Check(new StepSettings(new JsonObject()).Bool(ToolRunner.Steps.XLodGenStep.IntoModSetting, true), "on unless the player switched it off");
	}

	// a stop from the AI app reaches only a run of a setup the player allowed: a run of another setup, started by hand, is theirs
	static void T_AnAiAssistantStopsOnlyAnAllowedRun()
	{
		var data = Path.Combine(Path.GetTempPath(), "tool runner mcp stop " + Guid.NewGuid().ToString("N"));
		var setups = Path.Combine(data, "Setups");
		Directory.CreateDirectory(setups);
		try {
			File.WriteAllText(Path.Combine(setups, "Allowed.json"), "{\"" + Setup.AiSetting + "\": true}");
			File.WriteAllText(Path.Combine(setups, "Mine.json"), "{}");
			var ran = new List<string>();
			(string, int) Fake(string[] a_args, bool a_starts)
			{
				ran.Add(string.Join(" ", a_args));
				return ("asked to stop now (safely)", 0);
			}
			JsonObject? Stop() => ToolRunner.App.Mcp.Answer(new JsonObject { ["jsonrpc"] = "2.0", ["id"] = 1, ["method"] = "tools/call",
				["params"] = new JsonObject { ["name"] = "stop", ["arguments"] = new JsonObject() } }, setups, Fake);
			static bool Failed(JsonObject? a_reply) => a_reply?["result"]?["isError"]?.GetValue<bool>() == true;
			static string Text(JsonObject? a_reply) => a_reply?["result"]?["content"]?[0]?["text"]?.GetValue<string>() ?? "";

			var none = Stop();
			Check(!Failed(none) && ran.Count == 0 && Text(none) == "No run is going.", "no run going: nothing is asked of the program (no wait for a run to come) - " + Text(none));
			var dir = Path.Combine(Runner.RunsDir(data), "2026-01-01 00-00-00 Mine");
			Directory.CreateDirectory(dir);
			var j = new Journal { Id = Path.GetFileName(dir), Folder = dir, SetupName = "Mine", SetupFile = Path.Combine(setups, "Mine.json"), Started = DateTime.Now,
				State = RunState.Running, Pid = Environment.ProcessId, PidStarted = StartedUtc() };
			j.Save();
			var refused = Stop();
			Check(Failed(refused) && ran.Count == 0 && Text(refused).Contains("\"Mine\"", StringComparison.Ordinal), "a run of a setup not allowed is not stopped: " + Text(refused));
			j.SetupName = "Allowed";
			j.SetupFile = Path.Combine(setups, "Allowed.json");
			j.Save();
			Check(!Failed(Stop()) && ran.Count == 1, "a run of an allowed setup is");
			Equal($"stop --run {dir}", ran[^1], "the stop names that very run: one that starts in its place since is never stopped");
			// a setup read as the program reads it: a comment and a trailing comma still allow it
			File.WriteAllText(Path.Combine(setups, "Allowed.json"), "{\n  // the player's note\n  \"" + Setup.AiSetting + "\": true,\n}");
			Check(!Failed(Stop()) && ran.Count == 2, "a setup with a comment in it is still allowed");
		} finally {
			Directory.Delete(data, true);
		}
	}

	// each tool of the AI connection runs the command it stands for, and no line an app can send ends the connection
	static void T_TheAiConnectionAnswersEveryToolAndEveryLine()
	{
		var dir = Path.Combine(Path.GetTempPath(), "tool runner mcp lines " + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(dir);
		try {
			var file = Path.Combine(dir, "Allowed.json");
			File.WriteAllText(file, "{\"" + Setup.AiSetting + "\": true, \"steps\": [{\"step\": \"texgen\"}, {\"step\": \"dyndolod\"}]}");
			var ran = new List<string>();
			var exit = 0;
			(string, int) Fake(string[] a_args, bool a_starts)
			{
				ran.Add(string.Join(" ", a_args));
				return exit == -1 ? throw new IOException("the disk is gone") : ("{}", exit);
			}
			List<JsonNode?> Talk(params string[] a_lines)
			{
				using var said = new StringWriter { NewLine = "\n" };
				Equal(0, ToolRunner.App.Mcp.Serve(new StringReader(string.Join("\n", a_lines)), said, dir, Fake), "the end of its input ends it, cleanly");
				return [.. said.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => JsonNode.Parse(l))];
			}
			static string Call(string a_tool, string a_args) => "{\"jsonrpc\":\"2.0\",\"id\":7,\"method\":\"tools/call\",\"params\":{\"name\":\"" + a_tool + "\",\"arguments\":" + a_args + "}}";
			const string OfSetup = "{\"setup\":\"Allowed\"}";
			foreach (var (tool, args, command) in new[] { ("check", OfSetup, $"check --setup {file} --json"), ("dry_run", OfSetup, $"dryrun --setup {file} --json"),
				("preview", "{\"setup\":\"Allowed\",\"until\":\"texgen\"}", $"preview --setup {file} --until texgen --json"), ("start_run", "{\"setup\":\"Allowed\",\"only\":\"dyndolod\"}", $"run --setup {file} --only dyndolod --json"),
				("retry", OfSetup, $"retry --setup {file} --json"), ("changes", OfSetup, $"changes --setup {file} --json"),
				("status", "{}", "status --json"), ("catalog", "{}", "catalog --json") }) {
				ran.Clear();
				var reply = Talk(Call(tool, args));
				Check(reply.Count == 1 && reply[0]?["result"]?["isError"]?.GetValue<bool>() == false, tool + " answers: " + reply.FirstOrDefault()?.ToJsonString());
				Equal(command, string.Join(" | ", ran), tool + " is that one command");
			}
			exit = 1;
			Check(Talk(Call("retry", OfSetup))[0]?["result"]?["isError"]?.GetValue<bool>() == true, "a start that was refused is a failure");
			exit = -1;
			Check(Talk(Call("check", OfSetup))[0]?.ToJsonString().Contains("the disk is gone", StringComparison.Ordinal) == true, "a command that cannot be carried out says why");
			exit = 0;

			var odd = Talk("", "not json", "[1]", "{\"id\":1,\"method\":5}", "{\"id\":2}", new string('x', 2_000_000), "{\"jsonrpc\":\"2.0\",\"id\":3,\"method\":\"ping\"}");
			Equal("-32700,-32600,-32602,-32600,-32700,", string.Join(",", odd.Select(r => (r is JsonArray all ? all.Single() : r)?["error"]?["code"]?.ToJsonString() ?? "")), "each line gets its own answer, and the last one is still served");
			using var gone = new GoneReader();
			Equal(0, ToolRunner.App.Mcp.Serve(new StringReader("{\"jsonrpc\":\"2.0\",\"id\":3,\"method\":\"ping\"}"), gone, dir, Fake), "an app that closed before its answer is no error");
		} finally {
			Directory.Delete(dir, true);
		}
	}

	// an app's end of the line that is closed already
	sealed class GoneReader : StringWriter
	{
		public override void WriteLine(string? value) => throw new IOException("the pipe is being closed");
	}

	// a player's AI app drives a setup through the MCP connection - only one the player allowed, and only through the commands
	static void T_AnAiAssistantDrivesItThroughMcp()
	{
		var dir = Path.Combine(Path.GetTempPath(), "tool runner mcp " + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(dir);
		try {
			File.WriteAllText(Path.Combine(dir, "Allowed.json"), "{\"" + Setup.AiSetting + "\": true, \"steps\": [{\"step\": \"texgen\"}, {\"step\": \"dyndolod\"}]}");
			File.WriteAllText(Path.Combine(dir, "Mine.json"), "{}");
			File.WriteAllText(Path.Combine(dir, "output sizes.json"), "{}");
			var ran = new List<(string Args, bool Starts)>();
			(string, int) Fake(string[] a_args, bool a_starts)
			{
				ran.Add((string.Join(" ", a_args), a_starts));
				// (a run's start answers nothing of its own when it started: the server says so)
				return a_args[0] == "status" ? ("{\"running\": true}", 5) : a_starts ? ("", 0) : ("{\"ok\": true}", 0);
			}
			var id = 0;
			JsonObject? Ask(string a_method, JsonObject? a_params = null) => ToolRunner.App.Mcp.Answer(new JsonObject { ["jsonrpc"] = "2.0", ["id"] = ++id, ["method"] = a_method, ["params"] = a_params }, dir, Fake);
			JsonObject? Call(string a_tool, JsonObject? a_args = null) => Ask("tools/call", new JsonObject { ["name"] = a_tool, ["arguments"] = a_args ?? [] });
			static string Text(JsonObject? a_reply) => a_reply?["result"]?["content"]?[0]?["text"]?.GetValue<string>() ?? "";
			static bool Failed(JsonObject? a_reply) => a_reply?["result"]?["isError"]?.GetValue<bool>() == true;

			var hello = Ask("initialize", new JsonObject { ["protocolVersion"] = "2025-06-18" });
			Equal("2025-06-18", hello?["result"]?["protocolVersion"]?.GetValue<string>(), "it speaks the version the app asked for");
			Equal("2025-03-26", Ask("initialize", new JsonObject { ["protocolVersion"] = "2025-03-26" })?["result"]?["protocolVersion"]?.GetValue<string>(), "an older version it knows");
			Equal("2025-11-25", Ask("initialize", new JsonObject { ["protocolVersion"] = "2099-01-01" })?["result"]?["protocolVersion"]?.GetValue<string>(), "a version it does not know: its own newest, never a claim to speak the other");
			Equal("tool-runner", hello?["result"]?["serverInfo"]?["name"]?.GetValue<string>(), "and names itself");
			Check(ToolRunner.App.Mcp.Answer(new JsonObject { ["jsonrpc"] = "2.0", ["method"] = "notifications/initialized" }, dir, Fake) == null, "a notice gets no answer");
			var tools = Ask("tools/list")?["result"]?["tools"]?.AsArray().Select(t => t?["name"]?.GetValue<string>()).ToList() ?? [];
			Check(tools.Contains("check") && tools.Contains("start_run") && tools.Contains("stop") && tools.Contains("status"), "its tools are listed: " + string.Join(", ", tools));

			var list = Text(Call("list_setups"));
			Check(list.Contains("Allowed", StringComparison.Ordinal) && list.Contains("Mine (not allowed", StringComparison.Ordinal), "the setups, and which ones allow it: " + list);
			Check(!list.Contains("output sizes", StringComparison.Ordinal), "the program's own files beside them are no setups");

			var refused = Call("start_run", new JsonObject { ["setup"] = "Mine" });
			Check(Failed(refused) && ran.Count == 0, "a setup the player did not allow starts nothing");
			Check(Failed(Call("check", new JsonObject { ["setup"] = @"..\Allowed" })) && Failed(Call("check", new JsonObject { ["setup"] = "Nowhere" })) && ran.Count == 0, "a name that is no setup of the folder runs nothing");

			Check(!Failed(Call("check", new JsonObject { ["setup"] = "Allowed" })), "an allowed setup is checked");
			Equal($"check --setup {Path.Combine(dir, "Allowed.json")} --json", ran[^1].Args, "through the program's own command, with its JSON");
			Call("dry_run", new JsonObject { ["setup"] = "Allowed", ["from"] = "texgen" });
			Equal($"dryrun --setup {Path.Combine(dir, "Allowed.json")} --from texgen --json", ran[^1].Args, "a step to begin at goes with it");
			Call("dry_run", new JsonObject { ["setup"] = "Allowed", ["only"] = "DynDOLOD" });
			Equal($"dryrun --setup {Path.Combine(dir, "Allowed.json")} --only dyndolod --json", ran[^1].Args, "a step by the name the window shows, as its description promises");
			foreach (var t in Ask("tools/list")?["result"]?["tools"]?.AsArray() ?? []) {
				var changes = t?["name"]?.GetValue<string>() is "start_run" or "retry" or "stop";
				Check(t?["annotations"]?["readOnlyHint"]?.GetValue<bool>() == !changes && t?["annotations"]?["destructiveHint"]?.GetValue<bool>() == changes, "what only looks and what changes something is told: " + t?["name"]);
			}
			Equal(-32600, ToolRunner.App.Mcp.Answer(new JsonObject { ["jsonrpc"] = "2.0", ["id"] = 5 }, dir, Fake)?["error"]?["code"]?.GetValue<int>(), "a message with no method");
			Check(ToolRunner.App.Mcp.StartAnswerWait + TimeSpan.FromSeconds(10) < TimeSpan.FromSeconds(60), "an answer comes before the usual client gives the request up");
			var ranBefore = ran.Count;
			var noStep = Call("dry_run", new JsonObject { ["setup"] = "Allowed", ["only"] = "pgpatcher" });
			Check(Failed(noStep) && Text(noStep).Contains("no step", StringComparison.Ordinal) && ran.Count == ranBefore, "a step the setup does not have runs nothing, said in words: " + Text(noStep));
			Check(Failed(Call("start_run", new JsonObject { ["setup"] = "Allowed", ["until"] = "--setup" })) && ran.Count == ranBefore, "an option passed as a step runs nothing");
			var started = Call("start_run", new JsonObject { ["setup"] = "Allowed" });
			Check(!Failed(started) && ran[^1].Starts && Text(started).Contains("started", StringComparison.Ordinal), "a run is started and left to go: " + Text(started));
			var status = Call("status");
			Check(!Failed(status) && Text(status).Contains("running", StringComparison.Ordinal), "a run going (exit 5) is an answer, not a failure");
			var asked = ran.Count;
			var stopped = Call("stop");
			Check(!Failed(stopped) && ran.Count == asked && Text(stopped) == "No run is going.", "stop with no run going asks nothing: " + Text(stopped));

			Equal(-32602, Call("format_disk")?["error"]?["code"]?.GetValue<int>(), "a tool it does not have");
			Equal(-32601, Ask("resources/list")?["error"]?["code"]?.GetValue<int>(), "a method it does not have");
			// parameters of the wrong kind are answered as such, with the request's own id, never a crash of the server
			var wrong = ToolRunner.App.Mcp.Answer(new JsonObject { ["jsonrpc"] = "2.0", ["id"] = 77, ["method"] = "tools/call", ["params"] = new JsonObject { ["name"] = 5 } }, dir, Fake);
			Check(wrong?["error"]?["code"]?.GetValue<int>() == -32602 && wrong?["id"]?.GetValue<int>() == 77, "a name that is no text: " + wrong?.ToJsonString());
			var wrongArgs = ToolRunner.App.Mcp.Answer(new JsonObject { ["jsonrpc"] = "2.0", ["id"] = 78, ["method"] = "tools/call", ["params"] = new JsonObject { ["name"] = "check", ["arguments"] = new JsonObject { ["setup"] = new JsonArray() } } }, dir, Fake);
			Check(wrongArgs?["error"]?["code"]?.GetValue<int>() == -32602 || Failed(wrongArgs), "a setup that is no text: " + wrongArgs?.ToJsonString());

			// with no setup allowed, nothing answers that names none
			File.WriteAllText(Path.Combine(dir, "Allowed.json"), "{}");
			var before = ran.Count;
			Check(Failed(Call("status")) && ran.Count == before, "with no setup allowed, not even the status is given");

			var config = JsonNode.Parse(ToolRunner.App.Mcp.ClientConfig(@"C:\Tools\Tool Runner.exe"));
			Equal(@"C:\Tools\Tool Runner.exe", config?["mcpServers"]?["tool-runner"]?["command"]?.GetValue<string>(), "what the player pastes into the app names this program");
			Equal("mcp", config?["mcpServers"]?["tool-runner"]?["args"]?[0]?.GetValue<string>(), "and its command");
		} finally {
			Directory.Delete(dir, true);
		}
	}

	// the tools on the PC named against Mod Organizer's list, the found ones added to it with every other line left alone
	static void T_TheFirstStartHelperFindsTools()
	{
		using var f = new FakeMo2();
		foreach (var (mod, exe) in new[] { ("DynDOLOD Tool", "DynDOLODx64.exe"), ("Far, away", "Synthesis.exe"), ("Tool Mod", Path.Combine("sub", "folder", "PGPatcher.exe")) }) {
			Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(f.Mods, mod, exe))!);
			File.WriteAllText(Path.Combine(f.Mods, mod, exe), "");
		}
		var mo2 = Mo2Instance.Load(f.Exe, f.Instance);
		var iniBefore = File.ReadAllText(mo2.IniPath);
		var rows = ToolFinder.Find(mo2, [f.Mods]);
		ToolFinder.Row Of(List<ToolFinder.Row> a_rows, string a_step) => a_rows.Single(r => r.Tool.Step == a_step);
		Equal(ToolFinder.Found.NotListed, Of(rows, "dyndolod").State, "on the PC, not in the list");
		Equal(ToolFinder.Found.NotListed, Of(rows, "pgpatcher").State, "a tool in a mod's sub folder too");
		Equal(ToolFinder.Found.Missing, Of(rows, "pandora").State, "not on the PC");
		Check(Of(rows, "pandora").Tool.Page.StartsWith("https://", StringComparison.Ordinal) && Of(rows, "pandora").Tool.Where != "", "says where to get it and where it goes");
		Equal("Synthesis, PGPatcher, DynDOLOD", string.Join(", ", ToolFinder.Unlisted(mo2, [f.Mods])), "the ones a setup made now has no step for, by their names");
		Check(Of(rows, "nemesis").Tool.Where.Contains("in place of Pandora", StringComparison.Ordinal), "Nemesis is only for who keeps it instead of Pandora");
		Equal(3, ToolFinder.AddFound(mo2, rows).Count, "the found ones added");
		Check(File.ReadAllText(ToolFinder.BackupOf(mo2)) == iniBefore, "the list as it was is kept beside it");
		var after = Mo2Instance.Load(f.Exe, f.Instance);
		Equal("-sse", after.Executable("DynDOLOD")!.Arguments, "the xEdit family names its game");
		Check(Files.SamePath(after.Executable("Synthesis")!.Binary, Path.Combine(f.Mods, "Far, away", "Synthesis.exe")), "a path with a comma reads back whole");
		Check(after.Executable("SKSE") != null && after.SelectedProfile == "Test", "what was there stays");
		Check(File.ReadAllText(after.IniPath).Contains("[Settings]", StringComparison.Ordinal), "and the sections after it");
		var again = ToolFinder.Find(after, [f.Mods]);
		Equal(ToolFinder.Found.Listed, Of(again, "dyndolod").State, "now in the list");
		Equal(0, ToolFinder.Unlisted(after, [f.Mods]).Count, "and none is missing from it");
		// of two tools for one job the other is not missed once one of them is listed; with neither in the list both are named
		foreach (var exe in new[] { "AnvilLOD.exe", "Pandora Behaviour Engine+.exe", "Nemesis Unlimited Behavior Engine.exe" }) {
			File.WriteAllText(Path.Combine(f.Mods, "Tool Mod", exe), "");
		}
		Equal("Pandora Behaviour Engine, Nemesis Unlimited Behavior Engine", string.Join(", ", ToolFinder.Unlisted(after, [f.Mods])), "AnvilLOD beside a listed DynDOLOD is none that is missing");
		var listed = File.ReadAllText(after.IniPath);
		File.WriteAllText(after.IniPath, ToolFinder.WithExecutable(listed, "Nemesis", Path.Combine(f.Mods, "Tool Mod", "Nemesis Unlimited Behavior Engine.exe"), ""));
		Equal(0, ToolFinder.Unlisted(Mo2Instance.Load(f.Exe, f.Instance), [f.Mods]).Count, "nor is Pandora beside a listed Nemesis");
		File.WriteAllText(after.IniPath, listed);
		File.Delete(Path.Combine(f.Mods, "Tool Mod", "Pandora Behaviour Engine+.exe"));
		File.Delete(Path.Combine(f.Mods, "Tool Mod", "Nemesis Unlimited Behavior Engine.exe"));
		File.Delete(Path.Combine(f.Mods, "Tool Mod", "AnvilLOD.exe"));
		Equal(0, ToolFinder.AddFound(after, again).Count, "nothing to add twice");
		// a title already taken by something else; a list with no section yet
		Directory.CreateDirectory(Path.Combine(f.Mods, "Other"));
		File.WriteAllText(Path.Combine(f.Mods, "Other", "TexGenx64.exe"), "");
		File.WriteAllText(after.IniPath, File.ReadAllText(after.IniPath).Replace(@"title=SKSE", @"title=TexGen", StringComparison.Ordinal));
		var clash = Mo2Instance.Load(f.Exe, f.Instance);
		Equal("TexGen (2)", ToolFinder.AddFound(clash, ToolFinder.Find(clash, [f.Mods])).Single(), "a title in use is left to its owner");
		var made = ToolFinder.WithExecutable("[General]\nx=1\n", "A", Path.Combine(f.Root, "a.exe"), "");
		var read = Mo2Instance.ReadQtIni(made);
		Check(read["General"]["x"] == "1" && read["customExecutables"]["size"] == "1" && read["customExecutables"][@"1\title"] == "A", "a list that was not there is made: " + made);
	}

	// the Tools menu entry points at the program that added it, and a run never waits for that program under Mod Organizer
	static void T_TheToolsMenuEntryOpensThisProgram()
	{
		using var f = new FakeMo2();
		var mo2 = Mo2Instance.Load(f.Exe, f.Instance);
		const string Program = @"D:\Tools\Tool Runner.exe";
		Check(!Mo2MenuEntry.IsCurrent(mo2, Program), "not there yet");
		Mo2MenuEntry.Add(mo2, Program);
		Check(Mo2MenuEntry.IsCurrent(mo2, Program), "added");
		var file = Path.Combine(Path.GetDirectoryName(f.Exe)!, "plugins", "toolrunner.py");
		var text = File.ReadAllText(file);
		Check(text.Contains("PROGRAM = r\"" + Program + "\"", StringComparison.Ordinal) && !text.Contains("@PROGRAM@", StringComparison.Ordinal), "it points at the program");
		Check(text.Contains("\"--for-profile\"", StringComparison.Ordinal) && text.Contains("\"--mo2\"", StringComparison.Ordinal) && text.Contains("\"--base\"", StringComparison.Ordinal), "and asks for what the window takes");
		Check(!Mo2MenuEntry.IsCurrent(mo2, @"E:\Moved\Tool Runner.exe"), "a program moved since is offered it again");
		Check(Mo2Control.IsThisProgram(Brand.Name + ".exe"), "this program under Mod Organizer is not one a run waits for");
		Check(!Mo2Control.IsThisProgram("SSEEdit.exe"), "another program is");
	}

	// the settings of the small, muted window, for the step only: back after it, after a failure too; off, nothing changes
	static void T_TheQuietGameWindowGoesBack()
	{
		const string Prefs = "[AudioMenu]\r\nfAudioMasterVolume=1.0000\r\nfVal=1\r\n[Display]\r\nbBorderless=1\r\nbFull Screen=1\r\niSize H=1080\r\niSize W=1920\r\nother=keep\r\n[General]\r\nsLanguage=ENGLISH\r\n";
		var changed = QuietGame.GamePrefs(Prefs);
		var read = Mo2Instance.ReadQtIni(changed);
		Equal("0", read["Display"]["bFull Screen"], "windowed");
		Equal("0", read["Display"]["bBorderless"], "with its border");
		Equal("960", read["Display"]["iSize W"], "small");
		Equal("1", Mo2Instance.ReadQtIni(QuietGame.GameIni("[General]\r\nsLanguage=ENGLISH\r\n"))["General"]["bAlwaysActive"], "and running behind other windows");
		Equal("0.0000", read["AudioMenu"]["fAudioMasterVolume"], "muted");
		Equal("keep", read["Display"]["other"], "the rest as it was");
		Equal(Prefs.Split("\r\n").Length, changed.Split("\r\n").Length, "no line was added");
		var tweaks = QuietGame.DisplayTweaks("[Render]\n#    true  - Exclusive fullscreen mode\nFullscreen = true\nBorderless = true\nBorderlessUpscale = false\n#Resolution=1920x1080\nResolutionScale=0.75\n[Other]\nResolution=keep\n");
		Check(tweaks.Contains("\nFullscreen=false\n", StringComparison.Ordinal) && tweaks.Contains("\nBorderless=false\n", StringComparison.Ordinal), "its windowed mode: " + tweaks);
		Check(tweaks.Contains("\nBorderlessUpscale = false\n", StringComparison.Ordinal) && tweaks.Contains("#    true  - Exclusive fullscreen mode", StringComparison.Ordinal), "another setting and its comment are left alone");
		Check(tweaks.Contains("\nResolution=960x540\n", StringComparison.Ordinal) && tweaks.Contains("\n#ResolutionScale=0.75\n", StringComparison.Ordinal), "the size, and the scale that would apply over it taken out");
		Check(tweaks.Contains("[Other]\nResolution=keep\n", StringComparison.Ordinal), "only in its own section");
		Equal("[X]\nk=1\n", QuietGame.Set("[X]\nk=0\n", "X", "k", "1"), "an active line is set");
		Equal("[X]\na=b\n[Y]\nk=1\n", QuietGame.Set("[X]\na=b\n", "Y", "k", "1"), "a section that was not there");
		Equal("[X]\nk=1\na=b\nk=1\n#k=2\n[Y]\nk=0\n", QuietGame.Set("[X]\nk=0\na=b\nK = 5\n#k=2\n[Y]\nk=0\n", "X", "k", "1"), "one that stands twice is set in both places, in its section alone");

		using var f = new FakeMo2();
		var prefs = Path.Combine(f.ProfileDir, "skyrimprefs.ini");
		File.WriteAllText(prefs, Prefs);
		// (the game reads this one there, not in SkyrimPrefs.ini)
		var gameIni = Path.Combine(f.ProfileDir, "Skyrim.ini");
		const string GameIniBefore = "[General]\r\nsLanguage=ENGLISH\r\n";
		File.WriteAllText(gameIni, GameIniBefore);
		File.WriteAllText(Path.Combine(f.ProfileDir, "settings.ini"), "[General]\r\nLocalSettings=true\r\n");
		var tweakFile = Path.Combine(f.Mods, "Base Mod", "SKSE", "Plugins", "SSEDisplayTweaks.ini");
		Directory.CreateDirectory(Path.GetDirectoryName(tweakFile)!);
		const string TweaksBefore = "[Render]\r\nFullscreen = true\r\n";
		File.WriteAllText(tweakFile, TweaksBefore);
		// the player's own file, which SSE Display Tweaks reads over the mod's
		var customFile = Path.Combine(f.Overwrite, "SKSE", "Plugins", "SSEDisplayTweaks_Custom.ini");
		Directory.CreateDirectory(Path.GetDirectoryName(customFile)!);
		const string CustomBefore = "[Render]\r\nBorderless = true\r\nResolution = 2560x1440\r\n";
		File.WriteAllText(customFile, CustomBefore);
		var (seen, seenIni) = ("", "");
		var fail = false;
		StepRegistry.Replace(new FakeStep("landscapefixer", (ctx, s) => {
			QuietGame.Apply(ctx);
			QuietGame.Apply(ctx);
			seen = File.ReadAllText(prefs) + File.ReadAllText(tweakFile) + File.ReadAllText(customFile);
			seenIni = File.ReadAllText(gameIni);
			if (fail) {
				throw new StepFailedException("a failure");
			}
		}));
		var setup = f.WriteSetup(("landscapefixer", new JsonObject()));
		Finishes(new RunRequest(f.SetupFile, f.Data), "off: the run finished");
		Check(seen == Prefs + TweaksBefore + CustomBefore, "off: nothing changes");
		foreach (var on in new[] { "LocalSettings=true", "LocalSettings = true", "  localsettings=TRUE " }) {
			Check(QuietGame.IsLocalSettings(on), "the setting however it is spaced: " + on);
		}
		Check(!QuietGame.IsLocalSettings("LocalSettings=false") && !QuietGame.IsLocalSettings("NotLocalSettings=true") && !QuietGame.IsLocalSettings("[General]"), "and no other line");
		// (the saves are looked for by the same file)
		File.WriteAllText(Path.Combine(f.ProfileDir, "settings.ini"), "[General]\r\nLocalSaves = true\r\nLocalSettings=true\r\n");
		Equal(Path.Combine(f.ProfileDir, "saves"), InGame.SavesDir(ProfileOf(f)), "the profile's own saves, however the line is spaced");
		File.WriteAllText(Path.Combine(f.ProfileDir, "settings.ini"), "[General]\r\nLocalSettings=true\r\n");
		Check(!QuietGame.IsGog(f.Game), "a game with no GOG library is not GOG's, whatever its folder");
		File.WriteAllText(Path.Combine(f.Game, "Galaxy64.dll"), "");
		Check(QuietGame.IsGog(f.Game), "one with it is, whatever its folder");
		setup.Root["quietGame"] = true;
		setup.Save(f.SetupFile);
		Finishes(new RunRequest(f.SetupFile, f.Data), "on: the run finished");
		Check(seen.Contains("iSize W=960", StringComparison.Ordinal) && seen.Contains("Fullscreen=false", StringComparison.Ordinal), "on: the step sees the small window");
		Check(seen.Contains("Borderless=false\r\nResolution=960x540", StringComparison.Ordinal), "the player's own _Custom file, which wins over the mod's, is set too: " + seen);
		Check(seenIni.Contains("bAlwaysActive=1", StringComparison.Ordinal), "and goes on behind other windows, where the game reads it: " + seenIni);
		Equal(GameIniBefore, File.ReadAllText(gameIni), "which goes back");
		Equal(Prefs, File.ReadAllText(prefs), "and the game's settings go back");
		Equal(TweaksBefore, File.ReadAllText(tweakFile), "and the mod's");
		Equal(CustomBefore, File.ReadAllText(customFile), "and the player's own");
		fail = true;
		Check(Runner.Run(new RunRequest(f.SetupFile, f.Data)).State != RunState.Finished, "a step that fails");
		Check(seen.Contains("iSize W=960", StringComparison.Ordinal), "had them changed");
		Equal(Prefs, File.ReadAllText(prefs), "and they go back too");
		Equal(TweaksBefore, File.ReadAllText(tweakFile), "the mod's as well");
		// a write that failed once the file was changed already: its kept copy goes back at once, and the game starts all the same
		var half = StepContext(f, "landscapefixer");
		using (half.Log) {
			Check(!GameStart.Change(half, gameIni, _ => {
				File.WriteAllText(gameIni, "half");
				throw new IOException("held");
			}, "this game start") && File.ReadAllText(gameIni) == GameIniBefore, "the file is as it was: " + File.ReadAllText(gameIni));
		}
	}

	// an add-on file is read and checked in plain words, goes where it says in the order, and a file changed since is asked about
	static void T_AnAddOnFileIsCheckedAndPlaced()
	{
		const string Good = """
			{ "schema": 1, "name": "My Patcher", "author": "A Modder", "page": "https://example.com/p", "program": "tools/MyPatcher.exe", "arguments": "--auto",
			  "output": "My Patcher Output", "minutes": 30, "makes": "MyPatch.esp", "after": "synthesis" }
			""";
		Equal(0, AddOns.Problems(Good).Count, "a right file: " + string.Join("; ", AddOns.Problems(Good)));
		bool Says(string a_file, string a_word) => AddOns.Problems(a_file).Any(p => p.Contains(a_word, StringComparison.Ordinal));
		Check(Says("not json", "not valid JSON"), "not JSON");
		Check(Says("[1]", "one JSON object"), "not an object");
		Check(Says("""{ "schema": 2 }""", "\"schema\""), "another schema");
		Check(Says("""{ "schema": 1 }""", "\"program\" is missing"), "a key left out");
		Check(Says(Good.Replace("\"page\"", "\"pgae\"", StringComparison.Ordinal), "typing mistake"), "a key misspelt");
		Check(Says(Good.Replace("tools/MyPatcher.exe", "../other/x.exe", StringComparison.Ordinal), "inside the mod"), "a program outside the mod");
		Check(Says(Good.Replace("tools/MyPatcher.exe", "C:/x.exe", StringComparison.Ordinal), "inside the mod"), "a whole path");
		Check(Says(Good.Replace("tools/MyPatcher.exe", "tools/run.bat", StringComparison.Ordinal), "inside the mod"), "not a program");
		Check(Says(Good.Replace("\"synthesis\"", "\"nothing\"", StringComparison.Ordinal), "which is no step"), "a step that does not exist");
		Check(Says(Good.Replace("My Patcher Output", "My:Output", StringComparison.Ordinal), "good folder name"), "an output that makes no folder");
		Check(Says(Good.Replace("\"minutes\": 30", "\"minutes\": 0", StringComparison.Ordinal), "\"minutes\""), "a time that is no time");
		Check(Says(Good.Replace("https://example.com/p", "http://example.com/p", StringComparison.Ordinal), "https"), "a page that is not https");
		Check(Says(Good.Replace("\"--auto\"", "[ \"--auto\" ]", StringComparison.Ordinal), "\"arguments\" must be a text"), "a list where a text belongs is never left out in silence");
		var number = AddOns.Problems(Good.Replace("\"My Patcher\"", "5", StringComparison.Ordinal));
		Check(number.Count == 1 && number[0].Contains("\"name\" must be a text", StringComparison.Ordinal), "a name that is a number is told once: " + string.Join("; ", number));

		using var f = new FakeMo2();
		var mod = Path.Combine(f.Mods, "Base Mod");
		var file = Path.Combine(mod, AddOns.FolderInMod, "patcher.json");
		Directory.CreateDirectory(Path.GetDirectoryName(file)!);
		File.WriteAllText(file, Good);
		Check(AddOns.Problems(Good, mod).Any(p => p.Contains("not in the mod", StringComparison.Ordinal)), "the program is looked for in the mod");
		Directory.CreateDirectory(Path.Combine(mod, "tools"));
		File.WriteAllText(Path.Combine(mod, "tools", "MyPatcher.exe"), "");
		var mo2 = Mo2Instance.Load(f.Exe, f.Instance);
		var found = AddOns.Find(mo2, ProfileOf(f)).Single();
		var addOn = found.AddOn ?? throw new InvalidOperationException(string.Join("; ", found.Problems));
		var asks = addOn.Says(Reasons.English);
		Check(asks.Contains(addOn.ProgramPath, StringComparison.Ordinal) && asks.Contains("--auto", StringComparison.Ordinal) && asks.Contains("My Patcher Output", StringComparison.Ordinal), "the question says what it will start and where it writes");
		var setup = f.WriteSetup(("synthesis", new JsonObject()), ("pgpatcher", new JsonObject()), ("texgen", new JsonObject()), ("playsave", new JsonObject()));
		AddOns.AddToSetup(setup.Root, addOn, "Test");
		Equal("synthesis|addon:My Patcher|pgpatcher|texgen|playsave", string.Join("|", setup.Steps.Select(s => s.Key)), "after the step it names");
		Equal("My Patcher Output - Test", setup.Steps[1].Settings["output_mod"]?.ToString(), "its output, named as every output");
		Equal("My Patcher", StepCatalog.Name(addOn.Key), "its name in the window");
		Check(StepCatalog.Known(addOn.Key) && StepRegistry.For(addOn.Key) is AddOnStep, "a step like any other");
		Check(setup.Problems().Count == 0, "the setup reads: " + string.Join("; ", setup.Problems()));
		((JsonArray)setup.Root["steps"]!).RemoveAt(1);
		AddOns.AddToSetup(setup.Root, addOn with { After = null }, "Test");
		Equal("synthesis|pgpatcher|addon:My Patcher|texgen|playsave", string.Join("|", setup.Steps.Select(s => s.Key)), "saying nothing: before the LOD tools");
		// allowed again after a change: where it stands, its switch and what was set for it are the player's
		var mine = (JsonObject)setup.Root["steps"]![2]!;
		mine["on"] = false;
		mine["settings"]!["output_mod"] = "My Name For It";
		mine["settings"]!["deadline_min"] = 45;
		Check(AddOns.AddToSetup(setup.Root, addOn with { Hash = "another", Minutes = 30 }, "Test") == null, "nothing to say");
		Equal("synthesis|pgpatcher|addon:My Patcher|texgen|playsave", string.Join("|", setup.Steps.Select(s => s.Key)), "it keeps its place, and is there once");
		Check(mine["on"]!.GetValue<bool>() == false && mine["settings"]!["output_mod"]!.ToString() == "My Name For It" && mine["settings"]!["deadline_min"]!.GetValue<int>() == 45, "its switch, its output and its time stay");
		Equal("another", mine["settings"]!["sha"]!.ToString(), "and what was allowed is the new file");
		AddOns.AddToSetup(setup.Root, addOn with { Minutes = 90 }, "Test");
		Equal(90, mine["settings"]!["deadline_min"]!.GetValue<int>(), "a tool that needs longer now gets the time its file asks for");
		mine["on"] = true;
		// allowed, then changed
		var check = new CheckContext { Setup = setup, Mo2 = mo2, Profile = ProfileOf(f), States = ProfileOf(f).States() };
		var settings = new StepSettings(setup.Steps[2].Settings);
		var step = new AddOnStep(addOn.Key);
		// (the test's own folder has letters Mod Organizer's helper cannot read: that one refusal is right here, and no other)
		var helper = StepKit.HelperFails(mo2, addOn.ProgramPath, Path.GetDirectoryName(addOn.ProgramPath), addOn.Arguments);
		Equal(mo2.GameDir.Any(c => c > '\u00FF'), helper != null, "refused for its letters only when the game's folder has them");
		List<Issue> Blocking() => [.. step.Check(check, settings).Where(i => i.Blocking && i.Text != helper)];
		Equal(0, Blocking().Count, "allowed: nothing else blocks");
		File.AppendAllText(file, " ");
		Check(Blocking().Single().Text.Contains("changed since", StringComparison.Ordinal), "a file changed since is asked about again");
		Check(AddOns.InSetup(setup, addOn) && AddOns.Allowed(setup, addOn), "the old copy was allowed");
		var changedNow = AddOns.Find(mo2, ProfileOf(f)).Single().AddOn!;
		Check(AddOns.InSetup(setup, changedNow) && !AddOns.Allowed(setup, changedNow), "so Settings offers it again");
		// the real step: what starts is what was allowed
		f.WriteSetup((addOn.Key, setup.Steps[2].Settings.DeepClone().AsObject()));
		var changedCtx = StepContext(f, addOn.Key);
		using (changedCtx.Log) {
			Throws<StepFailedException>(() => step.Run(changedCtx, settings), "changed after the pre-check: it does not start");
		}
		var other = f.WriteSetup(("synthesis", new JsonObject()), ("pgpatcher", new JsonObject()), ("texgen", new JsonObject()), ("playsave", new JsonObject()));
		// an output name that is one of the player's mods
		Check(AddOns.OutputTaken(mo2, other, changedNow) == null, "a name nobody has");
		f.Mod("My Patcher Output - Test", ("Theirs.esp", false, []));
		Equal("My Patcher Output - Test", AddOns.OutputTaken(mo2, other, changedNow), "a mod of the player's is named, never replaced");
		Check(AddOns.OutputTaken(mo2, setup, changedNow) == null, "one already in the setup writes where the setup says, so that mod is no clash");
		// a folder of that name that will not list is taken too, and asking never throws
		var lockedOut = new DirectoryInfo(Path.Combine(f.Mods, "My Patcher Output - Test"));
		using (Unlisted(lockedOut)) {
			Equal("My Patcher Output - Test", AddOns.OutputTaken(mo2, other, changedNow), "a folder that does not list is named as taken");
		}
		// its two places cannot both hold
		Check(AddOns.AddToSetup(other.Root, changedNow with { After = "synthesis", Before = "pgpatcher" }, "Test") == null, "both can hold");
		((JsonArray)other.Root["steps"]!).RemoveAt(1);
		Check(AddOns.AddToSetup(other.Root, changedNow with { After = "pgpatcher", Before = "synthesis" }, "Test") is { } clash && clash.Contains("the other way round", StringComparison.Ordinal), "both cannot: the player is told");
		Directory.Delete(Path.Combine(f.Mods, "My Patcher Output - Test"), true);
		AddOns.AddToSetup(setup.Root, changedNow, "Test");
		Check(AddOns.Allowed(setup, changedNow), "and allowing it again takes the new file");
		settings = new StepSettings(setup.Steps.Single(s => s.Key == addOn.Key).Settings);
		Equal(0, Blocking().Count, "nothing blocks then");
		File.AppendAllText(file, " ");
		setup.Root[AddOns.NoAskSetting] = true;
		Equal(0, Blocking().Count, "unless the player switched the question off");
	}

	// a link in Mod Organizer's overwrite to a folder of the player's: a failed step's put-back moves nothing out of there, and what looks for
	// empty folders leaves the ones in it
	static void T_AFailedStepTakesNothingOutOfALinkedFolder()
	{
		using var f = new FakeMo2();
		var elsewhere = Path.Combine(f.Root, "Elsewhere");
		Directory.CreateDirectory(Path.Combine(elsewhere, "empty"));
		Junction(Path.Combine(f.Overwrite, "link"), elsewhere);
		StepRegistry.Replace(new FakeStep("synthesis", (_, _) => {
			File.WriteAllText(Path.Combine(elsewhere, "theirs.txt"), "written while the step worked");
			File.WriteAllText(Path.Combine(f.Overwrite, "half.txt"), "half made");
			throw new StepFailedException("made up: it fails here");
		}));
		f.WriteSetup(("synthesis", new JsonObject { ["output_mod"] = "Output A" }));
		Equal(RunState.Failed, Runner.Run(new RunRequest(f.SetupFile, f.Data)).State, "the made-up step fails");
		Check(!File.Exists(Path.Combine(f.Overwrite, "half.txt")), "what the step left in overwrite is out of it");
		Check(File.Exists(Path.Combine(elsewhere, "theirs.txt")), "and nothing went out of the folder the link points at");
		var some = Path.Combine(f.Overwrite, "meshes");
		Directory.CreateDirectory(Path.Combine(some, "actors", "none"));
		File.WriteAllText(Path.Combine(some, "kept.txt"), "x");
		Junction(Path.Combine(some, "actors", "link"), elsewhere);
		Directory.CreateDirectory(Path.Combine(some, "gone", "deeper"));
		Files.DeleteEmptyDirs(some);
		Check(!Directory.Exists(Path.Combine(some, "gone")) && !Directory.Exists(Path.Combine(some, "actors", "none")), "the empty folders are gone");
		Check(File.Exists(Path.Combine(some, "kept.txt")) && Files.IsLink(Path.Combine(some, "actors", "link")), "what holds a file or a link stays");
		Check(Directory.Exists(Path.Combine(elsewhere, "empty")), "and so does an empty folder behind the link");
	}

	// a command file run inside Mod Organizer: by this program, which gives it no window, and by its own word nothing else is run
	static void T_ACommandFileRunsWithNoWindow()
	{
		using var f = new FakeMo2();
		var mo2 = Mo2Instance.Load(f.Exe, f.Instance);
		var shell = Path.Combine(Environment.SystemDirectory, "cmd.exe");
		try {
			foreach (var (own, program, args) in new[] { (@"D:\Apps\Tool Runner 1.0\Tool Runner.exe", @"D:\Apps\Tool Runner 1.0\Tool Runner.exe", Quiet.Word + @" C:\x\run.cmd"), (null, shell, @"/c C:\x\run.cmd"),
				         (@"C:\Program Files\dotnet\dotnet.exe", shell, @"/c C:\x\run.cmd"), (Path.Combine(f.Mods, "Tool Runner", "Tool Runner.exe"), shell, @"/c C:\x\run.cmd") }) {
				Quiet.Program = own;
				Equal((program, args), Quiet.For(@"C:\x\run.cmd", mo2), own ?? "none");
			}
			Brand.WorkRootForTests = Path.Combine(f.Root, "work");
			var ran = Path.Combine(f.Root, "ran.txt");
			var file = Path.Combine(Brand.WorkRootForTests, "add-on", "run.cmd");
			Directory.CreateDirectory(Path.GetDirectoryName(file)!);
			// (named from the file's own folder: Wine's command processor reads no letter outside its old code page, and this path has some)
			File.WriteAllText(file, "@echo yes>\"%~dp0..\\..\\ran.txt\"\r\n@exit 7\r\n");
			Equal(7, Quiet.Run(file), "its end code");
			Check(File.Exists(ran), "it ran");
			File.Delete(ran);
			var elsewhere = Path.Combine(f.Root, "other.cmd");
			File.Copy(file, elsewhere);
			Equal(3, Quiet.Run(elsewhere), "a file this program did not write");
			Equal(3, Quiet.Run(Path.Combine(Brand.WorkRootForTests, "..", "other.cmd")), "nor by a way round");
			Equal(3, Quiet.Run(shell), "nor a program");
			Equal(3, Quiet.Run(Path.Combine(Brand.WorkRootForTests, "gone.cmd")), "nor one that is gone (a Stop took it away)");
			Check(!File.Exists(ran), "none of them ran");
		} finally {
			Quiet.Program = null;
			Brand.WorkRootForTests = null;
		}
	}

	// what the tool wrote goes into its own output mod; a tool that wrote nothing, or not what it promised, failed and its old output comes back
	static void T_AnAddOnsFilesGoIntoItsOwnMod()
	{
		using var f = new FakeMo2();
		File.WriteAllText(Path.Combine(f.Overwrite, "there before.ini"), "the player's");
		var mode = "good";
		StepRegistry.Replace(new FakeStep("synthesis", (ctx, s) => {
			var before = Runner.OverwriteFiles(ctx);
			if (mode != "nothing") {
				Directory.CreateDirectory(Path.Combine(f.Overwrite, "Docs"));
				File.WriteAllText(Path.Combine(f.Overwrite, "Docs", "log.txt"), "log");
				File.WriteAllText(Path.Combine(f.Overwrite, mode == "good" ? "MyPatch.esp" : "Other.esp"), "plugin");
				Directory.CreateDirectory(Path.Combine(f.Overwrite, "Root"));
				File.WriteAllText(Path.Combine(f.Overwrite, "Root", "from the game folder.txt"), "for the game folder");
			}
			AddOnStep.Collect(ctx, "synthesis", "Output A", "MyPatch.esp", before);
			ctx.SetAfter("Output A");
		}));
		f.WriteSetup(("synthesis", new JsonObject { ["output_mod"] = "Output A" }));
		Finishes(new RunRequest(f.SetupFile, f.Data), "the run finished");
		Check(File.Exists(Path.Combine(f.Mods, "Output A", "MyPatch.esp")) && File.Exists(Path.Combine(f.Mods, "Output A", "Docs", "log.txt")), "each file at its own place in its mod");
		Check(!File.Exists(Path.Combine(f.Mods, "Output A", "OutA.esp")), "the old output left it");
		Check(!File.Exists(Path.Combine(f.Overwrite, "MyPatch.esp")), "nothing of it stays in overwrite");
		Check(File.Exists(Path.Combine(f.Overwrite, "there before.ini")), "what was there before stays");
		Check(File.Exists(Path.Combine(f.Overwrite, "Root", "from the game folder.txt")), "and what stands there for the game folder is not the tool's");
		mode = "nothing";
		Check(Runner.Run(new RunRequest(f.SetupFile, f.Data)).Verdict.Contains("wrote nothing", StringComparison.Ordinal), "a tool that wrote nothing failed");
		Check(File.Exists(Path.Combine(f.Mods, "Output A", "MyPatch.esp")), "and the output stays");
		mode = "other";
		Check(Runner.Run(new RunRequest(f.SetupFile, f.Data)).Verdict.Contains("did not write MyPatch.esp", StringComparison.Ordinal), "nor one that did not write what it promised");
		Check(File.Exists(Path.Combine(f.Mods, "Output A", "MyPatch.esp")), "and the output stays");
	}

	// a tool newer than this release was proven with is a note, never a stop
	static void T_AToolNewerThanItWasProvenWithIsANote()
	{
		Equal<ToolRunner.Steps.Issue?>(null, ToolProof.Newer("synthesis", "0.37.1.0"), "the version it was proven with");
		Equal<ToolRunner.Steps.Issue?>(null, ToolProof.Newer("synthesis", "0.30"), "an older one is no news");
		Equal<ToolRunner.Steps.Issue?>(null, ToolProof.Newer("synthesis", ""), "one that cannot be read says nothing");
		Equal<ToolRunner.Steps.Issue?>(null, ToolProof.Newer("playsave", "9"), "a step with no tool");
		var newer = ToolProof.Newer("synthesis", "0.38.0");
		Check(newer is { Blocking: false } && newer.Text.Contains("0.38.0", StringComparison.Ordinal) && newer.Text.Contains("0.37.1", StringComparison.Ordinal), "a newer one is said, and only said");
		Check(ToolProof.Newer("landscapefixer", "2.0.7") != null, "a version only read about, never run, is not proven");
		foreach (var k in ToolProof.ProvenWith.Keys) {
			Check(StepCatalog.Known(k), k + " is a step");
		}
	}

	// a language file's words reach what no binding fills, what it leaves out stays English, and one that does not read changes nothing
	static void T_TheWindowCanBeTranslated()
	{
		Exception? failed = null;
		var t = new Thread(() => {
			try {
				var bound = new System.Windows.Controls.TextBlock();
				System.Windows.Data.BindingOperations.SetBinding(bound, System.Windows.Controls.TextBlock.TextProperty, new System.Windows.Data.Binding("Now") { Source = new { Now = "Start" } });
				var button = new System.Windows.Controls.Button { Content = "Start", ToolTip = "Starts it" };
				System.Windows.Automation.AutomationProperties.SetName(button, "Start");
				var left = new System.Windows.Controls.TextBlock { Text = "Not in the file" };
				var panel = new System.Windows.Controls.StackPanel();
				panel.Children.Add(button);
				panel.Children.Add(left);
				panel.Children.Add(bound);
				panel.Children.Add(new System.Windows.Controls.ContentControl { Content = new System.Windows.Controls.TextBlock { Text = "Inside" } });
				Equal("Inside|Not in the file|Start|Starts it", string.Join("|", ToolRunner.App.WindowWords.Seen(panel)), "what a translator gets");
				ToolRunner.App.WindowWords.Use(new Dictionary<string, string> { ["Start"] = "Starten", ["Starts it"] = "Startet es", ["Inside"] = "Innen", ["Not in the file"] = " " });
				ToolRunner.App.WindowWords.Tree(panel);
				Equal("Starten", button.Content?.ToString(), "a button");
				Equal("Startet es", button.ToolTip?.ToString(), "its tool tip");
				Equal("Starten", System.Windows.Automation.AutomationProperties.GetName(button), "what a screen reader says");
				Equal("Not in the file", left.Text, "an empty translation stays English");
				Equal("Start", bound.Text, "what a binding fills is left alone");
				Equal("Inside|Not in the file|Start|Starts it", string.Join("|", ToolRunner.App.WindowWords.Seen(panel)), "a file made with a language in use keeps its English keys");
				var themed = new System.Windows.Controls.TextBlock();
				themed.SetResourceReference(System.Windows.Controls.TextBlock.TextProperty, "SomeToken");
				themed.Resources["SomeToken"] = "Token";
				ToolRunner.App.WindowWords.Seen(themed);
				themed.Resources["SomeToken"] = "Another";
				Equal("Another", themed.Text, "a theme's text still follows its resource after the walk");
			} catch (Exception e) {
				failed = e;
			} finally {
				ToolRunner.App.WindowWords.Use(new Dictionary<string, string>());
			}
		});
		t.SetApartmentState(ApartmentState.STA);
		t.Start();
		t.Join();
		if (failed != null) {
			throw new InvalidOperationException("the language test: " + failed.Message, failed);
		}
		Check(ToolRunner.App.WindowWords.Read("not json", out var problem) == null && problem != "", "a file that does not read says why");
		Equal("Starten", ToolRunner.App.WindowWords.Read("{ \"Start\": \"Starten\", }", out _)?["Start"], "a file a person wrote reads");
	}

	// a question and its answer as files; no answer is said in time and leaves nothing behind
	static void T_TheCompanionAnswersOrIsPassedOver()
	{
		using var f = new FakeMo2();
		var mo2 = Mo2Instance.Load(f.Exe, f.Instance);
		var folder = Path.Combine(Path.GetDirectoryName(f.Exe)!, "plugins", "data", "ToolRunner");
		Check(!Companion.Ask(mo2, "Test", "ping", TimeSpan.FromMilliseconds(150), CancellationToken.None), "nobody there: no answer");
		Equal(0, Directory.GetFiles(folder).Length, "and nothing left behind");
		using var stop = new CancellationTokenSource();
		var heard = new List<string>();
		var answering = Task.Run(() => {
			while (!stop.IsCancellationRequested) {
				foreach (var ask in Directory.GetFiles(folder, "ask *.txt")) {
					heard.Add(File.ReadAllText(ask));
					var id = Path.GetFileNameWithoutExtension(ask)["ask ".Length..];
					File.Delete(ask);
					File.WriteAllText(Path.Combine(folder, $"done {id}.txt"), "ok");
				}
				Thread.Sleep(10);
			}
		});
		Check(Companion.Ask(mo2, "Test", "refresh", TimeSpan.FromSeconds(20), CancellationToken.None), "it answers");
		stop.Cancel();
		answering.Wait();
		Equal($"refresh\n{mo2.BaseDir}\nTest", heard.Single(), "what was asked, and of which Mod Organizer");
		// a read-in before the run's write that took a tick of the player's back out is named; "kept" and an old companion's "ok" are not
		Equal("mod A, plugin A.esp", Mo2Control.LostInReadBack("lost mod A|plugin A.esp"), "what was lost, in words");
		Check(Mo2Control.LostInReadBack("kept") == null && Mo2Control.LostInReadBack("ok") == null, "nothing lost");
		// ticks Mod Organizer would not take back are their own answer, with their own catalog entry - never read as put back
		Check(Mo2Control.LostInReadBack("unrestored mod B") == null, "a tick still out is never read as one put back");
		var still = Mo2Control.LostInReadBack("unrestored mod B|11 more", "unrestored ");
		Equal("mod B, 11 more", still, "the ticks still out, in words, with how many more");
		Equal("TR-442", RunnerErrors.Find(Mo2Control.UnrestoredWords(still!))?.Code, "its stop finds TR-442, never TR-440's put-back text");
		Check(Mo2Control.UnreadCopy("kept") == null && Mo2Control.UnreadCopy("unkept") == null, "only its own answer names a copy");
		Equal("kept 1 2.json", Mo2Control.UnreadCopy("unread kept 1 2.json"), "the copy kept from before the read-in");
		Equal("TR-444", RunnerErrors.Find(Mo2Control.UnreadWords(@"D:\MO2\plugins\data\ToolRunner\kept 1 2.json"))?.Code, "ticks that could not be read after it: a stop of its own");
		AfterARefusedKeep(mo2, folder);
		Equal(0, Directory.GetFiles(folder).Length, "and nothing left behind");
		// a Stop before the plugin took the question takes it back: nothing was done, and the plugin can no longer take it
		using (var stopped = new CancellationTokenSource(TimeSpan.FromMilliseconds(150))) {
			try {
				Companion.Switch(mo2, "Test", "Mod A", true, TimeSpan.FromSeconds(20), stopped.Token, out _);
				throw new InvalidOperationException("a Stop before the plugin looked: did not throw");
			} catch (OperationCanceledException e) {
				Check(e is not Companion.UnansweredException, "a Stop before the plugin looked: nothing was done, and it is no unknown");
			}
		}
		Equal(0, Directory.GetFiles(folder).Length, "the question taken back, nothing left behind");
		// a Stop after the plugin took a switch: what it did is waited for and said, never thrown away (the Stop comes the moment
		// it has taken it, however long that takes)
		Task Plugin(string a_answer, int a_delayMs, CancellationTokenSource a_stop) => Task.Run(() => {
			for (var i = 0; i < 1500; ++i) {
				foreach (var ask in Directory.GetFiles(folder, "ask *.txt")) {
					var id = Path.GetFileNameWithoutExtension(ask)["ask ".Length..];
					File.Delete(ask);
					a_stop.Cancel();
					Thread.Sleep(a_delayMs);
					if (a_answer != "") {
						File.WriteAllText(Path.Combine(folder, $"done {id}.txt"), a_answer);
					}
					return;
				}
				Thread.Sleep(10);
			}
		});
		using (var stopped = new CancellationTokenSource()) {
			var late = Plugin("set 1 was 0", 600, stopped);
			Check(Companion.Switch(mo2, "Test", "Mod A", true, TimeSpan.FromSeconds(20), stopped.Token, out var wasLate) && !wasLate, "the switch it made is said after the Stop");
			late.Wait();
		}
		using (var stopped = new CancellationTokenSource()) {
			var silent = Plugin("", 0, stopped);
			Throws<Companion.UnansweredException>(() => Companion.Switch(mo2, "Test", "Mod A", true, TimeSpan.FromSeconds(20), stopped.Token, out _), "taken and never answered: unknown, and said so");
			silent.Wait();
		}
		Equal(0, Directory.GetFiles(folder).Length, "and nothing left behind");
		var entry = Mo2MenuEntry.Text(@"D:\Tools\Tool Runner.exe");
		Check(entry.Contains("self._mine(base, profile)", StringComparison.Ordinal), "the plugin answers only for its own instance and profile");
		Check(entry.Contains("onNextRefresh", StringComparison.Ordinal) && entry.Contains("refresh(False)", StringComparison.Ordinal), "the plugin reads the lists back in, without saving its own over them");
		Check(entry.Contains("REFRESH_LIMIT_S", StringComparison.Ordinal) && entry.Contains("except Exception:", StringComparison.Ordinal), "a refresh that never ends, or is refused, does not silence it for good");
		CompanionRefreshGivenUp(entry);
		Check(!Mo2MenuEntry.Present(mo2), "no entry yet");
		Mo2MenuEntry.Add(mo2, @"D:\Tools\Tool Runner.exe");
		Check(Mo2MenuEntry.Present(mo2), "the entry is there");
		var control = new Mo2Control(mo2, "Test", RunLog.Null);
		Check(!control.HeldOpen, "Mod Organizer is not held open unless asked");
	}

	// A read-in that had to keep the player's change was refused: every later one asks to keep first - the put-back's too, which asks
	// for the plain read-in otherwise - until one has kept it
	static void AfterARefusedKeep(Mo2Instance a_mo2, string a_folder)
	{
		var readIn = typeof(Mo2Control).GetMethod("ReadBackIn", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
		// what the run's record holds of the keeps asked, as the run keeps it; each is on it before the companion hears it
		var owed = new List<string>();
		var late = 0;
		var control = new Mo2Control(a_mo2, "Test", RunLog.Null) {
			KeepAsked = id => {
				if (id == null) {
					owed.Clear();
				} else {
					late += File.Exists(Path.Combine(a_folder, $"ask {id}.txt")) ? 1 : 0;
					owed.Add(id);
				}
			},
		};
		string Asked(bool a_keep, params string[] a_answers) => AskedAs(a_keep, false, a_answers);
		string AskedAs(bool a_keep, bool a_mayClose, params string[] a_answers)
		{
			var asked = new List<string>();
			using var done = new CancellationTokenSource();
			var answering = Task.Run(() => {
				while (!done.IsCancellationRequested) {
					foreach (var ask in Directory.GetFiles(a_folder, "ask *.txt")) {
						string what;
						try {
							what = File.ReadAllText(ask).Split('\n')[0];
							File.Delete(ask);
						} catch (IOException) {
							continue;
						}
						asked.Add(what);
						late += what == "refresh keep" && (owed.Count == 0 || !ask.Contains(owed[^1], StringComparison.Ordinal)) ? 1 : 0;
						File.WriteAllText(Path.Combine(a_folder, $"done {Path.GetFileNameWithoutExtension(ask)["ask ".Length..]}.txt"), a_answers[Math.Min(asked.Count, a_answers.Length) - 1]);
					}
					Thread.Sleep(10);
				}
			});
			var (stopped, closes) = (false, false);
			try {
				closes = !(bool)readIn.Invoke(control, [CancellationToken.None, a_keep, a_mayClose])!;
			} catch (System.Reflection.TargetInvocationException e) when (e.InnerException is StepFailedException) {
				stopped = true;
			} finally {
				done.Cancel();
				answering.Wait();
			}
			return string.Join(", ", asked) + (stopped ? " - stopped" : closes ? " - closes" : "");
		}
		Equal("refresh keep - closes", AskedAs(true, true, "ok"), "an earlier companion before the run wrote anything: Mod Organizer closes as usual, no stop");
		Equal("refresh", Asked(false, "ok"), "nothing refused before: the run's own write is read in plainly");
		Equal("refresh keep - stopped", Asked(true, "unkept"), "ticks that could not be kept stop the run");
		Equal("refresh keep - stopped", Asked(false, "unkept"), "the put-back's read-in keeps first as well, and stops as long as it cannot");
		Equal("refresh keep - stopped", Asked(false, "lost mod A"), "a tick lost again and put back stops it too");
		Equal(3, owed.Count, "every keep none has answered with \"kept\" is on the run's record");
		Equal("refresh keep", Asked(false, "kept"), "once they are kept it goes on");
		Check(owed.Count == 0 && late == 0, "and the record lets go of them; each was on it under the question's own number before it was asked");
		Equal("refresh", Asked(false, "ok"), "and the next one is plain again");
		Equal("refresh keep - stopped", Asked(true, "unread kept 1 2.json"), "ticks that could not be read after it: stopped, never read in again without a look");
		Equal("refresh keep - stopped", Asked(true, "unread"), "an earlier companion's bare unread stops the step too");
		Equal("refresh keep - stopped", Asked(false, "ok"), "a companion from before \"refresh keep\" cannot keep them: stopped, never read in plainly");
		Equal("refresh keep - stopped", AskedAs(true, true, "ok"), "a change refused before is still held in Mod Organizer: a stop, whatever may close");
		Equal("refresh keep", Asked(false, "kept"), "and the keep stays owed until a companion that can has done it");
	}

	// The companion run for real in Python, with a made-up Mod Organizer and a clock of its own: a refresh Mod Organizer never
	// finishes holds the next question only until the limit, the question after it is answered then, and the refresh's late
	// "finished" answers nothing. Python is what Mod Organizer runs the plugin in: a PC without it cannot check this, and says so
	static void CompanionRefreshGivenUp(string a_entry)
	{
		var python = PythonExe();
		Check(python != null || OnWine(), "the companion's own code is checked in Python: install Python (or name it in ToolRunnerPython) to run this test");
		if (python == null) {
			return;
		}
		var dir = Path.Combine(Path.GetTempPath(), "Tool Runner tests", "companion " + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(Path.Combine(dir, "mo2"));
		try {
			File.WriteAllText(Path.Combine(dir, "menu.py"), a_entry);
			File.WriteAllText(Path.Combine(dir, "harness.py"), """
				import json, os, sys, time, types
				src, base = sys.argv[1], sys.argv[2]
				class Any:
				    def __init__(self, *a, **k): pass
				    def __getattr__(self, n): return Any()
				    def __call__(self, *a, **k): return Any()
				class Signal:
				    def __init__(self): self.calls = []
				    def connect(self, f): self.calls.append(f)
				    def emit(self, *a): [f(*a) for f in self.calls]
				class Watcher:
				    made = []
				    def __init__(self): self.paths, self.directoryChanged = [], Signal(); Watcher.made.append(self)
				    def directories(self): return list(self.paths)
				    def addPath(self, p): self.paths.append(p)
				for name in ("PyQt6", "PyQt6.QtCore", "PyQt6.QtGui", "PyQt6.QtWidgets"):
				    m = types.ModuleType(name)
				    m.QCoreApplication = m.QTimer = m.QIcon = m.QMessageBox = m.QFileInfo = m.QFileIconProvider = Any
				    m.QFileSystemWatcher = Watcher
				    sys.modules[name] = m
				mobase = types.ModuleType("mobase")
				class IPluginTool:
				    def __init__(self): pass
				mobase.IPluginTool = IPluginTool
				mobase.ModState = types.SimpleNamespace(ACTIVE=2)
				mobase.PluginState = types.SimpleNamespace(ACTIVE=2, INACTIVE=1)
				mobase.VersionInfo = lambda *a: a
				sys.modules["mobase"] = mobase
				ns = {"__name__": "menu"}
				exec(compile(open(src, encoding="utf-8").read(), src, "exec"), ns)
				clock = [1000.0]
				ns["time"] = types.SimpleNamespace(monotonic=lambda: clock[0], time=time.time)
				class Org:
				    def __init__(self): self.later, self.refreshes = [], 0
				    def pluginDataPath(self): return base
				    def basePath(self): return base
				    def profileName(self): return "Test"
				    def onNextRefresh(self, a_call, a_flag): self.later.append(a_call)
				    def refresh(self, a_save): self.refreshes += 1
				org = Org()
				e = ns["Entry"]()
				e._org = org
				d = os.path.join(base, "ToolRunner")
				os.makedirs(d)
				def ask(i, what):
				    with open(os.path.join(d, "ask %s.txt" % i), "w", encoding="utf-8") as f:
				        f.write("%s\n%s\nTest" % (what, base))
				def done(i):
				    p = os.path.join(d, "done %s.txt" % i)
				    return open(p, encoding="utf-8").read() if os.path.exists(p) else None
				ask("a", "refresh")
				e._look()
				assert org.refreshes == 1 and done("a") is None, "the refresh is asked of Mod Organizer, not answered yet"
				ask("b", "ping")
				clock[0] += ns["REFRESH_LIMIT_S"] - 1
				e._look()
				assert done("b") is None, "while the refresh may still finish, the next question waits"
				clock[0] += 2
				e._look()
				assert done("b") == "ok", "past the limit the next question is answered"
				org.later[0]()
				assert done("a") is None, "the refresh given up on answers nothing when it finishes late"
				# "refresh keep": the ticks Mod Organizer held before the read-in are compared with those after it
				class Mods:
				    def __init__(self, s): self.s = s
				    def allMods(self): return list(self.s)
				    def state(self, m): return 2 if self.s[m] else 0
				    def setActive(self, m, on): self.s[m] = on
				class Plugs:
				    def __init__(self, s): self.s = s
				    def pluginNames(self): return list(self.s)
				    def state(self, p): return 2 if self.s[p] else 1
				    def setState(self, p, st): self.s[p] = st == 2
				org.mods, org.plugs = {"A": True, "B": False}, {"A.esp": True}
				org.modList = lambda: Mods(org.mods)
				org.pluginList = lambda: Plugs(org.plugs)
				ask("k", "refresh keep")
				e._look()
				org.later[-1]()
				assert done("k") == "kept", "nothing lost in the read-in: kept (%r)" % done("k")
				ask("l", "refresh keep")
				e._look()
				# its own write of the player's tick failed: the read-in takes the tick back out
				org.mods["A"] = False
				org.later[-1]()
				assert done("l") == "lost mod A", "a tick taken back out is named (%r)" % done("l")
				assert org.mods["A"] is True, "and put back in Mod Organizer itself"
				def kept(end): return [n for n in os.listdir(d) if n.startswith("kept ") and n.endswith(end)]
				def snap(end): return json.load(open(os.path.join(d, kept(end)[0]), encoding="utf-8"))
				assert kept(" l back.json"), "the copy kept on disk stays, marked put back: the tick is in Mod Organizer's memory, not yet on disk"
				assert snap(" l back.json") == {"mod A": True, "mod B": False, "plugin A.esp": True}, "and it holds every tick as it stood before the read-in (%r)" % snap(" l back.json")
				org.plugs["A.esp"] = True
				ask("p", "refresh keep")
				e._look()
				assert kept(" p.json") and snap(" p.json")["plugin A.esp"] is True, "the ticks are on disk before the read-in, as they stood"
				org.plugs["A.esp"] = False
				org.later[-1]()
				assert done("p") == "lost plugin A.esp" and org.plugs["A.esp"] is True, "a plugin's tick too (%r)" % done("p")
				with open(os.path.join(d, "kept 0123456789ab x back.json"), "w") as f: f.write("{}")
				ask("q", "refresh keep")
				e._look()
				org.later[-1]()
				assert done("q") == "kept" and not kept(" l back.json") and not kept(" p back.json") and not kept(" q.json"), "a read-in that finds every tick on disk takes its own copy and every put-back copy of its profile away"
				assert kept(" x back.json"), "never another Mod Organizer's or profile's copy"
				# a put-back Mod Organizer does not take: said apart, and the copy stays
				ask("u", "refresh keep")
				e._look()
				org.mods["B"] = True
				org.plugs["A.esp"] = False
				class Stuck(Mods):
				    def setActive(self, m, on): raise RuntimeError("refused")
				org.modList = lambda: Stuck(org.mods)
				org.later[-1]()
				assert done("u") == "unrestored mod B" and org.mods["B"] is True and org.plugs["A.esp"] is True, "only the tick that could not be put back is named, never called back (%r)" % done("u")
				assert kept(" u.json") and snap(" u.json")["mod B"] is False, "and its copy stays on disk, holding the tick as it was"
				# a put-back copy whose tick is not on disk (Mod Organizer ended before it saved) is never taken on its name
				with open(os.path.join(d, "kept %s z back.json" % e._kept_tag()), "w", encoding="utf-8") as f: json.dump({"mod B": False}, f)
				org.modList = lambda: Mods(org.mods)
				ask("v", "refresh keep")
				e._look()
				org.later[-1]()
				assert done("v") == "kept" and kept(" u.json"), "a clean read-in later never takes a copy whose tick did not go back (%r)" % done("v")
				assert kept(" z back.json"), "nor a put-back copy whose tick the files do not hold"
				ask("w", "refresh keep")
				e._look()
				del org.mods["A"]
				org.later[-1]()
				assert done("w") == "kept", "a mod gone from the list meanwhile is no tick lost (%r)" % done("w")
				assert e._names(["mod %d" % i for i in range(12)]) == "|".join(["mod %d" % i for i in range(10)] + ["2 more"]), "past ten ticks, how many more"
				def nolist(): raise RuntimeError("no list")
				org.modList = nolist
				asked = org.refreshes
				ask("m", "refresh keep")
				e._look()
				assert done("m") == "unkept" and org.refreshes == asked, "ticks that cannot be read are kept nowhere, so nothing is read in (%r)" % done("m")
				org.modList = lambda: Mods(org.mods)
				ask("n", "refresh keep")
				e._look()
				org.modList = nolist
				org.later[-1]()
				assert done("n") == "unread " + os.path.basename(kept(" n.json")[0]), "ticks that cannot be read after the read-in: said so, and their copy stays (%r)" % done("n")
				# Windows' notice of the folder is what hears a question at once; the slow look only reconciles
				e2 = ns["Entry"]()
				e2.init(org)
				w = Watcher.made[-1]
				assert w.directories() == [d], "the questions' folder is watched once the plugin starts"
				assert ns["LOOK_EVERY_MS"] >= 1000, "the folder is no longer looked at twice a second"
				ask("c", "ping")
				w.directoryChanged.emit(d)
				assert done("c") == "ok", "a question is answered as soon as the folder's change is told"
				e2._look()
				assert w.directories() == [d], "and the folder is watched once, not again at each look"
				print("PASS")
				""");
			var psi = new ProcessStartInfo(python) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
			foreach (var a in new[] { "-I", Path.Combine(dir, "harness.py"), Path.Combine(dir, "menu.py"), Path.Combine(dir, "mo2") }) {
				psi.ArgumentList.Add(a);
			}
			using var p = Process.Start(psi)!;
			try {
				// (both read beside a wait that ends: a Python that hangs holds no test after it)
				var err = p.StandardError.ReadToEndAsync();
				var said = p.StandardOutput.ReadToEndAsync();
				var ended = p.WaitForExit(60_000);
				Check(ended, "the companion's check in Python ends within a minute");
				var read = ended && said.Wait(TimeSpan.FromSeconds(10)) && err.Wait(TimeSpan.FromSeconds(10));
				Check(!ended || read, "and what it said is read");
				if (read) {
					Check(said.Result.Trim() == "PASS", "the companion gives up a refresh that never finishes and hears the next question: " + said.Result.Trim() + " " + err.Result.Trim());
				}
			} finally {
				if (!p.HasExited) {
					Procs.KillWhole(p);
					p.WaitForExit(10_000);
				}
			}
		} finally {
			try {
				Directory.Delete(dir, true);
			} catch (IOException) {
			}
		}
	}

	// Python, where it is: named in ToolRunnerPython, else on the PATH (never Windows' store stand-in), else where python.org's
	// installers put it
	static string? PythonExe()
	{
		if (Environment.GetEnvironmentVariable("ToolRunnerPython") is { Length: > 0 } named && File.Exists(named)) {
			return named;
		}
		foreach (var d in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries)) {
			var exe = Path.Combine(d.Trim(), "python.exe");
			// (a Python 2 first on the PATH is passed by: the companion is Python 3 code, as Mod Organizer runs it)
			if (!d.Contains("WindowsApps", StringComparison.OrdinalIgnoreCase) && File.Exists(exe) && FileVersionInfo.GetVersionInfo(exe).FileMajorPart >= 3) {
				return exe;
			}
		}
		// the places python.org's installers put it: the Python install manager (pythoncore-*), the installer for one user and the
		// one for all users (Python3*), the newest of each first
		var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
		foreach (var (dir, pattern) in new[] { (Path.Combine(local, "Python"), "pythoncore-*"), (Path.Combine(local, "Programs", "Python"), "Python3*"),
			(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Python3*") }) {
			if (Directory.Exists(dir) && Directory.GetDirectories(dir, pattern).Select(x => Path.Combine(x, "python.exe")).Where(File.Exists).OrderDescending(StringComparer.Ordinal).FirstOrDefault() is { } found) {
				return found;
			}
		}
		return null;
	}

	// each step's help is its tool's own page (never a guess), and the save steps get DynDOLOD's clean-save help
	static void T_EveryToolStepHasItsHelpPage()
	{
		foreach (var s in StepCatalog.All.Where(s => s.Key is not ("shaders" or "xlodgen"))) {
			var help = ToolRunner.App.SettingsPanel.HelpPage(s.Key);
			Check(help is { } h && h.Url.StartsWith("https://", StringComparison.Ordinal) && !h.Url.Contains("?tab=files", StringComparison.Ordinal), $"{s.Name} has its page: {help?.Url}");
		}
		Equal("https://dyndolod.info/Help/Clean-Save", ToolRunner.App.SettingsPanel.HelpPage("cleansave")?.Url, "the clean save's help");
	}

	// a game that closed under an in-game step names the crash log written since the run began - Crash Logger's
	// and Trainwreck's in the SKSE folder, .NET Script Framework's in overwrite - and never an older one
	static void T_AGameCrashNamesItsCrashLog()
	{
		using var f = new FakeMo2();
		var skse = Path.Combine(f.Root, "SKSE");
		var trainwreck = Path.Combine(skse, "Crashlogs");
		var nsf = Path.Combine(f.Overwrite, "NetScriptFramework", "Crash");
		foreach (var d in new[] { skse, trainwreck, nsf }) {
			Directory.CreateDirectory(d);
		}
		var since = DateTime.Now.AddMinutes(-10);
		var old = Path.Combine(skse, "crash-2026-01-01-00-00-00.log");
		File.WriteAllText(old, "old");
		File.SetLastWriteTime(old, since.AddHours(-1));
		Equal<string?>(null, InGame.CrashReports([skse], [f.Overwrite], since).FirstOrDefault(), "a crash log from before the run is not this run's");
		Check(InGame.CrashNote(skse, f.Overwrite, since).Contains("no crash report", StringComparison.Ordinal), "said when there is none");
		var tw = Path.Combine(trainwreck, "crash-2026-11-07-21-00-00.log");
		File.WriteAllText(tw, "x");
		File.SetLastWriteTime(tw, since.AddMinutes(2));
		Equal<string?>(tw, InGame.CrashReports([skse], [f.Overwrite], since).FirstOrDefault(), "Trainwreck's, in its own folder");
		var net = Path.Combine(nsf, "Crash_2026_11_07_21_05_00.txt");
		File.WriteAllText(net, "x");
		File.SetLastWriteTime(net, since.AddMinutes(5));
		Equal<string?>(net, InGame.CrashReports([skse], [f.Overwrite], since).FirstOrDefault(), "the newest wins (.NET Script Framework's, in overwrite)");
		Check(InGame.CrashNote(skse, f.Overwrite, since).Contains(net, StringComparison.Ordinal), "the note names it");
		Check(InGame.CrashNote(skse, f.Overwrite, since).Contains(tw, StringComparison.Ordinal), "and the other crash logger's beside it");
	}
}
