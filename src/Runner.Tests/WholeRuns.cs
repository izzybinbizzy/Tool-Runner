// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json.Nodes;
using ToolRunner;
using ToolRunner.Steps;

namespace ToolRunner.Tests;

// Whole runs with made-up steps: outputs off and on, an old output used again, a record written whole
public static partial class Program
{
	// ------------------------------------------------------------------ the whole run, with test steps
	sealed class FakeStep(string a_key, Action<RunContext, StepSettings> a_run) : IStep
	{
		public string Key => a_key;
		public void Run(RunContext a_ctx, StepSettings a_s) => a_run(a_ctx, a_s);
		public IEnumerable<Issue> Check(CheckContext a_c, StepSettings a_s) => [];
	}

	static void WriteOutput(RunContext a_ctx, string a_step, string a_mod, string a_plugin)
	{
		StepKit.ParkMod(a_ctx, a_step, a_mod);
		FakeMo2.Plugin(Path.Combine(a_ctx.Mo2.ModDir(a_mod), a_plugin), false);
		File.WriteAllText(Path.Combine(a_ctx.Mo2.ModDir(a_mod), "new.txt"), "fresh");
		a_ctx.SetAfter(a_mod);
	}

	// A whole run with the directory cache mod loading its cache blind: the final save makes the game's list anew after
	// everything the run changed, so nothing is left to say - and a command of the setup that runs after it counts as a
	// change again, said with what to do if it changes game files
	static void T_ACommandAfterTheRunCountsAsAChange()
	{
		using var f = new FakeMo2();
		f.Mod("CRDW");
		var modlist = Path.Combine(f.ProfileDir, "modlist.txt");
		File.WriteAllText(modlist, File.ReadAllText(modlist).Replace("+Base Mod", "+CRDW\r\n+Base Mod", StringComparison.Ordinal));
		var own = Path.Combine(f.Mods, "CRDW", Crdw.IniRel);
		Directory.CreateDirectory(Path.GetDirectoryName(own)!);
		File.WriteAllText(Path.Combine(Path.GetDirectoryName(own)!, "CRDW.dll"), "x");
		var asThePlayerHasIt = "[General]\r\nShowPopUp=b:false\r\nMode=s:LOAD\r\n";
		File.WriteAllText(own, asThePlayerHasIt);
		StepRegistry.Replace(new FakeStep("landscapefixer", (ctx, s) => WriteOutput(ctx, "landscapefixer", "Output A", "OutA.esp")));
		// the final save's game start, as far as the game's list goes
		var modeAtTheStart = "";
		StepRegistry.Replace(new FakeStep("playsave", (ctx, s) => {
			GameStart.Prepare(ctx);
			modeAtTheStart = Crdw.Parse(File.ReadAllText(own)).Mode;
		}));
		var setup = f.WriteSetup(("landscapefixer", new JsonObject { ["output_mod"] = "Output A" }), ("playsave", []));
		setup.Root["skseLogs"] = Path.Combine(f.Root, "no logs here");
		setup.Save();
		var r = Runner.Run(new RunRequest(f.SetupFile, f.Data));
		Equal(RunState.Finished, r.State, r.Verdict);
		Equal("CACHE", modeAtTheStart, "the final save's game start makes the list anew: the run changed the game's files before it");
		var j = Journal.Load(r.Folder!);
		Equal(0, j.FilesChanged, "and nothing changed after that list was made");
		Check(!j.Notes.Any(n => n.Contains("Cached Recursive Directory Walk", StringComparison.Ordinal)), "so nothing is left to say about it: " + string.Join(" | ", j.Notes));
		Equal(asThePlayerHasIt, File.ReadAllText(own), "the mod's own file is back as the player had it");
		Check(!j.NeedsRestore, "and nothing is left to put back");
		var cmd = Path.Combine(Environment.SystemDirectory, "cmd.exe");
		setup = Setup.Load(f.SetupFile);
		setup.Root["afterRun"] = new JsonArray($"\"{cmd}\" /c exit 0");
		setup.Save();
		r = Runner.Run(new RunRequest(f.SetupFile, f.Data));
		Equal(RunState.Finished, r.State, r.Verdict);
		j = Journal.Load(r.Folder!);
		Equal(1, j.FilesChanged, "a command of the setup ran after that list was made: counted as a change, whatever the command did");
		Check(j.Notes.Any(n => n.Contains("Cached Recursive Directory Walk", StringComparison.Ordinal) && n.Contains("command after the run", StringComparison.Ordinal)),
			"and said, with what to do if the command changes game files: " + string.Join(" | ", j.Notes));
	}

	static void T_RunSwitchesOutputsOffAndBuiltOnesBackOn()
	{
		using var f = new FakeMo2();
		var seenOff = false;
		StepRegistry.Replace(new FakeStep("landscapefixer", (ctx, s) => {
			seenOff = !ctx.Profile.IsOn("Output A") && !ctx.Profile.IsOn("Output B");
			WriteOutput(ctx, "landscapefixer", "Output A", "OutA.esp");
		}));
		StepRegistry.Replace(new FakeStep("synthesis", (ctx, s) => WriteOutput(ctx, "synthesis", "Output B", "OutB.esp")));
		f.WriteSetup(("landscapefixer", new JsonObject { ["output_mod"] = "Output A" }), ("synthesis", new JsonObject { ["output_mod"] = "Output B" }));
		var before = f.Text("loadorder.txt");
		var r = Runner.Run(new RunRequest(f.SetupFile, f.Data));
		Equal(RunState.Finished, r.State, "finished: " + r.Verdict);
		Check(seenOff, "every output was OFF while the first tool ran");
		var p = ProfileOf(f);
		Check(p.IsOn("Output A") && p.IsOn("Output B") && p.IsOn("Needs B"), "built outputs on, everything else as before");
		Equal(before, f.Text("loadorder.txt"), "the load order byte for byte");
		Check(File.Exists(Path.Combine(f.Mods, "Output A", "new.txt")), "the new output is in its mod");
		var zips = Directory.GetFiles(f.Backups, RunUndo.OutputsZip, SearchOption.AllDirectories);
		Check(zips.Length == 1, "the old outputs are packed in the backup");
		using var packed = System.IO.Compression.ZipFile.OpenRead(zips[0]);
		Check(packed.Entries.Any(e => e.Name == "OutA.esp"), "the old output is in it");
	}

	// a step that finished without building into its output mod (xLODGen's LOD kept in its folder, a shader cache that was
	// current) leaves that mod as the profile had it: never on record as built, so never switched on for it or taken by an undo
	static void T_AStepThatBuiltNothingIntoItsModLeavesIt()
	{
		using var f = new FakeMo2();
		var p0 = ProfileOf(f);
		p0.SetMods([], ["Output A"]);
		StepRegistry.Replace(new FakeStep("landscapefixer", (ctx, s) => ctx.NotBuiltInto.Add("Output A")));
		f.WriteSetup(("landscapefixer", new JsonObject { ["output_mod"] = "Output A" }));
		var r = Runner.Run(new RunRequest(f.SetupFile, f.Data));
		Equal(RunState.Finished, r.State, "finished: " + r.Verdict);
		var j = Journal.Load(r.Folder!);
		Check(!j.Built.Contains("Output A"), "not on record as built: " + string.Join(", ", j.Built));
		Check(!ProfileOf(f).IsOn("Output A"), "and left off, as the profile had it");
		// nor is a size of it kept: remembered as nothing, the next forecast would count gigabytes of LOD as no room at all
		Check(j.Step("landscapefixer")!.OutputBytes == null && OutputSizes.Load(Setup.Load(f.SetupFile)).Count == 0, "no size is remembered for it");
		// xLODGen told to leave its LOD in its folder never makes the mod it names: that is no output gone, and its room stays unknown
		var terrain = Path.Combine(f.Root, "terrain");
		StepRegistry.Replace(new FakeStep("xlodgen", (ctx, _) => ctx.NotBuiltInto.Add("Terrain LOD")));
		var s = f.WriteSetup(("xlodgen", new JsonObject { ["output_mod"] = "Terrain LOD", ["output_dir"] = terrain, ["into_mod"] = false }));
		var x = Runner.Run(new RunRequest(f.SetupFile, f.Data));
		Equal(RunState.Finished, x.State, "finished: " + x.Verdict);
		var mo2 = Mo2Instance.Load(f.Exe, f.Instance);
		LastRuns.Section Terrain() => LastRuns.Build(s, mo2, Journal.All(Runner.RunsDir(f.Data)), f.Data).Single(l => l.Key == "xlodgen");
		Check(!Directory.Exists(mo2.ModDir("Terrain LOD")) && Terrain() is { LastDone: not null, OutputGone: false }, "its mod was never made, and nothing is gone: " + LastRuns.Line(Terrain()));
		Check(DiskForecast.Build(s, mo2, s.EnabledSteps).NotKnown.Contains("Terrain LOD"), "how much room it takes is still not known");
		OutputSizes.Remember(s, mo2.ModDir("Terrain LOD"), 0);
		Check(DiskForecast.Build(s, mo2, s.EnabledSteps).NotKnown.Contains("Terrain LOD"), "nor by a size of nothing, as one kept before");
		s = f.WriteSetup(("xlodgen", new JsonObject { ["output_mod"] = "Terrain LOD", ["output_dir"] = terrain }));
		Check(Terrain().OutputGone, "set to be moved into it, the mod is missed");
	}

	// a program without a window is waited for so long and no longer, and the next one that gets its number from the start
	static void T_AProgramsWaitIsItsAlone()
	{
		var since = new Dictionary<(int Pid, DateTime? Began), long>();
		var first = new DateTime(2026, 12, 26, 1, 0, 0, DateTimeKind.Utc);
		var limit = (long)Mo2Control.WindowlessWait.TotalMilliseconds;
		Check(Mo2Control.StillWaitedFor(since, 4412, first, 1000), "just seen: waited for");
		Check(Mo2Control.StillWaitedFor(since, 4412, first, 1000 + limit - 1), "to the end of its time");
		Check(!Mo2Control.StillWaitedFor(since, 4412, first, 1000 + limit), "then no longer");
		Check(Mo2Control.StillWaitedFor(since, 4412, first.AddHours(2), 1000 + limit), "another program with that number has its own time");
		Check(!Mo2Control.StillWaitedFor(since, 4412, first, 2000 + limit), "and the first one's stays over");
	}

	// A step may use the output its tool made before. Its tool does not run; the old output goes off with
	// the others before the first tool, comes back on at the step's own place - so the tool before it never reads it and the tool
	// after it does -, is on after the run, untouched, and the run says so in its record, its log and its summary
	static void T_AStepThatUsesItsOldOutputIsNotRunAndItsOutputComesBackAtItsPlace()
	{
		using var f = new FakeMo2();
		bool? offForTheToolBefore = null, onForTheToolAfter = null, pluginOnForTheToolAfter = null;
		var ranAnyway = false;
		StepRegistry.Replace(new FakeStep("landscapefixer", (ctx, s) => {
			offForTheToolBefore = !ctx.Profile.IsOn("Output B");
			WriteOutput(ctx, "landscapefixer", "Output A", "OutA.esp");
		}));
		StepRegistry.Replace(new FakeStep("pgpatcher", (ctx, s) => ranAnyway = true));
		StepRegistry.Replace(new FakeStep("texgen", (ctx, s) => {
			onForTheToolAfter = ctx.Profile.IsOn("Output B");
			pluginOnForTheToolAfter = ctx.Profile.ActivePlugins().Contains("OutB.esp", StringComparer.OrdinalIgnoreCase);
			WriteOutput(ctx, "texgen", "Output C", "OutC.esp");
		}));
		var setup = f.WriteSetup(("landscapefixer", new JsonObject { ["output_mod"] = "Output A" }), ("pgpatcher", new JsonObject { ["output_mod"] = "Output B" }),
			("texgen", new JsonObject { ["output_mod"] = "Output C" }));
		((JsonArray)setup.Root["steps"]!)[1]![OldOutput.Key] = true;
		setup.Save();
		Equal("landscapefixer,texgen", string.Join(",", setup.EnabledSteps.Select(x => x.Key)), "the step that uses its old output is not among the steps that run");
		Equal("pgpatcher", string.Join(",", setup.KeptSteps.Select(x => x.Key)), "it is the one whose old output is used");
		var was = File.ReadAllBytes(Path.Combine(f.Mods, "Output B", "OutB.esp"));
		var r = Runner.Run(new RunRequest(f.SetupFile, f.Data));
		Equal(RunState.Finished, r.State, "finished: " + r.Verdict);
		Check(!ranAnyway, "its tool was not run");
		Check(offForTheToolBefore == true, "the old output was OFF while the tool before its place ran");
		Check(onForTheToolAfter == true, "and back ON for the tool after its place");
		Check(pluginOnForTheToolAfter == true, "with its plugin ticked");
		var p = ProfileOf(f);
		Check(p.IsOn("Output A") && p.IsOn("Output B") && p.IsOn("Output C") && p.IsOn("Needs B"), "after the run: what was built is on, the old output is on, and what needs it is on as before");
		Check(was.AsSpan().SequenceEqual(File.ReadAllBytes(Path.Combine(f.Mods, "Output B", "OutB.esp"))) && !File.Exists(Path.Combine(f.Mods, "Output B", "new.txt")), "the old output is as it was, byte for byte");
		var j = Journal.Load(r.Folder!);
		Equal("pgpatcher:Output B", string.Join(",", j.UsedOld.Select(u => $"{u.Step}:{u.Mod}")), "the run's record names the step and the old output it used");
		Check(j.Steps.All(x => x.Key != "pgpatcher") && !j.Built.Contains("Output B") && j.Parked.All(x => x.Mod != "Output B"), "it is no step the run ran, nothing it built, and nothing it moved into its backup");
		Check(j.Notes.Any(n => n.Contains("PGPatcher was not run: its old output \"Output B\" is used", StringComparison.Ordinal)), "the run's notes say so: " + string.Join(" | ", j.Notes));
		Check(RunSummary.Of(j).Lines().Any(l => l.Contains("Not built again: PGPatcher (Output B)", StringComparison.Ordinal)), "and its summary: " + string.Join(" | ", RunSummary.Of(j).Lines()));
		var log = File.ReadAllText(Path.Combine(r.Folder!, "log.txt"));
		// (the check's note at the run's start says "PGPatcher: not run ..." too: the step's own place is its "===" line)
		const string place = "=== PGPatcher: not run - its old output \"Output B\" is used";
		Check(log.Contains(place, StringComparison.Ordinal) && log.Contains("In the game: ", StringComparison.Ordinal) &&
		      log.Contains("Built again in this run before its place: Landscape Fixer", StringComparison.Ordinal), "the log carries the whole warning at the step's place");
		// (each line must be there before its place is compared: a line that is missing reads -1, which is "before" everything)
		var toolBefore = log.IndexOf("=== Landscape Fixer done", StringComparison.Ordinal);
		var itsPlace = log.IndexOf(place, StringComparison.Ordinal);
		var toolAfter = log.IndexOf("=== TexGen ===", StringComparison.Ordinal);
		Check(toolBefore >= 0 && itsPlace > toolBefore && toolAfter > itsPlace, "between the tool before it and the tool after it");
		var saidAtTheStart = log.IndexOf("PGPatcher: not run - its old output", StringComparison.Ordinal);
		var firstTool = log.IndexOf("=== Landscape Fixer ===", StringComparison.Ordinal);
		Check(saidAtTheStart >= 0 && firstTool > saidAtTheStart, "and the run's notes at its start say it before any tool runs");
		Check(j.UsedOld.Single() is { Done: true, Listed: false }, "on record as carried out, for a mod the list named already");
		Check(!LastRuns.Of(Journal.All(Runner.RunsDir(f.Data)), f.SetupFile).ContainsKey("pgpatcher"), "a step that was not run has no last run: its output is not called current because of this run");
		// asked for by name it is refused in words; set for a step that is switched off it means nothing
		try {
			Runner.Plan(setup, "pgpatcher", null, null);
			Check(false, "a run of only that step is refused");
		} catch (ArgumentException e) {
			Check(e.Message.Contains("is set to use its old output in this setup", StringComparison.Ordinal) && RunnerErrors.Find(e.Message)?.Code == "TR-107", "refused naming why: " + e.Message);
		}
		((JsonArray)setup.Root["steps"]!)[1]!["on"] = false;
		Check(setup.KeptSteps.Count == 0 && setup.EnabledSteps.All(x => x.Key != "pgpatcher"), "a step that is switched off neither runs nor has its old output switched by the run");
	}

