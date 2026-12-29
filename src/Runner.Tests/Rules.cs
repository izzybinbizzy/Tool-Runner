// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
using System.Diagnostics;
using System.IO;
using System.Text.Json.Nodes;
using ToolRunner;
using ToolRunner.Steps;

namespace ToolRunner.Tests;

// Rules of the engine that a fault put into its code on purpose got past every other quick test: each is asked for here by itself
public static partial class Program
{
	// a record is unfinished for any one of its reasons: with one of them missed, the put-back or the undo is no longer on offer
	static void T_ARunIsUnfinishedForAnyOneReason()
	{
		Check(!new Journal { State = RunState.Finished }.Unfinished, "a finished run");
		Check(new Journal { State = RunState.Running }.Unfinished, "still on record as running");
		Check(new Journal { State = RunState.Failed, NeedsRestore = true }.Unfinished, "its profile is owed");
		Check(new Journal { State = RunState.Finished, Undoing = true }.Unfinished, "an undo of it was cut off");
	}

	// which later run keeps an earlier one from being undone: undoing under it would lay old lists or outputs over what it left
	static void T_OnlyALaterRunOnTheSameThingsKeepsAnUndoBack()
	{
		using var f = new FakeMo2();
		var snap = Path.Combine(f.Data, "first");
		Directory.CreateDirectory(Path.Combine(snap, "before"));
		var at = DateTime.Now.AddHours(-5);
		Journal Run(string a_setup, string a_profile, string a_built, string? a_moved = null, double a_later = 0, string? a_instance = null) => new() {
			SetupFile = a_setup, SetupName = a_setup, Profile = a_profile, Mo2Exe = f.Exe, Mo2Instance = a_instance ?? f.Instance, Built = [a_built], State = RunState.Finished,
			Started = at.AddHours(a_later), Ended = at.AddHours(a_later + 0.5), Folder = snap, BackupDir = snap,
			Parked = a_moved == null ? [] : [new ParkRecord { From = a_moved, To = snap, Replaced = true, IsFolder = true, Moved = true }],
		};
		var tool = Path.Combine(f.Root, "Tools", "DynDOLOD_Output");
		var first = Run("a.json", "One", "Out one", tool);
		Directory.CreateDirectory(first.SnapshotDir);
		File.WriteAllText(Path.Combine(first.SnapshotDir, "modlist.txt"), "+x");
		string? Why(Journal a_other) => RunUndo.WhyNot(first, [a_other, first]);
		Equal(null, RunUndo.WhyNot(first, [first]), "alone it can be undone");
		Equal(null, Why(Run("b.json", "Two", "Out two", null, 1)), "another setup, on another profile with other outputs");
		Equal(null, Why(Run("b.json", "Two", "Out two", tool + " 2", 1)), "nor one that moved another folder");
		Equal(null, Why(Run("a.json", "One", "Out one", tool, -1)), "nor an earlier run");
		foreach (var (what, later) in new[] {
			("the same setup", Run("a.json", "Two", "Out two", null, 1)),
			("the same tool folder", Run("b.json", "Two", "Out two", tool.ToUpperInvariant() + "\\", 1)),
			("the same profile", Run("b.json", "one", "Out two", null, 1)),
			("the same output", Run("b.json", "Two", "out ONE", null, 1)),
			("the same output, its portable instance not named", Run("b.json", "Two", "out ONE", null, 1, "")) }) {
			Check(Why(later)?.Contains("a later run", StringComparison.Ordinal) == true, what + " keeps it back: " + Why(later));
			later.Undone = true;
			Equal(null, Why(later), what + ", undone itself, does not");
		}
		Equal(null, Why(Run("b.json", "One", "Out one", null, 1, Path.Combine(f.Root, "Another MO2"))), "the same names in another Mod Organizer are other mods");
	}

	// a file kept after its whole mod was parked is left to that park; one kept before it, or beside a park that was taken back, is not
	static void T_AFilesFirstStateIsLeftOutOnlyUnderAReplacedMod()
	{
		static KeptFile File(string a_path, int a_seq) => new() { Path = a_path, Seq = a_seq, Settled = true };
		static ParkRecord Park(int a_seq, bool a_replaced = true) => new() { From = @"C:\mods\Out", Replaced = a_replaced, Seq = a_seq };
		var after = File(@"C:\mods\Out\a.dds", 5);
		Equal(0, RunUndo.FirstStates([after], [Park(3)]).Count, "kept after the park");
		Equal(1, RunUndo.FirstStates([after], [Park(7)]).Count, "kept before it");
		Equal(1, RunUndo.FirstStates([after], [Park(3, false)]).Count, "a park that was put back holds nothing of it");
		Equal(1, RunUndo.FirstStates([after], [Park(0)]).Count, "an older record's park, whose turn is not known");
		Equal(1, RunUndo.FirstStates([File(@"C:\mods\Out 2\a.dds", 5)], [Park(3)]).Count, "a mod whose name begins the same");
		Equal(5, RunUndo.FirstStates([after, File(@"C:\MODS\out\A.dds", 6)]).Single().Seq, "the first of two records of one file");
	}

	// plugins that go on together: each after the ones it needs, whatever else it needs
	static void T_PluginsGoOnAfterTheirMasters()
	{
		using var f = new FakeMo2();
		(string, string) Made(string a_name, params string[] a_masters)
		{
			var p = Path.Combine(f.Root, a_name);
			FakeMo2.Plugin(p, false, a_masters);
			return (a_name, p);
		}
		var c = Made("C.esp", "Skyrim.esm", "B.esp");
		var b = Made("B.esp", "Skyrim.esm", "a.ESP", "Not here.esm");
		var a = Made("A.esp", "Skyrim.esm");
		static string Names(List<(string Plugin, string Path)> a_l) => string.Join(" ", a_l.Select(p => p.Plugin));
		Equal("A.esp B.esp C.esp", Names(Profile.InPluginMasterOrder([c, b, a])), "a master that is not among them keeps nothing back");
		var x = Made("X.esp", "Y.esp");
		var y = Made("Y.esp", "X.esp");
		Equal("A.esp X.esp Y.esp", Names(Profile.InPluginMasterOrder([x, a, y])), "two that need each other keep their order");
		Equal("A.esp", Names(Profile.InPluginMasterOrder([Made("A.esp", "A.esp")])), "nor one that names itself");
	}

	// the plugin two ticked mods hold: unticked with one of them only when it is not asked to stay
	static void T_ASharedPluginStaysOnlyWhenAsked()
	{
		using var f = new FakeMo2();
		f.Mod("Copy of Old", ("Old.esp", false, []));
		var list = Path.Combine(f.ProfileDir, "modlist.txt");
		File.WriteAllText(list, File.ReadAllText(list).Replace("+Base Mod", "+Copy of Old\r\n+Base Mod", StringComparison.Ordinal));
		Equal(0, ProfileOf(f).DeactivatePlugins(["Replaced"], true).Count, "another ticked mod still holds it");
		Equal("Old.esp", string.Join(",", ProfileOf(f).DeactivatePlugins(["Replaced"])), "asked for by the mod alone it goes");
	}

	// a master in Mod Organizer's overwrite is in the game whatever is ticked
	static void T_AMasterInOverwriteKeepsItsDependentsOn()
	{
		using var f = new FakeMo2();
		Check(ProfileOf(f).Dependents(["Output A"]).Count > 0, "without it they go");
		FakeMo2.Plugin(Path.Combine(f.Overwrite, "OutA.esp"), false);
		Equal(0, ProfileOf(f).Dependents(["Output A"]).Count, "with it none does");
	}

	// the note of a switch under way goes once the switch stands: left behind, a later put-back read it as one that was cut off
	static void T_ASwitchLeavesNoNoteBehind()
	{
		using var f = new FakeMo2();
		var folder = Path.Combine(f.Data, "run");
		Directory.CreateDirectory(folder);
		var p = new Profile(Mo2Instance.Load(f.Exe, f.Instance), "Test", () => false) { OursFile = Path.Combine(folder, Profile.WatchFileName) };
		p.WatchForOthers();
		var before = p.OursNow();
		p.SetMods([], ["Replaced"]);
		Equal(Profile.WatchFileName, string.Join(",", Directory.GetFiles(folder).Select(Path.GetFileName)), "only what the run expects is on record");
		p.SetMods(["Replaced"], []);
		p.OursBack(before);
		Equal(Profile.WatchFileName, string.Join(",", Directory.GetFiles(folder).Select(Path.GetFileName)), "and after a step's own put-back");
		// a mod the player switched, switched over by the run: known until the list says it itself
		var list = Path.Combine(f.ProfileDir, "modlist.txt");
		File.WriteAllText(list, File.ReadAllText(list).Replace("+Base Mod", "-Base Mod", StringComparison.Ordinal));
		p.SetMods(["Base Mod"], []);
		Equal('-', p.ChangedByOthers()["Base Mod"], "the player had it off");
		p.OursBack(p.OursNow());
		Equal('-', p.ChangedByOthers()["Base Mod"], "still known after a step's put-back");
	}

	// An undo tells the player's own changes from the run's. A mod the run had off for its tools (it needs an output) and
	// back on at the end was named as switched by the player; and one the player did switch while the run went on was put back
	// with the lists, under a message that says it stays as they left it
	static void T_AnUndoKnowsWhoSwitchedWhat()
	{
		using var f = new FakeMo2();
		// a plugin Mod Organizer has no line for yet, in a mod that goes off with the output it needs
		FakeMo2.Plugin(Path.Combine(f.Mods, "Needs B", "Fresh.esp"), false, "OutB.esp");
		var player = false;
		StepRegistry.Replace(new FakeStep("synthesis", (ctx, s) => {
			WriteOutput(ctx, "synthesis", "Output B", "OutB.esp");
			if (player) {
				var list = Path.Combine(f.ProfileDir, "modlist.txt");
				File.WriteAllText(list, File.ReadAllText(list).Replace("+Base Mod", "-Base Mod", StringComparison.Ordinal));
			}
		}));
		f.WriteSetup(("synthesis", new JsonObject { ["output_mod"] = "Output B" }));
		var before = ProfileOf(f).Snapshot();
		var r = Runner.Run(new RunRequest(f.SetupFile, f.Data));
		Equal(RunState.Finished, r.State, r.Verdict);
		Check(ProfileOf(f).IsOn("Needs B"), "on again after the run");
		var back = Runner.Undo(Journal.Load(r.Folder!));
		Equal(RunState.Restored, back.State, back.Verdict);
		Check(!File.ReadAllText(Path.Combine(r.Folder!, "log.txt")).Contains("changed in Mod Organizer", StringComparison.Ordinal), "the player changed nothing");
		foreach (var (name, was) in before) {
			Check(was.AsSpan().SequenceEqual(File.ReadAllBytes(Path.Combine(f.ProfileDir, name))), name + " is byte for byte as before the run");
		}

		player = true;
		Thread.Sleep(1100);
		r = Runner.Run(new RunRequest(f.SetupFile, f.Data));
		Equal(RunState.Finished, r.State, r.Verdict);
		Check(!ProfileOf(f).IsOn("Base Mod"), "what they switched off meanwhile is off after the run");
		back = Runner.Undo(Journal.Load(r.Folder!));
		Equal(RunState.Restored, back.State, back.Verdict);
		Check(!ProfileOf(f).IsOn("Base Mod"), "and after the undo");
		Check(ProfileOf(f).IsOn("Needs B"), "the rest as before the run");
		var said = File.ReadAllLines(Path.Combine(r.Folder!, "log.txt")).Where(l => l.Contains("since this run began", StringComparison.Ordinal)).ToList();
		Check(said.Count == 1 && said[0].Contains("1 mod(s) were changed in Mod Organizer", StringComparison.Ordinal) && said[0].Contains("off Base Mod", StringComparison.Ordinal), "and that one alone is named: " + string.Join(" | ", said));
	}

	// An output mod the run made and never built into is out of the mod list for good: the saved list, which holds its line, is
	// laid back again by a put-back tried once more (the first one cut off) and by an undo
	static void T_AnOutputNeverBuiltLeavesNoLineBehind()
	{
		using var f = new FakeMo2();
		StepRegistry.Replace(new FakeStep("landscapefixer", (ctx, s) => WriteOutput(ctx, "landscapefixer", "Output A", "OutA.esp")));
		StepRegistry.Replace(new FakeStep("texgen", (ctx, s) => throw new InvalidOperationException("made to fail")));
		f.WriteSetup(("landscapefixer", new JsonObject { ["output_mod"] = "Output A" }), ("texgen", new JsonObject { ["output_mod"] = "Brand New" }));
		var before = f.Text("modlist.txt");
		var r = Runner.Run(new RunRequest(f.SetupFile, f.Data));
		Equal(RunState.Failed, r.State, r.Verdict);
		Equal(before, f.Text("modlist.txt"), "gone after the run");
		// as the record stands when a put-back ended a moment before it could say so
		var j = Journal.Load(r.Folder!);
		j.NeedsRestore = true;
		j.Save();
		var again = Runner.Restore(Journal.Load(r.Folder!));
		Equal(RunState.Restored, again.State, again.Verdict);
		Equal(before, f.Text("modlist.txt"), "gone after a second put-back");
		var back = Runner.Undo(Journal.Load(r.Folder!));
		Equal(RunState.Restored, back.State, back.Verdict);
		Equal(before, f.Text("modlist.txt"), "and after an undo");
	}

	// a step takes a rival's place for good only when it ends well: a fault after its tool's work brings the old output back, and
	// the rival stays on with it - it used to be left off too, and the player had neither
	static void T_ARivalGoesOffOnlyWithTheOutputThatReplacesIt()
	{
		foreach (var fails in new[] { true, false }) {
			using var f = new FakeMo2();
			StepRegistry.Replace(new FakeStep("landscapefixer", (ctx, s) => {
				WriteOutput(ctx, "landscapefixer", "Output A", "OutA.esp");
				if (fails) {
					throw new IOException("a file held after the tool's work");
				}
			}));
			f.WriteSetup(("landscapefixer", new JsonObject { ["output_mod"] = "Output A", ["replaces"] = new JsonArray("Replaced") }));
			var r = Runner.Run(new RunRequest(f.SetupFile, f.Data));
			Equal(fails ? RunState.Failed : RunState.Finished, r.State, r.Verdict);
			var p = ProfileOf(f);
			Equal(fails, p.IsOn("Replaced"), "the rival");
			Check(p.IsOn("Output A"), "the output is on either way");
			Equal(!fails, File.Exists(Path.Combine(f.Mods, "Output A", "new.txt")), "the new one only when the step ended well");
			var j = Journal.Load(r.Folder!);
			Equal(fails ? "" : "Replaced", string.Join(",", j.Retire), "and so on record");
		}
	}

	// a write cut off half way leaves its temp file: the put-back clears it, from the profile and from an output nothing was built into
	static void T_AWriteCutOffLeavesNothingBehind()
	{
		using var f = new FakeMo2();
		var ours = Environment.ProcessId;
		string Half(string a_dir, string a_name) => Path.Combine(a_dir, a_name);
		File.WriteAllText(Half(f.ProfileDir, ".modlist.txt.99999.7.tmp"), "half");
		File.WriteAllText(Half(f.ProfileDir, $".modlist.txt.{ours}.7.tmp"), "one being written now");
		File.WriteAllText(Half(f.ProfileDir, ".mine.tmp"), "the player's");
		// (a number Windows gave out again: an older process had this one's)
		File.WriteAllText(Half(f.ProfileDir, $".plugins.txt.{ours}.2.tmp"), "half");
		File.SetLastWriteTimeUtc(Half(f.ProfileDir, $".plugins.txt.{ours}.2.tmp"), DateTime.UtcNow.AddDays(-1));
		var p = ProfileOf(f);
		p.Restore(p.Snapshot());
		Equal($".mine.tmp .modlist.txt.{ours}.7.tmp", string.Join(" ", Directory.GetFiles(f.ProfileDir, "*.tmp").Select(Path.GetFileName).Order(StringComparer.Ordinal)), "only what is a cut-off write of ours goes");
		// cut off after its folder was made and before the first file was in it
		var made = Path.Combine(f.Mods, "Brand New");
		Directory.CreateDirectory(made);
		File.WriteAllText(Half(made, ".meta.ini.99999.3.tmp"), "[Gen");
		Check(p.TakeOutEmptyOutput("Brand New", Path.Combine(f.Backups, "run")) && !Directory.Exists(made), "that folder goes too");
		Directory.CreateDirectory(made);
		File.WriteAllText(Half(made, "theirs.txt"), "x");
		Check(!p.TakeOutEmptyOutput("Brand New", Path.Combine(f.Backups, "run")) && Directory.Exists(made), "one that holds something stays");
	}

	// A put-back cut off at any of its writes, and the next one cut off at any of its own: what the player switched during the
	// run is still set at the end (each cut-off is the plugin list held open or the record as a dead program left it)
	static void T_APutBackCutOffTwiceKeepsThePlayersSwitch()
	{
		using var f = new FakeMo2();
		var list = Path.Combine(f.ProfileDir, "modlist.txt");
		StepRegistry.Replace(new FakeStep("synthesis", (ctx, s) => {
			WriteOutput(ctx, "synthesis", "Output B", "OutB.esp");
			File.WriteAllText(list, File.ReadAllText(list).Replace("+Base Mod", "-Base Mod", StringComparison.Ordinal));
			throw new InvalidOperationException("cut off here");
		}));
		f.WriteSetup(("synthesis", new JsonObject { ["output_mod"] = "Output B" }));
		var before = File.ReadAllText(list);
		var r = Runner.Run(new RunRequest(f.SetupFile, f.Data));
		Equal(RunState.Failed, r.State, r.Verdict);
		var watch = Path.Combine(r.Folder!, Profile.WatchFileName);
		// as a put-back leaves things that ended right after it had set the player's switch again: theirs still on record, the
		// expectation as that switch
		void CutOff(string a_list, char a_expected)
		{
			var j = Journal.Load(r.Folder!);
			j.NeedsRestore = true;
			j.Theirs = new TheirsKept { At = DateTime.UtcNow, Mods = { ["Base Mod"] = '-' }, Marks = { ["BaseMod.esp"] = true } };
			j.Save();
			File.WriteAllText(list, a_list);
			var ours = JsonNode.Parse(File.ReadAllText(watch))!;
			ours["Base Mod"] = a_expected.ToString();
			File.WriteAllText(watch, ours.ToJsonString());
		}
		var theirs = File.ReadAllText(list);
		Check(theirs.Contains("-Base Mod", StringComparison.Ordinal), "off after the run");
		foreach (var (at, expected, what) in new[] { (theirs, '-', "after it was set again"), (theirs, '+', "before the lists went back"), (before, '+', "after the lists went back") }) {
			CutOff(at, expected);
			var o = Runner.Restore(Journal.Load(r.Folder!));
			Equal(RunState.Restored, o.State, o.Verdict);
			Check(!ProfileOf(f).IsOn("Base Mod"), "cut off " + what);
			Check(ProfileOf(f).IsOn("Needs B"), "and the rest as before the run");
		}
		// ... and one stopped between the mod list and the plugin list (another program holds that one), after an earlier one had set
		// the switch again and was cut off: the mod list says "on" by then, and that is the put-back's own word, not the player's
		CutOff(theirs, '-');
		using (new FileStream(Path.Combine(f.ProfileDir, "plugins.txt"), FileMode.Open, FileAccess.Read, FileShare.Read)) {
			Equal(RunState.Failed, Runner.Restore(Journal.Load(r.Folder!)).State, "stopped at the plugin list");
		}
		Check(ProfileOf(f).IsOn("Base Mod"), "(the mod list had gone back by then)");
		Equal(RunState.Restored, Runner.Restore(Journal.Load(r.Folder!)).State, "put back once it is free");
		Check(!ProfileOf(f).IsOn("Base Mod"), "the player's switch is still theirs");
		// switched on again by the player since the put-back that set it: that is newer, and stands
		CutOff(theirs.Replace("-Base Mod", "+Base Mod", StringComparison.Ordinal), '-');
		Equal(RunState.Restored, Runner.Restore(Journal.Load(r.Folder!)).State, "put back once more");
		Check(ProfileOf(f).IsOn("Base Mod"), "a change made since wins");
	}

	// a data folder that takes no write (a full disk): the start is refused in words, and nothing of it is left on record
	static void T_AStartThatCannotWriteItsRecordIsRefusedInWords()
	{
		using var f = new FakeMo2();
		StepRegistry.Replace(new FakeStep("synthesis", (ctx, s) => { }));
		f.WriteSetup(("synthesis", new JsonObject()));
		// (a file stands where the runs' folder goes)
		var runs = Runner.RunsDir(f.Data);
		File.WriteAllText(runs, "x");
		var before = f.Text("modlist.txt");
		var r = Runner.Run(new RunRequest(f.SetupFile, f.Data));
		Equal(RunState.Failed, r.State, "refused");
		Check(r.Folder == null && r.Verdict.StartsWith("not started: the run's folder could not be written", StringComparison.Ordinal), r.Verdict);
		Check(RunnerErrors.Find(r.Verdict)?.Code == "TR-115", "with what to do about it");
		Equal(before, f.Text("modlist.txt"), "nothing was changed");
		// what the window says when the engine could not even write that
		Check(ToolRunner.App.MainViewModel.NoReason(4096, @"D:\Data\Runs").Contains(@"(D:\) is full", StringComparison.Ordinal), "a full disk is named");
		Check(ToolRunner.App.MainViewModel.NoReason(null, @"D:\Data\Runs").Contains("gave no reason", StringComparison.Ordinal) &&
			ToolRunner.App.MainViewModel.NoReason(1L << 40, @"D:\Data\Runs").Contains("gave no reason", StringComparison.Ordinal), "and none that has room, or that is not known");
	}

	// A put-back whose lists went back while its own note of them could not be written (another program held it), and which then
	// stopped: at the next try the note still says what the run had switched off. Nothing of that is the player's
	static void T_APutBackStoppedHalfWayBlamesNobody()
	{
		using var f = new FakeMo2();
		FakeMo2.Plugin(Path.Combine(f.Mods, "Needs B", "Fresh.esp"), false, "OutB.esp");
		StepRegistry.Replace(new FakeStep("synthesis", (ctx, s) => throw new InvalidOperationException("made to fail")));
		f.WriteSetup(("synthesis", new JsonObject { ["output_mod"] = "Output B" }));
		var before = ProfileOf(f).Snapshot();
		var r = Runner.Run(new RunRequest(f.SetupFile, f.Data));
		Equal(RunState.Failed, r.State, r.Verdict);
		var j = Journal.Load(r.Folder!);
		j.NeedsRestore = true;
		j.Save();
		var watch = Path.Combine(r.Folder!, Profile.WatchFileName);
		var note = JsonNode.Parse(File.ReadAllText(watch))!;
		note["Needs B"] = "-";
		File.WriteAllText(watch, note.ToJsonString());
		var again = Runner.Restore(Journal.Load(r.Folder!));
		Equal(RunState.Restored, again.State, again.Verdict);
		Check(!File.ReadAllText(Path.Combine(r.Folder!, "log.txt")).Contains("changed in Mod Organizer", StringComparison.Ordinal), "the player changed nothing");
		foreach (var (name, was) in before) {
			Check(was.AsSpan().SequenceEqual(File.ReadAllBytes(Path.Combine(f.ProfileDir, name))), name + " is byte for byte as before the run");
		}
	}

	// A setup from a stranger, with every kind of value that could lead somewhere on this PC in every setting a step reads: what is
	// brought in names no program, no folder and no command, and starts nothing but the Mod Organizer the player picked
	static void T_AHostileSetupIsBroughtInHarmless()
	{
		using var f = new FakeMo2();
		string[] bad = [@"C:\Windows\System32\cmd.exe", "cmd.exe", "evil.BAT ", @"\\server\share\x.exe", @"\Users\Public\Documents", "/Users/Public/x", "C:evil", @"..\..\evil", @"tools\..\..\x", @"%APPDATA%\x", @"~\x",
			@"-o:""\Users\Public""", @"--out=C:\x", "file:///C:/x"];
		string[] keys = ["exe", "fasterngio_exe", "exe_path", "output_dir", "reads", "dyndolod", "preset", "args", "tool_folder", "anything", "tools"];
		var outDir = Path.Combine(f.Root, "in");
		Directory.CreateDirectory(outDir);
		foreach (var value in bad) {
			var steps = new JsonArray();
			foreach (var key in StepCatalog.DefaultOrder.Append("addon:evil").Append("made up")) {
				var settings = new JsonObject { ["sha"] = "0", };
				// (a program's bare name in a list starts nothing: no step reads one there)
				if (SetupShare.HoldsPath(value)) {
					settings["inner"] = new JsonObject { ["deep"] = new JsonArray(value, new JsonObject { ["x"] = value }) };
				}
				foreach (var k in keys) {
					settings[k] = value;
				}
				steps.Add(new JsonObject { ["step"] = key, ["on"] = true, ["settings"] = settings });
			}
			var root = new JsonObject { ["schema"] = 2, ["name"] = "Shared", ["mo2"] = new JsonObject { ["exe"] = value, ["instance"] = value, ["profile"] = "P" }, ["steps"] = steps,
				["beforeRun"] = new JsonArray("cmd /c evil"), ["afterRun"] = "cmd /c evil", ["scratch"] = value, ["backups"] = value, [AddOns.NoAskSetting] = true, [Setup.AiSetting] = true };
			var file = Path.Combine(f.Root, "shared.json");
			File.WriteAllText(file, root.ToJsonString());
			var got = SetupShare.BringIn(file, null, outDir, true, f.Data, new SetupShare.ForProfile(f.Exe, f.Instance, "Test"));
			Check(got.File != null, string.Join(" | ", got.Lines));
			var s = Setup.Load(got.File!);
			Equal("Mod Organizer: " + f.Exe, string.Join(" | ", s.Starts()), value + ": all it starts");
			var text = File.ReadAllText(got.File!);
			Check(!s.Steps.Any(x => x.Settings.ToJsonString().Contains(JsonValue.Create(value)!.ToJsonString().Trim('"'), StringComparison.OrdinalIgnoreCase)), value + ": gone from every step");
			Check(!text.Replace("addon:evil", "", StringComparison.Ordinal).Contains("evil", StringComparison.OrdinalIgnoreCase), "no command: " + value);
			Check(!text.Contains(AddOns.NoAskSetting, StringComparison.Ordinal) && !text.Contains(Setup.AiSetting, StringComparison.Ordinal) && !s.Steps.Any(x => x.Key.StartsWith(AddOns.KeyPrefix, StringComparison.Ordinal) && x.Settings.ContainsKey("sha")), "no leave given to anything");
		}
		// and nothing honest is taken for a path
		foreach (var fine in new[] { "--autostart", "/start /quiet", "-t:5", "after:PGPatcher.esp", "https://a.b/c/d", "Tamriel", "a/b", "10:30", "... and more", "{output} - {profile}", "Half-Life 2: Lost" }) {
			Check(!SetupShare.HoldsPath(fine), "no path: " + fine);
		}
		// a folder a step empties or moves away has to be a whole path, whoever wrote the setup
		var reads = f.WriteSetup(("acmos", new JsonObject { ["reads"] = @"\Users\Public\Documents", ["then_move_to_mod"] = "X" }));
		Check(reads.Problems().Any(p => p.Contains(StepCatalog.Name("acmos") + " reads", StringComparison.Ordinal)), "ACMOS's folder too: " + string.Join(" | ", reads.Problems()));
	}

	sealed class NoLookStep(Exception a_why) : IStep
	{
		public string Key => "synthesis";
		public void Run(RunContext a_ctx, StepSettings a_s) => throw new InvalidOperationException("never run");
		public IEnumerable<Issue> Check(CheckContext a_c, StepSettings a_s) => throw a_why;
	}

	// what a check cannot look at stops the start: a run begun on it would stop later, with the tools' outputs switched off
	static void T_ACheckThatCannotLookStopsTheStart()
	{
		using var f = new FakeMo2();
		f.WriteSetup(("synthesis", new JsonObject()));
		foreach (var (why, says) in new (Exception, string)[] { (new IOException("held"), "could not read a file: held"), (new UnauthorizedAccessException("no"), "could not read a file: no"),
			(new InvalidOperationException("a text"), "a setting of the wrong kind: a text") }) {
			StepRegistry.Replace(new NoLookStep(why));
			var found = Preflight.Run(Setup.Load(f.SetupFile), Mo2Instance.Load(f.Exe, f.Instance), ["synthesis"]).Where(i => i.Step == "synthesis").ToList();
			Check(found.Any(i => i.Blocking && i.Text.Contains(says, StringComparison.Ordinal)), says + " | " + string.Join(" | ", found.Select(i => i.Text)));
			Equal(RunState.Failed, Runner.Run(new RunRequest(f.SetupFile, f.Data)).State, "and no run starts on it");
		}
		Check(ProfileOf(f).IsOn("Output A"), "the profile was not touched");
	}

	// Mod Organizer in the middle of a download is not closed under it: the start is refused until it is done
	static void T_ADownloadUnderWayStopsTheStart()
	{
		using var f = new FakeMo2();
		StepRegistry.Replace(new FakeStep("synthesis", (ctx, s) => { }));
		f.WriteSetup(("synthesis", new JsonObject()));
		var mo2 = Mo2Instance.Load(f.Exe, f.Instance);
		Directory.CreateDirectory(mo2.DownloadsDir);
		List<Issue> Look() => Preflight.Run(Setup.Load(f.SetupFile), mo2, ["synthesis"]).Where(i => i.Text.Contains("downloading", StringComparison.Ordinal)).ToList();
		Equal(0, Look().Count, "none under way");
		File.WriteAllText(Path.Combine(mo2.DownloadsDir, "A mod.7z.unfinished"), "half");
		Check(Look() is [{ Blocking: true } only] && only.Text.Contains("A mod", StringComparison.Ordinal), "named, and nothing starts: " + string.Join(" | ", Look().Select(i => i.Text)));
	}

	// what a run built is named in its summary as it stands now: on, still to be switched on, or set aside again
	static void T_TheSummaryNamesWhatWasBuilt()
	{
		Journal Of(Action<Journal> a_more)
		{
			var j = new Journal { State = RunState.Finished, Started = DateTime.Now.AddHours(-1), Ended = DateTime.Now, Built = ["Out A"], Steps = [new StepRecord { Key = "texgen", Name = "TexGen", State = StepState.Done }] };
			a_more(j);
			return j;
		}
		string? Row(Journal a_j) => RunSummary.Of(a_j).Rows.Where(r => r.Label.StartsWith("New output", StringComparison.Ordinal)).Select(r => r.ToString()).SingleOrDefault();
		Equal("New output: Out A - on in Mod Organizer", Row(Of(_ => { })), "a finished run");
		Equal("New outputs: Out A, Out B - on in Mod Organizer", Row(Of(j => j.Built.Add("Out B"))), "two of them");
		Equal("New output: Out A - built; switched on once the profile is put back", Row(Of(j => j.NeedsRestore = true)), "its profile still owed");
		Equal(null, Row(Of(j => (j.Undone, j.State) = (true, RunState.Restored))), "a run that was undone has none");
	}

	// packing the old outputs at the end wants room for them once more - unless the setup packs nothing
	static void T_TheForecastWantsNoRoomForAPackThatIsOff()
	{
		using var f = new FakeMo2();
		var setup = f.WriteSetup(("synthesis", new JsonObject { ["output_mod"] = "Output A" }));
		var mo2 = Mo2Instance.Load(f.Exe, f.Instance);
		const long gb = 1L << 30;
		(long Needs, long Wants) Room()
		{
			var d = DiskForecast.Build(setup, mo2, setup.EnabledSteps, new DiskForecast.Probes(_ => "X", _ => 100 * gb, d => d.Equals(mo2.ModDir("Output A"), StringComparison.OrdinalIgnoreCase) ? 5 * gb : 0)).Disks.Single();
			return (d.Needs, d.Wants);
		}
		var packed = Room();
		Equal(packed.Needs + 5 * gb, packed.Wants, "packed");
		setup.Root["zipBackups"] = false;
		Equal((packed.Needs, packed.Needs), Room(), "kept as a folder");
	}

	// a download the player paused, or that Mod Organizer was closed on long ago, holds no start up; one it is writing does, also
	// when its record still says it was paused once
	static void T_APausedDownloadHoldsNothingUp()
	{
		var d = Path.Combine(Path.GetTempPath(), "Tool Runner tests", "dl " + Guid.NewGuid().ToString("N")[..8]);
		Directory.CreateDirectory(d);
		try {
			var stub = Path.Combine(d, "A mod.7z.unfinished");
			List<string> Going() => Mo2Control.Downloads(d).Active;
			File.WriteAllText(stub, "half");
			Equal(1, Going().Count, "written a moment ago, nothing said of a pause");
			File.WriteAllText(stub + ".meta", "[General]\r\nmodID=1\r\npaused=true\r\nremoved=false\r\n");
			Equal(0, Going().Count, "paused a moment ago: the start goes on at once");
			using (new FileStream(stub, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite)) {
				Equal(1, Going().Count, "taken up again: Mod Organizer has it open to write");
			}
			File.WriteAllText(stub + ".meta", "[General]\r\npaused=false\r\n");
			Equal(1, Going().Count, "not paused");
			File.SetLastWriteTimeUtc(stub, DateTime.UtcNow.AddDays(-30));
			Equal(0, Going().Count, "a month old: nobody is writing it");
		} finally {
			Directory.Delete(d, true);
		}
	}

