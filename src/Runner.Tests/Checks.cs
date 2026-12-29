// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json.Nodes;
using ToolRunner;
using ToolRunner.Steps;

namespace ToolRunner.Tests;

// The checks of the PC before a run, a run again from the failed step, the player's changes during one
public static partial class Program
{
	// ------------------------------------------------------------------ the PC-level pre-checks (SystemChecks)
	static void SetLight(string a_path)
	{
		var b = File.ReadAllBytes(a_path);
		b[9] |= 0x02;
		File.WriteAllBytes(a_path, b);
	}

	static void T_DamagedPluginsAreToldBeforeARun()
	{
		using var f = new FakeMo2();
		var p = ProfileOf(f);
		Equal(0, SystemChecks.DamagedPlugins(p, []).Count(), "every plugin whole: nothing to say");
		File.WriteAllBytes(Path.Combine(f.Mods, "Base Mod", "BaseMod.esp"), []);
		File.WriteAllBytes(Path.Combine(f.Mods, "Output A", "OutA.esp"), new byte[500]);
		f.Mod("Off Mod", ("Unticked.esp", false, []));
		File.WriteAllBytes(Path.Combine(f.Mods, "Off Mod", "Unticked.esp"), []);
		var said = SystemChecks.DamagedPlugins(p, []).Single();
		Check(!said.Blocking && said.Text.StartsWith("2 switched-on plugin(s) are damaged", StringComparison.Ordinal) && said.Text.Contains("BaseMod.esp is a file with nothing in it (in \"Base Mod\")", StringComparison.Ordinal) &&
			said.Text.Contains("OutA.esp holds zeros where a plugin begins (in \"Output A\")", StringComparison.Ordinal) && !said.Text.Contains("Unticked", StringComparison.Ordinal), said.Text);
		Check(SystemChecks.DamagedPlugins(p, ["Output A"]).Single().Text.StartsWith("1 switched-on plugin(s)", StringComparison.Ordinal), "an output this run builds again is not looked at");
		// and the check before a run says it
		f.WriteSetup(("landscapefixer", new JsonObject { ["output_mod"] = "Output A" }));
		StepRegistry.Replace(new FakeStep("landscapefixer", (ctx, s) => WriteOutput(ctx, "landscapefixer", "Output A", "OutA.esp")));
		var gate = Runner.CheckStart(new RunRequest(f.SetupFile, f.Data));
		Check(gate.Starts && gate.Check.Single(i => i.Text.Contains("switched-on plugin(s) are damaged", StringComparison.Ordinal)).Text.StartsWith("1 ", StringComparison.Ordinal), "told, and it starts: " + gate.Why);
	}

	static void T_PluginLimitCountsByKind()
	{
		using var f = new FakeMo2();
		f.Mod("Lights", ("Light.esl", false, []), ("LightFlag.esp", false, []), ("LightMaster.esm", true, []), ("Unticked.esp", false, []), ("Big.esp", false, []));
		SetLight(Path.Combine(f.Mods, "Lights", "LightFlag.esp"));
		SetLight(Path.Combine(f.Mods, "Lights", "LightMaster.esm"));
		FakeMo2.Plugin(Path.Combine(f.Game, "Data", "ccTest.esl"), false);
		FakeMo2.Plugin(Path.Combine(f.Game, "Data", "Update.esm"), true);
		File.WriteAllText(Path.Combine(f.Game, "Skyrim.ccc"), "ccTest.esl\r\nccAbsent.esm\r\n");
		File.WriteAllText(Path.Combine(f.ProfileDir, "modlist.txt"), "+Lights\r\n" + f.Text("modlist.txt"));
		File.AppendAllText(Path.Combine(f.ProfileDir, "plugins.txt"), "*Light.esl\r\n*LightFlag.esp\r\n*LightMaster.esm\r\nUnticked.esp\r\n*Big.esp\r\n*Gone.esp\r\n*Update.esm\r\n");
		var c = SystemChecks.CountPlugins(ProfileOf(f));
		// full: Skyrim.esm, Update.esm (once, though plugins.txt names it too), the six of the fake, Big.esp; Gone.esp is nowhere
		Equal(9, c.Full, "full plugins");
		// light: the .esl, the flagged .esp, the flagged .esm, the Creation Club .esl that Skyrim.ccc names
		Equal(4, c.Light, "light plugins");
		Check(Plugins.LightOrNot(Path.Combine(f.Mods, "Lights", "Big.esp")) == false, "an unflagged .esp is full");
		Check(Plugins.LightOrNot(Path.Combine(f.Mods, "Lights", "LightMaster.esm")) == true, "an ESL-flagged .esm is light");
		Equal(0, SystemChecks.PluginLimit(c).Count(), "far from both limits");
		Check(SystemChecks.PluginLimit(new(255, 0)).Single().Blocking, "255 full plugins stop the run");
		Check(!SystemChecks.PluginLimit(new(254, 0)).Single().Blocking, "254 full plugins only warn (the outputs add more)");
		Equal(0, SystemChecks.PluginLimit(new(249, 4086)).Count(), "249 full and 4086 light: fine");
		Check(!SystemChecks.PluginLimit(new(10, 4096)).Single().Blocking, "4096 light plugins only warn");
		Check(SystemChecks.PluginLimit(new(10, 4097)).Single().Blocking, "4097 light plugins stop the run");
		var unread = SystemChecks.PluginLimit(new(250 - 10, 10, 20)).Single();
		Check(!unread.Blocking && unread.Text.Contains("could be over", StringComparison.Ordinal), "unreadable plugins are said, and what they could mean");
		// a plugin held open with no sharing cannot be read. One that has not changed since it was last read is still known (its
		// flags are remembered with its time and size); one that changed since is neither light nor full
		var locked = Path.Combine(f.Mods, "Lights", "LightFlag.esp");
		using (new FileStream(locked, FileMode.Open, FileAccess.Read, FileShare.None)) {
			Equal<bool?>(true, Plugins.LightOrNot(locked), "held but unchanged since it was read: still known");
			Equal(0, SystemChecks.CountPlugins(ProfileOf(f)).Unreadable, "and counted as what it is");
		}
		File.SetLastWriteTimeUtc(locked, DateTime.UtcNow.AddSeconds(10));
		using (new FileStream(locked, FileMode.Open, FileAccess.Read, FileShare.None)) {
			Equal<bool?>(null, Plugins.LightOrNot(locked), "an unreadable plugin is neither kind");
			Equal(1, SystemChecks.CountPlugins(ProfileOf(f)).Unreadable, "and counted apart");
		}
	}

	static void T_AdminOnOneSideOnly()
	{
		Equal(0, SystemChecks.Admin(false, false, false).Count(), "both normal");
		Check(SystemChecks.Admin(false, true, false).Single().Blocking, "Mod Organizer as administrator, the runner not: stop");
		Check(SystemChecks.Admin(false, false, true).Single().Blocking, "Mod Organizer set to always run as administrator: stop");
		Equal(2, SystemChecks.Admin(false, true, true).Count(), "both named");
		var self = SystemChecks.Admin(true, true, true).ToList();
		Check(self.Count == 1 && !self[0].Blocking, "the runner as administrator: one warning (whatever it starts runs as administrator too)");
	}

	static void T_ASecondMo2IsNamed()
	{
		var ours = @"C:\Games\MO2\ModOrganizer.exe";
		Equal(0, SystemChecks.OtherMo2([@"c:\games\mo2\MODORGANIZER.exe"], ours).Count(), "our own, any case");
		var i = SystemChecks.OtherMo2([ours, @"D:\Other MO2\ModOrganizer.exe", @"D:\Other MO2\ModOrganizer.exe"], ours).Single();
		Check(i.Blocking && i.Text.Contains(@"D:\Other MO2\ModOrganizer.exe", StringComparison.Ordinal), "another install stops the run, named once");
	}

	static void T_RestartBatteryAndLongPaths()
	{
		Equal(0, SystemChecks.Power(false, null).Count(), "plugged in, nothing pending");
		Check(!SystemChecks.Power(true, null).Single().Blocking, "a pending restart warns");
		var b = SystemChecks.Power(false, new(true, 40)).Single();
		Check(!b.Blocking && b.Text.Contains("40 %", StringComparison.Ordinal), "on battery warns with its level");
		Check(!SystemChecks.Power(false, new(true, 255)).Single().Text.Contains('%', StringComparison.Ordinal), "an unknown level is left out");
		var deep = Path.Combine(Path.GetTempPath(), new string('x', SystemChecks.LongFolder));
		Check(!SystemChecks.LongPaths([deep, deep, "", Path.GetTempPath()]).Single().Blocking, "a long folder warns once");
	}