	// ... and the two things that cannot work are refused before anything is touched: no old output there to use, and one whose
	// plugin needs a master that is nowhere in the load order (the game would not start). One that can be used is a note. A step
	// with nothing of its own to keep ignores the setting; a setup where nothing would run says so
	static void T_AnOldOutputThatCannotBeUsedStopsTheStart()
	{
		using var f = new FakeMo2();
		StepRegistry.Replace(new FakeStep("landscapefixer", (ctx, s) => WriteOutput(ctx, "landscapefixer", "Output A", "OutA.esp")));
		StepRegistry.Replace(new FakeStep("synthesis", (ctx, s) => { }));
		Setup With(string a_output, params string[] a_old)
		{
			var setup = f.WriteSetup(("landscapefixer", new JsonObject { ["output_mod"] = "Output A" }), ("synthesis", new JsonObject { ["output_mod"] = a_output }), ("cleansave", []));
			var steps = (JsonArray)setup.Root["steps"]!;
			foreach (var o in steps.OfType<JsonObject>().Where(o => a_old.Contains(o["step"]!.ToString()))) {
				o[OldOutput.Key] = true;
			}
			steps[2]!["on"] = a_old.Contains("cleansave");
			setup.Save();
			return setup;
		}
		With("No Such Output", "synthesis");
		var gate = Runner.CheckStart(new RunRequest(f.SetupFile, f.Data));
		Check(!gate.Starts && gate.Why.Contains("there is none to use: \"No Such Output\" is missing or holds nothing", StringComparison.Ordinal), "no old output there: " + gate.Why);
		Equal("TR-320", RunnerErrors.Find(gate.Why)?.Code ?? "", "with what to do about it");
		// an output mod that holds only Mod Organizer's own file is as good as none
		f.Mod("Empty Output");
		With("Empty Output", "synthesis");
		Check(Runner.CheckStart(new RunRequest(f.SetupFile, f.Data)).Why.Contains("\"Empty Output\" is missing or holds nothing", StringComparison.Ordinal), "an empty one is none");
		// ... and so is one that holds only folders with nothing in them (a cache whose files were cleared away): it takes a file
		Directory.CreateDirectory(Path.Combine(f.Mods, "Empty Output", "grass", "Tamriel"));
		Check(Runner.CheckStart(new RunRequest(f.SetupFile, f.Data)).Why.Contains("\"Empty Output\" is missing or holds nothing", StringComparison.Ordinal), "folders with nothing in them are no output");
		File.WriteAllText(Path.Combine(f.Mods, "Empty Output", "grass", "Tamriel", "x0y0.cgid"), "cache");
		gate = Runner.CheckStart(new RunRequest(f.SetupFile, f.Data));
		Check(gate.Starts, "a file in a folder of it makes it an output: " + gate.Why);
		// a run of only the shader caches or the final save switches no output off and none back on: an old output that
		// is not there is not that run's business, and does not stop it (the run of a tool is stopped, as above)
		// (a setup with a shader step that is switched on, asked for alone - and, as the control, together with a tool)
		var realShaders = StepRegistry.For("shaders")!;
		StepRegistry.Replace(new FakeStep("shaders", (ctx, s) => { }));
		try {
			var shaderSetup = f.WriteSetup(("shaders", []), ("landscapefixer", new JsonObject { ["output_mod"] = "Output A" }), ("synthesis", new JsonObject { ["output_mod"] = "No Such Output" }));
			((JsonArray)shaderSetup.Root["steps"]!)[2]![OldOutput.Key] = true;
			shaderSetup.Save();
			var shaderMo2 = Mo2Instance.Load(f.Exe, f.Instance);
			Equal("shaders,landscapefixer", string.Join(",", shaderSetup.EnabledSteps.Select(x => x.Key)), "(the shader step is one of the steps that run)");
			var onlyShaders = Preflight.Run(shaderSetup, shaderMo2, ["shaders"]);
			Check(!onlyShaders.Any(i => i.Step == "synthesis"), "a run of the shader caches alone says nothing about a step it never touches: " + string.Join(" | ", onlyShaders.Select(i => $"{i.Step}: {i.Text}")));
			var withATool = Preflight.Run(shaderSetup, shaderMo2, ["shaders", "landscapefixer"]);
			Check(withATool.Any(i => i.Step == "synthesis" && i.Blocking && i.Text.Contains("there is none to use", StringComparison.Ordinal)), "the same setup with a tool in the run is stopped over it");
		} finally {
			StepRegistry.Replace(realShaders);
		}
		f.Mod("Old Patch", ("OldPatch.esp", false, ["BaseMod.esp", "Gone.esp"]));
		With("Old Patch", "synthesis");
		gate = Runner.CheckStart(new RunRequest(f.SetupFile, f.Data));
		Check(!gate.Starts && gate.Why.Contains("its old output cannot be used: OldPatch.esp needs Gone.esp, which is no longer in the load order", StringComparison.Ordinal), "a master that is gone: " + gate.Why);
		Equal("TR-321", RunnerErrors.Find(gate.Why)?.Code ?? "", "with what to do about it");
		// a plugin of it that a power cut emptied or cut short: the game would be given it, and nothing said so
		var cut = Path.Combine(f.Mods, "Old Patch", "OldPatch.esp");
		FakeMo2.Plugin(cut, false, "BaseMod.esp");
		var wholePlugin = File.ReadAllBytes(cut);
		foreach (var (bytes, words) in new[] { (Array.Empty<byte>(), "OldPatch.esp is a file with nothing in it"), (new byte[wholePlugin.Length], "OldPatch.esp holds zeros where a plugin begins"),
			(wholePlugin[..20], "OldPatch.esp ends inside its header"), (wholePlugin[..2], "OldPatch.esp ends inside its header"), ("<html>404"u8.ToArray(), "OldPatch.esp does not begin as a plugin does") }) {
			File.WriteAllBytes(cut, bytes);
			gate = Runner.CheckStart(new RunRequest(f.SetupFile, f.Data));
			Check(!gate.Starts && gate.Why.Contains($"its old output cannot be used: {words} - the game would be given a damaged plugin", StringComparison.Ordinal), words + ": " + gate.Why);
			Equal("TR-321", RunnerErrors.Find(gate.Why)?.Code ?? "", "with what to do about it");
		}
		File.WriteAllBytes(cut, wholePlugin);
		using (new FileStream(cut, FileMode.Open, FileAccess.Read, FileShare.None)) {
			Equal(null, Plugins.Damage(cut), "one that another program holds is not called damaged");
		}
		gate = Runner.CheckStart(new RunRequest(f.SetupFile, f.Data));
		Check(gate.Starts, "whole again, it starts: " + gate.Why);
		// (the mod list does not name "Old Patch" yet: the run adds its line and switches it on)
		With("Output B", "synthesis");
		gate = Runner.CheckStart(new RunRequest(f.SetupFile, f.Data));
		Check(gate.Starts, "an old output that is there, with every master in the load order, starts: " + gate.Why);
		Check(gate.Check.Any(i => !i.Blocking && i.Step == "synthesis" && i.Text.Contains("not run - its old output \"Output B\" is used", StringComparison.Ordinal)), "and is a note of the run");
		// a master the run itself builds is there (Output B's plugin needs Output A's, which is built again in this run)
		Check(OldOutput.LookAt(Setup.Load(f.SetupFile), Mo2Instance.Load(f.Exe, f.Instance), ProfileOf(f).States(), Setup.Load(f.SetupFile).EnabledSteps).Single().Usable, "a master in an output the run builds is not called gone");
		// a tool that builds nothing into its mod (xLODGen with its output kept in its folder) brings none of that mod's plugins
		// back: a master there is gone after the run - unless the profile had that mod ticked, which leaves it as it was
		var lod = f.WriteSetup(("xlodgen", new JsonObject { ["output_mod"] = "Output A", [ToolRunner.Steps.XLodGenStep.IntoModSetting] = false }), ("synthesis", new JsonObject { ["output_mod"] = "Output B" }));
		((JsonArray)lod.Root["steps"]!)[1]![OldOutput.Key] = true;
		lod.Save();
		Check(OldOutput.LookAt(lod, Mo2Instance.Load(f.Exe, f.Instance), ProfileOf(f).States(), lod.EnabledSteps).Single().Usable, "kept out of its mod, a mod the profile has ticked is on again after the run");
		var modList = Path.Combine(f.ProfileDir, "modlist.txt");
		var listBefore = File.ReadAllText(modList);
		File.WriteAllText(modList, listBefore.Replace("+Output A", "-Output A", StringComparison.Ordinal));
		Check(!OldOutput.LookAt(lod, Mo2Instance.Load(f.Exe, f.Instance), ProfileOf(f).States(), lod.EnabledSteps).Single().Usable, "a master in an unticked output kept out of its mod is gone");
		var lodIn = f.WriteSetup(("xlodgen", new JsonObject { ["output_mod"] = "Output A" }), ("synthesis", new JsonObject { ["output_mod"] = "Output B" }));
		((JsonArray)lodIn.Root["steps"]!)[1]![OldOutput.Key] = true;
		lodIn.Save();
		Check(OldOutput.LookAt(lodIn, Mo2Instance.Load(f.Exe, f.Instance), ProfileOf(f).States(), lodIn.EnabledSteps).Single().Usable, "built into its mod, it is there");
		File.WriteAllText(modList, listBefore);
		var odd = With("Output B", "cleansave");
		Check(odd.KeptSteps.Count == 0 && odd.EnabledSteps.Any(x => x.Key == "cleansave"), "a step with no output of its own runs as ever, whatever the setting says");
		Check(OldOutput.WhyNot("cleansave", new StepSettings([])) is { } why && why.Contains("makes no output mod", StringComparison.Ordinal), "and the window says why it has nothing to use");
		Check(OldOutput.WhyNot("shaders", new StepSettings([]))!.Contains("Rebuild shader caches", StringComparison.Ordinal), "the shader caches point at their own setting");
		var none = Setup.FromJson(new JsonObject { ["mo2"] = new JsonObject { ["exe"] = f.Exe, ["profile"] = "Test" }, ["backups"] = f.Backups,
			["steps"] = new JsonArray(new JsonObject { ["step"] = "synthesis", [OldOutput.Key] = true, ["settings"] = new JsonObject { ["output_mod"] = "Output B" } }) });
		Check(none.Problems().Any(x => x.Contains("uses its old output - nothing would run", StringComparison.Ordinal) && RunnerErrors.Find(x)?.Code == "TR-112"), "a setup where every step uses its old output has nothing to run: " + string.Join(" | ", none.Problems()));
	}

