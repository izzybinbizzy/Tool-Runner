// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json.Nodes;
using ToolRunner;
using ToolRunner.Steps;

namespace ToolRunner.Tests;

// The undo of a run, whose processes are whose, and what changed in Mod Organizer
public static partial class Program
{
	// a finished run's old outputs are packed, its folder gone; undoing the run puts each output and the lists back,
	// sets the new outputs aside (never erased), takes out an output the run made new, keeps what the player changed; it can be done once,
	// only to the last run on that profile and those outputs; a switched-off pack keeps the folder
	static void T_TheLastRunCanBeUndone()
	{
		using var f = new FakeMo2();
		StepRegistry.Replace(new FakeStep("landscapefixer", (ctx, s) => WriteOutput(ctx, "landscapefixer", "Output A", "OutA.esp")));
		StepRegistry.Replace(new FakeStep("synthesis", (ctx, s) => {
			ctx.Profile.EnsureMod("Brand New", ctx.Log);
			File.WriteAllText(Path.Combine(f.Mods, "Brand New", "fresh.txt"), "made by the run");
			ctx.Journal.Built.Add("Brand New");
			ctx.Journal.Added.Add("Brand New");
			ctx.Journal.Save();
		}));
		f.WriteSetup(("landscapefixer", new JsonObject { ["output_mod"] = "Output A" }), ("synthesis", new JsonObject()));
		var before = f.Text("loadorder.txt");
		var oldBytes = File.ReadAllBytes(Path.Combine(f.Mods, "Output A", "OutA.esp"));
		Finishes(new RunRequest(f.SetupFile, f.Data), "the run finished");
		var j = Journal.All(Runner.RunsDir(f.Data)).First();
		Check(File.Exists(Path.Combine(j.BackupDir, RunUndo.OutputsZip)) && !Directory.Exists(Path.Combine(j.BackupDir, RunUndo.OutputsFolder)), "packed: the zip there, the folder gone");
		Check(File.Exists(Path.Combine(f.Mods, "Output A", "new.txt")), "(the new output in its mod)");
		// the player changes something after the run
		var list = Path.Combine(f.ProfileDir, "modlist.txt");
		File.WriteAllText(list, File.ReadAllText(list).Replace("+Base Mod", "-Base Mod", StringComparison.Ordinal));
		var r = Runner.Undo(Journal.Load(j.Folder));
		Equal(RunState.Restored, r.State, "undone: " + r.Verdict);
		Check(!File.Exists(Path.Combine(f.Mods, "Output A", "new.txt")), "the new output left its mod");
		Check(File.ReadAllBytes(Path.Combine(f.Mods, "Output A", "OutA.esp")).SequenceEqual(oldBytes), "the old output is back, byte for byte");
		Check(File.Exists(Path.Combine(j.BackupDir, "undone", "Output A", "new.txt")), "the new output is set aside, never erased");
		Check(File.Exists(Path.Combine(j.BackupDir, "undone", "Brand New", "fresh.txt")), "so is one the run made new");
		var p = ProfileOf(f);
		Check(!p.States().ContainsKey("Brand New") && !Directory.Exists(Path.Combine(f.Mods, "Brand New")), "an output the run made new is out of the mod list and the mods folder");
		Check(!p.IsOn("Base Mod"), "what the player changed since is kept");
		Check(p.IsOn("Output A") && p.IsOn("Output B"), "the rest as before the run");
		Equal(before, f.Text("loadorder.txt"), "the load order as before");
		var again = Runner.Undo(Journal.Load(j.Folder));
		Check(again.Verdict.Contains("undone already", StringComparison.Ordinal), "only once: " + again.Verdict);
		Check(ToolRunner.App.Cli.Handles(["undo"]), "the command line takes it, and does not open the window instead");
		Check(LastRuns.Of(Journal.All(Runner.RunsDir(f.Data)), f.SetupFile).Count == 0, "an undone run no longer counts as a step's last run");
		// an older run cannot be undone past a newer one that changed the same profile or outputs; a later run that changed nothing is in nobody's way
		Journal J(string a_id, int a_days, string? a_setup = null, string a_profile = "P", string[]? a_built = null, RunState a_state = RunState.Finished) =>
			new() { Id = a_id, Folder = Path.Combine(Runner.RunsDir(f.Data), a_id), SetupFile = a_setup ?? f.SetupFile, Profile = a_profile, Started = DateTime.Now.AddDays(a_days), State = a_state, Built = [.. a_built ?? ["Output A"]] };
		var older = J("older", -1);
		bool Blocked(Journal a_later) => RunUndo.WhyNot(older, [older, a_later])?.Contains("last run", StringComparison.Ordinal) == true;
		Check(Blocked(J("newer", 0)), "only the last run");
		Check(!Blocked(J("empty", 0, a_built: [], a_state: RunState.Failed)), "a later run that built nothing is in nobody's way");
		Check(Blocked(J("cut off", 0, a_built: [], a_state: RunState.Running)), "a later run that did not finish is");
		Check(Blocked(J("other setup", 0, "other.json")), "so is another setup's run on the same profile");
		Check(Blocked(J("other profile", 0, "other.json", "Q")), "or on another profile with one of the same outputs");
		Check(!Blocked(J("elsewhere", 0, "other.json", "Q", ["Output Z"])), "another setup's run elsewhere is not");
		var sameFolder = J("same folder", 0, "other.json", "Q", ["Output Z"]);
		sameFolder.Parked.Add(new ParkRecord { Mod = "tool", From = @"D:\Tools\out", To = "x", Replaced = true, IsFolder = true, Moved = true });
		older.Parked.Add(new ParkRecord { Mod = "tool", From = "D:/Tools/out/", To = "y", Replaced = true, IsFolder = true, Moved = true });
		Check(Blocked(sameFolder), "one that moved the same tool folder is");
		sameFolder.Parked[0].Moved = false;
		Check(!Blocked(sameFolder), "not one whose move of it never ended");
		older.Parked.Clear();
		var typed = J("typed otherwise", 0, "other.json");
		typed.Mo2Exe = "D:/MO2/ModOrganizer.exe";
		older.Mo2Exe = @"D:\MO2\ModOrganizer.exe";
		older.Built = ["Output Y"];
		typed.Mo2Instance = "D:/MO2/Instance/";
		older.Mo2Instance = @"D:\MO2\Instance";
		Check(Blocked(typed), "a Mod Organizer typed another way is the same one");
		// a portable instance left unset in one setup, named in the other
		var named = J("named", 0, "other.json");
		named.Mo2Exe = @"D:\Portable\ModOrganizer.exe";
		named.Mo2Instance = @"D:\Portable";
		older.Mo2Exe = @"D:\Portable\ModOrganizer.exe";
		older.Mo2Instance = null;
		Check(Blocked(named), "a portable instance named in one setup and not the other is the same one");
		// a pack that is switched off keeps the folder
		var dir = Path.Combine(f.Root, "pack test");
		Directory.CreateDirectory(Path.Combine(dir, RunUndo.OutputsFolder, "Mod"));
		File.WriteAllText(Path.Combine(dir, RunUndo.OutputsFolder, "Mod", "a.txt"), "a");
		// an odd second and a part of one: a zip's own time would round both away
		var when = new DateTime(2026, 11, 3, 21, 7, 13, 457, DateTimeKind.Utc);
		File.SetLastWriteTimeUtc(Path.Combine(dir, RunUndo.OutputsFolder, "Mod", "a.txt"), when);
		RunUndo.Pack(dir, RunLog.Null);
		Check(File.Exists(Path.Combine(dir, RunUndo.OutputsZip)), "packed");
		RunUndo.Unpack(dir);
		Equal("a", File.ReadAllText(Path.Combine(dir, RunUndo.OutputsFolder, "Mod", "a.txt")), "unpacked whole");
		Equal(when, File.GetLastWriteTimeUtc(Path.Combine(dir, RunUndo.OutputsFolder, "Mod", "a.txt")), "with the very time it had");
		Check(!File.Exists(Path.Combine(dir, RunUndo.OutputsZip)), "the zip gone after it");
		// a folder that will not go once the zip is whole: said as packed, and the zip brings everything back
		var held = Path.Combine(f.Root, "pack held");
		Directory.CreateDirectory(Path.Combine(held, RunUndo.OutputsFolder, "Mod"));
		File.WriteAllText(Path.Combine(held, RunUndo.OutputsFolder, "Mod", "a.txt"), "a");
		File.WriteAllText(Path.Combine(held, RunUndo.OutputsFolder, "Mod", "b.txt"), "b");
		using (var log = new RunLog(held)) {
			using (new FileStream(Path.Combine(held, RunUndo.OutputsFolder, "Mod", "a.txt"), FileMode.Open, FileAccess.Read, FileShare.Read)) {
				RunUndo.Pack(held, log);
			}
		}
		Check(File.ReadAllText(Path.Combine(held, "log.txt")).Contains("are packed", StringComparison.Ordinal), "said as packed, not as left unpacked");
		RunUndo.Unpack(held);
		Check(File.ReadAllText(Path.Combine(held, RunUndo.OutputsFolder, "Mod", "b.txt")) == "b" && File.ReadAllText(Path.Combine(held, RunUndo.OutputsFolder, "Mod", "a.txt")) == "a", "and the zip brings both back");
	}

	// the backup an undo needs stays, however few runs are kept; a switched-off pack keeps the folder; a file a step changed in place goes back on its own, and the rest of that mod stays
	static void T_AnUndoFindsWhatItNeeds()
	{
		using var f = new FakeMo2();
		var built = true;
		StepRegistry.Replace(new FakeStep("landscapefixer", (ctx, s) => {
			if (built) {
				WriteOutput(ctx, "landscapefixer", "Output A", "OutA.esp");
			}
		}));
		var setup = f.WriteSetup(("landscapefixer", new JsonObject { ["output_mod"] = "Output A" }));
		setup.Root["keepBackups"] = 1;
		setup.Root["zipBackups"] = false;
		setup.Save(f.SetupFile);
		Finishes(new RunRequest(f.SetupFile, f.Data), "the run that built");
		var first = Journal.All(Runner.RunsDir(f.Data)).First();
		Check(Directory.Exists(Path.Combine(first.BackupDir, RunUndo.OutputsFolder)) && !File.Exists(Path.Combine(first.BackupDir, RunUndo.OutputsZip)), "a pack switched off: the folder stays");
		built = false;
		var noOutput = f.WriteSetup(("landscapefixer", new JsonObject()));
		noOutput.Root["keepBackups"] = 1;
		noOutput.Save(f.SetupFile);
		Thread.Sleep(1100);
		Finishes(new RunRequest(f.SetupFile, f.Data), "a run that built nothing");
		Check(Directory.Exists(first.BackupDir), "the backup an undo needs is not pushed out by it");

		using var g = new FakeMo2();
		var inMod = Path.Combine(g.Mods, "Output A", "road.dds");
		File.WriteAllText(inMod, "plain");
		StepRegistry.Replace(new FakeStep("landscapefixer", (ctx, s) => {
			StepKit.KeepFile(ctx, inMod);
			File.WriteAllText(inMod, "painted");
			StepKit.Settled(ctx, "Output A", [inMod]);
		}));
		g.WriteSetup(("landscapefixer", new JsonObject()));
		Finishes(new RunRequest(g.SetupFile, g.Data), "a step that changed a file in place");
		var r = Runner.Undo(Journal.All(Runner.RunsDir(g.Data)).First());
		Equal(RunState.Restored, r.State, "undone: " + r.Verdict);
		Equal("plain", File.ReadAllText(inMod), "that file is back");
		Check(File.Exists(Path.Combine(g.Mods, "Output A", "OutA.esp")), "and the rest of the mod stays where it was");
	}