	// a setup file damaged by hand comes back from the newest copy that reads, and the damaged one is kept too
	static void T_ADamagedSetupComesBackFromItsNewestCopy()
	{
		using var f = new FakeMo2();
		var setup = f.WriteSetup(("synthesis", new JsonObject()));
		var copies = Path.Combine(f.Data, "Setup backups");
		Equal(null, Setup.NewestCopyThatReads(f.SetupFile, copies), "no copy yet");
		string With(int a_keep)
		{
			setup.Root["keepBackups"] = a_keep;
			return setup.Root.ToJsonString();
		}
		for (var i = 1; i <= 3; ++i) {
			Equal(null, Setup.WriteKeepingACopy(f.SetupFile, With(i), copies, new DateTime(2026, 10, i, 20, 0, 0)), "saved");
		}
		// another setup's copies, and one of this setup's that is damaged itself and newer than the good ones
		File.WriteAllText(Path.Combine(copies, "Test 2 2026-12-01 10-00-00.json"), With(99));
		File.WriteAllText(Path.Combine(copies, "Test 2026-12-01 10-00-00.json"), "{ half");
		File.WriteAllText(f.SetupFile, "{ \"steps\": [ ");
		Throws<System.Text.Json.JsonException>(() => Setup.Load(f.SetupFile), "it is damaged");
		var copy = Setup.NewestCopyThatReads(f.SetupFile, copies)!.Value;
		Equal(new DateTime(2026, 10, 3, 20, 0, 0), copy.At, "the newest that reads: the file as it stood before the last save");
		Equal(null, Setup.WriteKeepingACopy(f.SetupFile, copy.Text, copies), "brought back");
		Equal(2, Setup.Int(Setup.Load(f.SetupFile).Root, "keepBackups"), "and it is that one");
		Check(Directory.GetFiles(copies).Any(c => File.ReadAllText(c) == "{ \"steps\": [ "), "the damaged file is kept with the copies");
	}

	// The disk takes no write to the run's record while an old output goes back (it is full), and the put-back is pressed again
	// once it does: the output is in its mod. It used to be moved out again as "half-written", and the mod left empty under a
	// verdict that said everything was as before
	static void T_AnOutputGoesBackOnceThoughItsRecordCouldNotSaySo()
	{
		using var f = new FakeMo2();
		var mod = Path.Combine(f.Mods, "Output A");
		File.WriteAllText(Path.Combine(mod, "the old one.txt"), "old");
		StepRegistry.Replace(new FakeStep("landscapefixer", (ctx, s) => {
			StepKit.ParkMod(ctx, "landscapefixer", "Output A");
			File.WriteAllText(Path.Combine(mod, "half.txt"), "half");
			throw new InvalidOperationException("made to fail");
		}));
		f.WriteSetup(("landscapefixer", new JsonObject { ["output_mod"] = "Output A" }));
		var r = Runner.Run(new RunRequest(f.SetupFile, f.Data));
		// the record as it stood before anything went back, and the files as they stood then
		var j = Journal.Load(r.Folder!);
		var park = j.Parked.Single(p => p.Mod == "Output A");
		(park.PutBack, park.Returning, j.NeedsRestore) = (false, false, true);
		j.Save();
		Directory.CreateDirectory(park.To);
		foreach (var name in new[] { "OutA.esp", "the old one.txt" }) {
			File.Move(Path.Combine(mod, name), Path.Combine(park.To, name));
		}
		File.WriteAllText(Path.Combine(mod, "half.txt"), "half");
		using (new FileStream(j.File, FileMode.Open, FileAccess.Read, FileShare.Read)) {
			Runner.Restore(Journal.Load(r.Folder!));
			Check(File.Exists(Path.Combine(mod, "the old one.txt")), "it goes back though the record cannot say so");
		}
		Check(!Journal.Load(r.Folder!).Parked.Single(p => p.Mod == "Output A").PutBack, "(the record on disk is the old one)");
		var again = Runner.Restore(Journal.Load(r.Folder!));
		Equal(RunState.Restored, again.State, again.Verdict);
		Equal("OutA.esp,meta.ini,the old one.txt", string.Join(",", Directory.GetFiles(mod).Select(Path.GetFileName).Order(StringComparer.Ordinal)), "and it is still there after the next put-back, the half-written one out");
		Check(Journal.Load(r.Folder!).Parked.Single(p => p.Mod == "Output A").PutBack && !Directory.Exists(park.To + " (going back)"), "on record now, and nothing is left of the note");
	}

	// the PC switched off in the middle of a rename: at the next start the tools' settings, the runs and the kept copies are the
	// renamed setup's, whichever move was the last one made
	static void T_ACutOffRenameIsFinished()
	{
		foreach (var at in new[] { "before", "file", "folder", "names", "taken" }) {
			using var f = new FakeMo2();
			var setup = f.WriteSetup(("synthesis", new JsonObject()));
			var (from, to, runs) = (f.SetupFile, Path.Combine(Path.GetDirectoryName(f.SetupFile)!, "After.json"), Runner.RunsDir(f.Data));
			var live = Path.Combine(f.Root, "tool.ini");
			File.WriteAllText(live, "set up");
			ToolSettings.Keep(setup, "synthesis", "Synthesis", [live]);
			var run = Path.Combine(runs, "2026-11-02 21-00-00 Test");
			Directory.CreateDirectory(run);
			new Journal { Folder = run, SetupFile = from, SetupName = "Test", State = RunState.Finished }.Save();
			var copies = Path.Combine(f.Data, "Setup backups");
			Setup.WriteKeepingACopy(from, File.ReadAllText(from), copies);
			var note = Path.Combine(runs, "rename under way.json");
			File.WriteAllText(note, new JsonObject { ["From"] = from, ["To"] = to }.ToJsonString());
			var (own, next) = (ToolSettings.SetupConfigs(from), ToolSettings.SetupConfigs(to));
			if (at != "before") {
				File.Move(from, to);
			}
			if (at is "folder" or "names") {
				Directory.Move(own, next);
			}
			if (at == "names") {
				File.WriteAllText(to, File.ReadAllText(to).Replace("\"Test\",", "\"After\",", StringComparison.Ordinal));
			}
			if (at == "taken") {
				// a new setup under the old name since: what stands under that name is that one's
				File.Copy(to, from);
			}
			SetupFiles.FinishRename(runs);
			Check(!File.Exists(note), at + ": the note is gone");
			var mine = at is "before" or "taken" ? from : to;
			Equal("Synthesis", ToolSettings.Load(Setup.Load(mine), "synthesis")?.Tool, at + ": its tools' settings");
			Check(Files.SamePath(Journal.Load(run).SetupFile, mine), at + ": its run");
			Check(Setup.NewestCopyThatReads(mine, copies) != null, at + ": its copies");
			Equal(at is "before" or "taken" ? "Test" : "After", Setup.Load(mine).Name, at + ": its own name");
			SetupFiles.FinishRename(runs);
		}
		// a whole rename takes the copies along and leaves no note
		using var g = new FakeMo2();
		g.WriteSetup(("synthesis", new JsonObject()));
		var kept = Path.Combine(g.Data, "Setup backups");
		Setup.WriteKeepingACopy(g.SetupFile, File.ReadAllText(g.SetupFile), kept);
		var done = SetupFiles.Rename(g.SetupFile, "Other", Runner.RunsDir(g.Data));
		Check(Setup.NewestCopyThatReads(done.File, kept) != null && !File.Exists(Path.Combine(Runner.RunsDir(g.Data), "rename under way.json")), "a rename that ended");
	}

	// a command before a run took something, and the run was cut off: the put-back names the command that gives it back, once -
	// and never runs it (it may just as well switch the PC off)
	static void T_ACutOffRunNamesTheCommandItStillOwes()
	{
		using var f = new FakeMo2();
		StepRegistry.Replace(new FakeStep("synthesis", (ctx, s) => {
			Check(Journal.Load(ctx.Journal.Folder).CommandsOwed.Count == 1, "on record while the run goes");
			WriteOutput(ctx, "synthesis", "Output B", "OutB.esp");
		}));
		var setup = f.WriteSetup(("synthesis", new JsonObject { ["output_mod"] = "Output B" }));
		var mark = Path.Combine(f.Root, "after ran.txt");
		var cmd = Path.Combine(Environment.SystemDirectory, "cmd.exe");
		setup.Root["beforeRun"] = new JsonArray($"\"{cmd}\" /c exit 0");
		setup.Root["afterRun"] = new JsonArray($"\"{cmd}\" /c echo x> \"{mark}\"");
		setup.Save();
		var r = Runner.Run(new RunRequest(f.SetupFile, f.Data));
		Equal(RunState.Finished, r.State, r.Verdict);
		var j = Journal.Load(r.Folder!);
		Equal(0, j.CommandsOwed.Count, "a run that ended owes none");
		// the record as a run leaves it that was cut off
		File.Delete(mark);
		(j.State, j.NeedsRestore, j.CommandsOwed) = (RunState.Running, true, [.. setup.AfterRun]);
		j.Save();
		var back = Runner.Restore(Journal.Load(r.Folder!));
		Equal(RunState.Restored, back.State, back.Verdict);
		Check(back.Verdict.Contains("after ran.txt", StringComparison.Ordinal) && Journal.Load(r.Folder!).Notes.Any(n => n.Contains("after ran.txt", StringComparison.Ordinal)), "named: " + back.Verdict);
		Check(!File.Exists(mark), "never run by the put-back");
		Equal(0, Journal.Load(r.Folder!).CommandsOwed.Count, "and said once");
	}

	// a settings file the player locked (read-only): whatever took the mark off - the tool, a run cut off in the middle of a
	// write - it goes back locked, with what it held and its own date; one that was not locked is not locked by it
	static void T_AKeptFileGoesBackWithItsReadOnlyMark()
	{
		using var f = new FakeMo2();
		f.WriteSetup(("synthesis", []));
		var ctx = StepContext(f, "synthesis");
		using var log = ctx.Log;
		var at = new DateTime(2020, 5, 5, 0, 0, 0, DateTimeKind.Utc);
		foreach (var locked in new[] { true, false }) {
			var ini = Path.Combine(f.Root, locked ? "locked.ini" : "open.ini");
			File.WriteAllText(ini, "theirs");
			File.SetLastWriteTimeUtc(ini, at);
			File.SetAttributes(ini, locked ? FileAttributes.ReadOnly : FileAttributes.Normal);
			StepKit.KeepFile(ctx, ini);
			File.SetAttributes(ini, FileAttributes.Normal);
			File.WriteAllText(ini, "the run's");
			// (as a put-back after a crash has it: from the record on disk)
			Equal(locked, Journal.Load(ctx.Journal.Folder).Kept.Single(k => k.Path == ini).ReadOnly, "on record");
			Equal(0, StepKit.PutFilesBack(ctx, ini).Count, "put back");
			Equal("theirs", File.ReadAllText(ini), "what it held");
			Equal(at, File.GetLastWriteTimeUtc(ini), "its date");
			Equal(locked, File.GetAttributes(ini).HasFlag(FileAttributes.ReadOnly), "its mark");
			File.SetAttributes(ini, FileAttributes.Normal);
		}
	}

	// A tool that is over in a moment - a modder's small patcher - is seen, held and judged by its exit code. Looked for twice
	// a second it was missed, and a run waited three minutes for a program that had done its work long before
	static void T_AToolThatIsOverInAMomentIsSeen()
	{
		using var f = new FakeMo2();
		// (Windows' own command processor stands in for Mod Organizer: what counts is that a process of that path starts the tool)
		var system = Environment.SystemDirectory;
		File.Copy(Path.Combine(system, "cmd.exe"), f.Exe, true);
		var image = $"moment{Guid.NewGuid().ToString("N")[..8]}.exe";
		var tool = Path.Combine(f.Root, "tool", image);
		Directory.CreateDirectory(Path.GetDirectoryName(tool)!);
		File.Copy(Path.Combine(system, "cmd.exe"), tool);
		var started = new List<Process>();
		// (over in some hundredths of a second, as a small patcher is that the real Mod Organizer starts: it hooks a program
		// before it runs. Straight from this stand-in one that only ends lives a few thousandths, which nothing could see)
		var says = "ping -n 1 127.0.0.1 > nul & exit 7";
		// (written once the tool is over: how long that takes is the PC's affair, half a minute on one that works at its limit.
		// What the run is held to begins then)
		var over = Path.Combine(Path.GetDirectoryName(tool)!, "over.txt");
		var since = Stopwatch.StartNew();
		using var log = new RunLog(Path.Combine(f.Data, "in a moment"));
		string Kept() => " " + string.Join(" | ", Directory.GetFiles(Path.GetDirectoryName(log.TextPath)!, "* did not start.txt").SelectMany(File.ReadAllLines).Where(l => l.Trim() != ""));
		var control = new Mo2Control(Mo2Instance.Load(f.Exe, f.Instance), "Test", log) {
			RunningProbe = () => true, ReadyProbe = () => new(true, true, TimeSpan.Zero, null),
			Launch = (_, _) => {
				if (says == "") {
					return Environment.ProcessId;
				}
				File.Delete(over);
				// (the last request's is gone: with two open, a request goes to the first)
				started.ForEach(was => Procs.End(was));
				var p = Process.Start(new ProcessStartInfo(f.Exe) { Arguments = $"/d /c .\\{image} /d /c \"{says}\" & echo x>over.txt & ping -n 90 127.0.0.1 > nul", UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Path.GetDirectoryName(tool)! })!;
				started.Add(p);
				// (whoever asked is busy with something else while it comes and goes)
				Soon(() => File.Exists(over) ? "" : null, "the tool comes and goes");
				since.Restart();
				return p.Id;
			},
		};
		var (quiet, hold) = (Mo2Control.ReadyQuiet, Glimpses.Hold);
		try {
			Mo2Control.ReadyQuiet = TimeSpan.Zero;
			using (var p = control.RunThrough(tool, image, null, () => false, null, true, default)) {
				Check(p != null && p.WaitForExit(300_000), "it is handed back, whether it has ended by then or is about to");
				Equal(7, p!.ExitCode, "with its exit code");
			}
			Check(InTime(since.Elapsed, TimeSpan.FromMinutes(1)), $"within moments, never after the three minutes a start is given: {since.Elapsed}");
			// seen, and gone again before it could be held: it came and went, and that is said at once too
			Glimpses.Hold = _ => null;
			Equal<Process?>(null, control.RunThrough(tool, image, null, () => false, null, true, default), "there is no exit code of it to be had");
			Check(InTime(since.Elapsed, TimeSpan.FromMinutes(1)), $"within moments: {since.Elapsed}");
			var ended = Thrown<StepFailedException>(() => control.RunExecutable(tool, image, null, default).Dispose(), "where it was to stay open");
			Check(ended.Message.Contains("started and ended at once", StringComparison.Ordinal), ended.Message);
			Check(InTime(since.Elapsed, TimeSpan.FromMinutes(1)), $"this one too: {since.Elapsed}");
			Glimpses.Hold = hold;
			// Mod Organizer gone (crashed) right after it started the tool: the tool is still the one it started. Also while it stands in the
			// list of what runs a moment more, ended
			foreach (var listed in new[] { false, true }) {
				using var open = Process.Start(new ProcessStartInfo(f.Exe) { ArgumentList = { "/d", "/q", "/k" }, UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, WorkingDirectory = Path.GetDirectoryName(tool)! })!;
				started.Add(Process.GetProcessById(open.Id));
				File.Delete(Path.Combine(Path.GetDirectoryName(tool)!, "runs.txt"));
				var through = new Mo2Control(Mo2Instance.Load(f.Exe, f.Instance), "Test", log) {
					RunningProbe = () => true, ReadyProbe = () => new(true, true, TimeSpan.Zero, null), TheirsProbe = listed ? () => [open.Id] : null, AllowCloseTheirs = true,
					Launch = (_, _) => {
						// (it is gone before the first look is made, and not before the tool runs: one whose starter ends while Windows
						// is still making it ends with it)
						var runs = Path.Combine(Path.GetDirectoryName(tool)!, "runs.txt");
						open.StandardInput.WriteLine($".\\{image} /d /c \"echo x>runs.txt & ping -n 90 127.0.0.1 > nul\"");
						Soon(() => File.Exists(runs) ? "" : null, "the tool runs");
						open.Kill();
						open.WaitForExit();
						return Environment.ProcessId;
					},
				};
				try {
					// (a real one has stood open for seconds; under Wine this one's path cannot be read in its first moments)
					Soon(() => through.Pids().Contains(open.Id) ? "" : null, "the stand-in is known");
					using var p = through.RunExecutable("Tool", image, null, default, TimeSpan.FromMinutes(5));
					Check(open.HasExited && !p.HasExited, $"what started it has ended (still listed: {listed}), and it is the tool all the same");
					Procs.End(p);
				} catch (StepFailedException e) {
					Check(false, $"still listed: {listed}, the one asked was {open.Id}: {e.Message}{Kept()}");
				} finally {
					through.ReleaseOwned();
				}
			}
			// not one look saw it: its work tells
			says = "";
			Equal<Process?>(null, control.RunThrough(tool, image, null, () => true, null, true, default), "it came and went, and its work is there");
			var none = Thrown<StepFailedException>(() => control.RunThrough(tool, image, null, () => false, TimeSpan.FromSeconds(1), true, default)?.Dispose(), "one that never came");
			Check(none.Message.Contains("did not start within", StringComparison.Ordinal), none.Message);
		} finally {
			(Mo2Control.ReadyQuiet, Glimpses.Hold) = (quiet, hold);
			control.ReleaseOwned();
			foreach (var p in started) {
				Procs.End(p);
				p.Dispose();
			}
		}
	}