	// A master of an old output's plugin is judged by what the run switches, not by what is ticked now:
	// one in a mod the run replaces is gone for good; one that is off while a tool works after the old output's
	// place stops that tool; one that is only off for the run, with no tool after the place, harms nothing
	static void T_AnOldOutputsMastersAreJudgedByWhatTheRunSwitches()
	{
		using var f = new FakeMo2();
		// (its own stand-ins for the tools that run here, so the test stands alone: the real steps' checks ask for their programs)
		foreach (var tool in new[] { "landscapefixer", "pgpatcher", "texgen" }) {
			StepRegistry.Replace(new FakeStep(tool, (ctx, s) => { }));
		}
		Setup With(params (string Step, string Output, bool Old, string[] Replaces)[] a_steps)
		{
			var setup = f.WriteSetup([.. a_steps.Select(s => (s.Step, new JsonObject { ["output_mod"] = s.Output, ["replaces"] = new JsonArray([.. s.Replaces.Select(r => (JsonNode?)r)]) }))]);
			var steps = (JsonArray)setup.Root["steps"]!;
			for (var i = 0; i < a_steps.Length; ++i) {
				if (a_steps[i].Old) {
					steps[i]![OldOutput.Key] = true;
				}
			}
			setup.Save();
			return setup;
		}
		// its master is in a mod that a tool of this run replaces: that mod stays off after the run, so the game would not start
		f.Mod("Patch On Old", ("PatchOnOld.esp", false, ["Old.esp"]));
		With(("landscapefixer", "Output A", false, ["Replaced"]), ("synthesis", "Patch On Old", true, []));
		var gate = Runner.CheckStart(new RunRequest(f.SetupFile, f.Data));
		Check(!gate.Starts && gate.Why.Contains("its old output cannot be used: PatchOnOld.esp needs Old.esp, which is in \"Replaced\" - a mod this run replaces and leaves switched off", StringComparison.Ordinal),
			"a master in a mod the run replaces: " + gate.Why);
		Equal("TR-321", RunnerErrors.Find(gate.Why)?.Code ?? "", "with what to do about it");
		With(("landscapefixer", "Output A", false, []), ("synthesis", "Patch On Old", true, []));
		gate = Runner.CheckStart(new RunRequest(f.SetupFile, f.Data));
		Check(gate.Starts, "the same master in a mod the run leaves alone is there: " + gate.Why);
		// its master is built only later in this run: the tool that builds it would read the old output's plugin without it
		With(("pgpatcher", "Output B", true, []), ("landscapefixer", "Output A", false, []));
		gate = Runner.CheckStart(new RunRequest(f.SetupFile, f.Data));
		Check(!gate.Starts && gate.Why.Contains("its old output cannot be used in this run: OutB.esp needs OutA.esp: it is built again only later in this run, by Landscape Fixer", StringComparison.Ordinal),
			"a master that is built only after the old output's place: " + gate.Why);
		Equal("TR-321", RunnerErrors.Find(gate.Why)?.Code ?? "", "with what to do about it");
		// its master is in a mod that goes off for the run (a plugin of that mod needs an output the run builds again), and a
		// tool works after the old output's place
		f.Mod("Patch On Needs", ("PatchOnNeeds.esp", false, ["NeedsB.esp"]));
		var both = With(("pgpatcher", "Output B", false, []), ("synthesis", "Patch On Needs", true, []), ("texgen", "Output C", false, []));
		gate = Runner.CheckStart(new RunRequest(f.SetupFile, f.Data));
		Check(!gate.Starts && gate.Why.Contains("PatchOnNeeds.esp needs NeedsB.esp: it is in \"Needs B\", which is switched off while the run's tools work", StringComparison.Ordinal),
			"a master in a mod that is off while a tool works after it: " + gate.Why);
		var look = OldOutput.LookAt(both, Mo2Instance.Load(f.Exe, f.Instance), ProfileOf(f).States(), both.EnabledSteps).Single();
		Check(look is { Usable: false, MissingMaster: null, OffInRun: not null } && OldOutput.Warning(look, "Test").Any(l => l.StartsWith("It cannot be used in this run: PatchOnNeeds.esp needs NeedsB.esp", StringComparison.Ordinal)),
			"the window's box and START's preview say it as well");
		// ... with no tool after its place it is switched on only as the run ends, when everything is back on: nothing reads it half
		With(("pgpatcher", "Output B", false, []), ("synthesis", "Patch On Needs", true, []));
		gate = Runner.CheckStart(new RunRequest(f.SetupFile, f.Data));
		Check(gate.Starts, "the same old output with no tool after its place starts: " + gate.Why);
		// a master that lies in Mod Organizer's overwrite folder is in the game's Data for every tool and for the game
		FakeMo2.Plugin(Path.Combine(f.Overwrite, "InOverwrite.esp"), false);
		f.Mod("Patch On Overwrite", ("PatchOnOverwrite.esp", false, ["InOverwrite.esp"]));
		With(("landscapefixer", "Output A", false, []), ("synthesis", "Patch On Overwrite", true, []), ("texgen", "Output C", false, []));
		gate = Runner.CheckStart(new RunRequest(f.SetupFile, f.Data));
		Check(gate.Starts, "a master in the overwrite folder is there: " + gate.Why);
		File.Delete(Path.Combine(f.Overwrite, "InOverwrite.esp"));
		gate = Runner.CheckStart(new RunRequest(f.SetupFile, f.Data));
		Check(!gate.Starts && gate.Why.Contains("PatchOnOverwrite.esp needs InOverwrite.esp, which is no longer in the load order", StringComparison.Ordinal), "and one that is nowhere still stops the start: " + gate.Why);
		// the profile a run's end leaves is what counts for the game: a master whose mod was switched off after the check
		// (a command of the setup before the run) is not there, whatever was ticked when the check looked
		f.Mod("Old Patch", ("OldPatch.esp", false, ["BaseMod.esp"]));
		var last = With(("landscapefixer", "Output A", false, []), ("synthesis", "Old Patch", true, []));
		var lastMo2 = Mo2Instance.Load(f.Exe, f.Instance);
		Equal<string?>(null, OldOutput.MasterGoneAfterRun(last, lastMo2, ProfileOf(f).States(), last.EnabledSteps, "Old Patch"), "with its master's mod on as the run began, the old output is good for the run's end");
		var switchedOff = ProfileOf(f).States();
		switchedOff["Base Mod"] = '-';
		Check(OldOutput.MasterGoneAfterRun(last, lastMo2, switchedOff, last.EnabledSteps, "Old Patch") is { } goneAfter && goneAfter.StartsWith("OldPatch.esp needs BaseMod.esp", StringComparison.Ordinal),
			"with that mod switched off by then, its master is not there once the run has ended");

		// Two old outputs that come on before the same tool, the one listed first needing the other's plugin: no tool works
		// between them, so the run takes them as one - the one that is needed is switched on first - and the tool finds both
		using var g = new FakeMo2();
		g.Mod("Base Out", ("BaseOut.esp", false, []));
		g.Mod("Patch On Base", ("PatchOnBase.esp", false, ["BaseOut.esp"]));
		bool? bothOnForTheTool = null, masterFirstForTheTool = null;
		StepRegistry.Replace(new FakeStep("texgen", (ctx, s) => {
			bothOnForTheTool = ctx.Profile.IsOn("Base Out") && ctx.Profile.IsOn("Patch On Base");
			var inOrder = File.ReadAllLines(ctx.Profile.LoadOrderTxt).ToList();
			masterFirstForTheTool = inOrder.IndexOf("BaseOut.esp") >= 0 && inOrder.IndexOf("BaseOut.esp") < inOrder.IndexOf("PatchOnBase.esp");
			WriteOutput(ctx, "texgen", "Output C", "OutC.esp");
		}));
		var pair = g.WriteSetup(("synthesis", new JsonObject { ["output_mod"] = "Patch On Base" }), ("pandora", new JsonObject { ["output_mod"] = "Base Out" }),
			("texgen", new JsonObject { ["output_mod"] = "Output C" }));
		((JsonArray)pair.Root["steps"]!)[0]![OldOutput.Key] = true;
		((JsonArray)pair.Root["steps"]!)[1]![OldOutput.Key] = true;
		pair.Save();
		Equal("0,0", string.Join(",", OldOutput.Places(pair, pair.EnabledSteps).Select(x => x.At)), "(both come on before the same tool)");
		Equal("pandora,synthesis", string.Join(",", OldOutput.InMasterOrder(Mo2Instance.Load(g.Exe, g.Instance), pair.KeptSteps).Select(x => x.Key)), "the one whose plugin the other needs comes on first");
		gate = Runner.CheckStart(new RunRequest(g.SetupFile, g.Data));
		Check(gate.Starts, "two old outputs due before the same tool are judged together: " + gate.Why);
		var ran = Runner.Run(new RunRequest(g.SetupFile, g.Data));
		Equal(RunState.Finished, ran.State, ran.Verdict);
		Check(bothOnForTheTool == true, "the tool after them found both switched on");
		Check(masterFirstForTheTool == true, "with the master before the plugin that needs it in the load order");
		// ... and after the run: both were in no order file before it, so the put-back gives their plugins their ticks and
		// places again (the order files of before the run hold neither)
		var order = g.Text("loadorder.txt").Replace("\r\n", "\n").Split('\n').ToList();
		Check(order.IndexOf("BaseOut.esp") >= 0 && order.IndexOf("BaseOut.esp") < order.IndexOf("PatchOnBase.esp"), "after the run the master still stands before the plugin that needs it: " + string.Join(" | ", order));
		var ticked = ProfileOf(g).ActivePlugins();
		Check(ticked.Contains("BaseOut.esp", StringComparer.OrdinalIgnoreCase) && ticked.Contains("PatchOnBase.esp", StringComparer.OrdinalIgnoreCase) && ticked.Contains("OutC.esp", StringComparer.OrdinalIgnoreCase),
			"and their plugins, and the new output's, are ticked: " + string.Join(" | ", ticked));
		// two steps that share one output mod are two uses: the run's record and its summary name both
		var shared = g.WriteSetup(("synthesis", new JsonObject { ["output_mod"] = "Base Out" }), ("pandora", new JsonObject { ["output_mod"] = "Base Out" }),
			("texgen", new JsonObject { ["output_mod"] = "Output C" }));
		((JsonArray)shared.Root["steps"]!)[0]![OldOutput.Key] = true;
		((JsonArray)shared.Root["steps"]!)[1]![OldOutput.Key] = true;
		shared.Save();
		ran = Runner.Run(new RunRequest(g.SetupFile, g.Data));
		Equal(RunState.Finished, ran.State, ran.Verdict);
		var sharedRun = Journal.Load(ran.Folder!);
		Equal("pandora:Base Out,synthesis:Base Out", string.Join(",", sharedRun.UsedOld.Where(u => u.Done).Select(u => $"{u.Step}:{u.Mod}").Order()), "each step that used the shared output is on record");
		Check(RunSummary.Of(sharedRun).Lines().Any(l => l.Contains("Synthesis (Base Out)", StringComparison.Ordinal) && l.Contains("(Base Out)", StringComparison.Ordinal) && l.Split("(Base Out)").Length == 3),
			"and the summary names both: " + string.Join(" | ", RunSummary.Of(sharedRun).Lines()));

		// ... and when the one that is needed was in the mod list, switched off, and the other had no line at all: the put-back
		// brings one back still off and the other switched on - their plugins get their places in master order all the same,
		// in one pass (in two, the master was listed after the plugin that needs it)
		using var g2 = new FakeMo2();
		g2.Mod("Base Out", ("BaseOut.esp", false, []));
		g2.Mod("Patch On Base", ("PatchOnBase.esp", false, ["BaseOut.esp"]));
		ProfileOf(g2).EnsureMod("Base Out");
		var mixed = g2.WriteSetup(("synthesis", new JsonObject { ["output_mod"] = "Patch On Base" }), ("pandora", new JsonObject { ["output_mod"] = "Base Out" }),
			("texgen", new JsonObject { ["output_mod"] = "Output C" }));
		((JsonArray)mixed.Root["steps"]!)[0]![OldOutput.Key] = true;
		((JsonArray)mixed.Root["steps"]!)[1]![OldOutput.Key] = true;
		mixed.Save();
		ran = Runner.Run(new RunRequest(g2.SetupFile, g2.Data));
		Equal(RunState.Finished, ran.State, ran.Verdict);
		order = g2.Text("loadorder.txt").Replace("\r\n", "\n").Split('\n').ToList();
		Check(order.IndexOf("BaseOut.esp") >= 0 && order.IndexOf("BaseOut.esp") < order.IndexOf("PatchOnBase.esp"),
			"one listed and off, the other not listed: after the run the master stands before the plugin that needs it: " + string.Join(" | ", order));
		Check(ProfileOf(g2).IsOn("Base Out") && ProfileOf(g2).IsOn("Patch On Base"), "and both are switched on");

		// The old outputs due at one place are taken as one: when one of them cannot be used after all, none of that place is
		// put on the run's record or switched on. (Taken one by one, the first was carried out before the second was found
		// gone - and stayed switched on after the run.)
		using var g3 = new FakeMo2();
		g3.Mod("Base Out", ("BaseOut.esp", false, []));
		g3.Mod("Patch On Base", ("PatchOnBase.esp", false, ["BaseOut.esp"]));
		StepRegistry.Replace(new FakeStep("landscapefixer", (ctx, s) => {
			WriteOutput(ctx, "landscapefixer", "Output A", "OutA.esp");
			File.Delete(Path.Combine(ctx.Mo2.ModDir("Patch On Base"), "PatchOnBase.esp"));
		}));
		var texGenRan = false;
		StepRegistry.Replace(new FakeStep("texgen", (ctx, s) => texGenRan = true));
		var half = g3.WriteSetup(("landscapefixer", new JsonObject { ["output_mod"] = "Output A" }), ("pandora", new JsonObject { ["output_mod"] = "Base Out" }),
			("synthesis", new JsonObject { ["output_mod"] = "Patch On Base" }), ("texgen", new JsonObject { ["output_mod"] = "Output C" }));
		((JsonArray)half.Root["steps"]!)[1]![OldOutput.Key] = true;
		((JsonArray)half.Root["steps"]!)[2]![OldOutput.Key] = true;
		half.Save();
		ran = Runner.Run(new RunRequest(g3.SetupFile, g3.Data));
		Equal(RunState.Failed, ran.State, ran.Verdict);
		// (stopped by that very look, and nothing else: the verdict names the old output that is gone, and the tool after the
		// place never ran)
		Check(ran.Verdict.Contains("there is none to use any more - \"Patch On Base\" is missing or holds nothing now", StringComparison.Ordinal), "the run stopped on the old output that is gone: " + ran.Verdict);
		Check(!texGenRan, "and the tool after that place did not run");
		Equal(0, Journal.Load(ran.Folder!).UsedOld.Count, "when one old output of a place cannot be used, none of that place is put on the run's record");
		Check(!ProfileOf(g3).States().ContainsKey("Base Out") && !ProfileOf(g3).States().ContainsKey("Patch On Base"), "and none of them is in the mod list or switched on after the run");

		// ... and when one of them cannot be switched on at its place after all (its line taken out of the mod list while the
		// run gave the other its line), none is carried out: the run stops there, and the put-back leaves both as the profile
		// had them
		using var g4 = new FakeMo2();
		g4.Mod("Base Out", ("BaseOut.esp", false, []));
		g4.Mod("Patch On Base", ("PatchOnBase.esp", false, ["BaseOut.esp"]));
		ProfileOf(g4).EnsureMod("Base Out");
		var g4Before = g4.Text("modlist.txt");
		var g4List = Path.Combine(g4.ProfileDir, "modlist.txt");
		StepRegistry.Replace(new FakeStep("landscapefixer", (ctx, s) => WriteOutput(ctx, "landscapefixer", "Output A", "OutA.esp")));
		texGenRan = false;
		var lineGone = g4.WriteSetup(("landscapefixer", new JsonObject { ["output_mod"] = "Output A" }), ("pandora", new JsonObject { ["output_mod"] = "Base Out" }),
			("synthesis", new JsonObject { ["output_mod"] = "Patch On Base" }), ("texgen", new JsonObject { ["output_mod"] = "Output C" }));
		((JsonArray)lineGone.Root["steps"]!)[1]![OldOutput.Key] = true;
		((JsonArray)lineGone.Root["steps"]!)[2]![OldOutput.Key] = true;
		lineGone.Save();
		Profile.AfterListMod = m => {
			if (m == "Patch On Base") {
				File.WriteAllText(g4List, File.ReadAllText(g4List).Replace("-Base Out\r\n", "", StringComparison.Ordinal));
			}
		};
		try {
			ran = Runner.Run(new RunRequest(g4.SetupFile, g4.Data));
		} finally {
			Profile.AfterListMod = null;
		}
		Equal(RunState.Failed, ran.State, ran.Verdict);
		Check(ran.Verdict.Contains("the old output \"Base Out\" could not be switched on: its line is no longer in the mod list", StringComparison.Ordinal), "the run stops on the old output it could not switch on: " + ran.Verdict);
		Equal("TR-322", RunnerErrors.Find(ran.Verdict)?.Code ?? "", "with what to do about it");
		Check(!texGenRan, "the tool after that place did not run");
		Check(Journal.Load(ran.Folder!).UsedOld.All(u => !u.Done), "none of the group is on record as carried out");
		Check(!ProfileOf(g4).IsOn("Patch On Base") && !ProfileOf(g4).ActivePlugins().Contains("PatchOnBase.esp", StringComparer.OrdinalIgnoreCase),
			"and the one that was switched on is not on after the run, its plugin not ticked");
		Check(ProfileOf(g4).States().TryGetValue("Base Out", out var baseFlag) && baseFlag == '-', "the other has its line back, off, as the profile had it: " + g4.Text("modlist.txt"));
		Equal(g4Before, g4.Text("modlist.txt"), "the mod list is as it was before the run");

		// What the player switches in Mod Organizer during the run counts for the profile the run's end leaves. A master's
		// mod they untick while an earlier tool works is off at the end: the old output that needs it is refused at its
		// place - also with no tool after it
		using var p1 = new FakeMo2();
		p1.Mod("Old Patch", ("OldPatch.esp", false, ["BaseMod.esp"]));
		var p1List = Path.Combine(p1.ProfileDir, "modlist.txt");
		StepRegistry.Replace(new FakeStep("landscapefixer", (ctx, s) => {
			WriteOutput(ctx, "landscapefixer", "Output A", "OutA.esp");
			File.WriteAllText(p1List, File.ReadAllText(p1List).Replace("+Base Mod", "-Base Mod", StringComparison.Ordinal));
		}));
		var unticked = p1.WriteSetup(("landscapefixer", new JsonObject { ["output_mod"] = "Output A" }), ("synthesis", new JsonObject { ["output_mod"] = "Old Patch" }));
		((JsonArray)unticked.Root["steps"]!)[1]![OldOutput.Key] = true;
		unticked.Save();
		ran = Runner.Run(new RunRequest(p1.SetupFile, p1.Data));
		Equal(RunState.Failed, ran.State, ran.Verdict);
		Check(ran.Verdict.Contains("its old output cannot be used: OldPatch.esp needs BaseMod.esp", StringComparison.Ordinal), "an old output whose master the player switched off during the run is refused at its place: " + ran.Verdict);
		Check(!ProfileOf(p1).IsOn("Old Patch") && !ProfileOf(p1).IsOn("Base Mod"), "it is not switched on, and what the player unticked stays unticked");
		// ... and one they untick after the old output is on (a later tool is at work): the put-back keeps what the player did,
		// leaves that old output switched off, and the run's notes say why - never on with its master off
		using var p2 = new FakeMo2();
		p2.Mod("Old Patch", ("OldPatch.esp", false, ["BaseMod.esp"]));
		var p2List = Path.Combine(p2.ProfileDir, "modlist.txt");
		StepRegistry.Replace(new FakeStep("landscapefixer", (ctx, s) => {
			WriteOutput(ctx, "landscapefixer", "Output A", "OutA.esp");
			File.WriteAllText(p2List, File.ReadAllText(p2List).Replace("+Base Mod", "-Base Mod", StringComparison.Ordinal));
		}));
		var untickedLater = p2.WriteSetup(("synthesis", new JsonObject { ["output_mod"] = "Old Patch" }), ("landscapefixer", new JsonObject { ["output_mod"] = "Output A" }));
		((JsonArray)untickedLater.Root["steps"]!)[0]![OldOutput.Key] = true;
		untickedLater.Save();
		ran = Runner.Run(new RunRequest(p2.SetupFile, p2.Data));
		Equal(RunState.Finished, ran.State, ran.Verdict);
		Check(!ProfileOf(p2).IsOn("Old Patch") && !ProfileOf(p2).IsOn("Base Mod"), "the old output is left switched off, and what the player unticked stays unticked");
		Check(!ProfileOf(p2).ActivePlugins().Contains("OldPatch.esp", StringComparer.OrdinalIgnoreCase), "its plugin is not ticked");
		Check(Journal.Load(ran.Folder!).Notes.Any(n => n.Contains("\"Old Patch\" is left switched off", StringComparison.Ordinal) && n.Contains("BaseMod.esp", StringComparison.Ordinal)),
			"and the run's notes say why: " + string.Join(" | ", Journal.Load(ran.Folder!).Notes));

		// A master's mod switched on with that plugin unticked in the plugin list loads no master: at its place, with a tool
		// after it, the old output that needs it is refused - a master counts only while its plugin is ticked
		using var p3 = new FakeMo2();
		p3.Mod("Old Patch", ("OldPatch.esp", false, ["BaseMod.esp"]));
		var p3Plugins = Path.Combine(p3.ProfileDir, "plugins.txt");
		File.WriteAllText(p3Plugins, File.ReadAllText(p3Plugins).Replace("*BaseMod.esp", "BaseMod.esp", StringComparison.Ordinal));
		StepRegistry.Replace(new FakeStep("landscapefixer", (ctx, s) => WriteOutput(ctx, "landscapefixer", "Output A", "OutA.esp")));
		var masterUnticked = p3.WriteSetup(("synthesis", new JsonObject { ["output_mod"] = "Old Patch" }), ("landscapefixer", new JsonObject { ["output_mod"] = "Output A" }));
		((JsonArray)masterUnticked.Root["steps"]!)[0]![OldOutput.Key] = true;
		masterUnticked.Save();
		ran = Runner.Run(new RunRequest(p3.SetupFile, p3.Data));
		Equal(RunState.Failed, ran.State, ran.Verdict);
		Check(ran.Verdict.Contains("OldPatch.esp needs BaseMod.esp, which is not switched on at this point of the run", StringComparison.Ordinal), "a master whose plugin is not ticked is not there for the tool after it: " + ran.Verdict);
		Check(!ProfileOf(p3).IsOn("Old Patch") && !ProfileOf(p3).ActivePlugins().Contains("OldPatch.esp", StringComparer.OrdinalIgnoreCase), "the old output is not switched on");

		// An old output whose mod the player switches on in Mod Organizer while an earlier tool works, its plugin left unticked:
		// at its place its plugin is ticked all the same - the tool after it finds the plugin it was promised
		// (only a mod that was off had its plugins ticked)
		using var p4 = new FakeMo2();
		p4.Mod("Kept", ("Kept.esp", false, []));
		ProfileOf(p4).EnsureMod("Kept");
		var p4List = Path.Combine(p4.ProfileDir, "modlist.txt");
		StepRegistry.Replace(new FakeStep("landscapefixer", (ctx, s) => {
			WriteOutput(ctx, "landscapefixer", "Output A", "OutA.esp");
			File.WriteAllText(p4List, File.ReadAllText(p4List).Replace("-Kept", "+Kept", StringComparison.Ordinal));
		}));
		bool? keptTickedForTheTool = null;
		StepRegistry.Replace(new FakeStep("texgen", (ctx, s) => {
			keptTickedForTheTool = ctx.Profile.ActivePlugins().Contains("Kept.esp", StringComparer.OrdinalIgnoreCase);
			WriteOutput(ctx, "texgen", "Output C", "OutC.esp");
		}));
		var onByThem = p4.WriteSetup(("landscapefixer", new JsonObject { ["output_mod"] = "Output A" }), ("synthesis", new JsonObject { ["output_mod"] = "Kept" }),
			("texgen", new JsonObject { ["output_mod"] = "Output C" }));
		((JsonArray)onByThem.Root["steps"]!)[1]![OldOutput.Key] = true;
		onByThem.Save();
		ran = Runner.Run(new RunRequest(p4.SetupFile, p4.Data));
		Equal(RunState.Finished, ran.State, ran.Verdict);
		Check(keptTickedForTheTool == true, "the tool after its place found its plugin ticked");
		Check(ProfileOf(p4).IsOn("Kept") && ProfileOf(p4).ActivePlugins().Contains("Kept.esp", StringComparer.OrdinalIgnoreCase), "and after the run it is on, its plugin ticked");
		StepRegistry.Replace(new FakeStep("landscapefixer", (ctx, s) => { }));

		// Plugins whose masters lie in each other's mods: "Mod A" holds ABase.esp and APatch.esp, "Mod B" holds B.esp; APatch.esp
		// needs B.esp, and B.esp needs ABase.esp. Mod by mod, either order lists a plugin before its master - plugin by plugin,
		// never
		using var po = new FakeMo2();
		po.Mod("Mod A", ("ABase.esp", false, []), ("APatch.esp", false, ["B.esp"]));
		po.Mod("Mod B", ("B.esp", false, ["ABase.esp"]));
		foreach (var given in new[] { new[] { "Mod A", "Mod B" }, new[] { "Mod B", "Mod A" } }) {
			File.WriteAllText(Path.Combine(po.ProfileDir, "plugins.txt"), "*BaseMod.esp\r\n");
			File.WriteAllText(Path.Combine(po.ProfileDir, "loadorder.txt"), "Skyrim.esm\r\nBaseMod.esp\r\n");
			ProfileOf(po).ActivatePlugins(given);
			var lo = po.Text("loadorder.txt").Replace("\r\n", "\n").Split('\n').ToList();
			Check(lo.IndexOf("ABase.esp") > 0 && lo.IndexOf("ABase.esp") < lo.IndexOf("B.esp") && lo.IndexOf("B.esp") < lo.IndexOf("APatch.esp"),
				$"given as {string.Join(", ", given)}: each master stands before what needs it: " + string.Join(" | ", lo));
			Check(po.Text("plugins.txt").Replace("\r\n", "\n").Split('\n').Where(l => l.StartsWith('*')).Select(l => l[1..]).SequenceEqual(["BaseMod.esp", "ABase.esp", "B.esp", "APatch.esp"]),
				"and ticked in that order: " + po.Text("plugins.txt"));
		}

		// The put-back never switches on a mod a later step of the run replaced for good - also not one the run had switched on
		// as an old output before that step - and an old output whose master is in such a mod is left off, and said
		// (the masters were judged by the profile as it stood before those mods went off)
		using var pr = new FakeMo2();
		pr.WriteSetup(("landscapefixer", new JsonObject { ["output_mod"] = "Output A" }));
		pr.Mod("Old Patch", ("OldPatch.esp", false, ["BaseMod.esp"]));
		var prc = StepContext(pr, "landscapefixer");
		try {
			prc.Profile.EnsureMod("Old Patch");
			prc.Profile.SetMods([], ["Output B", "Needs B"]);
			var prSnap = prc.Profile.Snapshot();
			prc.Journal.UsedOld.Add(new OldUse { Step = "pgpatcher", Name = "PGPatcher", Mod = "Output B", Done = true });
			prc.Journal.UsedOld.Add(new OldUse { Step = "synthesis", Name = "Synthesis", Mod = "Old Patch", Done = true });
			prc.Journal.Retire.AddRange(["Output B", "Base Mod"]);
			Runner.PutBack(prc, prSnap);
			Check(!ProfileOf(pr).IsOn("Output B"), "a used old output that a later step replaced stays off");
			Check(!ProfileOf(pr).IsOn("Base Mod"), "(the replaced mod that holds the master is off)");
			Check(!ProfileOf(pr).IsOn("Old Patch") && !ProfileOf(pr).ActivePlugins().Contains("OldPatch.esp", StringComparer.OrdinalIgnoreCase),
				"an old output whose master is in a mod that went off for good is left off");
			Check(prc.Journal.Notes.Any(n => n.Contains("\"Old Patch\" is left switched off", StringComparison.Ordinal) && n.Contains("BaseMod.esp", StringComparison.Ordinal)),
				"and the run's notes say why: " + string.Join(" | ", prc.Journal.Notes));
		} finally {
			prc.Log.Dispose();
		}

		// An old output that was switched on before the run gets its ticks back as they were, and the put-back ticks none of its
		// plugins: a master in that same mod counts only while its plugin is ticked. Unticked, the patch would be on with its
		// master off - the old output is left off and said. Ticked, it stays on
		// (and with both unticked - an optional patch and its optional master left off by the player - the mod's other plugin
		// that is ticked keeps it on: a plugin that stays unticked needs nothing)
		foreach (var (masterTicked, patchTicked) in new[] { (false, true), (true, true), (false, false) }) {
			using var ps = new FakeMo2();
			ps.WriteSetup(("landscapefixer", new JsonObject { ["output_mod"] = "Output A" }));
			ps.Mod("Same Mod", ("SameBase.esp", false, []), ("SamePatch.esp", false, ["SameBase.esp"]), ("SameOther.esp", false, []));
			var psList = Path.Combine(ps.ProfileDir, "modlist.txt");
			File.WriteAllText(psList, File.ReadAllText(psList).Replace("+Base Mod", "+Same Mod\r\n+Base Mod", StringComparison.Ordinal));
			File.AppendAllText(Path.Combine(ps.ProfileDir, "plugins.txt"), (masterTicked ? "*" : "") + "SameBase.esp\r\n" + (patchTicked ? "*" : "") + "SamePatch.esp\r\n*SameOther.esp\r\n");
			File.AppendAllText(Path.Combine(ps.ProfileDir, "loadorder.txt"), "SameBase.esp\r\nSamePatch.esp\r\nSameOther.esp\r\n");
			var psc = StepContext(ps, "landscapefixer");
			try {
				var psSnap = psc.Profile.Snapshot();
				psc.Journal.UsedOld.Add(new OldUse { Step = "synthesis", Name = "Synthesis", Mod = "Same Mod", Done = true });
				Runner.PutBack(psc, psSnap);
				var psActive = ProfileOf(ps).ActivePlugins();
				if (!patchTicked) {
					Check(ProfileOf(ps).IsOn("Same Mod") && psActive.Contains("SameOther.esp", StringComparer.OrdinalIgnoreCase) && !psActive.Contains("SamePatch.esp", StringComparer.OrdinalIgnoreCase),
						"the patch and its master both unticked: the old output stays on as the player had it: " + string.Join(" | ", psActive));
					Check(psc.Journal.Notes.All(n => !n.Contains("\"Same Mod\" is left switched off", StringComparison.Ordinal)), "and is not said to be left off");
				} else if (masterTicked) {
					Check(ProfileOf(ps).IsOn("Same Mod") && psActive.Contains("SamePatch.esp", StringComparer.OrdinalIgnoreCase) && psActive.Contains("SameBase.esp", StringComparer.OrdinalIgnoreCase),
						"its master ticked in the same mod: the old output stays on, both plugins ticked: " + string.Join(" | ", psActive));
					Check(psc.Journal.Notes.All(n => !n.Contains("\"Same Mod\" is left switched off", StringComparison.Ordinal)), "and no note says otherwise");
				} else {
					Check(!ProfileOf(ps).IsOn("Same Mod") && !psActive.Contains("SamePatch.esp", StringComparer.OrdinalIgnoreCase),
						"its master unticked in the same mod: the old output is left off, its patch not ticked: " + string.Join(" | ", psActive));
					Check(psc.Journal.Notes.Any(n => n.Contains("\"Same Mod\" is left switched off", StringComparison.Ordinal) && n.Contains("SameBase.esp", StringComparison.Ordinal)),
						"and the run's notes say why: " + string.Join(" | ", psc.Journal.Notes));
				}
			} finally {
				psc.Log.Dispose();
			}
		}

		// A master the player unticks while the run waits for Mod Organizer to close at the old output's place - after the old
		// output was looked at, before its plugins are ticked: looked at again there, the run stops, nothing of it ticked or
		// carried out, and the tool after it never runs (the mod list's line is given in that wait,
		// which is where this test unticks the master)
		using var pw = new FakeMo2();
		pw.Mod("Old Patch", ("OldPatch.esp", false, ["BaseMod.esp"]));
		var pwPlugins = Path.Combine(pw.ProfileDir, "plugins.txt");
		StepRegistry.Replace(new FakeStep("landscapefixer", (ctx, s) => WriteOutput(ctx, "landscapefixer", "Output A", "OutA.esp")));
		var pwTexGen = false;
		StepRegistry.Replace(new FakeStep("texgen", (ctx, s) => pwTexGen = true));
		var inTheWait = pw.WriteSetup(("landscapefixer", new JsonObject { ["output_mod"] = "Output A" }), ("synthesis", new JsonObject { ["output_mod"] = "Old Patch" }),
			("texgen", new JsonObject { ["output_mod"] = "Output C" }));
		((JsonArray)inTheWait.Root["steps"]!)[1]![OldOutput.Key] = true;
		inTheWait.Save();
		Profile.AfterListMod = m => {
			if (m == "Old Patch") {
				File.WriteAllText(pwPlugins, File.ReadAllText(pwPlugins).Replace("*BaseMod.esp", "BaseMod.esp", StringComparison.Ordinal));
			}
		};
		try {
			ran = Runner.Run(new RunRequest(pw.SetupFile, pw.Data));
		} finally {
			Profile.AfterListMod = null;
		}
		Equal(RunState.Failed, ran.State, ran.Verdict);
		Check(ran.Verdict.Contains("OldPatch.esp needs BaseMod.esp, which is not switched on at this point of the run", StringComparison.Ordinal), "a master unticked in the wait stops the run there: " + ran.Verdict);
		Check(!pwTexGen, "the tool after that place did not run");
		Check(Journal.Load(ran.Folder!).UsedOld.All(u => !u.Done), "nothing of it is on record as carried out");
		Check(!ProfileOf(pw).ActivePlugins().Contains("OldPatch.esp", StringComparer.OrdinalIgnoreCase), "and its plugin was never ticked");

		// a copy of a master in Mod Organizer's overwrite folder keeps it there when its mod goes off: what needs it stays on
		var deps = Mo2Instance.Load(f.Exe, f.Instance);
		Check(Profile.DependentsOf(deps, ProfileOf(f).States(), ["Output B"]).ContainsKey("Needs B"), "(a mod that needs a plugin of a mod going off goes off with it)");
		FakeMo2.Plugin(Path.Combine(f.Overwrite, "OutB.esp"), false);
		Check(!Profile.DependentsOf(deps, ProfileOf(f).States(), ["Output B"]).ContainsKey("Needs B"), "with a copy of that plugin in the overwrite folder it stays on");
		File.Delete(Path.Combine(f.Overwrite, "OutB.esp"));

		// a tool that uses its old output is still one of the setup's tools to set up in its own window
		var tools = Setup.FromJson(new JsonObject { ["mo2"] = new JsonObject { ["exe"] = f.Exe, ["profile"] = "Test" }, ["backups"] = f.Backups,
			["steps"] = new JsonArray(new JsonObject { ["step"] = "texgen", [OldOutput.Key] = true, ["settings"] = new JsonObject { ["output_mod"] = "Output B", ["executable"] = "TexGen" } },
				new JsonObject { ["step"] = "dyndolod", ["on"] = false, ["settings"] = new JsonObject { ["output_mod"] = "Output A", ["executable"] = "DynDOLOD" } }) }, f.SetupFile);
		Equal("texgen", string.Join(",", ToolSettings.ToSetUp(tools).Select(x => x.Step)), "a step that uses its old output is switched on: its tool is in the box that sets tools up, one that is switched off is not");
	}