	// an undo cut off half way (a file held open) can be pressed again: what the first press put back stays, what it set aside stays
	static void T_AnUndoCutOffCanBePressedAgain()
	{
		using var f = new FakeMo2();
		File.WriteAllText(Path.Combine(f.Mods, "Output A", "old.txt"), "old A");
		File.WriteAllText(Path.Combine(f.Mods, "Output B", "old.txt"), "old B");
		StepRegistry.Replace(new FakeStep("landscapefixer", (ctx, s) => WriteOutput(ctx, "landscapefixer", "Output A", "OutA.esp")));
		StepRegistry.Replace(new FakeStep("synthesis", (ctx, s) => WriteOutput(ctx, "synthesis", "Output B", "OutB.esp")));
		f.WriteSetup(("landscapefixer", new JsonObject { ["output_mod"] = "Output A" }), ("synthesis", new JsonObject { ["output_mod"] = "Output B" }));
		Finishes(new RunRequest(f.SetupFile, f.Data), "the run finished");
		var j = Journal.All(Runner.RunsDir(f.Data)).First();
		var undone = Path.Combine(j.BackupDir, "undone");
		// an undo walks from the last step back: B goes first, then A's new output is held open
		using (new FileStream(Path.Combine(f.Mods, "Output A", "new.txt"), FileMode.Open, FileAccess.Read, FileShare.None)) {
			Equal(RunState.Failed, Runner.Undo(Journal.Load(j.Folder)).State, "the first press stops at the held file");
		}
		Equal("old B", File.ReadAllText(Path.Combine(f.Mods, "Output B", "old.txt")), "B is back after the first press");
		var cut = Journal.Load(j.Folder);
		Check(cut.Unfinished && cut.State == RunState.Failed && cut.Verdict.Contains("half way", StringComparison.Ordinal), "a half-undone run counts as not finished, and says so");
		Equal<string?>(null, RunUndo.WhyNot(cut, [cut]), "and it can always be ended");
		Check(Runner.Run(new RunRequest(f.SetupFile, f.Data)).State != RunState.Finished && Journal.All(Runner.RunsDir(f.Data)).Count() == 1, "so nothing new starts on it");
		// the window's put-back ends it
		var second = Runner.Restore(Journal.Load(j.Folder));
		Equal(RunState.Restored, second.State, "the second press: " + second.Verdict);
		Check(second.Verdict.StartsWith("undone", StringComparison.Ordinal) && !Journal.Load(j.Folder).Unfinished, "it is undone, and over");
		Equal("old B", File.ReadAllText(Path.Combine(f.Mods, "Output B", "old.txt")), "B's old output is not taken for the run's");
		Check(!File.Exists(Path.Combine(f.Mods, "Output B", "new.txt")) && File.Exists(Path.Combine(undone, "Output B", "new.txt")), "B's new output stays set aside");
		Equal("old A", File.ReadAllText(Path.Combine(f.Mods, "Output A", "old.txt")), "A is back after the second");
		Check(!File.Exists(Path.Combine(f.Mods, "Output A", "new.txt")) && Directory.GetFiles(undone, "new.txt", SearchOption.AllDirectories).Length == 2, "and its new output set aside too");
	}

	// an undo cut off once the old mod list is back: the list no longer shows what the player changed, the run's record does
	static void T_AnUndoCutOffKeepsThePlayersChange()
	{
		using var f = new FakeMo2();
		StepRegistry.Replace(new FakeStep("landscapefixer", (ctx, s) => WriteOutput(ctx, "landscapefixer", "Output A", "OutA.esp")));
		f.WriteSetup(("landscapefixer", new JsonObject { ["output_mod"] = "Output A" }));
		Finishes(new RunRequest(f.SetupFile, f.Data), "the run finished");
		var j = Journal.All(Runner.RunsDir(f.Data)).First();
		var list = Path.Combine(f.ProfileDir, "modlist.txt");
		File.WriteAllText(list, File.ReadAllText(list).Replace("+Base Mod", "-Base Mod", StringComparison.Ordinal));
		var plugins = Path.Combine(f.ProfileDir, "plugins.txt");
		File.WriteAllText(plugins, File.ReadAllText(plugins).Replace("*BaseMod.esp", "BaseMod.esp", StringComparison.Ordinal));
		// the mod list is written back before the plugin list, which is held open here
		using (new FileStream(plugins, FileMode.Open, FileAccess.Read, FileShare.Read)) {
			Equal(RunState.Failed, Runner.Undo(Journal.Load(j.Folder)).State, "the first press stops at the plugin list");
		}
		var second = Runner.Undo(Journal.Load(j.Folder));
		Equal(RunState.Restored, second.State, "the second press: " + second.Verdict);
		Check(!ProfileOf(f).IsOn("Base Mod"), "what the player changed is kept");
		// a backup that does not read has changed nothing, so nothing is held up
		using var g = new FakeMo2();
		StepRegistry.Replace(new FakeStep("landscapefixer", (ctx, s) => WriteOutput(ctx, "landscapefixer", "Output A", "OutA.esp")));
		g.WriteSetup(("landscapefixer", new JsonObject { ["output_mod"] = "Output A" }));
		Finishes(new RunRequest(g.SetupFile, g.Data), "another run finished");
		var run = Journal.All(Runner.RunsDir(g.Data)).First();
		File.WriteAllText(Path.Combine(run.BackupDir, RunUndo.OutputsZip), "not a zip");
		Equal(RunState.Failed, Runner.Undo(Journal.Load(run.Folder)).State, "the zip does not read");
		Check(!Journal.Load(run.Folder).Unfinished, "and the profile is not held up by it");
	}

	// the instance folder a setup names is the one read, or none: with its ModOrganizer.ini gone, the instance beside the program is
	// never taken in its place
	static void T_TheInstanceASetupNamesIsNeverSwappedForAnother()
	{
		using var f = new FakeMo2();
		var moved = Path.Combine(f.Root, "Instance moved away");
		Directory.CreateDirectory(moved);
		var refused = "";
		try {
			Mo2Instance.Load(f.Exe, moved);
		} catch (FileNotFoundException e) {
			refused = e.Message;
		}
		Check(refused.Contains("instance folder", StringComparison.Ordinal), "an instance folder with no ModOrganizer.ini is refused, and said: " + refused);
		var beside = Path.Combine(f.Instance, "ModOrganizer.ini");
		Check(Files.SamePath(Mo2Instance.Load(f.Exe).IniPath, beside), "with no instance named, the one beside the program");
		Check(Files.SamePath(Mo2Instance.Load(f.Exe, "  ").IniPath, beside), "a blank names none");
	}

	// an undo works in the Mod Organizer the run used, also when the setup names another one by now: that other one's profile of
	// the same name is never written
	static void T_AnUndoWorksInTheModOrganizerTheRunUsed()
	{
		using var f = new FakeMo2();
		using var other = new FakeMo2();
		File.WriteAllText(Path.Combine(f.Mods, "Output A", "old.txt"), "old A");
		// (the two profiles' lists differ, so the run's lists written into the wrong one would show)
		var otherList = Path.Combine(other.ProfileDir, "modlist.txt");
		File.WriteAllText(otherList, "+Only In The Other\r\n" + File.ReadAllText(otherList));
		StepRegistry.Replace(new FakeStep("landscapefixer", (ctx, s) => WriteOutput(ctx, "landscapefixer", "Output A", "OutA.esp")));
		f.WriteSetup(("landscapefixer", new JsonObject { ["output_mod"] = "Output A" }));
		// (the run's output starts off: the run switches it on, and only an undo that works in this profile switches it off again)
		var ownList = Path.Combine(f.ProfileDir, "modlist.txt");
		File.WriteAllText(ownList, File.ReadAllText(ownList).Replace("+Output A", "-Output A", StringComparison.Ordinal));
		string States(FakeMo2 a_m) => string.Join(", ", ProfileOf(a_m).States().OrderBy(p => p.Key, StringComparer.OrdinalIgnoreCase).Select(p => p.Value + p.Key));
		var statesBefore = States(f);
		Check(!ProfileOf(f).IsOn("Output A"), "(the output starts off)");
		Finishes(new RunRequest(f.SetupFile, f.Data), "the run finished");
		Check(ProfileOf(f).IsOn("Output A"), "the run switched its output on");
		var j = Journal.All(Runner.RunsDir(f.Data)).First();
		Check(Files.SamePath(j.Mo2Exe, f.Exe), "the run's record names the Mod Organizer it worked in");
		var root = Setup.Load(f.SetupFile).Root;
		root["mo2"] = new JsonObject { ["exe"] = other.Exe, ["instance"] = other.Instance, ["profile"] = "Test" };
		File.WriteAllText(f.SetupFile, Setup.TextOf(root));
		var theirs = File.ReadAllBytes(Path.Combine(other.ProfileDir, "modlist.txt"));
		var r = Runner.Undo(Journal.Load(j.Folder));
		Equal(RunState.Restored, r.State, "undone: " + r.Verdict);
		Check(theirs.AsSpan().SequenceEqual(File.ReadAllBytes(Path.Combine(other.ProfileDir, "modlist.txt"))), "the other Mod Organizer's profile is as it was");
		Check(!ProfileOf(f).IsOn("Output A"), "the undo switched it off again, in the run's own profile");
		Equal(statesBefore, States(f), "the run's own profile is as it was before the run");
		Equal("old A", File.ReadAllText(Path.Combine(f.Mods, "Output A", "old.txt")), "the old output is back where the run took it from");
	}

