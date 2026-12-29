// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json.Nodes;
using ToolRunner;
using ToolRunner.Steps;

namespace ToolRunner.Tests;

// Each step's last run, the logs, the tools' settings files, what the program keeps of its own
public static partial class Program
{
	// ------------------------------------------------------------------ each step's last run
	static StepRecord Ran(string a_key, StepState a_state, DateTime? a_started, int a_minutes = 5, string a_note = "") => new() {
		Key = a_key, Name = StepCatalog.Name(a_key), State = a_state, Started = a_started, Ended = a_started?.AddMinutes(a_minutes), Note = a_note,
	};

	// a day in the window is written in the window's language, in that language's own order, and by one function
	static void T_ADayIsWrittenInTheWindowsLanguage()
	{
		var at = new DateTime(2026, 12, 25, 18, 5, 0, DateTimeKind.Local);
		Equal("Fri Dec 25 18:05", Times.Stamp(at, true), "in English");
		Equal("Dec 25 18:05", Times.Stamp(at, false), "without the day's name");
		var seen = new HashSet<string>(StringComparer.Ordinal);
		try {
			foreach (var name in ToolRunner.App.WindowWords.Shipped()) {
				Check(ToolRunner.App.WindowWords.CultureOf(name) != null, name + ": whose days it writes is known");
				ToolRunner.App.WindowWords.Use(new Dictionary<string, string> { ["Start"] = "x" }, name);
				var said = Times.Stamp(at, true);
				Check(!said.StartsWith("Fri", StringComparison.Ordinal) && said.Contains("25", StringComparison.Ordinal) && said.EndsWith("18:05", StringComparison.Ordinal), $"{name}: {said}");
				Equal(said, LastRuns.When(at, true), name + ": the step's card");
				Equal("Fri Dec 25 18:05", LastRuns.When(at, false), name + ": the log stays English");
				Check(seen.Add(said), $"{name}: no two languages write it alike: {said}");
			}
			ToolRunner.App.WindowWords.Use(new Dictionary<string, string> { ["Start"] = "x" }, "Deutsch");
			Check(Times.Stamp(at, false).StartsWith("25. Dez", StringComparison.Ordinal), "the day first where the language has it first: " + Times.Stamp(at, false));
			Check(ToolRunner.App.MainViewModel.CutOff(at, "S").Contains(Times.Stamp(at, true), StringComparison.Ordinal), "the band of a run that did not finish: " + ToolRunner.App.MainViewModel.CutOff(at, "S"));
		} finally {
			ToolRunner.App.WindowWords.Use(new Dictionary<string, string>());
		}
		Equal("Fri Dec 25 18:05", Times.Stamp(at, true), "English again");
		var app = Path.Combine(Path.GetDirectoryName(SourceDir())!, "Runner.App");
		var own = Directory.GetFiles(app, "*.cs").Where(f => System.Text.RegularExpressions.Regex.IsMatch(File.ReadAllText(f), "[\":](ddd|MMM) ")).Select(Path.GetFileName).ToList();
		Check(own.Count == 0, "no window file writes a day by itself: " + string.Join(", ", own));
	}

	static void T_LastRunsFindEachStepsLastRunAndLastFinish()
	{
		var t = new DateTime(2026, 11, 1, 20, 0, 0, DateTimeKind.Local);
		const string setup = @"C:\Setups\Test.json";
		var older = new Journal { SetupFile = setup, Started = t, Folder = "older", Steps = [Ran("texgen", StepState.Done, t), Ran("dyndolod", StepState.Done, t.AddMinutes(6))] };
		var newer = new Journal { SetupFile = setup.ToUpperInvariant(), Started = t.AddDays(1), Folder = "newer",
			Steps = [Ran("texgen", StepState.Failed, t.AddDays(1), 2, "it said no"), Ran("dyndolod", StepState.Skipped, null), Ran("pandora", StepState.Pending, null)] };
		var other = new Journal { SetupFile = @"C:\Setups\Other.json", Started = t.AddDays(2), Steps = [Ran("pandora", StepState.Done, t.AddDays(2))] };
		// the order runs come in does not matter
		var of = LastRuns.Of([older, other, newer], setup);
		Equal(StepState.Failed, of["texgen"].Latest?.State, "texgen's last run is the newer one that failed");
		Equal("older", of["texgen"].LastDone?.RunFolder, "and it last finished in the older run");
		Equal("older", of["dyndolod"].Latest?.RunFolder, "a step the newer run never reached keeps its older run as its last");
		Check(!of.ContainsKey("pandora"), "a step that never started in this setup has no last run (another setup's run is not its)");
		var failed = new LastRuns.Section("texgen", of["texgen"].Latest, of["texgen"].LastDone, []);
		Check(failed.Current && !failed.OutOfDate, "no change since it last finished: its output is current, even after a failed run");
		Check(LastRuns.Line(failed).Contains("failed", StringComparison.Ordinal) && LastRuns.Line(failed).Contains("last finished", StringComparison.Ordinal) &&
		      LastRuns.Line(failed).EndsWith(" - current", StringComparison.Ordinal), "the line: failed last time, finished before, current: " + LastRuns.Line(failed));
		var detail = string.Join("\n", LastRuns.Detail(failed, "Test", ["one line it wrote"]));
		Check(detail.Contains("it said no", StringComparison.Ordinal) && detail.Contains("its output is from then", StringComparison.Ordinal) &&
		      detail.Contains("What it did:\n  one line it wrote", StringComparison.Ordinal), "the card names the failure, the finished run and what it did: " + detail);
		var never = new LastRuns.Section("pandora", null, null, null);
		Equal("never run", LastRuns.Line(never), "a step that never ran");
		var unfinished = new LastRuns.Section("texgen", of["texgen"].Latest, null, null);
		Check(LastRuns.Line(unfinished).EndsWith("it has not finished yet", StringComparison.Ordinal) && !unfinished.Current && !unfinished.OutOfDate,
			"a step that never finished is neither current nor out of date");
	}

	static void T_LastRunsCountOnlyChangesMadeOutsideInTheProfile()
	{
		var since = new DateTime(2026, 11, 2, 12, 0, 0, DateTimeKind.Local);
		Mo2Changes.Change Row(int a_min, string a_who, string a_mod, string a_what, params string[] a_profiles) =>
			new(since.AddMinutes(a_min), a_who, a_mod, a_what, a_profiles);
		var rows = new[] {
			Row(-1, Mo2Changes.Outside, "Before", "ticked", "Test"),
			Row(1, Mo2Changes.Outside, "Grass Mod", "added (ticked, under Grass)", "test", "Other"),
			Row(2, "run of Tuesday", "By The Run", "unticked", "Test"),
			Row(3, Mo2Changes.Outside, "Elsewhere", "ticked", "Other"),
			Row(4, Mo2Changes.Outside, "Test", "profile added", "Test"),
			Row(5, Mo2Changes.Outside, "DynDOLOD Output", "unticked", "Test"),
			Row(6, Mo2Changes.Outside, "Tree Mod", "moved within Trees", "Test"),
			Row(7, Mo2Changes.Outside, "Looked At", "ticked", "Test"),
			Row(8, Mo2Changes.Outside, "Looked At", "unticked", "Test"),
		};
		var watched = since.AddDays(-1);
		var changes = LastRuns.ChangesSince(rows, [("New Mod", "removed (was under Misc)")], "Test", since, watched, m => m == "DynDOLOD Output")!;
		Equal("Grass Mod,Tree Mod,New Mod", string.Join(",", changes.Select(c => c.Mod)),
			"only changes made outside the runner, in this profile (any case), after it finished, not the setup's own mods, not one undone again - then the ones not kept yet");
		Equal("Looked At ticked", string.Join(",", LastRuns.ChangesSince(rows.Take(8), [], "Test", since, watched, _ => false)!.Where(c => c.Mod == "Looked At").Select(c => c.Mod + " " + c.What)),
			"a tick not undone still counts");
		Equal("1 added, 1 moved, 1 removed", LastRuns.Counted(changes), "counted by kind");
		Equal<IReadOnlyList<(string, string)>?>(null, LastRuns.ChangesSince(rows, null, "Test", since, watched, _ => false), "a mod list that could not be read now: not known, never \"current\"");
		// the history's edges: watched only since after it finished, or the kept rows cut short after it
		// finished - not known; a mod removed and installed again is a new copy (it counts), one installed and removed again is not
		Equal<IReadOnlyList<(string, string)>?>(null, LastRuns.ChangesSince(rows, [], "Test", since, since.AddMinutes(1), _ => false),
			"Mod Organizer watched only since after it finished: not known");
		Equal<IReadOnlyList<(string, string)>?>(null, LastRuns.ChangesSince(rows, [], "Test", since, null, _ => false), "never watched: not known");
		var full = Enumerable.Range(0, Mo2Changes.KeepRows).Select(i => Row(10 + i, Mo2Changes.Outside, "Busy Mod", i % 2 == 0 ? "ticked" : "unticked", "Test")).ToList();
		Equal<IReadOnlyList<(string, string)>?>(null, LastRuns.ChangesSince(full, [], "Test", since, watched, _ => false), "the kept rows cut short after it finished: not known");
		Equal(0, LastRuns.ChangesSince(full, [], "Test", since.AddSeconds(19 * 60 + 30), watched, _ => false)!.Count,
			"kept rows that still reach back past it are judged (an even run of ticks and unticks: back as it was)");
		var installs = new[] {
			Row(9, Mo2Changes.Outside, "Reinstalled", "removed (was under Misc)", "Test"),
			Row(10, Mo2Changes.Outside, "Reinstalled", "added (ticked, under Misc)", "Test"),
			Row(11, Mo2Changes.Outside, "Tried Out", "added (ticked, under Misc)", "Test"),
			Row(12, Mo2Changes.Outside, "Tried Out", "removed (was under Misc)", "Test"),
		};
		Equal("Reinstalled,Reinstalled", string.Join(",", LastRuns.ChangesSince(installs, [], "Test", since, watched, _ => false)!.Select(c => c.Mod)),
			"removed and installed again counts (its files may differ); installed and removed again does not");
		var t = since.AddHours(-1);
		var done = new LastRuns.Ran(t, "run", "DynDOLOD", StepState.Done, t, t.AddMinutes(24), "");
		var stale = new LastRuns.Section("dyndolod", done, done, changes);
		Check(stale.OutOfDate && LastRuns.Line(stale).EndsWith("changes in Mod Organizer since: 3", StringComparison.Ordinal), "out of date: " + LastRuns.Line(stale));
		var card = string.Join("\n", LastRuns.Detail(stale, "Test", []));
		Check(card.Contains("Out of date: changes in the profile Test since it finished: 1 added, 1 moved, 1 removed, e.g. Grass Mod: added", StringComparison.Ordinal) &&
		      card.Contains("Run it again", StringComparison.Ordinal) && !card.Contains("What it did", StringComparison.Ordinal), "the card says what changed: " + card);
		Check(LastRuns.Line(stale with { ChangedSince = null }).EndsWith("changes since: not known", StringComparison.Ordinal), "unknown is said as unknown");
		// its last finished run built into another mod than the setup names now: out of date, whatever changed
		var moved = new LastRuns.Section("dyndolod", done with { Output = "Old Output" }, done with { Output = "Old Output" }, [], "New Output");
		Check(moved.OutOfDate && !moved.Current && moved.BuiltElsewhere == "Old Output", "built into another mod than the setup names: out of date");
		Check(LastRuns.Line(moved).EndsWith("it built into Old Output then; the setup now names New Output", StringComparison.Ordinal), "the line says where: " + LastRuns.Line(moved));
		Check(string.Join("\n", LastRuns.Detail(moved, "Test", [])).Contains("Run it again to build there", StringComparison.Ordinal), "the card says what to do");
		Check(new LastRuns.Section("dyndolod", done, done, [], "New Output").Current, "a run from before outputs were recorded is judged by its changes only");
	}