	// What the watch for a tool tells as new: nothing that ran before it began, under whatever number (Windows leaves a program the number of a
	// parent long gone, and Mod Organizer's second copy can get that one); one without a name only once it has one, or is gone;
	// and a number that was given back and is another program's now
	static void T_TheWatchForAToolTellsNewFromOld()
	{
		var list = Glimpses.List;
		var hold = Glimpses.Hold;
		var there = new List<(int Pid, int Parent, string Image)> { (10, 1, "one.exe"), (20, 99, "old.exe") };
		var looks = 0;
		try {
			Glimpses.Hold = _ => null;
			Glimpses.List = (image, parents, all) => {
				var now = Volatile.Read(ref there);
				all.UnionWith(now.Select(p => p.Pid));
				Interlocked.Increment(ref looks);
				return [.. now.Where(p => Procs.SameImage(p.Image, image) || parents.Contains(p.Parent))];
			};
			using var watch = new Glimpses("tool.exe", [5]);
			// what the watch tells once it has looked at a_now
			string After(params (int Pid, int Parent, string Image)[] a_now)
			{
				Volatile.Write(ref there, [.. a_now]);
				var from = Volatile.Read(ref looks);
				Soon(() => Volatile.Read(ref looks) > from + 2 ? "" : null, "it has looked");
				var told = new List<string>();
				while (watch.Next(out var one)) {
					told.Add($"{one.Pid} {one.Parent} {one.Image}".Trim());
				}
				return string.Join(", ", told);
			}
			watch.Under([99]);
			Equal("", After((10, 1, "one.exe"), (20, 99, "old.exe")), "one that ran before is not what the new 99 started");
			Equal("", After((10, 1, "one.exe"), (20, 99, "old.exe"), (30, 99, "")), "one that has no name yet: not told, and not forgotten");
			Equal("30 99 tool.exe", After((10, 1, "one.exe"), (20, 99, "old.exe"), (30, 99, "tool.exe"), (40, 99, "")), "told once it has its name");
			Equal("40 99", After((10, 1, "one.exe"), (20, 99, "old.exe"), (30, 99, "tool.exe")), "gone before it had one: that is told too");
			Equal("", After((20, 99, "old.exe"), (30, 99, "tool.exe")), "nothing new");
			Equal("10 99 next.exe", After((10, 99, "next.exe"), (20, 99, "old.exe"), (30, 99, "tool.exe")), "a number given back and taken by a new one");
			Equal("", After(), "a look that has no list says nothing");
			Equal("", After((10, 99, "next.exe"), (20, 99, "old.exe"), (30, 99, "tool.exe")), "and forgets nobody");
		} finally {
			(Glimpses.List, Glimpses.Hold) = (list, hold);
		}
		// the same of real ones: this program is older than one it starts
		using var young = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "PING.EXE"), "-n 30 127.0.0.1") { UseShellExecute = false, CreateNoWindow = true })!;
		try {
			Check(Procs.OnlyItsNumber(Environment.ProcessId, young.Id) && !Procs.OnlyItsNumber(young.Id, Environment.ProcessId), "what began later started nothing that was there before");
			Check(!Procs.OnlyItsNumber(young.Id, -4), "one that cannot be asked is taken at its word");
			Equal(0, Procs.Above(Environment.ProcessId, new Dictionary<int, int> { [Environment.ProcessId] = young.Id }).Count(), "on the way up it is no parent");
			Equal(Environment.ProcessId, Procs.Above(young.Id, new Dictionary<int, int> { [young.Id] = Environment.ProcessId, [Environment.ProcessId] = Environment.ProcessId }).Single(), "what did start it is, and what names itself ends the way");
		} finally {
			Procs.End(young);
		}
	}

	// when a process began, asked the very moment it stands in the list: the same as asked later, or not known yet - never another time (under Wine
	// one that is still being loaded has the time of some earlier process)
	static void T_AStartTimeIsOneFromTheFirstLookOn()
	{
		var had = Procs.Pids("PING.EXE").ToHashSet();
		var (wrong, met) = (new List<string>(), 0);
		for (var i = 0; i < 25; ++i) {
			// (one at a time: Windows can give the number of one that has ended to the next)
			var first = new Dictionary<int, DateTime?>();
			var starting = Task.Run(() => Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "PING.EXE"), "-n 20 127.0.0.1") { UseShellExecute = false, CreateNoWindow = true })!);
			while (!starting.IsCompleted) {
				foreach (var pid in Procs.Pids("PING.EXE").Where(p => !had.Contains(p) && !first.ContainsKey(p))) {
					first[pid] = Procs.StartTime(pid);
				}
			}
			using var p = starting.Result;
			var then = Procs.StartTime(p.Id);
			if (then == null || first.GetValueOrDefault(p.Id) is { } at && at != then) {
				wrong.Add($"{first.GetValueOrDefault(p.Id):HH:mm:ss.fff}, then {then:HH:mm:ss.fff}");
			}
			met += first.GetValueOrDefault(p.Id) != null ? 1 : 0;
			Procs.End(p);
			had.Remove(p.Id);
		}
		Console.WriteLine($"      {met} of 25 met while they were being started");
		Check(wrong.Count == 0, "another time at the first look: " + string.Join(" | ", wrong));
		if (met == 0) {
			throw new NotNowException("none of 25 programs was met while it was being started");
		}
	}

	// A program inside a mod is started by a second copy of Mod Organizer. One that gives up (it reads the program's arguments as
	// its own options, or Windows cannot start the program) says so nowhere: found in the real one, where a run waited out its
	// three minutes and then asked whether the entry was right
	static void T_ASecondModOrganizerThatGivesUpIsNoticed()
	{
		using var f = new FakeMo2();
		var system = Environment.SystemDirectory;
		File.Copy(Path.Combine(system, "cmd.exe"), f.Exe, true);
		var image = $"inside{Guid.NewGuid().ToString("N")[..8]}.exe";
		var tool = Path.Combine(f.Root, "tool", image);
		Directory.CreateDirectory(Path.GetDirectoryName(tool)!);
		File.Copy(Path.Combine(system, "cmd.exe"), tool);
		// (beside it, to be asked for from there: the folder's own name has letters this window cannot take. ".\", since the name
		// alone is not looked for in the current folder where NoDefaultCurrentDirectoryInExePath is set)
		File.Copy(f.Exe, Path.Combine(f.Root, "tool", Path.GetFileName(f.Exe)));
		var (quiet, hold) = (Mo2Control.ReadyQuiet, Glimpses.Hold);
		using var log = new RunLog(Path.Combine(f.Data, "second copy"));
		// the open Mod Organizer, and what its second copy does (nothing but pass some time, or start another program)
		StepFailedException Fails(string a_does, string? a_args, TimeSpan a_limit) => Thrown<StepFailedException>(() => Asked(a_does, a_args, a_limit)?.Dispose(), a_does);
		Process? Asked(string a_does, string? a_args, TimeSpan a_limit)
		{
			using var open = Process.Start(new ProcessStartInfo(f.Exe) { ArgumentList = { "/d", "/q", "/k" }, UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, WorkingDirectory = Path.GetDirectoryName(tool)! })!;
			var control = new Mo2Control(Mo2Instance.Load(f.Exe, f.Instance), "Test", log) {
				RunningProbe = () => true, ReadyProbe = () => new(true, true, TimeSpan.Zero, null),
				Launch = (_, _) => {
					open.StandardInput.WriteLine($".\\{Path.GetFileName(f.Exe)} /d /c \"{a_does}\"");
					return Environment.ProcessId;
				},
			};
			try {
				Soon(() => control.Pids().Contains(open.Id) ? "" : null, "the stand-in is known");
				return control.RunThrough(tool, image, a_args, () => false, a_limit, true, default);
			} finally {
				control.ReleaseOwned();
				Procs.End(open);
			}
		}
		try {
			Mo2Control.ReadyQuiet = TimeSpan.Zero;
			// (no rem in it: a rem takes what follows it on its line with it, the bracket and the end code too)
			// (Wine's command prompt is far slower at it)
			var passes = $"(for /l %a in (1,1,{(OnWine() ? 3000 : 60000)}) do @if 1==2 echo x)";
			var took = Stopwatch.StartNew();
			using (var alone = Process.Start(new ProcessStartInfo(f.Exe, $"/d /c \"{passes}\"") { UseShellExecute = false, CreateNoWindow = true })!) {
				Check(alone.WaitForExit(170_000), "the time passed is over by itself");
			}
			var passed = took.Elapsed;
			// what the program kept of a start that never came, told with a failure
			string Kept() => $" (the passes alone took {passed.TotalSeconds:0.0} s) " + string.Join(" | ", Directory.GetFiles(Path.GetDirectoryName(log.TextPath)!, "* did not start.txt").SelectMany(File.ReadAllLines).Where(l => l.Trim() != ""));
			// (that it gave up is what is said, never that the time a start is given was over)
			var said = Fails(passes + " & exit 1", "-p:x \"-profile other\" -o:\"C:\\a b\"", TimeSpan.FromMinutes(3)).Message;
			Check(said.Contains("ended with the code 1", StringComparison.Ordinal) && said.Contains("gives up over \"-profile other\"", StringComparison.Ordinal), said + Kept());
			Equal("TR-331", RunnerErrors.Find(said)?.Code, said);
			// one that cannot be held at the first look is held at a later one
			var refused = new System.Collections.Concurrent.ConcurrentDictionary<int, bool>();
			Glimpses.Hold = p => refused.TryAdd(p, true) ? null : hold(p);
			said = Fails(passes + " & exit 1", null, TimeSpan.FromMinutes(3)).Message;
			Check(!refused.IsEmpty && said.Contains("ended with the code 1", StringComparison.Ordinal), said + Kept());
			Glimpses.Hold = hold;
			said = Fails(passes + " & exit 5", "-o:x", TimeSpan.FromMinutes(3)).Message;
			Equal("TR-406", RunnerErrors.Find(said)?.Code, said);
			Check(said.Contains("ended with the code 5", StringComparison.Ordinal) && !said.Contains("gives up over", StringComparison.Ordinal), said + Kept());
			// it ends with 0, and nothing it started was seen: the tool's own code, so the tool came and went
			Equal<Process?>(null, Asked(passes + " & exit 0", null, TimeSpan.FromMinutes(3)), "never told as one that was not started");
			// it did start something, and that was seen: what it starts in turn may still come
			said = Fails(passes + " & ping -n 3 127.0.0.1 > nul", null, TimeSpan.FromSeconds(12)).Message;
			Check(said.Contains("did not start within", StringComparison.Ordinal), said);
			Check(Kept().Contains("it started something", StringComparison.Ordinal), Kept());
		} finally {
			(Mo2Control.ReadyQuiet, Glimpses.Hold) = (quiet, hold);
		}
	}

	// Two Mod Organizers open: the request goes to the first, and the second starts a program of the tool's name in the same moment.
	// It is the player's: left alone, never taken for the tool
	static void T_ASecondModOrganizersToolIsLeftAlone() => FastReady(() => {
		using var f = new FakeMo2();
		var system = Environment.SystemDirectory;
		File.Copy(Path.Combine(system, "cmd.exe"), f.Exe, true);
		var image = $"theirs{Guid.NewGuid().ToString("N")[..8]}.exe";
		var tool = Path.Combine(f.Root, image);
		File.Copy(Path.Combine(system, "PING.EXE"), tool);
		using var first = Started(f.Exe, "/d /c \"ping -n 60 127.0.0.1 >nul\"");
		using var endFirst = new StandIn(first);
		Thread.Sleep(200);
		using var second = Process.Start(new ProcessStartInfo(f.Exe) { ArgumentList = { "/d", "/q", "/k" }, UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, WorkingDirectory = f.Root })!;
		using var endSecond = new StandIn(second);
		var control = new Mo2Control(Mo2Instance.Load(f.Exe, f.Instance), "Test", RunLog.Null) {
			RunningProbe = () => true, LeftoverProbe = () => [], ReadyProbe = () => new(true, true, TimeSpan.Zero, null),
			AllowCloseTheirs = true,
			Launch = (_, _) => {
				second.StandardInput.WriteLine($".\\{image} -n 30 127.0.0.1 >nul");
				return 1;
			},
		};
		try {
			var said = Thrown<StepFailedException>(() => control.RunThrough(tool, image, null, null, TimeSpan.FromSeconds(6), true, default)?.Dispose(), "no tool of the run's came").Message;
			Check(said.Contains("but not through Mod Organizer: it is left alone", StringComparison.Ordinal), said);
			Equal(1, Procs.Pids(image).Count, "and it still runs");
		} finally {
			control.ReleaseOwned();
		}
	});

	// Which arguments that second copy gives up over. Each line's answer is that of the parser Mod Organizer is built with, tried
	// with Mod Organizer's own list of options (Boost 1.83, program_options; 63,000 random lines more were held against it)
	static void T_TheArgumentsMo2sHelperGivesUpOver()
	{
		foreach (var fine in new[] {
			"", "-p:x", "-p x", "-p -x", "-i", "-i -i", "-i x", "--pr x", "--profile \"\"", "--pi", "--l", "--in", "--m x", "-P x -P y", "-P:x -I:y -I:z", "/p /p", "-xp -xp",
			"--profiles x --profiles y", "-- -p -p", "--subargs x", "-help", "-p= -x", "--help --logs", "--auto_run --auto_close -o:\"C:\\in p\"", "\"-- p\"", "- -",
		}) {
			Equal(null, Mo2Words.HelperGivesUpOver(fine), fine);
		}
		foreach (var (args, over) in new[] {
			("-p:x \"-profile other\"", "-profile other"), ("-p", "-p"), ("a -p", "-p"), ("-p -i", "-p"), ("-p x -p y", "-p"), ("-ip -ip", "-ip"), ("--p x", "--p"),
			("--pro x --profile y", "--profile"), ("--profile", "--profile"), ("--profile=", "--profile="), ("--logs=x", "--logs=x"), ("--help=1", "--help=1"), ("--logs --logs", "--logs"),
			("--c x", "--c"), ("--subargs", "--subargs"), ("-o:x --output=", "--output="), ("-p --x=", "-p"), ("-i -i:a", "-i:a"), ("--preset \"a b\" --pick=\"c d\"", "--pick=c d"),
		}) {
			Equal(over, Mo2Words.HelperGivesUpOver(args), args);
		}
	}

	// Mod Organizer found ready is asked at once: the quiet time is waited out once for a start and the request after it, never
	// twice - but again when it shows a box meanwhile, when the readiness is old, and for each request after the first
	static void T_AReadyModOrganizerIsAskedAtOnce()
	{
		using var f = new FakeMo2();
		var (quiet, poll) = (Mo2Control.ReadyQuiet, Mo2Control.Poll);
		try {
			(Mo2Control.ReadyQuiet, Mo2Control.Poll) = (TimeSpan.FromMilliseconds(1200), TimeSpan.FromMilliseconds(50));
			string? box = null;
			var launched = new Stopwatch();
			var control = new Mo2Control(Mo2Instance.Load(f.Exe, f.Instance), "Test", RunLog.Null) {
				RunningProbe = () => true, ReadyProbe = () => new(true, true, TimeSpan.Zero, box), Launch = (_, _) => { launched.Stop(); return Environment.ProcessId; },
			};
			long Asked()
			{
				launched.Restart();
				Equal<int?>(4242, control.LaunchTool("x", () => 4242, TimeSpan.FromSeconds(5), default), "the tool");
				return launched.ElapsedMilliseconds;
			}
			control.Start(default);
			Check(InTime(TimeSpan.FromMilliseconds(Asked()), TimeSpan.FromMilliseconds(800)), $"right after a start: at once ({launched.ElapsedMilliseconds} ms)");
			Check(Asked() >= 1100, $"the next request waits for the quiet time ({launched.ElapsedMilliseconds} ms)");
			control.Start(default);
			box = "Do you want to update?";
			var gone = new Thread(() => { Thread.Sleep(400); box = null; });
			gone.Start();
			Check(Asked() >= 1400, $"a box that came meanwhile: waited out, and the quiet time after it ({launched.ElapsedMilliseconds} ms)");
			gone.Join();
			control.Start(default);
			Thread.Sleep(1700);
			Check(Asked() >= 1100, $"a readiness that is old counts for nothing ({launched.ElapsedMilliseconds} ms)");
		} finally {
			(Mo2Control.ReadyQuiet, Mo2Control.Poll) = (quiet, poll);
		}
	}

	// a Stop that lands between two steps says what one inside a step says: where it stopped, that the profile is back, and
	// where to carry on
	static void T_AStopBetweenTwoStepsSaysWhereToCarryOn()
	{
		using var f = new FakeMo2();
		// (the first step finishes though Stop was pressed while it worked; the look at Stop between the two ends the run)
		StepRegistry.Replace(new FakeStep("landscapefixer", (ctx, s) => {
			WriteOutput(ctx, "landscapefixer", "Output A", "OutA.esp");
			Commands.Send(ctx.Journal.Folder, "stop");
			Check(ctx.Cancel.WaitHandle.WaitOne(TimeSpan.FromMinutes(5)), "the Stop came");
			// (Mod Organizer still open as the step ends: the Stop is met in the wait for it to close, outside of any step)
			var looks = 0;
			ctx.Control.RunningProbe = () => looks++ < 3;
		}));
		StepRegistry.Replace(new FakeStep("synthesis", (ctx, s) => throw new InvalidOperationException("never reached")));
		f.WriteSetup(("landscapefixer", new JsonObject { ["output_mod"] = "Output A" }), ("synthesis", new JsonObject { ["output_mod"] = "Output B" }));
		var r = Runner.Run(new RunRequest(f.SetupFile, f.Data));
		Equal(RunState.Stopped, r.State, r.Verdict);
		Check(RunSummary.Of(Journal.Load(r.Folder!)).Rows.Single(x => x.Label == "Next").Text.StartsWith("Press \"Run again from ", StringComparison.Ordinal), "the player's own Stop left nothing to fix");
		Equal($"1 of 2 finished; not reached: {StepCatalog.Name("synthesis")}", RunSummary.Of(Journal.Load(r.Folder!)).Rows.Single(x => x.Label == "Steps").Text, "which steps finished, and which it never came to");
		// what the window says while no step works
		string Between(params StepState[] a_states) => ToolRunner.App.MainViewModel.Between(new Journal { Steps = [.. a_states.Select(s => new StepRecord { Key = "texgen", State = s })] });
		Equal("Getting ready|Getting ready|Finishing up|Finishing up|Finishing up", string.Join("|", Between(StepState.Pending), Between(StepState.Done, StepState.Pending),
			Between(StepState.Stopped, StepState.Pending), Between(StepState.Failed, StepState.Pending), Between(StepState.Done, StepState.Skipped)), "a run that has stopped, failed or done its steps is on its way out");
		foreach (var part in new[] { "the profile is back as it was", "carry on from " + StepCatalog.Name("synthesis") }) {
			Check(r.Verdict.Contains(part, StringComparison.Ordinal), $"\"{part}\" in: {r.Verdict}");
		}
	}

	// on the command line a setup is named as the window names it, or by its file; a file typed whole is never taken for a name
	static void T_ASetupIsNamedOnTheCommandLine()
	{
		using var f = new FakeMo2();
		f.WriteSetup();
		var setups = Path.GetDirectoryName(f.SetupFile)!;
		string Of(string a_typed) => ToolRunner.App.Cli.SetupNamed(a_typed, setups);
		foreach (var typed in new[] { "Test", "Test.json", "test", f.SetupFile }) {
			Check(Files.SamePath(Of(typed), f.SetupFile), $"{typed}: {Of(typed)}");
		}
		File.WriteAllText(Path.Combine(setups, "v1.2.json"), "{}");
		Check(Files.SamePath(Of("v1.2"), Path.Combine(setups, "v1.2.json")), "a name with a dot in it");
		var elsewhere = Path.Combine(f.Root, "elsewhere", "Test.json");
		Equal(elsewhere, Of(elsewhere), "a path that is not there stays that path, never the setup of the same name");
		Equal(Path.GetFullPath("Nowhere"), Of("Nowhere"), "a name that is none");
		Equal(Path.GetFullPath(@"..\Test"), Of(@"..\Test"), "a path from here");
	}

	// small promises no other test held to: planting a fault in each of these places went unseen
	static void T_SmallPromisesOfTheRecords()
	{
		using var f = new FakeMo2();
		var setup = f.WriteSetup(("landscapefixer", new JsonObject { ["output_mod"] = "Output A" }));
		// a tool's log longer than the look at how it is written, with a letter of two bytes across the end of that look
		var log = Path.Combine(f.Root, "tool.log");
		foreach (var shift in new[] { 0, 1 }) {
			File.WriteAllText(log, new string('x', shift) + "\n" + string.Concat(Enumerable.Repeat("äöü ÄÖÜ 0123456789\n", 6000)) + "[00:01] [1] [ListVars] <Debug: Größe: Überall>\n", new System.Text.UTF8Encoding(false));
			Equal("Überall", ToolSettings.ReadVars(log).GetValueOrDefault("Größe"), "a long log is read in the letters it is written in");
		}

		// a set cut off part way is left beside the step's folder: nothing of it gets into the next one
		var live = Path.Combine(f.Root, "tool.ini");
		File.WriteAllText(live, "now");
		var fresh = ToolSettings.Folder(setup, "landscapefixer") + " new";
		Directory.CreateDirectory(Path.Combine(fresh, "files"));
		File.WriteAllText(Path.Combine(fresh, "files", "9 old.ini"), "of an attempt that was cut off");
		ToolSettings.Keep(setup, "landscapefixer", "SomeTool", [live]);
		Equal("1 tool.ini", string.Join("|", Directory.GetFiles(Path.Combine(ToolSettings.Folder(setup, "landscapefixer"), "files")).Select(Path.GetFileName)), "the files of this attempt alone");

		// a file taken out of the record is out of the record on the disk too: a power cut right after puts nothing back over it
		var ctx = StepContext(f, "landscapefixer");
		using (ctx.Log) {
			StepKit.KeepFile(ctx, live);
			Equal(1, Journal.Load(ctx.Journal.Folder).Kept.Count, "on record");
			StepKit.Forget(ctx, live);
			Equal(0, Journal.Load(ctx.Journal.Folder).Kept.Count, "and off it, on the disk");

			// a setting that cannot be written for a game start: said, the file as it was
			var ini = Path.Combine(f.Root, "mod.ini");
			File.WriteAllText(ini, "[General]\r\nbAsk=1\r\n");
			using (new FileStream(ini, FileMode.Open, FileAccess.Read, FileShare.Read)) {
				Check(!GameStart.Change(ctx, ini, "General", "bAsk", "0", "changed"), "held by another program: not changed, and said so");
			}
			using (new FileStream(ini, FileMode.Open, FileAccess.Read, FileShare.None)) {
				Check(!GameStart.Change(ctx, ini, "General", "bAsk", "0", "changed"), "locked whole: the same, never a failed step");
			}
			Equal("[General]\r\nbAsk=1\r\n", File.ReadAllText(ini), "as it was");
			Check(GameStart.Change(ctx, ini, "General", "bAsk", "0", "changed") && File.ReadAllText(ini).Contains("bAsk=0", StringComparison.Ordinal), "free again: changed");
			Equal(0, StepKit.PutFilesBack(ctx).Count, "and back after the step");
			Equal("[General]\r\nbAsk=1\r\n", File.ReadAllText(ini), "as the player had it");
		}

		// an output mod Mod Organizer has made and nothing filled is nobody's: an add-on may have its name
		var mo2 = Mo2Instance.Load(setup.Mo2Exe, setup.Mo2Instance);
		var addOn = new AddOn("", "", "My Patcher", "me", "", "p.exe", "", "My Patcher Output", 0, null, null, null, "");
		f.Mod("My Patcher Output - Test");
		foreach (var file in Directory.GetFiles(Path.Combine(f.Mods, "My Patcher Output - Test")).Where(x => Path.GetFileName(x) != "meta.ini")) {
			File.Delete(file);
		}
		File.WriteAllText(Path.Combine(f.Mods, "My Patcher Output - Test", "meta.ini"), "[General]\r\n");
		Equal(null, AddOns.OutputTaken(mo2, setup, addOn), "a mod with nothing in it but Mod Organizer's own record");

		// the check says what a start would refuse of the setup itself, also one that names no Mod Organizer
		foreach (var step in (JsonArray)setup.Root["steps"]!) {
			step!["on"] = false;
		}
		Check(Preflight.Whole(Setup.FromJson((JsonObject)setup.Root.DeepClone(), setup.File)).Any(i => i.Blocking && i.Text == "every step is switched off"), "no step switched on is not ready");
		Check(Preflight.Whole(Setup.FromJson(new JsonObject { ["steps"] = new JsonArray() }, setup.File)).Any(i => i.Blocking), "an empty setup is not ready");

		// a box that grows stays on its screen, its title bar too
		Equal("200|40|0|1100", string.Join("|", ToolRunner.App.OnScreen.TopFor(200, 800, 0, 1040), ToolRunner.App.OnScreen.TopFor(200, 1000, 0, 1040), ToolRunner.App.OnScreen.TopFor(200, 1200, 0, 1040),
			ToolRunner.App.OnScreen.TopFor(1300, 940, 1080, 2040)), "it moves up by what it lacks, on a screen below the first one too");

		// of two shader mods' caches only the one the profile runs stays on: the other's is kept off for good, and off now
		var two = new[] { new ShaderStep.Cache("Shaders A", "Output A", null), new ShaderStep.Cache("Shaders B", "Output B", null) };
		var keep = StepContext(f, "shaders");
		using (keep.Log) {
			keep.Control.RunningProbe = () => false;
			keep.Profile.SetMods(["Output A", "Output B"], []);
			ShaderStep.Keep(keep, [.. two], two[0], keep.Profile.States());
			Equal("Output B", string.Join("|", keep.Journal.Retire), "on record as replaced");
			Check(!keep.Profile.IsOn("Output B") && keep.Journal.Built.Contains("Output A"), "and off, with the new one built");
		}

		// a log that Windows refuses to open (here a folder of its name; else one being replaced this moment) is no log, never a failed step
		var shut = Path.Combine(f.Root, "shut", "CommunityShaders.log");
		Directory.CreateDirectory(shut);
		Check(!InGame.Compiling(Path.GetDirectoryName(shut)!, f.Overwrite, DateTime.MinValue), "nothing read, nothing thrown");

		// a new setup finds the shader mods of its profile: the ticked one first, each with a cache mod of its own
		foreach (var shader in new[] { "Shaders Off", "Shaders On" }) {
			f.Mod(shader);
			Directory.CreateDirectory(Path.Combine(f.Mods, shader, "SKSE", "Plugins"));
			File.WriteAllText(Path.Combine(f.Mods, shader, "SKSE", "Plugins", "CommunityShaders.dll"), "");
		}
		var listed = Path.Combine(f.ProfileDir, "modlist.txt");
		File.WriteAllText(listed, File.ReadAllText(listed).Replace("+Base Mod", "-Shaders Off\r\n+Shaders On\r\n+Base Mod", StringComparison.Ordinal));
		var made = SetupMaker.Make(f.Exe, f.Instance, "Test", "With shaders", f.Data);
		Equal("Shaders Off > Shader Cache - Test - Shaders Off|Shaders On > Shader Cache - Test", string.Join("|", (made.StepSettings("shaders")?["caches"] as JsonArray ?? []).Select(c => $"{c!["shader_mod"]} > {c["output_mod"]}").Order()), "both, the ticked one under the plain name");

		// what a shared copy leaves out is told by the step's name, never by its place in the file
		var shared = SetupShare.Share(Setup.FromJson(new JsonObject { ["name"] = "Mine", ["steps"] = new JsonArray(new JsonObject { ["step"] = "texgen", ["settings"] = new JsonObject() },
			new JsonObject { ["step"] = "dyndolod", ["settings"] = new JsonObject { ["preset"] = @"D:\DynDOLOD\mine.ini" } }) }), "1.0", []);
		Check(shared.Removed.Contains($"a path of the sharing PC ({StepCatalog.Name("dyndolod")}: preset)"), string.Join(" | ", shared.Removed));

		// the preview holds what the forecast says of the disks
		OutputSizes.Remember(setup, mo2.ModDir("Output A"), 3L << 30);
		var ahead = Setup.FromJson(new JsonObject { ["name"] = "Mine", ["mo2"] = new JsonObject { ["exe"] = f.Exe, ["profile"] = "Test" }, ["backups"] = f.Backups,
			["steps"] = new JsonArray(new JsonObject { ["step"] = "landscapefixer", ["on"] = true, ["settings"] = new JsonObject { ["output_mod"] = "Output A" } }) }, setup.File);
		var preview = RunPreview.Build(ahead, mo2, ahead.EnabledSteps).Lines(_ => null);
		Check(preview.Any(l => l.StartsWith("Room on disk", StringComparison.Ordinal)) && preview.Any(l => l.Contains("Output A", StringComparison.Ordinal) && l.Contains("GB", StringComparison.Ordinal)), string.Join(" | ", preview));

		// AnvilLOD's check looks for DynDOLOD's folder, not only for its name
		var tool = Path.Combine(f.Root, "AnvilLOD.exe");
		File.WriteAllText(tool, "");
		var looks = new CheckContext { Setup = setup, Mo2 = mo2, Profile = ProfileOf(f), States = ProfileOf(f).States() };
		string Anvil(string? a_folder) => string.Join("|", new AnvilLodStep().Check(looks, new StepSettings(new JsonObject { ["exe"] = tool, ["output_mod"] = "Output A", ["dyndolod"] = a_folder })).Where(i => i.Blocking).Select(i => RunnerErrors.Find(i.Text)?.Code + ": " + i.Text));
		Equal("", Anvil(f.Root), "a folder that is there");
		Check(Anvil(null).StartsWith("TR-316", StringComparison.Ordinal) && Anvil(Path.Combine(f.Root, "gone")).StartsWith("TR-316", StringComparison.Ordinal), "none named, or one that is not there: " + Anvil(Path.Combine(f.Root, "gone")));

		Check(RunnerErrors.Find(new TreeLodGenStep().Check(looks, new StepSettings(new JsonObject { ["exe"] = tool, ["output_mod"] = "Output A", ["dyndolod"] = Path.Combine(f.Root, "gone") })).Single(i => i.Blocking).Text)?.Code == "TR-316", "TreeLODGen's too");

		// the record of overwrite, damaged or odd, never stands in the way of a put-back: it is then as if there were none
		var odd = Path.Combine(f.Root, "odd run");
		Directory.CreateDirectory(odd);
		Check(OverwriteRecord.Read(odd) == null, "none");
		foreach (var text in new[] { "", "{", "null", "[]", "7", """{"Files":null}""", """{"Files":{"a":"x"}}""", """{"Began":"yesterday"}""" }) {
			File.WriteAllText(Path.Combine(odd, OverwriteRecord.FileName), text);
			Check(OverwriteRecord.Read(odd) == null, "read as none: " + text);
		}
		OverwriteRecord.Beat(Path.Combine(f.Root, "no such run"));
		OverwriteRecord.Remove(Path.Combine(f.Root, "no such run"));
	}

	// How much a program works is read of that program: beside this one, which works hard, one that waits has done nothing, and one
	// that works has done its share. (Under Wine, asked as on Windows, each showed this process's own time)
	static void T_ProcessorTimeIsTheOtherProgramsOwn()
	{
		var cmd = Path.Combine(Environment.SystemDirectory, "cmd.exe");
		using var waits = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "PING.EXE"), "-n 900 127.0.0.1") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true })!;
		using var works = Process.Start(new ProcessStartInfo(cmd, "/d /c for /l %i in (1,1,200000000) do @rem") { UseShellExecute = false, CreateNoWindow = true })!;
		try {
			Thread.Sleep(1000);
			var (idle, busy) = (Procs.CpuOrNull(waits.Id)!.Value, Procs.CpuOrNull(works.Id)!.Value);
			// (three seconds, and on a busy PC until the one that works has had its share)
			for (var sw = Stopwatch.StartNew(); sw.Elapsed < TimeSpan.FromSeconds(3) || Procs.Cpu(works.Id) - busy <= TimeSpan.FromSeconds(0.5) && sw.Elapsed < TimeSpan.FromMinutes(5);) {
			}
			var (idled, worked) = (Procs.Cpu(waits.Id) - idle, Procs.Cpu(works.Id) - busy);
			Check(idled < TimeSpan.FromSeconds(0.5), $"the one that waits did nothing ({idled.TotalSeconds:0.00} s)");
			Check(worked > TimeSpan.FromSeconds(0.5), $"the one that works did ({worked.TotalSeconds:0.00} s)");
			Check(Procs.TreeUsed(works.Id)[works.Id].Cpu >= worked, "and so it is for a program with all it started");
		} finally {
			waits.Kill();
			works.Kill();
		}
	}

	// A question to another program's window that is never answered ends in time, the next one after it sooner, and a later one is heard again
	static void T_AQuestionWithoutAnAnswerEndsInTime()
	{
		var wait = Wine.AnswerWait;
		Wine.AnswerWait = TimeSpan.FromSeconds(3);
		using var never = new ManualResetEventSlim();
		try {
			Equal(7, Wine.InTime(() => Wine.InTime(() => 7)), "an answer comes through, one asked inside another too");
			Throws<InvalidOperationException>(() => Wine.InTime<int>(() => throw new InvalidOperationException("its own")), "a fault stays the fault it was");
			var sw = Stopwatch.StartNew();
			Check(Uia.Gone(Thrown<TimeoutException>(() => Wine.InTime(() => { never.Wait(); return 0; }), "no answer")), "read as a window that says nothing now");
			Check(InTime(sw.Elapsed, TimeSpan.FromSeconds(10)), $"it ended: {sw.Elapsed.TotalSeconds:0.0} s");
			Equal(8, Wine.InTime(() => 8), "the next question is heard");
			// (a press: a limit of its own, whatever was given up before)
			sw.Restart();
			Throws<TimeoutException>(() => Wine.InTime(() => { never.Wait(); return 0; }, TimeSpan.FromSeconds(4)), "a press without an answer");
			Check(sw.Elapsed > TimeSpan.FromSeconds(3.5) && InTime(sw.Elapsed, TimeSpan.FromSeconds(10)), $"after its own limit: {sw.Elapsed.TotalSeconds:0.0} s");
		} finally {
			never.Set();
			Wine.AnswerWait = wait;
		}
	}

	// A file another program still holds stops the delete of its folder, under Wine too, where Linux itself would take it without a word
	static void T_AHeldFileStopsTheDeleteOfItsFolder()
	{
		using var f = new FakeMo2();
		var dir = Path.Combine(f.Root, "still written to");
		Directory.CreateDirectory(Path.Combine(dir, "textures"));
		var file = Path.Combine(dir, "textures", "a.dds");
		File.WriteAllText(file, "half");
		using (new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read)) {
			var stopped = false;
			try {
				Files.DeleteDir(dir);
			} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
				stopped = true;
			}
			Check(stopped && File.Exists(file), "the delete is refused, and the file is there");
		}
		Files.DeleteDir(dir);
		Check(!Directory.Exists(dir), "let go of, it goes");
	}

	// A notification goes to Linux's own service, its words whole and none of them read by a shell on the way; and what an AI app is
	// told to start is what Linux can start
	static void T_LinuxIsToldInItsOwnWay()
	{
		if (!OnWine()) {
			throw new NotNowException("Linux alone");
		}
		var dir = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "Tool Runner tests", "notify " + Guid.NewGuid().ToString("N")[..8])).FullName;
		try {
			var by = Path.Combine(dir, "notify");
			File.WriteAllText(by, "#!/bin/sh\nfor a; do echo \"[$a]\"; done >\"$0.said\"\n");
			Wine.Sh("chmod +x \"$1\"", by);
			Check(Wine.Notify("Tool Runner - \"done\" $(id) `id`", "3 < 4 & it's $HOME\r\nzwei: ü 日本", null, by), "shown");
			Equal("[-a]|[Tool Runner]|[-i]|[]|[--]|[Tool Runner - \"done\" $(id) `id`]|[3 &lt; 4 &amp; it's $HOME|zwei: ü 日本]", File.ReadAllText(by + ".said").Trim().Replace('\n', '|'), "word for word");
			File.WriteAllText(by, "#!/bin/sh\nexit 1\n");
			Check(!Wine.Notify("a", "b", null, by), "one that could not be shown is said");

			Equal(ToolRunner.App.AppPaths.Exe, ToolRunner.App.AppPaths.StarterIn(dir), "no starter there: the program itself");
			File.WriteAllText(Path.Combine(dir, ToolRunner.App.AppPaths.LinuxStarter), "");
			var start = ToolRunner.App.AppPaths.StarterIn(dir);
			Check(start.StartsWith('/') && start.EndsWith("/" + ToolRunner.App.AppPaths.LinuxStarter, StringComparison.Ordinal), "the starter, by its Linux name: " + start);
		} finally {
			Directory.Delete(dir, true);
		}
	}

	// What is removed on Linux is in its trash, whole and with the way back on record - on another disk too, where Wine's own
	// Recycle Bin deletes it for good
	static void T_NothingIsErasedOnLinux()
	{
		if (!OnWine()) {
			throw new NotNowException("Linux alone");
		}
		var name = "Tool Runner Data ü % " + Guid.NewGuid().ToString("N")[..8];
		var home = Path.Combine(Path.GetTempPath(), "Tool Runner tests");
		// (/dev/shm: a disk of its own on every Linux)
		foreach (var place in new[] { home, @"Z:\dev\shm" }) {
			var there = Path.Combine(place, name);
			Directory.CreateDirectory(Path.Combine(there, "Setups"));
			File.WriteAllText(Path.Combine(there, "Setups", "Main.json"), "mine");
			var unix = Wine.UnixPath(there)!;
			Equal(0, DataRemoval.Carry(new DataRemoval.Plan([there], [], null)).Count, "removed from " + place);
			Check(!Directory.Exists(there), "gone from its place");
			// where it went, and what stands on record about it
			var info = FindTrashed(name);
			Check(info != "", "in the trash: " + place);
			var kept = Wine.Sh("f=$(find \"${XDG_DATA_HOME:-$HOME/.local/share}/Trash/files\" \"/dev/shm/.Trash-$(id -u)/files\" -maxdepth 1 -name '*" + name[^8..] + "' 2>/dev/null | head -n 1); cat \"$f/Setups/Main.json\"; rm -rf \"$f\"");
			Equal("mine", kept, "whole");
			var record = Uri.UnescapeDataString(info.Split('\n').First(l => l.StartsWith("Path=", StringComparison.Ordinal))[5..]);
			Check(unix == record || unix.EndsWith("/" + record, StringComparison.Ordinal), $"with its way back: {record} for {unix}");
		}
		Check(Wine.Trash(@"Z:\proc\version") != null && File.Exists(@"Z:\proc\version"), "what cannot go stays, and is said");
	}

	// (its record is read and taken away)
	static string FindTrashed(string a_name) =>
		Wine.Sh("f=$(find \"${XDG_DATA_HOME:-$HOME/.local/share}/Trash/info\" \"/dev/shm/.Trash-$(id -u)/info\" -name '*" + a_name[^8..] + ".trashinfo' 2>/dev/null | head -n 1); [ -n \"$f\" ] && cat \"$f\" && rm -f \"$f\"; true");

	// A Mod Organizer in a Wine prefix without .NET stops at a box of Wine's: said at once and in words, not after five minutes
	static void T_AWinePrefixWithoutNetIsSaid()
	{
		using var f = new FakeMo2();
		var c = new Mo2Control(Mo2Instance.Load(f.Exe, f.Instance), "Test", RunLog.Null) { RunningProbe = () => true, TheirsProbe = () => [],
			ReadyProbe = () => new(false, false, TimeSpan.Zero, "Wine C++ Runtime Library | OK | Assertion failed! File: dlls/mscoree/corruntimehost.c Line: 1333") };
		var clock = Stopwatch.StartNew();
		var said = Thrown<StepFailedException>(() => c.WaitReady(default), "its box").Message;
		Check(InTime(clock.Elapsed, TimeSpan.FromSeconds(20)), "at once");
		Equal("TR-453", RunnerErrors.Find(said)?.Code, said);
		// the list of refusals a Windows PC is given does not hold it, the one under Wine does; every other code is in both
		var was = Wine.Here;
		try {
			Wine.Here = false;
			var windows = RunnerErrors.Listed.Select(e => e.Code).ToList();
			Equal(string.Join(" ", windows), string.Join(" ", Reports.Catalog()["entries"]!.AsArray().Select(e => e!["code"]!.ToString())), "and what a script is given is that list");
			Wine.Here = true;
			Equal("TR-453", string.Join(" ", RunnerErrors.Listed.Select(e => e.Code).Except(windows)), "it alone");
			Equal(RunnerErrors.All.Count, RunnerErrors.Listed.Count(), "all of them");
		} finally {
			Wine.Here = was;
		}
	}

	// WPF ends the program where it finds no "Arial" for a letter: a prefix just made has none, so a font that is there is named for it
	static void T_AFreshPrefixIsGivenFonts()
	{
		static string Given(string[] a_there, params (string, string)[] a_given) => string.Join(", ", Wine.FontsToGive(a_there.ToHashSet(StringComparer.OrdinalIgnoreCase),
			a_given.ToDictionary(g => g.Item1, g => g.Item2, StringComparer.OrdinalIgnoreCase), "Jost").Select(f => $"{f.For}={f.Take}"));
		Equal("Arial=Liberation Sans, Segoe UI=Noto Sans, Segoe UI Symbol=DejaVu Sans, Meiryo UI=Noto Sans CJK JP", Given(["DejaVu Sans", "Noto Sans", "Liberation Sans", "Noto Sans CJK JP", "Tahoma"]), "a usual Linux");
		Equal("Arial=Tahoma, Segoe UI=Tahoma", Given(["Tahoma"]), "Wine's own alone");
		Equal("Arial=Jost, Segoe UI=Jost", Given([]), "none at all: the program's");
		Equal("", Given(["Arial", "Segoe UI"]), "what is there stays");
		Equal("", Given(["DejaVu Sans"], ("Arial", "My Font"), ("Segoe UI", "DejaVu Sans"), ("Segoe UI Symbol", "X")), "what was given stays, the player's own choice too");
		Equal("Arial=DejaVu Sans, Segoe UI=DejaVu Sans", Given(["DejaVu Sans"], ("Arial", "Jost"), ("Segoe UI", "Noto Sans"), ("Segoe UI Symbol", "DejaVu Sans")), "its own that point at nothing any more are given anew");
	}

	// TreeLODGen told an instance looks for its mods beside it: with the mods folder elsewhere it is started inside Mod Organizer
	static void T_TreeLodGenFindsModsKeptElsewhere()
	{
		using var f = new FakeMo2();
		var exe = Path.Combine(f.Root, "TreeLODGen.cmd");
		File.WriteAllText(exe, "@echo off\r\necho %* > \"%~dp0asked.txt\"\r\n");
		f.WriteSetup(("treelodgen", new JsonObject { ["exe"] = exe, ["output_mod"] = "Trees Out" }));
		var beside = StepContext(f, "treelodgen");
		Check(Thrown<StepFailedException>(() => new TreeLodGenStep().Run(beside, new StepSettings(beside.Setup.StepSettings("treelodgen")!)), "it did nothing").Message.Contains("without its last line", StringComparison.Ordinal), "asked by itself");
		Check(File.ReadAllText(Path.Combine(f.Root, "asked.txt")).Contains("--mo2", StringComparison.Ordinal), "with the instance: " + File.ReadAllText(Path.Combine(f.Root, "asked.txt")));

		var ini = Path.Combine(f.Instance, "ModOrganizer.ini");
		var away = Path.Combine(f.Root, "Other drive", "Mods");
		Directory.CreateDirectory(Path.GetDirectoryName(away)!);
		Directory.Move(Mo2Instance.Load(f.Exe, f.Instance).ModsDir, away);
		var text = File.ReadAllText(ini);
		File.WriteAllText(ini, text.Contains("[Settings]", StringComparison.Ordinal) ? text.Replace("[Settings]", "[Settings]\r\nmod_directory=" + away.Replace('\\', '/'), StringComparison.Ordinal)
			: text + "\r\n[Settings]\r\nmod_directory=" + away.Replace('\\', '/') + "\r\n");
		var ctx = StepContext(f, "treelodgen");
		Equal(away, ctx.Mo2.ModsDir, "the mods are elsewhere now");
		Check(Mo2Control.ProgramRoots(ctx.Mo2).Any(r => Files.IsUnder(Path.Combine(away, "A tool", "tool.exe"), r)), "a program left running from there is seen");
		var said = new List<string>();
		ctx.Control.RunningProbe = () => said.Count is 1;
		ctx.Control.TheirsProbe = () => [];
		ctx.Control.ReadyProbe = () => new(true, true, TimeSpan.Zero, null);
		ctx.Control.Launch = (cmd, _) => {
			said.Add(cmd);
			return cmd.Contains(" run ", StringComparison.Ordinal) ? throw new InvalidOperationException("enough") : 1;
		};
		FastReady(() => Thrown<InvalidOperationException>(() => new TreeLodGenStep().Run(ctx, new StepSettings(ctx.Setup.StepSettings("treelodgen")!)), "asked of Mod Organizer"));
		// (as Mod Organizer puts its letters together again: Mo2Control.Told)
		var asked = Argv(said[^1]).Select(a => a.All(c => c <= 0xFF) ? System.Text.Encoding.UTF8.GetString(System.Text.Encoding.Latin1.GetBytes(a)) : a).ToArray();
		Equal(exe, asked[^2], "its program, by its path");
		Check(asked[^1].StartsWith("--arguments=--data ", StringComparison.Ordinal) && asked[^1].Contains("--plugins ", StringComparison.Ordinal) && !asked[^1].Contains("--mo2", StringComparison.Ordinal), "Data and the profile's plugin list: " + asked[^1]);
	}

	// AnvilLOD picks its SKSE plugin's build by the game's version itself, unless the setup names one; and what it warns of is told
	static void T_AnvilLodPicksItsPluginByTheGame()
	{
		using var f = new FakeMo2();
		var exe = Path.Combine(f.Root, "AnvilLOD.cmd");
		var asked = Path.Combine(f.Root, "asked.txt");
		var output = "%~dp0" + Path.GetRelativePath(f.Root, Path.Combine(f.Mods, "Anvil Out"));
		File.WriteAllText(exe, $"@echo off\r\necho %* > \"%~dp0asked.txt\"\r\nmkdir \"{output}\\Meshes\" 2>nul\r\necho x > \"{output}\\Meshes\\a.bto\"\r\necho WARNING: Grass LOD is on, but no grass cache was found.\r\n");
		foreach (var set in new[] { null, "17" }) {
			f.WriteSetup(("anvillod", new JsonObject { ["exe"] = exe, ["dyndolod"] = f.Root, ["output_mod"] = "Anvil Out", ["min_files"] = 1, ["skse_dll"] = set }));
			var ctx = StepContext(f, "anvillod");
			var said = new List<string>();
			ctx.Log.Line += (l, level) => { if (level == Level.Warn) { lock (said) { said.Add(l); } } };
			new AnvilLodStep().Run(ctx, new StepSettings(ctx.Setup.StepSettings("anvillod")!));
			var line = File.ReadAllText(asked);
			Check(set == null ? !line.Contains("--skse-dll", StringComparison.Ordinal) : line.Contains("--skse-dll " + set, StringComparison.Ordinal), (set ?? "none named") + ": " + line);
			Check(said.Contains("AnvilLOD: Grass LOD is on, but no grass cache was found."), "its warning is told: " + string.Join(" | ", said));
		}
	}

	// Mod Organizer looks for its own options anywhere in its line (its parser, tried with the real one): a tool's argument, an
	// instance or a tool's title that begins like one stands in one piece with the option it belongs to
	static void T_AToolsArgumentIsNeverMo2sOwnOption()
	{
		using var f = new FakeMo2();
		var said = new List<string>();
		Mo2Control C(string a_instance) => new(Mo2Instance.Load(f.Exe, a_instance), "- Main", RunLog.Null) { RunningProbe = () => said.Count > 0, TheirsProbe = () => [], ReadyProbe = () => new(true, true, TimeSpan.Zero, null),
			Launch = (cmd, _) => {
				said.Add(cmd);
				return cmd.Contains(" run ", StringComparison.Ordinal) ? throw new InvalidOperationException("enough") : 1;
			} };
		string[] Asked(string a_title, string? a_args)
		{
			said.Clear();
			FastReady(() => Thrown<InvalidOperationException>(() => C(f.Instance).RunExecutable(a_title, "no such tool.exe", a_args, default), "asked"));
			return Argv(said[^1])[1..];
		}
		Equal("--profile=- Main|run|-e|xLODGen|--arguments=-p:\"C:\\a b\\plugins.txt\" -i --logs", string.Join('|', Asked("xLODGen", "-p:\"C:\\a b\\plugins.txt\" -i --logs")), "the line");
		Equal("--profile=- Main|run|-e|--NAME=- Tool", string.Join('|', Asked("- Tool", null)), "a title with a dash in front");
	}

	// A folder whose name ends in "backup" is a backup copy to Mod Organizer, never a mod: no output is named so, and one that is
	// is refused before a run builds into it
	static void T_AnOutputIsNeverNamedLikeABackup()
	{
		foreach (var no in new[] { "DynDOLOD Output - Main backup", "x backup12", "backup", "LOD_separator", "Overwrite" }) {
			Check(Setup.NeverAMod(no), no);
		}
		foreach (var mod in new[] { "Backup", "My Backup", "backup of LOD", "backup 2 x", "DynDOLOD Output - Main", "a separator" }) {
			Check(!Setup.NeverAMod(mod), mod + " is a mod");
		}
		const string pattern = "{output} - {profile}";
		Equal("TexGen Output - Main backup output", SetupMaker.OutputName(pattern, "TexGen Output", "Main backup"), "a profile called so");
		Equal("TexGen Output - Main", SetupMaker.OutputName(pattern, "TexGen Output", "Main"), "any other as before");
		using var f = new FakeMo2();
		var setup = f.WriteSetup(("texgen", new JsonObject { ["output_mod"] = "TexGen Output - Main backup", ["disable_during"] = new JsonArray("Old_separator") }));
		var said = setup.Problems().Where(p => p.Contains("Mod Organizer", StringComparison.Ordinal)).ToList();
		Check(said.Count == 1 && said[0].EndsWith("TexGen Output - Main backup", StringComparison.Ordinal) && RunnerErrors.Find(said[0])?.Code == "TR-114", "refused, and only the one it builds into: " + string.Join(" | ", said));
		// (listed twice, by hand: Mod Organizer goes by the first line)
		var list = Path.Combine(f.ProfileDir, "modlist.txt");
		File.WriteAllText(list, "+Twice\r\n-Twice\r\n" + File.ReadAllText(list));
		Equal('+', ProfileOf(f).States()["Twice"], "the first line of two");
	}

	// work of Linux's own that takes its time is waited for; a shell Linux ended in the middle of it is not
	static void T_AShellLinuxEndedIsNotWaitedFor()
	{
		if (!OnWine()) {
			throw new NotNowException("Linux alone");
		}
		string[] Left() => Directory.GetFiles(Path.GetTempPath(), "tool runner sh *");
		var before = Left();
		Equal("done", Wine.Sh("sleep 3; echo done"), "work that takes its time");
		var sw = Stopwatch.StartNew();
		var gone = Thrown<IOException>(() => Wine.Sh("echo begun; kill -9 $$; sleep 1"), "ended in the middle of its work");
		Check(gone.Message.Contains("before its work was done", StringComparison.Ordinal) && InTime(sw.Elapsed, TimeSpan.FromSeconds(15)), $"said within seconds: {gone.Message} ({sw.Elapsed.TotalSeconds:0.0} s)");
		Equal("", string.Join(", ", Left().Except(before)), "and nothing of it is left");
	}

	// Linux's sleep is held off for as long as a run goes: by the starter's keeper where there is one, else by one of its own
	static void T_LinuxIsKeptAwake()
	{
		if (!OnWine()) {
			throw new NotNowException("Linux alone");
		}
		var dir = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "Tool Runner tests", "awake " + Guid.NewGuid().ToString("N")[..8])).FullName;
		var was = Environment.GetEnvironmentVariable(Wine.AwakeFile);
		try {
			// the starter's keeper: its file is freshened, and old again at the end
			var kept = Path.Combine(dir, "awake 1");
			File.WriteAllText(kept, "");
			File.SetLastWriteTimeUtc(kept, new DateTime(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc));
			Environment.SetEnvironmentVariable(Wine.AwakeFile, Wine.UnixPath(kept));
			Equal(null, Wine.KeepAwake(true), "the keeper is told");
			Check(DateTime.UtcNow - File.GetLastWriteTimeUtc(kept) < TimeSpan.FromMinutes(1), "its file is fresh");
			Equal(null, Wine.KeepAwake(false), "and told that the run is over");
			Check(File.Exists(kept) && File.GetLastWriteTimeUtc(kept).Year == 2000, "its file is old again, and still its own");

			// none (or one that has gone): a program of Linux's own is started, and ends with the run
			Environment.SetEnvironmentVariable(Wine.AwakeFile, Wine.UnixPath(dir) + "/gone");
			var by = Path.Combine(dir, "inhibit");
			File.WriteAllText(by, "#!/bin/sh\necho \"$1 $4\" >\"$0.said\"\nshift 4\n\"$@\"\necho ended >>\"$0.said\"\n");
			Wine.Sh("chmod +x \"$1\"", by);
			Equal(null, Wine.KeepAwake(true, by), "held off");
			Equal("--what=idle:sleep --mode=block", File.ReadAllText(by + ".said").Trim(), "for as long as it runs");
			Equal(null, Wine.KeepAwake(false), "let go");
			var sw = Stopwatch.StartNew();
			while (!File.ReadAllText(by + ".said").Contains("ended", StringComparison.Ordinal) && sw.Elapsed < TimeSpan.FromMinutes(5)) {
				Thread.Sleep(200);
			}
			Check(File.ReadAllText(by + ".said").Contains("ended", StringComparison.Ordinal), "and it has ended");

			// one that refuses is said
			File.WriteAllText(by, "#!/bin/sh\nexit 1\n");
			Check(Wine.KeepAwake(true, by)?.Contains("refused", StringComparison.Ordinal) == true, "a refusal is said");
			Wine.KeepAwake(false);
		} finally {
			Environment.SetEnvironmentVariable(Wine.AwakeFile, was);
			Directory.Delete(dir, true);
		}
	}

	// The PC checks on Linux: what stands on another computer is told, and nothing is said of guards only Windows has
	static void T_ThePcChecksKnowLinux()
	{
		foreach (var fs in new[] { "nfs4", "cifs", "smb3", "fuse.sshfs", "fuse.rclone", "9p" }) {
			Check(Wine.IsNetworkFs(fs), fs + " is on a network");
		}
		foreach (var fs in new[] { "ext4", "btrfs", "xfs", "ntfs3", "fuseblk", "fuse.mergerfs", "overlay", "zfs", "tmpfs", "" }) {
			Check(!Wine.IsNetworkFs(fs), fs + " is not");
		}
		var (here, systems) = (Wine.Here, SystemChecks.LinuxFileSystems);
		var root = Path.Combine(Path.GetTempPath(), "tool runner net " + Guid.NewGuid().ToString("N"));
		var (near, far) = (Path.Combine(root, "near"), Path.Combine(root, "far"));
		Directory.CreateDirectory(near);
		Directory.CreateDirectory(far);
		try {
			if (here) {
				var real = Wine.FileSystems([near, Path.Combine(root, "gone"), far]);
				Check(real.Count == 3 && real[0] != "" && real[1] == "" && real[2] == real[0], "asked of the real Linux: " + string.Join(" | ", real));
				Equal(0, SystemChecks.GuardedFolders().Count, "no Program Files that is guarded");
			}
			Wine.Here = true;
			SystemChecks.LinuxFileSystems = dirs => [.. dirs.Select(d => d.EndsWith("far", StringComparison.Ordinal) ? "nfs4" : "ext4")];
			var notes = new List<Issue>();
			var input = SystemChecks.ReadTrouble([("the mods", near), ("an output", far)], notes);
			Check(input.IsNetwork(far) && !input.IsNetwork(near) && notes.Count == 0, "the one on the network: " + string.Join(" | ", notes.Select(n => n.Text)));
		} finally {
			(Wine.Here, SystemChecks.LinuxFileSystems) = (here, systems);
			Directory.Delete(root, true);
		}
	}

	// Linux's own Steam, told by the number it keeps in its folder: open, closed since, and none there
	static void T_LinuxsOwnSteamIsSeen()
	{
		if (Wine.Version == null) {
			throw new NotNowException("Linux alone");
		}
		var home = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "Tool Runner tests", "a player's home " + Guid.NewGuid().ToString("N")[..8])).FullName;
		try {
			Equal<bool?>(null, Wine.SteamUp(home), "no Steam in this home: not known");
			Directory.CreateDirectory(Path.Combine(home, ".steam"));
			// (a program called steam that waits a moment)
			Wine.Sh("cp \"$(command -v sleep)\" \"$1/steam\"; \"$1/steam\" 60 >/dev/null 2>&1 & echo $! >\"$1/.steam/steam.pid\"", home);
			Equal<bool?>(true, Wine.SteamUp(home), "it is open");
			Wine.Sh("kill \"$(cat \"$1/.steam/steam.pid\")\"; sleep 0.3", home);
			Equal<bool?>(false, Wine.SteamUp(home), "it was closed");
		} finally {
			Directory.Delete(home, true);
		}
	}

	// Proton's own Steam, which a game of Steam's asks: put beside a run that was started without one, and only once
	static void T_ProtonsSteamStandsBesideTheGame()
	{
		if (Wine.Version == null || string.IsNullOrEmpty(Environment.GetEnvironmentVariable("STEAM_COMPAT_DATA_PATH"))) {
			throw new NotNowException("a Proton alone");
		}
		var had = Procs.Pids("steam.exe").Count;
		Equal(had == 0, Wine.StandInForSteam(default), "started where none stood");
		Check(!Wine.StandInForSteam(default), "one is enough");
		// (the program it was started with is over long since)
		Thread.Sleep(3000);
		Equal(Math.Max(had, 1), Procs.Pids("steam.exe").Count, "it stays");
	}

	// A link on Linux is only ever itself: deleted, it goes alone, deleted with the folder it is in it takes nothing behind it with it,
	// and moved it still points where it did. (Wine, asked for each of these, does it to what the link points at)
	static void T_ALinuxLinkIsNeverWhatItPointsAt()
	{
		if (!OnWine()) {
			throw new NotNowException("Linux alone");
		}
		using var f = new FakeMo2();
		var disk = Path.Combine(f.Root, "Other disk ü 'x' $y");
		Directory.CreateDirectory(Path.Combine(disk, "Big output", "meshes"));
		var file = Path.Combine(disk, "Big output", "meshes", "a.nif");
		File.WriteAllText(file, "kept");
		void Whole(string a_when) => Check(File.Exists(file) && File.ReadAllText(file) == "kept", a_when + ": what the link points at is whole");
		var mod = Path.Combine(f.Mods, "Has links");
		LinuxLink(Path.Combine(mod, "meshes"), Path.Combine(disk, "Big output", "meshes"));
		LinuxLink(Path.Combine(mod, "one.nif"), file);
		File.WriteAllText(Path.Combine(mod, "own.txt"), "own");
		File.SetAttributes(Path.Combine(mod, "own.txt"), FileAttributes.ReadOnly);
		// a file that is a link: moved, then deleted
		Files.Move(Path.Combine(mod, "one.nif"), Path.Combine(f.Root, "moved.nif"));
		Whole("the linked file moved");
		Check(!File.Exists(Path.Combine(mod, "one.nif")) && File.ReadAllText(Path.Combine(f.Root, "moved.nif")) == "kept", "it is at its new place, and there only");
		Files.Delete(Path.Combine(f.Root, "moved.nif"));
		Whole("the linked file deleted");
		Check(!File.Exists(Path.Combine(f.Root, "moved.nif")), "it is gone");
		// a folder with a link in it, moved and deleted
		var park = Path.Combine(f.Root, "Park", "Has links");
		Files.MoveDirectory(mod, park);
		Whole("its folder moved");
		Check(!Directory.Exists(mod) && File.Exists(Path.Combine(park, "meshes", "a.nif")), "the link went with it");
		Files.DeleteDir(park);
		Whole("its folder deleted");
		Check(!Directory.Exists(park), "the folder is gone, a read-only file with it");
		// an output mod that is itself a link: out of the way and back
		var output = Path.Combine(f.Mods, "Linked output");
		LinuxLink(output, Path.Combine(disk, "Big output"));
		Files.MoveDirectory(output, park);
		Whole("a linked mod moved");
		Check(!Directory.Exists(output) && File.Exists(Path.Combine(park, "meshes", "a.nif")), "it is out of the way");
		Files.MoveDirectory(park, output);
		Whole("and back");
		Check(Files.IsLink(output) && File.Exists(Path.Combine(output, "meshes", "a.nif")), "still a link, still to that place");
		Files.DeleteDir(output);
		Whole("a linked mod deleted");
		Check(!Directory.Exists(output), "the link is gone");
	}

	// a tool's error is told from its own line on (this log is the real DynDOLOD's, without its resources)
	static void T_AToolsErrorIsToldFromItsLineOn()
	{
		const string log = "Program: Z:\\DynDOLOD\\DynDOLODx64.exe, Version: 3.0.0.222, Date: 2026-11-25 11:19:25\r\nExternal: Z:\\DynDOLOD\\Edit Scripts\\Texconvx64.exe, Version: 1.0.0.0\r\n" +
			"Error: DynDOLOD Resources SE version information not found. Verify correct installation.\r\n";
		Equal("DynDOLOD Resources SE version information not found. Verify correct installation.", XLodGenStep.ErrorOf(log), "the error, without what stands before it");
		Equal("no such line", XLodGenStep.ErrorOf("no such line\r\n"), "a log without one, whole");
		Equal("last", XLodGenStep.ErrorOf("Error: first\r\nError: last"), "the last of several");
	}

	// the folder a tool of a mod starts in, as Mod Organizer names it to Windows: in the game's Data, without the mod's own name
	static void T_AToolInAModStartsWhereTheGameSeesIt()
	{
		Equal(@"C:\Game\Data\Nemesis_Engine", Mo2Control.StartFolderIn(@"C:\MO2\mods", @"C:\Game\Data", @"C:\MO2\mods\Nemesis\Nemesis_Engine"), "a tool in a mod");
		Equal(@"C:\Game\Data\tools\x", Mo2Control.StartFolderIn(@"C:\MO2\mods", @"C:\Game\Data", "C:/MO2/MODS/A mod/tools/x"), "however its folder is written");
		Equal<string?>(null, Mo2Control.StartFolderIn(@"C:\MO2\mods", @"C:\Game\Data", @"C:\MO2\mods\Nemesis"), "the mod's own folder is Data itself, which is there");
		Equal<string?>(null, Mo2Control.StartFolderIn(@"C:\MO2\mods", @"C:\Game\Data", @"C:\Tools\DynDOLOD"), "a tool of its own place");
		Equal<string?>(null, Mo2Control.StartFolderIn(@"C:\MO2\mods", @"C:\Game\Data", ""), "none named");
	}

	// a run whose program is gone is shown as cut off: its record says "running" for good, and the window counted on
	static void T_ARunThatIsGoneIsNotAtWork()
	{
		var started = DateTime.Now.AddMinutes(-9);
		var j = new Journal { SetupFile = "a.json", Folder = "f", Started = started, State = RunState.Running, Pid = 0,
			Steps = [new StepRecord { Key = "xlodgen", State = StepState.Done, Started = started, Ended = started.AddMinutes(2) }, new StepRecord { Key = "texgen", State = StepState.Running, Started = started.AddMinutes(3) }, new StepRecord { Key = "dyndolod" }] };
		Check(j.Gone(j.Steps[1]) && !j.Gone(j.Steps[0]) && !j.Gone(j.Steps[2]), "the step it was at, and that one alone");
		Equal(started.AddMinutes(3), j.LastKnown, "the last it wrote down");
		var ran = LastRuns.Of([j], "a.json")["texgen"];
		var section = new LastRuns.Section("texgen", ran.Latest, ran.LastDone, null);
		Check(LastRuns.Line(section).Contains("cut off", StringComparison.Ordinal), LastRuns.Line(section));
		Equal("  a line|  TexGen done in 8 s", string.Join("|", LastRuns.Detail(section, "P", ["a line", "=== TexGen done in 8 s ==="]).TakeLast(2)), "the card's lines, without the log's frame");
		Check(LastRuns.Detail(section, "P", [])[0] is { } first && first.Contains("cut off", StringComparison.Ordinal) && !first.Contains("Running now", StringComparison.Ordinal), LastRuns.Detail(section, "P", [])[0]);
	}

	// a run cut off in the middle of a tool: what the tool left in overwrite would win over the outputs the put-back switches on
	// again, so it goes to the run's backup - the player's files, and what came once the run was dead, stay
	static void T_ACutOffToolsFilesLeaveTheOverwrite()
	{
		foreach (var game in new[] { false, true }) {
			using var f = new FakeMo2();
			var ow = f.Overwrite;
			string At(string a_name) => Path.Combine(ow, a_name);
			Directory.CreateDirectory(At("SKSE"));
			File.WriteAllText(At("mine.esp"), "the player's");
			File.WriteAllText(At(@"SKSE\settings.ini"), "before");
			File.SetLastWriteTimeUtc(At(@"SKSE\settings.ini"), DateTime.UtcNow.AddHours(-3));
			StepRegistry.Replace(new FakeStep("landscapefixer", (ctx, s) => {
				var began = DateTime.UtcNow.AddHours(-14).AddMinutes(-5);
				OverwriteRecord.Write(ctx.Journal.Folder, "landscapefixer", began, ow, Runner.OverwriteFiles(ctx));
				if (game) {
					ctx.GameLaunched = DateTime.Now;
				}
				File.WriteAllText(At("half.esp"), "half writ");
				File.WriteAllText(At(@"SKSE\settings.ini"), "after");
				OverwriteRecord.Beat(ctx.Journal.Folder);
				ctx.Journal.Pid = 999999;
				ctx.Journal.Save();
				throw new CrashForTest();
			}));
			f.WriteSetup(("landscapefixer", new JsonObject { ["output_mod"] = "Output A" }));
			try {
				RunUntilCrash(f);
			} catch (CrashForTest) {
			}
			File.WriteAllText(At("later.esp"), "since");
			File.SetLastWriteTimeUtc(At("later.esp"), DateTime.UtcNow.AddMinutes(5));
			var j = Journal.Interrupted(Runner.RunsDir(f.Data))!;
			// (cut off yesterday evening, put back this morning)
			var died = DateTime.Now.AddHours(-14);
			File.SetLastWriteTime(j.File, died);
			foreach (var file in new[] { "half.esp", @"SKSE\settings.ini" }) {
				File.SetCreationTime(At(file), died);
				File.SetLastWriteTime(At(file), died);
			}
			File.SetLastWriteTime(Path.Combine(j.Folder, OverwriteRecord.FileName), died.AddSeconds(3));
			Equal(RunState.Restored, Runner.Restore(j).State, "put back");
			Equal(died.AddSeconds(3), j.Ended!.Value, "it ended when it died, not when it was put back");
			Check(!File.Exists(At("half.esp")) && File.ReadAllText(Path.Combine(j.BackupDir, "unfinished", "overwrite", "half.esp")) == "half writ", "the tool's file is in the run's backup");
			Check(File.Exists(At("mine.esp")), "the player's file stays");
			Equal(game, File.Exists(At(@"SKSE\settings.ini")), "a file of theirs that changed: the game's rewrite of it stays, a tool's goes with the rest");
			Check(File.Exists(At("later.esp")) && j.Notes.Any(n => n.Contains("later.esp", StringComparison.Ordinal)), "what came after the run was cut off stays, and is named: " + string.Join(" | ", j.Notes));
			Check(OverwriteRecord.Read(j.Folder) == null, "nothing left to look at again");
			Check(File.ReadAllText(Path.Combine(j.Folder, RunLog.SimpleName)).Contains("Put back after an interrupted run", StringComparison.Ordinal), "the simple log says how it ended");
		}
	}

	// The run died and its tool went on alone, writing: the put-back ends the tool it has on record, and what that one wrote after the
	// run's last sign of life is its work all the same - left in overwrite, it won over the outputs just put back
	static void T_ACutOffToolThatWentOnTakesItsFilesWithIt()
	{
		using var f = new FakeMo2();
		var ow = f.Overwrite;
		using var tool = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "PING.EXE"), "-n 120 127.0.0.1") { UseShellExecute = false, CreateNoWindow = true })!;
		using var end = new StandIn(tool);
		var began = Procs.StartTime(tool.Id) ?? throw new InvalidOperationException("the stand-in's start time could not be read");
		StepRegistry.Replace(new FakeStep("landscapefixer", (ctx, s) => {
			OverwriteRecord.Write(ctx.Journal.Folder, "landscapefixer", began.AddSeconds(-1), ow, Runner.OverwriteFiles(ctx));
			ctx.Journal.AddProgram(tool.Id, began, "PING.EXE");
			ctx.Journal.Pid = 999999;
			ctx.Journal.Save();
			throw new CrashForTest();
		}));
		f.WriteSetup(("landscapefixer", new JsonObject { ["output_mod"] = "Output A" }));
		try {
			RunUntilCrash(f);
		} catch (CrashForTest) {
		}
		var j = Journal.Interrupted(Runner.RunsDir(f.Data))!;
		File.SetLastWriteTimeUtc(Path.Combine(j.Folder, OverwriteRecord.FileName), began);
		var late = Path.Combine(ow, "late.esp");
		File.WriteAllText(late, "written on alone");
		File.SetLastWriteTimeUtc(late, began.AddMinutes(3));
		Equal(RunState.Restored, Runner.Restore(j).State, "put back");
		Check(tool.WaitForExit(10_000), "the tool on record is ended");
		Check(!File.Exists(late) && File.Exists(Path.Combine(j.BackupDir, "unfinished", "overwrite", "late.esp")), "and its late file is in the run's backup: " + string.Join(" | ", j.Notes));
	}

	// the program's folder moved to another place by hand: its runs are still its setups' runs, a setup's backups are made where
	// the folder stands, and what lies outside it is left alone
	static void T_AMovedProgramFolderKeepsItsHistory()
	{
		var top = Path.Combine(Path.GetTempPath(), "Tool Runner tests", "moved " + Guid.NewGuid().ToString("N")[..8]);
		string Data(string a_place) => Path.Combine(top, a_place, "Tool Runner Data");
		string SetupIn(string a_data) => Path.Combine(a_data, "Setups", "Mine.json");
		void Make(string a_data, string? a_runOf = null)
		{
			Directory.CreateDirectory(Path.Combine(a_data, "Setups"));
			File.WriteAllText(SetupIn(a_data), new JsonObject { ["name"] = "Mine", ["mo2"] = new JsonObject { ["exe"] = @"D:\MO2\ModOrganizer.exe" }, ["backups"] = Path.Combine(a_data, "Backups"), ["steps"] = new JsonArray() }.ToJsonString());
			var j = new Journal { Id = "1", Folder = Path.Combine(a_data, "Runs", "2026-12-01 Mine"), SetupFile = a_runOf ?? SetupIn(a_data), SetupName = "Mine", Mo2Exe = @"D:\MO2\ModOrganizer.exe",
				BackupDir = Path.Combine(a_data, "Backups", "2026-12-01 Mine"), State = RunState.Finished };
			Directory.CreateDirectory(j.Folder);
			j.Save();
		}
		void Stands(string a_data, string a_what)
		{
			var j = Journal.All(Runner.RunsDir(a_data)).Single();
			Equal(SetupIn(a_data), j.SetupFile, a_what + ": the run is that setup's");
			Equal(Path.Combine(a_data, "Backups", "2026-12-01 Mine"), j.BackupDir, a_what + ": its backup");
			Equal(Path.Combine(a_data, "Backups"), Setup.Load(SetupIn(a_data)).BackupDir, a_what + ": where the setup's next ones go");
			Equal(@"D:\MO2\ModOrganizer.exe", j.Mo2Exe, a_what + ": what lies elsewhere stays");
		}
		try {
			DataFolder.Settle(Data("nothing here"));
			Check(!Directory.Exists(Data("nothing here")), "no folder is made");
			// one from a version before the mark: read off its newest run
			Make(Data("a"));
			Directory.CreateDirectory(Path.Combine(top, "b"));
			Directory.Move(Data("a"), Data("b"));
			DataFolder.Settle(Data("b"));
			Stands(Data("b"), "moved once");
			// from then on by its mark, also with no run to read it off
			var before = File.GetLastWriteTimeUtc(SetupIn(Data("b")));
			DataFolder.Settle(Data("b"));
			Equal(before, File.GetLastWriteTimeUtc(SetupIn(Data("b"))), "standing still, nothing is written");
			Directory.CreateDirectory(Path.Combine(top, "c"));
			Directory.Move(Data("b"), Data("c"));
			DataFolder.Settle(Data("c"));
			Stands(Data("c"), "moved again");
			// copied: the copy's records are its own, the first folder's stay as they are
			foreach (var file in Directory.GetFiles(Data("c"), "*", SearchOption.AllDirectories)) {
				var to = Path.Combine(Data("d"), Path.GetRelativePath(Data("c"), file));
				Directory.CreateDirectory(Path.GetDirectoryName(to)!);
				File.Copy(file, to);
			}
			DataFolder.Settle(Data("d"));
			Stands(Data("d"), "a copy");
			Stands(Data("c"), "the one it was made of");
			// a run of a setup kept somewhere else says nothing of where this folder stood
			var other = Path.Combine(top, "elsewhere", "Setups", "Mine.json");
			Make(Data("e"), other);
			DataFolder.Settle(Data("e"));
			Equal(other, Journal.All(Runner.RunsDir(Data("e"))).Single().SetupFile, "a setup's file elsewhere");
		} finally {
			Files.DeleteDir(top);
		}
	}

	// one Mod Organizer reached by two paths (a folder that is a link to where it really is) is one, and no reason to refuse a start
	static void T_AModOrganizerBehindALinkIsTheSameOne()
	{
		using var f = new FakeMo2();
		var linked = Path.Combine(f.Root, "a link to it");
		Check(!Files.SamePlace(f.Exe, Path.Combine(f.Root, "Another", "ModOrganizer.exe")) && Files.SamePlace(f.Exe, f.Exe.ToUpperInvariant()), "one that is not there is another; the same path is the same");
		var other = Path.Combine(f.Root, "Another MO2", "ModOrganizer.exe");
		Directory.CreateDirectory(Path.GetDirectoryName(other)!);
		File.Copy(f.Exe, other);
		Equal(1, SystemChecks.OtherMo2([other], f.Exe).Count(), "a second one stops a start");
		try {
			Junction(linked, Path.GetDirectoryName(f.Exe)!);
		} catch (IOException e) {
			throw new NotNowException($"no junction could be made here: the link part is skipped - {e.Message}");
		}
		var through = Path.Combine(linked, Path.GetFileName(f.Exe));
		Check(File.Exists(through) && Files.SamePlace(through, f.Exe) && !Files.SamePath(through, f.Exe), "two paths, one file");
		Equal(0, SystemChecks.OtherMo2([through], f.Exe).Count() + SystemChecks.OtherMo2([f.Exe], through).Count(), "either way round it is ours");
		// a running one, started by the other path
		File.Copy(Path.Combine(Environment.SystemDirectory, "cmd.exe"), f.Exe, true);
		using var open = Process.Start(new ProcessStartInfo(f.Exe) { Arguments = "/d /q /k", UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true })!;
		try {
			f.WriteSetup();
			Check(new Mo2Control(Mo2Instance.Load(through, linked), "Test", RunLog.Null).Pids().Contains(open.Id), "and it is the run's to see and close");
		} finally {
			open.Kill();
			open.WaitForExit();
			Files.DeleteDir(linked);
		}
	}

	// Two windows of the program on one setup (or an editor beside it): the one that saves second never writes its older copy
	// over the first one's change
	static void T_AWindowDoesNotSaveOverAnothersChange()
	{
		using var f = new FakeMo2();
		var file = f.WriteSetup(("synthesis", new JsonObject()), ("texgen", new JsonObject())).File;
		var copies = Path.Combine(f.Data, "Setup backups");
		string? Save(Setup a_s)
		{
			var text = a_s.Text();
			var why = ToolRunner.App.MainViewModel.WriteSetup(f.Data, a_s.File, text, copies, a_s.ChangedOutside);
			if (why == null) {
				a_s.OnFile = text;
			}
			return why;
		}
		var (one, two) = (Setup.Load(file), Setup.Load(file));
		Check(!one.ChangedOutside() && !two.ChangedOutside(), "read and not touched");
		((JsonObject)one.Root["steps"]![0]!)["on"] = false;
		Equal<string?>(null, Save(one), "the first saves");
		((JsonObject)two.Root["steps"]![1]!)["on"] = false;
		Equal(Setup.ChangedOutsideText, Save(two), "the second is told");
		Equal("texgen", string.Join(",", Setup.Load(file).EnabledSteps.Select(s => s.Key)), "and the first one's change stands");
		// read again, the change goes in; the first one's own next save is no outside change to itself until then
		two = Setup.Load(file);
		((JsonObject)two.Root["steps"]![1]!)["on"] = false;
		Equal<string?>(null, Save(two), "read again, it saves");
		Equal<string?>(null, Save(two), "and again, over its own");
		Equal(0, Setup.Load(file).EnabledSteps.Count, "both changes are in the file");
		Check(one.ChangedOutside(), "now the first is behind");
		one.Save();
		Check(!one.ChangedOutside(), "a setup knows what it wrote itself");
		File.Delete(file);
		Check(!one.ChangedOutside(), "a file that is gone holds no one's change");
	}

	// What a new setup starts with: which steps are on, what is switched on for a tool, and how it tells of itself
	static void T_ANewSetupStartsAsItShould()
	{
		using var f = new FakeMo2();
		var ini = Path.Combine(f.Instance, "ModOrganizer.ini");
		var tools = new[] { "TexGenx64.exe", "xLODGenx64.exe", "AnvilLOD.exe" };
		foreach (var t in tools) {
			File.WriteAllText(Path.Combine(f.Root, t), "");
		}
		File.WriteAllText(ini, File.ReadAllText(ini).Replace("size=1\r\n", $"size={tools.Length + 1}\r\n" + string.Concat(tools.Select((t, i) =>
			$"{i + 2}\\title={Path.GetFileNameWithoutExtension(t)}\r\n{i + 2}\\binary={Path.Combine(f.Root, t).Replace('\\', '/')}\r\n{i + 2}\\arguments=\r\n")), StringComparison.Ordinal));
		var listed = Path.Combine(f.ProfileDir, "modlist.txt");
		var was = File.ReadAllText(listed);
		File.WriteAllText(listed, was.Replace("+Base Mod", "-Grass Cache_separator\r\n-xLODGen Resources_separator\r\n-xLODGen Resource - Terrain\r\n+Base Mod", StringComparison.Ordinal));
		var made = SetupMaker.Make(f.Exe, f.Instance, "Test", "New", f.Data);
		Equal("cleansave off, xlodgen on, texgen on, anvillod off, playsave off", string.Join(", ", made.Steps.Select(s => $"{s.Key} {(s.On ? "on" : "off")}")), "its steps");
		Equal("xLODGen Resource - Terrain", string.Join("|", new StepSettings(made.StepSettings("xlodgen")!).List("enable_during")), "the mod, never the separator over it");
		Check(made.AlertNotification && made.AlertSound && !made.AlertFlash, "a notice and a sound, no flashing");
		Equal(false, made.StepSettings("cleansave")!["dyndolod_off"]!.GetValue<bool>(), "no DynDOLOD DLL in the profile");
		// a ticked mod with DynDOLOD's own DLL: the clean save switches it off meanwhile; one that is not ticked is not on to begin with
		f.Mod("DynDOLOD DLL");
		Directory.CreateDirectory(Path.Combine(f.Mods, "DynDOLOD DLL", "SKSE", "Plugins"));
		File.WriteAllText(Path.Combine(f.Mods, "DynDOLOD DLL", "SKSE", "Plugins", "DynDOLOD.dll"), "");
		foreach (var (mark, off) in new[] { ('+', true), ('-', false) }) {
			File.WriteAllText(listed, was.Replace("+Base Mod", $"{mark}DynDOLOD DLL\r\n+Base Mod", StringComparison.Ordinal));
			Equal(off, SetupMaker.Make(f.Exe, f.Instance, "Test", "New", f.Data).StepSettings("cleansave")!["dyndolod_off"]!.GetValue<bool>(), "the DLL's mod " + mark);
		}
	}

	// The lines of a run's summary that are there only when there is something to say
	static void T_TheSummarySaysOnlyWhatIsSo()
	{
		static Journal Run() => new() { State = RunState.Stopped, Started = DateTime.Now.AddMinutes(-5), Ended = DateTime.Now, BackupDir = @"D:\Backups\one",
			Steps = [new StepRecord { Key = "texgen", Name = "TexGen", State = StepState.Done }, new StepRecord { Key = "dyndolod", Name = "DynDOLOD", State = StepState.Stopped }] };
		static string? Row(Journal a_j, string a_label) => RunSummary.Of(a_j).Rows.Where(r => r.Label == a_label).Select(r => r.Text).SingleOrDefault();
		var j = Run();
		Equal("1 of 2 finished; DynDOLOD was stopped", Row(j, "Steps"), "only the stopped one is called stopped");
		Equal(null, Row(j, "Kept off"), "nothing was replaced");
		Equal(null, Row(j, "Old outputs"), "nothing is in its backup");
		j.Retire.Add("Old DynDOLOD");
		j.Parked.Add(new ParkRecord { From = @"D:\MO2\mods\X", To = @"D:\Backups\one\outputs\X", Replaced = true });
		Check(Row(j, "Kept off")?.StartsWith("Old DynDOLOD - ", StringComparison.Ordinal) == true && Row(j, "Old outputs")?.Contains(@"D:\Backups\one", StringComparison.Ordinal) == true, "what it replaced, and where the old ones are");
		j.Undone = true;
		Check(Row(j, "Kept off") == null && Row(j, "Old outputs") == null, "neither once the run is undone");
	}

	// Two windows of the program, one file of what they remember: each puts in what it changed itself, and nothing of the
	// other's goes back to how it stood when this one started
	static void T_TwoWindowsKeepWhatEachRemembers()
	{
		using var f = new FakeMo2();
		var kept = Path.Combine(f.Root, "window.json");
		File.WriteAllText(kept, """{"test.theme":"light","test.width":640}""");
		string Now() => string.Join(" ", JsonNode.Parse(File.ReadAllText(kept))!.AsObject().OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => $"{p.Key}={p.Value}"));
		ToolRunner.App.UiState.FileForTests = kept;
		try {
			Equal("light", ToolRunner.App.UiState.Text("test.theme"), "read at the start");
			// (the other window)
			File.WriteAllText(kept, """{"test.theme":"dark","test.width":640,"test.allowed":"abc"}""");
			ToolRunner.App.UiState.Set("test.width", 800);
			ToolRunner.App.UiState.Save();
			Equal("test.allowed=abc test.theme=dark test.width=800", Now(), "its own change is in, the other window's stand");
			Equal("dark", ToolRunner.App.UiState.Text("test.theme"), "and this window knows them from then on");
			// a write that failed keeps its change for the next one
			File.Delete(kept);
			Directory.CreateDirectory(kept);
			ToolRunner.App.UiState.Set("test.width", 900);
			ToolRunner.App.UiState.Save();
			Directory.Delete(kept);
			File.WriteAllText(kept, """{"test.width":1}""");
			ToolRunner.App.UiState.Save();
			Equal("test.allowed=abc test.theme=dark test.width=900", Now(), "the change of the write that failed");
			// a file that does not read is written whole
			File.WriteAllText(kept, "{ not json");
			ToolRunner.App.UiState.Set("test.width", 1000);
			ToolRunner.App.UiState.Save();
			Equal("test.allowed=abc test.theme=dark test.width=1000", Now(), "over a damaged one");
		} finally {
			ToolRunner.App.UiState.FileForTests = null;
		}
	}

	// the cut-off step's tool that went on alone, told from what else runs under Mod Organizer at the put-back
	static void T_AToolThatOutlivedItsRunIsKnown()
	{
		var began = DateTime.UtcNow.AddMinutes(-10);
		var alive = began.AddMinutes(6);
		var was = (new OverwriteRecord { Step = "synthesis", Began = began }, alive);
		bool Seen(DateTime a_start, bool a_goesOn = false, DateTime? a_other = null)
		{
			var met = new Dictionary<int, DateTime> { [4100] = a_start };
			if (a_other is { } o) {
				met[4200] = o;
			}
			return OverwriteRecord.ToolSeen(was, met, p => a_goesOn ? met[p] : p == 4100 ? a_start.AddHours(1) : null);
		}
		Check(Seen(began.AddMinutes(1)), "begun in the step and over (its number is another's by now)");
		Check(Seen(alive.AddSeconds(5)), "asked for by the run, begun just after it died");
		Check(!Seen(alive.AddMinutes(1)), "a program of the player's, begun later");
		Check(!Seen(began.AddMinutes(-3)), "one that ran before the step");
		Check(!Seen(began.AddMinutes(1), true), "one that is still at work");
		Check(!Seen(began.AddMinutes(1), false, alive.AddMinutes(2)), "a program of the player's beside it, begun later: what is new may be theirs");
		Check(Seen(began.AddMinutes(1), false, began.AddHours(-1)), "one that was there all along changes nothing");
		Check(!OverwriteRecord.ToolSeen(was, new Dictionary<int, DateTime>(), _ => null), "none was seen");
	}

	// Mod Organizer gone before the tool it was asked for came: started again and asked once more, never waited for to the end
	// of the limit - and one that goes every time is said to
	static void T_ALostModOrganizerIsStartedAgain() => FastReady(() => {
		var was = Mo2Control.GoneGrace;
		Mo2Control.GoneGrace = TimeSpan.FromMilliseconds(300);
		try {
			foreach (var dies in new[] { 1, 2, 3 }) {
				using var f = new FakeMo2();
				bool open = true, tool = false;
				int asked = 0, started = 0;
				var c = new Mo2Control(Mo2Instance.Load(f.Exe, f.Instance), "Test", RunLog.Null) {
					RunningProbe = () => open,
					ReadyProbe = () => new(open, open, TimeSpan.Zero, null),
					Launch = (cmd, _) => {
						if (!cmd.Contains(" run ", StringComparison.Ordinal)) {
							++started;
							open = true;
						} else if (++asked <= dies) {
							open = false;
						} else {
							tool = true;
						}
						return 1;
					},
				};
				var clock = Stopwatch.StartNew();
				int? Ask() => c.LaunchTool("ModOrganizer.exe run -e Tool", () => tool ? 4242 : 0, TimeSpan.FromHours(1), default);
				if (dies < 3) {
					Equal<int?>(4242, Ask(), "the tool");
					Equal($"{dies + 1} asked, {dies} started", $"{asked} asked, {started} started", "one more start and request for each it died under");
				} else {
					var why = Thrown<StepFailedException>(() => Ask(), "gone three times").Message;
					Check(why.Contains("closed 3 times", StringComparison.Ordinal) && RunnerErrors.Find(why)?.Code == "TR-403", why);
				}
				Check(clock.Elapsed < TimeSpan.FromMinutes(20), "and never the whole limit: " + clock.Elapsed);
			}
		} finally {
			Mo2Control.GoneGrace = was;
		}
	});

	// a new master plugin where the player has no other: plugins.txt, which leaves the game's own masters out, and loadorder.txt
	// say the same place - before the plugins, below the list's comment
	static void T_AFirstMasterStandsBeforeThePlugins()
	{
		using var f = new FakeMo2();
		string Of(string a_file) => string.Join(" ", File.ReadAllLines(Path.Combine(f.ProfileDir, a_file)));
		void Lists()
		{
			File.WriteAllText(Path.Combine(f.ProfileDir, "plugins.txt"), "# comment\r\n*BaseMod.esp\r\n*OutA.esp\r\n");
			File.WriteAllText(Path.Combine(f.ProfileDir, "loadorder.txt"), "# comment\r\nSkyrim.esm\r\nBaseMod.esp\r\nOutA.esp\r\n");
		}
		var listed = Path.Combine(f.ProfileDir, "modlist.txt");
		File.WriteAllText(listed, File.ReadAllText(listed).Replace("+Master Mod", "+New Masters", StringComparison.Ordinal));
		f.Mod("New Masters", ("New1.esm", true, []), ("New2.esp", true, ["New1.esm"]));
		Lists();
		ProfileOf(f).ActivatePlugins(["New Masters"]);
		Equal("# comment *New1.esm *New2.esp *BaseMod.esp *OutA.esp", Of("plugins.txt"), "in plugins.txt");
		Equal("# comment Skyrim.esm New1.esm New2.esp BaseMod.esp OutA.esp", Of("loadorder.txt"), "in loadorder.txt");
		// a setup's own rule says "below the last master"
		Lists();
		foreach (var (file, star) in new[] { ("plugins.txt", "*"), ("loadorder.txt", "") }) {
			File.AppendAllText(Path.Combine(f.ProfileDir, file), star + "New1.esm\r\n");
		}
		ProfileOf(f).PlacePlugins([new Profile.PlaceRule("New1.esm", "last_master")]);
		Equal("# comment *New1.esm *BaseMod.esp *OutA.esp", Of("plugins.txt"), "by the rule, in plugins.txt");
		Equal("# comment Skyrim.esm New1.esm BaseMod.esp OutA.esp", Of("loadorder.txt"), "by the rule, in loadorder.txt");
	}

	// small things of the lists and pages that no other test would miss
	static void T_WhatIsSaidOfASetupIsAboutThatSetup()
	{
		using var f = new FakeMo2();
		var mo2 = Mo2Instance.Load(f.Exe, f.Instance);
		var setup = f.WriteSetup(("grass", new JsonObject()), ("xlodgen", new JsonObject()));
		// the page for Community Shaders only where it is used, and only for the steps it is about
		string First(string a_step) => LodGuide.DocsFor(setup, mo2, a_step).Select(d => d.Url).FirstOrDefault() ?? "";
		var (grass, terrain) = (First("grass"), First("xlodgen"));
		Equal(null, LodGuide.SetupNote(setup, mo2, "grass"), "nothing to say without it");
		f.Mod("Community Shaders");
		Directory.CreateDirectory(Path.Combine(f.Mods, "Community Shaders", "SKSE", "Plugins"));
		File.WriteAllText(Path.Combine(f.Mods, "Community Shaders", "SKSE", "Plugins", "CommunityShaders.dll"), "");
		var list = Path.Combine(f.ProfileDir, "modlist.txt");
		var was = File.ReadAllText(list);
		File.WriteAllText(list, was.Replace("+Base Mod", "+Community Shaders\r\n+Base Mod", StringComparison.Ordinal));
		Check(First("grass") != grass && First("grass") == First("dyndolod") && First("xlodgen") == terrain, $"its page first, for grass: {First("grass")}, not for terrain: {First("xlodgen")}");
		Check(LodGuide.SetupNote(setup, mo2, "grass") != null && LodGuide.SetupNote(setup, mo2, "xlodgen") == null, "its note the same");
		File.WriteAllText(list, was);

		// a profile that is gone is a change of its own; a history set aside counts from the day it was set aside
		DateTime day = new(2026, 11, 3, 10, 0, 0, DateTimeKind.Local);
		var (before, after) = (new Mo2Changes.Look { Taken = day }, new Mo2Changes.Look { Taken = day.AddDays(1) });
		before.Profiles["Test"] = [];
		before.Profiles["Old one"] = [];
		after.Profiles["Test"] = [];
		Equal("Old one: profile removed", string.Join(" | ", Mo2Changes.Between(before, after, "x").Select(c => $"{c.Mod}: {c.What}")), "the profile that went");
		Mo2Changes.Record(mo2, f.Data, Mo2Changes.Outside);
		var dir = Mo2Changes.Dir(f.Data, mo2);
		var began = Mo2Changes.WatchedSince(dir)!.Value;
		File.WriteAllText(Path.Combine(dir, "changes unreadable 2020-01-01 00-00-00.json"), "x");
		File.WriteAllText(Path.Combine(dir, "changes unreadable by hand.json"), "x");
		Equal(began, Mo2Changes.Snapshot(mo2, f.Data, "Test").WatchedSince!.Value, "one set aside before the watch began changes nothing, nor one of another name");
		File.WriteAllText(Path.Combine(dir, "changes unreadable 2090-01-01 00-00-00.json"), "x");
		Equal(2090, Mo2Changes.Snapshot(mo2, f.Data, "Test").WatchedSince!.Value.Year, "a later one: whole only since then");
	}

	// Pandora's settings are written where it reads them: beside its program, seen as Mod Organizer shows it
	static void T_PandoraReadsItsSettingsBesideItself()
	{
		using var f = new FakeMo2();
		var mo2 = Mo2Instance.Load(f.Exe, f.Instance);
		const string exe = "Pandora Behaviour Engine+.exe";
		void Is(string a_file, string? a_program, string a_what) => Equal(a_file, PandoraStep.SettingsFile(mo2, a_program), a_what);
		var overwrite = Path.Combine(f.Overwrite, "Settings.json");
		Is(overwrite, Path.Combine(f.Mods, "Pandora", exe), "installed as a mod: in the game's Data, so in the overwrite");
		Is(Path.Combine(f.Overwrite, "Tools", "Pandora", "Settings.json"), Path.Combine(f.Mods, "Pandora", "Tools", "Pandora", exe), "a folder inside a mod is that folder in Data");
		Is(Path.Combine(f.Root, "Pandora", "Settings.json"), Path.Combine(f.Root, "Pandora", exe), "a folder of its own: that very folder");
		Is(Path.Combine(f.Mods + " of mine", "Settings.json"), Path.Combine(f.Mods + " of mine", exe), "a folder whose name begins like the mods folder's is none of them");
		Is(overwrite, Path.Combine(f.Game, "Data", exe), "unpacked into Data itself");
		Is(Path.Combine(f.Overwrite, "P", "Settings.json"), Path.Combine(f.Overwrite, "P", exe), "or into the overwrite");
		Is(Path.Combine(f.Game, "Settings.json"), Path.Combine(f.Game, exe), "the game's folder outside Data is shown as it is");
		Is(overwrite, null, "not in the list any more: as before");

		// the patches the player ticked lie where their own settings had it build
		f.WriteSetup(("pandora", new JsonObject()));
		var ctx = StepContext(f, "pandora");
		var own = Path.Combine(f.Root, "My output");
		var ticked = PandoraStep.Picks(own);
		Directory.CreateDirectory(Path.GetDirectoryName(ticked)!);
		File.WriteAllText(ticked, "[]");
		Equal(ticked, PandoraStep.NewestPicks(PandoraStep.SavedPicks(ctx, "Output A", own)), "found there");
		Equal(null, PandoraStep.NewestPicks(PandoraStep.SavedPicks(ctx, "Output A", "not a whole path")), "a path that is none is passed over");
	}

	// a file written into the overwrite for one step goes with the folders made for it, and with nothing else
	static void T_AStepsFileLeavesNoEmptyFoldersInTheOverwrite()
	{
		using var f = new FakeMo2();
		f.WriteSetup(("pandora", new JsonObject()));
		string In(params string[] a_parts) => Path.Combine([f.Overwrite, .. a_parts]);
		Directory.CreateDirectory(In("Tools", "Theirs"));
		File.WriteAllText(In("Tools", "Theirs", "a.txt"), "mine");
		var beside = Path.Combine(f.Root, "Tool", "Sub", "Settings.json");
		var ctx = StepContext(f, "pandora");
		foreach (var file in new[] { In("Tools", "Pandora", "Deep", "Settings.json"), In("Settings.json"), beside }) {
			StepKit.KeepFile(ctx, file);
			Files.WriteAtomic(file, "{}");
			Equal(0, StepKit.PutFilesBack(ctx, file).Count, "taken away again");
			Check(!File.Exists(file), "gone: " + file);
		}
		Check(!Directory.Exists(In("Tools", "Pandora")) && File.Exists(In("Tools", "Theirs", "a.txt")) && Directory.Exists(f.Overwrite), "its folders went, the player's and the overwrite itself stay");
		Check(Directory.Exists(Path.GetDirectoryName(beside)), "a folder outside the overwrite is a tool's own");
	}

	// a mod the player installed since a run stays where they put it: its place says what it wins over
	static void T_AnUndoKeepsThePlaceOfAModInstalledSince()
	{
		static string Kept(string[] a_saved, string[] a_now, params string[] a_added) => System.Text.Encoding.UTF8.GetString(Profile.KeepAdded(System.Text.Encoding.UTF8.GetBytes(string.Join("\n", a_saved)),
			a_now.Where(l => l[0] is '+' or '-').ToDictionary(l => l[1..], l => l[0], StringComparer.OrdinalIgnoreCase), a_added, a_now)).Replace('\n', ' ');
		string[] saved = ["#", "+A", "+B", "-Group_separator", "*DLC"];
		Equal("# +A +New +B -Group_separator *DLC", Kept(saved, ["#", "+A", "+New", "+B", "-Group_separator", "*DLC"], "New"), "between two");
		Equal("# +A +N2 -N1 +B -Group_separator *DLC", Kept(saved, ["#", "+A", "+N2", "-N1", "+B", "-Group_separator", "*DLC"], "N1", "N2"), "two beside each other, each with its own state");
		Equal("# +A +New +B -Group_separator *DLC", Kept(saved, ["#", "+New", "+Gone since", "+b", "+A", "-Group_separator", "*DLC"], "New"), "above the nearest one below it that was there, wherever that one stood then");
		Equal("# +A +B -Group_separator *DLC +New", Kept(saved, ["#", "+A", "+B", "*DLC", "+New"], "New"), "at the very bottom");
		Equal("# -Unknown +A +B -Group_separator *DLC", Kept(saved, saved, "Unknown"), "one the list does not hold: first, unticked");
		Equal("# +New", Kept(["#"], ["#", "+New"], "New"), "an empty list");

		using var f = new FakeMo2();
		StepRegistry.Replace(new FakeStep("landscapefixer", (ctx, s) => WriteOutput(ctx, "landscapefixer", "Output New", "New.esp")));
		f.WriteSetup(("landscapefixer", new JsonObject { ["output_mod"] = "Output New" }));
		var ml = Path.Combine(f.ProfileDir, "modlist.txt");
		string List() => string.Join(" ", File.ReadAllLines(ml).Skip(1));
		Finishes(new RunRequest(f.SetupFile, f.Data), "the first run");
		var r = Runner.Run(new RunRequest(f.SetupFile, f.Data));
		f.Mod("Alpha");
		f.Mod("Zeta", ("Zeta1.esp", false, []), ("Zeta2.esp", false, []));
		foreach (var (file, star) in new[] { ("plugins.txt", "*"), ("loadorder.txt", "") }) {
			var p = Path.Combine(f.ProfileDir, file);
			File.WriteAllText(p, File.ReadAllText(p).Replace(star + "Old.esp", star + "Zeta1.esp\r\nZeta2.esp\r\n" + star + "Old.esp", StringComparison.Ordinal));
		}
		string Plugs() => string.Join(" ", File.ReadAllLines(Path.Combine(f.ProfileDir, "plugins.txt")).Skip(1)) + " / " + string.Join(" ", File.ReadAllLines(Path.Combine(f.ProfileDir, "loadorder.txt")));
		var plugs = Plugs();
		File.WriteAllText(ml, File.ReadAllText(ml).Replace("+Output A", "+Zeta\r\n+Output A", StringComparison.Ordinal).Replace("+Base Mod", "+Base Mod\r\n-Alpha", StringComparison.Ordinal));
		var before = List();
		Equal(RunState.Restored, Runner.Undo(Journal.Load(r.Folder!)).State, "undone");
		Equal(before, List(), "every mod where the player has it");
		Equal(plugs, Plugs(), "and its plugins, each with its tick");
	}

	// a wait for what holds Mod Organizer open is said where the player looks, and asked of them only when it is theirs to end
	static void T_AWaitBeforeClosingIsSaidToThePlayer()
	{
		using var f = new FakeMo2();
		var mo2 = Mo2Instance.Load(f.Exe, f.Instance);
		var was = Mo2Control.BusyWait;
		Mo2Control.BusyWait = TimeSpan.FromSeconds(1);
		try {
			foreach (var (theirs, repack, asked) in new[] { (true, false, true), (false, true, false) }) {
				var folder = Path.Combine(f.Root, "log " + theirs);
				var (asks, doing) = (new List<string>(), new List<string>());
				using (var log = new RunLog(folder)) {
					var c = new Mo2Control(mo2, "Test", log) { RunningProbe = () => true, ForeignProbe = () => theirs ? [(4242, "SSEEdit.exe")] : [], RepackProbe = () => repack ? [4243] : [],
						WaitingForPlayer = asks.Add, NowDoing = doing.Add };
					Throws<Mo2BusyException>(() => c.Close(), "never closed under it");
				}
				var simple = File.ReadAllText(Path.Combine(folder, RunLog.SimpleName));
				Check(simple.Contains(theirs ? "SSEEdit.exe" : "Faster Archives", StringComparison.Ordinal) && simple.Contains("waiting for it to end", StringComparison.Ordinal), "the simple log: " + simple);
				var (shown, other) = asked ? (asks, doing) : (doing, asks);
				Check(shown.Count == 2 && (theirs ? shown[0] == Reasons.Of(Asks.CloseProgram, "SSEEdit.exe") : shown[0].Contains("waiting for it to end", StringComparison.Ordinal)) && shown[1] == "" && other.Count == 0,
					"shown while it lasts, and no longer: " + string.Join(" | ", shown) + " / " + string.Join(" | ", other));
			}
		} finally {
			Mo2Control.BusyWait = was;
		}
	}

	// PGPatcher's settings are the ones Mod Organizer shows it: the overwrite's, else the highest ticked mod's
	static void T_PgPatchersSettingsAreTheOnesItReads()
	{
		using var f = new FakeMo2();
		f.Mod("PGPatcher");
		f.Mod("PG settings");
		f.Mod("PG settings off");
		var list = Path.Combine(f.ProfileDir, "modlist.txt");
		File.WriteAllText(list, File.ReadAllText(list).Replace("+Base Mod", "-PG settings off\r\n+PG settings\r\n-PGPatcher\r\n+Base Mod", StringComparison.Ordinal));
		var exe = Path.Combine(f.Mods, "PGPatcher", "PGPatcher", "PGPatcher.exe");
		var ini = Path.Combine(f.Instance, "ModOrganizer.ini");
		File.WriteAllText(ini, File.ReadAllText(ini).Replace("size=1\r\n", $"size=2\r\n2\\title=PGPatcher\r\n2\\binary={exe.Replace('\\', '/')}\r\n2\\arguments=\r\n", StringComparison.Ordinal));
		var mo2 = Mo2Instance.Load(f.Exe, f.Instance);
		var s = new StepSettings(new JsonObject { ["executable"] = "PGPatcher" });
		string Live() => PgPatcherStep.LiveSettings(mo2, ProfileOf(f), s);
		string In(params string[] a_place) => Path.Combine([.. a_place, "PGPatcher", "cfg", "settings.json"]);
		string Save(string a_file)
		{
			Directory.CreateDirectory(Path.GetDirectoryName(a_file)!);
			File.WriteAllText(a_file, "{}");
			return a_file;
		}
		var own = In(f.Mods, "PGPatcher");
		Equal(own, Live(), "none saved yet: its place in its own mod");
		// refused before the run then: started by itself without one, PGPatcher closes at once, with no log and no box
		Issue? Refused() => new PgPatcherStep().Check(new CheckContext { Setup = f.WriteSetup(("pgpatcher", [])), Mo2 = mo2, Profile = ProfileOf(f), States = ProfileOf(f).States() }, s)
			.SingleOrDefault(i => i.Text.Contains("never set up", StringComparison.Ordinal));
		Check(Refused() is { Blocking: true } no && no.Text.Contains(own, StringComparison.Ordinal) && RunnerErrors.Find(no.Text)?.Code == "TR-332", "never set up");
		var old = Path.Combine(Path.GetDirectoryName(own)!, "user.json");
		Save(old);
		Check(Refused() == null, "before 0.9.14 it had another name");
		File.Delete(old);
		Save(In(f.Mods, "PG settings off"));
		Equal(own, Live(), "one in a mod that is off is not shown to it");
		Check(Refused() != null, "so it still has none");
		s = new StepSettings(new JsonObject { ["executable"] = "PGPatcher", ["args"] = "--consider-allmeshes" });
		Check(Refused() == null, "opened with its window, it makes them itself");
		s = new StepSettings(new JsonObject { ["executable"] = "PGPatcher" });
		Save(own);
		Equal(own, Live(), "its own mod's, though that mod is off until its run");
		Check(Refused() == null, "set up now");
		Equal(Save(In(f.Mods, "PG settings")), Live(), "a ticked mod above it wins");
		Equal(Save(In(f.Overwrite)), Live(), "and the overwrite over all");
		s = new StepSettings(new JsonObject { ["executable"] = "PGPatcher", ["live_settings"] = @"D:\mine.json" });
		Equal(@"D:\mine.json", Live(), "one the setup names is that one");
		s = new StepSettings(new JsonObject { ["executable"] = "PGPatcher", ["live_settings"] = own });
		Equal(In(f.Overwrite), Live(), "named in its own mod, the overwrite's is the one PGPatcher reads");
		File.Delete(In(f.Overwrite));
		Equal(In(f.Mods, "PG settings"), Live(), "and without that, the ticked mod's above it");
	}

	// when a run of PGPatcher is over, by its own log and its last box, in every language it comes in (its real words)
	static void T_PgPatcherIsOverWhenItsLogSaysSo()
	{
		var began = new DateTime(2026, 12, 24, 0, 24, 21, DateTimeKind.Local).ToUniversalTime();
		const string start = "[2026-12-24 00:24:24.689] [info] The data folder is listed\n[2026-12-24 00:24:26.123] [info] Texture Patcher Starting...\r\n";
		const string done = "[2026-12-24 00:24:28.161] [info] PGPatcher took 3 seconds to complete (does not include time in user interface)\r\n";
		Check(!PgPatcherStep.LogSaysDone(start, began), "at work");
		Check(PgPatcherStep.LogSaysDone(start + done, began), "over");
		Check(PgPatcherStep.AtWork("animationctrl | \u5B8C\u6210\u4E2D 5 / 6 [ 83% ] | \u4FDD\u5B58\u63D2\u4EF6 | \u505C\u6B62\u751F\u6210 / \u9000\u51FA") && PgPatcherStep.AtWork("Stop Generation / Quit") &&
			!PgPatcherStep.AtWork("PGPatcher has completed generating output. Show Warnings (1) Show Errors (0)"), "its window that shows how far it is");
		// its output goes into the mod as files, whatever the player has ticked for their own runs of it
		var output = Json("""{ "dir": "C:\\Old", "zip": true, "pluginlang": "English" }""");
		Check(PgPatcherStep.PointAt(output, @"C:\MO2\mods\PG"), "packed into a zip: told");
		Equal("""{"dir":"C:\\MO2\\mods\\PG","zip":false,"pluginlang":"English"}""", output.ToJsonString(), "and switched off for the run");
		Check(!PgPatcherStep.PointAt(output, @"C:\MO2\mods\PG") && !PgPatcherStep.PointAt([], "x"), "off, or an older PGPatcher that has no such setting: nothing to tell");
		Check(!PgPatcherStep.LogSaysDone(start + done, began.AddMinutes(5)), "an earlier run's line says nothing of this one");
		Check(!PgPatcherStep.LogSaysDone("", began) && !PgPatcherStep.LogSaysDone("[no time] PGPatcher took 3 seconds to complete", began), "no such line");
		Equal(("1", "0"), PgPatcherStep.Counts("PGPatcher has completed generating output. Processing Time: 3 seconds Output Location: D:\\MO2\\mods\\PG (2) Show Warnings (1) Show Errors (0) (7)"), "English");
		Equal(("12", "3"), PgPatcherStep.Counts("PGPatcher a terminé de générer la sortie. Emplacement de sortie : D:\\PG (2) Afficher les avertissements (12) Afficher les erreurs (3)"), "French");
		Equal(("4", "0"), PgPatcherStep.Counts("PGPatcher 输出生成已完成。 显示警告（4） 显示错误（0）"), "Chinese, in its wide brackets");
		Equal(("?", "?"), PgPatcherStep.Counts("PGPatcher (1)"), "no counts there");
		Equal("TR-446", RunnerErrors.Find("PGPatcher finished and found nothing to patch - it wrote no file")?.Code, "nothing to patch has its own answer");
	}

	// an answer nobody came for does not lie in the companion's folder for good; one just given, and the player's files, stay
	static void T_AnswersNobodyCameForAreCleared()
	{
		using var f = new FakeMo2();
		var folder = Path.Combine(f.Instance, "plugins", "data", "ToolRunner");
		Directory.CreateDirectory(folder);
		string Put(string a_name, double a_minutesAgo)
		{
			var file = Path.Combine(folder, a_name);
			File.WriteAllText(file, "ok");
			File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddMinutes(-a_minutesAgo));
			return file;
		}
		var (old, fresh, theirs) = (Put("done 1.txt", 60), Put("done 2.txt", 1), Put("my notes.txt", 600));
		Check(!Companion.Ask(Mo2Instance.Load(f.Exe, f.Instance), "Test", "ping", TimeSpan.FromMilliseconds(200), default), "(nobody answers)");
		Check(!File.Exists(old) && File.Exists(fresh) && File.Exists(theirs) && Directory.GetFiles(folder).Length == 2, string.Join(", ", Directory.GetFiles(folder).Select(Path.GetFileName)));
	}

	// a tool inside a mod, opened through Mod Organizer, saves its first settings file in the overwrite: found there too
	static void T_SettingsAModsToolSavedFirstAreInTheOverwrite()
	{
		using var f = new FakeMo2();
		f.Mod("ACMOS");
		var mo2 = Mo2Instance.Load(f.Exe, f.Instance);
		var exe = Path.Combine(f.Mods, "ACMOS", "ACMOS", "ACMOS Road Generator.exe");
		List<string> Known() => ToolSettings.KnownFiles(mo2, new StepSettings([]), exe, "acmos");
		Equal(0, Known().Count, "none saved yet");
		var saved = Path.Combine(f.Overwrite, "ACMOS", "config.ini");
		Directory.CreateDirectory(Path.GetDirectoryName(saved)!);
		File.WriteAllText(saved, "[Options]\r\nroads = Main Roads Only\r\n");
		Equal(saved, string.Join("|", Known()), "the one it saved");
		var shown = StepKit.Shown(mo2, ProfileOf(f), Path.Combine(Path.GetDirectoryName(exe)!, "config.ini"));
		Equal("Main Roads Only", AcmosStep.AcmosRoads(shown), "the roads the player picked");
		Equal(null, AcmosStep.AcmosRoads(Path.Combine(f.Root, "none.ini")), "no file, no choice");
	}

	// Windows tells where a program is only a moment after it began: no Mod Organizer the player opened just now was started as administrator
	static void T_AModOrganizerThatIsJustStartingIsReadable()
	{
		var (looks, known) = (0, new HashSet<int>());
		Equal(0, Mo2Control.StaysUnreadable(() => ++looks < 4 ? [7] : [], known, TimeSpan.FromSeconds(3)).Count, "one that reads a moment later");
		Equal(7, Mo2Control.StaysUnreadable(() => [7], known, TimeSpan.FromMilliseconds(300)).Single(), "one that stays unreadable");
		var clock = Stopwatch.StartNew();
		Equal(7, Mo2Control.StaysUnreadable(() => [7], known, TimeSpan.FromSeconds(9)).Single(), "is told at once the next time");
		Check(InTime(clock.Elapsed, TimeSpan.FromSeconds(3)), "with no wait: " + clock.Elapsed);
		looks = 0;
		Equal(0, Mo2Control.StaysUnreadable(() => [100 + ++looks], known, TimeSpan.FromSeconds(1)).Count, "nor one that ends while others begin");
		// the look after it meets the next one that is just starting: that one is waited for as well
		looks = 0;
		Equal(0, Mo2Control.Settled(() => ([], ++looks < 4 ? [100 + looks] : []), () => false).Unreadable.Count, "one after another, none of them stays");
		Equal(4, looks, "looked at until there is none");
		Equal(7, Mo2Control.Settled(() => ([], [7]), () => true).Unreadable.Single(), "one that stays counts as open");
		looks = 0;
		Equal(9, Mo2Control.Settled(() => ++looks == 1 ? ([], [7]) : ([9], []), () => false).Mine.Single(), "and this setup's own is found by the look after");
	}

	// Another Mod Organizer that starts and ends while a run writes its lists is not the run's: taken for it for the moment Windows does
	// not tell where it is, it would end the run
	static void T_AnotherModOrganizerThatComesAndGoesIsNotTheRuns()
	{
		using var f = new FakeMo2();
		var system = Environment.SystemDirectory;
		File.Copy(Path.Combine(system, "PING.EXE"), f.Exe, true);
		var other = Path.Combine(f.Root, "Another", "ModOrganizer.exe");
		Directory.CreateDirectory(Path.GetDirectoryName(other)!);
		File.Copy(Path.Combine(system, "PING.EXE"), other);
		static Process Begin(string a_exe, int a_for) => Process.Start(new ProcessStartInfo(a_exe, $"-n {a_for} 127.0.0.1") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true })!;
		var c = new Mo2Control(Mo2Instance.Load(f.Exe, f.Instance), "Test", RunLog.Null);
		var (looks, open, begun) = (0, 0, 0);
		using var over = new CancellationTokenSource();
		var comes = Task.Run(() => {
			while (!over.IsCancellationRequested) {
				using var p = Begin(other, 60);
				++begun;
				Thread.Sleep(20);
				Procs.End(p);
				p.WaitForExit(5000);
			}
		});
		// (for six seconds, and on a busy PC until there was enough to see)
		for (var clock = Stopwatch.StartNew(); clock.Elapsed < TimeSpan.FromSeconds(6) || ((begun <= 5 || looks <= 20) && clock.Elapsed < TimeSpan.FromMinutes(10));) {
			++looks;
			open += c.Running ? 1 : 0;
		}
		over.Cancel();
		comes.Wait();
		Check(begun > 5 && looks > 20 && open == 0, $"never taken for the run's ({begun} started, {looks} looks, open at {open})");
		// (each start has that first moment anew)
		for (var i = 0; i < 40; ++i) {
			using var one = Begin(f.Exe, 60);
			using var ends = new StandIn(one);
			Check(c.Running, $"its own is, from its first moment on (start {i})");
		}
		using var own = Begin(f.Exe, 60);
		using var end = new StandIn(own);
		Check(c.Running, "its own is, from its first moment on");
		Equal(null, Procs.OfTheProgram(Path.Combine(system, "NTDLL.DLL")), "what Windows names while a program is only starting is no place of its own");
		Equal(f.Exe, Procs.OfTheProgram(f.Exe), "and the program's file is");
		Equal(null, Procs.OfTheProgram(null), "nor is nothing");
	}

	// the player's own Mod Organizer, open at Start with "keep it open" on, is the run's from then on - never waited for
	static void T_AModOrganizerHeldAtStartIsTheRuns()
	{
		using var f = new FakeMo2();
		File.Copy(Path.Combine(Environment.SystemDirectory, "cmd.exe"), f.Exe, true);
		var mo2 = Mo2Instance.Load(f.Exe, f.Instance);
		var folder = Path.Combine(f.Instance, "plugins", "data", "ToolRunner");
		Directory.CreateDirectory(folder);
		Process Open() => Process.Start(new ProcessStartInfo(f.Exe) { Arguments = "/d /q /k", UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, WorkingDirectory = f.Root })!;
		var image = $"held{Guid.NewGuid().ToString("N")[..8]}.exe";
		var tool = Path.Combine(f.Root, image);
		File.Copy(Path.Combine(Environment.SystemDirectory, "PING.EXE"), tool);
		using var open = Open();
		using var over = new CancellationTokenSource();
		var companion = new Thread(() => {
			while (!over.IsCancellationRequested) {
				foreach (var ask in Directory.GetFiles(folder, "ask *.txt")) {
					try {
						var keeps = File.ReadAllText(ask).StartsWith("refresh keep", StringComparison.Ordinal);
						File.Delete(ask);
						File.WriteAllText(ask.Replace("ask ", "done ", StringComparison.Ordinal), keeps ? "kept" : "ok");
					} catch (IOException) {
					}
				}
				Thread.Sleep(50);
			}
		});
		companion.Start();
		try {
			var c = new Mo2Control(mo2, "Test", RunLog.Null) { CompanionOn = true };
			Check(c.TheirMo2().Contains(open.Id), "the player's");
			c.AllowCloseTheirs = true;
			c.Close();
			c.AllowCloseTheirs = false;
			Check(c.HeldOpen && !open.HasExited, "held open, as the option says");
			Equal(0, c.TheirMo2().Count, "and the run's own now");
			var clock = Stopwatch.StartNew();
			c.Close(null, new CancellationTokenSource(TimeSpan.FromSeconds(20)).Token);
			Check(c.HeldOpen && InTime(clock.Elapsed, TimeSpan.FromSeconds(15)), "the next close goes by it too, with nothing asked: " + clock.Elapsed);
			using var later = Open();
			try {
				// (Windows tells where a program is only a moment after it began)
				Soon(() => c.TheirMo2().SequenceEqual([later.Id]) ? "" : null, "one the player opens later is theirs");
				// what is asked goes to the one that was there first, the held one: what the later one starts is the player's
				// (opened in the moment before the request goes out: one that is there sooner is waited for until the player closes it)
				(c.ReadyProbe, c.AllowCloseTheirs) = (() => new(true, true, TimeSpan.Zero, null), true);
				Process? AskedOf(Process a_mo2, TimeSpan a_limit)
				{
					c.Launch = (_, _) => {
						a_mo2.StandardInput.WriteLine($".\\{image} -n 60 127.0.0.1 >nul");
						return 1;
					};
					return c.RunThrough(tool, image, null, null, a_limit, true, default);
				}
				var said = Thrown<StepFailedException>(() => AskedOf(later, TimeSpan.FromSeconds(6))?.Dispose(), "the later one's tool is not the run's").Message;
				Check(said.Contains("but not through Mod Organizer: it is left alone", StringComparison.Ordinal), said);
				EndFrom(image, f.Root);
				using var own = AskedOf(open, TimeSpan.FromMinutes(5));
				Check(own is { HasExited: false }, "the held one's is");
				Procs.End(own!);
			} finally {
				later.Kill();
				later.WaitForExit();
			}
		} finally {
			over.Cancel();
			companion.Join();
			open.Kill();
			open.WaitForExit();
		}
	}

	// Windows' own step from a wide letter to a narrow one, as Mod Organizer's C++ library does it (msvcp140.dll)
	[System.Runtime.InteropServices.DllImport("msvcp140.dll", EntryPoint = "_Wcrtomb", CharSet = System.Runtime.InteropServices.CharSet.Unicode, CallingConvention = System.Runtime.InteropServices.CallingConvention.Cdecl)]
	static extern int NarrowLetter(byte[] a_to, char a_letter, ref long a_state, byte[] a_how);

	// a profile, a tool or a folder with letters outside plain English reaches Mod Organizer whole (seen with its 2.5.2)
	static void T_Mo2IsToldNamesItCanRead()
	{
		// as Mod Organizer reads an argument: each letter narrowed, the bytes then read as UTF-8. Null: it gives up
		static string? Read(string a_argument)
		{
			var bytes = new List<byte>();
			// (its _Cvtvec for the "C" locale: no code page, one byte a letter, "is the C locale", no lead bytes)
			var how = new byte[64];
			how[4] = how[8] = 1;
			foreach (var c in a_argument) {
				var to = new byte[8];
				long state = 0;
				var n = NarrowLetter(to, c, ref state, how);
				if (n < 1) {
					return null;
				}
				bytes.AddRange(to[..n]);
			}
			return System.Text.Encoding.UTF8.GetString([.. bytes]);
		}
		static string Bare(string a_quoted) => a_quoted.Trim('"');
		string[] names = ["Müller", "Профиль Р", "日本", "a – b €", "çà et là", "Łódź"];
		try {
			Equal("Test", Read("Test"), "a plain name");
		} catch (DllNotFoundException) {
			Console.WriteLine("      (no msvcp140.dll here: what Mod Organizer makes of it is not looked at)");
			names = [];
		}
		foreach (var n in names) {
			Check(Read(n) != n, "handed over as it is, it does not arrive: " + n);
			Equal(n, Read(Bare(Mo2Control.Told(n))), "told so that it does");
		}
		Equal("Test", Mo2Control.Told("Test"), "a plain name is as before");
		Equal("\"My Profile\"", Mo2Control.Told("My Profile"), "with a blank in it too");
		Equal("\"M\u00C3\u00BCller\"", Mo2Control.Told("Müller"), "always between quotes, whatever its letters look like by then");

		using var f = new FakeMo2();
		// Windows' own service, which starts Mod Organizer, hands the line on letter for letter (cmd writes it back as UTF-16)
		var back = Path.Combine(f.Root, "told.txt");
		var told = Bare(Mo2Control.Told("Профиль Müller – 日"));
		var asked = true;
		try {
			_ = Mo2Control.StartDetached($"{Mo2Control.Quote(Path.Combine(Environment.SystemDirectory, "cmd.exe"))} /d /u /c echo {told}> {Mo2Control.Quote(back)}", f.Root, 0);
		} catch (Exception e) when (e is InvalidOperationException or StepFailedException) {
			Console.WriteLine($"      (that service does not start a program here: {e.Message.Split('(')[0].Trim()} ...)");
			asked = false;
		}
		string Written()
		{
			try {
				return File.Exists(back) ? File.ReadAllText(back, System.Text.Encoding.Unicode).TrimEnd('\r', '\n', ' ') : "";
			} catch (IOException) {
				return "";
			}
		}
		for (var w = Stopwatch.StartNew(); asked && Written() == "" && w.Elapsed < TimeSpan.FromMinutes(5);) {
			Thread.Sleep(100);
		}
		Check(!asked || Written() == told, "handed on whole: " + string.Join(" ", Written().Select(l => ((int)l).ToString("X4"))));
		var said = new List<string>();
		Directory.Move(f.ProfileDir, Path.Combine(Path.GetDirectoryName(f.ProfileDir)!, "Профиль"));
		var c = new Mo2Control(Mo2Instance.Load(f.Exe, f.Instance), "Профиль", RunLog.Null) { RunningProbe = () => said.Count > 0, ReadyProbe = () => new(true, true, TimeSpan.Zero, null), Launch = (cmd, _) => {
			said.Add(cmd);
			return 1;
		} };
		FastReady(() => c.Start(default));
		Check(said.Count == 1 && said[0].EndsWith(" " + Mo2Control.Option("profile", "Профиль"), StringComparison.Ordinal) && said[0].Contains(f.Exe, StringComparison.Ordinal), "its own path, which Windows reads, stays as it is: " + said[0]);
	}

	// what Mod Organizer's helper for programs inside a mod cannot read is refused before a run, not found out in it
	static void T_AToolMo2CannotStartIsRefused()
	{
		using var f = new FakeMo2();
		var ini = Path.Combine(f.Instance, "ModOrganizer.ini");
		var was = File.ReadAllText(ini);
		Mo2Instance With(string a_game)
		{
			File.WriteAllText(ini, was.Replace(f.Game.Replace("\\", "\\\\", StringComparison.Ordinal), a_game.Replace("\\", "\\\\", StringComparison.Ordinal), StringComparison.Ordinal));
			return Mo2Instance.Load(f.Exe, f.Instance);
		}
		string In(params string[] a_parts) => Path.Combine([f.Mods, .. a_parts]);
		var plain = With(@"D:\Games\Müller\Skyrim");
		Equal(@"D:\Games\Müller\Skyrim", plain.GameDir, "(the game's folder)");
		Equal(null, StepKit.HelperFails(plain, In("Tool", "Tool", "t.exe"), In("Tool", "Tool"), "-o:\"D:\\Игры\\x\" \"D:\\Müller\\y\" --go"), "letters it reads, and options, which it hands on");
		Equal(null, StepKit.HelperFails(plain, In("Мод", "Tool", "t.exe"), null, null), "the mod's own name is no part of what it is told");
		Check(StepKit.HelperFails(plain, In("Tool", "Инструмент", "t.exe"), null, null)?.Contains("Инструмент", StringComparison.Ordinal) == true, "a folder inside the mod is");
		Check(StepKit.HelperFails(plain, In("Tool", "t.exe"), null, "go \"D:\\日本 x\" -a")?.Contains("日本 x", StringComparison.Ordinal) == true, "so is a word of its arguments");
		Check(StepKit.HelperFails(plain, @"D:\Tools\t.exe", In("Tool", "Дата"), null) != null, "and a working folder in a mod is enough");
		var taken = StepKit.HelperFails(plain, In("Tool", "t.exe"), null, "-p:x -p:y");
		Check(taken?.Contains("gives up over \"-p:y\"", StringComparison.Ordinal) == true && RunnerErrors.Find(taken)?.Code == "TR-331", "arguments it takes for its own: " + taken);
		Equal(null, StepKit.HelperFails(plain, @"D:\Tools\t.exe", @"D:\Tools", "-p:x -p:y"), "outside the mods they go straight to the tool");
		var odd = With(@"D:\Игры\Skyrim");
		var why = StepKit.HelperFails(odd, In("Tool", "t.exe"), null, null);
		Check(why?.Contains(@"D:\Игры\Skyrim", StringComparison.Ordinal) == true && RunnerErrors.Find(why)?.Code == "TR-331", "the game's folder: " + why);
		Equal(null, StepKit.HelperFails(odd, @"D:\Инструменты\t.exe", @"D:\Инструменты", "D:\\Игры"), "a tool outside the mods needs no helper");
	}

	// Synthesis's page for a missing .NET SDK is told as what it is (its words, 0.36 and 0.37)
	static void T_SynthesisWithoutAnSdkSaysSo()
	{
		const string None = "Synthesis Install DotNet SDK While the app can open with the DotNet Runtime, it also needs the SDK to be able to function. Download SDK Troubleshoot FAQ";
		var none = SynthesisStep.NoSdk(None);
		Equal("Synthesis finds no .NET SDK it can build its patchers with", none, "none there");
		Equal("TR-447", RunnerErrors.Find(none!)?.Code, "with its own advice");
		const string Old = "Synthesis finds no .NET SDK it can build its patchers with (one of them is made for .NET 11.0, newer than the SDK on this PC)";
		Equal(Old, SynthesisStep.NoSdk("My Patcher .NET SDK Out of Date Targeted: .NET 11.0 Download Installed SDKs: 10.0.100"), "too old a one, on its own page");
		const string Compiler = "error NETSDK1045: The current .NET SDK does not support targeting .NET 11.0.  Either target .NET 10.0 or lower, or use a version of the .NET SDK that supports .NET 11.0.";
		Equal(Old, SynthesisStep.NoSdk("My Patcher failed " + Compiler), "and in the compiler's words");
		Equal("TR-447", RunnerErrors.Find("Synthesis: its patcher \"My Patcher\" failed: " + Compiler + " - it wrote no plugin")?.Code, "in its log at the run too");
		Check(SynthesisStep.NoSdk("Blocking Error DotNet SDK: Desired SDK not found") != null, "the line at the foot of its window");
		Check(SynthesisStep.NoSdk("Synthesis Building complete") == null && SynthesisStep.NoSdk("Blocking Error No enabled groups to run") == null, "anything else is not it");
	}

	// a tool that works on after its run and Mod Organizer are both gone: the put-back waits for it, or puts nothing back
	static void T_APutBackWaitsForTheToolLeftBehind()
	{
		using var f = new FakeMo2();
		StepRegistry.Replace(new FakeStep("landscapefixer", (ctx, s) => {
			StepKit.ParkMod(ctx, "landscapefixer", "Output A");
			ctx.Journal.Pid = 999999;
			ctx.Journal.Save();
			throw new CrashForTest();
		}));
		f.WriteSetup(("landscapefixer", new JsonObject { ["output_mod"] = "Output A" }));
		try {
			RunUntilCrash(f);
		} catch (CrashForTest) {
		}
		var j = Journal.Interrupted(Runner.RunsDir(f.Data))!;
		var old = Path.Combine(f.Mods, "Output A", "OutA.esp");
		var (wasWait, wasPoll, looks, since) = (Mo2Control.BusyWait, Mo2Control.Poll, 0, DateTime.MaxValue);
		try {
			(Mo2Control.BusyWait, Mo2Control.Poll) = (TimeSpan.FromMilliseconds(200), TimeSpan.FromMilliseconds(20));
			Mo2Control.OrphanProbe = _ => [(4242, "PGPatcher.exe")];
			var not = Runner.Restore(j);
			Check(not.State == RunState.Failed && not.Verdict.Contains("PGPatcher.exe", StringComparison.Ordinal) && RunnerErrors.Find(not.Verdict)?.Code == "TR-401", "it never ends: " + not.Verdict);
			Check(!File.Exists(old), "nothing is put back under it");
			Check(Journal.Interrupted(Runner.RunsDir(f.Data)) != null, "and the put-back stays on offer");
			Mo2Control.BusyWait = wasWait;
			Mo2Control.OrphanProbe = at => {
				since = at;
				Check(!File.Exists(old), "not put back yet");
				return ++looks < 4 ? [(4242, "PGPatcher.exe")] : [];
			};
			var r = Runner.Restore(Journal.Interrupted(Runner.RunsDir(f.Data))!);
			Check(r.State == RunState.Restored && looks == 4 && File.Exists(old), $"put back once it had ended ({looks} looks): {r.Verdict}");
			Equal(j.Started.ToUniversalTime(), since, "only what began with this run is looked for");
			Check(File.ReadAllText(Path.Combine(j.Folder, RunLog.SimpleName)).Contains("PGPatcher.exe, started by the run that was cut off, still works", StringComparison.Ordinal), "and it is said");
		} finally {
			(Mo2Control.BusyWait, Mo2Control.Poll, Mo2Control.OrphanProbe) = (wasWait, wasPoll, null);
		}
	}

	// a program that holds a library, as one does that Mod Organizer started: a_ready is written once it is loaded
	static int StandInHooked(string a_library, string a_ready)
	{
		System.Runtime.InteropServices.NativeLibrary.Load(a_library);
		File.WriteAllText(a_ready, "");
		Thread.Sleep(TimeSpan.FromMinutes(2));
		return 0;
	}

	// ... and only for one in the virtual folder of the Mod Organizer the run worked in: a game or an editor another install
	// started works on beside the put-back, though nothing is above it any more
	static void T_APutBackLeavesAnotherInstallsProgramsAlone()
	{
		using var f = new FakeMo2();
		var started = new List<Process>();
		var (wasWait, wasPoll) = (Mo2Control.BusyWait, Mo2Control.Poll);
		try {
			(Mo2Control.BusyWait, Mo2Control.Poll) = (TimeSpan.FromMilliseconds(200), TimeSpan.FromMilliseconds(20));
			var control = new Mo2Control(Mo2Instance.Load(f.Exe, f.Instance), "Test", RunLog.Null);
			void Hook(string a_folder)
			{
				Directory.CreateDirectory(a_folder);
				var (library, ready) = (Path.Combine(a_folder, "usvfs_x64.dll"), Path.Combine(a_folder, "loaded.txt"));
				File.Copy(Path.Combine(Environment.SystemDirectory, "version.dll"), library);
				var ask = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false, CreateNoWindow = true };
				foreach (var word in new[] { "-hooked", library, ready }) {
					ask.ArgumentList.Add(word);
				}
				started.Add(Process.Start(ask)!);
				Soon(() => File.Exists(ready) ? "" : null, "the library is loaded");
			}
			var since = DateTime.UtcNow.AddMinutes(-1);
			Hook(Path.Combine(f.Root, "Another Mod Organizer"));
			control.WaitForOrphans(since, default);
			Hook(Path.GetDirectoryName(f.Exe)!);
			var said = Thrown<Mo2BusyException>(() => control.WaitForOrphans(since, default), "one of this Mod Organizer's").Message;
			Check(said.Contains("started by the run that was cut off", StringComparison.Ordinal), "named: " + said);
			control.WaitForOrphans(DateTime.UtcNow.AddMinutes(1), default);
			Procs.End(started[1]);
			control.WaitForOrphans(since, default);
			Check(!started[0].HasExited, "the other install's was never touched");
		} finally {
			(Mo2Control.BusyWait, Mo2Control.Poll) = (wasWait, wasPoll);
			started.ForEach(p => {
				Procs.End(p);
				p.Dispose();
			});
		}
	}

	// one the player opened between a close and the next start is waited for, never given the run's tool
	static void T_ATheirsOpenedBeforeAStartIsNotUsed() => FastReady(() => {
		using var f = new FakeMo2();
		var (theirs, own, said) = (3, false, new List<string>());
		Mo2Control Make(bool a_allow) => new(Mo2Instance.Load(f.Exe, f.Instance), "Test", RunLog.Null) {
			RunningProbe = () => own || theirs > 0, LeftoverProbe = () => [], ReadyProbe = () => new(true, true, TimeSpan.Zero, null), AllowCloseTheirs = a_allow,
			TheirsProbe = () => theirs > 0 && theirs-- > 0 ? [4242] : [], WaitingForPlayer = said.Add,
			Launch = (_, _) => {
				Equal(0, theirs, "started once theirs was closed");
				own = true;
				return 1;
			},
		};
		Make(false).Start(default);
		Check(own && said.Count == 2 && said[0].Contains(Asks.CloseTheirs, StringComparison.Ordinal) && said[1] == "", "asked for, then its own: " + string.Join(" | ", said));
		// a tool the player opens from the tools box goes through the one that is open, as before
		(theirs, own) = (3, false);
		Make(true).Start(default);
		Check(!own, "the open one is used");
	});

	// a Mod Organizer open on another of its instances does not show this setup's profile
	static void T_AnOpenMo2OfAnotherInstanceIsToldApart()
	{
		using var f = new FakeMo2();
		var mo2 = Mo2Instance.Load(f.Exe, f.Instance);
		Check(!Mo2Control.ShowsAnotherInstance(mo2), "no log: not known");
		var log = Path.Combine(f.Instance, "logs", "mo_interface.log");
		Directory.CreateDirectory(Path.GetDirectoryName(log)!);
		using (var held = new FileStream(log, FileMode.Create, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete)) {
			held.WriteByte(1);
			held.Flush();
			Check(!Mo2Control.ShowsAnotherInstance(mo2), "it writes this one's log: it shows this one");
		}
		Check(Mo2Control.ShowsAnotherInstance(mo2), "nobody does: it shows another");
	}

	// Mod Organizer's words for a request that was lost, in every language it has (its 2.5.2 translation files, whole)
	static void T_Mo2sLostRequestIsKnownInEveryLanguage()
	{
		foreach (var (language, words) in new (string, string[])[] {
			("en", ["failed to receive data from secondary process: Unknown error", "An instance of Mod Organizer is already running", "failed to communicate with running process: x", "failed to connect to running process: x"]),
			("de", ["Fehlgeschlagen Dateien von sekundärem Prozess Zeitüberschreitung zu erhalten", "Mod Organizer läuft bereits", "Fehlgeschlagen mit laufendem Prozess zu kommunizieren Zeitüberschreitung", "Fehlgeschlagen zum laufenden Prozess zu verbinden: Zeitüberschreitung"]),
			("es", ["no pudo recibir datos del proceso secundario: Zeitüberschreitung", "Ya se está ejecutando una instancia de Mod Organizer", "no se pudo comunicar con el proceso en ejecución: Zeitüberschreitung", "no se pudo conectar al proceso en ejecución: Zeitüberschreitung"]),
			("fr", ["impossible de recevoir des données depuis processus secondaire : Zeitüberschreitung", "Une instance de Mod Organizer est déjà en cours d'utilisation", "impossible de communiquer avec le processus en cours : Zeitüberschreitung", "impossible de se connecter au processus en cours : Zeitüberschreitung"]),
			("it", ["impossibile ricevere dati dal processo secondario: Zeitüberschreitung", "E' già in esecuzione una istanza di Mod Organizer", "Impossibile comunicare con il processo in esecuzione: Zeitüberschreitung", "Impossibile connettersi con il processo in esecuzione: Zeitüberschreitung"]),
			("ja", ["派生プロセスからのデータの受信に失敗しました: Zeitüberschreitung", "Mod Organizer 2のインスタンスはすでに実行されています", "実行中のプロセスとのやりとりに失敗しました: Zeitüberschreitung", "実行中のプロセスへの接続に失敗しました: Zeitüberschreitung"]),
			("ko", ["2차 객체(프로세스)에서 데이터 받기에 실패했습니다: Zeitüberschreitung", "모드 오거나이저가 이미 실행중입니다.", "실행중인 객체(프로세스) 소통에 실패했습니다: Zeitüberschreitung", "실행중인 객체(프로세스) 연결에 실패했습니다: Zeitüberschreitung"]),
			("nl_NL", ["Kan geen data krijgen van secundair proces: Zeitüberschreitung", "Een instantie van Mod Organizer is al actief", "Kan niet communiceren met lopend proces:Zeitüberschreitung", "kan niet verbinden met lopend process: Zeitüberschreitung"]),
			("pl_PL", ["nieudane otrzymanie danych od dodatkowego procesu: Zeitüberschreitung", "Instancja programu Mod Organizer jest już uruchomiona", "nieudana komunikacja z aktywnym procesem: Zeitüberschreitung", "nieudane połączenie z aktywnym procesem: Zeitüberschreitung"]),
			("pt_BR", ["falha ao receber data de processo secundário: Zeitüberschreitung", "Uma instância do Mod Organizer já está aberta", "falha ao comunicar com processo aberto: Zeitüberschreitung", "falha ao conectar ao processo aberto: Zeitüberschreitung"]),
			("ru", ["не удалось получить данные вторичного процесса: Zeitüberschreitung", "Другой экземпляр Mod Organizer уже запущен", "не удалось связаться с запущенным процессом: Zeitüberschreitung", "не удалось подключиться к запущенному процессу: Zeitüberschreitung"]),
			("tr", ["ikincil işlemden veri alma başarısız: Zeitüberschreitung", "Bir Mod Organizer oturumu zaten çalışıyor", "çalışan işlemle iletişime geçme başarısız: Zeitüberschreitung", "çalışan işleme bağlanma başarısız: Zeitüberschreitung"]),
			("uk", ["не вдалося отримати дані від вторинного процесу: Zeitüberschreitung", "Екземпляр або Mod Organizer вже запускається", "не вдалося зв’язати зі запущеним процесом: Zeitüberschreitung", "не вдалося під’єднати до запущеного процесу: Zeitüberschreitung"]),
			("zh_CN", ["无法获取次要进程中的数据：Zeitüberschreitung", "Mod Organizer 已有一个实例在运行", "无法与正在运行中的进程通信：Zeitüberschreitung", "无法连接正在运行中的进程：Zeitüberschreitung"]),
			("zh_TW", ["無法接收次要程序的資料：Zeitüberschreitung", "有其他 Mod Organizer 環境正在執行中", "無法與執行中的程序通訊：Zeitüberschreitung", "無法與執行中的程序連接：Zeitüberschreitung"]),
		}) {
			Check(Mo2Words.RequestLost(words[0]) && Mo2Words.RequestLost(words[2]) && Mo2Words.RequestLost(words[3]), language + ": the request is lost");
			Check(!Mo2Words.RequestLost(words[1]) && Mo2Words.AlreadyOpen(words[1]), language + ": one is open already");
			Check(!words.Where((_, i) => i != 1).Any(Mo2Words.AlreadyOpen), language + ": and neither is taken for the other");
		}
		Check(!Mo2Words.RequestLost("There are downloads in progress, do you really want to quit?") && !Mo2Words.AlreadyOpen("Programs are still running. Unlock?"), "another box is neither");
		// and it is acted on: answered OK, then the request is made again
		FastReady(() => {
			using var f = new FakeMo2();
			var (asked, pressed) = (0, 0);
			string? box = null;
			var c = new Mo2Control(Mo2Instance.Load(f.Exe, f.Instance), "Test", RunLog.Null) {
				RunningProbe = () => true, ReadyProbe = () => new(true, true, TimeSpan.Zero, box),
				PressBoxProbe = _ => { ++pressed; box = null; },
				Launch = (_, _) => { box = ++asked == 1 ? "не удалось получить данные вторичного процесса: x" : null; return 1; },
			};
			Equal(4242, c.LaunchTool("ModOrganizer.exe run -e Tool", () => asked == 2 ? 4242 : 0, TimeSpan.FromMinutes(5), default), "the tool comes at the second request");
			Equal(1, pressed, "the box answered once");
		});
	}

	// a portable Mod Organizer is held to its own instance for a run when another is the current one of this PC
	static void T_APortableMo2OpensItsOwnInstance() => FastReady(() => {
		using var f = new FakeMo2();
		var was = Mo2Control.CurrentInstance;
		var file = Path.Combine(f.Instance, "portable.txt");
		try {
			var (running, there) = (false, false);
			Mo2Control Make() => new(Mo2Instance.Load(f.Exe, f.Instance), "Test", RunLog.Null) {
				RunningProbe = () => running, LeftoverProbe = () => [], ReadyProbe = () => new(true, true, TimeSpan.Zero, null),
				Launch = (_, _) => { there = File.Exists(file); return 1; },
			};
			Mo2Control.CurrentInstance = () => "";
			var c = Make();
			c.Start(default);
			Check(!there, "it opens its own: nothing is written");
			Mo2Control.CurrentInstance = () => "Fallout 4";
			c = Make();
			c.Start(default);
			Check(there && File.Exists(file), "held to its own, from before it starts");
			c.ReleaseOwned();
			Check(!File.Exists(file), "gone with the run");
			// one a cut-off run left behind goes with the next that ends, or with its put-back
			c = Make();
			c.Start(default);
			Mo2Control.CurrentInstance = () => "";
			Make().FreeInstance();
			Check(!File.Exists(file), "one left behind is known for ours");
			File.WriteAllText(file, "");
			Mo2Control.CurrentInstance = () => "Fallout 4";
			c = Make();
			c.Start(default);
			c.ReleaseOwned();
			Check(there && File.Exists(file) && File.ReadAllText(file) == "", "the player's own stays");
			// where it cannot be held, nothing is started: the tools would run on another instance's lists
			File.Delete(file);
			Directory.CreateDirectory(file);
			var (launched, refused) = (false, "");
			var held = new Mo2Control(Mo2Instance.Load(f.Exe, f.Instance), "Test", RunLog.Null) {
				RunningProbe = () => running, LeftoverProbe = () => [], ReadyProbe = () => new(true, true, TimeSpan.Zero, null), Launch = (_, _) => { launched = true; return 1; },
			};
			try {
				held.Start(default);
			} catch (StepFailedException e) {
				refused = e.Message;
			}
			Check(RunnerErrors.Find(refused)?.Code == "TR-334" && refused.Contains("Fallout 4", StringComparison.Ordinal), "told, with the instance it would open: " + refused);
			Check(!launched, "and Mod Organizer is not started");
		} finally {
			Mo2Control.CurrentInstance = was;
		}
	});

	// Mod Organizer's helper for download links is its own, never a program of the player's that a close waits for
	static void T_TheLinkHelperIsNoProgramOfThePlayers()
	{
		using var f = new FakeMo2();
		var cmd = Path.Combine(Environment.SystemDirectory, "cmd.exe");
		File.Copy(cmd, f.Exe, true);
		var helper = Path.Combine(f.Instance, "nxmhandler.exe");
		var elsewhere = Path.Combine(f.Root, "nxmhandler.exe");
		File.Copy(cmd, helper);
		File.Copy(cmd, elsewhere);
		Directory.SetCurrentDirectory(f.Root);
		using var mo2 = Process.Start(new ProcessStartInfo(f.Exe) { Arguments = "/d /q /k", WorkingDirectory = f.Root, UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true })!;
		try {
			var c = new Mo2Control(Mo2Instance.Load(f.Exe, f.Instance), "Test", RunLog.Null);
			mo2.StandardInput.WriteLine("MO2\\nxmhandler.exe /d /q /k");
			Soon(() => Procs.Of("nxmhandler.exe").Any() ? "" : null, "the helper");
			Equal("", string.Join(",", c.ForeignChildren(false).Select(p => p.Image).Where(i => i != "conhost.exe")), "its own helper");
			// (the helper reads on where the first one stopped, so this one runs under it)
			mo2.StandardInput.WriteLine(".\\nxmhandler.exe /d /q /k");
			Soon(() => Procs.Of("nxmhandler.exe").Count() == 2 ? "" : null, "another of that name");
			Equal("nxmhandler.exe", string.Join(",", c.ForeignChildren(false).Select(p => p.Image).Where(i => i != "conhost.exe")), "one of another folder is not");
		} finally {
			Directory.SetCurrentDirectory(AppContext.BaseDirectory);
			Procs.End(mo2);
			mo2.WaitForExit(10_000);
		}
	}

	// a tool that will not close is ended, asked again when that is refused, and never said to be closed when it is not
	static void T_AToolThatStaysIsSaidSo()
	{
		using var f = new FakeMo2();
		var was = StepKit.EndTool;
		var ping = Path.Combine(f.Root, "stubborn.exe");
		File.Copy(Path.Combine(Environment.SystemDirectory, "PING.EXE"), ping);
		using var p = Process.Start(new ProcessStartInfo(ping, "-n 90 127.0.0.1") { UseShellExecute = false, CreateNoWindow = true })!;
		try {
			var said = new List<string>();
			using var log = RunLog.Listening((text, _) => said.Add(text));
			var c = new Mo2Control(Mo2Instance.Load(f.Exe, f.Instance), "Test", log);
			c.Started.Add(p.Id);
			var tries = 0;
			StepKit.EndTool = (_, _) => ++tries < 0;
			StepKit.CloseTool(c, "stubborn.exe", log);
			Check(tries == 3 && !p.HasExited && said.Any(x => x.Contains("could not be closed", StringComparison.Ordinal)) && !said.Any(x => x.EndsWith("stubborn.exe closed", StringComparison.Ordinal)), $"three tries, and the truth ({tries}): " + string.Join(" | ", said));
			(tries, said) = (0, []);
			StepKit.EndTool = (pid, at) => ++tries == 2 && was(pid, at);
			StepKit.CloseTool(c, "stubborn.exe", log);
			Check(tries == 2 && p.WaitForExit(5000), $"ended at the second try ({tries})");
		} finally {
			StepKit.EndTool = was;
			if (!p.HasExited) {
				p.Kill();
			}
		}
	}

	// a list Mod Organizer had taken away when it ended is laid back: before it is started again, after a step, and by a put-back
	static void T_AListMo2TookWithItIsLaidBack()
	{
		using (var f = new FakeMo2()) {
			// a put-back after a crash, with nothing but the run's own record to go by
			StepRegistry.Replace(new FakeStep("landscapefixer", (ctx, s) => {
				StepKit.ParkMod(ctx, "landscapefixer", "Output A");
				ctx.Journal.Pid = 999999;
				ctx.Journal.Save();
				throw new CrashForTest();
			}));
			f.WriteSetup(("landscapefixer", new JsonObject { ["output_mod"] = "Output A" }));
			var before = File.ReadAllText(Path.Combine(f.ProfileDir, "modlist.txt"));
			try {
				RunUntilCrash(f);
			} catch (CrashForTest) {
			}
			File.Delete(Path.Combine(f.ProfileDir, "modlist.txt"));
			var r = Runner.Restore(Journal.Interrupted(Runner.RunsDir(f.Data))!);
			Equal(RunState.Restored, r.State, "put back: " + r.Verdict);
			Equal(before, File.ReadAllText(Path.Combine(f.ProfileDir, "modlist.txt")), "the list of before the run");
		}
		using (var f = new FakeMo2()) {
			var list = Path.Combine(f.ProfileDir, "modlist.txt");
			var order = Path.Combine(f.ProfileDir, "loadorder.txt");
			// in a run: switched for a step, gone with Mod Organizer, which is started again
			f.WriteSetup(("synthesis", []));
			var ctx = StepContext(f, "synthesis");
			ctx.Control.BeforeStart = () => ctx.Profile.Mend(ctx.Log, a_starting: true);
			var (running, atStart) = (false, new List<string>());
			ctx.Control.RunningProbe = () => running;
			ctx.Control.LeftoverProbe = () => [];
			ctx.Control.ReadyProbe = () => new(true, true, TimeSpan.Zero, null);
			ctx.Control.Launch = (_, _) => { atStart.Add(File.Exists(list) ? File.ReadAllText(list) : "none"); return 1; };
			var whole = File.ReadAllText(list);
			FastReady(() => {
				using (new Toggle(ctx, [], ["Output A"], "a tool")) {
					ctx.Control.Start(default);
					File.Delete(list);
					File.Delete(order);
					ctx.Control.Start(default);
					Check(atStart.Count == 2 && atStart[0].Contains("-Output A", StringComparison.Ordinal) && atStart[0] == atStart[1] && File.Exists(order), "started again with the list it had, as the step needs it");
					File.Delete(list);
				}
			});
			Equal(whole, File.ReadAllText(list), "and after the step as it was before it");
			// one it never had is not made up
			File.Delete(Path.Combine(f.ProfileDir, "archives.txt"));
			ctx.Profile.Mend(ctx.Log);
			Check(!File.Exists(Path.Combine(f.ProfileDir, "archives.txt")), "a file it can be without stays away");
			ctx.Log.Dispose();
		}
	}

	// an end code says more than a number when Windows gave it
	static void T_ACrashIsCalledOne()
	{
		Equal("-1073741819 (0xC0000005: it crashed)", Procs.CodeWords(-1073741819), "an access violation");
		Equal("-532462766 (0xE0434352: an error in it that it did not catch)", Procs.CodeWords(-532462766), "a .NET program's");
		Equal("1", Procs.CodeWords(1), "a plain one");
		Equal("-1", Procs.CodeWords(-1), "one of its own");
	}

	// a tool that closed too early says how it ended, and the last thing it wrote
	static void T_AToolsLastWordsAreSaid()
	{
		using var p = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"), "/d /c exit 5") { UseShellExecute = false, CreateNoWindow = true })!;
		p.WaitForExit();
		Equal(" (it ended with the code 5)", StepKit.EndedWith(p), "its end code");
		using var fine = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"), "/d /c exit 0") { UseShellExecute = false, CreateNoWindow = true })!;
		fine.WaitForExit();
		Equal("", StepKit.EndedWith(fine), "nothing when it says nothing");
		using var f = new FakeMo2();
		var log = Path.Combine(f.Root, "tool.log");
		Equal("", StepKit.LastLine(log, DateTime.UtcNow.AddHours(-1)), "no log");
		File.WriteAllText(log, "one\r\n[error] no graphics card found\r\n\r\n");
		Equal(" - its log ends with: [error] no graphics card found", StepKit.LastLine(log, DateTime.UtcNow.AddHours(-1)), "its last line");
		Equal("", StepKit.LastLine(log, DateTime.UtcNow.AddHours(1)), "an earlier run's says nothing of this one");
	}

	// a Mod Organizer that goes while it is starting is started again, three times at the most - never waited for
	static void T_AModOrganizerThatGoesAsItStartsIsStartedAgain() => FastReady(() => {
		using var f = new FakeMo2();
		var grace = Mo2Control.GoneGrace;
		Mo2Control.GoneGrace = TimeSpan.FromMilliseconds(400);
		Mo2Control.ReadyLimit = TimeSpan.FromSeconds(30);
		try {
			var (starts, looks, dies) = (0, 0, 1);
			Mo2Control Make() => new(Mo2Instance.Load(f.Exe, f.Instance), "Test", RunLog.Null) {
				LeftoverProbe = () => [], Launch = (_, _) => { ++starts; looks = 0; return 1; },
				// (each start is there for its first looks; one that dies is gone after them)
				RunningProbe = () => starts > 0 && (starts > dies || ++looks < 6),
				ReadyProbe = () => new(starts > dies, true, TimeSpan.Zero, null),
			};
			var clock = Stopwatch.StartNew();
			Make().Start(default);
			Check(starts == 2 && InTime(clock.Elapsed, TimeSpan.FromSeconds(15)), $"started again at once ({starts} starts, {clock.Elapsed.TotalSeconds:0.0} s)");
			(starts, dies) = (0, 99);
			try {
				Make().Start(default);
				Check(false, "one that never stays is given up");
			} catch (StepFailedException e) {
				Check(starts == 3 && e.Message.Contains("closed 3 times while it was starting", StringComparison.Ordinal) && RunnerErrors.Find(e.Message)?.Code == "TR-403", $"after three starts ({starts}): " + e.Message);
			}
		} finally {
			Mo2Control.GoneGrace = grace;
		}
	});

	// Mod Organizer, its mods and its profiles on a network folder (a NAS), the backups on this PC or beside them: a run and an undo as
	// anywhere. (This PC's own drive reached by its network name - where Windows lets this user)
	static void T_AModOrganizerOnANetworkFolderIsRunLikeAny()
	{
		foreach (var backupsThere in new[] { true, false }) {
			using var f = CutOffSetup();
			var there = @"\\localhost\" + f.Root[0] + "$" + f.Root[2..];
			if (OnWine() || !Directory.Exists(there)) {
				throw new NotNowException("this PC's own drive has no network name this user may open");
			}
			var ini = Path.Combine(f.Instance, "ModOrganizer.ini");
			var text = File.ReadAllText(ini);
			foreach (var (from, to) in new[] { (f.Root.Replace(@"\", @"\\", StringComparison.Ordinal), there.Replace(@"\", @"\\", StringComparison.Ordinal)), (f.Root.Replace('\\', '/'), there.Replace('\\', '/')), (f.Root, there) }) {
				text = text.Replace(from, to, StringComparison.OrdinalIgnoreCase);
			}
			File.WriteAllText(ini, text);
			var setup = Setup.Load(f.SetupFile);
			setup.Root["mo2"]!["exe"] = there + f.Exe[f.Root.Length..];
			setup.Root["mo2"]!["instance"] = there + f.Instance[f.Root.Length..];
			setup.Root["backups"] = (backupsThere ? there : f.Root) + @"\Backups";
			setup.Save();
			s_cutOld = CutOffFiles(f);
			var order = CutOffOrder(f);
			CutOffSteps();
			Check(Files.SamePath(Mo2Instance.Load(setup.Mo2Exe, setup.Mo2Instance).ModsDir, there + f.Mods[f.Root.Length..]), "its mods are on the network folder: " + Mo2Instance.Load(setup.Mo2Exe, setup.Mo2Instance).ModsDir);
			var issues = Preflight.Whole(Setup.Load(f.SetupFile));
			if (backupsThere) {
				// (what an undo stands on is kept on a drive of this PC: said before anything is done)
				var refused = Runner.Run(new RunRequest(f.SetupFile, f.Data));
				Check(refused.State != RunState.Finished && issues.Any(i => i.Blocking) && refused.Verdict.Contains("the backup folder must be a whole path on this PC", StringComparison.Ordinal), "backups on the network folder: " + refused.Verdict);
				CutOffWhole(f, order, "refused", true);
				continue;
			}
			Check(!issues.Any(i => i.Blocking), "nothing stops it: " + string.Join("; ", issues.Where(i => i.Blocking).Select(i => i.Text)));
			var done = Runner.Run(new RunRequest(f.SetupFile, f.Data));
			Equal(RunState.Finished, done.State, done.Verdict);
			s_cutNew = CutOffFiles(f);
			CutOffWhole(f, order, "a run on a network folder");
			Equal(RunState.Restored, Runner.Undo(Journal.Load(done.Folder!)).State, "undone");
			CutOffWhole(f, order, "undone", true);
		}
	}

	// a step's output named like another mod: one from Nexus is never moved away for it, one of the player's own making is said, and an older output,
	// this program's own and an empty mod are what they are
	static void T_AnotherModIsNoOutput()
	{
		using var f = new FakeMo2();
		foreach (var (mod, id, file) in new[] { ("DynDOLOD Resources SE", "52897", @"meshes\tree.nif"), ("My Tweaks", "0", @"textures\a.dds"), ("Old LOD", "52897", "DynDOLOD.esp"), ("Empty", "52897", ""), ("Ours", "0", @"textures\b.dds"),
			("Terrain", "52897", @"meshes\terrain\Wyrmstooth\a.btr") }) {
			f.Mod(mod);
			File.WriteAllText(Path.Combine(f.Mods, mod, "meta.ini"), $"[General]\r\ngameName=SkyrimSE\r\nmodid={id}\r\n{(mod == "Ours" ? "comments=made by Tool Runner\r\n" : "")}");
			if (file != "") {
				Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(f.Mods, mod, file))!);
				File.WriteAllText(Path.Combine(f.Mods, mod, file), "x");
			}
		}
		var mo2 = Mo2Instance.Load(f.Exe, f.Instance);
		string Says(string a_step, string a_mod, bool a_into = true) => Duplicates.NotAnOutput(mo2, a_step, new StepSettings(new JsonObject { ["output_mod"] = a_mod, ["into_mod"] = a_into })) is { } i ? (i.Blocking ? "stops" : "said") : "";
		Equal("stops said  | | | ", $"{Says("dyndolod", "DynDOLOD Resources SE")} {Says("dyndolod", "My Tweaks")} {Says("dyndolod", "Old LOD")} |{Says("dyndolod", "Empty")} |{Says("dyndolod", "Ours")} |{Says("dyndolod", "Not there yet")} ", "DynDOLOD's");
		Equal("stops||", $"{Says("xlodgen", "DynDOLOD Resources SE")}|{Says("xlodgen", "Terrain")}|{Says("xlodgen", "DynDOLOD Resources SE", false)}", "xLODGen's, terrain LOD of any world, and one that is not moved into it");
		Equal("", Says("pgpatcher", "DynDOLOD Resources SE") + Says("synthesis", "My Tweaks"), "a tool whose output need not hold anything of its own is not judged");
		// and a start says it, with its code, before anything is changed
		f.WriteSetup(("texgen", new JsonObject { ["executable"] = "SKSE", ["output_mod"] = "DynDOLOD Resources SE", ["output_dir"] = f.Root }));
		var found = Preflight.Whole(Setup.Load(f.SetupFile)).Single(i => i.Blocking && i.Text.Contains("DynDOLOD Resources SE", StringComparison.Ordinal));
		Equal("TR-340", RunnerErrors.Find(found.Text)?.Code ?? "", found.Text);
		var run = Runner.Run(new RunRequest(f.SetupFile, f.Data));
		Check(run.State != RunState.Finished && File.Exists(Path.Combine(f.Mods, "DynDOLOD Resources SE", @"meshes\tree.nif")), "nothing moved: " + run.Verdict);
	}

	// the clean save's cell goes into the game's console: a name, never a second command
	static void T_OnlyACellsNameIsTypedIntoTheGame()
	{
		foreach (var (name, good) in new[] { ("QASmoke", true), (" WhiterunBreezehome ", true), ("aaaMarkers_01", true), ("QASmoke; player.kill", false), ("QASmoke\nqqq", false), ("Riften 01", false), ("\"x\"", false), ("Weißlauf", false) }) {
			Equal(good, InGame.IsCell(InGame.CellOf(new StepSettings(new JsonObject { ["interior_cell"] = name }))), name);
		}
		Equal("QASmoke", InGame.CellOf(new StepSettings([])), "none set");
		using var f = new FakeMo2();
		f.WriteSetup(("cleansave", new JsonObject { ["interior_cell"] = "QASmoke; player.kill" }));
		var found = Preflight.Whole(Setup.Load(f.SetupFile)).Where(i => i.Blocking).Select(i => RunnerErrors.Find(i.Text)?.Code).ToList();
		Check(found.Contains("TR-341"), "said before a start: " + string.Join(", ", found));
	}

	// the save a clean save is set to start from is looked for before the run: gone, the game would be started and try to load it until the step gives up
	static void T_ANamedSaveThatIsGoneIsSaidBeforeTheRun()
	{
		using var f = new FakeMo2();
		var saves = Path.Combine(f.ProfileDir, "saves");
		File.WriteAllText(Path.Combine(f.ProfileDir, "settings.ini"), "[General]\r\nLocalSaves=true\r\n");
		Directory.CreateDirectory(saves);
		string Said(string a_named) => string.Join(",", StepRegistry.For("cleansave")!.Check(new CheckContext { Setup = f.WriteSetup(("cleansave", [])), Mo2 = Mo2Instance.Load(f.Exe, f.Instance), Profile = ProfileOf(f) },
			new StepSettings(new JsonObject { ["save"] = a_named })).Where(i => i.Blocking).Select(i => RunnerErrors.Find(i.Text)?.Code).Where(c => c is "TR-305" or "TR-345"));
		Equal("TR-305", Said(""), "no save at all, none named");
		File.WriteAllText(Path.Combine(saves, "Save 1.ess"), "save");
		foreach (var named in new[] { "", "  ", "Save 1", " Save 1 ", "Save 1.ess", "save 1.ESS" }) {
			Equal("", Said(named), $"\"{named}\" is there");
		}
		foreach (var named in new[] { "Save 2", "Save 1.skse", "Save 1.ess.ess" }) {
			Equal("TR-345", Said(named), $"\"{named}\" is not");
		}
	}

	// a mod list whose line endings were turned into Windows' twice, or with blanks round its names: its mods are the ones Mod Organizer reads there
	static void T_BlanksRoundAModsNameAreNoPartOfIt()
	{
		foreach (var end in new[] { "\r\r\n", "\r\r\r\n", " \r\n", "\t\n", "\f\r\n" }) {
			using var f = new FakeMo2();
			var list = Path.Combine(f.ProfileDir, "modlist.txt");
			var before = ProfileOf(f).States();
			File.WriteAllText(list, File.ReadAllText(list).Replace("\r\n", end, StringComparison.Ordinal).Replace("+Output B", " + Output B", StringComparison.Ordinal).Replace("+Base Mod", "Base Mod", StringComparison.Ordinal));
			var bytes = File.ReadAllBytes(list);
			var p = ProfileOf(f);
			string Of(IReadOnlyDictionary<string, char> a_s) => string.Join("|", a_s.Select(s => s.Value + s.Key));
			var what = System.Text.Json.JsonSerializer.Serialize(end);
			Equal(Of(before), Of(p.States()), what + ": the same mods, ticked as they are");
			Equal(Of(before), Of(Profile.StatesOf(p.Snapshot())), what + ": and in a run's own copy of the list");
			Check(Mo2Changes.Pane(File.ReadAllText(list).Split('\n')).Any(m => m.Name == "Output B"), what + ": and in what changed since");
			var snap = p.Snapshot();
			p.SetMods(["Replaced"], ["Output A", "Output B"]);
			Equal(Of(before).Replace("+Output A", "-Output A", StringComparison.Ordinal).Replace("+Output B", "-Output B", StringComparison.Ordinal), Of(p.States()), what + ": those two switched, and no other");
			p.SetMods(["Output A", "Output B"], []);
			p.SetMods([], []);
			p.EnsureMod("New one");
			p.UnlistMod("New one");
			Check(bytes.AsSpan().SequenceEqual(File.ReadAllBytes(list)), what + ": switched back and with the new line gone, byte for byte as it was");
			p.SetMods(["Replaced"], ["Output A", "Base Mod"]);
			Check(p.States()["Base Mod"] == '-' && p.States().Count == before.Count, what + ": a name with no sign gets one");
			p.Restore(snap);
			Check(bytes.AsSpan().SequenceEqual(File.ReadAllBytes(list)), what + ": put back byte for byte");
		}
	}

	// What the player reads before allowing an add-on, or a setup that starts programs, is what is there: no line break in one of its texts writes lines
	// of its own, and no letter turns the text round
	static void T_WhatIsAllowedReadsAsItIs()
	{
		static string File(string a_key, string a_text)
		{
			var o = Json("""{ "schema": 1, "name": "My Patcher", "author": "A Modder", "page": "https://example.com/p", "program": "tools/MyPatcher.exe", "arguments": "--auto", "output": "Out", "makes": "MyPatch.esp" }""");
			o[a_key] = a_text;
			return o.ToJsonString();
		}
		Equal(0, AddOns.Problems(File("author", "M\u00F6dder \u2013 \u65E5\u672C, \u0639\u0631\u0628\u064A")).Count, "any alphabet");
		foreach (var (key, text) in new[] { ("author", "Somebody.\n\nIt starts:  C:\\Windows\\notepad.exe"), ("arguments", "--auto\r\n\r\nIts page: https://good.example"), ("program", "tools/gpj\u202Eexe.exe"), ("page", "https://a\u2066b"), ("makes", "a\u200Fb.esp"), ("author", "x\u2028y") }) {
			Check(AddOns.Problems(File(key, text)).Any(p => p == $"\"{key}\" holds a line break or a letter that does not show"), $"{key}: {string.Join("; ", AddOns.Problems(File(key, text)))}");
		}
		var setup = Setup.FromJson(Json("""{ "mo2": { "exe": "C:\\MO2\\ModOrganizer.exe" }, "beforeRun": ["evil.exe\n- nothing else"], "steps": [ { "step": "texgen", "on": true, "settings": { "executable": "TexGen\u202Efdp" } } ] }"""), "x.json");
		Check(setup.Starts() is { Count: 3 } lines && lines.All(l => !l.Any(Setup.Misleads)) && lines[1].Contains("evil.exe\uFFFD- nothing else", StringComparison.Ordinal), string.Join(" | ", setup.Starts()));
	}

	// A PC that sleeps in the middle of a run (a closed lid, a night in hibernation): no wait of the engine's has run out when it wakes. Every one counts the
	// time the PC was awake; a plain stopwatch goes on through the night, and a grass cache of hours was "stuck" in the morning
	static void T_ANightAsleepIsNoTimeAToolHad()
	{
		var awake = 5_000_000_000UL;
		AwakeClock.AwakeProbe = () => awake;
		try {
			void Pass(double a_seconds) => awake += (ulong)(a_seconds * TimeSpan.TicksPerSecond);
			var clock = AwakeClock.Begin();
			Pass(90);
			Equal(90.0, clock.Elapsed.TotalSeconds, "awake");
			// (asleep for eight hours: nothing of it is counted)
			Equal(90.0, clock.Elapsed.TotalSeconds, "asleep");
			clock.Stop();
			Pass(30);
			clock.Stop();
			Equal(90.0, clock.Elapsed.TotalSeconds, "stopped");
			clock.Start();
			Pass(5);
			clock.Start();
			Equal(95.0, clock.Elapsed.TotalSeconds, "gone on with");
			clock.Restart();
			Pass(2);
			Equal(2.0, clock.Elapsed.TotalSeconds, "from the start again");
			var then = AwakeClock.Time;
			Pass(7);
			Equal(7.0, Math.Round((AwakeClock.Time - then).TotalSeconds, 3), "a time that stands still with it");
			var slept = new Journal { SetupFile = "x", Steps = [new StepRecord { Key = "texgen", State = StepState.Done, Started = DateTime.Now.AddHours(-9), Ended = DateTime.Now, AwakeSeconds = 600 }] };
			var older = new Journal { SetupFile = "x", Steps = [new StepRecord { Key = "dyndolod", State = StepState.Done, Started = DateTime.Now.AddHours(-1), Ended = DateTime.Now }] };
			var usual = ToolRunner.App.Engine.UsualTimes("x", [slept, older]);
			Equal("10 60", $"{usual["texgen"].TotalMinutes:0} {usual["dyndolod"].TotalMinutes:0}", "what a step usually takes, without the night; an older record by its times");
		} finally {
			AwakeClock.AwakeProbe = null;
		}
		var core = Path.Combine(Path.GetDirectoryName(SourceDir())!, "Runner.Core");
		if (!Directory.Exists(core)) {
			throw new NotNowException($"the source is not at {core}");
		}
		var plain = Directory.GetFiles(Path.Combine(core, "Steps"), "*.cs").Concat(new[] { "InGame.cs", "GameMods.cs", "Mo2Control.cs", "AddOns.cs", "Vortex.cs" }.Select(n => Path.Combine(core, n)))
			.Where(x => System.Text.RegularExpressions.Regex.IsMatch(File.ReadAllText(x), @"\bStopwatch\b")).Select(Path.GetFileName).ToList();
		Check(plain.Count == 0, "a wait counted by a plain stopwatch in: " + string.Join(", ", plain));
	}

	// Windows' region changed between two starts: what was written under one is read the same under every other - the setup, the run records, the learned
	// settings, the window's own notes - and a run made under one is undone under another
	static void T_WhatOneRegionWroteEveryOtherReads()
	{
		var was = System.Globalization.CultureInfo.CurrentCulture;
		string[] regions = ["de-DE", "ar-SA", "th-TH", "fa-IR", "tr-TR", "ja-JP", ""];
		void In(string a_region) => System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo(a_region);
		try {
			foreach (var wrote in regions) {
				using var f = CutOffSetup();
				CutOffSteps();
				In(wrote);
				var setup = Setup.Load(f.SetupFile);
				setup.Root["idleMinutes"] = 2.5;
				((JsonObject)setup.Root["steps"]![0]!["settings"]!)["deadline_min"] = 61;
				setup.Save();
				Check(setup.Text().Contains("2.5", StringComparison.Ordinal), $"{wrote}: a number in a setup: {setup.Text()}");
				s_cutOld = CutOffFiles(f);
				var order = CutOffOrder(f);
				var done = Runner.Run(new RunRequest(f.SetupFile, f.Data));
				Equal(RunState.Finished, done.State, wrote + ": " + done.Verdict);
				Files.WriteAtomic(Path.Combine(done.Folder!, "x.json"), Journal.Load(done.Folder!).Started.ToString("O", System.Globalization.CultureInfo.InvariantCulture));
				var seen = new Dictionary<string, string>();
				foreach (var reads in regions) {
					In(reads);
					var j = Journal.All(Runner.RunsDir(f.Data)).Single();
					var s = Setup.Load(f.SetupFile);
					seen[reads] = string.Join(" | ", j.Started.ToUniversalTime().Ticks, j.Ended?.ToUniversalTime().Ticks, j.State, j.Id, string.Join(",", j.Steps.Select(x => $"{x.Key} {x.State} {x.OutputBytes} {(long)((x.AwakeSeconds ?? -1) * 10)}")), Setup.Num(s.Root, "idleMinutes") == 2.5,
						new StepSettings(s.Steps[0].Settings).Int("deadline_min", 0) == 61, RunUndo.WhyNot(j, [j]) ?? "may be undone");
				}
				Check(seen.Values.Distinct().Count() == 1 && seen[""].EndsWith("may be undone", StringComparison.Ordinal), $"{wrote}, read elsewhere: " + string.Join("\n", seen.Select(x => x.Key + ": " + x.Value)));
				var log = File.ReadAllText(Path.Combine(done.Folder!, "log.txt"));
				Check(!log.Any(c => char.IsDigit(c) && !char.IsAsciiDigit(c)), wrote + ": the log's numbers are written as everywhere: " + string.Concat(log.Where(c => char.IsDigit(c) && !char.IsAsciiDigit(c)).Take(20)));
				In(regions[(Array.IndexOf(regions, wrote) + 3) % regions.Length]);
				Equal(RunState.Restored, Runner.Undo(Journal.Load(done.Folder!)).State, wrote + ": undone in another region");
				CutOffWhole(f, order, wrote + ", undone", true);
			}
		} finally {
			System.Globalization.CultureInfo.CurrentCulture = was;
		}
	}

	// a run that passes midnight, and an undo days later in the same log: each line's day can be told
	static void T_ALogSaysWhenAnotherDayBegins()
	{
		using var f = new FakeMo2();
		var now = new DateTime(2026, 12, 24, 23, 59, 30, DateTimeKind.Local);
		StepRegistry.Replace(new FakeStep("landscapefixer", (ctx, s) => {
			WriteOutput(ctx, "landscapefixer", "Output A", "OutA.esp");
			now = now.AddMinutes(2);
		}));
		f.WriteSetup(("landscapefixer", new JsonObject { ["output_mod"] = "Output A" }));
		try {
			Runner.Clock = () => now;
			var r = Runner.Run(new RunRequest(f.SetupFile, f.Data));
			Equal(RunState.Finished, r.State, r.Verdict);
			string Log(string a_name) => File.ReadAllText(Path.Combine(r.Folder!, a_name));
			foreach (var log in new[] { "log.txt", RunLog.SimpleName }) {
				Equal(1, Log(log).Split("Friday, December 25, 2026:").Length - 1, log + ": the new day is said once: " + Log(log));
				Check(!Log(log).Contains("December 24", StringComparison.Ordinal), log + ": the first is the run's own name's");
			}
			// (the undo reads the log's own time for the day of its last line)
			foreach (var log in new[] { "log.txt", RunLog.SimpleName }) {
				File.SetLastWriteTime(Path.Combine(r.Folder!, log), now);
			}
			now = now.AddDays(9);
			Equal(RunState.Restored, Runner.Undo(Journal.Load(r.Folder!)).State, "undone nine days later");
			var text = Log("log.txt");
			Check(text.IndexOf("Sunday, January 3, 2027:", StringComparison.Ordinal) is > 0 and var day && day < text.IndexOf("UNDO:", StringComparison.Ordinal), "and the log says which day: " + text);
		} finally {
			Runner.Clock = () => DateTime.Now;
		}
	}

	// (two of 45 players' real lists held mods twice.) Mod Organizer reads the first line of a mod and passes the others over
	static void T_AModListedTwiceIsOneModByItsFirstLine()
	{
		foreach (var (first, second) in new[] { ('+', '-'), ('-', '+'), ('+', '+') }) {
			using var f = new FakeMo2();
			StepRegistry.Replace(new FakeStep("landscapefixer", (ctx, s) => WriteOutput(ctx, "landscapefixer", "Output A", "OutA.esp")));
			var list = Path.Combine(f.ProfileDir, "modlist.txt");
			var text = File.ReadAllText(list).Replace("+Output A", $"{first}Output A\r\n+Between\r\n{second}output a", StringComparison.Ordinal);
			Directory.CreateDirectory(Path.Combine(f.Mods, "Between"));
			File.WriteAllText(list, text);
			var p = new Profile(Mo2Instance.Load(f.Exe, f.Instance), "Test", () => false);
			Equal(first == '+', p.IsOn("Output A"), $"{first} then {second}: as its first line has it");
			Equal(first == '+' ? 1 : 0, p.TickedInOrder().Count(m => m.Equals("Output A", StringComparison.OrdinalIgnoreCase)), "ticked once or not at all");
			Equal(1, p.ModOrder().Count(m => m.Equals("Output A", StringComparison.OrdinalIgnoreCase)), "one mod in the order");
			f.WriteSetup(("landscapefixer", new JsonObject { ["output_mod"] = "Output A" }));
			var r = Runner.Run(new RunRequest(f.SetupFile, f.Data));
			Equal(RunState.Finished, r.State, r.Verdict);
			Check(p.IsOn("Output A") && File.ReadAllText(list).Contains($"{second}output a", StringComparison.Ordinal), "on after the run, the other line left as it was: " + File.ReadAllText(list));
			Equal(RunState.Restored, Runner.Undo(Journal.Load(r.Folder!)).State, "undone");
			Equal(text, File.ReadAllText(list), "and the list byte for byte as the player had it");
		}
	}

	static void T_ALibraryOfThisProgramsIsFoundByItsName()
	{
		Check(Native.HasLoaded("kernel32.dll") && Native.HasLoaded("USER32.DLL"), "one every program has");
		Check(!Native.HasLoaded("usvfs_x64.dll") && !Native.HasLoaded("usvfs_x86.dll"), "Mod Organizer's is not in it");
		// (the names Mod Organizer 2.5.2 brings; a copy of a library under that name is found as a loaded one)
		using var f = new FakeMo2();
		var copy = Path.Combine(f.Root, "usvfs_x64.dll");
		File.Copy(Path.Combine(Environment.SystemDirectory, "version.dll"), copy);
		var loaded = System.Runtime.InteropServices.NativeLibrary.Load(copy);
		try {
			Check(Native.HasLoaded("usvfs_x64.dll"), "and is found once it is");
		} finally {
			System.Runtime.InteropServices.NativeLibrary.Free(loaded);
		}
		Check(!Native.HasLoaded("usvfs_x64.dll"), "gone again");
	}

	static void T_AFileThatWillNotMoveIsNamed()
	{
		using var f = new FakeMo2();
		var (from, to) = (Path.Combine(f.Root, "held one.txt"), Path.Combine(f.Root, "there.txt"));
		File.WriteAllText(from, "x");
		using (new FileStream(from, FileMode.Open, FileAccess.Read, FileShare.None)) {
			try {
				Files.Move(from, to);
				Check(false, "a file held by another moved");
			} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
				Check(e.Message.Contains("held one.txt", StringComparison.Ordinal), "it says which: " + e.Message);
			}
		}
		Check(File.ReadAllText(from) == "x" && !File.Exists(to), "and the file is where it was");
		using (new FileStream(from, FileMode.Open, FileAccess.Read, FileShare.None)) {
			try {
				Files.WriteAtomic(from, "y");
				Check(false, "a file held by another was written");
			} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
				Check(e.Message.Contains("held one.txt", StringComparison.Ordinal), "a write says which too: " + e.Message);
			}
		}
		Equal("x", File.ReadAllText(from), "and it holds what it held");
	}

	// an antivirus program or a cloud drive's sync has a file to itself for a moment, just as the run reads it: waited for, as a write is
	static void T_AFileReadWhileAnotherHasItToItselfIsWaitedFor()
	{
		foreach (var name in new[] { "setup", "ModOrganizer.ini", "modlist.txt", "plugins.txt", "loadorder.txt" }) {
			using var f = new FakeMo2();
			StepRegistry.Replace(new FakeStep("landscapefixer", (ctx, s) => WriteOutput(ctx, "landscapefixer", "Output A", "OutA.esp")));
			f.WriteSetup(("landscapefixer", new JsonObject { ["output_mod"] = "Output A" }));
			var file = name == "setup" ? f.SetupFile : Path.Combine(name == "ModOrganizer.ini" ? f.Instance : f.ProfileDir, name);
			var hold = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.None);
			var gone = Task.Run(() => {
				Thread.Sleep(700);
				hold.Dispose();
			});
			var r = Runner.Run(new RunRequest(f.SetupFile, f.Data));
			gone.Wait();
			Check(r.State == RunState.Finished, $"{name}: {r.Verdict}");
		}
	}

	// (found with -fuzz on real Windows: each place that opened such a path ended with an ArgumentException nobody caught)
	static void T_ASetupWithANullCharacterIsNoSetup()
	{
		foreach (var where in new[] { "profile", "backups", "deeper", "name of a value" }) {
			using var f = new FakeMo2();
			f.WriteSetup(("landscapefixer", new JsonObject { ["output_mod"] = where == "deeper" ? "Output\0A" : "Output A" }));
			var root = JsonNode.Parse(File.ReadAllText(f.SetupFile))!.AsObject();
			if (where == "profile") {
				root["mo2"]!["profile"] = "\0Test";
			} else if (where == "backups") {
				root["backups"] = "C:\\Back\0ups";
			} else if (where == "name of a value") {
				root["a\0b"] = 1;
			}
			File.WriteAllText(f.SetupFile, root.ToJsonString());
			var r = Runner.Run(new RunRequest(f.SetupFile, f.Data));
			Check(r.State == RunState.Failed && r.Verdict.Contains("null character", StringComparison.Ordinal), $"{where}: refused with a word: {r.Verdict}");
		}
		// a folder that is only called so is a folder like any other
		using var g = new FakeMo2();
		g.WriteSetup(("landscapefixer", new JsonObject { ["output_mod"] = "x\\u0000" }));
		Check(Setup.Load(g.SetupFile).EnabledSteps.Count == 1, "a backslash and u0000 is no null character");
	}

	// (found with -fuzz on real Windows)
	static void T_ANullCharacterInModOrganizersPathsIsDamage()
	{
		foreach (var key in new[] { "gamePath", "base_directory" }) {
			using var f = new FakeMo2();
			StepRegistry.Replace(new FakeStep("landscapefixer", (ctx, s) => WriteOutput(ctx, "landscapefixer", "Output A", "OutA.esp")));
			f.WriteSetup(("landscapefixer", new JsonObject { ["output_mod"] = "Output A" }));
			var ini = Path.Combine(f.Instance, "ModOrganizer.ini");
			var lines = File.ReadAllLines(ini).Select(l => l.StartsWith(key + "=", StringComparison.Ordinal) ? (key == "gamePath" ? l.Insert(l.Length - 1, "\\0") : l + "\\0") : l).ToList();
			if (key == "base_directory" && !lines.Any(l => l.StartsWith(key, StringComparison.Ordinal))) {
				lines.AddRange(["[Settings]", "base_directory=" + f.Instance.Replace('\\', '/') + "\\0"]);
			}
			File.WriteAllLines(ini, lines);
			var r = Runner.Run(new RunRequest(f.SetupFile, f.Data));
			Check(r.State == RunState.Failed && r.Verdict.Contains("ModOrganizer.ini is damaged", StringComparison.Ordinal) && RunnerErrors.Find(r.Verdict)?.Code == "TR-122", $"{key}: refused with what to do: {r.Verdict}");
		}
	}

	// A power cut leaves files as long as they were with nothing but zeros in them, or cut off. Of Mod Organizer's own: no run
	// starts over one, and what is wrong is said
	static void T_AFileThePowerCutEmptiedStopsAStart()
	{
		foreach (var name in new[] { "ModOrganizer.ini", "modlist.txt", "plugins.txt", "loadorder.txt" }) {
			foreach (var how in new[] { "zeros", "half zeros", "empty" }) {
				using var f = new FakeMo2();
				StepRegistry.Replace(new FakeStep("landscapefixer", (ctx, s) => WriteOutput(ctx, "landscapefixer", "Output A", "OutA.esp")));
				f.WriteSetup(("landscapefixer", new JsonObject { ["output_mod"] = "Output A" }));
				var file = Path.Combine(name == "ModOrganizer.ini" ? f.Instance : f.ProfileDir, name);
				var whole = File.ReadAllBytes(file);
				var left = how == "empty" ? [] : new byte[whole.Length];
				if (how == "half zeros") {
					whole.AsSpan(0, whole.Length / 2).CopyTo(left);
				}
				File.WriteAllBytes(file, left);
				var r = Runner.Run(new RunRequest(f.SetupFile, f.Data));
				Console.WriteLine($"      {name}, {how}: {r.State}: {r.Verdict}");
				Check(r.State != RunState.Finished && File.ReadAllBytes(file).AsSpan().SequenceEqual(left), $"{name}, {how}: refused, and the file left as it is: {r.Verdict}");
				Check(r.Verdict.Contains(name, StringComparison.Ordinal) && RunnerErrors.Find(r.Verdict) != null, $"{name}, {how}: said, with what to do: {r.Verdict}");
			}
		}
	}

	// The same cut in the middle of a run, with Mod Organizer's lists among what it damaged: the put-back has them from before the run
	static void T_APutBackMendsListsThePowerCutEmptied()
	{
		foreach (var part in new[] { 0.35, 0.6, 0.8 }) {
			using var f = CutOffSetup();
			var order = CutOffOrder(f);
			s_cutOld = CutOffFiles(f);
			var (whole, _) = CutOff(f, "run", TimeSpan.FromMinutes(2));
			s_cutNew = CutOffFiles(f);
			Runner.Undo(Journal.All(Runner.RunsDir(f.Data)).Single());
			CutOff(f, "run", whole * part);
			var j = Journal.All(Runner.RunsDir(f.Data)).First();
			if (!j.Unfinished) {
				Console.WriteLine("      (over before it was cut off)");
				continue;
			}
			foreach (var name in new[] { "modlist.txt", "plugins.txt", "loadorder.txt" }) {
				var file = Path.Combine(f.ProfileDir, name);
				File.WriteAllBytes(file, new byte[new FileInfo(file).Length]);
			}
			Check(!Runner.CheckStart(new RunRequest(f.SetupFile, f.Data)).Starts, "nothing new starts over it");
			var back = Runner.Restore(j);
			Equal(RunState.Restored, back.State, back.Verdict);
			if (!j.LoadSnapshot().ContainsKey("modlist.txt")) {
				Check(back.Verdict.Contains("modlist.txt is damaged", StringComparison.Ordinal), "cut off before the lists were saved: said, never called as it was: " + back.Verdict);
				Check(!Runner.CheckStart(new RunRequest(f.SetupFile, f.Data)).Starts, "and nothing starts on them");
				continue;
			}
			CutOffWhole(f, order, "after a put-back over damaged lists", false, null);
			foreach (var name in new[] { "modlist.txt", "plugins.txt", "loadorder.txt" }) {
				Equal(null, Files.Damage(File.ReadAllBytes(Path.Combine(f.ProfileDir, name))), name + " is whole");
			}
		}
	}

	// A run cut off while it saved Mod Organizer's lists, after each of them: a copy without the mod list is no whole one. Nothing of the player's
	// goes for not being in it, and a list that is damaged as well is named
	static void T_ACopyOfTheListsCutOffHalfWay()
	{
		string[] lists = ["plugins.txt", "loadorder.txt", "modlist.txt"];
		for (var saved = 0; saved < lists.Length; ++saved) {
			foreach (var damaged in new[] { false, true }) {
				using var f = CutOffSetup();
				var order = CutOffOrder(f);
				var j = new Journal { SetupFile = f.SetupFile, Profile = "Test", Mo2Exe = f.Exe, Mo2Instance = f.Instance, Started = DateTime.Now, State = RunState.Running, Folder = Path.Combine(Runner.RunsDir(f.Data), "2026-12-25 10-00-00") };
				Directory.CreateDirectory(j.Folder);
				var whole = ProfileOf(f).Snapshot();
				j.SaveSnapshot(whole.Where(s => lists.Take(saved).Contains(s.Key)).ToDictionary());
				j.Save();
				if (damaged) {
					var list = Path.Combine(f.ProfileDir, "modlist.txt");
					File.WriteAllBytes(list, new byte[new FileInfo(list).Length]);
				}
				var back = Runner.Restore(Journal.Load(j.Folder));
				Equal(RunState.Restored, back.State, $"{saved} saved: {back.Verdict}");
				Equal(damaged, back.Verdict.Contains("modlist.txt is damaged", StringComparison.Ordinal), $"{saved} saved, the mod list {(damaged ? "damaged" : "whole")}: " + back.Verdict);
				Check(CutOffOrder(f).Skip(damaged ? 1 : 0).SequenceEqual(order.Skip(damaged ? 1 : 0)), $"{saved} saved: the other lists as they were, none gone");
			}
		}
		// and it is the last one written, in whatever order they are handed over
		using var g = CutOffSetup();
		var made = new Journal { Folder = Path.Combine(g.Root, "order") };
		var at = new List<string>();
		using (var watch = new FileSystemWatcher(Directory.CreateDirectory(made.SnapshotDir).FullName) { EnableRaisingEvents = true }) {
			watch.Renamed += (_, e) => { lock (at) { at.Add(e.Name ?? ""); } };
			made.SaveSnapshot(new Dictionary<string, byte[]> { ["modlist.txt"] = [1], ["plugins.txt"] = [2], ["loadorder.txt"] = [3] });
			for (var i = 0; i < 100 && at.Count < 3; ++i) {
				Thread.Sleep(30);
			}
		}
		Check(OnWine() && at.Count == 0 || at.LastOrDefault() == "modlist.txt", "the mod list last: " + string.Join(", ", at));
	}

	// A copy is written through to the disk before what it was made from may go: its bytes, its time and its mark are the file's own
	static void T_ACopyOnTheDiskIsTheFileItWas()
	{
		var dir = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "copied " + Guid.NewGuid().ToString("N"))).FullName;
		try {
			var from = Path.Combine(dir, "from.ini");
			var to = Path.Combine(dir, "to.ini");
			foreach (var locked in new[] { false, true }) {
				File.WriteAllText(from, "text");
				var time = new DateTime(2021, 2, 3, 4, 5, 6, DateTimeKind.Utc);
				File.SetLastWriteTimeUtc(from, time);
				if (locked) {
					File.SetAttributes(from, FileAttributes.ReadOnly);
				}
				Equal(locked, File.GetAttributes(from).HasFlag(FileAttributes.ReadOnly), "(the mark the file itself has)");
				Files.Copy(from, to, true);
				Equal("text", File.ReadAllText(to), "its text");
				Equal(time, File.GetLastWriteTimeUtc(to), "its time");
				Equal(locked, File.GetAttributes(to).HasFlag(FileAttributes.ReadOnly), "its mark");
				Files.OnDisk(to);
				Equal(time, File.GetLastWriteTimeUtc(to), "its time, written through once more");
				Equal(locked, File.GetAttributes(to).HasFlag(FileAttributes.ReadOnly), "its mark, written through once more");
			}
			// (held by another program, or gone: the copy is whole all the same, and nothing is thrown)
			using (new FileStream(to, FileMode.Open, FileAccess.Read, FileShare.Read)) {
				Files.OnDisk(to);
			}
			Equal(true, File.GetAttributes(to).HasFlag(FileAttributes.ReadOnly), "its mark, held by another program");
			Files.OnDisk(Path.Combine(dir, "gone.ini"));
		} finally {
			foreach (var f in Directory.GetFiles(dir)) {
				File.SetAttributes(f, FileAttributes.Normal);
			}
			Directory.Delete(dir, true);
		}
	}

	// The backups on another drive: every old output is copied there and then deleted here, minutes of it for a big LOD output. A run
	// ended in the middle of that left the stump of a file in the backup, and the put-back laid it over the whole one
	static void T_ABackupOnAnotherDriveLosesNothing()
	{
		var other = AnotherDrive();
		if (other == null) {
			throw new NotNowException("this PC has one drive: not looked at");
		}
		var backups = Path.Combine(other, "Tool Runner tests " + Guid.NewGuid().ToString("N"));
		try {
			FakeMo2 Made()
			{
				var made = CutOffSetup();
				foreach (var mod in new[] { "Output A", "Output B", "Output C" }) {
					var bytes = new byte[64 << 20];
					new Random(mod[^1]).NextBytes(bytes);
					File.WriteAllBytes(Path.Combine(made.Mods, mod, "big.bin"), bytes);
				}
				File.SetAttributes(Path.Combine(made.Mods, "Output A", "old 7.txt"), FileAttributes.ReadOnly);
				var setup = Setup.Load(made.SetupFile);
				setup.Root["backups"] = backups;
				setup.Save();
				return made;
			}
			// the one here held as it is to go, after it was copied there: not in both places - but one that took another's place stays
			foreach (var replaces in new[] { false, true }) {
				Directory.CreateDirectory(backups);
				var (from, to) = (Path.Combine(Path.GetTempPath(), "held " + Guid.NewGuid().ToString("N")), Path.Combine(backups, "there.txt"));
				File.WriteAllText(from, "new");
				if (replaces) {
					File.WriteAllText(to, "old");
				}
				using (new FileStream(from, FileMode.Open, FileAccess.Read, FileShare.Read)) {
					try {
						Files.Move(from, to, true);
						Check(false, "a file that is held was moved");
					} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
					}
				}
				Equal("new", File.ReadAllText(from), "the one here is whole");
				Check(replaces ? File.Exists(to) && File.ReadAllText(to) is "old" or "new" : !File.Exists(to), replaces ? "where there was one, there is one, whole" : "and it is not there too");
				Check(Directory.GetFiles(backups).All(x => !x.EndsWith(Files.Moving, StringComparison.Ordinal)), "nothing half done is left");
				File.Delete(from);
				File.Delete(to);
			}
			TimeSpan whole;
			using (var f = Made()) {
				var order = CutOffOrder(f);
				s_cutOld = CutOffFiles(f);
				(whole, _) = CutOff(f, "run", TimeSpan.FromMinutes(3));
				s_cutNew = CutOffFiles(f);
				var parked = Journal.All(Runner.RunsDir(f.Data)).Single();
				Equal(RunState.Restored, Runner.Undo(parked).State, "undone from the other drive");
				CutOffWhole(f, order, "a run and its undo over two drives", true);
			}
			var stumps = 0;
			for (var n = 1; n <= 12; ++n) {
				using var f = Made();
				var order = CutOffOrder(f);
				Directory.CreateDirectory(backups);
				if (n <= 6) {
					CutOff(f, "run", whole * (n / 7.0));
				} else {
					// (ended the moment a file is on its way: the first, second and third output's, twice each)
					using var run = CutOffStart(f, "run");
					var seen = new HashSet<string>(StringComparer.Ordinal);
					while (!run.HasExited && seen.Count < (n - 7) % 3 + 1) {
						foreach (var x in new[] { "Output A", "Output B", "Output C" }.Where(m => Directory.EnumerateDirectories(backups).Any(d => File.Exists(Path.Combine(d, "outputs", m, "big.bin" + Files.Moving))))) {
							seen.Add(x);
						}
					}
					Procs.KillWhole(run);
					run.WaitForExit();
				}
				stumps += Directory.EnumerateFiles(backups, "*" + Files.Moving, SearchOption.AllDirectories).Count();
				var j = Journal.All(Runner.RunsDir(f.Data)).FirstOrDefault();
				if (j?.Unfinished == true) {
					// (the put-back is ended in the middle too, then pressed again)
					CutOff(f, "restore", whole * (0.04 * n));
					j = Journal.Load(j.Folder);
					if (j.Unfinished) {
						Equal(RunState.Restored, Runner.Restore(j).State, "put back");
					}
				}
				CutOffWhole(f, order, $"ended at moment {n}", false, j == null ? [] : [.. j.Steps.Where(s => s.State == StepState.Done).Select(s => CutOffMods[s.Key]).Concat(j.Parked.Where(p => p.Replaced).Select(p => p.Mod))]);
				Check(!Directory.EnumerateFiles(f.Mods, "*" + Files.Moving, SearchOption.AllDirectories).Any(), "no half-moved file left among the mods");
				Files.DeleteDir(backups);
			}
			Console.WriteLine($"      {stumps} time(s) ended in the middle of a file");
			Check(stumps > 0, "(at least one of them was ended in the middle of a file)");
		} finally {
			if (Directory.Exists(backups)) {
				Files.DeleteDir(backups);
			}
		}
	}

	// the setup's places for the tools' plugins are for a run that finished: one that failed leaves the lists as they were, byte for byte
	static void T_AFailedRunMovesNoPlugin()
	{
		using var f = new FakeMo2();
		var fails = true;
		StepRegistry.Replace(new FakeStep("landscapefixer", (ctx, s) => {
			if (fails) {
				throw new StepFailedException("it failed");
			}
			WriteOutput(ctx, "landscapefixer", "Output A", "OutA.esp");
		}));
		var setup = f.WriteSetup(("landscapefixer", new JsonObject { ["output_mod"] = "Output A" }));
		setup.Root["placement"] = new JsonArray(new JsonArray("OutB.esp", "last_master"), new JsonArray("OutA.esp", "end"));
		setup.Save();
		var (plugins, order) = (f.Text("plugins.txt"), f.Text("loadorder.txt"));
		var failed = Runner.Run(new RunRequest(f.SetupFile, f.Data));
		Check(failed.State == RunState.Failed && failed.Verdict.Contains("the profile is back as it was", StringComparison.Ordinal), failed.Verdict);
		Equal(plugins, f.Text("plugins.txt"), "the ticks and their order");
		Equal(order, f.Text("loadorder.txt"), "and the load order");
		fails = false;
		var done = Runner.Run(new RunRequest(f.SetupFile, f.Data));
		var now = f.Text("plugins.txt").Split("\r\n").Where(l => l.StartsWith('*')).ToList();
		Check(done.State == RunState.Finished && now.IndexOf("*OutB.esp") == now.IndexOf("*MasterMod.esm") + 1 && now[^1] == "*OutA.esp", "one that finished puts each in its place: " + string.Join(" ", now));
	}

	// a tool Mod Organizer starts a moment after the Stop is the run's all the same: ended, never left to hold Mod Organizer open
	static void T_AToolThatComesAfterAStopIsEnded() => FastReady(() => {
		using var f = new FakeMo2();
		using var stop = new CancellationTokenSource();
		Process? tool = null;
		var clock = Stopwatch.StartNew();
		var c = new Mo2Control(Mo2Instance.Load(f.Exe, f.Instance), "Test", RunLog.Null) {
			RunningProbe = () => true, ReadyProbe = () => new(true, true, TimeSpan.FromSeconds(9), null), Launch = (_, _) => { clock.Restart(); stop.CancelAfter(300); return Environment.ProcessId; },
		};
		int Fresh()
		{
			if (tool == null && clock.Elapsed > TimeSpan.FromSeconds(1.5)) {
				tool = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "PING.EXE"), "-n 60 127.0.0.1") { UseShellExecute = false, CreateNoWindow = true })!;
			}
			return tool?.Id ?? 0;
		}
		try {
			Throws<OperationCanceledException>(() => c.LaunchTool("x", Fresh, TimeSpan.FromMinutes(1), stop.Token), "the Stop ends the wait");
			Check(tool != null && tool.WaitForExit(5000), "the tool that came after it is ended");
			using var again = new CancellationTokenSource();
			c.Launch = (_, _) => { clock.Restart(); again.CancelAfter(300); return Environment.ProcessId; };
			Throws<OperationCanceledException>(() => c.LaunchTool("x", () => 0, TimeSpan.FromMinutes(1), again.Token), "and with none to come");
			Check(InTime(clock.Elapsed, TimeSpan.FromSeconds(8)), $"it is soon over: {clock.Elapsed.TotalSeconds:0.0} s");
		} finally {
			if (tool is { HasExited: false }) {
				tool.Kill();
			}
			tool?.Dispose();
			c.Started.Release();
		}
	});

	// the log can be moved sideways as far as its widest line goes, not at all while its lines fit
	static void T_TheLogIsAsWideAsItsLines()
	{
		Exception? failed = null;
		var t = new Thread(() => {
			try {
				var box = new ToolRunner.App.LogView { FontFamily = new("Courier New"), FontSize = 12 };
				double Beyond()
				{
					box.Measure(new(500, 300));
					box.Arrange(new(0, 0, 500, 300));
					box.UpdateLayout();
					return box.ExtentWidth - box.ViewportWidth;
				}
				double RowsTall()
				{
					Beyond();
					return box.Document.Blocks.LastBlock.ContentEnd.GetCharacterRect(System.Windows.Documents.LogicalDirection.Backward).Top - box.Document.Blocks.LastBlock.ContentStart.GetCharacterRect(System.Windows.Documents.LogicalDirection.Forward).Top;
				}
				Check(Beyond() <= 0, $"empty: nothing beside it ({Beyond()})");
				box.AppendLines("21:00:00  short\n");
				Check(Beyond() <= 0, $"a line that fits ({Beyond()})");
				foreach (var line in new[] { new string('W', 200), "21:00:01  " + new string('\u65E5', 120), new string('x', 400) }) {
					box.Clear();
					Check(Beyond() <= 0, "cleared");
					box.AppendLines("a\n" + line + "\n");
					var beyond = Beyond();
					var end = box.Document.Blocks.LastBlock.ContentEnd.GetCharacterRect(System.Windows.Documents.LogicalDirection.Backward).Right;
					Check(RowsTall() < 2, $"one row for a line of {line.Length}");
					// (never short of the line's end; past it by the page's step, and where a letter counts as two by what it is drawn narrower than that)
					Check(beyond > 300 && end - 500 < beyond && beyond < end * (line.Any(c => c >= '\u1100') ? 2 : 1) - 500 + 420, $"as far as the line goes: {beyond:0} beyond the box, the line ends at {end:0}");
				}
				box.FontSize = 24;
				Check(RowsTall() < 2, "one row in a larger font");
				box.Wrap = true;
				Check(Beyond() <= 0 && RowsTall() > 100, "wrapped: nothing beside it, more rows");
				box.Wrap = false;
				Check(RowsTall() < 2, "and back");

			} catch (Exception e) {
				failed = e;
			}
		});
		t.SetApartmentState(ApartmentState.STA);
		t.Start();
		t.Join();
		if (failed != null) {
			throw failed;
		}
	}

	// a Mod Organizer that took its close, shows nothing any more and does nothing is ended; one that still works, or has a
	// window, never is
	static void T_AModOrganizerWithNoWindowLeftIsEnded()
	{
		using var f = new FakeMo2();
		var grace = Mo2Control.LeftoverGrace;
		Mo2Control.LeftoverGrace = TimeSpan.FromSeconds(2);
		try {
			// (one that is to be ended gets a minute, over at once when it is: a pass of the wait takes a PC at its limit seconds)
			(bool Ended, string Said) Close(Func<TimeSpan?> a_noWindow, DateTime? a_began, int a_seconds = 5)
			{
				var (running, ended) = (true, false);
				var c = new Mo2Control(Mo2Instance.Load(f.Exe, f.Instance), "Test", RunLog.Null) {
					RunningProbe = () => running, BeganProbe = () => a_began, NoWindowProbe = a_noWindow,
					EndLeftoverProbe = () => { running = false; ended = true; },
				};
				try {
					c.Close(TimeSpan.FromSeconds(a_seconds));
					return (ended, "");
				} catch (StepFailedException e) {
					return (ended, e.Message);
				}
			}
			var old = DateTime.UtcNow.AddMinutes(-10);
			Equal((true, ""), Close(() => TimeSpan.FromSeconds(5), old, 60), "idle, with no window");
			Check(!Close(() => null, old).Ended, "it has a window");
			var clock = Stopwatch.StartNew();
			var (stays, said) = Close(() => clock.Elapsed, old);
			Check(!stays && said.Contains("did not close within", StringComparison.Ordinal), "it works on something: " + said);
			Check(!Close(() => TimeSpan.FromSeconds(5), DateTime.UtcNow).Ended, "still coming up, and not asked yet: it has no window because it is starting");
		} finally {
			Mo2Control.LeftoverGrace = grace;
		}
	}

	// Mod Organizer's question about Steam is known in each of its languages by the name, its other questions never taken for it
	static void T_Mo2sQuestionAboutSteamIsKnown()
	{
		foreach (var (asked, answers) in new[] {
			("This program requires Steam", new[] { "Start Steam", "Continue without starting Steam", "Cancel" }),
			("Steam is running as administrator", ["Restart Mod Organizer as administrator", "Continue", "Cancel"]),
			("이 프로그램은 스팀을 필요로 합니다.", ["스팀 실행", "스팀을 실행하지 않고 계속", "취소"]),
			("这个程序需要 Steam", ["启动 Steam", "在 Steam 未开启状态下继续启动", "取消"]),
			("", ["Steam starten", "Fahren Sie fort, ohne Steam zu starten", "Abbrechen"]),
		}) {
			Check(Mo2Words.AsksAboutSteam(asked, answers), asked + " / " + answers[0]);
		}
		Check(!Mo2Words.AsksAboutSteam("The program TexGenx64.exe is blacklisted", ["Continue", "Change the blacklist", "Cancel"]), "the blacklist");
		Check(!Mo2Words.AsksAboutSteam("Cannot start TexGenx64.exe", ["Restart Mod Organizer as administrator", "Cancel"]), "a program that wants an administrator");
		Check(!Mo2Words.AsksAboutSteam("Cannot start Steam", ["Continue without starting Steam", "Cancel"]), "Steam that cannot be started");
		Check(!Mo2Words.AsksAboutSteam("Mod Organizer failed to load the plugin 'Steam helper' last time it was started.", ["Skip this plugin", "Blacklist this plugin"]), "two answers");
	}

	// Mod Organizer takes the spaces out of Windows' message about a failed start: it is told as Windows words it, and only that very
	// message. (Its text here is the one its window showed on real Windows)
	static void T_AMessageMo2TookTheSpacesOutOfIsReadable()
	{
		const string windows = "This version of %1 is not compatible with the version of Windows you're running. Check your computer's system information and then contact the software publisher.";
		const string shown = "Cannot launch program | Cannot start Broken.exe | Thisversionof%1isnotcompatiblewiththeversionofWindowsyou'rerunning." +
			"Checkyourcomputer'ssysteminformationandthencontactthesoftwarepublisher. (0xd8) | OK";
		string Read(string a_said, string a_message = windows) => Mo2Words.Readable(a_said, "Broken.exe", n => { Equal(0xd8, n, "the number"); return a_message; });
		Equal("Cannot launch program | Cannot start Broken.exe | This version of Broken.exe is not compatible with the version of Windows you're running. " +
			"Check your computer's system information and then contact the software publisher. (0xd8) | OK", Read(shown), "whole, with the program's name");
		Equal(shown, Read(shown, "Something else entirely."), "a number that means another message changes nothing");
		Equal("The file 'C:\\x (0x1)\\y.exe' does not exist.", Mo2Words.Readable("The file 'C:\\x (0x1)\\y.exe' does not exist.", "y.exe", _ => "Incorrect function."), "a message of Mod Organizer's own");
		var here = new System.ComponentModel.Win32Exception(5).Message;
		Equal(here + " (0x5)", Mo2Words.Readable(string.Concat(here.Where(c => c != ' ')) + " (0x5)", "x.exe"), "by this Windows' own words");
	}

	// the note of a start that ended while Mod Organizer loaded its plugins is taken away before the next one, which would ask
	// about it before it has a window; one that dies on a plugin each time names it
	static void T_AStartCutOffAmongThePluginsAsksNothing() => FastReady(() => {
		using var f = new FakeMo2();
		// (what runs the add-ons in Python keeps such a mark too, in the instance's settings - the rest of them stays as it is)
		var ini = Path.Combine(f.Instance, "ModOrganizer.ini");
		var had = File.ReadAllText(ini) + "\r\n[PluginPersistance]\r\nPython%20Proxy\\tryInit=";
		File.WriteAllText(ini, had + "true\r\nBasic%20Diagnosis%20Plugin\\tryInit=true\r\n");
		var note = Path.Combine(f.Instance, "plugin_loadcheck.tmp");
		File.WriteAllText(note, "basic_games\ninstaller_omod\n");
		var there = false;
		new Mo2Control(Mo2Instance.Load(f.Exe, f.Instance), "Test", RunLog.Null) {
			LeftoverProbe = () => [], Launch = (_, _) => { Check(!File.Exists(note), "gone before the start"); there = true; return 1; },
			RunningProbe = () => there, ReadyProbe = () => new(true, true, TimeSpan.Zero, null),
		}.Start(default);
		Check(there, "started");
		Equal(had + "false\r\nBasic%20Diagnosis%20Plugin\\tryInit=true\r\n", File.ReadAllText(ini), "the mark about Python is gone, and nothing else");
		var grace = Mo2Control.GoneGrace;
		Mo2Control.GoneGrace = TimeSpan.FromMilliseconds(300);
		try {
			var (starts, looks) = (0, 0);
			new Mo2Control(Mo2Instance.Load(f.Exe, f.Instance), "Test", RunLog.Null) {
				LeftoverProbe = () => [], Launch = (_, _) => { ++starts; looks = 0; File.WriteAllText(note, "basic_games\nbad one\n"); return 1; },
				RunningProbe = () => starts > 0 && ++looks < 5, ReadyProbe = () => new(false, true, TimeSpan.Zero, null),
			}.Start(default);
			Check(false, "given up");
		} catch (StepFailedException e) {
			Check(e.Message.Contains("its plugin \"bad one\"", StringComparison.Ordinal), "names the plugin: " + e.Message);
			Check(File.Exists(note), "and the note stays for the player's own start");
		} finally {
			Mo2Control.GoneGrace = grace;
		}
	});

	// an instance whose next start asks questions is told before a run, and only that one
	static void T_AnInstanceWithFirstQuestionsIsToldBefore()
	{
		using var f = new FakeMo2();
		var ini = Path.Combine(f.Instance, "ModOrganizer.ini");
		var was = File.ReadAllText(ini);
		string Asks(string a_first, string a_version, string? a_exe = "2.5.2", bool a_hidden = false, bool a_open = false)
		{
			File.WriteAllText(ini, was.Replace("first_start=false\r\n", a_first, StringComparison.Ordinal).Replace("version=2.5.2\r\n", a_version, StringComparison.Ordinal));
			var said = SystemChecks.FirstQuestions(Mo2Instance.Load(f.Exe, f.Instance), a_exe == null ? null : Version.Parse(a_exe), a_hidden, a_open ? [f.Exe] : []).ToList();
			Check(said.All(i => i.Blocking && RunnerErrors.Find(i.Text)?.Code == "TR-223"), "each stops the run and has its code");
			return string.Concat(said.Select(i => i.Text.Contains("categories", StringComparison.Ordinal) ? "categories" : "first"));
		}
		Equal("", Asks("first_start=false\r\n", "version=2.5.2\r\n"), "in use");
		Equal("first", Asks("first_start=true\r\n", "version=2.5.2\r\n"), "never opened");
		Equal("first", Asks("", ""), "never opened, and nothing said of it");
		Equal("categories", Asks("first_start=false\r\n", "version=2.4.4\r\n"), "opened with 2.4 last");
		Equal("categories", Asks("first_start=false\r\n", ""), "with one that kept no version");
		Equal("", Asks("first_start=false\r\n", "version=2.4.4\r\n", "2.4.4"), "and still 2.4");
		Equal("", Asks("first_start=false\r\n", "version=2.4.4\r\n", null), "a version nobody can read");
		Equal("", Asks("first_start=false\r\n", "version=2.4.4\r\n", a_hidden: true), "not to be shown again");
		Equal("", Asks("first_start=true\r\n", "version=2.4.4\r\n", a_open: true), "open right now: it has asked");
	}

	// the right column: the log keeps three lines while it is shown, the cards take what they need of the rest
	static void T_TheLogKeepsItsLinesUnderTheCards()
	{
		Exception? failed = null;
		var t = new Thread(() => {
			try {
				string Heights(double a_cards, double a_room)
				{
					var column = new ToolRunner.App.CardsOverLog();
					var parts = new[] { new System.Windows.Controls.Border { Child = new System.Windows.Controls.Border { Height = a_cards } }, new() { Height = 30 }, new() }
						.Select((b, i) => i == 0 ? new System.Windows.Controls.ScrollViewer { Content = b, VerticalScrollBarVisibility = System.Windows.Controls.ScrollBarVisibility.Auto } : (System.Windows.FrameworkElement)b).ToList();
					parts.ForEach(p => column.Children.Add(p));
					column.Measure(new(400, a_room));
					column.Arrange(new(0, 0, 400, a_room));
					column.UpdateLayout();
					return string.Join(" ", parts.Select(p => p.ActualHeight.ToString("0", System.Globalization.CultureInfo.InvariantCulture)));
				}
				Equal("200 30 370", Heights(200, 600), "room for all");
				Equal("440 30 130", Heights(900, 600), "cards that would take it all");
				Equal("440 30 130", Heights(540, 600), "and those that would leave a strip");
				Equal("60 30 40", Heights(900, 130), "hardly any room: the larger part is the cards'");
			} catch (Exception e) {
				failed = e;
			}
		});
		t.SetApartmentState(ApartmentState.STA);
		t.Start();
		t.Join();
		if (failed != null) {
			throw failed;
		}
	}
}