	// two steps writing one output each keep what they wrote; a tool folder's label never passes for a mod of that name; what a move that
	// failed left in a tool folder is never taken for the run's
	static void T_AnUndoKeepsEveryOutputAside()
	{
		using var f = new FakeMo2();
		var tool = Path.Combine(f.Root, "tool out");
		var other = Path.Combine(f.Root, "other tool out");
		var heldDir = Path.Combine(f.Root, "held tool out");
		var half = Path.Combine(f.Root, "half tool out");
		foreach (var d in new[] { tool, other, heldDir }) {
			Directory.CreateDirectory(d);
			File.WriteAllText(Path.Combine(d, "tool old.txt"), "old");
		}
		File.WriteAllText(Path.Combine(f.Mods, "Output A", "old.txt"), "old A");
		void Second(RunContext a_ctx, string a_text) => File.WriteAllText(Path.Combine(a_ctx.Mo2.ModDir("Output A"), "new.txt"), a_text);
		StepRegistry.Replace(new FakeStep("landscapefixer", (ctx, s) => {
			WriteOutput(ctx, "landscapefixer", "Output A", "OutA.esp");
			Second(ctx, "first");
		}));
		StepRegistry.Replace(new FakeStep("synthesis", (ctx, s) => {
			WriteOutput(ctx, "synthesis", "Output A", "OutA.esp");
			Second(ctx, "second");
			StepKit.ParkDir(ctx, tool, "brand new");
			File.WriteAllText(Path.Combine(tool, "tool new.txt"), "made by the run");
			StepKit.ParkDir(ctx, other, "base mod");
			ctx.Profile.EnsureMod("Brand New", ctx.Log);
			File.WriteAllText(Path.Combine(f.Mods, "Brand New", "fresh.txt"), "made by the run");
			ctx.Journal.Built.Add("Brand New");
			ctx.Journal.Added.Add("Brand New");
			// (Linux moves a folder whatever is open in it)
			using (new FileStream(Path.Combine(heldDir, "tool old.txt"), FileMode.Open, FileAccess.Read, FileShare.None)) {
				try {
					if (OnWine()) {
						throw new IOException("as Windows does");
					}
					StepKit.ParkDir(ctx, heldDir, "held");
					Check(false, "a held folder does not move");
				} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
					Check(!ctx.Journal.Parked.Any(p => p.Mod == "held"), "a move that moved nothing is not on record");
				}
			}
			// a move across drives that stopped half way: its record, and the two halves
			Directory.CreateDirectory(half);
			File.WriteAllText(Path.Combine(half, "rest.txt"), "rest");
			var moved = Path.Combine(ctx.BackupFolder, "outputs", "half");
			Directory.CreateDirectory(moved);
			File.WriteAllText(Path.Combine(moved, "moved.txt"), "moved");
			ctx.Journal.Parked.Add(new ParkRecord { Mod = "half", From = half, To = moved, Replaced = true, IsFolder = true });
			ctx.Journal.Save();
		}));
		f.WriteSetup(("landscapefixer", new JsonObject { ["output_mod"] = "Output A" }), ("synthesis", new JsonObject()));
		Finishes(new RunRequest(f.SetupFile, f.Data), "the run finished");
		var j = Journal.All(Runner.RunsDir(f.Data)).First();
		var list = Path.Combine(f.ProfileDir, "modlist.txt");
		File.WriteAllText(list, File.ReadAllText(list).Replace("+Base Mod", "-Base Mod", StringComparison.Ordinal));
		var r = Runner.Undo(Journal.Load(j.Folder));
		Equal(RunState.Restored, r.State, "undone: " + r.Verdict);
		var undone = Path.Combine(j.BackupDir, "undone");
		var kept = Directory.GetFiles(undone, "new.txt", SearchOption.AllDirectories).Select(File.ReadAllText).Order(StringComparer.Ordinal).ToList();
		Equal("first|second", string.Join("|", kept), "both steps' files are kept");
		Equal("old A", File.ReadAllText(Path.Combine(f.Mods, "Output A", "old.txt")), "the old output is back");
		Equal(1, Directory.GetFiles(undone, "fresh.txt", SearchOption.AllDirectories).Length, "a mod with a tool folder's name is set aside all the same");
		Check(!ProfileOf(f).States().ContainsKey("Brand New"), "and taken out");
		Check(!ProfileOf(f).IsOn("Base Mod"), "the player's change to a mod named like a tool folder's label is kept");
		Check(File.Exists(Path.Combine(tool, "tool old.txt")) && !File.Exists(Path.Combine(tool, "tool new.txt")), "the tool's folder is as it was");
		Equal(1, Directory.GetFiles(undone, "tool new.txt", SearchOption.AllDirectories).Length, "what the run left in it is set aside");
		Check(File.Exists(Path.Combine(heldDir, "tool old.txt")) && Directory.GetFiles(undone, "tool old.txt", SearchOption.AllDirectories).Length == 0, "what a failed move touched stays where it is");
		Check(File.Exists(Path.Combine(half, "rest.txt")) && File.Exists(Path.Combine(half, "moved.txt")), "the halves of a move that stopped come together again");
	}

	// two steps that write the same file in place, and a file written in place before a later step replaces its whole mod: an
	// undo ends on what stood there before the run, for a file that was there and for one that was not
	static void T_AnUndoEndsOnWhatStoodThereBeforeTheRun()
	{
		using var f = new FakeMo2();
		var modA = Path.Combine(f.Mods, "Output A");
		var modB = Path.Combine(f.Mods, "Output B");
		File.WriteAllText(Path.Combine(modA, "was there.esp"), "the player's A");
		File.WriteAllText(Path.Combine(modA, "untouched.txt"), "stays");
		File.WriteAllText(Path.Combine(modB, "was there.esp"), "the player's B");
		static void InPlace(RunContext a_ctx, string a_mod, string a_file, string a_text)
		{
			var path = Path.Combine(a_ctx.Mo2.ModDir(a_mod), a_file);
			StepKit.KeepInPlace(a_ctx, a_mod, a_file);
			File.WriteAllText(path, a_text);
			StepKit.Settled(a_ctx, a_mod, [path]);
		}
		StepRegistry.Replace(new FakeStep("landscapefixer", (ctx, s) => {
			InPlace(ctx, "Output A", "was there.esp", "the first step's");
			InPlace(ctx, "Output A", "not there before.esp", "the first step's");
			InPlace(ctx, "Output B", "was there.esp", "the first step's");
			InPlace(ctx, "Output B", "not there before.esp", "the first step's");
		}));
		StepRegistry.Replace(new FakeStep("synthesis", (ctx, s) => {
			InPlace(ctx, "Output A", "was there.esp", "the second step's");
			InPlace(ctx, "Output A", "not there before.esp", "the second step's");
			// the whole of Output B replaced: what goes into the backup holds the first step's two files
			WriteOutput(ctx, "synthesis", "Output B", "OutB.esp");
		}));
		f.WriteSetup(("landscapefixer", new JsonObject { ["output_mod"] = "Output A" }), ("synthesis", new JsonObject()));
		Finishes(new RunRequest(f.SetupFile, f.Data), "the run finished");
		Equal("the second step's", File.ReadAllText(Path.Combine(modA, "was there.esp")), "after the run the file is the last step's");
		var j = Journal.All(Runner.RunsDir(f.Data)).First();
		var r = Runner.Undo(Journal.Load(j.Folder));
		Equal(RunState.Restored, r.State, "undone: " + r.Verdict);
		Equal("the player's A", File.ReadAllText(Path.Combine(modA, "was there.esp")), "written in place twice: back to what the player had, not the first step's");
		Check(!File.Exists(Path.Combine(modA, "not there before.esp")), "a file two steps made new is gone");
		Equal("stays", File.ReadAllText(Path.Combine(modA, "untouched.txt")), "the rest of that mod is as it was");
		Equal("the player's B", File.ReadAllText(Path.Combine(modB, "was there.esp")), "written in place, then its mod replaced whole: back to what the player had");
		Check(!File.Exists(Path.Combine(modB, "not there before.esp")), "and the file the first step made new there is gone too");
	}

	// the other order: a step replaces a whole mod, and a later step then writes files in place into the replacement. The
	// file records of that later step say what the REPLACEMENT held, not what stood there before the run: the old mod comes
	// back whole from the backup and those records are left out
	static void T_AnUndoAfterAModWasReplacedAndThenWrittenInto()
	{
		using var f = new FakeMo2();
		var modA = Path.Combine(f.Mods, "Output A");
		File.WriteAllText(Path.Combine(modA, "was there.esp"), "the player's");
		static void InPlace(RunContext a_ctx, string a_mod, string a_file, string a_text)
		{
			var path = Path.Combine(a_ctx.Mo2.ModDir(a_mod), a_file);
			StepKit.KeepInPlace(a_ctx, a_mod, a_file);
			File.WriteAllText(path, a_text);
			StepKit.Settled(a_ctx, a_mod, [path]);
		}
		// the replacement holds OutA.esp and new.txt, and no "was there.esp"
		StepRegistry.Replace(new FakeStep("landscapefixer", (ctx, s) => WriteOutput(ctx, "landscapefixer", "Output A", "OutA.esp")));
		StepRegistry.Replace(new FakeStep("synthesis", (ctx, s) => {
			InPlace(ctx, "Output A", "was there.esp", "the second step's");
			InPlace(ctx, "Output A", "not there before.esp", "the second step's");
			InPlace(ctx, "Output A", "new.txt", "the second step's");
		}));
		f.WriteSetup(("landscapefixer", new JsonObject { ["output_mod"] = "Output A" }), ("synthesis", new JsonObject()));
		Finishes(new RunRequest(f.SetupFile, f.Data), "the run finished");
		Equal("the second step's", File.ReadAllText(Path.Combine(modA, "was there.esp")), "after the run the file is the second step's");
		var j = Journal.All(Runner.RunsDir(f.Data)).First();
		Check(j.Parked.Any(p => p.Seq > 0) && j.Kept.All(k => k.Seq > j.Parked.Max(p => p.Seq)), "the record keeps the order: the mod was replaced before the files were written");
		var r = Runner.Undo(Journal.Load(j.Folder));
		Equal(RunState.Restored, r.State, "undone: " + r.Verdict);
		Equal("the player's", File.ReadAllText(Path.Combine(modA, "was there.esp")), "a file the player had and the replacement did not: back as the player had it, not taken out");
		Check(!File.Exists(Path.Combine(modA, "not there before.esp")), "a file neither had is gone");
		Check(!File.Exists(Path.Combine(modA, "new.txt")), "a file only the replacement had is not laid into the old mod");
		// records from before the order was kept (no numbers) are read as they always were
		var old = new List<KeptFile> { new() { Path = @"X:\mods\M\a.esp", Backup = null, Settled = true } };
		Equal(1, RunUndo.FirstStates(old, [new ParkRecord { Mod = "M", From = @"X:\mods\M", To = "y", Replaced = true }]).Count, "an older run's records still go back");
		Equal(0, RunUndo.FirstStates([new KeptFile { Path = @"X:\mods\M\a.esp", Settled = true, Seq = 2 }], [new ParkRecord { Mod = "M", From = @"X:\mods\M", To = "y", Replaced = true, Seq = 1 }]).Count, "kept after its mod was replaced: left out");
		Equal(1, RunUndo.FirstStates([new KeptFile { Path = @"X:\mods\M\a.esp", Settled = true, Seq = 1 }], [new ParkRecord { Mod = "M", From = @"X:\mods\M", To = "y", Replaced = true, Seq = 2 }]).Count, "kept before: its first record stands");
		Equal(1, RunUndo.FirstStates([new KeptFile { Path = @"X:\mods\Other\a.esp", Settled = true, Seq = 2 }], [new ParkRecord { Mod = "M", From = @"X:\mods\M", To = "y", Replaced = true, Seq = 1 }]).Count, "another mod's park says nothing about it");
	}

	// a made-up hold on a process (StartedSet): it says when it was given up
	sealed class Hold : IDisposable
	{
		public bool GivenUp { get; private set; }

		public void Dispose() => GivenUp = true;
	}

	// Two looks at once - the watch's beat and a Stop's. A look reads which numbers are held
	// open as it begins and counts on that to its end. A second look on another thread that found the parent ended gave its
	// hold up under the first: from then on the number could change hands while the first still read every child under it as
	// the run's own. Looks take turns: the second begins only when the first is done, and no hold is given up under a look.
	static void T_ALookKeepsWhatItHoldsUntilItIsDone()
	{
		var t = new DateTime(2026, 11, 15, 8, 0, 0, DateTimeKind.Utc);
		var world = new System.Collections.Concurrent.ConcurrentDictionary<int, DateTime?>();
		world[10] = t;
		var holds = new System.Collections.Concurrent.ConcurrentBag<Hold>();
		var set = new StartedSet(p => world.GetValueOrDefault(p), (_, _) => {
			var hold = new Hold();
			holds.Add(hold);
			return hold;
		});
		set.Add(10);
		// the second look has come to the point where it waits for its turn / has begun its own work (its list was asked for)
		using var secondAtItsTurn = new ManualResetEventSlim();
		using var secondBegan = new ManualResetEventSlim();
		var cameToItsTurn = false;
		var beganUnderTheFirst = false;
		var givenUpUnderTheFirst = false;
		Task? second = null;
		var lists = 0;
		IReadOnlyCollection<(int Pid, int Parent)>? FirstLooksList()
		{
			if (++lists == 1) {
				// The first look has read "10 is held". Now the parent ends and a second look starts on another thread: let in,
				// it would find the parent ended, look for its children one last time and give its hold up - under the first.
				// That the second one has COME to its turn is told by the set itself (a look that had merely not started yet
				// would prove nothing); from there, only the wait for its turn can keep it from asking for its list
				world.TryRemove(10, out _);
				set.AboutToWaitForItsTurn = secondAtItsTurn.Set;
				second = Task.Run(() => set.Sweep(() => {
					secondBegan.Set();
					return [];
				}, () => t.AddSeconds(20)));
				cameToItsTurn = secondAtItsTurn.Wait(TimeSpan.FromMinutes(5));
				beganUnderTheFirst = secondBegan.Wait(TimeSpan.FromMilliseconds(300));
				givenUpUnderTheFirst = holds.Any(h => h.GivenUp);
			}
			return [];
		}
		set.Sweep(FirstLooksList, () => t.AddSeconds(10));
		set.AboutToWaitForItsTurn = null;
		Check(cameToItsTurn, "(the second look had come to its turn while the first was out)");
		Check(!beganUnderTheFirst, "a second look that has come to its turn does not begin while the first is out");
		Check(!givenUpUnderTheFirst, "so no hold the first look counts on is given up under it");
		Check(second != null && second.Wait(TimeSpan.FromMinutes(5)), "the second look runs once the first is done");
		Check(holds.Count == 1 && holds.All(h => h.GivenUp) && set.Held == 0, "the ended parent's hold is given up in the end, by the look that retired it");
		// ... and the run's end waits for a look that is out before it gives every hold up
		var late = new StartedSet(p => world.GetValueOrDefault(p), (_, _) => new Hold());
		world[30] = t;
		late.Add(30);
		using var lookIsOut = new ManualResetEventSlim();
		using var letItEnd = new ManualResetEventSlim();
		using var releaseAtItsTurn = new ManualResetEventSlim();
		var look = Task.Run(() => late.Sweep(() => {
			lookIsOut.Set();
			letItEnd.Wait(TimeSpan.FromMinutes(5));
			return [];
		}, () => t.AddSeconds(10)));
		Check(lookIsOut.Wait(TimeSpan.FromMinutes(5)), "(a look is out)");
		late.AboutToWaitForItsTurn = releaseAtItsTurn.Set;
		var release = Task.Run(late.Release);
		Check(releaseAtItsTurn.Wait(TimeSpan.FromMinutes(5)), "(the giving up of the holds has come to its turn while that look is out)");
		Check(!release.Wait(TimeSpan.FromMilliseconds(300)) && late.Held == 1, "the holds are not given up while that look is out");
		letItEnd.Set();
		Check(look.Wait(TimeSpan.FromMinutes(5)) && release.Wait(TimeSpan.FromMinutes(5)) && late.Held == 0, "they are once it is done");
		// ... and once they are given up nothing takes a new one: a look that comes late (the watch's last beat, when its
		// thread was slow to end) or a process put on record after it - nothing would ever give such a hold up.
		// What is on record can still be asked
		var taken = new System.Collections.Concurrent.ConcurrentBag<Hold>();
		var over = new StartedSet(p => world.GetValueOrDefault(p), (_, _) => {
			var hold = new Hold();
			taken.Add(hold);
			return hold;
		});
		world[50] = t;
		over.Add(50);
		over.Release();
		Check(taken.Count == 1 && taken.All(h => h.GivenUp) && over.Released, "(every hold given up)");
		world[51] = t.AddSeconds(1);
		over.Sweep(() => [(51, 50)], () => t.AddSeconds(10));
		world[52] = t.AddSeconds(2);
		over.Add(52);
		Check(taken.Count == 1 && over.Held == 0, "after that, neither a late look nor a process put on record takes a hold");
		Check(over.Contains(50) && over.Contains(52) && over.Owned().Contains(51) && over.LiveAt().ContainsKey(52), "and what is on record can still be asked");
	}

	// A tool that has just closed: what it started is still its own, and an old process whose own parent once had its number is not. Taken for
	// the tool's, "Set it up" waited for that one to end - for good, about once in some hundred tools
	static void T_AnOldProcessIsNoChildOfAToolThatClosed()
	{
		var t = new DateTime(2026, 12, 25, 9, 0, 0, DateTimeKind.Utc);
		var began = new Dictionary<int, DateTime> { [500] = t, [7] = t.AddDays(-3), [8] = t.AddDays(-2), [510] = t.AddSeconds(2), [511] = t.AddSeconds(3) };
		DateTime? Began(int a_pid) => began.TryGetValue(a_pid, out var at) ? at : null;
		// (the tool, 500, is no longer in the list: it has ended)
		Equal("500,510,511", string.Join(",", Procs.Under(500, [(7, 500), (8, 7), (510, 500), (511, 510), (9, 1)], Began)), "its child and that one's, never the old one with its own");

		// and with real processes: one that ends right away and leaves a child
		using var first = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"), "/d /c start /b ping -n 200 127.0.0.1 > nul") { UseShellExecute = false, CreateNoWindow = true })!;
		var number = first.Id;
		_ = first.SafeHandle;
		// (right away on a quiet PC; one that works at its limit takes its time)
		Check(first.WaitForExit(120_000), "the first one ends");
		var left = Procs.Tree(number).Where(p => p != number && Procs.StartTime(p) != null).ToList();
		try {
			Check(left.Count > 0 || OnWine(), "what it left behind is still found under it");
		} finally {
			foreach (var p in left) {
				if (Procs.StartTime(p) is { } at) {
					Procs.KillOnly(p, at);
				}
			}
		}
	}

	// what the run's processes start themselves stays the run's own after the one that started it has ended
	static void T_AChildOfWhatTheRunStartedIsTheRunsToo()
	{
		var t = new DateTime(2026, 11, 15, 8, 0, 0, DateTimeKind.Utc);
		var starts = new Dictionary<int, DateTime?> { [10] = t, [11] = t.AddSeconds(5), [12] = t.AddSeconds(6), [13] = t.AddSeconds(-60), [14] = t.AddSeconds(7) };
		DateTime? StartOf(int a_pid) => starts.GetValueOrDefault(a_pid);
		var launcher = new Dictionary<int, DateTime> { [10] = t };
		// a parent that is held open: its number is certainly its own for good
		static DateTime Held(int a_pid) => DateTime.MaxValue;
		// 11 the launcher's child, 12 that one's child, 13 older than the launcher under the same parent number, 14 somebody else's
		var listed = t.AddMinutes(5);
		var kids = StartedSet.Children(launcher, [(10, 1), (11, 10), (12, 11), (13, 10), (14, 99)], StartOf, listed, Held);
		Equal("11,12", string.Join(",", kids.Keys.Order()), "a child and its child are the run's; one older than its \"parent\" and a stranger are not");
		// the launcher has ended and nothing has its number
		starts.Remove(10);
		Equal("11,12", string.Join(",", StartedSet.Children(launcher, [(11, 10), (12, 11)], StartOf, listed, Held).Keys.Order()), "found all the same once the launcher has ended");
		// The launcher was NOT held open: its number may have been another program's since it was last seen alive, and a holder
		// that has ended again leaves nothing to tell it by. Only a child that had started by then is certainly its own
		Equal("11,12", string.Join(",", StartedSet.Children(launcher, [(11, 10), (12, 11)], StartOf, listed, _ => t.AddSeconds(5)).Keys.Order()),
			"a child that had started while the launcher was last seen alive is its own, and that child's child with it");
		Equal("", string.Join(",", StartedSet.Children(launcher, [(11, 10), (12, 11)], StartOf, listed, _ => t.AddSeconds(4)).Keys.Order()),
			"one that started after that is taken for nobody's: the number may have changed hands in between");
		// the launcher's number is another program's by now: what that one started is never the run's
		starts[10] = t.AddSeconds(30);
		starts[15] = t.AddSeconds(40);
		Equal("11", string.Join(",", StartedSet.Children(launcher, [(10, 1), (11, 10), (15, 10)], StartOf, listed, Held).Keys.Order()), "a child started after the number changed hands is the new owner's");
		// a child's own number changed hands after the list was taken: the row named the child that has ended, not the newcomer
		starts.Remove(10);
		starts[11] = listed.AddSeconds(2);
		Equal("", string.Join(",", StartedSet.Children(launcher, [(11, 10)], StartOf, listed, Held).Keys.Order()), "a process that started after the list was taken is nobody's child by that list");
		starts[11] = listed;
		Equal("", string.Join(",", StartedSet.Children(launcher, [(11, 10)], StartOf, listed, Held).Keys.Order()), "nor one that started at the very reading of the clock: only before it is certain");

		// A number that changes hands between the list and the clock. The look reads its clock BEFORE each list, so a
		// newcomer that took an ended child's number right after the list never passes for that child - at the first list
		// and at the second one (made when a parent has ended) alike.
		var world = new Dictionary<int, DateTime?> { [10] = t, [13] = t.AddSeconds(1) };
		// what is on record is held open (in these made-up worlds: a marker that counts when it is given up)
		var holds = new List<Hold>();
		Hold Keep(int a_pid, DateTime a_at)
		{
			holds.Add(new Hold());
			return holds[^1];
		}
		var set = new StartedSet(p => world.GetValueOrDefault(p), Keep);
		set.Add(10);
		var tick = 0;
		DateTime Clock() => t.AddSeconds(10 + ++tick);
		var lists = 0;
		IReadOnlyCollection<(int Pid, int Parent)>? List()
		{
			if (++lists == 1) {
				// the first list names child 11 and child 13; right after it 11 ends and a stranger gets its number - and the
				// launcher ends too, so a second list is made
				world[11] = Clock();
				world.Remove(10);
				return [(10, 1), (11, 10), (13, 10)];
			}
			// the second list names child 12 (and the stranger under 11 with its own parent); right after it 12 ends and
			// another stranger gets its number
			world[12] = Clock();
			return [(11, 99), (12, 10), (13, 10)];
		}
		set.Sweep(List, Clock);
		Equal(2, lists, "a parent that has ended is looked for once more, in a list read fresh");
		Equal("13", string.Join(",", set.Owned().Order()), "a number that changed hands right after a list was taken is nobody's child; the child that had started before the clock was read is the run's");
		// Windows would not give its list: nothing is learned from that look, and nothing forgotten
		set.Sweep(() => null, Clock);
		Equal("13", string.Join(",", set.Owned().Order()), "a look Windows would not answer changes nothing");
		// The clock has ticks: both readings of one look can fall in the tick a child started in. That child is not taken
		// at that look - and its ended parent is NOT retired over it, so the next look, with a later reading, finds it.
		var tickWorld = new Dictionary<int, DateTime?> { [20] = t, [21] = t.AddSeconds(30) };
		var tickSet = new StartedSet(p => tickWorld.GetValueOrDefault(p), Keep);
		tickSet.Add(20);
		tickWorld.Remove(20);
		var sameTick = t.AddSeconds(30);
		tickSet.Sweep(() => [(21, 20)], () => sameTick);
		Equal("", string.Join(",", tickSet.Owned().Order()), "a child that started in the very tick of the reading is not taken yet");
		Equal(1, tickSet.Held, "and its ended parent is still held open for it");
		tickSet.Sweep(() => [(21, 20)], () => sameTick.AddSeconds(3));
		Equal("21", string.Join(",", tickSet.Owned().Order()), "its parent was kept for it: the next look, a tick later, puts it on record");
		Equal(1, tickSet.Held, "the parent's hold is given up once its children were looked for the last time; the child is held in its place");
		tickWorld.Remove(21);
		tickSet.Sweep(() => [], () => sameTick.AddSeconds(6));
		Equal(0, tickSet.Held, "and the child's when it has ended too: nothing is held for a record that is done");
		Check(holds.Count > 0 && holds.Count(h => !h.GivenUp) == set.Held, "every hold that is no longer on record was given up");
		set.Release();
		Check(set.Held == 0 && holds.All(h => h.GivenUp), "and the rest when the run is over");

		// The number that changes hands twice between two looks: parent 30 starts child 31 in
		// the very tick of a look and ends, so it is kept for the next look; before that look a stranger gets the number 30,
		// starts 32 and ends. Nothing is left of the stranger - only 32, with "30" as its parent.
		void TwiceBetweenLooks(StartedSet a_set, Dictionary<int, DateTime?> a_world)
		{
			a_set.Add(30);
			a_set.Sweep(() => [(30, 1)], () => t.AddSeconds(28));
			a_world[31] = t.AddSeconds(30);
			a_world.Remove(30);
			a_set.Sweep(() => [(31, 30)], () => t.AddSeconds(30));
			a_world[32] = t.AddSeconds(32);
			a_set.Sweep(() => [(31, 30), (32, 30)], () => t.AddSeconds(35));
		}
		// not held open (its hold could not be taken): a child that started after it was last seen alive is nobody's - the
		// stranger's 32 is never the run's, and 31 is given up with it rather than guessed at
		var loose = new Dictionary<int, DateTime?> { [30] = t };
		var looseSet = new StartedSet(p => loose.GetValueOrDefault(p), (_, _) => null);
		TwiceBetweenLooks(looseSet, loose);
		Equal("", string.Join(",", looseSet.Owned().Order()), "a number that may have changed hands since its process was last seen alive brings no child onto the record");
		// seen alive at a look whose own tick its child started in: that child was not taken then, and is certainly its own
		// at the next look, held or not (it had started by the time its parent was last seen alive)
		var late = new Dictionary<int, DateTime?> { [40] = t, [41] = t.AddSeconds(10) };
		var lateSet = new StartedSet(p => late.GetValueOrDefault(p), (_, _) => null);
		lateSet.Add(40);
		lateSet.Sweep(() => [(40, 1), (41, 40)], () => t.AddSeconds(10));
		Equal("40", string.Join(",", lateSet.Owned().Order()), "(at the look whose tick the child started in, only the parent itself is on record)");
		late.Remove(40);
		lateSet.Sweep(() => [(41, 40)], () => t.AddSeconds(13));
		Equal("41", string.Join(",", lateSet.Owned().Order()), "a child that had started by the time its parent was last seen alive is the run's, hold or no hold");
		// held open: Windows gives the number 30 to nobody else, so the stranger cannot have had it - and the child that
		// started in the tick of the look is found at the next one, as before
		var tight = new Dictionary<int, DateTime?> { [30] = t };
		var tightSet = new StartedSet(p => tight.GetValueOrDefault(p), Keep);
		tightSet.Add(30);
		tightSet.Sweep(() => [(30, 1)], () => t.AddSeconds(28));
		tight[31] = t.AddSeconds(30);
		tight.Remove(30);
		tightSet.Sweep(() => [(31, 30)], () => t.AddSeconds(30));
		tightSet.Sweep(() => [(31, 30)], () => t.AddSeconds(35));
		Equal("31", string.Join(",", tightSet.Owned().Order()), "held open, the ended parent's late child is still found");
		// for real: a process held open keeps its number after it has ended, and reads as gone all the same
		using (var held = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "PING.EXE"), "-n 30 127.0.0.1") { UseShellExecute = false, CreateNoWindow = true })!) {
			using var endHeld = new StandIn(held);
			var heldAt = Procs.StartTime(held.Id) ?? throw new InvalidOperationException("the stand-in's start time could not be read");
			Check(Procs.Pin(held.Id, heldAt.AddSeconds(-90)) == null, "a process that started at another time is not the one to hold");
			using var pin = Procs.Pin(held.Id, heldAt);
			Check(pin != null, "the very process is held open");
			held.Kill();
			Check(held.WaitForExit(10000), "the held process has ended");
			Check(Procs.StartTime(held.Id) == null && !Procs.Alive(held.Id) && Procs.Image(held.Id) == "", "ended and still held, it reads as gone - never as a program that still runs");
			Check(!Procs.Snapshot().Any(r => r.Pid == held.Id), "and Windows lists nobody under its number while it is held");
		}
		Check(Procs.StartClock() <= DateTime.UtcNow.AddSeconds(1) && Procs.StartClock() > DateTime.UtcNow.AddMinutes(-1), "the clock process starts are stamped with is the PC's own");
		using (var self = Process.GetCurrentProcess()) {
			Check(self.StartTime.ToUniversalTime() < Procs.StartClock(), "and a process that runs started before a reading of it");
		}

		// for real: a launcher starts its program and ends (ping stands in for the program)
		using var f = new FakeMo2();
		f.WriteSetup(("landscapefixer", []));
		var ctx = StepContext(f, "landscapefixer");
		using var log = ctx.Log;
		// (Wine's "start" is a program of its own, a third one between the two: there the launcher starts it plainly and is ended)
		using var start = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"), OnWine() ? "/d /c ping -n 900 127.0.0.1 >nul" : "/d /c start \"\" /b ping -n 900 127.0.0.1 >nul & ping -n 3 127.0.0.1 >nul") { UseShellExecute = false, CreateNoWindow = true })!;
		ctx.Control.Started.Add(start.Id);
		var mine = new List<int>();
		try {
			Check(ctx.Control.Started.StartedImage("CMD.EXE") && !ctx.Control.Started.StartedImage("ping.exe"),
				"the names of what the run started itself are kept: a child under another name is something a tool opened, which a Stop never ends");
			if (OnWine()) {
				Thread.Sleep(2000);
				start.Kill();
			}
			Check(start.WaitForExit(300_000), "the launcher has ended");
			Equal(0, ctx.Control.Started.Live().Count, "nothing the run started itself is left");
			mine = StepKit.StartedRunning(ctx.Control, "PING.EXE");
			Equal(1, mine.Count, "the program it started is still the run's own, found at the first look after the launcher ended");
			Check(ctx.Control.Started.Owned().Contains(mine.FirstOrDefault()), "and on record as that");
		} finally {
			// whatever became of the checks: nothing this test started is left running
			ctx.Control.Started.Sweep();
			ctx.Control.Started.Owned().ForEach(EndTree);
		}
		ctx.Control.Started.Sweep();
		Check(!ctx.Control.Started.Owned().Contains(mine.FirstOrDefault()), "once it has ended it is no longer on record");

		// a number that changed hands: a program is ended only as the very process on record - its number AND its start time
		using var bystander = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "PING.EXE"), "-n 30 127.0.0.1") { UseShellExecute = false, CreateNoWindow = true })!;
		using var endBystander = new StandIn(bystander);
		var began = Procs.StartTime(bystander.Id) ?? throw new InvalidOperationException("the stand-in's start time could not be read");
		Check(!Procs.KillTree(bystander.Id, began.AddSeconds(-90)) && !bystander.HasExited, "a process that has the number of one on record but started at another time is never ended as that one");
		Check(Procs.KillTree(bystander.Id, began) && bystander.WaitForExit(5000), "the very process on record is");

		// ... and ended ALONE: what it started keeps running (the game ended over a box it cannot have answered takes nothing
		// under it with it that the run has no record of)
		using var parent = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"), "/d /c \"ping -n 900 127.0.0.1 >nul\"") { UseShellExecute = false, CreateNoWindow = true })!;
		using var endParent = new StandIn(parent);
		var parentBegan = Procs.StartTime(parent.Id) ?? throw new InvalidOperationException("the stand-in's start time could not be read");
		var child = 0;
		for (var w = Stopwatch.StartNew(); w.Elapsed < TimeSpan.FromMinutes(5) && child == 0;) {
			child = Procs.Tree(parent.Id).FirstOrDefault(p => p != parent.Id && Procs.Image(p).Equals("PING.EXE", StringComparison.OrdinalIgnoreCase));
			if (child == 0) {
				Thread.Sleep(50);
			}
		}
		Check(child != 0, "(the stand-in started its child)");
		var childBegan = Procs.StartTime(child) ?? throw new InvalidOperationException("the child's start time could not be read");
		try {
			Check(!Procs.KillOnly(parent.Id, parentBegan.AddSeconds(-90)) && !parent.HasExited, "ended alone: never under a number that is another process's by now");
			Check(Procs.KillOnly(parent.Id, parentBegan) && parent.WaitForExit(5000), "the very process on record is ended");
			// (said in full when it fails: once, in the whole suite on a PC loaded by two builds and a game, the child read as gone)
			var childNow = Procs.StartTime(child);
			string How()
			{
				try {
					using var c = Process.GetProcessById(child);
					return c.HasExited ? $"ended with exit code {c.ExitCode} at {c.ExitTime:HH:mm:ss.fff}" : $"running, started {c.StartTime.ToUniversalTime():HH:mm:ss.fff}";
				} catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) {
					return "not there: " + e.Message;
				}
			}
			Check(childNow == childBegan, $"and what it started is still running (it started {childBegan:HH:mm:ss.fff}; now {childNow?.ToString("HH:mm:ss.fff") ?? "no start time"}, {How()})");
		} finally {
			Procs.KillTree(child, childBegan);
		}
	}

	// the leak guard's tree: every process held from the moment it is listed, each with the start time read through its hold;
	// a process that ended while held keeps its number (nobody else can take it), and the guard's end by number and start time
	// ends that tree only
	static void T_AHeldTreeKeepsEachProcessItsOwn()
	{
		using var parent = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"), "/d /c \"ping -n 900 127.0.0.1 >nul\"") { UseShellExecute = false, CreateNoWindow = true })!;
		using var endParent = new StandIn(parent);
		List<(int Pid, DateTime Started, IDisposable Hold)> tree = [];
		bool HasPing() => tree.Any(t => Procs.Image(t.Pid).Equals("PING.EXE", StringComparison.OrdinalIgnoreCase));
		for (var w = Stopwatch.StartNew(); w.Elapsed < TimeSpan.FromMinutes(5) && !HasPing();) {
			foreach (var (_, _, hold) in tree) {
				hold.Dispose();
			}
			tree = Procs.HeldTree(parent.Id);
			if (!HasPing()) {
				Thread.Sleep(50);
			}
		}
		try {
			Check(HasPing(), "the stand-in and the program it started are both held");
			Check(tree[0].Pid == parent.Id && tree[0].Started == parent.StartTime.ToUniversalTime(), "the root first, with its own start time");
			var child = tree.First(t => Procs.Image(t.Pid).Equals("PING.EXE", StringComparison.OrdinalIgnoreCase));
			Check(child.Started == Procs.StartTime(child.Pid), "its child, with the start time Windows gives it");
			Check(tree.Skip(1).All(t => t.Started >= tree[0].Started), "every child started after its parent");
			foreach (var (pid, at, _) in tree.AsEnumerable().Reverse()) {
				Procs.KillTree(pid, at);
			}
			Check(parent.WaitForExit(5000), "ended through its number and start time, children first");
			Check(Procs.StartTime(child.Pid) == null, "the child too - and, held, its number is still nobody else's");
		} finally {
			foreach (var (_, _, hold) in tree) {
				hold.Dispose();
			}
		}
		Equal(0, Procs.HeldTree(parent.Id).Count, "a tree whose root has ended holds nothing");
	}

	// A program ended with all it started is gone, not only told to go: on a full PC a child that gets next to no processor is still there
	// seconds later
	static void T_WhatIsEndedIsGoneWithAllItStarted()
	{
		static Process Start(string a_line) => Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"), $"/d /c \"{a_line}\"") { UseShellExecute = false, CreateNoWindow = true })!;
		using var parent = Start("ping -n 900 127.0.0.1 >nul");
		using var endParent = new StandIn(parent);
		var pid = 0;
		for (var w = Stopwatch.StartNew(); w.Elapsed < TimeSpan.FromMinutes(5) && pid == 0; Thread.Sleep(50)) {
			pid = Procs.Tree(parent.Id).FirstOrDefault(p => p != parent.Id && Procs.Image(p).Equals("PING.EXE", StringComparison.OrdinalIgnoreCase));
		}
		Check(pid != 0, "(the stand-in started its child)");
		using var child = Process.GetProcessById(pid);
		using var busy = Start("for /l %i in (0,0,1) do @rem");
		using var endBusy = new StandIn(busy);
		// (the two on one core, where the busy one goes first)
		child.ProcessorAffinity = busy.ProcessorAffinity = 1;
		(busy.PriorityClass, child.PriorityClass) = (ProcessPriorityClass.BelowNormal, ProcessPriorityClass.Idle);
		// (Windows alone decides when a program that gets no processor is let go of: after eight seconds the busy one makes room)
		using var room = new Timer(_ => busy.PriorityClass = ProcessPriorityClass.Idle, null, 8000, Timeout.Infinite);
		Procs.End(parent);
		Check(!Procs.Alive(pid), "the child is gone too");
		Check(!busy.HasExited, "(and a program beside them goes on)");
	}

	// what a run's backup holds is never written over: not by a put-back that is tried again, not by a second failed step
	static void T_NothingInARunsBackupIsWrittenOver()
	{
		using var f = new FakeMo2();
		f.WriteSetup(("landscapefixer", []));
		var ctx = StepContext(f, "landscapefixer");
		using var log = ctx.Log;
		var mod = Path.Combine(f.Mods, "Output A");
		// a step parked the mod and half wrote its new output; an earlier try of this put-back kept a file of the same name
		StepKit.ParkMod(ctx, "landscapefixer", "Output A");
		File.WriteAllText(Path.Combine(mod, "half.esp"), "this try's");
		var kept = Path.Combine(ctx.BackupFolder, "unfinished", "Output A");
		Directory.CreateDirectory(kept);
		File.WriteAllText(Path.Combine(kept, "half.esp"), "kept by an earlier try");
		Equal(0, Runner.PutBackParked(ctx, "landscapefixer").Count, "the put-back");
		Equal("kept by an earlier try", File.ReadAllText(Path.Combine(kept, "half.esp")), "what an earlier try kept in the backup is not written over");
		Equal("this try's", File.ReadAllText(Path.Combine(kept + " 2", "half.esp")), "this try's goes into a folder of its own");
		Check(File.Exists(Path.Combine(mod, "OutA.esp")), "and the old output is back in its mod");
		var free = Path.Combine(f.Root, "free");
		Directory.CreateDirectory(free);
		var name = Path.Combine(free, "tool.log");
		Equal(name, Files.FreeFile(name), "a file name that is free is kept");
		File.WriteAllText(name, "1");
		Equal(Path.Combine(free, "tool (2).log"), Files.FreeFile(name), "one that is taken gets a number");
		File.WriteAllText(Path.Combine(free, "tool (2).log"), "2");
		Equal(Path.Combine(free, "tool (3).log"), Files.FreeFile(name), "and the next one the next");

		// three files of one name kept, the first taken out of the record again: each copy stays its own file's
		var kept1 = Path.Combine(f.Root, "one", "settings.ini");
		var kept2 = Path.Combine(f.Root, "two", "settings.ini");
		var kept3 = Path.Combine(f.Root, "three", "settings.ini");
		foreach (var (path, text) in new[] { (kept1, "one"), (kept2, "two"), (kept3, "three") }) {
			Directory.CreateDirectory(Path.GetDirectoryName(path)!);
			File.WriteAllText(path, text);
		}
		StepKit.KeepFile(ctx, kept1);
		StepKit.KeepFile(ctx, kept2);
		StepKit.Forget(ctx, kept1);
		StepKit.KeepFile(ctx, kept3);
		var copies = ctx.Journal.Kept.Where(k => k.Path == kept2 || k.Path == kept3).Select(k => k.Backup!).ToList();
		Check(copies.Count == 2 && copies.Distinct(StringComparer.OrdinalIgnoreCase).Count() == 2, "two kept files of one name have a copy each, also after a record was taken out: " + string.Join(" | ", copies));
		File.WriteAllText(kept2, "changed");
		File.WriteAllText(kept3, "changed");
		Equal(0, StepKit.PutFilesBack(ctx).Count, "both go back");
		Check(File.ReadAllText(kept2) == "two" && File.ReadAllText(kept3) == "three", "each to its own old bytes");

		// a finished part of a step: built, and its old output kept out, in ONE write of the record
		StepKit.ParkMod(ctx, "landscapefixer", "Output B");
		ctx.Journal.Built.Clear();
		ctx.Journal.Save();
		ctx.Finished("Output B");
		var onDisk = Journal.Load(ctx.Journal.Folder);
		Check(onDisk.Built.Contains("Output B") && onDisk.Parked.Any(p => p.Mod == "Output B" && p.Replaced), "on record as built and as replaced together");

		// an add-on's program held from the look at its bytes until it runs: read and hashed under the hold, never replaced
		var program = Path.Combine(f.Root, "addon tool.exe");
		File.WriteAllText(program, "the program the player allowed");
		using (AddOns.Hold(program)) {
			Equal("the program the player allowed", File.ReadAllText(program), "it can still be read while it is held");
			Throws<IOException>(() => File.WriteAllText(program, "another program"), "nothing writes over it while it is held");
			Throws<IOException>(() => File.Move(program, program + ".old"), "nor moves it away");
		}
		File.WriteAllText(program, "an update");
		Equal("an update", File.ReadAllText(program), "and it is free again afterwards");
		Throws<StepFailedException>(() => AddOns.Hold(Path.Combine(f.Root, "no such tool.exe")), "a program that is not there says so");

		// Mod Organizer is never closed under Faster Archives' own program: it would end a repack half way
		var mo2 = Mo2Instance.Load(f.Exe, f.Instance);
		var busyWait = Mo2Control.BusyWait;
		Mo2Control.BusyWait = TimeSpan.FromSeconds(1);
		try {
			var c = new Mo2Control(mo2, "Test", RunLog.Null) { RunningProbe = () => true, ForeignProbe = () => [], RepackProbe = () => [4242] };
			try {
				c.Close();
				Check(false, "Mod Organizer was closed under a repack");
			} catch (Mo2BusyException e) {
				Check(e.Message.Contains("Faster Archives", StringComparison.Ordinal), "the reason is named: " + e.Message);
			}
			// ... nor when Windows would not list the running programs: that is no answer, least of all "no repack runs"
			var blind = new Mo2Control(mo2, "Test", RunLog.Null) { RunningProbe = () => true, ForeignProbe = () => [], RepackProbe = () => null };
			try {
				blind.Close();
				Check(false, "Mod Organizer was closed on a process list Windows would not give");
			} catch (Mo2BusyException e) {
				Check(e.Message.Contains("would not list the running programs", StringComparison.Ordinal), "the reason is named: " + e.Message);
			}
			var real = new Mo2Control(mo2, "Test", RunLog.Null);
			Check(real.Repackers() != null, "the look for a repack, read off Windows, is an answer");
			Procs.FailLooks = 1;
			Check(real.Repackers() == null, "a look that failed is told apart from \"none runs\"");
			Check(real.Repackers() != null, "and read again once Windows answers");
			Procs.FailLooks = 1;
			_ = real.ForeignChildren(false);
			Check(real.ForeignBlind, "the look for the player's own programs under Mod Organizer says when Windows would not answer it");
			_ = real.ForeignChildren(false);
			Check(!real.ForeignBlind, "and when it did");
		} finally {
			Mo2Control.BusyWait = busyWait;
			Procs.FailLooks = 0;
		}
	}

	// the command line's live copy of the log is written by a thread of its own: output nobody reads never holds the run
	static void T_TheLiveLogNeverHoldsTheRun()
	{
		using var f = new FakeMo2();
		var got = new List<string>();
		using (var log = new RunLog(Path.Combine(f.Data, "echo log"))) {
			log.EchoTo(l => {
				lock (got) {
					got.Add(l);
				}
			});
			for (var i = 0; i < 50; ++i) {
				log.Say("line " + i);
			}
		}
		Check(got.Count == 50 && got[0].EndsWith("line 0", StringComparison.Ordinal) && got[49].EndsWith("line 49", StringComparison.Ordinal), $"every line reaches the command line, in order, before the run's end returns ({got.Count})");
		// whatever the reader of the live copy throws stays on its thread - out of memory too: left to leave it, it would end
		// the whole program before the profile is put back (this test would not get past the next lines)
		var reached = 0;
		using (var log = new RunLog(Path.Combine(f.Data, "echo log 3"))) {
			log.EchoTo(_ => {
				Interlocked.Increment(ref reached);
				throw new OutOfMemoryException("no memory for the live copy");
			});
			for (var i = 0; i < 20; ++i) {
				log.Say("line " + i);
			}
		}
		Check(reached >= 1, "the live copy was handed a line");
		Equal(20, File.ReadAllLines(Path.Combine(f.Data, "echo log 3", "log.txt")).Length, "the run's own log has every line, and the program lives on");
		var wait = RunLog.EchoWait;
		RunLog.EchoWait = TimeSpan.FromMilliseconds(300);
		using var stuck = new ManualResetEventSlim(false);
		try {
			var took = Stopwatch.StartNew();
			using (var log = new RunLog(Path.Combine(f.Data, "echo log 2"))) {
				log.EchoTo(_ => stuck.Wait(TimeSpan.FromMinutes(5)));
				for (var i = 0; i < 2500; ++i) {
					log.Say("line " + i);
				}
			}
			Check(InTime(took.Elapsed, TimeSpan.FromSeconds(30)), "2500 lines written and the log closed while nothing reads the output: " + took.Elapsed);
			Equal(2500, File.ReadAllLines(Path.Combine(f.Data, "echo log 2", "log.txt")).Length, "and the log file has every line");
		} finally {
			stuck.Set();
			RunLog.EchoWait = wait;
		}
	}

	// ------------------------------------------------------------------ what MO2 changed
	static void T_Mo2ChangesReadThePaneTopDown()
	{
		Equal("B+ A-", string.Join(' ', Mo2Changes.Pane(["-A", "+B", "+A"]).Select(m => m.Name + (m.On ? "+" : "-"))), "a mod listed twice: where the file names it first, as Mod Organizer reads it");
		// the file lists the pane bottom-up: a separator sits AFTER its mods; "*" lines are MO2's own, not mods
		var pane = Mo2Changes.Pane(["# generated", "+Mod C", "-Mod B", "+Utilities_separator", "*DLC: Dawnguard", "+Mod A", "-Other_separator", "+Top Mod", ""]);
		Equal("Top Mod|-|Mod A|Other|Mod B|Utilities|Mod C|Utilities", string.Join("|", pane.SelectMany(m => new[] { m.Name, m.Section == "" ? "-" : m.Section })), "top-down, each under its separator");
		Check(pane.Single(m => m.Name == "Mod B").On == false && pane.Single(m => m.Name == "Mod C").On, "ticks read");
		Check(pane.All(m => !m.Name.StartsWith("DLC", StringComparison.Ordinal) && !m.Name.EndsWith("_separator", StringComparison.Ordinal)), "no base game, no separator");
	}

	static void T_Mo2ChangesNameEveryKindOfChange()
	{
		Mo2Changes.PaneMod M(string a_n, bool a_on, string a_s) => new(a_n, a_on, a_s);
		var before = new List<Mo2Changes.PaneMod> { M("A", true, "S1"), M("B", true, "S1"), M("C", true, "S1"), M("D", false, "S1"), M("G", true, "S2") };
		var now = new List<Mo2Changes.PaneMod> { M("B", true, "S1"), M("A", true, "S1"), M("C", false, "S1"), M("D", false, "Other"), M("F", true, "") };
		var got = Mo2Changes.Compare(before, now);
		Check(got.Contains(("F", "added (ticked, under no section)")), "added: " + string.Join("; ", got));
		Check(got.Contains(("G", "removed (was under S2)")), "removed");
		Check(got.Contains(("C", "unticked")), "unticked");
		Equal(1, got.Count(r => r.What.StartsWith("moved within", StringComparison.Ordinal)), "two mods swapped = ONE moved");
		Check(!got.Any(r => r.Mod == "D" && r.What.StartsWith("moved", StringComparison.Ordinal)), "D kept its place: a new section is not a move");
		// a separator moved past mods: their section changes, their place does not - no row
		Equal(0, Mo2Changes.Compare([M("A", true, "S1"), M("B", true, "S1")], [M("A", true, "S0"), M("B", true, "S0")]).Count, "a separator's move is no mod's move");
		// one mod taken from the top to the bottom: only it moved, into its new section
		var moved = Mo2Changes.Compare([M("A", false, "S1"), M("B", true, "S1"), M("C", true, "S1")], [M("B", true, "S1"), M("C", true, "S1"), M("A", false, "Other")]);
		Equal("A: moved from S1 to Other", string.Join("; ", moved.Select(r => $"{r.Mod}: {r.What}")), "one move, both sections named");
		// names as Windows sees folders: a new spelling is the same mod
		Equal(0, Mo2Changes.Compare([M("PG Patch", true, "S")], [M("PG patch", true, "S")]).Count, "same mod, other case");
	}

	static void T_Mo2ChangesRecordGroupAndHide()
	{
		using var f = new FakeMo2();
		var mo2 = Mo2Instance.Load(f.Exe, f.Instance);
		var second = Path.Combine(f.Instance, "profiles", "Second");
		Directory.CreateDirectory(second);
		File.Copy(Path.Combine(f.ProfileDir, "modlist.txt"), Path.Combine(second, "modlist.txt"));
		Equal(0, Mo2Changes.Record(mo2, f.Data, Mo2Changes.Outside).Count, "the first look only starts watching");
		var dir = Mo2Changes.Dir(f.Data, mo2);
		Check(Mo2Changes.WatchedSince(dir) != null && !Path.GetFileName(dir).Contains('_', StringComparison.Ordinal), "watched, its folder named without underscores");
		// the same change in both profiles, a change in one, a mod added to MO2, a test mod
		foreach (var p in new[] { f.ProfileDir, second }) {
			var file = Path.Combine(p, "modlist.txt");
			File.WriteAllText(file, File.ReadAllText(file).Replace("+Base Mod", "-Base Mod", StringComparison.Ordinal));
		}
		File.WriteAllText(Path.Combine(second, "modlist.txt"), File.ReadAllText(Path.Combine(second, "modlist.txt")).Replace("+Replaced", "-Replaced", StringComparison.Ordinal));
		f.Mod("Fresh Mod");
		f.Mod("TEST Something");
		var rows = Mo2Changes.Record(mo2, f.Data, Mo2Changes.Outside);
		Check(rows.Any(r => r.Mod == "Base Mod" && r.What == "unticked" && r.Profiles.SequenceEqual(["Second", "Test"])), "one row for both profiles: " + string.Join("; ", rows.Select(r => $"{r.Mod} {r.What} [{string.Join(",", r.Profiles)}]")));
		Check(rows.Any(r => r.Mod == "Replaced" && r.What == "unticked" && r.Profiles.SequenceEqual(["Second"])), "a change in one profile names it alone");
		Check(rows.Any(r => r.Mod == "Fresh Mod" && r.What == "added to Mod Organizer" && r.Profiles.Count == 0), "a mod added to MO2");
		Equal(0, Mo2Changes.Record(mo2, f.Data, Mo2Changes.Outside).Count, "nothing new on the next look");
		var kept = Mo2Changes.Read(dir);
		Equal(rows.Count, kept.Count, "every row kept on disk");
		Check(kept.All(r => r.Who == Mo2Changes.Outside), "and whose");
		// the view: a profile left out comes off each row (a row with none left goes), a mod name left out goes
		var shown = Mo2Changes.Shown(kept, ["Second"], ["TEST "]);
		Check(shown.Any(r => r.Mod == "Base Mod" && r.Profiles.SequenceEqual(["Test"])), "Second taken off the shared row");
		Check(!shown.Any(r => r.Mod == "Replaced"), "a row only of Second dropped");
		Check(!shown.Any(r => r.Mod.StartsWith("TEST", StringComparison.Ordinal)) && shown.Any(r => r.Mod == "Fresh Mod"), "test mods left out, Mod Organizer's rows kept");
		// a profile's own row is never dropped by a mod-name filter (only by the profiles left out)
		var p3 = Path.Combine(f.Instance, "profiles", "TEST Profile");
		Directory.CreateDirectory(p3);
		File.Copy(Path.Combine(f.ProfileDir, "modlist.txt"), Path.Combine(p3, "modlist.txt"));
		var added = Mo2Changes.Record(mo2, f.Data, Mo2Changes.Outside);
		Check(Mo2Changes.Shown(added, [], ["TEST "]).Any(r => r.What == "profile added" && r.Mod == "TEST Profile"), "a profile named like a hidden mod still shows");
		Directory.Delete(p3, true);
		Check(Mo2Changes.Record(mo2, f.Data, Mo2Changes.Outside).Single() is { What: "profile removed", Mod: "TEST Profile" }, "and its going");
		// one mod spelt two ways in two profiles is ONE row
		File.WriteAllText(Path.Combine(f.ProfileDir, "modlist.txt"), File.ReadAllText(Path.Combine(f.ProfileDir, "modlist.txt")).Replace("+Master Mod", "-Master Mod", StringComparison.Ordinal));
		File.WriteAllText(Path.Combine(second, "modlist.txt"), File.ReadAllText(Path.Combine(second, "modlist.txt")).Replace("+Master Mod", "-master mod", StringComparison.Ordinal));
		var cased = Mo2Changes.Record(mo2, f.Data, Mo2Changes.Outside);
		Equal(1, cased.Count(r => r.What == "unticked" && r.Mod.Equals("Master Mod", StringComparison.OrdinalIgnoreCase)), "one row for both spellings: " + string.Join("; ", cased.Select(r => $"{r.Mod} {r.What} [{string.Join(",", r.Profiles)}]")));
		// a mod list read half-written (empty here) or missing for a known profile: no look at all, nothing written
		var lookBytes = File.ReadAllBytes(Path.Combine(dir, "last look.json"));
		var rowsBytes = File.ReadAllBytes(Path.Combine(dir, "changes.json"));
		var secondList = Path.Combine(second, "modlist.txt");
		var keepList = File.ReadAllBytes(secondList);
		File.WriteAllBytes(secondList, []);
		Throws<IOException>(() => Mo2Changes.Record(mo2, f.Data, Mo2Changes.Outside), "an empty mod list is not a look");
		File.Delete(secondList);
		Throws<IOException>(() => Mo2Changes.Record(mo2, f.Data, Mo2Changes.Outside), "a known profile's missing mod list is not a removed profile");
		Check(File.ReadAllBytes(Path.Combine(dir, "last look.json")).AsSpan().SequenceEqual(lookBytes) && File.ReadAllBytes(Path.Combine(dir, "changes.json")).AsSpan().SequenceEqual(rowsBytes), "nothing written by a look that did not read");
		File.WriteAllBytes(secondList, keepList);
		// a look stopped between its rows and its own file: finished next time, its rows kept once
		File.WriteAllText(f.ProfileDir + "\\modlist.txt", File.ReadAllText(f.ProfileDir + "\\modlist.txt").Replace("+Output A", "-Output A", StringComparison.Ordinal));
		var lastLook = File.ReadAllBytes(Path.Combine(dir, "last look.json"));
		var once = Mo2Changes.Record(mo2, f.Data, Mo2Changes.Outside);
		Check(once.Any(r => r.Mod == "Output A"), "the change seen");
		File.Copy(Path.Combine(dir, "last look.json"), Path.Combine(dir, "next look.json"));
		File.WriteAllBytes(Path.Combine(dir, "last look.json"), lastLook);
		var total = Mo2Changes.Read(dir).Count;
		Equal(0, Mo2Changes.Record(mo2, f.Data, Mo2Changes.Outside).Count, "the stopped look finished, not seen again");
		Equal(total, Mo2Changes.Read(dir).Count, "no row kept twice");
		Check(!File.Exists(Path.Combine(dir, "next look.json")), "the next look became the last one");
		// stopped before its rows were kept (no row carries its time): dropped, and the change it saw is found again
		File.WriteAllText(f.ProfileDir + "\\modlist.txt", File.ReadAllText(f.ProfileDir + "\\modlist.txt").Replace("+Output B", "-Output B", StringComparison.Ordinal));
		var unkept = JsonNode.Parse(File.ReadAllText(Path.Combine(dir, "last look.json")))!.AsObject();
		unkept["taken"] = "2001-01-01T00:00:00.0000000";
		foreach (var m in unkept["profiles"]!["Test"]!.AsArray().OfType<JsonArray>().Where(m => m[0]!.ToString() == "Output B")) {
			m[1] = false;
		}
		File.WriteAllText(Path.Combine(dir, "next look.json"), unkept.ToJsonString());
		Check(Mo2Changes.Record(mo2, f.Data, Mo2Changes.Outside).Any(r => r.Mod == "Output B" && r.What == "unticked"), "a look whose rows were never kept is dropped: the change is found");
		// a damaged history is never written over: set aside whole, and a new one starts
		var history = Path.Combine(dir, "changes.json");
		File.WriteAllText(history, "[ { not json");
		File.WriteAllText(f.ProfileDir + "\\modlist.txt", File.ReadAllText(f.ProfileDir + "\\modlist.txt").Replace("-Base Mod", "+Base Mod", StringComparison.Ordinal));
		Check(Mo2Changes.Record(mo2, f.Data, Mo2Changes.Outside).Count > 0, "(a change to keep)");
		var aside = Directory.GetFiles(dir, "changes unreadable *.json");
		Check(aside.Length == 1 && File.ReadAllText(aside[0]) == "[ { not json", "the damaged history kept as it was, beside the new one");
		Check(Mo2Changes.Read(dir).Count > 0, "the new history reads");
		// a damaged last look starts the watch again - never a failure
		var keptNow = Mo2Changes.Read(dir).Count;
		File.WriteAllText(Path.Combine(dir, "last look.json"), "{ not json");
		Equal(0, Mo2Changes.Record(mo2, f.Data, Mo2Changes.Outside).Count, "a damaged look starts over");
		Equal(keptNow, Mo2Changes.Read(dir).Count, "the rows already kept stay");
	}

	// "Look now" and the command line's --look hold the run lock from their check to their end: never beside a run
	static void T_OutsideLookNeverBesideARun()
	{
		using var f = new FakeMo2();
		var mo2 = Mo2Instance.Load(f.Exe, f.Instance);
		using var taken = new ManualResetEventSlim();
		using var release = new ManualResetEventSlim();
		var t = new Thread(() => {
			using var hold = Runner.HoldIfFree();
			taken.Set();
			release.Wait();
		});
		t.Start();
		taken.Wait();
		try {
			Equal<int?>(null, Mo2Changes.RecordOutside(mo2, f.Data), "no look while a run holds the lock");
			Check(!Directory.Exists(Mo2Changes.Dir(f.Data, mo2)) || Directory.GetFiles(Mo2Changes.Dir(f.Data, mo2)).Length == 0, "nothing written");
		} finally {
			release.Set();
			t.Join();
		}
		Equal<int?>(0, Mo2Changes.RecordOutside(mo2, f.Data), "free again: the look is taken");
	}

	static void T_RunNotesWhatItChangedApartFromWhatWasChangedOutside()
	{
		using var f = new FakeMo2();
		var mo2 = Mo2Instance.Load(f.Exe, f.Instance);
		Mo2Changes.Record(mo2, f.Data, Mo2Changes.Outside);
		// the player unticks a mod in MO2, then a run makes a new output mod
		var list = Path.Combine(f.ProfileDir, "modlist.txt");
		File.WriteAllText(list, File.ReadAllText(list).Replace("+Base Mod", "-Base Mod", StringComparison.Ordinal));
		StepRegistry.Replace(new FakeStep("landscapefixer", (ctx, s) => WriteOutput(ctx, "landscapefixer", "New Output", "New.esp")));
		f.WriteSetup(("landscapefixer", new JsonObject { ["output_mod"] = "New Output" }));
		var r = Runner.Run(new RunRequest(f.SetupFile, f.Data));
		Equal(RunState.Finished, r.State, "finished: " + r.Verdict);
		var rows = Mo2Changes.Read(Mo2Changes.Dir(f.Data, mo2));
		var text = string.Join("; ", rows.Select(x => $"{x.Mod} {x.What} ({x.Who})"));
		Check(rows.Any(x => x.Mod == "Base Mod" && x.What == "unticked" && x.Who == Mo2Changes.Outside), "the player's change, as made outside the runner: " + text);
		Check(rows.Any(x => x.Mod == "New Output" && x.What == "added to Mod Organizer" && x.Who.StartsWith("the run of", StringComparison.Ordinal)), "the run's new mod, as the run's: " + text);
		Check(rows.Any(x => x.Mod == "New Output" && x.What.StartsWith("added (ticked", StringComparison.Ordinal) && x.Who.StartsWith("the run of", StringComparison.Ordinal)), "ticked in the profile by the run: " + text);
		Check(!rows.Any(x => x.Mod is "Output A" or "Output B"), "outputs switched off and back on during the run are no net change: " + text);

		// the setup's own before-run command changes MO2: the run's change, not one made outside it
		var changed = Path.Combine(f.Root, "modlist changed.txt");
		File.WriteAllText(changed, File.ReadAllText(list).Replace("+Master Mod", "-Master Mod", StringComparison.Ordinal));
		var s = Setup.Load(f.SetupFile);
		s.Root["beforeRun"] = new JsonArray($"copy /y \"{changed}\" \"{list}\" >nul");
		s.Save();
		r = Runner.Run(new RunRequest(f.SetupFile, f.Data));
		Equal(RunState.Finished, r.State, "finished: " + r.Verdict);
		rows = Mo2Changes.Read(Mo2Changes.Dir(f.Data, mo2));
		text = string.Join("; ", rows.Select(x => $"{x.Mod} {x.What} ({x.Who})"));
		Check(rows.Any(x => x.Mod == "Master Mod" && x.What == "unticked" && x.Who.StartsWith("the run of", StringComparison.Ordinal)), "the before-run command's change is the run's: " + text);
		Check(!rows.Any(x => x.Mod == "Master Mod" && x.Who == Mo2Changes.Outside), "never as made outside the runner: " + text);
	}

	// a run cut off whose setup is gone since: the profile is put back all the same - the run's record names its Mod Organizer and
	// its profile - so no start is refused for a put-back that could never be made
	static void T_AProfileIsPutBackWithoutItsSetup()
	{
		using var f = new FakeMo2();
		StepRegistry.Replace(new FakeStep("landscapefixer", (ctx, s) => {
			ctx.Journal.Pid = 999999;
			ctx.Journal.Save();
			throw new CrashForTest();
		}));
		f.WriteSetup(("landscapefixer", new JsonObject { ["output_mod"] = "Output A" }));
		var before = f.Text("modlist.txt");
		try {
			RunUntilCrash(f);
		} catch (CrashForTest) {
		}
		Check(f.Text("modlist.txt") != before, "the cut-off run left its output switched off");
		File.Delete(f.SetupFile);
		var r = Runner.Restore(Journal.Interrupted(Runner.RunsDir(f.Data))!);
		Equal(RunState.Restored, r.State, "put back without its setup: " + r.Verdict);
		Equal(before, f.Text("modlist.txt"), "the mod list is as it was before the run");
		Check(Journal.Interrupted(Runner.RunsDir(f.Data)) == null, "nothing is left to put back");
	}

	// a put-back after a crash: what changed before it (the cut-off run, the player since) is noted apart from the put-back's own
	static void T_PutBackNotesOnlyItsOwnChanges()
	{
		using var f = new FakeMo2();
		var mo2 = Mo2Instance.Load(f.Exe, f.Instance);
		Mo2Changes.Record(mo2, f.Data, Mo2Changes.Outside);
		StepRegistry.Replace(new FakeStep("landscapefixer", (ctx, s) => {
			ctx.Journal.Pid = 999999;
			ctx.Journal.Save();
			throw new CrashForTest();
		}));
		f.WriteSetup(("landscapefixer", new JsonObject { ["output_mod"] = "Output A" }));
		try {
			RunUntilCrash(f);
		} catch (CrashForTest) {
		}
		Equal(RunState.Restored, Runner.Restore(Journal.Interrupted(Runner.RunsDir(f.Data))!).State, "restored");
		var rows = Mo2Changes.Read(Mo2Changes.Dir(f.Data, mo2));
		var text = string.Join("; ", rows.Select(x => $"{x.Mod} {x.What} ({x.Who})"));
		Check(rows.Any(x => x.Mod == "Output A" && x.What == "unticked" && x.Who.StartsWith("seen before putting back", StringComparison.Ordinal)), "the cut-off run's change noted before the put-back: " + text);
		Check(rows.Any(x => x.Mod == "Output A" && x.What == "ticked" && x.Who.StartsWith("putting back", StringComparison.Ordinal)), "the put-back's own change: " + text);
		Check(!rows.Any(x => x.What == "unticked" && x.Who.StartsWith("putting back", StringComparison.Ordinal)), "nothing from before it named as the put-back's: " + text);
	}
}