	// The record of an old output that is used, and what a put-back makes of it. Nothing is
	// written for it before its place: a mod the list does not name gets its line there, once the run's record names it, and a
	// run that fails earlier leaves the mod list as it was. One that is gone by then stops the run before the tools after it.
	// And a put-back switches on only a use that was carried out, never a mod whose files are still in the run's backup
	static void T_AnOldOutputIsSwitchedOnOnlyOnceItsUseWasCarriedOut()
	{
		using var f = new FakeMo2();
		// an old output that Mod Organizer's list does not name (unpacked by hand, the list never refreshed)
		f.Mod("Old Patch", ("OldPatch.esp", false, ["BaseMod.esp"]));
		var fail = true;
		StepRegistry.Replace(new FakeStep("landscapefixer", (ctx, s) => {
			if (fail) {
				throw new StepFailedException("the tool gave up");
			}
			WriteOutput(ctx, "landscapefixer", "Output A", "OutA.esp");
		}));
		var setup = f.WriteSetup(("landscapefixer", new JsonObject { ["output_mod"] = "Output A" }), ("synthesis", new JsonObject { ["output_mod"] = "Old Patch" }));
		((JsonArray)setup.Root["steps"]!)[1]![OldOutput.Key] = true;
		setup.Save();
		var listBefore = f.Text("modlist.txt");
		var r = Runner.Run(new RunRequest(f.SetupFile, f.Data));
		Equal(RunState.Failed, r.State, r.Verdict);
		Equal(listBefore, f.Text("modlist.txt"), "a run that failed before the old output's place leaves the mod list byte for byte as it was: no line was written for it");
		Equal(0, Journal.Load(r.Folder!).UsedOld.Count, "and its record names no old output as used");
		fail = false;
		r = Runner.Run(new RunRequest(f.SetupFile, f.Data));
		Equal(RunState.Finished, r.State, r.Verdict);
		var j = Journal.Load(r.Folder!);
		Check(j.UsedOld.Single() is { Mod: "Old Patch", Listed: true, Done: true }, "used: on record as carried out, with the line the run gave it");
		Check(ProfileOf(f).IsOn("Old Patch"), "it is in the mod list now, and switched on");
		Check(ProfileOf(f).ActivePlugins().Contains("OldPatch.esp", StringComparer.OrdinalIgnoreCase), "with its plugin ticked (the plugin lists of before the run did not hold it)");
		Check(!j.Added.Contains("Old Patch") && File.Exists(Path.Combine(f.Mods, "Old Patch", "OldPatch.esp")), "it is not counted among the mods the run made: its folder is the player's, untouched");

		// A mod that is there as a folder with no line in the mod list, which a step of the run builds into - here it is also
		// the old output another step uses. The run gives it its line before its first step: it is one of the run's
		// outputs. A run that ends before anything was built into that mod or used of it takes the line out again - after a
		// step that failed, and after a crash once the profile is put back - so the mod list is as it was. The folder is
		// the player's: as it was
		using var k = new FakeMo2();
		k.Mod("Shared", ("Shared.esp", false, []));
		var how = "fail";
		StepRegistry.Replace(new FakeStep("landscapefixer", (ctx, s) => {
			if (how == "crash") {
				// (what the run had on record by then: the mod it gave a line)
				ctx.Journal.Added.Add("Shared");
				ctx.Journal.Listed.Add("Shared");
				ctx.Journal.Pid = 999999;
				ctx.Journal.Save();
				throw new CrashForTest();
			}
			if (how == "fail") {
				throw new StepFailedException("the tool gave up");
			}
			WriteOutput(ctx, "landscapefixer", "Output A", "OutA.esp");
		}));
		StepRegistry.Replace(new FakeStep("texgen", (ctx, s) => WriteOutput(ctx, "texgen", "Shared", "Shared.esp")));
		var both = k.WriteSetup(("landscapefixer", new JsonObject { ["output_mod"] = "Output A" }), ("synthesis", new JsonObject { ["output_mod"] = "Shared" }),
			("texgen", new JsonObject { ["output_mod"] = "Shared" }));
		((JsonArray)both.Root["steps"]!)[1]![OldOutput.Key] = true;
		both.Save();
		var sharedBefore = k.Text("modlist.txt");
		var sharedBytes = File.ReadAllBytes(Path.Combine(k.Mods, "Shared", "Shared.esp"));
		r = Runner.Run(new RunRequest(k.SetupFile, k.Data));
		Equal(RunState.Failed, r.State, r.Verdict);
		Equal("Shared", string.Join(",", Journal.Load(r.Folder!).Listed), "(on record: the run gave that mod its line)");
		Equal(sharedBefore, k.Text("modlist.txt"), "a run that failed before it built into that mod or used it leaves the mod list byte for byte as it was");
		Check(File.ReadAllBytes(Path.Combine(k.Mods, "Shared", "Shared.esp")).SequenceEqual(sharedBytes), "and what the mod holds as it was");
		// cut off by a crash in its first step: the line the run wrote, and the order files it read after writing it
		how = "crash";
		ProfileOf(k).EnsureMod("Shared");
		try {
			RunUntilCrash(k);
		} catch (CrashForTest) {
		}
		Check(ProfileOf(k).States().ContainsKey("Shared"), "(after the crash the line the run wrote is still in the mod list)");
		Equal(RunState.Restored, Runner.Restore(Journal.Interrupted(Runner.RunsDir(k.Data))!).State, "the profile put back after the crash");
		Equal(sharedBefore, k.Text("modlist.txt"), "the put-back after a crash takes that line out again too");
		// the run that goes through uses the old output at its place and then builds into the mod: it keeps its line, on
		how = "";
		r = Runner.Run(new RunRequest(k.SetupFile, k.Data));
		Equal(RunState.Finished, r.State, r.Verdict);
		Check(ProfileOf(k).IsOn("Shared") && File.Exists(Path.Combine(k.Mods, "Shared", "new.txt")), "built into by the run, the mod keeps its line and is switched on");
		// ... and undone, that run leaves the list as it was before it, and the mod with what it held
		var undone = Runner.Undo(Journal.Load(r.Folder!));
		Equal(RunState.Restored, undone.State, undone.Verdict);
		Check(!ProfileOf(k).States().ContainsKey("Shared"), "undone, the mod has no line again");
		Check(File.ReadAllBytes(Path.Combine(k.Mods, "Shared", "Shared.esp")).SequenceEqual(sharedBytes) && !File.Exists(Path.Combine(k.Mods, "Shared", "new.txt")), "and holds what it held before the run");
		// The run puts that mod on record BEFORE it writes the line. With the mod list held by another program the line
		// cannot be written: the run stops before anything was changed, and its record already names the mod
		var listHeld = k.Text("modlist.txt");
		using (new FileStream(Path.Combine(k.ProfileDir, "modlist.txt"), FileMode.Open, FileAccess.Read, FileShare.Read)) {
			r = Runner.Run(new RunRequest(k.SetupFile, k.Data));
		}
		Equal(RunState.Failed, r.State, r.Verdict);
		Check(r.Verdict.StartsWith("stopped before anything was changed", StringComparison.Ordinal), "a mod list that cannot be written stops the run before anything was changed: " + r.Verdict);
		Equal("Shared", string.Join(",", Journal.Load(r.Folder!).Listed), "the mod was on the run's record before its line was written");
		Equal(listHeld, k.Text("modlist.txt"), "and the mod list is as it was");
		// Cut off by a crash right after the run wrote that line and before it read the order files: all a put-back has is
		// the record the RUN itself had written by then. Both are taken as they stood at that moment - the run's record and
		// the mod list - and laid out again once this run is over: nothing of the record is written by the test but that
		// its process is gone. On a Mod Organizer of its own, where this run is the only one on record: the record taken is
		// that very run's (picked from several by their times, two made within one tick could be taken for each other)
		using var k2 = new FakeMo2();
		k2.Mod("Shared", ("Shared.esp", false, []));
		var both2 = k2.WriteSetup(("landscapefixer", new JsonObject { ["output_mod"] = "Output A" }), ("synthesis", new JsonObject { ["output_mod"] = "Shared" }),
			("texgen", new JsonObject { ["output_mod"] = "Shared" }));
		((JsonArray)both2.Root["steps"]!)[1]![OldOutput.Key] = true;
		both2.Save();
		var k2Before = k2.Text("modlist.txt");
		byte[]? cutRecord = null, cutList = null;
		var runsThen = -1;
		Profile.AfterListMod = m => {
			if (m == "Shared" && cutRecord == null) {
				var runs = Directory.GetDirectories(Runner.RunsDir(k2.Data));
				runsThen = runs.Length;
				if (runs.Length == 1) {
					cutRecord = File.ReadAllBytes(Path.Combine(runs[0], "journal.json"));
					cutList = File.ReadAllBytes(Path.Combine(k2.ProfileDir, "modlist.txt"));
				}
			}
		};
		try {
			how = "fail";
			r = Runner.Run(new RunRequest(k2.SetupFile, k2.Data));
		} finally {
			Profile.AfterListMod = null;
		}
		Equal(RunState.Failed, r.State, r.Verdict);
		Equal(1, runsThen, "(the run that wrote the line is the only run on record)");
		Check(cutRecord != null && cutList != null, "(the run's record and the mod list were taken as the line was written)");
		var cutFolder = Path.Combine(Runner.RunsDir(k2.Data), "0002 cut off");
		Directory.CreateDirectory(cutFolder);
		File.WriteAllBytes(Path.Combine(cutFolder, "journal.json"), cutRecord!);
		File.WriteAllBytes(Path.Combine(k2.ProfileDir, "modlist.txt"), cutList!);
		var cut = Journal.Load(cutFolder);
		Equal("Shared", string.Join(",", cut.Listed), "the record the run had written before the line names the mod");
		cut.Pid = 999999;
		cut.Save();
		Check(ProfileOf(k2).States().ContainsKey("Shared"), "(the line is in the mod list, as the crash left it)");
		var afterCut = Runner.Restore(Journal.Load(cutFolder));
		Equal(RunState.Restored, afterCut.State, afterCut.Verdict);
		Equal(k2Before, k2.Text("modlist.txt"), "put back from the run's own record alone, the mod list is as it was");

		// A run that lists one output's line, and then meets the mod list held by another program - its next line cannot be
		// written, nor the first one taken out again - stops at the start with the put-back ON OFFER: the line it wrote is
		// still there. Once the list is free, "Put the profile back" takes the line out, and the mod's folder is as it was
		using var k3 = new FakeMo2();
		k3.Mod("Shared", ("Shared.esp", false, []));
		k3.WriteSetup(("landscapefixer", new JsonObject { ["output_mod"] = "Shared" }), ("texgen", new JsonObject { ["output_mod"] = "Output New" }));
		var k3Before = k3.Text("modlist.txt");
		var k3Bytes = File.ReadAllBytes(Path.Combine(k3.Mods, "Shared", "Shared.esp"));
		FileStream? k3Held = null;
		Profile.AfterListMod = m => {
			if (m == "Shared" && k3Held == null) {
				k3Held = new FileStream(Path.Combine(k3.ProfileDir, "modlist.txt"), FileMode.Open, FileAccess.Read, FileShare.Read);
			}
		};
		try {
			r = Runner.Run(new RunRequest(k3.SetupFile, k3.Data));
		} finally {
			Profile.AfterListMod = null;
			k3Held?.Dispose();
		}
		Equal(RunState.Failed, r.State, r.Verdict);
		Check(r.Verdict.Contains("the profile is back except the line this run gave \"Shared\" in the mod list", StringComparison.Ordinal), "the verdict names the line that is still there: " + r.Verdict);
		Equal("TR-401", RunnerErrors.Find(r.Verdict)?.Code ?? "", "with what to do about it");
		var k3Run = Journal.Load(r.Folder!);
		Check(k3Run.NeedsRestore && k3Run.Unfinished, "the put-back stays on offer");
		Check(ProfileOf(k3).States().ContainsKey("Shared"), "(the line the run wrote is still in the mod list)");
		Check(Runner.CheckStart(new RunRequest(k3.SetupFile, k3.Data)) is { Starts: false } k3Gate && k3Gate.Why.Contains("did not finish", StringComparison.Ordinal), "and no new run starts over it");
		using (new FileStream(Path.Combine(k3.ProfileDir, "modlist.txt"), FileMode.Open, FileAccess.Read, FileShare.Read)) {
			var notYet = Runner.Restore(Journal.Interrupted(Runner.RunsDir(k3.Data))!);
			Check(notYet.State == RunState.Failed && notYet.Verdict.StartsWith("put back except the line this run gave \"Shared\" in the mod list", StringComparison.Ordinal), "put back while the list is still held, it names the line: " + notYet.Verdict);
		}
		var k3Back = Runner.Restore(Journal.Interrupted(Runner.RunsDir(k3.Data))!);
		Equal(RunState.Restored, k3Back.State, k3Back.Verdict);
		Equal(k3Before, k3.Text("modlist.txt"), "the list free again, the put-back takes the line out: the mod list is as it was");
		Check(File.ReadAllBytes(Path.Combine(k3.Mods, "Shared", "Shared.esp")).SequenceEqual(k3Bytes), "and the mod's folder holds what it held");
		// A folder that was there before the run with nothing in it but a meta.ini this program once wrote (an earlier run's
		// empty output, its line gone): the run gives it a line, fails before its tool - and only the line goes again. The
		// folder is not the run's to move away
		var emptyOne = Path.Combine(k.Mods, "Shared Empty");
		Directory.CreateDirectory(emptyOne);
		File.WriteAllText(Path.Combine(emptyOne, "meta.ini"), $"[General]\r\ncomments=made by {Brand.Name}\r\n");
		Check(Profile.IsEmptyOutput(emptyOne), "(it reads as an empty output of this program's)");
		k.WriteSetup(("landscapefixer", new JsonObject { ["output_mod"] = "Output A" }), ("texgen", new JsonObject { ["output_mod"] = "Shared Empty" }));
		var emptyBefore = k.Text("modlist.txt");
		how = "fail";
		r = Runner.Run(new RunRequest(k.SetupFile, k.Data));
		Equal(RunState.Failed, r.State, r.Verdict);
		Check(File.Exists(Path.Combine(emptyOne, "meta.ini")), "an empty folder that was there before the run is still there after a run that failed");
		Equal(emptyBefore, k.Text("modlist.txt"), "and its new line is gone again");

		// A line the put-back cannot take out again (the mod list held by another program for a moment) is named as not back -
		// the run and "Put the profile back" then stay on offer -, and the next put-back takes it out
		using var q = new FakeMo2();
		q.WriteSetup(("landscapefixer", new JsonObject { ["output_mod"] = "Output A" }));
		q.Mod("Loose", ("Loose.esp", false, []));
		var held = StepContext(q, "landscapefixer");
		try {
			var looseBefore = q.Text("modlist.txt");
			held.Profile.EnsureMod("Loose");
			var looseSnap = held.Profile.Snapshot();
			held.Journal.Added.Add("Loose");
			held.Journal.Listed.Add("Loose");
			using (new FileStream(Path.Combine(q.ProfileDir, "modlist.txt"), FileMode.Open, FileAccess.Read, FileShare.Read)) {
				Runner.PutBack(held, looseSnap);
			}
			Equal("Loose", string.Join(",", held.LinesLeft), "a line that could not be taken out is named as not back");
			Check(ProfileOf(q).States().ContainsKey("Loose"), "(it is still in the mod list)");
			Runner.PutBack(held, looseSnap);
			Check(held.LinesLeft.Count == 0, "the next put-back takes it out");
			Equal(looseBefore, q.Text("modlist.txt"), "and the mod list is as it was before the run wrote the line");
		} finally {
			held.Log.Dispose();
		}

		// gone by the time its place comes (a tool, or a command of the setup, moved it away after the check): the run stops
		// there, and the tool after it never runs on an output that is not there
		using var g = new FakeMo2();
		var ranAfter = false;
		StepRegistry.Replace(new FakeStep("landscapefixer", (ctx, s) => {
			WriteOutput(ctx, "landscapefixer", "Output A", "OutA.esp");
			File.Delete(Path.Combine(ctx.Mo2.ModDir("Output B"), "OutB.esp"));
		}));
		StepRegistry.Replace(new FakeStep("texgen", (ctx, s) => ranAfter = true));
		var gone = g.WriteSetup(("landscapefixer", new JsonObject { ["output_mod"] = "Output A" }), ("pgpatcher", new JsonObject { ["output_mod"] = "Output B" }),
			("texgen", new JsonObject { ["output_mod"] = "Output C" }));
		((JsonArray)gone.Root["steps"]!)[1]![OldOutput.Key] = true;
		gone.Save();
		r = Runner.Run(new RunRequest(g.SetupFile, g.Data));
		Equal(RunState.Failed, r.State, r.Verdict);
		Check(!ranAfter, "the tool after its place did not run");
		Check(r.Verdict.Contains("there is none to use any more - \"Output B\" is missing or holds nothing now", StringComparison.Ordinal), "the run says why it stopped: " + r.Verdict);
		Equal("TR-320", RunnerErrors.Find(r.Verdict)?.Code ?? "", "with what to do about it");
		Equal(0, Journal.Load(r.Folder!).UsedOld.Count, "nothing is on record as used");
		Check(ProfileOf(g).IsOn("Output A"), "what the run had built before it is on");

		// the put-back: a use the run was only about to make switches nothing on; one it carried out is on, like what was built
		using var h = new FakeMo2();
		h.WriteSetup(("landscapefixer", new JsonObject { ["output_mod"] = "Output A" }));
		var ctx = StepContext(h, "landscapefixer");
		try {
			// before the run the old output was switched off; the run was cut off with its use on record and nothing switched
			// (a Stop while Mod Organizer closed for it, a crash after the record was written)
			ctx.Profile.SetMods([], ["Needs B", "Output B"]);
			var snap = ctx.Profile.Snapshot();
			ctx.Journal.UsedOld.Add(new OldUse { Step = "synthesis", Name = "Synthesis", Mod = "Output B" });
			// (The ask to switch that old output on was still standing when the run was cut off - the read of the mod list that
			// follows it had failed, say - and so was one for a mod some step had asked for and never got. No record calls
			// either built or used, so the put-back switches neither on: it goes by its records, never by a standing ask)
			ctx.SetAfter("Output B", "Needs B");
			Runner.PutBack(ctx, snap);
			Check(!ProfileOf(h).IsOn("Output B"), "a use that was never carried out leaves the old output as the profile had it before the run");
			Check(!ProfileOf(h).IsOn("Needs B"), "and what was only asked for, on no record as built or used, is not switched on by the put-back");
			ctx.Journal.UsedOld[0].Done = true;
			Runner.PutBack(ctx, snap);
			Check(ProfileOf(h).IsOn("Output B"), "one that was carried out is switched on by the put-back");
			// a later step moved that mod's files into the run's backup and could not bring them back (two steps can share an
			// output mod): the mod stays off - it never goes on holding nothing
			ctx.Journal.Parked.Add(new ParkRecord { Step = "texgen", Mod = "Output B", From = h.Mods, To = Path.Combine(h.Backups, "not back") });
			Runner.PutBack(ctx, snap);
			Check(!ProfileOf(h).IsOn("Output B"), "while its files are still in the backup, the old output is not switched on");
		} finally {
			ctx.Log.Dispose();
		}
	}