	static void T_LastRunsReadTheStepsOwnLinesOfItsLog()
	{
		string[] log = [
			"21:00:00  === Synthesis ===",
			"21:00:01  synthesis said hello",
			"21:01:00  === Synthesis done in 1.0 min ===",
			"21:01:01  ",
			"21:01:02  === TexGen ===",
			"21:01:02  ",
			"21:01:03    a detail line nobody needs here",
			"21:01:04  ! a warning it gave",
			"21:02:00  made 1,234 textures",
			"21:06:00  === TexGen done in 5.0 min ===",
			"21:06:01  === DynDOLOD ===",
			"21:06:02  dyndolod line",
		];
		Equal("! a warning it gave|made 1,234 textures|=== TexGen done in 5.0 min ===", string.Join("|", LastRuns.LogLines(log, "TexGen")),
			"its own lines from its start to its done line, no detail lines, nothing of the steps around it");
		Equal("made 1,234 textures|=== TexGen done in 5.0 min ===", string.Join("|", LastRuns.LogLines(log, "TexGen", 2)), "at most the last few");
		Equal("half way", string.Join("|", LastRuns.LogLines(["21:00:00  === TexGen ===", "21:01:00  half way", "09:00:00  RESTORE: putting the profile back after the run that did not finish", "09:00:01  put back"], "TexGen")),
			"a step a crash cut off: its own lines, never the put-back's");
		string[] failed = ["10:00:00  === DynDOLOD ===", "10:00:05  starting", "10:01:00  !!! DynDOLOD FAILED: out of memory", "10:01:01  the run stopped"];
		Equal("starting|!!! DynDOLOD FAILED: out of memory", string.Join("|", LastRuns.LogLines(failed, "DynDOLOD")), "a failed step ends at its FAILED line");
		Equal(0, LastRuns.LogLines(log, "Pandora").Count, "a step the log never names has no lines");
	}

	static void T_LastRunsOwnModsAreTheSetupsOutputs()
	{
		var setup = Setup.FromJson(new JsonObject {
			["lodOutputs"] = new JsonArray("Old LOD"),
			["steps"] = new JsonArray(
				new JsonObject { ["step"] = "texgen", ["settings"] = new JsonObject { ["output_mod"] = "TexGen Output", ["replaces"] = new JsonArray("Older TexGen") } },
				new JsonObject { ["step"] = "shaders", ["settings"] = new JsonObject { ["caches"] = new JsonArray(
					new JsonObject { ["shader_mod"] = "Shader Mod", ["output_mod"] = "Shader Cache", ["settings_mod"] = "Shader Settings" }) } }),
		});
		var own = LastRuns.OwnMods(setup);
		Check(own.SetEquals(["Old LOD", "TexGen Output", "Older TexGen", "Shader Cache", "Shader Settings"]), "outputs, what they replace, the LOD outputs, each cache and its settings: " + string.Join(", ", own));
		Check(own.Contains("texgen output") && !own.Contains("Shader Mod"), "names in any case; the shader mod itself is the player's (its change matters)");
	}