	static void T_TroubleFoldersAreWarned()
	{
		SystemChecks.TroubleInput In(string a_game = @"C:\Games\Skyrim", string a_base = @"C:\Modding\MO2", string a_mods = @"C:\Modding\MO2\mods",
			string a_out = "", string a_docs = @"C:\Users\p\Documents", bool a_cfa = false, Func<string, bool>? a_net = null) =>
			new([("the game", a_game), ("Mod Organizer's instance", a_base), ("Mod Organizer's mods", a_mods), ("xLODGen's output folder", a_out)], a_docs,
				[@"C:\Program Files", @"C:\Program Files (x86)"], [@"C:\Users\p\OneDrive"], a_cfa, a_net ?? (_ => false));
		Equal(0, SystemChecks.TroubleFolders(In()).Count(), "a clean setup: nothing");
		var pf = SystemChecks.TroubleFolders(In(a_game: @"C:\Program Files (x86)\Steam\steamapps\common\Skyrim Special Edition")).Single();
		Check(!pf.Blocking && pf.Text.StartsWith(@"in C:\Program Files (x86), a folder Windows guards: the game (", StringComparison.Ordinal),
			"the game in Program Files warns");
		Equal(0, SystemChecks.TroubleFolders(In(a_game: @"C:\Program Files Extra\Skyrim")).Count(), "a folder that only starts with the same letters is not inside");
		Check(SystemChecks.TroubleFolders(In(a_docs: @"C:\Users\p\OneDrive\Documents")).Single().Text.Contains("Documents", StringComparison.Ordinal), "Documents in OneDrive warns");
		// the instance in OneDrive with its mods inside it: one warning, naming the instance only
		var one = SystemChecks.TroubleFolders(In(a_base: @"C:\Users\p\OneDrive\MO2", a_mods: @"C:\Users\p\OneDrive\MO2\mods")).Single();
		Check(one.Text.Contains("Mod Organizer's instance", StringComparison.Ordinal) && !one.Text.Contains("mods (", StringComparison.Ordinal), "one cause told once");
		Check(SystemChecks.TroubleFolders(In(a_out: @"C:\Users\p\OneDrive\LOD")).Single().Text.StartsWith(@"in C:\Users\p\OneDrive, a folder a cloud app keeps in step with the internet: xLODGen's output folder (", StringComparison.Ordinal), "a step's output in the cloud warns");
		Check(SystemChecks.TroubleFolders(In(a_game: @"C:\Users\p\OneDrive\Skyrim")).Single().Text.Contains("internet: the game (", StringComparison.Ordinal), "the game in the cloud warns");
		var net = SystemChecks.TroubleFolders(In(a_net: d => d.StartsWith(@"C:\Modding", StringComparison.Ordinal))).Single();
		Check(net.Text.Contains("Mod Organizer's instance (", StringComparison.Ordinal) && !net.Text.Contains("Mod Organizer's mods (", StringComparison.Ordinal) &&
			net.Text.StartsWith("on a network drive: ", StringComparison.Ordinal), "the network named once for the instance and the mods inside it");
		Check(SystemChecks.TroubleFolders(In(a_cfa: true)).Single().Text.Contains("controlled folder access", StringComparison.Ordinal), "controlled folder access warns");
		Check(SystemChecks.TroubleFolders(In(a_cfa: true, a_docs: @"C:\Users\p\OneDrive\Documents")).All(i => !i.Blocking), "every one only warns");
		// the real network probe on local paths
		// Windows' own folder: on the local disk on every PC (the temp folder can be set to a share)
		var local = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
		Check(!SystemChecks.IsNetworkPath(local), "Windows' folder is local");
		Check(!SystemChecks.IsNetworkPath(@"\\?\" + local), "a long-form local path is local");
		Check(SystemChecks.IsNetworkPath(@"\\server\share\mods") && SystemChecks.IsNetworkPath(@"\\?\UNC\server\share\mods"), "a share is a network folder");
		Check(SystemChecks.IsNetworkPath(@"\\.\UNC\server\share\mods"), "the device form of a share is a network folder");
		Check(!SystemChecks.IsNetworkPath(@"\\?\Volume{0b1c2d3e-0000-0000-0000-100000000000}\mods"), "a volume named by its id is local");
		// the same folder under two names is named once; cloud folders are taken once, a folder inside another left out
		var twice = SystemChecks.TroubleFolders(In(a_mods: @"C:\Users\p\OneDrive\x", a_out: @"C:\Users\p\OneDrive\x\")).Single();
		Equal(1, twice.Text.Split(@"OneDrive\x").Length - 1, "one folder, one mention");
		Equal(@"C:\Users\p\Dropbox", string.Join("|", SystemChecks.Roots([@"C:\Users\p\Dropbox\", @"c:\users\p\dropbox", @"C:\Users\p\Dropbox\Sub", ""])), "the cloud roots");
		// a probe that throws leaves only its own part out (every probe stubbed: the test never reads this PC)
		var notes = new List<ToolRunner.Steps.Issue>();
		var was = SystemChecks.ControlledFolderAccess;
		var clouds = SystemChecks.CloudFolders;
		var docs = SystemChecks.Documents;
		var pfs = SystemChecks.ProgramFolders;
		try {
			SystemChecks.ControlledFolderAccess = () => throw new System.Security.SecurityException("locked down");
			SystemChecks.CloudFolders = () => throw new InvalidOperationException("a settings file of the wrong shape");
			SystemChecks.Documents = () => @"C:\Users\p\Documents";
			SystemChecks.ProgramFolders = () => [@"C:\Program Files"];
			var input = SystemChecks.ReadTrouble([("the game", @"C:\Program Files\Skyrim")], notes);
			Check(!input.ControlledAccess && input.CloudFolders.Count == 0, "the failing probes give nothing");
			Equal(2, notes.Count, "each failing probe told once");
			Check(SystemChecks.TroubleFolders(input).Single().Text.Contains("Program Files", StringComparison.Ordinal), "the probes that read still warn");
		} finally {
			SystemChecks.ControlledFolderAccess = was;
			SystemChecks.CloudFolders = clouds;
			SystemChecks.Documents = docs;
			SystemChecks.ProgramFolders = pfs;
		}
	}

	// the check asked for by hand says whatever a start would be refused for: a fault of the setup itself, and a folder on a drive
	// that is not there
	static void T_TheCheckSaysWhatAStartWouldRefuse()
	{
		using var f = new FakeMo2();
		StepRegistry.Replace(new FakeStep("synthesis", (ctx, s) => WriteOutput(ctx, "synthesis", "Output A", "OutA.esp")));
		var setup = f.WriteSetup(("synthesis", new JsonObject { ["output_mod"] = "Output A" }));
		var mo2 = Mo2Instance.Load(f.Exe, f.Instance);
		Equal(0, Preflight.Whole(setup, mo2).Count(i => i.Blocking), "a right setup: " + string.Join("; ", Preflight.Whole(setup, mo2).Where(i => i.Blocking).Select(i => i.Text)));
		var gone = Enumerable.Range('D', 23).Reverse().Select(c => $"{(char)c}:\\").First(d => !Directory.Exists(d));
		foreach (var (key, value, code) in new[] { ("backups", "", "TR-111"), ("backups", gone + "Backups", "TR-220"), ("scratch", gone + "Scratch", "TR-220"), ("name", "..\\x", "") }) {
			var keep = setup.Root[key]?.DeepClone();
			setup.Root[key] = value;
			setup.Save();
			var stops = Preflight.Whole(setup, mo2).Where(i => i.Blocking).Select(i => i.Text).ToList();
			var start = Runner.CheckStart(new RunRequest(f.SetupFile, f.Data));
			Check(stops.Count > 0 && !start.Starts && stops.Contains(start.Refusals[0].Text), $"{key} = \"{value}\": the check says it as the start does: {string.Join("; ", stops)} / {start.Why}");
			Check(code == "" || RunnerErrors.Find(stops[0])?.Code == code, $"{key} = \"{value}\": with what to do: {stops[0]}");
			setup.Root[key] = keep;
		}
		// a profile that is gone, and none named: the preview says it as the check does, never in Windows' words
		foreach (var (name, code) in new[] { ("No such profile", "TR-201"), ("", "TR-111") }) {
			setup.Root["mo2"]!["profile"] = name;
			var said = "";
			try {
				RunPreview.Build(setup, mo2, [.. setup.EnabledSteps]);
			} catch (FileNotFoundException e) {
				said = e.Message;
			}
			Equal(code, RunnerErrors.Find(said)?.Code, $"the preview of a setup with the profile \"{name}\": {said}");
		}
	}

	static void T_PrecheckCarriesThePcChecks()
	{
		using var f = new FakeMo2();
		var setup = f.WriteSetup();
		var mo2 = Mo2Instance.Load(f.Exe, f.Instance);
		Equal(0, Preflight.Run(setup, mo2, []).Count(i => i.Blocking), "a clean fake: nothing blocks");
		var was = SystemChecks.Mo2Paths;
		try {
			SystemChecks.Mo2Paths = () => [Path.Combine(f.Root, "Another", "ModOrganizer.exe")];
			Check(Preflight.Run(setup, mo2, []).Any(i => i.Blocking && i.Text.Contains("another Mod Organizer", StringComparison.Ordinal)), "the check reaches the pre-check");
		} finally {
			SystemChecks.Mo2Paths = was;
		}
		var clouds = SystemChecks.CloudFolders;
		try {
			SystemChecks.CloudFolders = () => [f.Root];
			Check(Preflight.Run(setup, mo2, []).Any(i => i.Text.Contains("cloud app", StringComparison.Ordinal)), "the trouble folders reach the pre-check");
		} finally {
			SystemChecks.CloudFolders = clouds;
		}
		var unread = SystemChecks.Mo2Unreadable;
		try {
			SystemChecks.Mo2Unreadable = _ => true;
			var issues = Preflight.Run(setup, mo2, []);
			Check(issues.Any(i => i.Blocking && i.Text.StartsWith(SystemChecks.UnreadableText, StringComparison.Ordinal)), "an unreadable Mod Organizer stops the run");
		} finally {
			SystemChecks.Mo2Unreadable = unread;
		}
		// Mod Organizer set to always run as administrator, through the whole check; and its probe failing leaves the others
		var flagged = SystemChecks.AdminFlagged;
		try {
			SystemChecks.AdminFlagged = _ => true;
			Check(SystemChecks.Run(mo2, ProfileOf(f), []).Single(i => i.Blocking).Text.Contains("always run as administrator", StringComparison.Ordinal), "the flag stops the run");
			// (the run itself, not its check alone: refused before it writes or starts anything)
			StepRegistry.Replace(new FakeStep("landscapefixer", (ctx, s) => { }));
			f.WriteSetup(("landscapefixer", new JsonObject { ["output_mod"] = "Output A" }));
			var list = File.ReadAllBytes(ProfileOf(f).ModList);
			var refused = Runner.Run(new RunRequest(f.SetupFile, f.Data));
			Check(refused.State != RunState.Finished && refused.Verdict.Contains("always run as administrator", StringComparison.Ordinal), "a run is refused with that reason: " + refused.Verdict);
			Check(refused.Folder == null && File.ReadAllBytes(ProfileOf(f).ModList).SequenceEqual(list), "no record of a run, and the mod list as it was");
			SystemChecks.Mo2Unreadable = _ => throw new System.ComponentModel.Win32Exception(5);
			Check(SystemChecks.Run(mo2, ProfileOf(f), []).Any(i => i.Blocking && i.Text.Contains("always run as administrator", StringComparison.Ordinal)),
				"a failing process probe does not hide the flag");
		} finally {
			SystemChecks.AdminFlagged = flagged;
			SystemChecks.Mo2Unreadable = unread;
		}
		// a switched-off step's folder is not the run's business
		var offOut = Path.Combine(f.Root, new string('q', SystemChecks.LongFolder));
		var off = f.WriteSetup(("pandora", new JsonObject { ["output_dir"] = offOut }));
		((JsonObject)((JsonArray)off.Root["steps"]!)[0]!)["on"] = false;
		off.Save();
		Check(!Preflight.Run(Setup.Load(off.File), mo2, []).Any(i => i.Text.Contains(offOut, StringComparison.Ordinal)), "a switched-off step's output is not checked");
		// a step's output folder deep down is warned about too
		var deepOut = Path.Combine(f.Root, new string('o', SystemChecks.LongFolder));
		var withOut = f.WriteSetup(("pandora", new JsonObject { ["output_dir"] = deepOut }));
		Check(Preflight.Run(withOut, mo2, ["pandora"]).Any(i => i.Text.Contains(deepOut, StringComparison.Ordinal)), "a step's output folder is checked for its length");
	}

	// a blocking PC check refuses the run before anything is touched
	static void T_ASecondMo2RefusesTheRun()
	{
		using var f = new FakeMo2();
		StepRegistry.Replace(new FakeStep("landscapefixer", (ctx, s) => throw new InvalidOperationException("must not run")));
		f.WriteSetup(("landscapefixer", []));
		var before = f.Text("modlist.txt");
		var was = SystemChecks.Mo2Paths;
		try {
			SystemChecks.Mo2Paths = () => [Path.Combine(f.Root, "Another MO2", "ModOrganizer.exe")];
			var r = Runner.Run(new RunRequest(f.SetupFile, f.Data));
			Check(r.Folder == null && r.Verdict.StartsWith("not started", StringComparison.Ordinal) && r.Verdict.Contains("another Mod Organizer", StringComparison.Ordinal), r.Verdict);
			Equal(before, f.Text("modlist.txt"), "the profile untouched");
		} finally {
			SystemChecks.Mo2Paths = was;
		}
	}

	// a player's folder can be deeper than Windows' old 260-letter limit: the profile's own files are still read, changed and put back
	static void T_LongPathProfileWorks()
	{
		using var f = new FakeMo2("\r\n", string.Join('\\', Enumerable.Repeat("a long folder name for the test", 9)));
		Check(f.ProfileDir.Length > 300, "the fake sits past 260 letters");
		var p = ProfileOf(f);
		var snap = p.Snapshot();
		p.SetMods([], ["Base Mod"]);
		Check(!p.IsOn("Base Mod"), "a mod switched off in a long path");
		p.Restore(snap);
		Check(p.IsOn("Base Mod"), "and put back");
		Equal(7, SystemChecks.CountPlugins(p).Full, "its plugins counted");
	}

	// ------------------------------------------------------------------ run again from the failed step
	static Journal RunOf(RunState a_state, params (string Key, StepState State)[] a_steps) => new() {
		SetupFile = @"C:\Setups\Test.json", State = a_state, Steps = a_steps.Select(s => new StepRecord { Key = s.Key, State = s.State }).ToList(),
	};

	static void T_RetryStartsAtTheStepThatDidNotFinish()
	{
		var failed = RunOf(RunState.Failed, ("synthesis", StepState.Done), ("texgen", StepState.Failed), ("dyndolod", StepState.Skipped));
		Equal("texgen", Retry.FromStep(failed), "the failed step");
		var req = Retry.Request(failed, @"C:\Data")!;
		Equal("texgen", req.From, "from the failed step");
		Equal("dyndolod", req.Until, "to where the run ended");
		Equal<string?>(null, req.Only, "not one step only");
		Equal("dyndolod", Retry.FromStep(RunOf(RunState.Stopped, ("texgen", StepState.Done), ("dyndolod", StepState.Stopped))), "a stopped step");
		// "stop after this step": the run writes the steps it never reached as Skipped - the first of them is where it carries on
		Equal("dyndolod", Retry.FromStep(RunOf(RunState.Stopped, ("synthesis", StepState.Done), ("texgen", StepState.Done), ("dyndolod", StepState.Skipped))), "after a stop after");
		// refused before its first step (Mod Organizer would not close): every step Skipped - from the start
		Equal("texgen", Retry.FromStep(RunOf(RunState.Failed, ("texgen", StepState.Skipped), ("dyndolod", StepState.Skipped))), "nothing ran yet");
		Equal("dyndolod", Retry.FromStep(RunOf(RunState.Restored, ("texgen", StepState.Done), ("dyndolod", StepState.Running))), "put back after a crash");
		Equal<string?>(null, Retry.FromStep(RunOf(RunState.Finished, ("texgen", StepState.Done))), "a finished run has nothing to run again");
		Equal<string?>(null, Retry.FromStep(RunOf(RunState.Running, ("texgen", StepState.Running))), "a run not finished is put back first");
		Equal<string?>(null, Retry.FromStep(RunOf(RunState.Failed, ("texgen", StepState.Done))), "every step done");
	}

	static void T_RetryRunsOnlyWhatIsLeft()
	{
		using var f = new FakeMo2();
		var setup = f.WriteSetup(("pandora", new JsonObject()), ("playsave", new JsonObject()));
		var j = RunOf(RunState.Failed, ("pandora", StepState.Done), ("playsave", StepState.Failed));
		j.SetupFile = setup.File;
		var req = Retry.Request(j, f.Data)!;
		Equal("playsave", string.Join(",", Runner.Plan(setup, req.Only, req.From, req.Until).Select(s => s.Key)), "the plan of a run again holds only the steps left");
	}

	// The template a player's own theme starts from says that it holds the default look: value for value the default theme's, and
	// what that one leaves out is the window's own
	static void T_TheThemeTemplateHoldsTheDefaultLook()
	{
		static string? Of(System.Text.Json.Nodes.JsonNode? a_n) => (a_n is System.Text.Json.Nodes.JsonObject o ? o["value"] : a_n)?.ToString();
		var template = System.Text.Json.Nodes.JsonNode.Parse(ToolRunner.App.Theme.TemplateText())!;
		var look = System.Text.Json.Nodes.JsonNode.Parse(ToolRunner.App.Theme.ShippedText(ToolRunner.App.Theme.Default))!;
		var seen = 0;
		foreach (var group in new[] { "colors", "windowsAccent", "shape" }) {
			foreach (var (key, value) in look[group]!.AsObject()) {
				Equal(Of(value), Of(template[group]![key]), $"{group}: {key}");
				++seen;
			}
			foreach (var (key, _) in template[group]!.AsObject().Where(k => k.Key != "where")) {
				Check(look[group]![key] != null, $"{group}: {key} is the default theme's too");
			}
		}
		Check(seen >= 25, "every one of them looked at");
		static string Stops(System.Text.Json.Nodes.JsonNode a_t) =>
			string.Join(" ", a_t["gradients"]!["PrimaryAndProgress"]!["stops"]!.AsArray().Select(s => s!["color"] + "@" + s["at"]));
		Equal(Stops(look), Stops(template), "the gradient");
	}

	// the template's rules for a theme, held for every theme the program ships (more themes, each one checked):
	// text and its quieter kind readable on every panel, the outlined and the primary button's text readable, the three states
	// readable and apart, borders visible
	static void T_EveryShippedThemeKeepsTheRules()
	{
		static double Lum(string a_hex)
		{
			var c = Convert.FromHexString(a_hex.TrimStart('#')[^6..]);
			static double Lin(byte a_v) => a_v / 255.0 <= 0.03928 ? a_v / 255.0 / 12.92 : Math.Pow((a_v / 255.0 + 0.055) / 1.055, 2.4);
			return 0.2126 * Lin(c[0]) + 0.7152 * Lin(c[1]) + 0.0722 * Lin(c[2]);
		}
		static double Ratio(string a_a, string a_b) => (Math.Max(Lum(a_a), Lum(a_b)) + 0.05) / (Math.Min(Lum(a_a), Lum(a_b)) + 0.05);
		static double Hue(string a_hex)
		{
			var c = Convert.FromHexString(a_hex.TrimStart('#')[^6..]);
			double r = c[0] / 255.0, g = c[1] / 255.0, b = c[2] / 255.0, max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b));
			if (max - min < 1e-9) {
				return 0;
			}
			var h = max == r ? (g - b) / (max - min) % 6 : max == g ? (b - r) / (max - min) + 2 : (r - g) / (max - min) + 4;
			return (h * 60 + 360) % 360;
		}
		var names = ToolRunner.App.Theme.Shipped.Prepend(ToolRunner.App.Theme.Default).ToList();
		Check(names.Count >= 10 && names.Distinct().Count() == names.Count, "a real collection of themes, each named once");
		var light = 0;
		foreach (var name in names) {
			var t = System.Text.Json.Nodes.JsonNode.Parse(ToolRunner.App.Theme.ShippedText(name))!;
			Equal(name, t["name"]!["value"]!.ToString(), "the theme's own name is its file's");
			string C(string a_key) => t["colors"]![a_key]!["value"]!.ToString();
			void Need(string a_what, string a_a, string a_b, double a_least) =>
				Check(Ratio(a_a, a_b) >= a_least, $"{name}: {a_what} is {Ratio(a_a, a_b):0.00} : 1, needs {a_least:0.0} ({a_a} on {a_b})");
			var mode = t["windowsMode"]!["value"]!.ToString();
			Check(mode is "Light" or "Dark", name + ": its mode");
			light += mode == "Light" ? 1 : 0;
			Equal(mode == "Dark", Lum(C("Bg")) < 0.2, name + ": its mode matches its background");
			foreach (var back in new[] { "Bg", "Panel", "Panel2" }) {
				Need("text on " + back, C("Text"), C(back), 4.5);
				Need("quiet text on " + back, C("Muted"), C(back), 4.5);
			}
			foreach (var (state, backs) in new[] { ("Good", new[] { "Bg", "Panel", "Panel2", "GuidedFill" }), ("Warn", ["Bg", "Panel", "Panel2", "GuidedFill"]),
				         ("Bad", ["Bg", "Panel", "Panel2", "HoverFill", "BannerBad"]), ("Muted", ["GuidedFill", "HoverFill"]) }) {
				foreach (var back in backs) {
					Need($"{state} words on {back}", C(state), C(back), 4.5);
				}
			}
			foreach (var back in new[] { "Panel2", "HoverFill", "Panel" }) {
				Need("an outlined button's text on " + back, C("AccentLight"), C(back), 4.5);
			}
			foreach (var back in new[] { "Panel", "Bg" }) {
				Need("a heading on " + back, C("Accent"), C(back), 3.0);
				Need("a border on " + back, C("Line"), C(back), 1.25);
			}
			// (a setting's label is that color too, at the text's own size)
			Need("a setting's label", C("Accent"), C("Panel"), 4.5);
			var stops = t["gradients"]!["PrimaryAndProgress"]!["stops"]!.AsArray();
			Check(stops.Count >= 2, name + ": the primary gradient has its stops");
			foreach (var stop in stops) {
				Need("the primary button's text on its gradient", C("OnAccent"), stop!["color"]!.ToString(), 4.5);
			}
			Need("a tick on a ticked box", C("OnAccent"), C("Accent"), 4.5);
			foreach (var state in new[] { "Good", "Warn", "Bad" }) {
				Need(state + " on a panel", C(state), C("Panel"), 4.5);
				Need(state + " inside a box", C(state), C("Panel2"), 4.5);
			}
			foreach (var fill in new[] { "BannerBad", "GuidedFill", "HoverFill" }) {
				Need("text on " + fill, C("Text"), C(fill), 4.5);
			}
			// a picked row is the quieter accent laid over what is behind it, stronger under the pointer and while it is pressed
			string Over(string a_back, double a_part)
			{
				var (top, under) = (Convert.FromHexString(C("AccentDim").TrimStart('#')[^6..]), Convert.FromHexString(C(a_back).TrimStart('#')[^6..]));
				return "#" + Convert.ToHexString([.. top.Zip(under, (x, y) => (byte)Math.Round(x * a_part + y * (1 - a_part)))]);
			}
			foreach (var back in new[] { "Panel", "Panel2" }) {
				foreach (var part in ToolRunner.App.Theme.SelectedRow.Values.Distinct()) {
					Need($"text on a picked row of {back}, {part} strong", C("Text"), Over(back, part), 4.5);
				}
				Need("a picked row beside the others on " + back, Over(back, 0.55), C(back), 1.25);
			}
			foreach (var (a, b) in new[] { ("Good", "Warn"), ("Warn", "Bad"), ("Good", "Bad") }) {
				var d = Math.Abs(Hue(C(a)) - Hue(C(b)));
				Check(Math.Min(d, 360 - d) >= 25, $"{name}: {a} and {b} are told apart by hue too");
			}
			var accent = t["windowsAccent"]!.AsObject();
			Check(new[] { "Light3", "Light2", "Light1", "Base", "Dark1", "Dark2", "Dark3" }.All(k => accent[k] != null), name + ": Windows' own controls get all seven accent shades");
		}
		Check(light >= 3 && names.Count - light >= 3, "light and dark themes both");
		// Color-blind safe changes only the three states, over the default: each still readable there
		foreach (var state in new[] { "#0072B2", "#7A5C00", "#B34E00" }) {
			Check(Ratio(state, "#FFFFFF") >= 4.5 && Ratio(state, "#F3F6FA") >= 4.5, "a color-blind safe state is readable on the default's panels: " + state);
		}
		// a new theme started from an existing one: the whole template with that theme's values, under a free name, its lines of where kept
		var made = ToolRunner.App.Theme.CopyAs("Midnight", null);
		try {
			var copy = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(made))!;
			Equal("#0B1220", copy["colors"]!["Bg"]!["value"]!.ToString(), "the copy has the theme's colors");
			Check(copy["colors"]!["Bg"]!["where"]!.ToString().Length > 10 && copy["fonts"]!["Ui"]!["value"]!.ToString().Length > 0, "and the template's guidance and the values the theme left alone");
			Equal("Dark", copy["windowsMode"]!["value"]!.ToString(), "and its mode");
			Equal("Midnight copy", copy["name"]!["value"]!.ToString(), "under a name of its own");
			var second = ToolRunner.App.Theme.CopyAs("Midnight", null);
			try {
				Check(!string.Equals(second, made, StringComparison.OrdinalIgnoreCase), "a second copy never overwrites the first");
			} finally {
				File.Delete(second);
			}
			Check(ToolRunner.App.Theme.List().Any(x => x.File != null && string.Equals(x.File, made, StringComparison.OrdinalIgnoreCase) && x.Name == "Midnight copy"), "and it is listed as a theme of the player's");
		} finally {
			File.Delete(made);
		}
	}

	// the window's pictures read the way the window reads them: an Icon.ico WPF could not decode crashed the program at start
	// - a picture like that fails here, never on a player's screen. Covered: every picture compiled into the program
	// and every picture App.xaml's resources make; NOT a picture a window names by its own address (use the Logo resource way)
	static void T_EveryWindowPictureLoads()
	{
		string[] kinds = [".png", ".ico", ".jpg", ".jpeg", ".bmp", ".gif"];
		var read = new List<string>();
		Exception? failed = null;
		// every pixel copied out, past the size in its header (a PNG merely cut short is NOT refused - WPF draws what it has,
		// measured - so that is no crash and not what this catches)
		static void Whole(System.Windows.Media.Imaging.BitmapSource a_b, string a_what)
		{
			Check(a_b.PixelWidth > 0 && a_b.PixelHeight > 0, a_what + " has a size");
			var stride = (a_b.PixelWidth * a_b.Format.BitsPerPixel + 7) / 8;
			a_b.CopyPixels(new byte[stride * a_b.PixelHeight], stride, 0);
		}
		var t = new Thread(() => {
			try {
				var asm = typeof(ToolRunner.App.App).Assembly;
				// each picture compiled into the program
				using (var s = asm.GetManifestResourceStream(asm.GetName().Name + ".g.resources") ?? throw new InvalidOperationException("the program has no resources")) {
					using var r = new System.Resources.ResourceReader(s);
					foreach (System.Collections.DictionaryEntry e in r) {
						var name = (string)e.Key;
						if (kinds.Any(k => name.EndsWith(k, StringComparison.OrdinalIgnoreCase)) && e.Value is Stream pic) {
							using (pic) {
								foreach (var frame in System.Windows.Media.Imaging.BitmapDecoder.Create(pic, System.Windows.Media.Imaging.BitmapCreateOptions.PreservePixelFormat,
									System.Windows.Media.Imaging.BitmapCacheOption.OnLoad).Frames) {
									Whole(frame, name);
								}
							}
							read.Add(name);
						}
					}
				}
				// the program's own resources made as its window makes them (App.xaml names its own assembly in each picture's
				// address, so they read the same from here), each picture among them read. A process holds one WPF Application:
				// this test makes it, so no other test may
				Check(System.Windows.Application.Current == null, "no WPF Application made before this test (only one per process)");
				var app = new ToolRunner.App.App();
				app.InitializeComponent();
				// the gold accent brushes over the Fluent theme's (Windows' accent, blue on most PCs): they load,
				// and stand last, so they win
				Check(app.Resources.MergedDictionaries.Any(d => d.Contains("TextControlElevationBorderFocusedBrush")), "the accent brushes load with App.xaml");
				ToolRunner.App.Theme.Apply(ToolRunner.App.Theme.Default, false);
				string Accent() => app.Resources["AccentFillColorDefaultBrush"].ToString()!;
				string Shade() => app.Resources[ToolRunner.App.Theme.Mode == "Light" ? "SystemAccentColorDark1" : "SystemAccentColorLight2"].ToString()!;
				Equal(Shade(), Accent(), "a dark shade of the program's accent on the light look");
				var ours = app.Resources.MergedDictionaries.Last(d => d.Source?.OriginalString.EndsWith("/Accent.xaml", StringComparison.Ordinal) == true);
				Check(ReferenceEquals(app.Resources["TextControlElevationBorderFocusedBrush"], ours["TextControlElevationBorderFocusedBrush"]),
					"the text box's focus line is the program's own brush, not the Fluent theme's");
				// the theme draws its arrows, ticks and crosses with an icon font of Windows': each of them is in the program's own for Linux
				// (PresentationFramework.Fluent 10.0: every letter its templates take from that font)
				var linux = new System.Windows.ResourceDictionary();
				ToolRunner.App.App.Symbols(linux, false);
				Equal(0, linux.Count, "on Windows its own font stays");
				ToolRunner.App.App.Symbols(linux, true);
				Check(((System.Windows.Media.FontFamily)linux["SymbolThemeFontFamily"]).GetTypefaces().First().TryGetGlyphTypeface(out var symbols), "the font for Linux is read out of the program");
				const string used = "\uE70D\uE70E\uE72A\uE72B\uE73E\uE76B\uE76C\uE787\uE894\uE915\uE9AE\uEDD9\uEDDA\uEDDB\uEDDC\uF08E\uF090\uF169\u2714\u2716\u25CF\u25A0\u25B6";
				Equal("", string.Join(" ", used.Where(c => !symbols.CharacterToGlyphMap.ContainsKey(c)).Select(c => ((int)c).ToString("X4", System.Globalization.CultureInfo.InvariantCulture))), "symbols without a drawing");
				// the default look is App.xaml's own values, and they are its theme file's: the gallery's picture of the default and a
				// theme started from it show what the window shows
				var daylight = System.Text.Json.Nodes.JsonNode.Parse(ToolRunner.App.Theme.ShippedText(ToolRunner.App.Theme.Default))!;
				foreach (var (key, node) in daylight["colors"]!.AsObject()) {
					var resource = key switch { "Accent" or "AccentLight" or "AccentDim" => key, _ => key } + "Color";
					Equal(((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(node!["value"]!.ToString())).ToString(),
						((System.Windows.Media.Color)app.Resources[resource]).ToString(), $"App.xaml's {resource} is the default theme file's {key}");
				}
				// every shipped theme applies whole (no value left as the default's by a misread), takes its own mode and accent set, and
				// the default comes back as it was
				// (a light one straight after a light one, too: the accent drawn before does not stay)
				foreach (var name in ToolRunner.App.Theme.Shipped.Prepend("Paper")) {
					var problems = ToolRunner.App.Theme.Apply(name, false);
					Check(problems.Count == 0, $"the theme {name} applies with nothing left out: {string.Join("; ", problems)}");
					Equal(name, ToolRunner.App.Theme.Current, "the theme in use");
					var file = System.Text.Json.Nodes.JsonNode.Parse(ToolRunner.App.Theme.ShippedText(name))!;
					Equal(file["windowsMode"]!["value"]!.ToString(), ToolRunner.App.Theme.Mode, $"{name}'s mode");
					Equal(Shade(), Accent(), $"{name}'s accent, in the shade for its background");
					Equal(((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(file["colors"]!["Bg"]!["value"]!.ToString())).ToString(),
						((System.Windows.Media.Color)app.Resources["BgColor"]).ToString(), $"{name}'s background reached the window");
				}
				// Windows' own contrast schemes (10's four, 11's four): whatever is written in the accent, or on it, can be read
				foreach (var scheme in new[] { "000000 FFFF00 008000 FFFFFF", "000000 00FF00 0000FF FFFFFF", "000000 FFFFFF 1AEBFF 000000", "FFFFFF 000000 37006E FFFFFF",
					"202020 FFFFFF 8EE3F0 263B50", "FFFAEF 3D3D3D 903909 FFF5E3", "2D3236 FFFFFF A1BFDE 212D3B", "000000 FFFFFF D6B4FD 2B2B2B" }) {
					static System.Windows.Media.Color Of(string a_hex) => (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(a_hex.StartsWith('#') ? a_hex : "#" + a_hex);
					var c = scheme.Split(' ').Select(Of).ToArray();
					var made = ToolRunner.App.Theme.FromWindows(c[0], c[1], c[2], c[3])["colors"]!;
					System.Windows.Media.Color Color(string a_key) => Of(made[a_key]!["value"]!.ToString());
					Check(ToolRunner.App.Theme.Contrast(Color("Accent"), Color("Bg")) >= 4.5 && ToolRunner.App.Theme.Contrast(Color("OnAccent"), Color("Accent")) >= 4.5, "the headings and the buttons of " + scheme);
				}
				Check(ToolRunner.App.Theme.Apply(ToolRunner.App.Theme.ColorBlind, false).Count == 0 && ToolRunner.App.Theme.Apply(ToolRunner.App.Theme.HighContrast, false).Count == 0,
					"the two looks built in code apply");
				ToolRunner.App.Theme.Apply(ToolRunner.App.Theme.Default, false);
				Equal("#FFE9EEF5", ((System.Windows.Media.Color)app.Resources["BgColor"]).ToString(), "the default is back after the others");
				Equal("Light", ToolRunner.App.Theme.Mode, "and its mode");
				// a theme file changed while its look is in use: "Look again" brings the change into the window; a look built in has no file
				static List<string>? Again()
				{
					var here = System.Windows.Threading.Dispatcher.CurrentDispatcher;
					SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext(here));
					var frame = new System.Windows.Threading.DispatcherFrame();
					var asked = ToolRunner.App.Theme.AgainAsync();
					asked.ContinueWith(_ => frame.Continue = false, TaskScheduler.Default);
					System.Windows.Threading.Dispatcher.PushFrame(frame);
					return asked.GetAwaiter().GetResult();
				}
				Equal<List<string>?>(null, Again(), "the built-in look is no file's");
				Directory.CreateDirectory(ToolRunner.App.Theme.Folder);
				var mine = Path.Combine(ToolRunner.App.Theme.Folder, "Mine to change.json");
				try {
					File.WriteAllText(mine, """{ "colors": { "Bg": { "value": "#102030" } } }""");
					Equal(0, ToolRunner.App.Theme.Apply("Mine to change", false).Count, "a player's own theme applies");
					File.WriteAllText(mine, """{ "colors": { "Bg": { "value": "#405060" }, "Panel": { "value": "no color" } } }""");
					Equal(1, Again()?.Count, "what does not read in it is said");
					Equal("#FF405060", ((System.Windows.Media.Color)app.Resources["BgColor"]).ToString(), "the changed value is in the window");
				} finally {
					File.Delete(mine);
					ToolRunner.App.Theme.Apply(ToolRunner.App.Theme.Default, false);
				}
				// each theme's card in the gallery reads its own file, never the look in use
				var midnight = ToolRunner.App.Theme.LookOf("Midnight", null);
				Check(midnight.Dark && midnight.Problem == null && midnight.Bg.ToString() == "#FF0B1220" && midnight.About.Length > 0, "the gallery reads a theme without applying it");
				foreach (var k in app.Resources.Keys) {
					if (app.Resources[k] is System.Windows.Media.Imaging.BitmapSource b) {
						Whole(b, $"the {k} picture");
						read.Add(k.ToString() ?? "");
					}
				}
			} catch (Exception e) when (e is not OutOfMemoryException) {
				failed = e;
			}
		});
		t.SetApartmentState(ApartmentState.STA);
		t.Start();
		t.Join();
		if (failed != null) {
			throw new InvalidOperationException(failed.Message, failed);
		}
		Check(read.Contains("Logo") && read.Any(n => n.EndsWith(".png", StringComparison.OrdinalIgnoreCase)), "the header logo and its file are among them: " + string.Join(", ", read));
	}

	[System.Runtime.InteropServices.DllImport("user32.dll")]
	static extern bool GetWindowRect(nint a_hwnd, out Native.RECT a_rect);

	// a start with no window of its own that hits an error ends with exit 1 and its error in crash.txt - no window and no box of
	// it ever shows (a crash box of a start with no window would sit on the screen and be waited on forever). The real program,
	// built beside the tests, is started on a hidden desktop so even a broken build never reaches the player's screen; its
	// leak guard watches the player's screen too
	static void T_AWindowlessErrorShowsNothing()
	{
		Check(File.Exists(Path.Combine(AppContext.BaseDirectory, Brand.Name + ".exe")), "the program sits beside the tests");
		// a copy of the built program in a scratch folder of this test's own: its data folder (and the crash.txt it writes) is the
		// copy's, removed after - nothing is left in a folder that outlives the test
		// never under the temp folder: a program there keeps its data in local app data (AppPaths), so its crash.txt would be elsewhere
		var scratch = CopyPlace("windowless");
		var exe = Path.Combine(scratch, Brand.Name + ".exe");
		var crash = Path.Combine(scratch, Brand.Name + " Data", "crash.txt");
		var keep = HiddenDesktop.GuardPoll;
		HiddenDesktop.GuardPoll = TimeSpan.FromMilliseconds(50);
		try {
			// the copy inside the cleanup's reach: a copy that fails part way leaves nothing behind
			foreach (var f in Directory.GetFiles(AppContext.BaseDirectory, "*", SearchOption.AllDirectories)) {
				var rel = Path.GetRelativePath(AppContext.BaseDirectory, f);
				if (!rel.StartsWith(Brand.Name + " Data", StringComparison.OrdinalIgnoreCase)) {
					Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(scratch, rel))!);
					File.Copy(f, Path.Combine(scratch, rel));
				}
			}
			// its own data folder beside it before it starts: an app-data folder this PC chose for every copy never takes it
			Directory.CreateDirectory(Path.Combine(scratch, Brand.Name + " Data"));
			using var desk = new HiddenDesktop("Tool-Runner-test-windowless");
			// a folder Windows refuses to make: the snapshot's first step throws
			using var p = desk.Start($"\"{exe}\" --snapshot \"{Path.Combine(Path.GetTempPath(), "bad<name>")}\"", AppContext.BaseDirectory);
			// each window named the moment it is seen (gone by the time a message is written); one with no size is Windows' own
			// input helper (UAC_InputIndicatorOverlayWnd, 0x0 - measured), nothing a player can see
			var shown = new Dictionary<nint, string>();
			var sw = Stopwatch.StartNew();
			while (!p.HasExited && sw.Elapsed < TimeSpan.FromMinutes(2)) {
				foreach (var h in desk.Windows()) {
					if (!shown.ContainsKey(h) && Native.IsWindowVisible(h) && Native.GetWindowThreadProcessId(h, out var pid) != 0 && pid == p.Id &&
					    GetWindowRect(h, out var r) && r.Right > r.Left && r.Bottom > r.Top) {
						var inside = string.Join(" / ", Native.ChildWindows(h).Select(Native.WindowText).Where(t => t.Length > 0));
						shown[h] = $"{Native.ClassName(h)} '{Native.WindowText(h)}' {r.Right - r.Left}x{r.Bottom - r.Top} [{inside}]";
					}
				}
				Thread.Sleep(20);
			}
			if (!p.HasExited) {
				Procs.End(p);
			}
			Check(desk.Leak == null, "it showed on the player's screen: " + desk.Leak);
			Check(shown.Count == 0, "it showed " + string.Join("; ", shown.Values));
			Check(InTime(sw.Elapsed, TimeSpan.FromMinutes(2)), "it was still running after two minutes");
			Equal(1, p.ExitCode, "its exit code");
			Check(File.Exists(crash) && File.ReadAllText(crash).Contains("bad<name>", StringComparison.Ordinal), "its error was written in crash.txt");
		} finally {
			HiddenDesktop.GuardPoll = keep;
			// the copy's files are free once it ended (a moment after its exit)
			for (var i = 0; i < 20 && Directory.Exists(scratch); i++) {
				try {
					Directory.Delete(scratch, true);
				} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
					Thread.Sleep(250);
				}
			}
		}
	}

	// ------------------------------------------------------------------ a run never fights the player
	// a failed run left its outputs sitting empty in Mod Organizer: an output this tool made that holds only its meta.ini leaves the
	// mod list and its folder moves into the run's backup; one with files, or a mod the tool did not make, stays
	static void T_AnEmptyOutputLeavesTheModList()
	{
		using var f = new FakeMo2();
		var p = ProfileOf(f);
		p.EnsureMod("Empty Out");
		p.EnsureMod("Full Out");
		File.WriteAllText(Path.Combine(f.Mods, "Full Out", "Built.esp"), "x");
		f.Mod("Their Empty");
		File.WriteAllText(Path.Combine(f.ProfileDir, "modlist.txt"), "-Their Empty\r\n" + f.Text("modlist.txt"));
		var park = Path.Combine(f.Backups, "run");
		Check(p.TakeOutEmptyOutput("Empty Out", park), "the empty output was taken out");
		Check(!p.TakeOutEmptyOutput("Full Out", park), "an output with files stays");
		Check(!p.TakeOutEmptyOutput("Their Empty", park), "a mod the tool did not make stays, empty or not");
		var list = f.Text("modlist.txt");
		Check(!list.Contains("Empty Out", StringComparison.Ordinal), "its mod-list line is gone");
		Check(list.Contains("-Full Out", StringComparison.Ordinal) && list.Contains("-Their Empty", StringComparison.Ordinal), "the others keep their lines");
		Check(!Directory.Exists(Path.Combine(f.Mods, "Empty Out")), "its folder left the mods folder");
		Check(File.Exists(Path.Combine(park, "empty outputs", "Empty Out", "meta.ini")), "its folder is in the run's backup, never erased");
		Check(!p.Added.Contains("Empty Out") && p.Added.Contains("Full Out"), "it is no longer kept as an added mod");
		// a folder that cannot move (a file of it held open) keeps its line too - never a folder Mod Organizer would list as new;
		// and a take-out cut off after its folder moved finishes by taking out the line that was left
		p.EnsureMod("Held Out");
		using (new FileStream(Path.Combine(f.Mods, "Held Out", "meta.ini"), FileMode.Open, FileAccess.Read, FileShare.Read)) {
			var held = false;
			try {
				p.TakeOutEmptyOutput("Held Out", park);
			} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
				held = true;
			}
			Check(held || OnWine(), "a folder that cannot move says so");
		}
		if (OnWine()) {
			// (Linux moves a folder whatever is open in it: it is out already)
			Check(!f.Text("modlist.txt").Contains("Held Out", StringComparison.Ordinal), "and its line with it");
			return;
		}
		Check(Directory.Exists(Path.Combine(f.Mods, "Held Out")) && f.Text("modlist.txt").Contains("-Held Out", StringComparison.Ordinal),
			"the held folder and its line are as they were");
		Directory.CreateDirectory(Path.Combine(park, "empty outputs"));
		Directory.Move(Path.Combine(f.Mods, "Held Out"), Path.Combine(park, "empty outputs", "Held Out"));
		Check(p.TakeOutEmptyOutput("Held Out", park), "the line a cut-off take-out left is taken out");
		Check(!f.Text("modlist.txt").Contains("Held Out", StringComparison.Ordinal), "no line of a folder that is gone");
	}

	// the run never closes Mod Organizer while the player is working in it: in front AND touched within the quiet time
	static void T_PlayerUsingModOrganizerIsSeen()
	{
		int[] mo2 = [500, 600];
		Check(Mo2Control.PlayerUsing(mo2, 600, TimeSpan.FromSeconds(5)), "in front and just touched = in use");
		Check(!Mo2Control.PlayerUsing(mo2, 700, TimeSpan.FromSeconds(5)), "another program in front = not in use");
		Check(!Mo2Control.PlayerUsing(mo2, 600, Mo2Control.PlayerQuiet + TimeSpan.FromSeconds(1)), "in front but left alone = not in use");
		Check(!Mo2Control.PlayerUsing([], 0, TimeSpan.Zero), "no Mod Organizer = not in use");
		// the program's own presses are none of the player's: one after the other, the second while the first box still closes
		(long, long, long)[] presses = [(10_000, 10_010, 4_000), (10_020, 10_030, 4_000), (50_000, 50_010, 47_000)];
		Equal(4_000L, Native.TouchedAt(10_015, presses), "a box closed under the mouse: the player's last touch is the one before");
		Equal(47_000L, Native.TouchedAt(50_200, presses), "a moment after a press too");
		Equal(47_000L, Native.TouchedAt(47_000, presses), "their own touch before it stands");
		Equal(51_000L, Native.TouchedAt(51_000, presses), "and one after it");
		Check(!Mo2Control.PlayerUsing(mo2, 600, TimeSpan.FromSeconds(12), TimeSpan.FromSeconds(9)), "touched before the run started it (the click on START) = not in use");
		Check(Mo2Control.PlayerUsing(mo2, 600, TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(9)), "touched since the run started it = in use");
	}

	// every window's frame is painted in the theme's colors: Windows reads a color as 0x00BBGGRR
	static void T_WindowFrameColorsAreInWindowsOrder()
	{
		Equal(0x00332211, ToolRunner.App.WindowFrame.Ref(System.Windows.Media.Color.FromRgb(0x11, 0x22, 0x33)), "the color Windows is handed");
		Equal(0x00FFFFFF, ToolRunner.App.WindowFrame.Ref(System.Windows.Media.Colors.White), "white");
	}

	// A run never fights the player: what the player ticks, unticks or installs
	// while a run goes on is told apart from the run's own switches (and from a step's switch-and-put-back), so the put-back
	// keeps it instead of undoing it
	static void T_ThePlayersChangesDuringARunAreTold()
	{
		using var f = new FakeMo2();
		var p = ProfileOf(f);
		p.WatchForOthers();
		p.SetMods([], ["Output A"]);
		var was = p.OursNow();
		var snap = p.Snapshot();
		p.SetMods([], ["Output B"]);
		p.Restore(snap);
		p.OursBack(was);
		Equal(0, p.ChangedByOthers().Count, "the run's own switches and a step's put-back are not the player's");
		f.Mod("Players New");
		var list = f.Text("modlist.txt").Replace("+Base Mod", "-Base Mod");
		File.WriteAllText(Path.Combine(f.ProfileDir, "modlist.txt"), "+Players New\r\n" + list);
		var theirs = p.ChangedByOthers();
		Equal(2, theirs.Count, "two changes of the player's");
		Check(theirs.TryGetValue("Base Mod", out var b) && b == '-', "the mod the player unticked");
		Check(theirs.TryGetValue("Players New", out var n) && n == '+', "the mod the player installed and ticked");
		Check(!theirs.ContainsKey("Output A"), "the run's own switch is not the player's");
		Check(Profile.StatesOf(snap).ContainsKey("Base Mod") && !Profile.StatesOf(snap).ContainsKey("Players New"), "a snapshot's states read back");
		File.WriteAllText(Path.Combine(f.ProfileDir, "modlist.txt"), "-Folder Mod Organizer Found\r\n" + f.Text("modlist.txt"));
		Check(!p.ChangedByOthers().ContainsKey("Folder Mod Organizer Found"), "a folder Mod Organizer lists as off by itself is not the player's change");

		// A switch cut off between its record and the expectation that says it: the list tells which side of the write it
		// stopped on; written over since by the player, what the list holds is the player's
		using var g = new FakeMo2();
		var q = ProfileOf(g);
		q.OursFile = Path.Combine(g.Root, Profile.WatchFileName);
		q.WatchForOthers();
		var listFile = Path.Combine(g.ProfileDir, "modlist.txt");
		var beforeBytes = File.ReadAllBytes(listFile);
		var offBytes = System.Text.Encoding.UTF8.GetBytes(File.ReadAllText(listFile).Replace("+Base Mod", "-Base Mod"));
		var switchFile = Path.Combine(g.Root, Profile.SwitchFileName);
		void Cut(DateTime a_at)
		{
			var rec = new Profile.SwitchRecord { At = a_at, Before = Profile.ListPrint(beforeBytes), After = Profile.ListPrint(offBytes) };
			rec.Mods["Base Mod"] = new Profile.SwitchOf { Prior = '+', From = '+', To = '-' };
			File.WriteAllText(switchFile, System.Text.Json.JsonSerializer.Serialize(rec));
		}
		Profile Reread()
		{
			var r = ProfileOf(g);
			r.OursFile = q.OursFile;
			Check(r.LoadOurs(), "the record of a cut-off run reads");
			return r;
		}
		// cut off before the write, then the player unticks the same mod in Mod Organizer: the player's
		Cut(DateTime.UtcNow.AddMinutes(-5));
		File.WriteAllBytes(listFile, offBytes);
		Check(Reread().ChangedByOthers().TryGetValue("Base Mod", out var c1) && c1 == '-', "a switch the player made after the cut is the player's, never undone");
		// cut off after the write, nothing since: the run's own
		File.WriteAllBytes(listFile, offBytes);
		Cut(DateTime.UtcNow);
		Check(!Reread().ChangedByOthers().ContainsKey("Base Mod"), "the run's own write is the run's");
		Check(!File.Exists(switchFile), "and the record of the switch is done with");
		// cut off before the write, nothing since: as before the switch
		File.WriteAllBytes(listFile, beforeBytes);
		q.WatchForOthers();
		Cut(DateTime.UtcNow);
		Check(Reread().ChangedByOthers().Count == 0, "nothing written, nothing changed");
		// the player unticked a mod before the run switched it on for a tool, and the run was cut off before the write: the
		// player's untick is kept
		File.WriteAllBytes(listFile, offBytes);
		var offPrint = File.ReadAllBytes(listFile);
		var rec2 = new Profile.SwitchRecord { At = DateTime.UtcNow, Before = Profile.ListPrint(offPrint), After = Profile.ListPrint(beforeBytes) };
		rec2.Mods["Base Mod"] = new Profile.SwitchOf { Prior = '+', From = '-', To = '+' };
		rec2.Theirs["Base Mod"] = '-';
		File.WriteAllText(switchFile, System.Text.Json.JsonSerializer.Serialize(rec2));
		Check(Reread().ChangedByOthers().TryGetValue("Base Mod", out var c2) && c2 == '-', "the player's untick before the switch is kept");
		// and the same switch written and the run cut off while the tool runs: still the player's
		File.WriteAllBytes(listFile, beforeBytes);
		q.WatchForOthers();
		File.WriteAllBytes(listFile, offBytes);
		var w = q.OursNow();
		q.SetMods(["Base Mod"], []);
		Check(q.ChangedByOthers().TryGetValue("Base Mod", out var c3) && c3 == '-', "the player's untick is told while the run's switch stands over it");
		Check(Reread().ChangedByOthers().TryGetValue("Base Mod", out var c4) && c4 == '-', "and after a crash there");
		q.SetMods([], ["Base Mod"]);
		q.OursBack(w);
		Check(q.ChangedByOthers().TryGetValue("Base Mod", out var c5) && c5 == '-', "the step's put-back: the list itself tells it");
		File.WriteAllBytes(listFile, beforeBytes);
		Check(!q.ChangedByOthers().ContainsKey("Base Mod"), "and a later tick of the player's wins over the old untick");
		// the expectation did not save after a switch (its file held by another program): the switch's record stays, marked
		// written, and a crash after it - the list written over since - still reads the switch as the run's
		q.WatchForOthers();
		using (new FileStream(q.OursFile, FileMode.Open, FileAccess.Read, FileShare.None)) {
			q.SetMods([], ["Base Mod"]);
		}
		Check(File.Exists(switchFile), "the switch's record stays while the expectation did not save");
		File.WriteAllText(listFile, "-Folder Seen Later\r\n" + File.ReadAllText(listFile));
		Check(!Reread().ChangedByOthers().ContainsKey("Base Mod"), "and the run's own switch stays the run's after a crash");
		Check(!File.Exists(switchFile), "the record goes once the expectation is saved");
		// a step's switch whose expectation did not save, taken back by the step's own put-back (a Toggle) while it still does
		// not save: a crash then reads the list as the step left it, never the put-back as the player's change
		File.WriteAllBytes(listFile, beforeBytes);
		q.WatchForOthers();
		var stepBefore = q.OursNow();
		var stepSnap = q.Snapshot();
		using (new FileStream(q.OursFile, FileMode.Open, FileAccess.Read, FileShare.None)) {
			q.SetMods([], ["Base Mod"]);
			q.Restore(stepSnap);
			q.OursBack(stepBefore);
		}
		Check(File.Exists(switchFile), "the record stays while the expectation does not save");
		Check(!Reread().ChangedByOthers().ContainsKey("Base Mod"), "and the step's own put-back is no change of the player's after a crash");
		Check(!File.Exists(switchFile), "the record goes once the expectation is saved");
		q.WatchForOthers();
		q.SetMods([], ["Base Mod"]);
		q.Restore(stepSnap);
		q.OursBack(stepBefore);
		Check(!File.Exists(switchFile) && !q.ChangedByOthers().ContainsKey("Base Mod"), "with the expectation saved, nothing stays on record");
		// a switch record that does not read may hold the player's change: nothing is put back on it
		File.WriteAllText(switchFile, "{ not a record");
		Throws<IOException>(() => Reread(), "a switch record that does not read stops the put-back");
		Check(!File.Exists(switchFile) && File.Exists(switchFile + ".unreadable"), "and is set aside");
		// pressed again, the put-back goes ahead without it (Reread checks that it reads)
		_ = Reread();
		// one held by another program may read later: it stays where it is
		File.WriteAllText(switchFile, "{}");
		using (new FileStream(switchFile, FileMode.Open, FileAccess.Read, FileShare.None)) {
			Throws<IOException>(() => Reread(), "a held switch record stops the put-back");
		}
		Check(File.Exists(switchFile), "and stays for the next put-back");
		File.Delete(switchFile);
	}

	// only Landscape Fixer - a setup still naming SnowFixer or AutoBlend is told so in plain words
	static void T_OnlyLandscapeFixerIsSupported()
	{
		using var f = new FakeMo2();
		var s = f.WriteSetup(("snowfixer", []), ("autoblend", []));
		var p = s.Problems();
		Check(p.Count(x => x.Contains("Landscape Fixer replaced it", StringComparison.Ordinal)) == 2, "both old steps named: " + string.Join(" | ", p));
		Check(s.NotKnown.Count == 0, "not left out as a step this version does not have: they are told about plainly");
		Check(!StepCatalog.Known("snowfixer") && !StepCatalog.Known("autoblend") && StepCatalog.Known("landscapefixer"), "only Landscape Fixer is a step");
		Equal("Testing MO2.json", LandscapeFixerStep.InstanceFile(@"C:\Modding\Testing MO2\ModOrganizer.ini"), "its settings file is named after the instance's folder");
	}

	static void T_LauncherToolsAreToldThisRunsProfile()
	{
		var had = "{ \"Mo2ProfileName\": \"Another\", \"OutputLocation\": \"E:\\\\Other\", \"UiTheme\": \"system\" }";
		var at = System.Text.Json.Nodes.JsonNode.Parse(ToolRunner.Steps.LauncherStep.PointedAt(had, @"C:\M", "Test", @"C:\G", @"C:\M\mods\Out"))!;
		Equal("Test", (string?)at["Mo2ProfileName"], "this run's profile");
		Equal(@"C:\M\mods\Out", (string?)at["OutputLocation"], "this run's output");
		Equal("system", (string?)at["UiTheme"], "the player's other settings stay");
		Equal("Test", (string?)System.Text.Json.Nodes.JsonNode.Parse(ToolRunner.Steps.LauncherStep.PointedAt(null, @"C:\M", "Test", @"C:\G", @"C:\O"))!["Mo2ProfileName"], "a tool never run before");
		// Vortex: no Mod Organizer, so its shared settings file, told "None / Vortex" and nothing of an instance
		var plain = System.Text.Json.Nodes.JsonNode.Parse(ToolRunner.Steps.LauncherStep.PointedAt("{ \"ModManager\": 1, \"Mo2InstancePath\": \"E\", \"Mo2ProfileName\": \"A\" }", null, "Test", @"C:\G", @"C:\O"))!;
		Check((int)plain["ModManager"]! == 0 && (string?)plain["Mo2InstancePath"] == "" && (string?)plain["Mo2ProfileName"] == "" && (string?)plain["GameLocation"] == @"C:\G", "with Vortex it reads the game folder itself");
		Check(LandscapeFixerStep.SettingsFileIn(null).EndsWith(@"\LandscapeFixer\settings.json", StringComparison.Ordinal), "from the file it reads without Mod Organizer");
		// Its author's word (Landscape Fixer): its settings file is no stable contract. A file it wrote that no longer
		// holds a field this program points it with (renamed in a newer version) is not written over: the step stops, names
		// the field, and says the fault is Tool Runner's to report - never the tool author's
		Equal<string?>(null, LauncherStep.MissingField("{ \"ModManager\": 1, \"Mo2InstancePath\": \"C:\\\\M\", \"Mo2ProfileName\": \"A\", \"GameLocation\": \"C:\\\\G\", \"OutputLocation\": \"C:\\\\O\" }"), "all five fields there");
		// the field that tells it the mods are Mod Organizer's is one too, and the stop says what it is for
		const string noManager = "{ \"Mo2InstancePath\": \"C:\\\\M\", \"Mo2ProfileName\": \"A\", \"GameLocation\": \"C:\\\\G\", \"OutputLocation\": \"C:\\\\O\" }";
		Equal("ModManager", LauncherStep.MissingField(noManager), "a file without the mod manager's field is found");
		Check(LauncherStep.SettingsProblem(noManager, "Landscape Fixer")?.Contains("\"ModManager\", which Tool Runner sets to tell it which mod manager holds the mods", StringComparison.Ordinal) == true,
			"and the stop names what that field is for");
		Equal<string?>(null, LauncherStep.MissingField(null), "no file yet: a new one gets them all");
		Equal("Mo2InstancePath", LauncherStep.MissingField("{}"), "a file the tool wrote with no fields holds none of them");
		Equal("Mo2InstancePath", LauncherStep.MissingField("[1, 2]"), "a file that holds no settings object holds none of them");
		Throws<System.Text.Json.JsonException>(() => LauncherStep.MissingField("{ not settings"), "a file that does not read is said, never taken as complete");
		Equal("OutputLocation", LauncherStep.MissingField("{ \"Mo2InstancePath\": \"C:\\\\M\", \"Mo2ProfileName\": \"A\", \"GameLocation\": \"C:\\\\G\", \"OutputFolder\": \"C:\\\\O\" }"), "a renamed field is found");
		// the game's folder is one of them
		Equal("GameLocation", LauncherStep.MissingField("{ \"Mo2InstancePath\": \"C:\\\\M\", \"Mo2ProfileName\": \"A\", \"GameDirectory\": \"C:\\\\G\", \"OutputLocation\": \"C:\\\\O\" }"), "the game's folder under another name is found too");
		Check(LauncherStep.OursToFix("Landscape Fixer").Contains("Tool Runner's GitHub page, never on Landscape Fixer's Mod Page", StringComparison.Ordinal), "and the report goes to Tool Runner");
		// what the step itself stops on, before anything is changed: a file that is there but blank stops it as well
		Equal<string?>(null, LauncherStep.SettingsProblem(null, "Landscape Fixer"), "no settings file yet: the step goes on");
		foreach (var blank in new[] { "", "   ", "\r\n\t \n" }) {
			Check(LauncherStep.SettingsProblem(blank, "Landscape Fixer")?.Contains("settings file is empty", StringComparison.Ordinal) == true, $"a blank settings file stops the step ({blank.Length} characters)");
			Equal("Mo2InstancePath", LauncherStep.MissingField(blank), "and holds none of the fields");
		}
		Check(LauncherStep.SettingsProblem("{ not settings", "Landscape Fixer")?.Contains("does not read as settings", StringComparison.Ordinal) == true, "a file that does not read stops it");
		Check(LauncherStep.SettingsProblem("{}", "Landscape Fixer")?.Contains("no longer holds \"Mo2InstancePath\"", StringComparison.Ordinal) == true, "a file that lost a field stops it");
	}

	static void T_SynthesisUsesTheGameModOrganizerRuns()
	{
		var at = SynthesisStep.WithDataFolder("{ \"DataPathOverride\": null, \"a\": 1 }", @"C:\Game's Copy\Data");
		Check(at.Contains(@"C:\\Game", StringComparison.Ordinal) && !at.Contains("null", StringComparison.Ordinal), "the folder written, its backslashes escaped");
		var own = "{ \"DataPathOverride\": \"E:\\\\Mine\" }";
		Equal(own, SynthesisStep.WithDataFolder(own, @"C:\Other"), "a data folder the player set stays");
	}
}