	// The warning is the tool's own: every tool that makes an output says what an old one of ITS kind does in the game, and the
	// program adds what it can work out - when it was made, what changed in the profile since, which tools of this run it was made
	// before, which build on it. START's preview and the command line's report carry it
	static void T_TheOldOutputWarningSaysWhatItMeansForThatTool()
	{
		var general = OldOutput.Of("addon:somebody's patcher");
		foreach (var s in StepCatalog.All.Where(s => OldOutput.MakesOutput(s.Key))) {
			var m = OldOutput.Of(s.Key);
			Check(m != general && m.Holds.Length > 30 && m.WhenOld.Length > 60 && m.WhenOld.EndsWith('.') && !m.Holds.EndsWith('.'), $"{s.Name} has words of its own for what its old output holds and does");
			Check(!(m.Holds + m.WhenOld).Contains("colour", StringComparison.OrdinalIgnoreCase), $"{s.Name}: color, as everywhere");
		}
		Check(general.WhenOld.Length > 20, "an add-on's output gets the general words");
		var made = new DateTime(2026, 10, 27, 21, 52, 0, DateTimeKind.Local);
		var look = new OldOutput.Look("dyndolod", "DynDOLOD", "DynDOLOD Output", true, false, made, true,
			[("Blubbos Trees", "added"), ("Skyland AIO", "ticked"), ("Old Town", "removed"), ("Fourth", "added")], ["xLODGen", "TexGen"], [], null);
		var w = OldOutput.Warning(look, "My Profile");
		Check(w.Any(l => l.StartsWith("Made Tue Oct 27 21:52 by a run of this setup", StringComparison.Ordinal)), "when it was made: " + string.Join(" | ", w));
		Check(w.Any(l => l.StartsWith("Changes in the profile My Profile since then: 2 added, 1 removed, 1 ticked, e.g. Blubbos Trees: added; Skyland AIO: ticked; Old Town: removed. None of that is in it.", StringComparison.Ordinal)), "what changed since, counted and named");
		Check(w.Any(l => l.StartsWith("Built again in this run before its place: xLODGen, TexGen. This old output was made from what stood there before, not from what is built now.", StringComparison.Ordinal)), "the tools of this run it no longer fits");
		Check(w.Any(l => l.StartsWith("In the game: ", StringComparison.Ordinal) && l.Contains("the distance shows things that are not there up close", StringComparison.Ordinal)), "what the player sees, for this tool");
		Check(w.Any(l => l.Contains("the settings its tool had then", StringComparison.Ordinal)) && w.Any(l => l.Contains("switched off in Mod Organizer now: the run switches it on", StringComparison.Ordinal)), "its old settings, and that the run switches it on");
		var unknown = OldOutput.Warning(look with { ChangedSince = null, ByRun = false, BuiltAgainBefore = [], BuiltOnIt = ["DynDOLOD"], On = true, Step = "texgen", Name = "TexGen" }, "My Profile");
		Check(unknown.Any(l => l.Contains("no run of this setup on record built it", StringComparison.Ordinal)) && unknown.Any(l => l.StartsWith("What changed in the mods since then is not known", StringComparison.Ordinal)), "what is not known is said as not known");
		Check(unknown.Any(l => l.StartsWith("Built on top of it in this run: DynDOLOD. What is old in it goes into that new output too.", StringComparison.Ordinal)), "and the tool that builds on it");

		using var f = new FakeMo2();
		var setup = f.WriteSetup(("landscapefixer", new JsonObject { ["output_mod"] = "Output A" }), ("pgpatcher", new JsonObject { ["output_mod"] = "Output B" }),
			("texgen", new JsonObject { ["output_mod"] = "Output C" }));
		((JsonArray)setup.Root["steps"]!)[1]![OldOutput.Key] = true;
		setup.Save();
		var mo2 = Mo2Instance.Load(f.Exe, f.Instance);
		var ran = new LastRuns.Ran(made, "", "PGPatcher", StepState.Done, made, made.AddMinutes(9), "", "Output B");
		var preview = RunPreview.Build(setup, mo2, setup.EnabledSteps, [new LastRuns.Section("pgpatcher", ran, ran, [("Some Texture Mod", "added")], "Output B")]);
		var only = preview.UsesOld.Single();
		Check(only is { Step: "pgpatcher", Mod: "Output B", There: true, On: true, ByRun: true, ChangedSince.Count: 1 } && only.Made == made.AddMinutes(9), "the step as it stands, dated by the run that made its output");
		Equal("Landscape Fixer", string.Join(",", only.BuiltAgainBefore), "built again before it in this run");
		Equal("TexGen", string.Join(",", only.BuiltOnIt), "built on it in this run");
		var lines = preview.Lines(_ => null);
		Check(lines.Any(l => l.StartsWith("NOT built again - the old output is used", StringComparison.Ordinal)) && lines.Any(l => l == "  - PGPatcher: \"Output B\"") &&
		      lines.Any(l => l.Contains("Changes in the profile Test since then: 1 added, e.g. Some Texture Mod: added. None of that is in it.", StringComparison.Ordinal)) &&
		      lines.Any(l => l.Contains("In the game: A texture or mesh mod added or updated since is not patched", StringComparison.Ordinal)), "START's preview carries the warning: " + string.Join(" | ", lines));
		Check(lines.Count(l => l.Contains("remakes \"", StringComparison.Ordinal)) == 1 && lines.All(l => !l.Contains("PGPatcher - remakes", StringComparison.Ordinal)), "and never lists the step among the tools that run");
		Check(preview.OffForTheRun.Any(o => o.Mod == "Output B" && o.Why.Contains("the old output of PGPatcher, used again: back on at that step's place", StringComparison.Ordinal)), "the old output is among what goes off for the run, with why");
		var json = JsonNode.Parse(Reports.Text(Reports.Preview(setup, preview, _ => null)))!;
		Check(json["usesOldOutput"]![0]!["key"]!.ToString() == "pgpatcher" && json["usesOldOutput"]![0]!["usable"]!.GetValue<bool>() && json["usesOldOutput"]![0]!["changesSince"]!.GetValue<int>() == 1, "the command line's report names it too");
		// without a run on record its files date it, and what changed since is not known
		var plain = OldOutput.LookAt(setup, mo2, ProfileOf(f).States(), setup.EnabledSteps).Single();
		Check(plain is { ByRun: false, ChangedSince: null, Made: not null }, "no run on record: dated by its files");
		Equal(1, OldOutput.Places(setup, setup.EnabledSteps).Single().At, "its place: before the first step of the run that stands after it");
		Equal(0, OldOutput.Places(setup, setup.EnabledSteps.Where(x => x.Key == "texgen").ToList()).Single().At, "in a run of only a later step: before that step");
		Equal(1, OldOutput.Places(setup, setup.EnabledSteps.Where(x => x.Key == "landscapefixer").ToList()).Single().At, "in a run of only an earlier step: after it");
	}