	// the whole section off the disk: a run record, Mod Organizer's looks, the profile changed after the last look (read only)
	static void T_LastRunsBuildOffTheDisk()
	{
		using var f = new FakeMo2();
		var setup = f.WriteSetup(("texgen", new JsonObject { ["output_mod"] = "Output A" }), ("dyndolod", new JsonObject()));
		var mo2 = Mo2Instance.Load(f.Exe, f.Instance);
		var t = DateTime.Now.AddMinutes(-30);
		var j = new Journal { SetupFile = setup.File, Started = t, Ended = t.AddMinutes(6), State = RunState.Finished, Folder = Path.Combine(Runner.RunsDir(f.Data), "2026-11-02 21-00-00 Test"),
			Steps = [Ran("texgen", StepState.Done, t)] };
		Directory.CreateDirectory(j.Folder);
		j.Save();
		File.WriteAllLines(Path.Combine(j.Folder, "log.txt"), new[] { "=== TexGen ===", "made the textures", "=== TexGen done in 5.0 min ===" }.Select(l => t.ToString("HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture) + "  " + l));
		var never = LastRuns.Build(setup, mo2, Journal.All(Runner.RunsDir(f.Data)), f.Data);
		Equal<IReadOnlyList<(string, string)>?>(null, never.Single(s => s.Key == "texgen").ChangedSince, "Mod Organizer never looked at: not known");
		Mo2Changes.Record(mo2, f.Data, Mo2Changes.Outside);
		Equal<IReadOnlyList<(string, string)>?>(null, LastRuns.Build(setup, mo2, Journal.All(Runner.RunsDir(f.Data)), f.Data).Single(s => s.Key == "texgen").ChangedSince,
			"watched only since after it finished: not known (what changed before the first look is not on record)");
		// its next run finishes while Mod Organizer is watched
		var t2 = DateTime.Now;
		j.Started = t2;
		j.Steps = [Ran("texgen", StepState.Done, t2, 0)];
		j.Save();
		var looked = LastRuns.Build(setup, mo2, Journal.All(Runner.RunsDir(f.Data)), f.Data);
		var texgen = looked.Single(s => s.Key == "texgen");
		Check(texgen.Current, "nothing changed since the look: current");
		Equal<LastRuns.Ran?>(null, looked.Single(s => s.Key == "dyndolod").Latest, "a step that never ran");
		Equal("made the textures|=== TexGen done in 5.0 min ===", string.Join("|", LastRuns.LogOf(texgen)), "what it did, off its run's log");
		var list = Path.Combine(f.ProfileDir, "modlist.txt");
		var before = File.ReadAllText(list);
		File.WriteAllText(list, before.Replace("+Base Mod", "-Base Mod", StringComparison.Ordinal).Replace("+Output A", "-Output A", StringComparison.Ordinal));
		var pending = LastRuns.Build(setup, mo2, Journal.All(Runner.RunsDir(f.Data)), f.Data).Single(s => s.Key == "texgen");
		Equal("Base Mod unticked", string.Join(",", pending.ChangedSince!.Select(c => c.Mod + " " + c.What)), "a change not looked at yet counts; the setup's own output does not");
		Mo2Changes.Record(mo2, f.Data, Mo2Changes.Outside);
		var kept = LastRuns.Build(setup, mo2, Journal.All(Runner.RunsDir(f.Data)), f.Data).Single(s => s.Key == "texgen");
		Equal("Base Mod unticked", string.Join(",", kept.ChangedSince!.Select(c => c.Mod + " " + c.What)), "once kept, it still counts (once)");
		// DynDOLOD finished in that run too: current, until a later run makes TexGen's output again, or its own mod is taken away
		File.WriteAllText(list, before);
		Mo2Changes.Record(mo2, f.Data, Mo2Changes.Outside);
		var both = f.WriteSetup(("texgen", new JsonObject { ["output_mod"] = "Output A" }), ("dyndolod", new JsonObject { ["output_mod"] = "Output B" }));
		var t3 = DateTime.Now;
		j.Steps = [Ran("texgen", StepState.Done, t3, 0), Ran("dyndolod", StepState.Done, t3, 0)];
		j.Save();
		LastRuns.Section Lod() => LastRuns.Build(both, mo2, Journal.All(Runner.RunsDir(f.Data)), f.Data).Single(s => s.Key == "dyndolod");
		Check(Lod().Current, "both built in one run: current (" + LastRuns.Line(Lod()) + ")");
		var alone = new Journal { SetupFile = setup.File, Started = t3.AddSeconds(2), State = RunState.Stopped, Folder = Path.Combine(Runner.RunsDir(f.Data), "2026-11-02 21-30-00 Test"),
			Steps = [Ran("texgen", StepState.Done, t3.AddSeconds(2), 0), Ran("dyndolod", StepState.Stopped, t3.AddSeconds(3), 0)] };
		Directory.CreateDirectory(alone.Folder);
		alone.Save();
		Check(Lod() is { OutOfDate: true, Current: false } l1 && LastRuns.Line(l1).EndsWith(" - built again since: TexGen", StringComparison.Ordinal) &&
		      string.Join("\n", LastRuns.Detail(l1, "Test", [])).Contains("it reads what other tools make", StringComparison.Ordinal), "TexGen made again after it: " + LastRuns.Line(Lod()));
		Check(LastRuns.Build(both, mo2, Journal.All(Runner.RunsDir(f.Data)), f.Data).Single(s => s.Key == "texgen").BuiltAgainBefore.Count == 0, "TexGen itself reads nothing that was built again");
		Directory.Delete(alone.Folder, true);
		Directory.Move(Path.Combine(f.Mods, "Output B"), Path.Combine(f.Root, "away"));
		Check(Lod() is { OutputGone: true, OutOfDate: true, Current: false } l2 && LastRuns.Line(l2).EndsWith("its output Output B is not there any more", StringComparison.Ordinal), "its mod taken away: " + LastRuns.Line(Lod()));
		Directory.Move(Path.Combine(f.Root, "away"), Path.Combine(f.Mods, "Output B"));
		// a night asleep in the middle of it is not what it took
		j.Steps[1].Started = t3.AddHours(-9);
		j.Steps[1].AwakeSeconds = 600;
		j.Save();
		Check(LastRuns.Line(Lod()).Contains("finished in 10 min", StringComparison.Ordinal), "what it worked, not what the clock says: " + LastRuns.Line(Lod()));
		setup = f.WriteSetup(("texgen", new JsonObject { ["output_mod"] = "Output A" }), ("dyndolod", new JsonObject()));
		File.WriteAllText(list, before.Replace("+Base Mod", "-Base Mod", StringComparison.Ordinal).Replace("+Output A", "-Output A", StringComparison.Ordinal));
		Mo2Changes.Record(mo2, f.Data, Mo2Changes.Outside);
		j.Steps = [Ran("texgen", StepState.Done, t2, 0)];
		j.Steps[0].Output = "Old Output";
		j.Save();
		var elsewhere = LastRuns.Build(setup, mo2, Journal.All(Runner.RunsDir(f.Data)), f.Data).Single(s => s.Key == "texgen");
		Check(elsewhere.BuiltElsewhere == "Old Output" && elsewhere.OutputNow == "Output A" && elsewhere.OutOfDate, "the output its run recorded against the setup's now");
		j.Steps[0].Output = null;
		j.Save();
		// a mod installed over with a newer download (Mod Organizer's Replace: the same name, the same tick, the same place)
		void Install(string a_mod, string a_download, string a_version) => Files.WriteAtomic(Path.Combine(f.Mods, a_mod, "meta.ini"),
			$"[General]\r\nmodid=1\r\nversion={a_version}\r\ninstallationFile={a_download}\r\n");
		LastRuns.Section Tex() => LastRuns.Build(setup, mo2, Journal.All(Runner.RunsDir(f.Data)), f.Data).Single(s => s.Key == "texgen");
		Install("Master Mod", "Fine Textures-12-1-0.7z", "1.0");
		Mo2Changes.Record(mo2, f.Data, Mo2Changes.Outside);
		j.Steps = [Ran("texgen", StepState.Done, DateTime.Now, 0)];
		j.Save();
		Check(Tex().Current, "installed before it ran: current (" + LastRuns.Line(Tex()) + ")");
		Install("Master Mod", @"D:\\Downloads\\Fine Textures-12-1-0.7z", "1.0.0.0");
		Check(Tex().Current, "the same download, its version written anew by Mod Organizer: nothing changed (" + LastRuns.Line(Tex()) + ")");
		Install("Master Mod", "Fine Textures-12-2-0.7z", "2.0");
		Equal("Master Mod updated (now Fine Textures-12-2-0.7z)", string.Join(",", Tex().ChangedSince!.Select(c => c.Mod + " " + c.What)), "updated, not kept yet");
		var updated = Mo2Changes.Record(mo2, f.Data, Mo2Changes.Outside);
		Check(updated.Single() is { Mod: "Master Mod" } row && row.Profiles.SequenceEqual(["Test"]), "one row, for the profile that has it ticked");
		Check(Tex() is { OutOfDate: true, ChangedSince.Count: 1 } && LastRuns.Line(Tex()).EndsWith("changes in Mod Organizer since: 1", StringComparison.Ordinal), "kept, it still counts once: " + LastRuns.Line(Tex()));
		// looked at in the middle of a Replace: its meta.ini is not there yet, and the update is noticed all the same
		File.Delete(Path.Combine(f.Mods, "Master Mod", "meta.ini"));
		Equal(0, Mo2Changes.Record(mo2, f.Data, Mo2Changes.Outside).Count, "half way through a Replace: nothing to say yet");
		Install("Master Mod", "Fine Textures-12-3-0.7z", "3.0");
		Equal(1, Mo2Changes.Record(mo2, f.Data, Mo2Changes.Outside).Count, "and then the update");
		// one that is not ticked in the profile changes nothing for it
		f.Mod("Fresh one");
		Install("Fresh one", "Other-1.7z", "1");
		Mo2Changes.Record(mo2, f.Data, Mo2Changes.Outside);
		j.Steps = [Ran("texgen", StepState.Done, DateTime.Now, 0)];
		j.Save();
		Install("Fresh one", "Other-2.7z", "2");
		Mo2Changes.Record(mo2, f.Data, Mo2Changes.Outside);
		Check(Tex().Current, "a mod the profile does not have on (" + LastRuns.Line(Tex()) + ")");
		// a kept history that does not read, or one set aside and started over since the step finished: not known
		var changesDir = Mo2Changes.Dir(f.Data, mo2);
		var changes = Path.Combine(changesDir, "changes.json");
		var good = File.ReadAllText(changes);
		File.WriteAllText(changes, "{ not json");
		Equal<IReadOnlyList<(string, string)>?>(null, LastRuns.Build(setup, mo2, Journal.All(Runner.RunsDir(f.Data)), f.Data).Single(s => s.Key == "texgen").ChangedSince,
			"an unreadable history: not known");
		File.WriteAllText(changes, good);
		File.WriteAllText(Path.Combine(changesDir, "changes unreadable " + DateTime.Now.AddMinutes(1).ToString("yyyy-MM-dd HH-mm-ss", System.Globalization.CultureInfo.InvariantCulture) + ".json"), "x");
		Equal<IReadOnlyList<(string, string)>?>(null, LastRuns.Build(setup, mo2, Journal.All(Runner.RunsDir(f.Data)), f.Data).Single(s => s.Key == "texgen").ChangedSince,
			"a history started over after the step finished: not known");
		Equal(before.Replace("+Base Mod", "-Base Mod", StringComparison.Ordinal).Replace("+Output A", "-Output A", StringComparison.Ordinal), File.ReadAllText(list),
			"the profile is only read");
		var logs = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
		Equal(string.Join("|", LastRuns.LogOf(texgen)), string.Join("|", LastRuns.LogOf(texgen, logs)), "the same lines when each log is read once");
		Equal(1, logs.Count, "and the log is kept for the next step of that run");
		// a run going (or one that stopped before its last look) switches mods itself: what changed since the look is not known
		var going = new Journal { SetupFile = setup.File, Started = DateTime.Now, State = RunState.Running, Folder = Path.Combine(Runner.RunsDir(f.Data), "2026-11-02 22-00-00 Test") };
		Directory.CreateDirectory(going.Folder);
		going.Save();
		Equal<IReadOnlyList<(string, string)>?>(null, LastRuns.Build(setup, mo2, Journal.All(Runner.RunsDir(f.Data)), f.Data).Single(s => s.Key == "texgen").ChangedSince,
			"not known while a run is unfinished");
	}

	static void T_ToolErrorsSayWhatAKnownErrorMeans()
	{
		var mem = ToolErrors.Explain("dyndolod", "DynDOLOD: EOutOfMemory: OUT OF MEMORY while reading textures");
		Check(mem != null && mem.What.Contains("memory", StringComparison.Ordinal) && mem.Help == "https://dyndolod.info/FAQ", "a sheson tool's out of memory, any letter case, with its FAQ");
		Check(ToolErrors.Explain("synthesis", "Out of memory") == null, "a tool's own error is only matched for that tool");
		Check(ToolErrors.Explain("texgen", "the tool crashed") == null, "an error no page names keeps the tool's own words");
		var master = ToolErrors.Explain("landscapefixer", "Landscape.esp: Missing Master Skyrim2.esm");
		Check(master != null && master.Help == null, "a missing master is known for every step");
		var lines = ToolErrors.Simple("DynDOLOD", StepState.Failed, "Out of memory", mem);
		Equal(4, lines.Count, "what, what to do, help, the tool's words: " + string.Join(" | ", lines));
		Check(lines[0] == "DynDOLOD did not finish: " + mem!.What && lines[1].StartsWith("What to do: ", StringComparison.Ordinal) &&
			lines[2] == "Help: https://dyndolod.info/FAQ" && lines[3] == "The tool's words: Out of memory", "the lines in order");
		var plain = ToolErrors.Simple("TexGen", StepState.Failed, "the tool crashed", null);
		Check(plain.Count == 2 && plain[0] == "TexGen did not finish: the tool crashed" && plain[1].Contains("detailed log", StringComparison.Ordinal), "an unknown error points to the detailed log");
		Equal("TexGen was stopped.", ToolErrors.Simple("TexGen", StepState.Stopped, "cancelled", mem).Single(), "a stop is only a stop");
	}

	static void T_RunLogKeepsASimpleLogBesideTheDetailedOne()
	{
		var dir = Path.Combine(Path.GetTempPath(), "Tool Runner test simple log " + Guid.NewGuid().ToString("N"));
		try {
			using (var log = new RunLog(dir)) {
				log.Say("the detailed line");
				log.Detail("a detail");
				log.Simple("the simple line");
			}
			using (var marks = new RunLog(Path.Combine(dir, "marks"))) {
				marks.Simple("a warning", Level.Warn);
				marks.Simple("a failure", Level.Error);
			}
			var markLines = File.ReadAllLines(Path.Combine(dir, "marks", RunLog.SimpleName));
			Check(markLines.Length == 2 && markLines[0].EndsWith("  ! a warning", StringComparison.Ordinal) && markLines[1].EndsWith("  !!! a failure", StringComparison.Ordinal),
				"the simple log marks a warning and a failure as the detailed log does: " + string.Join(" | ", markLines));
			var simple = File.ReadAllLines(Path.Combine(dir, RunLog.SimpleName));
			var detailed = File.ReadAllText(Path.Combine(dir, "log.txt"));
			Check(simple.Length == 1 && System.Text.RegularExpressions.Regex.IsMatch(simple[0], @"^\d\d:\d\d  the simple line$"), "the simple log holds only its own line, with the time: " + string.Join(" | ", simple));
			Check(detailed.Contains("the detailed line", StringComparison.Ordinal) && !detailed.Contains("the simple line", StringComparison.Ordinal), "the detailed log keeps its own lines");
			Equal(Path.Combine(dir, RunLog.SimpleName), ToolRunner.App.MainViewModel.LogFile(dir, false), "the window shows the simple log by default");
			Equal(Path.Combine(dir, "log.txt"), ToolRunner.App.MainViewModel.LogFile(dir, true), "and the detailed one when ticked");
			File.Delete(Path.Combine(dir, RunLog.SimpleName));
			Equal(Path.Combine(dir, "log.txt"), ToolRunner.App.MainViewModel.LogFile(dir, false), "a run older than the simple log shows its detailed log");
		} finally {
			Directory.Delete(dir, true);
		}
	}

	// A long run's log as the window takes it: lines added a few at a time, the oldest cut away past 200,000 characters (as the
	// window does), every line one colored paragraph. What it keeps must be exactly the newest lines, and the time it takes is
	// the test's own time in the log (no limit here but a generous one: a busy PC is no failure)
	static void T_ALongLogIsAddedAndCutWhole()
	{
		Exception? failed = null;
		var t = new Thread(() => {
			try {
				var box = new ToolRunner.App.LogView();
				var added = 0;
				var sw = Stopwatch.StartNew();
				for (var batch = 0; batch < 3000; ++batch) {
					var lines = string.Join("\n", Enumerable.Range(0, 3).Select(i => $"21:{batch % 60:00}:{i:00}  {(i == 1 ? "! " : i == 2 && batch % 50 == 0 ? "!!! " : "")}line {batch * 3 + i} of a long run's log, about as long as most")) + "\n";
					box.AppendLines(lines);
					added += lines.Length;
					if (added > 200_000) {
						box.KeepLast(150_000);
						added = box.Length;
					}
				}
				var took = sw.Elapsed;
				var text = box.Text;
				Check(text.Length <= 200_000 && text.EndsWith("line 8999 of a long run's log, about as long as most\n", StringComparison.Ordinal), $"the newest lines are kept ({text.Length} characters)");
				Check(text.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length == box.Document.Blocks.Count, "one paragraph for each line kept");
				Check(text.StartsWith("21:", StringComparison.Ordinal), "the cut falls between whole lines");
				Check(took < TimeSpan.FromSeconds(60), $"9,000 lines added in {took.TotalSeconds:0.0} s");
				// a newest line longer than the whole budget: every line before it goes, and it stays whole
				box.AppendLines(new string('x', 160_000) + "\n");
				box.KeepLast(150_000);
				Check(box.Document.Blocks.Count == 1 && box.Text.TrimEnd('\n').Length == 160_000, $"a line over the budget is kept alone and whole ({box.Document.Blocks.Count} lines, {box.Length} characters)");
				// the widest line gone with the cut: the page is no wider than what is left needs
				box.Clear();
				box.AppendLines(new string('w', 5000) + "\n");
				Check(box.Document.PageWidth > 10_000, $"as wide as its widest line ({box.Document.PageWidth})");
				box.AppendLines(string.Concat(Enumerable.Repeat("a short line\n", 12_000)));
				box.KeepLast(150_000);
				Check(double.IsNaN(box.Document.PageWidth) || box.Document.PageWidth < 1000, $"and back once that line went ({box.Document.PageWidth})");
				Console.WriteLine($"      9,000 lines added and cut in {took.TotalMilliseconds:0} ms");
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

	// the log's colors: green as planned, yellow a warning, red a failure or what goes off plan - read off the marks both logs write
	static void T_TheLogIsColoredByWhatEachLineSays()
	{
		Equal("Good", ToolRunner.App.LogView.BrushKey("21:00:01  TexGen started"), "a line as planned (detailed)");
		Equal("Good", ToolRunner.App.LogView.BrushKey("21:00:01    a detail"), "a detail");
		Equal("Good", ToolRunner.App.LogView.BrushKey("21:00  1/3 TexGen started"), "a line as planned (simple)");
		Equal("Warn", ToolRunner.App.LogView.BrushKey("21:00:02  ! a box is open - the game's notice"), "a warning (detailed)");
		Equal("Warn", ToolRunner.App.LogView.BrushKey("21:00  ! Note: something worth a look"), "a warning (simple)");
		Equal("Bad", ToolRunner.App.LogView.BrushKey("21:00:03  !!! the step failed"), "a failure (detailed)");
		Equal("Bad", ToolRunner.App.LogView.BrushKey("21:00  !!! The game shows a message box this run cannot answer"), "what goes off plan (simple)");
		Equal("Good", ToolRunner.App.LogView.BrushKey("21:00  a line that says ! somewhere"), "a mark only counts right after the time");
		Equal("Text", ToolRunner.App.LogView.BrushKey(""), "an empty line has no color of its own");
		// the log's page: the view's width while every line fits it, else wide enough for the longest line
		Check(double.IsNaN(ToolRunner.App.LogView.PageWidthFor(false, 80, 8, 700)), "short lines: no sideways bar");
		Check(ToolRunner.App.LogView.PageWidthFor(false, 120, 8, 700) is >= 976 and < 1400, "a line past the edge widens the page past it");
		Check(double.IsNaN(ToolRunner.App.LogView.PageWidthFor(true, 5000, 8, 700)), "wrapped lines stay in the view");
		Equal(7, ToolRunner.App.LogView.Cells("ab \u4f60\u597d"), "wide letters count as two");
	}

	static void T_FailedRunsSimpleLogSaysWhatToDo()
	{
		using var f = new FakeMo2();
		StepRegistry.Replace(new FakeStep("landscapefixer", (ctx, s) => WriteOutput(ctx, "landscapefixer", "Output A", "OutA.esp")));
		StepRegistry.Replace(new FakeStep("pgpatcher", (ctx, s) => throw new StepFailedException("PGPatcher.esp requires master Gone.esm")));
		f.WriteSetup(("landscapefixer", new JsonObject { ["output_mod"] = "Output A" }), ("pgpatcher", []));
		var r = Runner.Run(new RunRequest(f.SetupFile, f.Data));
		Equal(RunState.Failed, r.State, "failed");
		var marked = File.ReadAllLines(Path.Combine(r.Folder!, RunLog.SimpleName)).Select(l => l[7..]).ToList();
		// (the lines of a failure carry the failure's mark, as in the detailed log - the window colors them red)
		var simple = marked.Select(l => l.StartsWith("!!! ", StringComparison.Ordinal) ? l[4..] : l.StartsWith("! ", StringComparison.Ordinal) ? l[2..] : l).ToList();
		var all = string.Join(" | ", marked);
		Check(marked.Any(l => l == "!!! PGPatcher did not finish: A plugin needs a master plugin that is not loaded.") && marked[^1].StartsWith("!!! Failed: ", StringComparison.Ordinal),
			"the failure and the verdict are marked as failures: " + all);
		Check(marked[0].Contains("started: 2 steps", StringComparison.Ordinal) && !marked[0].StartsWith('!'), "a line as planned has no mark: " + all);
		Check(simple[0].Contains("started: 2 steps", StringComparison.Ordinal), "the run's start: " + all);
		Check(simple.Any(l => l.StartsWith("1/2 ", StringComparison.Ordinal) && l.EndsWith(" started", StringComparison.Ordinal)) &&
			simple.Any(l => l == "2/2 PGPatcher started"), "each step's start, numbered: " + all);
		Check(simple.Any(l => l.Contains(" finished in ", StringComparison.Ordinal)), "the first step's end: " + all);
		Check(simple.Any(l => l == "PGPatcher did not finish: A plugin needs a master plugin that is not loaded."), "the failure in plain words: " + all);
		Check(simple.Any(l => l.StartsWith("What to do: Install and tick the missing master", StringComparison.Ordinal)), "what to do: " + all);
		Check(simple.Any(l => l == "The tool's words: PGPatcher.esp requires master Gone.esm"), "the tool's own words: " + all);
		Check(simple[^1].StartsWith("Failed: stopped at PGPatcher", StringComparison.Ordinal), "the verdict last: " + all);
		// a note that opens with the step's name is not said under it a second time
		StepRegistry.Replace(new FakeStep("pgpatcher", (ctx, s) => throw new StepFailedException("PGPatcher: its window said no")));
		var named = Runner.Run(new RunRequest(f.SetupFile, f.Data));
		Check(named.Verdict.StartsWith("stopped at PGPatcher: its window said no - ", StringComparison.Ordinal), "the step named once: " + named.Verdict);
		// the summary above the verdict: its title and why the run ended in red, what to do in yellow, its other rows as planned
		Check(marked.Any(l => l.StartsWith("!!! Stopped by a problem after ", StringComparison.Ordinal)) && marked.Any(l => l.StartsWith("!!!   Why: PGPatcher", StringComparison.Ordinal)),
			"the summary says how the run ended in red: " + all);
		Check(marked.Any(l => l.StartsWith("!   Next: ", StringComparison.Ordinal)) && marked.Any(l => l.StartsWith("  Steps: ", StringComparison.Ordinal)),
			"what comes next in yellow, the steps as planned: " + all);
		var detailed = File.ReadAllText(Path.Combine(r.Folder!, "log.txt"));
		Check(detailed.Contains("! what it means: A plugin needs a master", StringComparison.Ordinal), "the detailed log says what it means too");
	}

	// ------------------------------------------------------------------ Synthesis' and Landscape Fixer's own files
	// Synthesis is pointed at the game MO2 runs in every profile whose data folder is unset - null or left out - while a folder the
	// player set is kept, and its type marker stays first (Synthesis's reader needs it there)
	static void T_SynthesisDataFolderIsSetWhereverItIsUnset()
	{
		var text = """
			{ "Version": 2, "Profiles": [
			  { "$type": "SynthesisProfile", "Nickname": "A", "DataPathOverride": null },
			  { "$type": "SynthesisProfile", "Nickname": "B" },
			  { "$type": "SynthesisProfile", "Nickname": "C", "DataPathOverride": "E:\\Theirs\\Data" } ] }
			""";
		var set = JsonNode.Parse(SynthesisStep.WithDataFolder(text, "G:\\Game\\Data"))!;
		Equal("G:\\Game\\Data", set["Profiles"]?[0]?["DataPathOverride"]?.ToString(), "a null one is set");
		Equal("G:\\Game\\Data", set["Profiles"]?[1]?["DataPathOverride"]?.ToString(), "a left-out one is set");
		Equal("E:\\Theirs\\Data", set["Profiles"]?[2]?["DataPathOverride"]?.ToString(), "the player's own is kept");
		Equal("$type", (set["Profiles"]?[1] as JsonObject)?.First().Key, "the type marker stays first");
		var done = SynthesisStep.WithDataFolder(SynthesisStep.WithDataFolder(text, "G:\\Game\\Data"), "G:\\Game\\Data");
		Equal(SynthesisStep.WithDataFolder(text, "G:\\Game\\Data"), done, "a second pass changes nothing");
	}

	// The copy of Synthesis that builds outside Mod Organizer gets the game Mod Organizer runs and passes over plugins that are
	// missing there; the run gets the player's own switch again, whatever the building copy saved, and in whatever order
	static void T_SynthesisBuildsWhereNoGameIsKnown()
	{
		const string theirs = """
			{ "Version": 2, "Profiles": [
			  { "ID": "a", "DataPathOverride": null, "IgnoreMissingMods": false },
			  { "ID": "b", "DataPathOverride": "E:\\Theirs\\Data", "IgnoreMissingMods": true },
			  { "ID": "c" } ] }
			""";
		static string Seen(string a_text) => ((bool?)JsonNode.Parse(a_text)!["BlockBuildingWithinMo2"] == true ? "mode " : "") + string.Join(" ", JsonNode.Parse(a_text)!["Profiles"]!.AsArray().OrderBy(p => p!["ID"]!.ToString(), StringComparer.Ordinal)
			.Select(p => $"{p!["ID"]}:{p["DataPathOverride"]?.ToString()[..1] ?? "-"}{((bool?)p["IgnoreMissingMods"] == true ? "+" : "-")}"));
		var build = SynthesisStep.ForBuild(theirs, "G:\\Game\\Data");
		Equal("mode a:G+ b:E+ c:G+", Seen(build), "for the build");
		var saved = JsonNode.Parse(build)!;
		var first = saved["Profiles"]![0]!;
		saved["Profiles"]!.AsArray().RemoveAt(0);
		saved["Profiles"]!.AsArray().Add(first);
		Equal("a:G- b:E+ c:G-", Seen(SynthesisStep.AfterBuild(saved.ToJsonString(), theirs)), "and for the run after it");
		var withMode = theirs.Replace("\"Version\": 2,", "\"Version\": 2, \"BlockBuildingWithinMo2\": true,", StringComparison.Ordinal);
		Equal("mode a:G- b:E+ c:G-", Seen(SynthesisStep.AfterBuild(SynthesisStep.ForBuild(withMode, "G:\\Game\\Data"), withMode)), "a player who has its MO2 mode on keeps it");
		Equal(theirs, SynthesisStep.AfterBuild(theirs, theirs), "nothing to put back: the file as it is");
		Equal("{ broken", SynthesisStep.ForBuild("{ broken", "G:\\Game\\Data"), "settings that do not read are left alone");
	}

	// why Synthesis is blocked, off its log (these lines are 0.37.1's own)
	static void T_ABlockedSynthesisSaysWhy()
	{
		const string at = "2026-12-24 06:48:21.309 +00:00 ";
		const string noGroups = at + "[WRN] [T2] Encountered blocking overall error: There are no enabled groups to run.\r\n";
		const string noGame = at + "[WRN] [T2] Encountered blocking overall error: \"Synthesis\" has a blocking error: (Fail, DataFolder: Could not automatically locate Data folder.  Run game once to properly register things.), Halting: True\r\n";
		Equal<string?>(null, SynthesisStep.Blocked(at + "[INF] [T2] Loaded settings\r\n"), "not blocked");
		Equal("There are no enabled groups to run.", SynthesisStep.Blocked(noGroups), "no group on");
		Equal("its group \"Synthesis\" is blocked - DataFolder: Could not automatically locate Data folder.  Run game once to properly register things.", SynthesisStep.Blocked(noGroups + noGame), "the last reason, without its wrapping");
		Equal<string?>(null, SynthesisStep.Blocked(noGroups + at + "[INF] [T2] No global error\r\n"), "one it took back while it loaded");
	}

	// a translation file of another shape (a list, a plain value, "run" not an object) is passed over, never stopping the step
	static void T_LandscapeFixerSkipsOddTranslationFiles()
	{
		var dir = Path.Combine(Path.GetTempPath(), "Tool Runner test odd translations " + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(dir);
		try {
			File.WriteAllText(Path.Combine(dir, "list.json"), "[1, 2]");
			File.WriteAllText(Path.Combine(dir, "value.json"), "\"just text\"");
			File.WriteAllText(Path.Combine(dir, "run.json"), "{ \"run\": [\"Generate\"] }");
			File.WriteAllText(Path.Combine(dir, "de.json"), "{ \"run\": { \"generate\": \"Erzeugen\" } }");
			Equal("Erzeugen, Generate, Start", string.Join(", ", LauncherStep.StartButtonNames(dir, ["Generate", "Start"])), "the good file is read, the odd ones passed over");
		} finally {
			try {
				Directory.Delete(dir, true);
			} catch (IOException) {
			}
		}
	}

	// ------------------------------------------------------------------ boxes, the window's own work, the checks before a run
	// the boxes Mod Organizer shows while closing are answered: its quit question and notices by their words (whole words, so a
	// player's box about "disclosure" is not one), and its one-button notice in any language; another box of the player's is left
	static void T_Mo2CloseBoxesAreKnownByWordsOrOneButton()
	{
		Check(Mo2Control.CloseBox("Are you sure you want to quit?"), "the quit question");
		Check(Mo2Control.CloseBox("Mod Organizer is closing"), "a word's other forms count");
		Check(Mo2Control.CloseBox("Fehler beim Speichern", 1), "a one-button notice in another language");
		Check(!Mo2Control.CloseBox("Read the disclosure first", 2), "a word inside another word is not one");
		Check(!Mo2Control.CloseBox("Install this mod now?", 2), "the player's own question is left alone");
		Check(!Mo2Control.CloseBox("The game folder holds 3 copies that could not be cleared after a game was closed. Send them to the Recycle Bin?", 2),
			"a question about files is the player's, even when it speaks of closing");
	}

	// Landscape Fixer's start button is found by its own words in every language it ships (its translation files beside it), so a
	// player who runs it in German is understood too; a broken file or no folder falls back to the English names
	static void T_LandscapeFixerKnowsItsButtonInEveryLanguage()
	{
		var dir = Path.Combine(Path.GetTempPath(), "Tool Runner test translations " + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(dir);
		try {
			File.WriteAllText(Path.Combine(dir, "en.json"), "{ \"run\": { \"generate\": \"Generate\" } }");
			File.WriteAllText(Path.Combine(dir, "de.json"), "{ \"run\": { \"generate\": \"Generieren\" } }");
			File.WriteAllText(Path.Combine(dir, "xx.json"), "{ not json");
			File.WriteAllText(Path.Combine(dir, "yy.json"), "{ \"run\": { \"generate\": 5 } }");
			var names = ToolRunner.Steps.LauncherStep.StartButtonNames(dir, ["Generate", "Start"]);
			Check(names.Contains("Generieren") && names.Contains("Generate") && names.Contains("Start"), "every language's word: " + string.Join(", ", names));
			Equal(3, names.Count, "each name once, a broken or odd file left out");
			Equal("Generate|Start", string.Join("|", ToolRunner.Steps.LauncherStep.StartButtonNames(Path.Combine(dir, "gone"), ["Generate", "Start"])), "no folder: the English names");
		} finally {
			Directory.Delete(dir, true);
		}
	}

	// a tool Mod Organizer never started: the lines Mod Organizer logged after the request that name the tool, or are its
	// warnings / errors, go into the failure (never the older part of its log)
	static void T_Mo2LogLinesSinceTheRequestAreNamed()
	{
		var file = Path.Combine(Path.GetTempPath(), "Tool Runner test mo2 log " + Guid.NewGuid().ToString("N") + ".log");
		try {
			File.WriteAllText(file, "12:00:00.000 [W] an old warning\nLandscapeFixer old line\n");
			var from = new FileInfo(file).Length;
			File.AppendAllText(file, "12:01:00.000 [I] loading plugins\n12:01:02.000 [E] failed to spawn \"LandscapeFixer.exe\": access denied\n12:01:03.000 [I] ready\n");
			var lines = Mo2Control.LogLinesSince(file, from, "LandscapeFixer", "LandscapeFixer.exe");
			Equal(1, lines.Count, "only the new line that matters: " + string.Join(" | ", lines));
			Check(lines[0].Contains("access denied", StringComparison.Ordinal), "the reason itself");
			Equal(2, Mo2Control.LogLinesSince(file, new FileInfo(file).Length + 100, "LandscapeFixer", "LandscapeFixer.exe").Count(l => l.Contains("LandscapeFixer", StringComparison.Ordinal)),
				"a log started again since the request is read whole");
			Equal(0, Mo2Control.LogLinesSince(file + ".gone", 0, "x", "x.exe").Count, "no log, no lines");
		} finally {
			File.Delete(file);
		}
	}

	// a screen reader hears each step whole in words (its glyph and color say it to the eye), and list rows by
	// their words - never a type's name or a file path
	static void T_ScreenReadersHearEachStepInWords()
	{
		Equal("done in 4m", ToolRunner.App.A11y.StepStatus(true, false, StepState.Done, "4m", "5m", ""), "a finished step");
		Equal("running for 2m", ToolRunner.App.A11y.StepStatus(true, false, StepState.Running, "2m", "", ""), "the running step");
		Equal("failed, PGPatcher.esp requires master Gone.esm", ToolRunner.App.A11y.StepStatus(true, false, StepState.Failed, "1m", "", "PGPatcher.esp requires master Gone.esm"), "a failure with its reason");
		Equal("switched off, usually takes 24m", ToolRunner.App.A11y.StepStatus(false, false, null, "", "24m", ""), "a switched-off step");
		Equal("left out for a new game", ToolRunner.App.A11y.StepStatus(true, true, null, "", "", ""), "a save step on a new game");
		Equal("usually takes 7m, " + ToolRunner.App.MainViewModel.NoDevBench, ToolRunner.App.A11y.StepStatus(true, false, null, "", "7m", "", false, ToolRunner.App.MainViewModel.NoDevBench),
			"a step DevBench is missing for says so to a screen reader too");
		Equal("My Setup", new ToolRunner.App.SetupItem("My Setup", @"C:\Data\Setups\My Setup.json").ToString(), "a setup is read by its name, not its path");
		var row = new ToolRunner.App.HistoryRow("Tue Oct 27  21:02", "My Setup", "1h 41m", "finished: 12 steps", true, @"C:\Runs\1").ToString();
		Check(row.Contains("finished", StringComparison.Ordinal) && !row.Contains(@"C:\Runs", StringComparison.Ordinal), "a past run in words: " + row);
		var said = new List<(string, bool)>();
		ToolRunner.App.A11y.Heard = (t, i) => said.Add((t, i));
		try {
			ToolRunner.App.A11y.Say(null!, "To do in the game", true);
			ToolRunner.App.A11y.Say(null!, "   ");
			ToolRunner.App.A11y.Say(null!, new string('x', 900));
		} finally {
			ToolRunner.App.A11y.Heard = null;
		}
		Equal(2, said.Count, "blank text is never said");
		Check(said[0].Item2 && said[0].Item1 == "To do in the game", "an important line as important");
		Check(said[1].Item1.Length < 620, "a long text is cut for the reader");
	}

	// a clean removal sends only the program's own data and its own run backups to the Recycle Bin; setups stay
	// when asked; nothing goes while a run did not finish
	static void T_CleanRemovalTakesOnlyItsOwn()
	{
		using var f = new FakeMo2();
		var setup = f.WriteSetup(("pandora", new JsonObject()));
		var setupsDir = Path.GetDirectoryName(f.SetupFile)!;
		var own = Path.Combine(setup.BackupDir, "2026-11-01 20-00-00 " + setup.Name);
		var other = Path.Combine(setup.BackupDir, "2026-11-01 20-00-00 Someone Else");
		var stray = Path.Combine(setup.BackupDir, "my notes");
		foreach (var d in new[] { own, other, stray }) {
			Directory.CreateDirectory(d);
		}
		Check(Files.SamePath(setupsDir, Path.Combine(f.Data, "Setups")), "the fake setup lives in the data folder's Setups");
		// its ProgramData work folder (FasterNGIO's wrapper) - a stand-in, the real one is never touched by a test
		var keepRoots = DataRemoval.WorkRoots;
		var work = Path.Combine(f.Root, "ProgramData ToolRunner");
		Directory.CreateDirectory(work);
		DataRemoval.WorkRoots = [work, Path.Combine(f.Root, "not there")];
		try {
			CleanRemovalPlans(f, setup, setupsDir, own, other, stray, work);
		} finally {
			DataRemoval.WorkRoots = keepRoots;
		}
	}

	static void CleanRemovalPlans(FakeMo2 a_f, Setup a_setup, string a_setupsDir, string a_own, string a_other, string a_stray, string a_work)
	{
		Check(DataRemoval.Make(a_f.Data, true).Remove.Contains(a_work, StringComparer.OrdinalIgnoreCase), "its ProgramData work folder goes too");
		Check(!DataRemoval.Make(a_f.Data, true).Remove.Any(p => p.EndsWith("not there", StringComparison.Ordinal)), "a work folder that does not exist is not listed");
		var store = Path.Combine(a_setupsDir, Setup.StoreNames[0]);
		File.WriteAllText(store, "{ cut o");
		Equal(null, DataRemoval.Make(a_f.Data, true).Refused, "a damaged file of the program's beside the setups stops no removal");
		File.Delete(store);
		// a setup deleted since: its run record still names its backup, which goes too - a record pointing at a folder not named
		// like a run backup removes nothing
		var goneBackup = Path.Combine(a_setup.BackupDir, "2026-10-30 19-00-00 Gone Setup");
		Directory.CreateDirectory(Path.Combine(goneBackup, "profile Test"));
		// named like a run backup but holding no copy of a profile: not one, never taken
		var lookalike = Path.Combine(a_f.Root, "2026-10-30 20-00-00 Lookalike");
		Directory.CreateDirectory(lookalike);
		foreach (var (id, name, backup) in new[] { ("2026-10-30 19-00-00 Gone Setup", "Gone Setup", goneBackup), ("2026-10-30 19-30-00 Odd", "Odd", a_stray),
			         ("2026-10-30 20-00-00 Lookalike", "Lookalike", lookalike) }) {
			var done = new Journal { Id = id, Folder = Path.Combine(Runner.RunsDir(a_f.Data), id), SetupFile = Path.Combine(a_setupsDir, name + ".json"), SetupName = name,
				Profile = "Test", BackupDir = backup, Started = DateTime.Now, State = RunState.Finished, Pid = 0 };
			Directory.CreateDirectory(done.Folder);
			done.Save();
		}
		var all = DataRemoval.Make(a_f.Data, false);
		Equal<string?>(null, all.Refused, "nothing refused");
		Check(all.Remove.Contains(goneBackup, StringComparer.OrdinalIgnoreCase), "a deleted setup's run backup goes, found through its run record");
		Check(!all.Remove.Contains(lookalike, StringComparer.OrdinalIgnoreCase), "a folder a record names that holds no profile copy stays");
		Equal(all.Remove.Count, all.Remove.Distinct(StringComparer.OrdinalIgnoreCase).Count(), "each folder listed once");
		Check(all.Remove.Contains(a_own, StringComparer.OrdinalIgnoreCase), "this setup's run backup goes");
		Check(!all.Remove.Contains(a_other, StringComparer.OrdinalIgnoreCase) && !all.Remove.Contains(a_stray, StringComparer.OrdinalIgnoreCase), "another setup's backup and a stray folder stay");
		Check(all.Remove.Any(p => Files.SamePath(p, a_f.Data)), "the data folder goes whole");
		var keep = DataRemoval.Make(a_f.Data, true);
		Check(keep.Kept.Any(p => Files.SamePath(p, a_setupsDir)) && !keep.Remove.Any(p => Files.SamePath(p, a_setupsDir) || Files.SamePath(p, a_f.Data)), "the setups kept, so the data folder itself stays");
		// what would not fit the Recycle Bin is never handed to it (Windows would delete it for good): left in place and named
		var room = DataRemoval.BinRoom;
		try {
			DataRemoval.BinRoom = _ => 1;
			var sent = new List<string>();
			var left = DataRemoval.Carry(keep, p => { sent.Add(p); return null; });
			Check(left.Any(l => l.Contains("more than its drive's Recycle Bin takes", StringComparison.Ordinal)), "an entry bigger than the bin is left in place and named: " + string.Join(" | ", left));
			Check(sent.All(p => (Directory.Exists(p) ? Files.SizeOf(p) : new FileInfo(p).Length) <= 1), "and only what fits is sent");
			DataRemoval.BinRoom = _ => 0;
			Check(DataRemoval.Carry(keep, _ => null).Any(l => l.Contains("keeps no Recycle Bin", StringComparison.Ordinal)), "on a drive with no bin it is left in place too");
			var handed = new List<string>();
			DataRemoval.Carry(keep, p => { handed.Add(p); return null; });
			Equal(0, handed.Count, "nothing at all is handed to a bin that is not there, an empty file or folder included");
		} finally {
			DataRemoval.BinRoom = room;
		}
		var binned = new List<string>();
		Equal(0, DataRemoval.Carry(keep, p => { binned.Add(p); return null; }).Count, "all of it went");
		Check(binned.Count == keep.Remove.Count(p => File.Exists(p) || Directory.Exists(p)), "each entry sent once");
		var j = new Journal { Id = "x", Folder = Path.Combine(Runner.RunsDir(a_f.Data), "2026-11-02 21-00-00 " + a_setup.Name), SetupFile = a_f.SetupFile, SetupName = a_setup.Name,
			Started = DateTime.Now, State = RunState.Running, Pid = 0 };
		Directory.CreateDirectory(j.Folder);
		j.Save();
		var refused = DataRemoval.Make(a_f.Data, false);
		Check(refused.Refused != null, "a run that did not finish refuses the removal");
		var threw = false;
		try {
			DataRemoval.Carry(refused, _ => throw new InvalidOperationException("never reached"));
		} catch (InvalidOperationException e) when (e.Message == refused.Refused) {
			threw = true;
		}
		Check(threw, "carrying a refused plan says why and sends nothing");
	}

	// the bug-report zip holds the run's logs, its setup and the versions, with the player's names masked
	// everywhere (paths included) - and a name inside an ordinary word is left alone
	static void T_BugReportMasksThePlayersNames()
	{
		var names = new List<(string, string)> { ("Sam-PC", "<this PC>"), ("Sam", "<player>") };
		Equal(@"C:\Users\<player>\Documents on <this PC>; Samland stays", BugReport.Mask(@"C:\Users\sam\Documents on SAM-PC; Samland stays", names), "whole names, any case");
		Equal("Tool Runner 1.0 of <player>, Tool <player>s", BugReport.Mask("Tool Runner 1.0 of runner, Tool runners", [("Runner", "<player>"), ("runners", "<player>s")]), "the program's own name stays readable");
		var realFolder = BugReport.UserFolder;
		try {
			// a short user name is never in the names list, but its user folder is masked in every way a path is written
			BugReport.UserFolder = @"C:\Users\Li";
			Equal(@"<user folder>\x, <user folder>\\y, <user folder>/z, C:\Users\Lisa stays",
				BugReport.Mask(@"C:\Users\Li\x, C:\\Users\\Li\\y, C:/Users/Li/z, C:\Users\Lisa stays", []), "the user folder, however short its name");
		} finally {
			BugReport.UserFolder = realFolder;
		}
		Equal(@"""C:\\Users\\<player>\\x""", BugReport.Mask(@"""C:\\Users\\Jos\u00E9\\x""", [("José", "<player>")]), "a name as a JSON file escapes it");
		using var f = new FakeMo2();
		var setup = f.WriteSetup(("pandora", new JsonObject()));
		Check(BugReport.About("1.0", setup).Contains("  on  Pandora", StringComparison.Ordinal), "a step's switch: " + BugReport.About("1.0", setup));
		setup.Root["steps"]![0]![Setup.HiddenKey] = true;
		Check(BugReport.About("1.0", setup).Contains("  hid Pandora", StringComparison.Ordinal), "a hidden step never runs, and the report says it is hidden");
		setup = f.WriteSetup(("pandora", new JsonObject()));
		var me = Environment.UserName;
		var folder = Path.Combine(Runner.RunsDir(f.Data), "2026-11-02 21-00-00 " + setup.Name);
		Directory.CreateDirectory(folder);
		var j = new Journal { Id = "r", Folder = folder, SetupFile = f.SetupFile, SetupName = setup.Name, Started = DateTime.Now, State = RunState.Failed };
		j.Save();
		File.WriteAllText(Path.Combine(folder, "log.txt"), $"21:00:00  started from C:\\Users\\{me}\\Desktop on {Environment.MachineName}\n");
		File.WriteAllText(Path.Combine(folder, RunLog.SimpleName), "21:00  1/1 Pandora started\n");
		File.WriteAllText(Path.Combine(folder, "TreeLODGen" + BugReport.ToolOutput), "no tree found\n");
		File.WriteAllText(Path.Combine(folder, "AnvilLOD report.json"), "{}");
		var zip = BugReport.Make(f.Data, Journal.Load(folder), Path.Combine(f.Root, "reports"), "1.0");
		Check(File.Exists(zip) && !File.Exists(zip + ".tmp"), "the zip is there, no half file beside it");
		using var z = System.IO.Compression.ZipFile.OpenRead(zip);
		var got = z.Entries.Select(e => e.FullName).ToList();
		foreach (var want in new[] { "about.txt", "run/log.txt", "run/" + RunLog.SimpleName, "run/journal.json", "run/TreeLODGen output.txt", "setup.json" }) {
			Check(got.Contains(want), $"{want} in the zip: {string.Join(", ", got)}");
		}
		Equal(6, got.Count, "and nothing else: " + string.Join(", ", got));
		foreach (var e in z.Entries) {
			using var r = new StreamReader(e.Open());
			var text = r.ReadToEnd();
			if (me.Length >= 3) {
				// (a user called "runner", as GitHub's Linux has: the program's own name is no name of theirs)
				Check(!System.Text.RegularExpressions.Regex.IsMatch(text.Replace(Brand.Name, "", StringComparison.OrdinalIgnoreCase), @"(?<![\p{L}\p{N}])" + System.Text.RegularExpressions.Regex.Escape(me) + @"(?![\p{L}\p{N}])",
					System.Text.RegularExpressions.RegexOptions.IgnoreCase), $"{e.FullName} never names the Windows user");
			}
			if (e.FullName == "run/log.txt") {
				// the user folder itself is masked first (a short user name too), so the path reads as the folder's mask
				var userFolderMasked = text.Contains(@"<user folder>\Desktop", StringComparison.Ordinal) || text.Contains(@"C:\Users\<player>\Desktop", StringComparison.Ordinal);
				// (a PC's name of one or two letters is left alone, as a user's is: masked, it would take parts of ordinary words)
				Check(userFolderMasked && (Environment.MachineName.Length < 3 || text.Contains("<this PC>", StringComparison.Ordinal)), "the log's path and PC name masked: " + text);
			}
			if (e.FullName == "about.txt") {
				Check(text.Contains(Brand.Name + " 1.0", StringComparison.Ordinal) && text.Contains("Windows:", StringComparison.Ordinal), "the versions: " + text);
			}
		}
	}

	// a setup renamed since its last runs: the backups those runs made carry its older name, and its run records still name them.
	// They are counted and cleaned up with the rest; a folder no record of the setup names, or one that stands elsewhere, never is
	static void T_BackupsMadeUnderAnOlderNameAreStillTheSetups()
	{
		using var f = new FakeMo2();
		var setup = f.WriteSetup(("pandora", new JsonObject()));
		var runs = Runner.RunsDir(f.Data);
		string Named(string a_when, string a_name) => Path.Combine(setup.BackupDir, a_when + " " + a_name);
		void Backup(string a_dir, string a_id, string a_name, bool a_record = true)
		{
			Directory.CreateDirectory(Path.Combine(a_dir, "profile " + setup.Profile));
			File.WriteAllBytes(Path.Combine(a_dir, "x.bin"), new byte[1000]);
			if (a_record) {
				var j = new Journal { Id = a_id, Folder = Path.Combine(runs, a_id), SetupFile = f.SetupFile, SetupName = a_name, Profile = setup.Profile, Started = DateTime.Now,
					State = RunState.Finished, BackupDir = a_dir };
				Directory.CreateDirectory(j.Folder);
				j.Save();
			}
		}
		Backup(Named("2026-11-01 20-00-00", "Old Name"), "r1", "Old Name");
		Backup(Named("2026-11-02 20-00-00", "Old Name"), "r2", "Old Name");
		Backup(Named("2026-11-03 20-00-00", setup.Name), "r3", setup.Name);
		Backup(Named("2026-11-04 20-00-00", setup.Name), "r4", setup.Name);
		var stranger = Named("2026-10-01 20-00-00", "Old Name");
		Backup(stranger, "none", "Old Name", false);
		var elsewhere = Path.Combine(f.Root, "Elsewhere", "2026-10-02 20-00-00 Old Name");
		Backup(elsewhere, "r0", "Old Name");
		Equal(2, Runner.BackupsOf(setup).Count, "by their names alone: the ones under its name of today");
		var listed = Runner.BackupsOf(setup, runs);
		Equal(4, listed.Count, "with its run records: the ones made under its older name too - " + string.Join(", ", listed.Select(b => b.Dir.Name)));
		Check(listed[0].Dir.Name.StartsWith("2026-11-04", StringComparison.Ordinal) && listed[3].Dir.Name.StartsWith("2026-11-01", StringComparison.Ordinal), "newest first, whatever the name");
		var removed = Runner.PruneBackupsOf(setup, runs, null, 3, RunLog.Null);
		Equal(1, removed.Count, "the oldest of the four goes: " + string.Join(", ", removed));
		Check(!Directory.Exists(Named("2026-11-01 20-00-00", "Old Name")) && Directory.Exists(Named("2026-11-02 20-00-00", "Old Name")), "the oldest under the old name went, the newer one stays");
		Check(Directory.Exists(stranger) && Directory.Exists(elsewhere), "a folder no record of the setup names, and one that stands elsewhere, are never touched");
	}

	// the program's own versions are compared number by number - never by the tools' rule, which reads a short version as the
	// end of a long one
	static void T_TheProgramsOwnVersionsCompareNumberByNumber()
	{
		Check(ProgramVersion.IsNewer("1.1.2", "1.2"), "1.2 comes after 1.1.2");
		Check(ProgramVersion.IsNewer("1.2.1", "v2.1"), "2.1 comes after 1.2.1");
		Check(ProgramVersion.IsNewer("1.0.0.0", "v1.0.1"), "a third number");
		Check(ProgramVersion.IsNewer("1.9", "1.10"), "ten comes after nine");
		Check(!ProgramVersion.IsNewer("1.1.0.0", "v1.1"), "the same version written two ways");
		Check(!ProgramVersion.IsNewer("1.2", "1.1.9"), "an older one");
		Check(!ProgramVersion.IsNewer("1.2", "unknown") && !ProgramVersion.IsNewer("", "1.2"), "a value with no number says nothing");
	}

	// a tool's version is remembered for the very program a step runs: a setup whose step runs another copy of the tool never
	// reads the first one's version as its own tool having changed, and a store that does not read holds nothing
	static void T_AToolsVersionIsKeptForTheProgramItIs()
	{
		using var f = new FakeMo2();
		var mo2 = Mo2Instance.Load(f.Exe, f.Instance);
		var one = Path.Combine(f.Root, "Tool one", "tool.exe");
		var two = Path.Combine(f.Root, "Tool two", "tool.exe");
		foreach (var (exe, at) in new[] { (one, new DateTime(2026, 1, 1, 10, 0, 0, DateTimeKind.Utc)), (two, new DateTime(2026, 2, 2, 10, 0, 0, DateTimeKind.Utc)) }) {
			Directory.CreateDirectory(Path.GetDirectoryName(exe)!);
			File.WriteAllText(exe, "x");
			File.SetLastWriteTimeUtc(exe, at);
		}
		var setup = f.WriteSetup(("pandora", new JsonObject { ["exe"] = one }));
		var first = new StepSettings(new JsonObject { ["exe"] = one });
		var second = new StepSettings(new JsonObject { ["exe"] = two });
		Equal(0, ToolVersions.Check(setup, mo2, "pandora", first).Count(), "nothing is known yet");
		var versions = Path.Combine(Path.GetDirectoryName(f.SetupFile)!, "tool versions.json");
		File.WriteAllText(versions, """{ "pandora": "1.0", "texgen": "3.0" }""");
		ToolVersions.Remember(setup, mo2, ["pandora"]);
		var kept = ToolVersions.Load(setup).Keys.ToList();
		Check(kept.Count == 2 && kept.Contains("texgen") && !kept.Contains("pandora"), "a version kept under the step alone, as an earlier build did, makes way: " + string.Join(", ", kept));
		Equal(0, ToolVersions.Check(setup, mo2, "pandora", first).Count(), "the same program at the same version");
		Equal(0, ToolVersions.Check(setup, mo2, "pandora", second).Count(), "another copy of the tool is another program: nothing is known of it");
		File.SetLastWriteTimeUtc(one, new DateTime(2026, 3, 3, 10, 0, 0, DateTimeKind.Utc));
		Equal(1, ToolVersions.Check(setup, mo2, "pandora", first).Count(), "the program itself changed: said");
		// another program holds the two small stores for a moment as the run ends: what they keep of the other setups stays
		OutputSizes.Remember(setup, Path.Combine(f.Mods, "Output A"), 5);
		foreach (var (store, remember) in new (string, Action)[] { (versions, () => ToolVersions.Remember(setup, mo2, ["pandora"])),
			         (Path.Combine(Path.GetDirectoryName(f.SetupFile)!, "output sizes.json"), () => OutputSizes.Remember(setup, Path.Combine(f.Mods, "Output B"), 6)) }) {
			var held = new FileStream(store, FileMode.Open, FileAccess.Read, FileShare.None);
			var letGo = Task.Run(() => {
				Thread.Sleep(250);
				held.Dispose();
			});
			remember();
			letGo.Wait();
		}
		Equal(0, ToolVersions.Check(setup, mo2, "pandora", first).Count(), "the new version is kept once the store is free");
		var sizes = OutputSizes.Load(setup);
		Check(sizes.Count == 2 && sizes[Path.GetFullPath(Path.Combine(f.Mods, "Output A"))] == 5, "and the size that stood there stays");
		File.WriteAllText(versions, "{ broken");
		Equal(0, ToolVersions.Check(setup, mo2, "pandora", first).Count(), "a store that does not read holds nothing");
	}

	// a setup's run backups are listed newest first with their size, and the clean-up keeps the newest few -
	// never another setup's folder or one an unfinished run still needs
	static void T_BackupCleanUpKeepsTheNewest()
	{
		using var f = new FakeMo2();
		var setup = f.WriteSetup(("pandora", new JsonObject()));
		string Run(string a_when) => Path.Combine(setup.BackupDir, a_when + " " + setup.Name);
		foreach (var w in new[] { "2026-11-01 20-00-00", "2026-11-02 20-00-00", "2026-11-03 20-00-00", "2026-11-04 20-00-00" }) {
			Directory.CreateDirectory(Run(w));
			File.WriteAllBytes(Path.Combine(Run(w), "x.bin"), new byte[1000]);
		}
		var stranger = Path.Combine(setup.BackupDir, "2026-11-01 20-00-00 Other Setup");
		Directory.CreateDirectory(stranger);
		var listed = Runner.BackupsOf(setup);
		Equal(4, listed.Count, "only this setup's own run folders");
		Check(listed[0].Dir.Name.StartsWith("2026-11-04", StringComparison.Ordinal) && listed.All(b => b.Bytes == 1000), "newest first, each with its size");
		// the oldest is still needed by a run that did not finish
		var j = new Journal { Id = "u", Folder = Path.Combine(Runner.RunsDir(f.Data), "u"), SetupFile = f.SetupFile, SetupName = setup.Name, Started = DateTime.Now,
			State = RunState.Running, BackupDir = Run("2026-11-01 20-00-00") };
		Directory.CreateDirectory(j.Folder);
		j.Save();
		var removed = Runner.PruneBackupsOf(setup, Runner.RunsDir(f.Data), null, 2, RunLog.Null);
		Equal(1, removed.Count, "one removed: " + string.Join(", ", removed));
		Check(!Directory.Exists(Run("2026-11-02 20-00-00")), "the old one nobody needs went");
		Check(Directory.Exists(Run("2026-11-01 20-00-00")) && Directory.Exists(Run("2026-11-03 20-00-00")) && Directory.Exists(Run("2026-11-04 20-00-00")),
			"the newest two and the one an unfinished run needs stay");
		Check(Directory.Exists(stranger), "another setup's folder is never touched");
		Equal(0, Runner.PruneBackupsOf(setup, Runner.RunsDir(f.Data), null, 0, RunLog.Null).Count, "0 = keep them all");
	}

	// a log's last lines are cut off its end exactly as splitting the whole text and taking its last lines gives them
	static void T_ALogsLastLinesAreTheWholeSplitsLast()
	{
		foreach (var text in new[] { "", "\n", "a", "a\n", "\na", "a\nb\nc", "a\nb\nc\n", "\n\n\n", "x\r\ny\r\n", "one\ntwo\nthree\nfour\nfive\n" }) {
			foreach (var n in new[] { 1, 2, 3, 5, 300 }) {
				// (the lines themselves, count included: joined, one empty line and none read the same)
				Check(text.Split('\n').TakeLast(n).SequenceEqual(InGame.LastLines(text, n)), $"the last {n} line(s) of \"{text.Replace("\n", "\\n", StringComparison.Ordinal)}\"");
			}
		}
	}

	// The ticked mods in the list's order, from one read of the mod list, are exactly the mod order filtered by the states: a mod
	// switched off, a separator, and a name listed twice (its last line counts) included
	static void T_TheTickedModsAreTheOrderFilteredByTheStates()
	{
		using var f = new FakeMo2();
		f.Mod("Off Mod");
		f.Mod("Twice");
		var modlist = Path.Combine(f.ProfileDir, "modlist.txt");
		File.WriteAllText(modlist, File.ReadAllText(modlist).Replace("+Base Mod", "-Off Mod\r\n+Twice\r\n*Unmanaged\r\n+Base Mod\r\n-Twice\r\n+Twice", StringComparison.Ordinal));
		var profile = new Profile(Mo2Instance.Load(f.Exe, f.Instance), "Test", () => false);
		var states = profile.States();
		var expected = profile.ModOrder().Where(m => states.TryGetValue(m, out var c) && c == '+').ToList();
		Equal(string.Join("|", expected), string.Join("|", profile.TickedInOrder()), "the same mods in the same order");
		Check(!profile.TickedInOrder().Contains("Off Mod") && !profile.TickedInOrder().Contains("Unmanaged"), "a mod switched off and an unmanaged entry are not ticked");
	}

	// A plugin's masters read once and kept by the file's time and size: a file changed since is read again, and one written in the
	// last moments is always read again (a second write within the clock's tick of the first can leave both as they were)
	static void T_APluginsMastersAreKeptUntilItChanges()
	{
		var dir = Path.Combine(Path.GetTempPath(), "Tool Runner tests", "masters " + Guid.NewGuid().ToString("N")[..8]);
		Directory.CreateDirectory(dir);
		try {
			static byte[] Plugin(params string[] a_masters)
			{
				var fields = new List<byte>();
				foreach (var m in a_masters) {
					var name = System.Text.Encoding.ASCII.GetBytes(m + "\0");
					fields.AddRange("MAST"u8.ToArray());
					fields.AddRange(BitConverter.GetBytes((ushort)name.Length));
					fields.AddRange(name);
				}
				var head = new List<byte>("TES4"u8.ToArray());
				head.AddRange(BitConverter.GetBytes((uint)fields.Count));
				head.AddRange(new byte[16]);
				head.AddRange(fields);
				return [.. head];
			}
			var p = Path.Combine(dir, "Patch.esp");
			File.WriteAllBytes(p, Plugin("Skyrim.esm", "A.esm"));
			var old = DateTime.UtcNow.AddMinutes(-5);
			File.SetLastWriteTimeUtc(p, old);
			Equal("Skyrim.esm|A.esm", string.Join("|", Plugins.Masters(p)), "read");
			var handed = Plugins.Masters(p);
			handed.Clear();
			Equal("Skyrim.esm|A.esm", string.Join("|", Plugins.Masters(p)), "what was kept is not the caller's list to change");
			// A file written in the last two seconds is read again every time, even at the very time and size it had: a second
			// write within the clock's tick of the first leaves both as they were. The clock is held still a moment after its time
			var recent = DateTime.UtcNow.AddMinutes(-1);
			Plugins.UtcNow = () => recent.AddSeconds(1);
			try {
				File.WriteAllBytes(p, Plugin("Skyrim.esm", "A.esm"));
				File.SetLastWriteTimeUtc(p, recent);
				Equal("Skyrim.esm|A.esm", string.Join("|", Plugins.Masters(p)), "a recent file read");
				File.WriteAllBytes(p, Plugin("Skyrim.esm", "B.esm"));
				File.SetLastWriteTimeUtc(p, recent);
				Equal("Skyrim.esm|B.esm", string.Join("|", Plugins.Masters(p)), "the same time and size, written a moment ago: read again, never the masters kept");
				// its flags the same way: a tool that sets the light or the master flag changes neither the size nor, at once, the time
				foreach (var flags in new uint[] { 0, 0x200, 1, 0x201, 0 }) {
					var bytes = Plugin("Skyrim.esm");
					BitConverter.GetBytes(flags).CopyTo(bytes, 8);
					File.WriteAllBytes(p, bytes);
					File.SetLastWriteTimeUtc(p, recent);
					Equal($"{(flags & 1) != 0} {(flags & 0x200) != 0}", $"{Plugins.IsMaster(p)} {Plugins.LightOrNot(p)}", $"flags 0x{flags:X}, written a moment ago: read again");
				}
				File.WriteAllBytes(p, Plugin("Skyrim.esm", "B.esm"));
				File.SetLastWriteTimeUtc(p, recent);
			} finally {
				Plugins.UtcNow = () => DateTime.UtcNow;
			}
			File.SetLastWriteTimeUtc(p, old.AddSeconds(1));
			Equal("Skyrim.esm|B.esm", string.Join("|", Plugins.Masters(p)), "and with another time once settled");
			File.WriteAllBytes(p, Plugin("Skyrim.esm", "C.esm", "D.esm"));
			File.SetLastWriteTimeUtc(p, old.AddSeconds(1));
			Equal("Skyrim.esm|C.esm|D.esm", string.Join("|", Plugins.Masters(p)), "another size is another file, whatever its time");
			File.Delete(p);
			Throws<FileNotFoundException>(() => Plugins.Masters(p), "a file that is gone is never answered from what was kept");
		} finally {
			try {
				Directory.Delete(dir, true);
			} catch (IOException) {
			}
		}
	}

	// what is new, said once at the first start of another version: this version's own lines of the changelog, and the setup keys
	// read differently since the version before; read off the changelog beside the program
	static void T_WhatIsNewIsReadOffTheChangelog()
	{
		var top = Path.Combine(Path.GetTempPath(), "Tool Runner test whats new " + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(top);
		try {
			var log = "Tool Runner - changelog\n\n1.1\n- A new thing.\n  It goes on here.\n\n1.0 (not released yet)\n- First version.\n";
			Equal("- A new thing.|  It goes on here.", string.Join("|", ProgramVersion.WhatsNew(log, "1.0", "1.1")), "this version's lines of the changelog, and nothing a player on 1.0 already had");
			var fromBefore = ProgramVersion.WhatsNew(log, "0.9", "1.1");
			Check(fromBefore.Any(l => l.Contains("directoryCache", StringComparison.Ordinal)) && fromBefore[0] == "- A new thing.", "coming from before 1.0, the setup key 1.0 reads differently is named too");
			// the changelog's own layout: a rule of dashes under the heading, then NEW / CHANGED / FIXED groups
			var grouped = "Tool Runner - changelog\n\n\n1.1\n-------------------------------\n\nNEW\n  - A new thing.\n\nFIXED\n  - A fixed thing.\n\n\n1.0\n-------------------------------\n\nNEW\n  - First version.\n";
			Equal("NEW|  - A new thing.||FIXED|  - A fixed thing.", string.Join("|", ProgramVersion.WhatsNew(grouped, "1.0", "1.1")), "no rule of dashes, each group under its heading with a blank line between");
			var emptyGroup = "1.1\n-------------------------------\n\nNEW\n  - A new thing.\n\nCHANGED\n\nFIXED\n  - A fixed thing.\n\n1.0\n\nNEW\n  - First version.\n";
			Equal("NEW|  - A new thing.||FIXED|  - A fixed thing.", string.Join("|", ProgramVersion.WhatsNew(emptyGroup, "1.0", "1.1")), "a group with no line under it is not shown");
			Equal(0, ProgramVersion.WhatsNew("1.1\n---\n\nNEW\n\nFIXED\n\n1.0\n\nNEW\n  - First version.\n", "1.0", "1.1").Count, "a version with only empty groups shows no box");
			Check(ProgramVersion.SameVersion("v1.1", "1.1.0.0") && !ProgramVersion.SameVersion("1.1", "1.2") && !ProgramVersion.SameVersion("", "1.1"), "a version is the same however it is written");
			Check(!ProgramVersion.SameVersion("unknown", "v1.1") && !ProgramVersion.SameVersion("v1.1", "unknown"), "and a value with no version in it is never the same as one");
			Check(!ProgramVersion.SameVersion("0.1.1.0", "1.1") && !ProgramVersion.SameVersion("1.1", "0.1.1.0") && !ProgramVersion.SameVersion("1.1.1", "1.1"), "a short version is never taken as the end of a long one");
			// the changelog read off its file: one that does not read gives nothing (the version is then not marked as seen)
			var changelog = Path.Combine(top, "CHANGELOG.txt");
			Check(ProgramVersion.ReadWhatsNew(changelog, "1.0", "1.1") == null, "a changelog that is not there");
			File.WriteAllText(changelog, log);
			Equal("- A new thing.|  It goes on here.", string.Join("|", ProgramVersion.ReadWhatsNew(changelog, "1.0", "1.1") ?? []), "a changelog read off its file");
		} finally {
			try {
				Directory.Delete(top, true);
			} catch (IOException) {
			}
		}
	}

	// Earlier versions looked for a newer version on the web and could install it: what they left in the data folder (their notes,
	// the Updates folder, and the files an install set aside beside the program) is removed once at a start - only what the
	// install's record names as set aside, beside this program or in its Fonts folder; never with a run going; a file that will
	// not go yet keeps its record for the next start. Nothing of this goes on the network.
	static void T_AnEarlierVersionsUpdateFilesAreRemovedOnce()
	{
		var top = Path.Combine(Path.GetTempPath(), "Tool Runner test old updates " + Guid.NewGuid().ToString("N"));
		var program = Path.Combine(top, "program");
		var data = Path.Combine(program, "Tool Runner Data");
		var updates = Path.Combine(data, "Updates");
		var notes = Path.Combine(data, "new version.json");
		var elsewhere = Path.Combine(top, "elsewhere");
		Directory.CreateDirectory(Path.Combine(program, "Fonts"));
		Directory.CreateDirectory(updates);
		Directory.CreateDirectory(elsewhere);
		try {
			File.WriteAllText(Path.Combine(program, Brand.Name + ".exe"), "the program");
			var oldExe = Path.Combine(program, Brand.Name + " (old).exe");
			var oldFont = Path.Combine(program, "Fonts", "Plain (old).ttf");
			var notOld = Path.Combine(program, "README.txt");
			var notMine = Path.Combine(elsewhere, "Notes (old).txt");
			foreach (var f in new[] { oldExe, oldFont, notOld, notMine }) {
				File.WriteAllText(f, "x");
			}
			File.WriteAllText(notes, """{"At":"2026-12-12T16:32:00Z","Newest":"","Off":true}""");
			File.WriteAllText(Path.Combine(updates, "Tool.Runner.1.1.zip"), "a download");
			File.WriteAllText(Path.Combine(updates, "installed.json"), new JsonObject {
				["Old"] = new JsonArray(oldExe, oldFont, notOld, notMine), ["Zip"] = Path.Combine(updates, "Tool.Runner.1.1.zip"),
			}.ToJsonString());
			// with a run going (the lock held by another thread: a thread may take its own lock again) nothing is touched
			using (var taken = new ManualResetEventSlim())
			using (var done = new ManualResetEventSlim()) {
				var holder = new Thread(() => {
					using var hold = Runner.HoldIfFree();
					taken.Set();
					done.Wait();
				});
				holder.Start();
				taken.Wait();
				try {
					ProgramVersion.ForgetOldUpdates(data, "Fonts");
					Check(File.Exists(notes) && Directory.Exists(updates) && File.Exists(oldExe), "nothing removed while the lock is held elsewhere");
				} finally {
					done.Set();
					holder.Join();
				}
			}
			// a set-aside file still held (the old program still ending) keeps the record for the next start
			using (new FileStream(oldExe, FileMode.Open, FileAccess.Read, FileShare.None)) {
				ProgramVersion.ForgetOldUpdates(data, "Fonts");
				Check(File.Exists(oldExe) && File.Exists(Path.Combine(updates, "installed.json")), "a held file stays, and so does its record");
				Check(!File.Exists(oldFont), "the set-aside font that could go went");
				Check(!File.Exists(notes), "the notes of the old look went");
			}
			ProgramVersion.ForgetOldUpdates(data, "Fonts");
			Check(!File.Exists(oldExe) && !Directory.Exists(updates) && !File.Exists(notes), "the next start removes the rest: the set-aside program, the Updates folder, the notes");
			Check(File.Exists(notOld), "a file the record names without the set-aside mark stays");
			Check(File.Exists(notMine), "a file outside the program's own folder is never removed");
			Check(File.Exists(Path.Combine(program, Brand.Name + ".exe")), "the program itself stays");
			// a record that does not read names nothing: its folder still goes, and a data folder with nothing of it is left alone
			Directory.CreateDirectory(updates);
			File.WriteAllText(Path.Combine(updates, "installed.json"), "not json");
			ProgramVersion.ForgetOldUpdates(data, "Fonts");
			Check(!Directory.Exists(updates), "an unreadable record's folder goes");
			ProgramVersion.ForgetOldUpdates(data, "Fonts");
			Check(Directory.Exists(data) && Directory.Exists(Path.Combine(program, "Fonts")), "nothing else of the data folder or the program is touched");
		} finally {
			try {
				Directory.Delete(top, true);
			} catch (IOException) {
			}
		}
	}

	// a shared setup keeps its steps and options and loses everything of this PC - its Mod Organizer, backup
	// folder, every value holding a path, and the commands it runs before and after a run; it names what the other player sets
	static void T_ASharedSetupCarriesNothingOfThisPc()
	{
		var setup = Setup.FromJson(JsonNode.Parse("""
			{ "name": "My Setup", "mo2": { "exe": "C:\\Games\\MO2\\ModOrganizer.exe", "instance": "D:\\MO2\\Instances\\Main", "profile": "My Profile" },
			  "backups": "D:\\Backups", "beforeRun": ["del /q C:\\Temp\\x"], "afterRun": [], "idleMinutes": 3,
			  "steps": [ { "key": "pgpatcher", "on": true, "output": "PGPatcher Output", "tool_writes": "C:\\Users\\Someone\\pg" },
			             { "key": "dyndolod", "on": false, "output": "DynDOLOD Output", "args": "-o:\"\\\\nas\\lod\"", "lodWorlds": ["Tamriel", "E:\\x"] } ] }
			""")!.AsObject());
		var r = SetupShare.Share(setup, "1.0");
		var text = r.Setup.ToJsonString();
		Check(!SetupShare.HoldsPath(text.Replace("\\\\", "\\")), "no path of this PC is left: " + text);
		Equal("", r.Setup["mo2"]?["exe"]?.ToString(), "Mod Organizer is the other player's to set");
		Equal("My Profile", r.Setup["mo2"]?["profile"]?.ToString(), "the profile name is kept as a hint");
		Check(r.Setup["beforeRun"] == null && r.Setup["backups"] == null, "no commands, no backup folder");
		Equal(3, r.Setup["idleMinutes"]?.GetValue<int>(), "its options are kept");
		Equal(2, (r.Setup["steps"] as JsonArray)?.Count, "every step is kept");
		Equal("PGPatcher Output", r.Setup["steps"]?[0]?["output"]?.ToString(), "a step's own options are kept");
		Equal(1, (r.Setup["steps"]?[1]?["lodWorlds"] as JsonArray)?.Count, "a list keeps its other items");
		Check(r.Removed.Any(x => x.Contains("before", StringComparison.Ordinal)) && r.Removed.Any(x => x.Contains("tool_writes", StringComparison.Ordinal)),
			"what was taken out is named: " + string.Join("; ", r.Removed));
		Check((r.Setup["shared"]?["setYourself"] as JsonArray)?.Count == r.Removed.Count, "the copy itself says what to set");
		// More path forms, names masked in values only, the file name masked, never written over its source,
		// and a PGPatcher settings set named as the other player's to make
		foreach (var p in new[] { @"%ProgramFiles(x86)%\Tool", "//nas/private/tool", @"\\nas\lod\x" }) {
			Check(SetupShare.HoldsPath(p), "a path of this PC: " + p);
		}
		Check(!SetupShare.HoldsPath("https://www.nexusmods.com/skyrimspecialedition/mods/32382") && !SetupShare.HoldsPath("Tamriel"), "a web address or a word is no path");
		var dir = Path.Combine(Path.GetTempPath(), "Tool Runner test share " + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(dir);
		try {
			var source = Path.Combine(dir, "Steps Of Sam (shared).json");
			File.WriteAllText(source, """
				{ "name": "Steps Of Sam", "mo2": { "profile": "Sam Profile" },
				  "steps": [ { "step": "pgpatcher", "on": true, "settings": { "settings": "PBR", "output_mod": "Sam Output" } } ] }
				""");
			var named = Setup.Load(source);
			List<(string Name, string Mask)> names = [("Sam", "<player>"), ("Steps", "<this PC>")];
			var shared = SetupShare.Share(named, "1.0", names);
			Check(shared.Setup["steps"] is JsonArray { Count: 1 }, "a key that is also a name stays the setup's own key");
			Equal("<player> Profile", shared.Setup["mo2"]?["profile"]?.ToString(), "a name in a value is masked");
			Equal("pgpatcher", shared.Setup["steps"]?[0]?["step"]?.ToString(), "a step's own key is no name");
			Check(shared.Removed.Any(x => x.Contains("PGPatcher settings set \"PBR\"", StringComparison.Ordinal)), "the settings set it names is the other player's to make: " +
				string.Join("; ", shared.Removed));
			named.Steps[0].Settings["settings"] = "Sam PBR";
			Check(!SetupShare.Share(named, "1.0", names).Setup.ToJsonString().Contains("Sam", StringComparison.OrdinalIgnoreCase), "a name in the settings set it names is masked in the copy's own list too");
			named.Steps[0].Settings["settings"] = "PBR";
			var (file, _) = SetupShare.Write(named, dir, "1.0", names);
			Check(!Path.GetFileName(file).Contains("Sam", StringComparison.OrdinalIgnoreCase), "the file name masked too: " + Path.GetFileName(file));
			Check(File.ReadAllText(source).Contains("Sam Output", StringComparison.Ordinal), "the setup itself is untouched");
			File.WriteAllText(Path.Combine(dir, "Mine (shared).json"), """{ "name": "Mine", "mo2": { "exe": "C:\\MO2\\ModOrganizer.exe" } }""");
			var mine = Setup.Load(Path.Combine(dir, "Mine (shared).json"));
			var (again, _) = SetupShare.Write(mine, dir, "1.0", names);
			Check(!Files.SamePath(again, mine.File) && File.ReadAllText(mine.File).Contains("ModOrganizer.exe", StringComparison.Ordinal),
				"a setup named \"... (shared)\" shared into its own folder is never written over: " + Path.GetFileName(again));
		} finally {
			try {
				Directory.Delete(dir, true);
			} catch (IOException) {
			}
		}
	}
}