	// A change of several fields of the run's record made as one is written whole: a save on another thread (the run's box
	// watch saves the record too) waits until the whole change is made. Written half way, a crash right then left half of a
	// group of old outputs carried out
	static void T_AChangeOfTheRunsRecordIsWrittenWhole()
	{
		var dir = Path.Combine(Path.GetTempPath(), "Tool Runner tests", "record " + Guid.NewGuid().ToString("N")[..8]);
		Directory.CreateDirectory(dir);
		// (the worker's own failure is kept and said here: one left to its thread would end the whole test run)
		Thread? other = null;
		Exception? failed = null;
		try {
			var j = new Journal { Folder = dir, UsedOld = [new OldUse { Step = "pandora", Mod = "Base Out" }, new OldUse { Step = "synthesis", Mod = "Patch On Base" }] };
			j.Save();
			// A thread of its own (a pool task may not have started yet) that says when it is about to save; the change goes on
			// only once Windows has put that thread to sleep on the record's lock - so the save it races is really under way
			bool reached = false, blocked = false, stillWaiting = false;
			using var started = new ManualResetEventSlim();
			j.SaveWith(() => {
				j.UsedOld[0].Done = true;
				other = new Thread(() => {
					started.Set();
					try {
						j.Save();
					} catch (Exception e) when (e is not OutOfMemoryException) {
						failed = e;
					}
				}) { IsBackground = true };
				other.Start();
				reached = started.Wait(TimeSpan.FromMinutes(5));
				for (var until = Environment.TickCount64 + 300_000; reached && !blocked && other.IsAlive && Environment.TickCount64 < until;) {
					blocked = (other.ThreadState & System.Threading.ThreadState.WaitSleepJoin) != 0;
					if (!blocked) {
						Thread.Sleep(5);
					}
				}
				Thread.Sleep(100);
				stillWaiting = other.IsAlive;
				j.UsedOld[1].Done = true;
			});
			Check(reached, "the other thread reached its save");
			Check(blocked && stillWaiting, "a save on another thread waits while the change is made");
			Check(other != null && other.Join(TimeSpan.FromMinutes(5)), "and goes on once it is done");
			Check(failed == null, "the other thread's save went through: " + failed?.Message);
			Check(Journal.Load(dir).UsedOld.All(u => u.Done), "what is on disk holds the whole change, never half of it");
		} finally {
			// the worker is done with the folder before it goes
			other?.Join(TimeSpan.FromSeconds(10));
			try {
				Directory.Delete(dir, true);
			} catch (IOException) {
			} catch (UnauthorizedAccessException) {
			}
		}
	}

	// A mod list in the PC's own code page cannot hold every name - one it would
	// write as "?" is refused and nothing is written; a name it can hold goes in as before. And several new plugins placed
	// after one anchor keep their master order in both plugin files
	static void T_TheModListRefusesANameItCannotHold()
	{
		using var f = new FakeMo2();
		var list = Path.Combine(f.ProfileDir, "modlist.txt");
		var ansi = Files.AnsiEncoding;
		// a line with a letter in that code page that is no valid UTF-8 makes the list read as written in it
		var accent = "Mod été";
		// (a code page that holds the name this test expects refused - CP936 on Simplified Chinese Windows - writes it rightly)
		var refused = "漢字 Output";
		if (ansi.GetString(ansi.GetBytes(accent)) != accent || ansi.GetString(ansi.GetBytes(refused)) == refused || ansi.CodePage == 65001) {
			throw new NotNowException("this PC's code page cannot hold the accented name, or can hold the refused one");
		}
		File.WriteAllBytes(list, ansi.GetBytes(File.ReadAllText(list).Replace("+Base Mod", "+" + accent + "\r\n+Base Mod", StringComparison.Ordinal)));
		var before = File.ReadAllBytes(list);
		var p = ProfileOf(f);
		Throws<IOException>(() => p.ListMod(refused), "a name the list's code page cannot hold is refused");
		Check(File.ReadAllBytes(list).SequenceEqual(before), "and nothing was written");
		Check(p.ListMod("Café Output") && p.States().ContainsKey("Café Output"), "a name it can hold goes in and is found again");
		Check(p.States().ContainsKey(accent), "the line that was there is read as before");
	}

	// ... and several new plugins placed after one anchor keep their master order in both plugin files (a test of its own:
	// nothing of a PC's code page may skip it)
	static void T_OneAnchorKeepsTheMasterOrder()
	{
		using var f = new FakeMo2();
		// two new plugins after one anchor, the master given first: both files keep master, then the plugin that needs it
		f.Mod("Pair", ("PairBase.esp", false, []), ("PairPatch.esp", false, ["PairBase.esp"]));
		var anchor = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["PairBase.esp"] = "BaseMod.esp", ["PairPatch.esp"] = "BaseMod.esp" };
		ProfileOf(f).ActivatePlugins(["Pair"], anchor);
		foreach (var file in new[] { "loadorder.txt", "plugins.txt" }) {
			var lines = f.Text(file).Replace("\r\n", "\n").Split('\n').Select(l => l.TrimStart('*')).ToList();
			var at = lines.IndexOf("BaseMod.esp");
			Check(at >= 0 && lines.IndexOf("PairBase.esp") == at + 1 && lines.IndexOf("PairPatch.esp") == at + 2, $"{file}: right after the anchor, the master first: " + string.Join(" | ", lines));
		}
	}

	// A setup copied keeps the first as it was and takes the settings its tools learned along; renamed, its run
	// records and learned settings go with it (History, the last runs and Undo find a setup by its file); a name that cannot be a
	// file, or is taken, is refused in words; a run that did not finish refuses a rename and nothing moves
	static void T_ASetupIsCopiedAndRenamedWithWhatIsItsOwn()
	{
		using var f = new FakeMo2();
		f.WriteSetup(("texgen", new JsonObject { ["output_mod"] = "Output A" }));
		var setups = Path.GetDirectoryName(f.SetupFile)!;
		var learned = Path.Combine(ToolSettings.ConfigsDir(setups), "Test", "texgen");
		Directory.CreateDirectory(learned);
		File.WriteAllText(Path.Combine(learned, "learned.json"), "{}");
		var before = File.ReadAllBytes(f.SetupFile);
		Equal<string?>(null, SetupFiles.BadName(setups, "My Copy"), "a plain name is good");
		Check(SetupFiles.BadName(setups, "a/b") != null && SetupFiles.BadName(setups, " ") != null && SetupFiles.BadName(setups, "CON") != null && SetupFiles.BadName(setups, "x.") != null,
			"a name that cannot be a file is refused");
		Check(SetupFiles.BadName(setups, "test")?.Contains("is there already", StringComparison.Ordinal) == true, "a name taken (in other letters too) is refused");
		Equal<string?>(null, SetupFiles.BadName(setups, "TEST", f.SetupFile), "its own name in other letters is no clash for a rename");
		Check(SetupFiles.BadName(setups, "output sizes") != null, "the program's own files are no names");
		Equal("Test (copy)", SetupFiles.FreeCopyName(f.SetupFile), "a copy's first name");
		// (the setup carries its own name, "Test", after its file: the copy carries its new name, the rest as it is)
		string Without(string a_file, out string? a_name)
		{
			var o = (JsonObject)JsonNode.Parse(File.ReadAllText(a_file))!;
			a_name = o["name"]?.GetValue<string>();
			o.Remove("name");
			return o.ToJsonString();
		}
		var asItWas = Without(f.SetupFile, out _);
		var copy = SetupFiles.Duplicate(f.SetupFile, "Test (copy)");
		Check(Without(copy, out var copyName) == asItWas && copyName == "Test (copy)", "the copy holds the setup as it is, under its new name: " + copyName);
		Check(File.ReadAllBytes(f.SetupFile).SequenceEqual(before), "and the first is untouched");
		Check(File.Exists(Path.Combine(ToolSettings.ConfigsDir(setups), "Test (copy)", "texgen", "learned.json")) && File.Exists(Path.Combine(learned, "learned.json")),
			"the learned settings are copied, the first keeps its own");
		Equal("Test (copy 2)", SetupFiles.FreeCopyName(f.SetupFile), "a second copy takes the next name");
		Throws<ArgumentException>(() => SetupFiles.Duplicate(f.SetupFile, "Test (copy)"), "a copy never writes over a setup that is there");
		// another copy of the program has moved the data meanwhile: nothing is written into the folder that is left
		var moved = Path.Combine(f.Data, DataFolder.MovedMark);
		File.WriteAllText(moved, @"D:\Elsewhere");
		Check(Thrown<IOException>(() => SetupFiles.Duplicate(f.SetupFile, "Too Late"), "a copy").Message.Contains(@"D:\Elsewhere", StringComparison.Ordinal), "where the data is now is said");
		Throws<IOException>(() => SetupFiles.Rename(f.SetupFile, "Too Late", Runner.RunsDir(f.Data)), "a rename");
		Check(File.Exists(f.SetupFile) && !File.Exists(Path.Combine(setups, "Too Late.json")), "nothing was written there");
		File.Delete(moved);
		// a setup that carries a name of its own after its file keeps doing so
		var named = Path.Combine(setups, "Named.json");
		File.WriteAllText(named, "{ \"name\": \"Named\" }");
		Equal("Named 2", JsonNode.Parse(File.ReadAllText(SetupFiles.Duplicate(named, "Named 2")))!["name"]!.GetValue<string>(), "a name inside it follows the new name");
		// renamed: its run record follows, another setup's does not
		var runs = Runner.RunsDir(f.Data);
		var mine = Path.Combine(runs, "2026-01-01 00-00-00 Test");
		var others = Path.Combine(runs, "2026-01-02 00-00-00 Test (copy)");
		Directory.CreateDirectory(mine);
		Directory.CreateDirectory(others);
		new Journal { Folder = mine, SetupFile = f.SetupFile, State = RunState.Finished }.Save();
		new Journal { Folder = others, SetupFile = copy, State = RunState.Finished }.Save();
		var done = SetupFiles.Rename(f.SetupFile, "Main Run", runs);
		Check(!File.Exists(f.SetupFile) && File.Exists(done.File) && Without(done.File, out var renamedName) == asItWas && renamedName == "Main Run",
			"the file has its new name and the same setup, its name inside following");
		Equal(1, done.Records, "one run record named it");
		Check(Files.SamePath(Journal.Load(mine).SetupFile, done.File) && Files.SamePath(Journal.Load(others).SetupFile, copy), "its own run record names the new file, another setup's is untouched");
		Check(Directory.Exists(Path.Combine(ToolSettings.ConfigsDir(setups), "Main Run", "texgen")) && !Directory.Exists(Path.Combine(ToolSettings.ConfigsDir(setups), "Test")), "its learned settings went with it");
		// the same name in other letters only
		var cased = SetupFiles.Rename(done.File, "MAIN RUN", runs);
		Check(Directory.GetFiles(setups, "*.json").Any(x => Path.GetFileName(x) == "MAIN RUN.json"), "a rename to other letters only takes");
		Check(Directory.GetDirectories(Path.Combine(ToolSettings.ConfigsDir(setups))).Any(d => Path.GetFileName(d) == "MAIN RUN"), "and its learned settings folder too");
		// learned settings that cannot be moved (a file of them held open): the setup keeps its old name, the two never part
		var heldOpen = Path.Combine(ToolSettings.ConfigsDir(setups), "MAIN RUN", "texgen", "learned.json");
		// (Linux moves a folder whatever is open in it: nothing stops there)
		if (!OnWine()) {
			using var held = new FileStream(heldOpen, FileMode.Open, FileAccess.Read, FileShare.None);
			Throws<IOException>(() => SetupFiles.Rename(cased.File, "Locked Away", runs), "learned settings that cannot be moved stop the rename");
		}
		Check(File.Exists(cased.File) && !File.Exists(Path.Combine(setups, "Locked Away.json")) && File.Exists(heldOpen), "the file is back under its old name, its learned settings where they were");
		// a copy onto a name whose learned settings are left there by a setup that is gone is refused, nothing made
		Directory.CreateDirectory(Path.Combine(ToolSettings.ConfigsDir(setups), "Leftover", "texgen"));
		Throws<ArgumentException>(() => SetupFiles.Duplicate(cased.File, "Leftover"), "a copy onto leftover learned settings is refused");
		Check(!File.Exists(Path.Combine(setups, "Leftover.json")), "and no copy is left");
		// Leftover learned settings refuse a copy also of a setup that has learned none
		Directory.CreateDirectory(Path.Combine(ToolSettings.ConfigsDir(setups), "Named 3", "texgen"));
		Throws<ArgumentException>(() => SetupFiles.Duplicate(named, "Named 3"), "a copy of a setup without learned settings onto leftover ones is refused");
		Check(!File.Exists(Path.Combine(setups, "Named 3.json")), "and no copy is left");
		// a copy whose learned settings stop half way leaves neither the setup nor the part already copied
		var half = Path.Combine(setups, "Half.json");
		File.WriteAllText(half, "{ \"name\": \"Half\" }");
		var halfLearned = Path.Combine(ToolSettings.ConfigsDir(setups), "Half", "texgen");
		Directory.CreateDirectory(halfLearned);
		File.WriteAllText(Path.Combine(halfLearned, "a.ini"), "a=1");
		File.WriteAllText(Path.Combine(halfLearned, "b.ini"), "b=1");
		using (new FileStream(Path.Combine(halfLearned, "b.ini"), FileMode.Open, FileAccess.Read, FileShare.None)) {
			Throws<IOException>(() => SetupFiles.Duplicate(half, "Half 2"), "a copy whose learned settings cannot all be read");
		}
		Check(!File.Exists(Path.Combine(setups, "Half 2.json")) && !Directory.Exists(Path.Combine(ToolSettings.ConfigsDir(setups), "Half 2")), "leaves no setup and no part of its learned settings");
		Check(SetupFiles.Duplicate(half, "Half 2") is { } again && File.Exists(again), "so the same copy can be made again");
		// a rename whose name inside cannot be written: the file and its learned settings are back under the old name
		var broken = Path.Combine(setups, "Broken.json");
		File.WriteAllText(broken, "{ \"name\": \"Broken\", ");
		Directory.CreateDirectory(Path.Combine(ToolSettings.ConfigsDir(setups), "Broken", "texgen"));
		Throws<IOException>(() => SetupFiles.Rename(broken, "Mended", runs), "a setup whose file does not read is not renamed half way");
		Check(File.Exists(broken) && !File.Exists(Path.Combine(setups, "Mended.json")) && Directory.Exists(Path.Combine(ToolSettings.ConfigsDir(setups), "Broken", "texgen")) &&
			!Directory.Exists(Path.Combine(ToolSettings.ConfigsDir(setups), "Mended")), "the file and its learned settings keep the old name");
		// a setup written by hand (a comment, a comma after its last value) is renamed as every setup reads: its name inside follows
		var loose = Path.Combine(setups, "Loose.json");
		File.WriteAllText(loose, "{\n  // made by hand\n  \"name\": \"Loose\",\n}");
		var tidy = SetupFiles.Rename(loose, "Tidy", runs).File;
		Equal("Tidy", JsonNode.Parse(File.ReadAllText(tidy))!["name"]!.GetValue<string>(), "a setup written by hand keeps its own name in step");
		// leftover learned settings under the new name refuse a rename also of a setup that has learned none
		Directory.CreateDirectory(Path.Combine(ToolSettings.ConfigsDir(setups), "Taken", "texgen"));
		Throws<InvalidOperationException>(() => SetupFiles.Rename(tidy, "Taken", runs), "a rename onto leftover learned settings is refused");
		Check(File.Exists(tidy) && !File.Exists(Path.Combine(setups, "Taken.json")), "and nothing was renamed");
		// a run record that does not read may be an unfinished run's: nothing is renamed until it reads
		var unread = Path.Combine(runs, "2026-01-03 00-00-00 Test");
		Directory.CreateDirectory(unread);
		File.WriteAllText(Path.Combine(unread, "journal.json"), "{ not a record");
		Throws<InvalidOperationException>(() => SetupFiles.Rename(cased.File, "Later", runs), "a run record that does not read refuses a rename");
		Check(File.Exists(cased.File) && !File.Exists(Path.Combine(setups, "Later.json")), "and nothing was renamed");
		Directory.Delete(unread, true);
		// A run record that cannot be written after others were - every record names the old file
		// again and the setup keeps its old name, its name inside and its learned settings, so no run loses its setup in History
		var first = Path.Combine(runs, "2026-01-04 00-00-00 Test");
		var second = Path.Combine(runs, "2026-01-05 00-00-00 Test");
		Directory.CreateDirectory(first);
		Directory.CreateDirectory(second);
		new Journal { Folder = first, SetupFile = cased.File, State = RunState.Finished }.Save();
		new Journal { Folder = second, SetupFile = cased.File, State = RunState.Finished }.Save();
		using (new FileStream(Path.Combine(second, "journal.json"), FileMode.Open, FileAccess.Read, FileShare.Read)) {
			Throws<IOException>(() => SetupFiles.Rename(cased.File, "Later", runs), "a run record that cannot be written stops the rename");
		}
		Check(File.Exists(cased.File) && !File.Exists(Path.Combine(setups, "Later.json")) && Without(cased.File, out var keptName) == asItWas && keptName == "MAIN RUN",
			"the setup keeps its old name, inside too");
		Check(new[] { mine, first, second }.All(d => Files.SamePath(Journal.Load(d).SetupFile, cased.File)), "every run record names it, also those written before the one that would not be");
		Check(Directory.Exists(Path.Combine(ToolSettings.ConfigsDir(setups), "MAIN RUN", "texgen")) && !Directory.Exists(Path.Combine(ToolSettings.ConfigsDir(setups), "Later")),
			"its learned settings are where they were");
		Directory.Delete(first, true);
		Directory.Delete(second, true);
		// a run that did not finish refuses it
		new Journal { Folder = mine, SetupFile = cased.File, State = RunState.Running }.Save();
		Throws<InvalidOperationException>(() => SetupFiles.Rename(cased.File, "Later", runs), "a run that did not finish refuses a rename");
		Check(File.Exists(cased.File) && !File.Exists(Path.Combine(setups, "Later.json")), "and nothing was renamed");
	}

	// The log window's search goes on from where it stands and from the top again; "first problem" is the first
	// line the run marked as a failure, else the first it marked as a warning
	static void T_TheLogWindowFindsTheNextAndTheFirstProblem()
	{
		var log = "21:00:01  Tool Runner - Test\n21:00:02  ! a warning first\n21:00:03    a detail\n21:00:04  !!! the step failed\n21:00:05  done\n";
		Equal(log.IndexOf("21:00:04", StringComparison.Ordinal), ToolRunner.App.LogSearch.FirstProblem(log), "a failure line wins over an earlier warning");
		Equal(log.IndexOf("21:00:02", StringComparison.Ordinal), ToolRunner.App.LogSearch.FirstProblem(log.Replace("!!! the step failed", "the step went on", StringComparison.Ordinal)), "with no failure, the first warning");
		Equal(-1, ToolRunner.App.LogSearch.FirstProblem("21:00:01  all well\n21:00:02    a detail\n"), "a log with neither has none");
		var at = ToolRunner.App.LogSearch.Next(log, "STEP", 0);
		Equal(log.IndexOf("step", StringComparison.Ordinal), at, "case does not matter");
		Equal(at, ToolRunner.App.LogSearch.Next(log, "step", at + 1), "past the last match, from the top again");
		Equal(-1, ToolRunner.App.LogSearch.Next(log, "nowhere", 0), "not there");
		Equal(-1, ToolRunner.App.LogSearch.Next(log, "", 0), "nothing typed finds nothing");
	}

	// The command box keeps what holds every word typed, what starts with it first
	static void T_TheCommandBoxMatchesTheWordsTyped()
	{
		string[] items = ["Start", "Settings", "Settings of TexGen", "Run only TexGen", "Dry run"];
		Equal("Settings,Settings of TexGen", string.Join(",", ToolRunner.App.CommandBox.Match(items, x => x, "sett")), "the start of a word");
		Equal("Settings of TexGen,Run only TexGen", string.Join(",", ToolRunner.App.CommandBox.Match(items, x => x, "tex")), "inside a label, in the order given");
		Equal("Run only TexGen,Dry run", string.Join(",", ToolRunner.App.CommandBox.Match(items, x => x, "run")), "what starts with it first");
		Equal("Run only TexGen", string.Join(",", ToolRunner.App.CommandBox.Match(items, x => x, "tex run")), "every word must be there");
		Equal(items.Length, ToolRunner.App.CommandBox.Match(items, x => x, "  ").Count, "nothing typed: everything");
		Check(ToolRunner.App.MainViewModel.DoneAbout(new DateTime(2026, 1, 1, 21, 40, 0, DateTimeKind.Local)).StartsWith("done about ", StringComparison.Ordinal), "the finish time's words");
	}

	// A mod list that begins with a UTF-8 mark keeps it: a line written into it and taken out again leaves the file byte for
	// byte as it was - what the put-back of a run that only listed a mod must leave
	static void T_TheModListKeepsHowItIsWritten()
	{
		using var f = new FakeMo2();
		var list = Path.Combine(f.ProfileDir, "modlist.txt");
		var mark = Encoding.UTF8.GetPreamble();
		File.WriteAllBytes(list, [.. mark, .. File.ReadAllBytes(list)]);
		var before = File.ReadAllBytes(list);
		f.Mod("Loose", ("Loose.esp", false, []));
		var p = ProfileOf(f);
		Check(p.ListMod("Loose") && p.States().ContainsKey("Loose"), "(its line written)");
		Check(File.ReadAllBytes(list).AsSpan().StartsWith(mark), "the mark is kept when a line is written");
		p.SetMods(["Loose"], []);
		Check(File.ReadAllBytes(list).AsSpan().StartsWith(mark) && p.IsOn("Loose"), "and when a mod is switched");
		p.SetMods([], ["Loose"]);
		Check(p.UnlistMod("Loose") && !p.States().ContainsKey("Loose"), "(the line taken out again)");
		Check(File.ReadAllBytes(list).SequenceEqual(before), "the mod list is byte for byte as it was");
		Check(Profile.KeepAdded(before, new Dictionary<string, char>(), ["New One"]).AsSpan().StartsWith(mark), "a saved list put back with a line kept for a mod keeps its mark too");
	}
}
