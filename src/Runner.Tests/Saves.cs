// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json.Nodes;
using ToolRunner;
using ToolRunner.Steps;

namespace ToolRunner.Tests;

// Characters and saves, the settings window, tools a new setup finds
public static partial class Program
{
	// a save's character is read off the start of its header (the UESP layout), every character with a save is
	// listed most recently played first, and a picked character limits the in-game steps to that character's saves
	static void T_TheCharacterIsReadOffTheSave()
	{
		var dir = Path.Combine(Path.GetTempPath(), "Tool Runner test saves " + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(dir);
		try {
			void Save(string a_file, string a_name, DateTime a_at)
			{
				using (var fs = File.Create(Path.Combine(dir, a_file)))
				using (var w = new BinaryWriter(fs, Encoding.Latin1)) {
					w.Write(Encoding.ASCII.GetBytes("TESV_SAVEGAME"));
					w.Write(100u);
					w.Write(12u);
					w.Write(7u);
					w.Write((ushort)a_name.Length);
					w.Write(Encoding.Latin1.GetBytes(a_name));
					w.Write(new byte[64]);
				}
				File.SetLastWriteTimeUtc(Path.Combine(dir, a_file), a_at);
			}
			var t0 = new DateTime(2026, 11, 1, 12, 0, 0, DateTimeKind.Utc);
			Save("Save1_Lydia.ess", "Lydia", t0);
			Save("Save2_Björn.ess", "Björn", t0.AddHours(1));
			Save("Save3_Lydia.ess", "Lydia", t0.AddHours(2));
			File.WriteAllText(Path.Combine(dir, "broken.ess"), "not a save");
			Equal("Björn", SaveHeader.PlayerName(Path.Combine(dir, "Save2_Björn.ess")), "the name is read, its letters too");
			Equal(null, SaveHeader.PlayerName(Path.Combine(dir, "broken.ess")), "a file that is no save gives no name");
			Equal("Lydia, Björn", string.Join(", ", SaveHeader.Characters(dir)), "every character once, the most recently played first");
		} finally {
			try {
				Directory.Delete(dir, true);
			} catch (IOException) {
			}
		}
	}

	// the in-game steps with a character picked: that character's newest save even when another character played since, a save
	// of another character never loaded (named or an earlier clean save), and the final save starting from the picked one's
	static void T_TheInGameStepsUseThePickedCharactersSaves()
	{
		using var f = new FakeMo2();
		File.WriteAllText(Path.Combine(f.ProfileDir, "settings.ini"), "[General]\r\nLocalSaves=true\r\n");
		var p = ProfileOf(f);
		var saves = InGame.SavesDir(p);
		Directory.CreateDirectory(saves);
		void Save(string a_file, string a_name, DateTime a_at)
		{
			using (var fs = File.Create(Path.Combine(saves, a_file + ".ess")))
			using (var w = new BinaryWriter(fs, Encoding.Latin1)) {
				w.Write(Encoding.ASCII.GetBytes("TESV_SAVEGAME"));
				w.Write(100u);
				w.Write(12u);
				w.Write(7u);
				w.Write((ushort)a_name.Length);
				w.Write(Encoding.Latin1.GetBytes(a_name));
				w.Write(new byte[64]);
			}
			File.SetLastWriteTimeUtc(Path.Combine(saves, a_file + ".ess"), a_at);
		}
		var t0 = DateTime.UtcNow.AddDays(-2);
		Save("Save2_Bjorn", "Björn", t0.AddHours(1));
		Save("Save3_Lydia", "Lydia", t0.AddHours(2));
		Save("Tool Runner - clean save", "Lydia", t0.AddHours(3));
		Equal("Save3_Lydia", InGame.NewestPlayerSave(p), "no character picked: anyone's newest (never one the runner made)");
		// a save that a power cut left empty or full of zeros is newer than all of them, and nothing to load; one that is only held is not skipped
		foreach (var (left, bytes) in new[] { ("Save4_empty.ess", 0), ("Save5_zeros.ess", 5000) }) {
			File.WriteAllBytes(Path.Combine(saves, left), new byte[bytes]);
			Equal("Save3_Lydia", InGame.NewestPlayerSave(p), left + " is passed over");
			File.Delete(Path.Combine(saves, left));
		}
		var newest = Path.Combine(saves, "Save3_Lydia.ess");
		if (!OnWine()) {
			using var held = new FileStream(newest, FileMode.Open, FileAccess.Read, FileShare.None);
			Equal("Save3_Lydia", InGame.NewestPlayerSave(p), "a save another program holds for a moment is still the newest");
		}
		Equal("Save2_Bjorn", InGame.NewestPlayerSave(p, null, "björn"), "the picked character's newest, though another played since");
		Equal("Lydia", InGame.OtherCharacter(p, "Save3_Lydia", "Björn"), "a save of another character is told apart");
		Equal<string?>(null, InGame.OtherCharacter(p, "Save2_Bjorn", "BJÖRN"), "the picked character's own save, in any case");
		Equal<string?>(null, InGame.OtherCharacter(p, "Save3_Lydia", null), "no character picked: no conflict");
		Equal<DateTime?>(null, InGame.OldCleanSave(p, "Björn"), "an earlier clean save of another character is not used");
		Check(InGame.OldCleanSave(p, "Lydia") != null, "one of the picked character's is");
		var player = InGame.NewestPlayerSave(p, null, "Björn");
		Equal("Save2_Bjorn", InGame.PlaySaveFrom(null, null, InGame.OldCleanSave(p, "Björn"), player, InGame.SaveTime(p, player)).Save,
			"the final save starts from the picked character's save, not the newer clean save of another");
		// the steps themselves pass the picked character on - each case below stops before any game would start
		var setup = f.WriteSetup(("cleansave", new JsonObject()), ("playsave", new JsonObject()));
		setup.Root["character"] = "Björn";
		var mo2 = Mo2Instance.Load(f.Exe, f.Instance);
		var runs = Runner.RunsDir(f.Data);
		var j = new Journal { Id = "character", Folder = Path.Combine(runs, "0000 character"), SetupFile = setup.File, SetupName = setup.Name, Profile = "Test", Started = DateTime.Now };
		Directory.CreateDirectory(j.Folder);
		using var log = new RunLog(j.Folder);
		var ctx = new RunContext { Setup = setup, Mo2 = mo2, Profile = p, Control = new Mo2Control(mo2, "Test", log), Log = log, Journal = j,
			Cancel = CancellationToken.None, BackupFolder = Path.Combine(f.Backups, "character") };
		Equal("Björn", InGame.Character(ctx), "the setup's character is read");
		string Refused(Action a_step)
		{
			try {
				a_step();
			} catch (StepFailedException e) {
				return e.Message;
			}
			return "(not refused)";
		}
		var named = new StepSettings(new JsonObject { ["save"] = "Save3_Lydia" });
		Check(Refused(() => InGame.Deactivate(ctx, named)).Contains("is Lydia's, not Björn's", StringComparison.Ordinal), "the clean save refuses a named save of another character");
		Check(Refused(() => InGame.PlaySave(ctx, named)).Contains("is Lydia's, not Björn's", StringComparison.Ordinal), "so does the final save");
		File.Delete(Path.Combine(saves, "Save2_Bjorn.ess"));
		Equal("no save to load", Refused(() => InGame.PlaySave(ctx, new StepSettings(new JsonObject()))),
			"with no save of the picked character, the final save never falls back to another character's clean save");
		// the clean save's own pick on the automatic route (DevBench ticked - a stand-in file, nothing runs): no save of the picked
		// character is refused by name before anything starts, never another character's newest taken instead
		var dev = Path.Combine(f.Mods, "DevBench", "SKSE", "Plugins");
		Directory.CreateDirectory(dev);
		File.WriteAllBytes(Path.Combine(dev, "devbench.dll"), []);
		File.WriteAllText(Path.Combine(f.ProfileDir, "modlist.txt"), "+DevBench\r\n" + f.Text("modlist.txt"));
		Check(DevBench.InProfile(p), "(DevBench ticked: the automatic route)");
		var auto = Refused(() => InGame.Deactivate(ctx, new StepSettings(new JsonObject())));
		Check(auto.Contains("no save of Björn", StringComparison.Ordinal), "the clean save's own pick keeps to the picked character: " + auto);
	}

	// the log box: only whole new lines, a letter never cut in two, a big log only its last part, and a replaced log started over
	// even when the new one has already grown past where the last look stopped
	static void T_TheLogBoxFollowsAReplacedLog()
	{
		var dir = Path.Combine(Path.GetTempPath(), "Tool Runner test log tail " + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(dir);
		var log = Path.Combine(dir, "log.txt");
		try {
			var tail = new LogTail();
			Equal((null, false), tail.Read(null), "no run, nothing to empty");
			File.WriteAllText(log, "12:00:00  run A begins\n12:00:01  half a li");
			Equal(("12:00:00  run A begins\n", true), tail.Read(log), "a new log: the box emptied, the whole lines shown");
			File.AppendAllText(log, "ne - Björn\n");
			Equal(("12:00:01  half a line - Björn\n", false), tail.Read(log), "the rest of a line once it is whole, its letters too");
			Equal((null, false), tail.Read(log), "nothing new, nothing shown");
			File.WriteAllText(log, "13:30:00  run B begins, a much longer first line than run A had\n13:30:01  next\n");
			Equal(("13:30:00  run B begins, a much longer first line than run A had\n13:30:01  next\n", true), tail.Read(log),
				"a replaced log that already grew past the old place starts over");
			File.WriteAllText(log, "1\n");
			Equal(("1\n", true), tail.Read(log), "a shorter replaced log starts over");
			tail.Restart();
			Equal(("1\n", true), tail.Read(log), "asked again (the other kind of log) - from the start");
			File.WriteAllText(log, string.Concat(Enumerable.Repeat("0123456789abcdef0123456789abcdef0123456789abcdef012345678\n", 5000)));
			var (big, reset) = tail.Read(log);
			Check(reset && big != null && big.Length <= LogTail.Window && big.StartsWith("0123", StringComparison.Ordinal) && big.EndsWith('\n'),
				"a big log: only its last part, from a whole line");
		} finally {
			try {
				Directory.Delete(dir, true);
			} catch (IOException) {
			}
		}
	}

	// the run's command watcher let go of while its look is still going (a Stop's OnStop ending a slow tool): Dispose returns after
	// its wait, the look finishes later and sets the wait's event on the timer's thread - which must still be there (a released
	// event would throw on that thread and end the program), and the look arms no new look
	static void T_TheCommandWatcherLetsGoWhileALookIsHeld()
	{
		var dir = Path.Combine(Path.GetTempPath(), "Tool Runner test commands " + Guid.NewGuid().ToString("N"));
		var keep = Commands.DisposeWait;
		Commands.DisposeWait = TimeSpan.FromMilliseconds(200);
		using var entered = new ManualResetEventSlim();
		using var release = new ManualResetEventSlim();
		using var finished = new ManualResetEventSlim();
		var looks = 0;
		try {
			Directory.CreateDirectory(dir);
			using var c = new Commands(new Journal { Folder = dir }, () => { }) {
				OnStop = () => {
					Interlocked.Increment(ref looks);
					entered.Set();
					release.Wait(TimeSpan.FromMinutes(5));
					finished.Set();
				},
			};
			Commands.Send(dir, "stop");
			c.Start();
			Check(entered.Wait(TimeSpan.FromMinutes(5)), "the look began (the stop seen)");
			var sw = Stopwatch.StartNew();
			c.Dispose();
			Check(InTime(sw.Elapsed, TimeSpan.FromSeconds(3)), $"Dispose returned after its wait, not the look's end ({sw.ElapsedMilliseconds} ms)");
			release.Set();
			Check(finished.Wait(TimeSpan.FromMinutes(5)), "the held look finished");
			// the timer sets the event right after the callback returns - give it time, then the program must still be here
			Thread.Sleep(1500);
			Check(c.Stopped, "the stop was taken");
			Equal(1, Volatile.Read(ref looks), "no new look after Dispose");
		} finally {
			Commands.DisposeWait = keep;
			try {
				Directory.Delete(dir, true);
			} catch (IOException) {
			}
		}
	}

	// the settings search names the other steps whose settings hold its word - in a setting's name, its label or its value, a list's
	// items too - never the step already open
	static void T_TheSettingsSearchNamesOtherSteps()
	{
		var steps = new List<JsonObject> {
			new() { ["step"] = "texgen", ["settings"] = new JsonObject { ["output_mod"] = "TexGen Output" } },
			new() { ["step"] = "dyndolod", ["settings"] = new JsonObject { ["lodWorlds"] = new JsonArray("Tamriel", "Solstheim") } },
			new() { ["step"] = "pandora", ["settings"] = new JsonObject() },
			new() { ["step"] = "grass", ["settings"] = new JsonObject { ["fasterngio_args"] = "--world all --overwrite" } },
		};
		Equal("TexGen", string.Join(", ", ToolRunner.App.SettingsPanel.StepsWith(steps, "texgen out", -1)), "a value");
		// a command-line setting is a row of the Advanced page, found and counted there: never a step to open on the Steps page
		Equal("", string.Join(", ", ToolRunner.App.SettingsPanel.StepsWith(steps, "--overwrite", -1)), "a command-line setting's value");
		Equal("", string.Join(", ", ToolRunner.App.SettingsPanel.StepsWith(steps, "fasterngio_args", -1)), "or its name");
		// and found among the command-line settings, by its value or its name (the Advanced page's search reads labels only)
		Equal("Grass cache", string.Join(", ", ToolRunner.App.SettingsPanel.StepsWith(steps, "--overwrite", -1, true)), "a command-line value is found there");
		Equal("Grass cache", string.Join(", ", ToolRunner.App.SettingsPanel.StepsWith(steps, "fasterngio_args", 3, true)), "and its name, whichever step is open");
		Equal("", string.Join(", ", ToolRunner.App.SettingsPanel.StepsWith(steps, "texgen out", -1, true)), "never a setting of the Steps page");
		Equal("DynDOLOD", string.Join(", ", ToolRunner.App.SettingsPanel.StepsWith(steps, "solstheim", -1)), "a list's item, any case");
		Equal("TexGen", string.Join(", ", ToolRunner.App.SettingsPanel.StepsWith(steps, "output_mod", -1)), "a setting's own name");
		Equal("", string.Join(", ", ToolRunner.App.SettingsPanel.StepsWith(steps, "TexGen Output", 0)), "never the step already open");
		Equal(0, ToolRunner.App.SettingsPanel.StepsWith(steps, " ", -1).Count, "no word, no steps");
		// in another language a setting is found by the label the step editor shows, and still by its English one
		ToolRunner.App.WindowWords.Use(new Dictionary<string, string> { ["Output mod"] = "Мод із результатом" });
		try {
			Equal("TexGen", string.Join(", ", ToolRunner.App.SettingsPanel.StepsWith(steps, "мод із результ", -1)), "a translated label, any case");
			Equal("TexGen", string.Join(", ", ToolRunner.App.SettingsPanel.StepsWith(steps, "Output mod", -1)), "the English label too");
		} finally {
			ToolRunner.App.WindowWords.Use(new Dictionary<string, string>());
		}
		// a setup file may hold a setting with no name at all: it has no label, and nothing fails over it
		steps.Add(new() { ["step"] = "acmos", ["settings"] = new JsonObject { [""] = "nameless" } });
		Equal("ACMOS Road Generator", string.Join(", ", ToolRunner.App.SettingsPanel.StepsWith(steps, "nameless", -1)), "a setting with an empty name is still searched");
		// in another language the label is searched by the words the window shows, and still by its English ones
		try {
			ToolRunner.App.WindowWords.Use(new Dictionary<string, string> { ["Output mod"] = "Ausgabe-Mod", ["{0} min"] = "{0} Minuten" });
			Equal("TexGen", string.Join(", ", ToolRunner.App.SettingsPanel.StepsWith(steps, "ausgabe", -1)), "a label in the window's language");
			Equal("TexGen", string.Join(", ", ToolRunner.App.SettingsPanel.StepsWith(steps, "output mod", -1)), "and in English all the same");
			Equal("5 Minuten", ToolRunner.App.MainViewModel.Long(TimeSpan.FromMinutes(5)), "a time's unit in the window's language");
		} finally {
			ToolRunner.App.WindowWords.Use(new Dictionary<string, string>());
		}
		Equal("5 min", ToolRunner.App.MainViewModel.Long(TimeSpan.FromMinutes(5)), "and in English");
	}

	// a step dragged to any place, windows that keep their size
	static void T_StepsAreDraggedAndWindowsKeepTheirSize()
	{
		// where a dragged row lands: its place in the list afterwards (taking it out first moves the rows after it up by one)
		Equal(0, ToolRunner.App.MainWindow.DropPlace(3, 0, false), "on the first row's upper half: it becomes the first");
		Equal(1, ToolRunner.App.MainWindow.DropPlace(3, 0, true), "on its lower half: the second");
		Equal(3, ToolRunner.App.MainWindow.DropPlace(1, 3, true), "from above, under the last of four rows: the last");
		Equal(2, ToolRunner.App.MainWindow.DropPlace(1, 3, false), "from above, on a row's upper half: right before that row");
		Equal(1, ToolRunner.App.MainWindow.DropPlace(1, 1, true), "on its own lower half: it stays");
		Equal(1, ToolRunner.App.MainWindow.DropPlace(1, 1, false), "on its own upper half: it stays");
		Equal(1, ToolRunner.App.MainWindow.DropPlace(1, 0, true), "right under the row above it: it stays");
		Equal(1, ToolRunner.App.MainWindow.DropPlace(1, 2, false), "right above the row below it: it stays");

		// a remembered size is held to what the screen has room for now
		Equal(900.0, ToolRunner.App.UiState.Fit(900, 780, 420, 1920), "a kept size that fits is used");
		Equal(780.0, ToolRunner.App.UiState.Fit(null, 780, 420, 1920), "none kept: the usual one");
		Equal(1280.0, ToolRunner.App.UiState.Fit(2400, 780, 420, 1280), "kept on a bigger screen: held to this one");
		Equal(420.0, ToolRunner.App.UiState.Fit(100, 780, 420, 1920), "never under the least it needs");
		Equal(300.0, ToolRunner.App.UiState.Fit(100, 780, 420, 300), "unless the screen itself is smaller");
		// a window's least size is held to the screen too: a least height the screen does not have won over the height given
		Equal(300.0, ToolRunner.App.UiState.Least(380, 300), "a least size above the screen's room is the room");
		Equal(380.0, ToolRunner.App.UiState.Least(380, 1040), "and stays what it is where there is room");

		// what was asked or opened for one setup is no other setup's: the check's findings, and the settings window's Save
		Check(ToolRunner.App.MainViewModel.StillShown(@"C:\Setups\A.json", @"c:\setups\a.JSON"), "the same setup's file, however it is spelled, is still the one shown");
		Check(!ToolRunner.App.MainViewModel.StillShown(@"C:\Setups\A.json", @"C:\Setups\B.json") && !ToolRunner.App.MainViewModel.StillShown(@"C:\Setups\A.json", null),
			"another setup picked, or none: what was asked for the first is not shown under it");
		var picked = Setup.FromJson(new JsonObject(), @"C:\Setups\B.json");
		Equal(null, ToolRunner.App.SettingsPanel.NotThisSetup(@"c:\setups\b.json", "B", picked), "settings opened for the setup that is picked are saved to it");
		var why = ToolRunner.App.SettingsPanel.NotThisSetup(@"C:\Setups\A.json", "First", picked) ?? "";
		Check(why.StartsWith("Not saved", StringComparison.Ordinal) && why.Contains("\"First\"", StringComparison.Ordinal) && why.Contains($"\"{picked.Name}\"", StringComparison.Ordinal),
			"settings opened for one setup are not saved while another is picked - both are named: " + why);
		Check((ToolRunner.App.SettingsPanel.NotThisSetup(@"C:\Setups\A.json", "First", null) ?? "").Contains("no setup", StringComparison.Ordinal), "nor while none is picked");

		// The window's own sizes: kept at once, written a moment later and never on the window's thread - and whatever is kept
		// is in the file once the program asks for it as it closes, the newest of each
		using var f = new FakeMo2();
		var kept = Path.Combine(f.Root, "window.json");
		ToolRunner.App.UiState.FileForTests = kept;
		try {
			ToolRunner.App.UiState.Set("test.width", 640);
			ToolRunner.App.UiState.Set("test.height", 480);
			Equal(640.0, ToolRunner.App.UiState.Number("test.width") ?? 0, "a size is kept the moment it is set");
			ToolRunner.App.UiState.Save();
			var first = JsonNode.Parse(File.ReadAllText(kept))!;
			Check(first["test.width"]?.GetValue<double>() == 640 && first["test.height"]?.GetValue<double>() == 480, "both sizes are in the file once it is written: " + first.ToJsonString());
			ToolRunner.App.UiState.Set("test.width", 800);
			ToolRunner.App.UiState.Save();
			Equal(800.0, JsonNode.Parse(File.ReadAllText(kept))!["test.width"]!.GetValue<double>(), "a later size replaces the earlier one in the file");
			var stamp = File.GetLastWriteTimeUtc(kept);
			ToolRunner.App.UiState.Save();
			Equal(stamp, File.GetLastWriteTimeUtc(kept), "with nothing new kept, nothing is written");
			// a write the disk refuses (here: a folder stands where the file goes) is not counted as written: the next write
			// takes it along
			File.Delete(kept);
			Directory.CreateDirectory(kept);
			ToolRunner.App.UiState.Set("test.width", 900);
			ToolRunner.App.UiState.Save();
			Check(ToolRunner.App.UiState.Unsaved, "a write that failed leaves what is kept still to be written");
			Directory.Delete(kept, true);
			ToolRunner.App.UiState.Save();
			Check(!ToolRunner.App.UiState.Unsaved && JsonNode.Parse(File.ReadAllText(kept))!["test.width"]!.GetValue<double>() == 900, "and the next write puts it in the file");
			// held by another program when it is first read: what it keeps is not known, so nothing is written over it until it
			// reads - and then what it kept is still there, with what was set since
			File.WriteAllText(kept, """{ "test.width": 640, "test.font": "Cinzel" }""");
			ToolRunner.App.UiState.FileForTests = kept;
			// (the write the last change asked for may be looking at it this moment)
			using (Soon(() => {
				try {
					return File.Open(kept, FileMode.Open, FileAccess.Read, FileShare.None);
				} catch (IOException) {
					return null;
				}
			}, "the file is free")) {
				Equal(null, ToolRunner.App.UiState.Number("test.width"), "a file that is held gives nothing");
				ToolRunner.App.UiState.Set("test.width", 900);
				ToolRunner.App.UiState.Save();
				Check(ToolRunner.App.UiState.Unsaved, "and nothing is written over it");
			}
			ToolRunner.App.UiState.Save();
			var both = JsonNode.Parse(File.ReadAllText(kept))!;
			Check(both["test.width"]!.GetValue<double>() == 900 && both["test.font"]!.ToString() == "Cinzel", "once it reads, what it kept stays beside what was set since: " + both.ToJsonString());
			Equal("Cinzel", ToolRunner.App.UiState.Text("test.font"), "and the window knows it again");
			// The closing window's last write is made on a worker: tried, and tried once more when the disk refused. After it
			// the program's end leaves the file alone - its own write would be made on the window's thread
			Check(!ToolRunner.App.UiState.WrittenAtClose, "(no window has made its last write yet)");
			File.Delete(kept);
			Directory.CreateDirectory(kept);
			ToolRunner.App.UiState.Set("test.width", 1000);
			ToolRunner.App.UiState.SaveAtClose();
			Check(ToolRunner.App.UiState.Unsaved && ToolRunner.App.UiState.WrittenAtClose, "a last write the disk refused twice leaves it unsaved, and the program's end is told that the window has done its part");
			Directory.Delete(kept, true);
			ToolRunner.App.UiState.FileForTests = kept;
			Check(!ToolRunner.App.UiState.WrittenAtClose, "(a new start begins without it)");
			ToolRunner.App.UiState.Set("test.width", 1100);
			ToolRunner.App.UiState.SaveAtClose();
			Check(!ToolRunner.App.UiState.Unsaved && ToolRunner.App.UiState.WrittenAtClose && JsonNode.Parse(File.ReadAllText(kept))!["test.width"]!.GetValue<double>() == 1100,
				"a last write that goes through is in the file");
			// The program's data removed: a removal that left something behind changes nothing; after one that took all of it,
			// what the closing window still sets is kept in memory only - written, it would make the data folder again
			ToolRunner.App.UiState.FileForTests = kept;
			Check(!ToolRunner.App.UiState.RemoveWith(() => false), "a removal that did not take everything says so");
			ToolRunner.App.UiState.Set("test.width", 1200);
			ToolRunner.App.UiState.Save();
			Equal(1200.0, JsonNode.Parse(File.ReadAllText(kept))!["test.width"]!.GetValue<double>(), "and leaves the window's own writes as they were");
			Check(ToolRunner.App.UiState.RemoveWith(() => {
				File.Delete(kept);
				return true;
			}) && !ToolRunner.App.UiState.Unsaved, "a removal that took everything leaves nothing to write");
			ToolRunner.App.UiState.Set("test.height", 700);
			ToolRunner.App.UiState.SaveAtClose();
			Check(!File.Exists(kept) && !ToolRunner.App.UiState.Unsaved, "what the closing window sets after it is never written: the removed data stays removed");
			Equal(700.0, ToolRunner.App.UiState.Number("test.height") ?? 0, "(it is still kept for as long as the program runs)");
			// ... and the window lets go of its watch on the runs folder for a removal (MainWindow.WatchRuns): Windows moves no
			// folder - to the Recycle Bin or anywhere - while a folder inside it is watched
			var watched = Path.Combine(f.Root, "Data watched");
			Directory.CreateDirectory(Path.Combine(watched, "Runs"));
			using (var watch = new ToolRunner.App.RunsWatch(Path.Combine(watched, "Runs"), () => { })) {
				// (the watch must be on, or this proves nothing)
				Check(watch.Watching, "the runs folder is watched");
				var refused = false;
				try {
					Directory.Move(watched, watched + " moved");
				} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
					refused = true;
				}
				Check(refused || OnWine(), "a data folder whose runs folder is watched is not moved");
			}
			if (OnWine()) {
				return;
			}
			Directory.Move(watched, watched + " moved");
			Check(Directory.Exists(watched + " moved") && !Directory.Exists(watched), "with the watch let go it is");
		} finally {
			ToolRunner.App.UiState.FileForTests = null;
		}
	}

	// A setup's file is written with the file as it stood copied aside first - disk work alone, which the window does away
	// from its own thread. A write that cannot be made says why and changes nothing
	static void T_ASetupIsWrittenWithACopyOfHowItStood()
	{
		using var f = new FakeMo2();
		var file = Path.Combine(f.Root, "Setups", "My Setup.json");
		var copies = Path.Combine(f.Root, "Setup backups");
		Directory.CreateDirectory(Path.GetDirectoryName(file)!);
		Equal<string?>(null, Setup.WriteKeepingACopy(file, "first", copies), "a new setup is written");
		Check(File.ReadAllText(file) == "first" && Directory.GetFiles(copies).Length == 0, "with nothing to copy aside yet");
		Equal<string?>(null, Setup.WriteKeepingACopy(file, "second", copies), "written again");
		var kept = Directory.GetFiles(copies);
		Check(File.ReadAllText(file) == "second" && kept.Length == 1 && File.ReadAllText(kept[0]) == "first" && Path.GetFileName(kept[0]).StartsWith("My Setup 20", StringComparison.Ordinal),
			"the file as it stood is kept under the setup's name and the time");
		// two more saves, as fast as they come (most often inside one second): each keeps the file as it stood before it -
		// a copy is never written over by the next one
		Equal<string?>(null, Setup.WriteKeepingACopy(file, "second b", copies), "written again at once");
		Equal<string?>(null, Setup.WriteKeepingACopy(file, "second c", copies), "and once more");
		Equal("first,second,second b", string.Join(",", Directory.GetFiles(copies).Select(File.ReadAllText).Order(StringComparer.Ordinal)), "every save's copy is there");
		// only the newest copies of that setup stay; another setup's copies are not its to tidy
		for (var i = 0; i < Setup.CopiesKept + 5; ++i) {
			File.WriteAllText(Path.Combine(copies, $"My Setup 2026-01-{1 + i:00} 10-00-00.json"), "old");
		}
		File.WriteAllText(Path.Combine(copies, "Other Setup 2026-01-01 10-00-00.json"), "theirs");
		Equal<string?>(null, Setup.WriteKeepingACopy(file, "third", copies), "written once more");
		Equal(Setup.CopiesKept, Directory.GetFiles(copies, "My Setup *.json").Length, "the newest copies of this setup are kept, the older ones tidied away");
		Check(File.Exists(Path.Combine(copies, "Other Setup 2026-01-01 10-00-00.json")), "another setup's copies stay");
		// a write that cannot be made says why, and the setup's file is as it was
		Check(Setup.WriteKeepingACopy(Path.Combine(file, "inside a file.json"), "x", copies) is { Length: > 0 }, "a setup that cannot be written says why");
		Equal("third", File.ReadAllText(file), "and nothing else is changed");
		// More saves within ONE second than copies are kept: once the tidy has taken that second's oldest away, the next
		// copy is numbered past the highest still there, never into the freed name - under it, it read as the oldest and was
		// the next one tidied away, and the version just replaced had no copy at all
		var burst = Path.Combine(f.Root, "Burst backups");
		var oneSecond = new DateTime(2026, 3, 4, 5, 6, 7, DateTimeKind.Local);
		File.WriteAllText(file, "v0");
		for (var i = 1; i <= Setup.CopiesKept + 2; ++i) {
			Equal<string?>(null, Setup.WriteKeepingACopy(file, $"v{i}", burst, oneSecond), $"(save {i} within that second)");
		}
		var keptNow = Directory.GetFiles(burst).Select(File.ReadAllText).ToHashSet(StringComparer.Ordinal);
		Equal(Setup.CopiesKept, keptNow.Count, "the newest copies of that second are kept");
		Check(keptNow.Contains($"v{Setup.CopiesKept + 1}") && keptNow.Contains($"v{Setup.CopiesKept}") && !keptNow.Contains("v0") && !keptNow.Contains("v1"),
			"the version each save replaced has its copy, the last one too; the oldest two went: " + string.Join(",", keptNow.Order(StringComparer.Ordinal)));
		// The PC's clock set back: every copy there reads newer than the one this save makes. That one still stays - the
		// version a save replaced always has its copy - with the newest of the others
		var back = Path.Combine(f.Root, "Clock backups");
		Directory.CreateDirectory(back);
		for (var i = 0; i < Setup.CopiesKept; ++i) {
			File.WriteAllText(Path.Combine(back, $"My Setup 2027-01-{1 + i:00} 10-00-00.json"), "later");
		}
		File.WriteAllText(file, "before the clock went back");
		Equal<string?>(null, Setup.WriteKeepingACopy(file, "after", back, new DateTime(2026, 6, 1, 12, 0, 0, DateTimeKind.Local)), "written with the clock set back");
		var backNow = Directory.GetFiles(back, "My Setup *.json");
		Equal(Setup.CopiesKept, backNow.Length, "as many copies are kept as ever");
		Check(backNow.Any(p => File.ReadAllText(p) == "before the clock went back"), "and the copy of the version this save replaced is one of them");
	}

	// a tool that never appeared keeps Mod Organizer's whole log since the request: every line after the place the request was made,
	// the whole log when it was started again meanwhile, the last lines only when there are many
	static void T_AFailedStartKeepsMo2sWholeLog()
	{
		var file = Path.Combine(Path.GetTempPath(), "Tool Runner test mo2 log " + Guid.NewGuid().ToString("N") + ".log");
		try {
			File.WriteAllText(file, "[I] before the request\r\n");
			var at = new FileInfo(file).Length;
			File.AppendAllText(file, "[I] Some plugin: build complete\r\n[E] bridge: MO2 is starting\r\n");
			Equal("[I] Some plugin: build complete|[E] bridge: MO2 is starting", string.Join("|", Mo2Control.RawLinesSince(file, at)), "every line since, info lines too");
			Equal(3, Mo2Control.RawLinesSince(file, at + 10_000).Count, "a log started again meanwhile: the whole of it");
			Equal("[E] bridge: MO2 is starting", string.Join("|", Mo2Control.RawLinesSince(file, 0, 1)), "only the last lines when there are many");
			Equal(0, Mo2Control.RawLinesSince(file + ".none", 0).Count, "no log, no lines");
		} finally {
			File.Delete(file);
		}
	}

	// a tool whose program lives in a mod switched off in the profile (Mod Organizer cannot start it from there - measured on
	// Landscape Fixer): that mod is switched on for the tool's run and off again after; one holding a plugin is left to
	// the player and named; a program outside the mods folder, or in a mod that is on, changes nothing
	static void T_AToolInASwitchedOffModIsSwitchedOnForItsRun()
	{
		using var f = new FakeMo2();
		f.Mod("Tool Mod");
		File.WriteAllText(Path.Combine(f.Mods, "Tool Mod", "tool.exe"), "");
		f.Mod("Plugin Tool", ("PluginTool.esp", false, []));
		File.WriteAllText(Path.Combine(f.Mods, "Plugin Tool", "tool2.exe"), "");
		File.WriteAllText(Path.Combine(f.ProfileDir, "modlist.txt"), "-Tool Mod\r\n-Plugin Tool\r\n" + f.Text("modlist.txt"));
		string Bin(string a_mod, string a_exe) => Path.Combine(f.Mods, a_mod, a_exe).Replace('\\', '/');
		var ini = Path.Combine(f.Instance, "ModOrganizer.ini");
		File.WriteAllText(ini, File.ReadAllText(ini).Replace("[customExecutables]\r\nsize=1\r\n", "[customExecutables]\r\nsize=3\r\n" +
			$"2\\title=Tool\r\n2\\binary={Bin("Tool Mod", "tool.exe")}\r\n2\\arguments=\r\n3\\title=Tool2\r\n3\\binary={Bin("Plugin Tool", "tool2.exe")}\r\n3\\arguments=\r\n",
			StringComparison.Ordinal));
		var mo2 = Mo2Instance.Load(f.Exe, f.Instance);
		var p = ProfileOf(f);
		Equal("Tool Mod", StepKit.ToolMod(mo2, p, "Tool"), "a program inside a switched-off mod");
		Equal<string?>(null, StepKit.ToolMod(mo2, p, "SKSE"), "a program outside the mods folder");
		Equal<string?>(null, StepKit.ToolMod(mo2, p, "No Such Tool"), "an executable Mod Organizer does not have");
		var setup = f.WriteSetup(("pandora", new JsonObject()));
		var j = new Journal { Id = "tool mod", Folder = Path.Combine(Runner.RunsDir(f.Data), "0000 tool mod"), SetupFile = setup.File, SetupName = setup.Name, Profile = "Test", Started = DateTime.Now };
		Directory.CreateDirectory(j.Folder);
		using var log = new RunLog(j.Folder);
		var ctx = new RunContext { Setup = setup, Mo2 = mo2, Profile = p, Control = new Mo2Control(mo2, "Test", log), Log = log, Journal = j,
			Cancel = CancellationToken.None, BackupFolder = Path.Combine(f.Backups, "tool mod") };
		using (StepKit.ModsFor(ctx, new StepSettings(new JsonObject { ["executable"] = "Tool" }), "Tool")) {
			Check(p.IsOn("Tool Mod"), "on for the tool's run");
			Equal<string?>(null, StepKit.ToolMod(mo2, p, "Tool"), "(and then no longer a switched-off mod)");
		}
		Check(!p.IsOn("Tool Mod"), "off again after");
		var refused = "";
		try {
			StepKit.ModsFor(ctx, new StepSettings(new JsonObject { ["executable"] = "Tool2" }), "Tool2").Dispose();
		} catch (StepFailedException e) {
			refused = e.Message;
		}
		Check(refused.Contains("\"Plugin Tool\"", StringComparison.Ordinal) && !p.IsOn("Plugin Tool"), "a tool mod with a plugin is named and left off: " + refused);
		Equal(0, StepKit.ToolMods(ctx, new StepSettings(new JsonObject { ["executable"] = "SKSE" })).Count, "nothing to switch for a program outside the mods folder");
		Equal("Plugin Tool", string.Join(",", StepKit.ToolMods(ctx, new StepSettings(new JsonObject { ["executable"] = "Tool2", ["enable_during"] = new JsonArray("Plugin Tool") }))),
			"a mod the setup itself names for the step is its own choice, plugin or not - and still switched on, for the steps that do not read that list");
	}

	// a save unchanged since the last run's copy shares that copy's file; a changed one gets its own
	static void T_UnchangedSavesAreSharedBetweenBackups()
	{
		using var f = new FakeMo2();
		File.WriteAllText(Path.Combine(f.ProfileDir, "settings.ini"), "[General]\r\nLocalSaves=true\r\n");
		var saves = InGame.SavesDir(ProfileOf(f));
		Directory.CreateDirectory(saves);
		File.WriteAllText(Path.Combine(saves, "Old.ess"), "unchanged");
		File.WriteAllText(Path.Combine(saves, "New.ess"), "changed since");
		var earlier = Path.Combine(f.Backups, "2026-01-01 00-00-00 Test", InGame.SavesCopyFolder);
		Directory.CreateDirectory(earlier);
		File.Copy(Path.Combine(saves, "Old.ess"), Path.Combine(earlier, "Old.ess"));
		File.WriteAllText(Path.Combine(earlier, "New.ess"), "older words");
		f.WriteSetup(("cleansave", []));
		var ctx = StepContext(f, "cleansave");
		using var ctxLog = ctx.Log;
		var copy = InGame.CopySaves(ctx) ?? throw new InvalidOperationException("nothing copied");
		Equal("unchanged", File.ReadAllText(Path.Combine(copy, "Old.ess")), "the unchanged save is there");
		Equal("changed since", File.ReadAllText(Path.Combine(copy, "New.ess")), "the changed one as it is now");
		File.AppendAllText(Path.Combine(earlier, "Old.ess"), "!");
		Equal("unchanged!", File.ReadAllText(Path.Combine(copy, "Old.ess")), "one file under two names");
		Equal("changed since", File.ReadAllText(Path.Combine(copy, "New.ess")), "the changed one has its own");
		Directory.Delete(Path.GetDirectoryName(earlier)!, true);
		Equal("unchanged!", File.ReadAllText(Path.Combine(copy, "Old.ess")), "the older backup going takes nothing from this one");
	}

	// A tool's set-up (Learn) cut off with a tool's mod switched on: the next run puts that right before it reads the profile
	static void T_ALearnCutOffLeavesNoModOn()
	{
		using var f = new FakeMo2();
		StepRegistry.Replace(new FakeStep("landscapefixer", (ctx, s) => { }));
		var setup = f.WriteSetup(("landscapefixer", []));
		File.WriteAllText(ToolSettings.SwitchRecord(setup), "Replaced");
		Check(ProfileOf(f).IsOn("Replaced"), "(left on)");
		Finishes(new RunRequest(f.SetupFile, f.Data), "the run finished");
		Check(!ProfileOf(f).IsOn("Replaced"), "off again, and it stays off after the put-back");
		Check(!File.Exists(ToolSettings.SwitchRecord(setup)), "the record is gone");
		Check(ProfileOf(f).IsOn("Base Mod"), "nothing else moved");
		// a Stop while the tool may be open under the mod keeps it on; a Stop before the tool was started, or no Stop, puts it back
		Check(ToolSettings.KeepsModOn(true, true), "stopped with the tool started: the mod stays on, on record");
		Check(!ToolSettings.KeepsModOn(false, true), "stopped before the tool was started: the mod goes back");
		Check(!ToolSettings.KeepsModOn(true, false) && !ToolSettings.KeepsModOn(false, false), "no Stop: the mod goes back");
	}

	// before the first step that loads a save the player's saves are copied into the run's backup - saves and co-saves,
	// nothing else, once a run, the original untouched; the setup can switch it off; no room, no folder, a Stop or a copy that cannot be
	// made never stops the run or leaves a part behind
	static void T_TheSavesAreCopiedBeforeAnInGameStep()
	{
		using var f = new FakeMo2();
		File.WriteAllText(Path.Combine(f.ProfileDir, "settings.ini"), "[General]\r\nLocalSaves=true\r\n");
		var p = ProfileOf(f);
		var saves = InGame.SavesDir(p);
		Directory.CreateDirectory(saves);
		File.WriteAllText(Path.Combine(saves, "Save1.ess"), "save");
		File.WriteAllText(Path.Combine(saves, "Save1.skse"), "co-save");
		File.WriteAllText(Path.Combine(saves, "notes.txt"), "not a save");
		var setup = f.WriteSetup(("cleansave", new JsonObject()));
		var mo2 = Mo2Instance.Load(f.Exe, f.Instance);
		var j = new Journal { Id = "saves", Folder = Path.Combine(Runner.RunsDir(f.Data), "0000 saves"), SetupFile = setup.File, SetupName = setup.Name, Profile = "Test", Started = DateTime.Now };
		Directory.CreateDirectory(j.Folder);
		using var log = new RunLog(j.Folder);
		var backup = Path.Combine(f.Backups, "saves run");
		var ctx = new RunContext { Setup = setup, Mo2 = mo2, Profile = p, Control = new Mo2Control(mo2, "Test", log), Log = log, Journal = j,
			Cancel = CancellationToken.None, BackupFolder = backup };
		var copy = InGame.CopySaves(ctx);
		Check(copy != null && File.Exists(Path.Combine(copy, "Save1.ess")) && File.Exists(Path.Combine(copy, "Save1.skse")), "the saves and their co-saves are copied");
		Check(!File.Exists(Path.Combine(copy!, "notes.txt")), "nothing else");
		Check(File.Exists(Path.Combine(saves, "Save1.ess")), "the original stays");
		Check(!Directory.Exists(copy + ".part"), "no part left");
		File.WriteAllText(Path.Combine(saves, "Save2.ess"), "made in the run's game");
		Equal(copy, InGame.CopySaves(ctx), "once a run");
		Check(!File.Exists(Path.Combine(copy!, "Save2.ess")), "a later save is no part of the copy");
		setup.Root["copySaves"] = false;
		Directory.Delete(copy!, true);
		Equal<string?>(null, InGame.CopySaves(ctx), "switched off in the setup: nothing copied");
		setup.Root["copySaves"] = true;
		// not enough room beside what the run needs: said, nothing copied, and the run goes on
		var keepFree = InGame.FreeBytes;
		try {
			InGame.FreeBytes = _ => 0;
			Equal<string?>(null, InGame.CopySaves(ctx), "no room: no copy");
			Check(!Directory.Exists(Path.Combine(backup, InGame.SavesCopyFolder + ".part")), "no part left");
		} finally {
			InGame.FreeBytes = keepFree;
		}
		// the room the steps still to come need on that disk, as the forecast counts it, is kept free too: an output of 8 GB to
		// build again leaves no room on a disk with 6 GB free, and the same disk takes the copy once that step is behind the run
		var keepForecast = DiskForecast.Real;
		try {
			InGame.FreeBytes = _ => 6L << 30;
			DiskForecast.Real = keepForecast with { SizeOf = _ => 8L << 30 };
			var withTool = f.WriteSetup(("cleansave", new JsonObject()), ("landscapefixer", new JsonObject { ["output_mod"] = "Output A" }));
			var ahead = new Journal { Id = "saves ahead", Folder = j.Folder, SetupFile = withTool.File, SetupName = withTool.Name, Profile = "Test", Started = DateTime.Now,
				Steps = [new StepRecord { Key = "cleansave", State = StepState.Running }, new StepRecord { Key = "landscapefixer", State = StepState.Pending }] };
			var before = new RunContext { Setup = withTool, Mo2 = mo2, Profile = p, Control = ctx.Control, Log = log, Journal = ahead, Cancel = CancellationToken.None, BackupFolder = backup };
			Equal<string?>(null, InGame.CopySaves(before), "a step still to come that needs the room: no copy");
			Check(Files.ReadSharedText(log.TextPath!).Contains("this run needs free", StringComparison.Ordinal), "and the log says why");
			ahead.Steps[1].State = StepState.Done;
			Check(InGame.CopySaves(before) != null, "that step behind the run: the copy is made");
			Directory.Delete(Path.Combine(backup, InGame.SavesCopyFolder), true);
		} finally {
			InGame.FreeBytes = keepFree;
			DiskForecast.Real = keepForecast;
		}
		// a Stop during the copy leaves no part behind
		using var stop = new CancellationTokenSource();
		stop.Cancel();
		var stopping = new RunContext { Setup = setup, Mo2 = mo2, Profile = p, Control = ctx.Control, Log = log, Journal = j, Cancel = stop.Token, BackupFolder = backup };
		Throws<OperationCanceledException>(() => InGame.CopySaves(stopping), "a Stop ends the copy");
		Check(!Directory.Exists(Path.Combine(backup, InGame.SavesCopyFolder + ".part")), "and leaves no part behind");
		// the backup folder cannot be made (a file stands where it should be): said, and the run goes on
		Directory.Delete(backup, true);
		File.WriteAllText(backup, "a file in the way");
		Equal<string?>(null, InGame.CopySaves(ctx), "a copy that cannot be made never stops the run");
		File.Delete(backup);
		// no saves folder: said, and the run goes on
		Directory.Delete(saves, true);
		Equal<string?>(null, InGame.CopySaves(ctx), "no saves folder: nothing to copy");
		Check(Files.ReadSharedText(log.TextPath!).Contains("no saves folder", StringComparison.Ordinal), "and the log says so");
	}

	// Steam's own record of the game says whether it is updating it (refused), has an update waiting (a warning)
	// or is done (nothing); a copy outside a steamapps folder, or with no record, has nothing to read
	static void T_SteamUpdatingTheGameIsSeen()
	{
		var root = Path.Combine(Path.GetTempPath(), "Tool Runner test steam " + Guid.NewGuid().ToString("N"));
		var game = Path.Combine(root, "steamapps", "common", "Skyrim Special Edition");
		Directory.CreateDirectory(game);
		var manifest = Path.Combine(root, "steamapps", "appmanifest_489830.acf");
		try {
			Equal(0, SystemChecks.SteamUpdate(game, true).Count(), "no record: nothing to read");
			void State(int a_flags) => File.WriteAllText(manifest, "\"AppState\"\n{\n\t\"appid\"\t\t\"489830\"\n\t\"installdir\"\t\t\"Skyrim Special Edition\"\n\t\"StateFlags\"\t\t\"" + a_flags + "\"\n}\n");
			State(4);
			Equal(0, SystemChecks.SteamUpdate(game, true).Count(), "fully installed: nothing to say");
			State(1048580);
			Check(SystemChecks.SteamUpdate(game, true).Single().Blocking, "downloading: the run does not start");
			var closed = SystemChecks.SteamUpdate(game, false).Single();
			Check(!closed.Blocking && closed.Text.Contains("half written", StringComparison.Ordinal), "Steam closed in the middle of it: a warning that says so");
			State(1026);
			Check(!SystemChecks.SteamUpdate(game, true).Single().Blocking, "an update queued: a warning");
			State(1542);
			Check(!SystemChecks.SteamUpdate(game, true).Single().Blocking, "an update paused on purpose: a warning, the run may start");
			State(6);
			Check(!SystemChecks.SteamUpdate(game, true).Single().Blocking, "an update waiting: a warning");
			Equal(0, SystemChecks.SteamUpdate(Path.Combine(root, "Game Root"), true).Count(), "a copy outside steamapps: nothing to read");
			Directory.CreateDirectory(Path.Combine(root, "steamapps", "common", "Other Copy"));
			Equal(0, SystemChecks.SteamUpdate(Path.Combine(root, "steamapps", "common", "Other Copy"), true).Count(), "another folder in the same library: the record is not of it");
			Equal(1, SystemChecks.SteamUpdate(game + Path.DirectorySeparatorChar, true).Count(), "a trailing slash reads the same (the update still waiting)");
		} finally {
			Directory.Delete(root, true);
		}
	}

	// what holds a teleport - a beast form or a mount that cannot be left stops the step in the end; a kill move, a
	// conversation, a menu or a scene are waited out and go on, so a wrong reading never fails a run; nothing held = no wait
	static void T_WhatHoldsATeleportIsKnown()
	{
		InGame.PlayerState S(bool a_mounted = false, bool a_beast = false, bool a_menu = false, bool a_controlsOff = false, bool a_busy = false) =>
			new(a_mounted, a_beast, a_menu, a_controlsOff, a_busy);
		Check(InGame.WhatHoldsTeleport(S()) == null, "free to go");
		Check(InGame.WhatHoldsTeleport(S(a_beast: true)) is { Stop: true }, "a beast form stops in the end");
		Check(InGame.WhatHoldsTeleport(S(a_mounted: true)) is { Stop: true }, "a mount that cannot be left stops in the end");
		Check(InGame.WhatHoldsTeleport(S(a_menu: true)) is { Stop: false }, "a conversation or menu is waited out and goes on");
		Check(InGame.WhatHoldsTeleport(S(a_controlsOff: true)) is { Stop: false }, "a scene too");
		Check(InGame.WhatHoldsTeleport(S(a_busy: true)) is { Stop: false }, "a kill move or bleeding out too");
		Check(InGame.WhatHoldsTeleport(S(a_beast: true, a_menu: true))?.Why.Contains("werewolf", StringComparison.Ordinal) == true, "the most serious is named");
		Check(InGame.IsBeastRace("0x000CDD84", null), "the werewolf race");
		Check(InGame.IsBeastRace("0x0200283a", "0x0200283A"), "the vampire lord race as the game resolved it, any letter case");
		Check(!InGame.IsBeastRace("0x00013746", "0x0200283A") && !InGame.IsBeastRace("0x0300283A", "0x0200283A") && !InGame.IsBeastRace(null, null),
			"a normal race, the same low digits at another slot, or nothing are no beast");
		// the wait itself
		var keep = (InGame.TeleportWait, InGame.TeleportShortWait, InGame.TeleportPoll, InGame.DismountEvery);
		try {
			InGame.TeleportWait = InGame.TeleportShortWait = TimeSpan.FromMilliseconds(30);
			InGame.TeleportPoll = TimeSpan.FromMilliseconds(5);
			InGame.DismountEvery = TimeSpan.FromHours(1);
			var asked = 0;
			void Dismount() => ++asked;
			Equal<string?>(null, InGame.WaitUntilFree(() => S(), Dismount, RunLog.Null, CancellationToken.None), "nothing holds it: go on");
			var reads = 0;
			Equal<string?>(null, InGame.WaitUntilFree(() => S(a_mounted: ++reads == 1), Dismount, RunLog.Null, CancellationToken.None), "off the mount: go on");
			Equal(1, asked, "asked to get off once");
			Check(InGame.WaitUntilFree(() => S(a_beast: true), Dismount, RunLog.Null, CancellationToken.None) is { } form && form.Contains("werewolf", StringComparison.Ordinal) && RunnerErrors.Find(form)?.Code == "TR-456", "a form that does not end: the step stops, named, with what to do");
			asked = 0;
			Check(InGame.WaitUntilFree(() => S(a_mounted: true), Dismount, RunLog.Null, CancellationToken.None) is { } mount && mount.Contains("mount", StringComparison.Ordinal) && RunnerErrors.Find(mount)?.Code == "TR-456", "a mount that cannot be left: the same");
			Equal(1, asked, "and it is not asked again and again");
			Equal<string?>(null, InGame.WaitUntilFree(() => S(a_menu: true), Dismount, RunLog.Null, CancellationToken.None), "a menu that does not close: waited out, then on");
			// holds that keep taking turns end too
			InGame.TeleportWait = InGame.TeleportShortWait = TimeSpan.FromMilliseconds(200);
			var turn = 0;
			var turns = System.Diagnostics.Stopwatch.StartNew();
			InGame.WaitUntilFree(() => ++turn % 2 == 0 ? S(a_menu: true) : S(a_mounted: true), Dismount, RunLog.Null, CancellationToken.None);
			Check(turns.Elapsed >= InGame.TeleportWait * 2, "only the wait's own end stops holds that take turns");
			// a form that begins just before that end still gets its own time
			InGame.TeleportWait = InGame.TeleportShortWait = TimeSpan.FromMilliseconds(500);
			var flip = 0;
			var late = System.Diagnostics.Stopwatch.StartNew();
			Equal<string?>(null, InGame.WaitUntilFree(() => late.ElapsedMilliseconds < 900 ? (++flip % 2 == 0 ? S(a_menu: true) : S(a_controlsOff: true)) : late.ElapsedMilliseconds < 1200 ? S(a_beast: true) : S(), Dismount, RunLog.Null, CancellationToken.None), "it ends in time: go on");
			// each hold has its own limit: a menu after a long form still gets its time
			InGame.TeleportWait = TimeSpan.FromSeconds(5);
			InGame.TeleportShortWait = TimeSpan.FromMilliseconds(30);
			var clock = System.Diagnostics.Stopwatch.StartNew();
			Equal<string?>(null, InGame.WaitUntilFree(() => clock.ElapsedMilliseconds < 60 ? S(a_beast: true) : clock.ElapsedMilliseconds < 80 ? S(a_menu: true) : S(), Dismount, RunLog.Null, CancellationToken.None), "both end: go on");
			Check(clock.ElapsedMilliseconds >= 80, "the menu was waited out, not passed on the form's time");
			using var stop = new CancellationTokenSource();
			stop.Cancel();
			Throws<OperationCanceledException>(() => InGame.WaitUntilFree(() => S(a_menu: true), Dismount, RunLog.Null, stop.Token), "a Stop ends the wait");
		} finally {
			(InGame.TeleportWait, InGame.TeleportShortWait, InGame.TeleportPoll, InGame.DismountEvery) = keep;
		}
	}

	static void T_TheRealGameArchiveHoldsItsWords()
	{
		if (Environment.GetEnvironmentVariable("ToolRunnerRealMo2") is not { Length: > 0 } exe) {
			throw new NotNowException("ToolRunnerRealMo2 not set");
		}
		var game = Mo2Instance.Load(exe, Environment.GetEnvironmentVariable("ToolRunnerRealBase")).GameDir;
		var texts = GameWords.TranslationsIn(Path.Combine(game, "Data", "Skyrim - Interface.bsa"));
		Check(texts.Count >= 8, $"every language's file: {texts.Count}");
		var w = GameWords.Of(texts, []);
		Equal(("answered NO", 1), DevBench.DecideBox("This save relies on Creations you have already downloaded but are currently inactive:\nMod.esp\nActivate now?", ["Ja", "Nein"], 2, w), "the German buttons, off the game's own file");
		Check(w.AsksNo("You can also search for missing content in the Creations menu."), "a box's own English text, off that file");
	}

	// a save that did not happen is said in the player's words, and names the way forward
	static void T_ASaveThatDidNotHappenIsSaid()
	{
		var first = InGame.SaveNotMade("Tool Runner - clean save", false);
		Check(first.Contains("clean save", StringComparison.Ordinal) && first.Contains("may be blocking saves", StringComparison.Ordinal) && first.Contains("Force the save", StringComparison.Ordinal),
			"names the save, the likely cause and the setting: " + first);
		var forced = InGame.SaveNotMade("x", true);
		Check(forced.Contains("switched back on", StringComparison.Ordinal) && !forced.Contains("Force the save", StringComparison.Ordinal) && forced.Contains("guided", StringComparison.Ordinal),
			"after the force: what is left to do, not the same advice again: " + forced);
		Check(InGame.SaveWait <= TimeSpan.FromMinutes(5), "a blocked save is said, never waited on for long");
	}

	// Each call into the game held to DevBench's own source (1.43), on a stand-in that answers in its shapes
	static void T_TheGamesAnswersAreReadAsDevBenchGivesThem()
	{
		using var f = new FakeMo2();
		f.WriteSetup(("cleansave", []));
		using var http = new SmallServer();
		var asked = new List<JsonObject>();
		Func<string, (int, string)> answer = _ => (200, "{}");
		_ = http.Serve((path, body) => {
			lock (asked) {
				asked.Add(JsonNode.Parse(body)!.AsObject());
			}
			return answer(path[(path.LastIndexOf('/') + 1)..]);
		});
		var ctx = StepContext(f, "cleansave", new DevBench($"http://127.0.0.1:{http.Port}/api/tool/"));
		using var log = ctx.Log;

		// what it refuses comes with its own reason
		answer = _ => (404, """{"error":"save 'Gone' not found in C:\\Saves","code":404}""");
		var refused = Throws<System.Net.Http.HttpRequestException>(() => ctx.DevBench.Call("game", new { action = "load", name = "Gone" }), "a load it refuses");
		Check(refused.Message.Contains("save 'Gone' not found", StringComparison.Ordinal) && DevBench.RefusedForGood(refused), "its own words, and no use asking again: " + refused.Message);
		answer = _ => (504, """{"error":"main-thread task did not start within 5000ms","code":504}""");
		Check(!DevBench.RefusedForGood(Throws<System.Net.Http.HttpRequestException>(() => ctx.DevBench.Call("inspect", new { kind = "state" }), "a busy game")), "a busy game is asked again");

		// a script's numbers: a decimal one keeps its point, or the game is handed a whole number where it wants a decimal
		answer = _ => (200, """{"called":true,"returned":null,"returnedType":"None"}""");
		ctx.DevBench.PapyrusOn("0x00000014", "ObjectReference", "MoveTo", new { form = "0x00000014" }, -70.0, 0.0, 12.5, 1, true);
		JsonObject call;
		lock (asked) {
			call = asked[^1];
		}
		Equal("{\"form\":\"0x00000014\"},-70.0,0.0,12.5,1,true", string.Join(",", call["args"]!.AsArray().Select(a => a!.ToJsonString())), "the arguments as they go out");
		Check(call["timeoutMs"]?.GetValue<int>() >= 20000, "a script gets longer than DevBench's own three seconds: " + call["timeoutMs"]);

		// a new place is there once the loading screen is gone - it is one of the open menus, no field of its own
		var exe = Path.Combine(f.Root, InGame.GameImage);
		File.Copy(Path.Combine(Environment.SystemDirectory, "PING.EXE"), exe);
		using var game = Process.Start(new ProcessStartInfo(exe, "-n 120 127.0.0.1") { UseShellExecute = false, CreateNoWindow = true })!;
		using var end = new StandIn(game);
		ctx.Control.Started.Add(game.Id);
		var looks = 0;
		answer = tool => tool == "menu"
			? (200, new JsonObject { ["openMenus"] = ++looks is 2 or 3 or 4 ? new JsonArray("HUD Menu", "Loading Menu") : new JsonArray("HUD Menu"), ["messageBoxOpen"] = false, ["registered"] = new JsonArray() }.ToJsonString())
			: (200, """{"playerLoaded":true,"frame":5}""");
		InGame.PlacePoll = TimeSpan.FromMilliseconds(50);
		try {
			InGame.WaitPlace(ctx);
		} finally {
			InGame.PlacePoll = TimeSpan.FromSeconds(3);
		}
		Equal(6, looks, "the loading screen that came up a moment later was waited out");

		// the shader mod's word: Open Shaders under DevBench's own inspect, Community Shaders under its own name
		const string pass = """{"compiling":false,"completedTasks":7,"totalTasks":7,"failedTasks":0,"currentFailedCount":0,"frame_count":9}""";
		answer = tool => tool == "communityshaders.inspect" ? (200, pass) : (400, """{"error":"unknown kind 'shadercache'","code":400}""");
		Check(InGame.ShaderPassNow(ctx) is { Over: true, Total: 7 }, "Community Shaders is heard");
		answer = tool => tool == "inspect" ? (200, pass) : (404, """{"error":"unknown tool","code":404}""");
		Check(InGame.ShaderPassNow(ctx) is { Over: true, Total: 7 }, "Open Shaders is heard");
		answer = _ => (404, "{}");
		Equal(null, InGame.ShaderPassNow(ctx), "no shader mod that says");

		// DevBench moved to another port (its own was taken): found by the file it writes
		answer = _ => (200, """{"frame":5,"pid":1}""");
		var ports = Path.Combine(f.Root, "runtime.json");
		var moved = new DevBench($"http://127.0.0.1:{FreePort()}/api/tool/", ports);
		Check(!moved.Answers(), "nothing says where it is");
		File.WriteAllText(ports, "{\"port\":" + http.Port + "}\n");
		Check(moved.Answers() && moved.Frame() == 5, "found where it says, and asked there from then on");

		// a game behind another window is told to go on; a DevBench that cannot is not asked again, one that is busy is
		answer = _ => (200, """{"alwaysActive":true,"windowFocused":false}""");
		Check(InGame.GoOnBehind(ctx), "told");
		lock (asked) {
			Equal("""{"action":"setAlwaysActive","enabled":true}""", asked[^1].ToJsonString(), "as DevBench takes it");
		}
		answer = _ => (400, """{"error":"unknown action 'setAlwaysActive'","code":400}""");
		Check(InGame.GoOnBehind(ctx), "an older one: once");
		answer = _ => (504, """{"error":"main-thread task did not start within 5000ms","code":504}""");
		Check(!InGame.GoOnBehind(ctx), "a game that stands still: again later");
	}

	static int FreePort()
	{
		using var l = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
		l.Start();
		return ((System.Net.IPEndPoint)l.LocalEndpoint).Port;
	}

	// a game that goes down under a save is said as gone, at once: it was waited on for three minutes and then blamed on a mod
	// that blocks saving. And a DevBench that does not answer in time is never read as the player's Stop
	static void T_AGameThatGoesDownUnderASaveIsSaid()
	{
		using var f = new FakeMo2();
		f.WriteSetup(("cleansave", []));
		var exe = Path.Combine(f.Root, InGame.GameImage);
		File.Copy(Path.Combine(Environment.SystemDirectory, "PING.EXE"), exe);
		Process StartGame() => Process.Start(new ProcessStartInfo(exe, "-n 120 127.0.0.1") { UseShellExecute = false, CreateNoWindow = true })!;

		using var http = new SmallServer();
		Action onSave = () => { };
		_ = http.Serve((_, body) => {
			if (body.Contains("\"save\"", StringComparison.Ordinal)) {
				onSave();
			}
			return "{\"result\":{}}";
		});
		var ctx = StepContext(f, "cleansave", new DevBench($"http://127.0.0.1:{http.Port}/api/tool/"));
		using var log = ctx.Log;
		File.WriteAllText(Path.Combine(ctx.Profile.Dir, "settings.ini"), "[General]\r\nLocalSaves=true\r\n");
		var saves = Path.Combine(ctx.Profile.Dir, "saves");
		Directory.CreateDirectory(saves);

		using (var game = StartGame()) {
			using var end = new StandIn(game);
			ctx.Control.Started.Add(game.Id);
			onSave = game.Kill;
			var sw = Stopwatch.StartNew();
			var e = Throws<StepFailedException>(() => InGame.SaveAndQuit(ctx, "A save"), "the game went down as it saved");
			Check(e.Message.StartsWith("the game closed while it was saving", StringComparison.Ordinal), "said as a game that closed: " + e.Message);
			Check(InTime(sw.Elapsed, TimeSpan.FromSeconds(60)), $"at once, not after the save's whole wait: {sw.Elapsed.TotalSeconds:0} s");
		}

		// the save on disk, the game gone before SKSE's half of it was written: no whole save either
		using (var game = StartGame()) {
			using var end = new StandIn(game);
			ctx.Control.Started.Add(game.Id);
			onSave = () => {
				File.WriteAllText(Path.Combine(saves, "Half a save.ess"), "a save");
				game.Kill();
			};
			var e = Throws<StepFailedException>(() => InGame.SaveAndQuit(ctx, "Half a save"), "the game went down before SKSE's half of the save");
			Check(e.Message.Contains("the game closed", StringComparison.Ordinal) && e.Message.Contains("SKSE", StringComparison.Ordinal), "said: " + e.Message);
		}

		// both halves written, the answer slow to come: a save like any other
		using (var game = StartGame()) {
			using var end = new StandIn(game);
			ctx.Control.Started.Add(game.Id);
			onSave = () => {
				File.WriteAllText(Path.Combine(saves, "A slow save.ess"), "a save");
				File.WriteAllText(Path.Combine(saves, "A slow save.skse"), "its other half");
				Thread.Sleep(17000);
			};
			InGame.SaveAndQuit(ctx, "A slow save");
			Check(game.WaitForExit(5000), "saved, and the game closed");
		}
		onSave = () => { };

		// a call that failed, by what the game does: gone is a game that closed, still there one that hangs
		var refused = new System.Net.Http.HttpRequestException("no answer");
		Check(InGame.LostGame(ctx, refused)?.Message.StartsWith("the game closed while the run worked in it", StringComparison.Ordinal) == true, "gone");
		Check(InGame.LostGame(ctx, new StepFailedException("another failure")) == null, "another failure says itself");
		using (var game = StartGame()) {
			using var end = new StandIn(game);
			ctx.Control.Started.Add(game.Id);
			InGame.LostGameWait = TimeSpan.FromSeconds(1);
			try {
				Check(InGame.LostGame(ctx, refused)?.Message.StartsWith("the game stopped answering", StringComparison.Ordinal) == true, "still there");
			} finally {
				InGame.LostGameWait = TimeSpan.FromSeconds(10);
			}
		}

		Equal("TR-418", RunnerErrors.Find("the game stopped answering, so it was closed: no answer")?.Code, "a game that hangs has its code");
		var gone = RunnerErrors.Find("the game closed while it was saving - no crash report was written");
		Equal("TR-449", gone?.Code, "a game that closed has its code");
		Equal("TR-449", RunnerErrors.Find("the game closed while it was starting - the last box it showed: could not start, ended with exit code 2")?.Code, "what the game's box said chooses nothing");

		// a server that takes the call and never answers it: no answer in time is a failure of the call, never a Stop
		var mute = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
		mute.Start();
		try {
			var silent = new DevBench($"http://127.0.0.1:{((System.Net.IPEndPoint)mute.LocalEndpoint).Port}/api/tool/");
			var e = Throws<System.Net.Http.HttpRequestException>(() => silent.Call("inspect", new { kind = "state" }, 1), "no answer in time");
			Check(e.Message.Contains("1 second", StringComparison.Ordinal) && !Runner.Plain(e).Contains("stopped on request", StringComparison.Ordinal), "said as what it is: " + Runner.Plain(e));
		} finally {
			mute.Stop();
		}
	}

	// a mod that blocks saving: the step says so, or - only when the setup asks for it - switches the game's saving back on and
	// asks once more (a stand-in for DevBench writes the save into the made-up profile's own saves)
	static void T_ABlockedSaveIsForcedOnlyWhenTheSetupSaysSo()
	{
		var keep = InGame.SaveWait;
		InGame.SaveWait = TimeSpan.FromSeconds(1);
		try {
			foreach (var (force, works) in new[] { (false, false), (true, true), (true, false) }) {
				using var f = new FakeMo2();
				File.WriteAllText(Path.Combine(f.ProfileDir, "settings.ini"), "[General]\r\nLocalSaves=true\r\n");
				var saves = Path.Combine(f.ProfileDir, "saves");
				Directory.CreateDirectory(saves);
				using var http = new SmallServer();
				var asked = new List<string>();
				var open = false;
				_ = http.Serve((path, _) => {
					var what = path.Split('/')[^1];
					lock (asked) {
						asked.Add(what);
					}
					if (what == "papyrus") {
						open = works;
					} else if (what == "game" && open) {
						File.WriteAllText(Path.Combine(saves, "Made.ess"), "a save");
						File.WriteAllText(Path.Combine(saves, "Made.skse"), "its co-save");
					}
					return """{"result":{"called":true,"returned":null}}""";
				});
				var setup = f.WriteSetup(("cleansave", new JsonObject()));
				setup.Root["forceSave"] = force;
				setup.Save();
				var ctx = StepContext(f, "cleansave", new DevBench($"http://127.0.0.1:{http.Port}/api/tool/"));
				// (the game stands by, as one with its saving blocked does: one that is gone is said as gone)
				var exe = Path.Combine(f.Root, InGame.GameImage);
				File.Copy(Path.Combine(Environment.SystemDirectory, "PING.EXE"), exe);
				using var game = Process.Start(new ProcessStartInfo(exe, "-n 120 127.0.0.1") { UseShellExecute = false, CreateNoWindow = true })!;
				using var end = new StandIn(game);
				ctx.Control.Started.Add(game.Id);
				try {
					if (works) {
						InGame.SaveAndQuit(ctx, "Made");
						Check(File.Exists(Path.Combine(saves, "Made.ess")), "the save is there after the second try");
					} else {
						Equal(InGame.SaveNotMade("Made", force), Thrown<StepFailedException>(() => InGame.SaveAndQuit(ctx, "Made"), "a save that was not made ends the step").Message, "in words that fit what was tried");
					}
				} finally {
					ctx.Log.Dispose();
				}
				lock (asked) {
					Equal(force ? "game,papyrus,game" : "game", string.Join(",", asked), $"asked to force {force}: saving is switched back on only then, and the save asked for once more");
				}
			}
		} finally {
			InGame.SaveWait = keep;
		}
	}

	// the alerts of a setup that says nothing of them, and of one that does; a step that waits says so again when the setup asks
	static void T_TheAlertsAndTheReminderFollowTheSetup()
	{
		using var f = new FakeMo2();
		var setup = f.WriteSetup(("cleansave", new JsonObject()));
		Equal((true, true, false), (setup.AlertNotification, setup.AlertSound, setup.AlertFlash), "a notification and a sound, no flash");
		foreach (var (toast, sound, flash) in new[] { (false, true, true), (true, false, false), (false, false, false) }) {
			setup.Root["alerts"] = new JsonObject { ["notification"] = toast, ["sound"] = sound, ["flash"] = flash };
			setup.Save();
			var read = Setup.Load(f.SetupFile);
			Equal((toast, sound, flash), (read.AlertNotification, read.AlertSound, read.AlertFlash), "each as the setup says");
		}
		var at = new DateTime(2026, 10, 27, 21, 0, 0);
		Check(!ToolRunner.App.MainViewModel.ReminderDue(0, at, at.AddDays(1)), "no reminder asked for: none, however long it waits");
		Check(!ToolRunner.App.MainViewModel.ReminderDue(2.5, at, at.AddMinutes(2.4)) && ToolRunner.App.MainViewModel.ReminderDue(2.5, at, at.AddMinutes(2.5)), "one every two and a half minutes");
		Check(!ToolRunner.App.MainViewModel.ReminderDue(-1, at, at.AddDays(1)) && !ToolRunner.App.MainViewModel.ReminderDue(1e300, at, at.AddDays(1)), "a number out of range is none");
	}

	// only what each tool's own document says - DynDOLOD.esp and Occlusion.esp last, Occlusion.esp after DynDOLOD.esp,
	// PG_1.esp last but for those, DynDOLOD.esm the last master; Synthesis, PGPatcher.esp and Landscape Fixer have no documented place;
	// always a warning
	static void T_OutputPluginsAreCheckedAgainstTheirDocuments()
	{
		List<Issue> C(params string[] a_order) => PluginPlaces.Check(a_order);
		Equal(0, C("Skyrim.esm", "DynDOLOD.esm", "Some.esp", "Merged Patch.esp", "Synthesis.esp", "PG_1.esp", "DynDOLOD.esp", "Occlusion.esp").Count, "an order by the documents is clean");
		Equal(0, C("Some.esp", "Other.esp").Count, "none of them ticked: nothing to say");
		Equal(0, C("PGPatcher.esp", "LandscapeFixer.esp", "Synthesis.esp", "Some.esp").Count, "no documented place: never warned");
		Check(C("DynDOLOD.esp", "Occlusion.esp").Count == 0 && C("Occlusion.esp", "DynDOLOD.esp").Single().Text.Contains("right after", StringComparison.Ordinal), "Occlusion.esp after DynDOLOD.esp");
		var late = C("DynDOLOD.esp", "Late Mod.esp");
		Check(late.Single().Text.Contains("Late Mod.esp", StringComparison.Ordinal) && !late[0].Blocking, "a plugin after DynDOLOD.esp is named, and only warned about");
		Check(C("PG_1.esp", "Late Mod.esp").Single().Text.Contains("PGPatcher", StringComparison.Ordinal), "a plugin after PG_1.esp");
		Equal(0, C("PG_1.esp", "PG_2.esp", "DynDOLOD.esp", "Occlusion.esp").Count, "PG plugins and the DynDOLOD outputs after them are fine");
		Equal(0, C("PG_1.esp", "AnvilLOD.esp", "AnvilLOD Effects.esp", "Occlusion.esp").Count, "and AnvilLOD's in their place");
		Check(C("PG_1.esp", "PG_2.esp", "Merged Patch.esp").Single().Text.StartsWith("Merged Patch.esp", StringComparison.Ordinal), "a plugin after every PG plugin that must load last: named once");
		Check(C("DynDOLOD.esm", "Late.esm").Single().Text.Contains("Late.esm", StringComparison.Ordinal), "a master after DynDOLOD.esm");
		Check(C("DynDOLOD.esm", "Late.esl").Single().Text.Contains("Late.esl", StringComparison.Ordinal), "a light master after it too");
		Equal(0, C("Early.esm", "DynDOLOD.esm", "Some.esp").Count, "plugins after DynDOLOD.esm are fine");
		// what to move and where, by name
		foreach (var (order, move) in new (string[], string)[] { (["Occlusion.esp", "DynDOLOD.esp"], "move Occlusion.esp below DynDOLOD.esp"), (["DynDOLOD.esp", "Late Mod.esp"], "move Late Mod.esp above DynDOLOD.esp"),
			         (["PG_1.esp", "Late Mod.esp"], "move Late Mod.esp above PG_1.esp"), (["DynDOLOD.esm", "Late.esm"], "move Late.esm above DynDOLOD.esm") }) {
			Check(C(order).Single().Text.EndsWith($" - {move} in the plugin order", StringComparison.Ordinal), C(order)[0].Text);
		}
	}

	// a standard Windows button by its control id, a Qt box's by where it stands; a Mod Organizer in another language
	// answers only what came after the close request
	static void T_ButtonsAreKnownByWhatTheyDo()
	{
		Equal("Yes", Uia.StandardName("6"), "a Windows box's Yes, in any language");
		Equal("No", Uia.StandardName("CommandButton_7"), "a task dialog's No");
		Equal("OK", Uia.StandardName("1"), "OK");
		Equal<string?>(null, Uia.StandardName("9"), "not a standard button");
		Equal<string?>(null, Uia.StandardName("0"), "nor this");
		Equal<string?>(null, Uia.StandardName("mainWindow.closeButton"), "a Qt name is no id");
		Equal<string?>(null, Uia.StandardName(""), "no id at all");
		// the id names a standard button only when the button's words are Windows' own for it, here or in English
		static string Spanish(string a_standard) => a_standard switch { "Yes" => "Sí", "No" => "No", "OK" => "Aceptar", _ => "" };
		Equal("No", Uia.StandardName("CommandButton_7", "&No", Spanish), "its English word, the access mark left out");
		Equal("Yes", Uia.StandardName("6", "Sí", Spanish), "Windows' own word for it");
		Equal<string?>(null, Uia.StandardName("CommandButton_7", "Restart", Spanish), "a program's own button under No's id is no No");
		Equal<string?>(null, Uia.StandardName("1", "Zip and Exit", Spanish), "nor one under OK's id an OK");
		Equal<string?>(null, Uia.StandardName("6", "Ja", Spanish), "a word of another language than Windows' is the program's own");
		Equal<string?>(null, Uia.StandardName("9", "OK", Spanish), "no standard id, whatever it reads");
		Equal("1|0", string.Join("|", Uia.ReadingOrder([(100.0, 50.0), (10.0, 50.0)])), "a row is read left to right");
		Equal("0|1", string.Join("|", Uia.ReadingOrder([(10.0, 50.0), (10.0, 90.0)])), "a column top to bottom");
		Check(!Mo2Control.SpeaksOther("en", "de-DE") && !Mo2Control.SpeaksOther("", "en-US"), "English by its setting, or by Windows when it has none");
		Check(Mo2Control.SpeaksOther("de", "en-US") && Mo2Control.SpeaksOther("", "fr-FR"), "another language by its setting first");
		Check(!Mo2Control.CloseBox("Wirklich beenden?", 2), "a question it cannot read is left for the player");
		Check(Mo2Control.IsJava("javaw.exe") && !Mo2Control.IsJava("xEdit.exe"), "Java is any Java program's");
	}

	// the game's own words for its load boxes, from a game archive laid out as the game's is
	static void T_GameBoxesAreReadInItsOwnLanguage()
	{
		const string German = "$Yes\tJa\r\n$No\tNein\r\n$SaveGameMissingContentActivate\tJetzt aktivieren?\r\n$SaveGameInactiveContent\tDieser Spielstand braucht inaktive Inhalte:\r\n$Other\tEtwas anderes\r\n$SaveGameUnownedContinue\t\r\n";
		var w = GameWords.Of([German], ["Dieser Spielstand braucht fehlende Inhalte. Weiter laden?"]);
		Equal(("answered NO", 1), DevBench.DecideBox("Dieser Spielstand braucht inaktive Inhalte:\nMod.esp\nJetzt aktivieren?", ["Ja", "Nein"], 2, w), "the first box: No, in the game's words");
		Equal(("answered YES", 0), DevBench.DecideBox("Dieser Spielstand braucht fehlende Inhalte. Weiter laden?", ["Ja", "Nein"], 2, w), "the second box: Yes");
		Equal<string?>(null, DevBench.DecideBox("Etwas anderes", ["Ja", "Nein"], 2, w).Answer, "any other box is not answered");
		Equal<string?>(null, DevBench.DecideBox("Dieser Spielstand braucht fehlende Inhalte. Weiter laden?", ["Oui", "Non"], 2, w).Answer, "nor one whose buttons it cannot read");
		Equal(("answered NO", 1), DevBench.DecideBox("Some content is missing, search the Creations menu?", ["Yes", "No"], 2, w), "English still reads");
		Equal(0, GameWords.Of([], []).HasAskYes, "nothing read: nothing known");
		var chinese = GameWords.Of(["$Yes\t是\n$No\t否\n$SaveGameMissingContentActivate\t现在启用吗？\n$SaveGameInactiveContent\t启用？\n"], []);
		Equal(("answered NO", 1), DevBench.DecideBox("现在启用吗？", ["是", "否"], 2, chinese), "a question of six letters is a whole one in Chinese");
		Check(!chinese.AsksNo("启用？"), "one of three could stand inside any box");
		var dir = Path.Combine(Path.GetTempPath(), "Tool Runner test words " + Guid.NewGuid().ToString("N"));
		try {
			Directory.CreateDirectory(Path.Combine(dir, "Data"));
			var other = "something else"u8.ToArray();
			var text = System.Text.Encoding.Unicode.GetPreamble().Concat(System.Text.Encoding.Unicode.GetBytes(German)).ToArray();
			var names = System.Text.Encoding.Latin1.GetBytes("other.txt\0translate_german.txt\0");
			const int FolderName = 11;
			var dataAt = 36 + 24 + FolderName + 2 * 16 + names.Length;
			using (var o = new BinaryWriter(File.Create(Path.Combine(dir, "Data", "Skyrim - Interface.bsa")))) {
				o.Write(0x00415342u);
				o.Write(105u);
				o.Write(36u);
				o.Write(3u);
				o.Write(1);
				o.Write(2);
				o.Write(FolderName - 1);
				o.Write(names.Length);
				o.Write(0u);
				o.Write(1UL);
				o.Write(2);
				o.Write(0u);
				o.Write(0UL);
				o.Write((byte)(FolderName - 1));
				o.Write(System.Text.Encoding.Latin1.GetBytes("interface\0"));
				o.Write(1UL);
				o.Write((uint)other.Length);
				o.Write((uint)dataAt);
				o.Write(2UL);
				o.Write((uint)text.Length);
				o.Write((uint)(dataAt + other.Length));
				o.Write(names);
				o.Write(other);
				o.Write(text);
			}
			var read = GameWords.Read(dir, s => s == "sSaveGameContentIsMissing" ? "Dieser Spielstand braucht fehlende Inhalte. Weiter laden?" : null);
			Equal(1, read.HasAskYes, "the game setting that answered");
			Equal(("answered NO", 1), DevBench.DecideBox("Jetzt aktivieren?", ["Ja", "Nein"], 2, read), "read out of the archive");
			var mod = Path.Combine(dir, "a mod");
			Directory.CreateDirectory(Path.Combine(mod, "Interface"));
			File.WriteAllText(Path.Combine(mod, "Interface", "translate_german.txt"), "$SaveGameMissingContentActivate\tFehlendes jetzt suchen?\r\n", System.Text.Encoding.Unicode);
			var withMod = GameWords.Read(dir, _ => null, [mod, Path.Combine(dir, "not there")]);
			Equal(("answered NO", 1), DevBench.DecideBox("Fehlendes jetzt suchen?", ["Ja", "Nein"], 2, withMod), "a mod's own words for the question");
			Equal(("answered NO", 1), DevBench.DecideBox("Jetzt aktivieren?", ["Ja", "Nein"], 2, withMod), "beside the game's");
			Equal(0, GameWords.Read(Path.Combine(dir, "none"), _ => null).HasAskYes, "a game folder with no archive is no failure");
			File.WriteAllBytes(Path.Combine(dir, "Data", "Skyrim - Interface.bsa"), [1, 2, 3]);
			Equal(0, GameWords.Read(dir, _ => null).HasAskYes, "nor one that does not read");
		} finally {
			Directory.Delete(dir, true);
		}
	}

	// a folder made a moment ago may be held by a virus scanner or the search index: its move is tried again for a few seconds
	static void MoveDir(string a_from, string a_to)
	{
		for (var tries = 0; ; ++tries) {
			try {
				Directory.Move(a_from, a_to);
				return;
			} catch (Exception e) when (tries < 50 && (e is IOException or UnauthorizedAccessException)) {
				Thread.Sleep(100);
			}
		}
	}

	// Root Builder read off Mod Organizer: installed and not switched off - its own settings, or its main switch
	// switched off in the plugin list, or Mod Organizer's Python plugins off - counts as on (a launcher in a Root folder is found
	// through it)
	static void T_RootBuilderIsReadFromModOrganizer()
	{
		using var f = new FakeMo2();
		var ini = Path.Combine(f.Instance, "ModOrganizer.ini");
		var plain = File.ReadAllText(ini);
		Check(!Mo2Instance.Load(f.Exe, f.Instance).RootBuilderOn, "no Root Builder in the plugins folder: not on");
		Directory.CreateDirectory(Path.Combine(f.Instance, "plugins", "rootbuilder"));
		Check(Mo2Instance.Load(f.Exe, f.Instance).RootBuilderOn, "installed and never switched: on (its own default)");
		foreach (var (off, why) in new[] {
			("[PluginPersistance]\r\nRootBuilder\\enabled=false\r\nRootBuilder%20Autobuild\\enabled=true\r\n", "its main switch off in the plugin list, whatever its parts say"),
			("[Plugins]\r\nRootBuilder\\autobuild=false\r\n", "its automatic build switched off"),
			("[Plugins]\r\nRootBuilder\\enabled=false\r\n", "switched off by its own setting"),
			("[PluginPersistance]\r\nPython%20Proxy\\enabled=false\r\n", "Mod Organizer's Python plugins switched off") }) {
			File.WriteAllText(ini, plain + off);
			Check(!Mo2Instance.Load(f.Exe, f.Instance).RootBuilderOn, why + ": not on");
		}
		File.WriteAllText(ini, plain + "[PluginPersistance]\r\nRootBuilder%20Autobuild\\enabled=false\r\nRootBuilder%20Build%20Tool\\enabled=false\r\n");
		Check(Mo2Instance.Load(f.Exe, f.Instance).RootBuilderOn, "a part of it alone switched off: on, as Mod Organizer has it");
		// which way a file goes: the lowest number among those whose patterns hold it; copied before linked before mapped
		foreach (var (set, disk, why) in new[] {
			("", true, "as it comes: all copied"),
			("copyfiles=\r\nlinkfiles=**", true, "all linked"),
			("copyfiles=\r\nusvfsfiles=**", false, "all mapped"),
			("copyfiles=\r\nlinkfiles=\r\nusvfsfiles=", false, "none taken"),
			("copyfiles=*.exe\r\nusvfsfiles=**", true, "its kind copied, the rest mapped"),
			("copyfiles=\"*.dll,*.txt\"\r\nusvfsfiles=**", false, "other kinds copied"),
			("copyfiles=**\r\nusvfsfiles=*.exe\r\nusvfspriority=0", false, "mapping goes first"),
			("copyfiles=**\r\nusvfsfiles=*.exe\r\nusvfspriority=1", true, "a tie goes to copying"),
			("copyfiles=\r\nlinkfiles=skse64_loader.exe\r\nusvfsfiles=**", true, "linked by its name"),
			("copyfiles=r:skse64_.*\r\nusvfsfiles=**", true, "copied by an expression"),
			("exclusions=\"Saves,skse64_loader.exe\"", false, "left out by name") }) {
			File.WriteAllText(ini, plain + "[Plugins]\r\n" + string.Concat(set.Split("\r\n", StringSplitOptions.RemoveEmptyEntries).Select(l => "RootBuilder\\" + l + "\r\n")));
			Equal(disk, Mo2Instance.Load(f.Exe, f.Instance).RootOnDisk("skse64_loader.exe"), $"{why} ({set.Replace("\r\n", "; ", StringComparison.Ordinal)})");
		}
		foreach (var (pattern, rel, held) in new[] { ("**", @"a\b\c.dll", true), ("*.dll", "D3D11.DLL", true), ("*.dll", @"sub\x.dll", false), ("**/*.dll", @"sub\deep\x.dll", true), ("**/*.dll", "x.dll", true), ("sub", @"sub\deep\x.dll", true),
			("sub", "subway.txt", false), ("sub/**", @"sub\x", true), (@"sub\?.txt", @"sub\a.txt", true), ("", "a", false), ("r:.*\\.(exe|dll)$", "a.exe", true), ("r:(", "a", false) }) {
			Equal(held, Mo2Instance.RootMatches(pattern, rel), $"\"{pattern}\" and {rel}");
		}
	}

	// AnvilLOD takes DynDOLOD's place: found like any tool, its step made by New setup - switched off where DynDOLOD is there
	// too, each keeping the other's output off -, and the two never run together
	static void T_AnvilLodIsAStepANewSetupMakes()
	{
		using var f = new FakeMo2();
		foreach (var (mod, exe) in new[] { ("DynDOLOD Tool", "DynDOLODx64.exe"), ("Anvil Tool", "AnvilLOD.exe") }) {
			Directory.CreateDirectory(Path.Combine(f.Mods, mod));
			File.WriteAllText(Path.Combine(f.Mods, mod, exe), "");
		}
		var found = ToolFinder.Find(Mo2Instance.Load(f.Exe, f.Instance), [f.Mods]);
		Equal(ToolFinder.Found.NotListed, found.Single(r => r.Tool.Step == "anvillod").State, "AnvilLOD is one of the tools looked for");
		// with AnvilLOD alone in the list its step is there, with its program and its output - and off: it reads DynDOLOD's rule
		// files, whose folder is not known without DynDOLOD on the list (switched on, every start of the setup stopped on it)
		ToolFinder.AddFound(Mo2Instance.Load(f.Exe, f.Instance), found.Where(r => r.Tool.Step == "anvillod"));
		var alone = SetupMaker.Make(f.Exe, f.Instance, "Test", "Anvil only", f.Data);
		var only = alone.Steps.Single(s => s.Key == "anvillod");
		Check(!only.On && Files.SamePath(Setup.Str(only.Settings, "exe")!, Path.Combine(f.Mods, "Anvil Tool", "AnvilLOD.exe")) && Setup.Str(only.Settings, "output_mod") == "AnvilLOD Output - Test",
			"its step, off, with its program and its output: " + only.Settings.ToJsonString());
		Check(only.Settings["dyndolod"] == null, "DynDOLOD's folder is left for the player to set, never written as nothing");
		// FasterNGIO is found in the mods: a ticked mod's copy before one in a mod that is switched off, wherever each stands in the list
		var lines = File.ReadAllLines(Path.Combine(f.ProfileDir, "modlist.txt")).ToList();
		lines.Insert(1, "-Old Grass Tool");
		File.WriteAllLines(Path.Combine(f.ProfileDir, "modlist.txt"), lines);
		f.Mod("Old Grass Tool");
		File.WriteAllText(Path.Combine(f.Mods, "Old Grass Tool", "FasterNGIO.exe"), "");
		string? Grass() => Setup.Str(SetupMaker.Make(f.Exe, f.Instance, "Test", "Grass", f.Data).Steps.Single(s => s.Key == "grass").Settings, "fasterngio_exe");
		Equal(Path.Combine(f.Mods, "Old Grass Tool", "FasterNGIO.exe"), Grass(), "the only copy there is");
		File.WriteAllText(Path.Combine(f.Mods, "Base Mod", "FasterNGIO.exe"), "");
		Equal(Path.Combine(f.Mods, "Base Mod", "FasterNGIO.exe"), Grass(), "the ticked mod's copy");
		Check(alone.Steps.All(s => s.Key != "dyndolod") && Setup.List(only.Settings, "replaces").Count == 0, "no DynDOLOD: nothing for it to keep off");
		// with both, DynDOLOD's step is on and AnvilLOD's is there, off; each names the other's output
		ToolFinder.AddFound(Mo2Instance.Load(f.Exe, f.Instance), ToolFinder.Find(Mo2Instance.Load(f.Exe, f.Instance), [f.Mods]));
		var both = SetupMaker.Make(f.Exe, f.Instance, "Test", "Both", f.Data);
		var (dyn, anvil) = (both.Steps.Single(s => s.Key == "dyndolod"), both.Steps.Single(s => s.Key == "anvillod"));
		Check(dyn.On && !anvil.On, "DynDOLOD's step is the one switched on");
		Equal("AnvilLOD Output - Test", Setup.List(dyn.Settings, "replaces").Single(), "DynDOLOD keeps AnvilLOD's output off");
		Equal("DynDOLOD Output - Test", Setup.List(anvil.Settings, "replaces").Single(), "and AnvilLOD DynDOLOD's");
		Check(Files.SamePath(Setup.Str(anvil.Settings, "dyndolod")!, Path.Combine(f.Mods, "DynDOLOD Tool")), "AnvilLOD is told where DynDOLOD's rule files are");
		var order = both.Steps.Select(s => s.Key).ToList();
		Check(order.IndexOf("dyndolod") < order.IndexOf("anvillod") && StepCatalog.OrderWarnings(order).Count == 0, "in an order the tools' own rules allow: " + string.Join(", ", order));
		// the two switched on together are refused, with what to do
		var mo2 = Mo2Instance.Load(f.Exe, f.Instance);
		var refused = Preflight.Run(both, mo2, ["dyndolod", "anvillod"]).Where(i => i.Blocking && i.Text.Contains("both switched on", StringComparison.Ordinal)).ToList();
		Check(refused.Count == 1 && RunnerErrors.Find(refused[0].Text)?.Code == "TR-323", "both at once is refused: " + string.Join(" | ", refused.Select(i => i.Text)));
		Check(!Preflight.Run(both, mo2, ["dyndolod"]).Any(i => i.Text.Contains("both switched on", StringComparison.Ordinal)), "one of them is not");
	}

	// a setup from another PC runs here as it is: its folders, programs and entries are this PC's, and what it says to set by hand is only what is left to set
	static void T_ABroughtInSetupIsSetForThisPc()
	{
		using var f = new FakeMo2();
		foreach (var (mod, exe) in new[] { ("DynDOLOD Tool", "DynDOLODx64.exe"), ("DynDOLOD Tool", "TexGenx64.exe"), ("xLODGen Tool", "xLODGenx64.exe"), ("ACMOS Tool", "ACMOS Road Generator.exe"), ("Trees Tool", "TreeLODGen.exe") }) {
			Directory.CreateDirectory(Path.Combine(f.Mods, mod));
			File.WriteAllText(Path.Combine(f.Mods, mod, exe), "");
		}
		ToolFinder.AddFound(Mo2Instance.Load(f.Exe, f.Instance), ToolFinder.Find(Mo2Instance.Load(f.Exe, f.Instance), [f.Mods]));
		var file = Path.Combine(f.Root, "theirs.json");
		File.WriteAllText(file, """
			{ "name": "Theirs", "mo2": { "exe": "C:\\Theirs\\ModOrganizer.exe", "instance": "C:\\Theirs", "profile": "Default" }, "backups": "C:\\Theirs\\Backups", "scratch": "C:\\Theirs\\Scratch",
			  "steps": [ { "step": "xlodgen", "on": true, "settings": { "executable": "Their xLODGen", "output_dir": "C:\\Theirs\\Terrain LOD" } },
			             { "step": "acmos", "on": true, "settings": { "executable": "Their ACMOS", "reads": "C:\\Theirs\\Terrain LOD", "then_move_to_mod": "xLODGen Output" } },
			             { "step": "treelodgen", "on": true, "settings": { "exe": "C:\\Theirs\\TreeLODGen.exe", "dyndolod": "C:\\Theirs\\DynDOLOD", "output_mod": "Trees" } },
			             { "step": "landscapefixer", "on": true, "settings": { "executable": "Their Landscape Fixer", "image": "LandscapeFixer.exe", "output_mod": "LandscapeFixer Output" } },
			             { "step": "texgen", "on": true, "settings": { "executable": "Texgen.exe", "output_dir": "C:\\Theirs\\TexGen_Output", "output_mod": "TexGen Output" } },
			             { "step": "dyndolod", "on": true, "settings": { "executable": "Their DynDOLOD", "output_dir": "C:\\Theirs\\DynDOLOD_Output", "output_mod": "DynDOLOD Output", "preset": "C:\\Theirs\\high.ini" } },
			             { "step": "pandora", "on": true, "settings": { "executable": "Their Pandora", "output_dir": "C:\\Theirs\\Pandora", "output_mod": "Pandora Output" } } ] }
			""");
		var got = SetupShare.BringIn(file, null, Path.Combine(f.Data, "Setups"), true, f.Data, new SetupShare.ForProfile(f.Exe, f.Instance, "Test"));
		var (s, own) = (Setup.Load(got.File!), SetupMaker.Make(f.Exe, f.Instance, "Test", "Theirs", f.Data));
		foreach (var (step, keys) in new[] { ("xlodgen", "executable output_dir"), ("acmos", "executable reads"), ("treelodgen", "exe dyndolod"), ("texgen", "executable output_dir"), ("dyndolod", "executable output_dir") }) {
			foreach (var key in keys.Split(' ')) {
				Equal(Setup.Str(own.StepSettings(step)!, key), Setup.Str(s.StepSettings(step)!, key), $"{step} {key}");
			}
		}
		var issues = Preflight.Run(s, Mo2Instance.Load(f.Exe, f.Instance), ["xlodgen", "acmos", "treelodgen", "texgen"]);
		Check(!issues.Any(i => i.Blocking && RunnerErrors.Find(i.Text)?.Code is "TR-301" or "TR-303"), "nothing of them is left to set: " + string.Join(" | ", issues.Where(i => i.Blocking).Select(i => i.Text)));
		var left = got.Lines.Single(l => l.StartsWith("taken out", StringComparison.Ordinal));
		Check(left.Contains("preset", StringComparison.Ordinal) && left.Contains("Pandora", StringComparison.Ordinal) && left.Split(';').Length == 2, "what is left to set, and no more: " + left);
		Equal("Their Pandora", Setup.Str(s.StepSettings("pandora")!, "executable"), "a tool that is not here is left as it was named");
		Check(got.Lines.Any(l => l.StartsWith("10 setting(s) of its steps", StringComparison.Ordinal)), "how many were set: " + string.Join(" | ", got.Lines));

		// FasterNGIO is this PC's wherever the grass step uses it: named in any letters, or by nothing at all
		var ngio = Path.Combine(f.Mods, "Base Mod", "FasterNGIO.exe");
		File.WriteAllText(ngio, "");
		foreach (var (by, set) in new[] { ("", ngio), ("\"by\": \"fasterngio\", ", ngio), ("\"by\": \" FasterNGIO \", ", ngio), ("\"by\": \"game\", ", (string?)null) }) {
			File.WriteAllText(file, "{ \"name\": \"Grass\", \"mo2\": { \"exe\": \"C:\\\\Theirs\\\\ModOrganizer.exe\", \"instance\": \"C:\\\\Theirs\", \"profile\": \"Default\" }, \"steps\": [ { \"step\": \"grass\", \"on\": true, \"settings\": { " + by + "\"fasterngio_exe\": \"C:\\\\Theirs\\\\FasterNGIO.exe\", \"output_mod\": \"Grass Cache\" } } ] }");
			got = SetupShare.BringIn(file, null, Path.Combine(f.Data, "Setups"), true, f.Data, new SetupShare.ForProfile(f.Exe, f.Instance, "Test"));
			Equal<string?>(set, Setup.Str(Setup.Load(got.File!).StepSettings("grass")!, "fasterngio_exe"), $"with {(by == "" ? "nothing said of it" : by)}");
		}
	}

	// The output a tool made before this setup, under its plain name: switched off by the step that makes it anew. A mod of another name that holds such files
	// is the player's, and only named by the check
	static void T_ANewSetupTakesOverThePlainOldOutputs()
	{
		using var f = new FakeMo2();
		foreach (var exe in new[] { "DynDOLODx64.exe", "TexGenx64.exe", "Synthesis.exe" }) {
			Directory.CreateDirectory(Path.Combine(f.Mods, "Tools"));
			File.WriteAllText(Path.Combine(f.Mods, "Tools", exe), "");
		}
		ToolFinder.AddFound(Mo2Instance.Load(f.Exe, f.Instance), ToolFinder.Find(Mo2Instance.Load(f.Exe, f.Instance), [f.Mods]));
		void Old(string a_mod, string a_file, char a_flag = '+')
		{
			f.Mod(a_mod);
			File.WriteAllText(Path.Combine(f.Mods, a_mod, a_file), "x");
			var list = Path.Combine(f.ProfileDir, "modlist.txt");
			File.WriteAllText(list, a_flag + a_mod + "\r\n" + File.ReadAllText(list));
		}
		string Off(string a_step, string a_pattern = "{output} - {profile}") => string.Join(", ", Setup.List(SetupMaker.Make(f.Exe, f.Instance, "Test", "Mine", f.Data, a_pattern).StepSettings(a_step)!, "replaces"));
		Old("My LOD", "DynDOLOD.esp");
		Equal("", Off("dyndolod"), "a mod of another name is left to the player");
		Old("DynDOLOD Output", "readme.txt");
		Equal("", Off("dyndolod"), "so is one of that name with nothing of DynDOLOD in it");
		File.WriteAllText(Path.Combine(f.Mods, "DynDOLOD Output", "DynDOLOD.esp"), "x");
		Equal("DynDOLOD Output", Off("dyndolod"), "the plain old output is kept off");
		Equal("", Off("texgen") + Off("synthesis"), "by the step that makes it, and by no other");
		Equal("", Off("dyndolod", "{output}"), "a step's own output mod is never one it replaces");
		Old("Synthesis", "Synthesis.esp", '-');
		Equal("", Off("synthesis"), "one that is off already is nobody's business");
	}

	// Nemesis takes Pandora's place for a player who keeps it: found like any tool, its step made by New setup - switched off
	// where Pandora is there too, each keeping the other's output off -, the two never run together; it builds the patches ticked
	// in its window in the window's order, and what it wrote into the overwrite folder is told from what was there
	static void T_NemesisIsAStepANewSetupMakes()
	{
		using var f = new FakeMo2();
		foreach (var (mod, exe) in new[] { ("Pandora Tool", "Pandora Behaviour Engine+.exe"), ("Nemesis Tool", Path.Combine("Nemesis_Engine", "Nemesis Unlimited Behavior Engine.exe")) }) {
			Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(f.Mods, mod, exe))!);
			File.WriteAllText(Path.Combine(f.Mods, mod, exe), "");
		}
		var found = ToolFinder.Find(Mo2Instance.Load(f.Exe, f.Instance), [f.Mods]);
		Equal(ToolFinder.Found.NotListed, found.Single(r => r.Tool.Step == "nemesis").State, "Nemesis is one of the tools looked for");
		ToolFinder.AddFound(Mo2Instance.Load(f.Exe, f.Instance), found);
		var both = SetupMaker.Make(f.Exe, f.Instance, "Test", "Both", f.Data);
		var (pan, nem) = (both.Steps.Single(s => s.Key == "pandora"), both.Steps.Single(s => s.Key == "nemesis"));
		Check(pan.On && !nem.On, "Pandora's step is the one switched on");
		Equal("Nemesis Output - Test", Setup.List(pan.Settings, "replaces").Single(), "Pandora keeps Nemesis's output off");
		Equal("Pandora Output - Test", Setup.List(nem.Settings, "replaces").Single(), "and Nemesis Pandora's");
		Equal("Nemesis Output - Test", Setup.Str(nem.Settings, "output_mod"), "its own output mod");
		var mo2 = Mo2Instance.Load(f.Exe, f.Instance);
		var refused = Preflight.Run(both, mo2, ["pandora", "nemesis"]).Where(i => i.Blocking && i.Text.Contains("both switched on", StringComparison.Ordinal)).ToList();
		Check(refused.Count == 1 && RunnerErrors.Find(refused[0].Text)?.Code == "TR-325", "both at once is refused: " + string.Join(" | ", refused.Select(i => i.Text)));
		Check(!Preflight.Run(both, mo2, ["nemesis"]).Any(i => i.Text.Contains("both switched on", StringComparison.Ordinal)), "one of them is not");
		Equal("TR-326", RunnerErrors.Find("Nemesis has no patches ticked - set it up once ")?.Code, "none ticked comes with what to do");

		// a tool moved or updated since: its old entry is still in the list, first. The one found and added after it is the one a new setup takes
		Directory.Move(Path.Combine(f.Mods, "Pandora Tool"), Path.Combine(f.Mods, "Pandora 5"));
		ToolFinder.AddFound(Mo2Instance.Load(f.Exe, f.Instance), ToolFinder.Find(Mo2Instance.Load(f.Exe, f.Instance), [f.Mods]));
		var moved = SetupMaker.Make(f.Exe, f.Instance, "Test", "Moved", f.Data).Steps.Single(s => s.Key == "pandora");
		var entry = Mo2Instance.Load(f.Exe, f.Instance).Executable(Setup.Str(moved.Settings, "executable")!)!;
		Check(moved.On && Files.SamePath(entry.Binary, Path.Combine(f.Mods, "Pandora 5", "Pandora Behaviour Engine+.exe")), "the entry whose program is there: " + entry.Title + " = " + entry.Binary);
		var dead = Preflight.Run(both, Mo2Instance.Load(f.Exe, f.Instance), ["pandora"]).Single(i => i.Blocking && i.Text.Contains("does not exist", StringComparison.Ordinal)).Text;
		Check(dead.Contains($"\"{entry.Title}\" too, whose program is there", StringComparison.Ordinal) && RunnerErrors.Find(dead)?.Code == "TR-303", "a setup from before is told which entry to take: " + dead);
		// the x64 program before the 32-bit one, wherever each stands in the list
		var ini = Path.Combine(f.Instance, "ModOrganizer.ini");
		foreach (var exe in new[] { "TexGen.exe", "TexGenx64.exe" }) {
			File.WriteAllText(Path.Combine(f.Mods, exe), "");
			File.WriteAllText(ini, ToolFinder.WithExecutable(File.ReadAllText(ini), "My " + exe, Path.Combine(f.Mods, exe), ""));
		}
		Equal("My TexGenx64.exe", Setup.Str(SetupMaker.Make(f.Exe, f.Instance, "Test", "Two", f.Data).Steps.Single(s => s.Key == "texgen").Settings, "executable"), "x64 first");
		Directory.Move(Path.Combine(f.Mods, "Pandora 5"), Path.Combine(f.Mods, "Pandora Tool"));

		// the ticked patches, as the real Nemesis saves them: by the whole text of their rows, spaces and all
		Equal(RealPicks, string.Join("\n", ToolRunner.Steps.NemesisStep.Ticked(RealPicks.Replace("\n", "\r\n", StringComparison.Ordinal) + "\r\n\r\n")), "each ticked row, whole");
		Equal(0, ToolRunner.Steps.NemesisStep.Ticked(null).Count + ToolRunner.Steps.NemesisStep.Ticked("\n").Count, "nothing ticked: nothing to build");

		// what it wrote: new files and changed ones, never the ones it left alone
		var ow = Path.Combine(f.Root, "ow test");
		Directory.CreateDirectory(Path.Combine(ow, "meshes", "actors"));
		Directory.CreateDirectory(Path.Combine(ow, "scripts"));
		Directory.CreateDirectory(Path.Combine(ow, "textures"));
		File.WriteAllText(Path.Combine(ow, "meshes", "actors", "old.hkx"), "old");
		File.WriteAllText(Path.Combine(ow, "meshes", "actors", "kept.hkx"), "kept");
		var before = ToolRunner.Steps.NemesisStep.Snapshot(ow);
		File.WriteAllText(Path.Combine(ow, "meshes", "actors", "old.hkx"), "rewritten");
		File.WriteAllText(Path.Combine(ow, "meshes", "actors", "new.hkx"), "new");
		File.WriteAllText(Path.Combine(ow, "scripts", "FNIS.pex"), "x");
		File.SetLastWriteTimeUtc(Path.Combine(ow, "scripts", "FNIS.pex"), new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc));
		File.WriteAllText(Path.Combine(ow, "textures", "not its.dds"), "x");
		Equal("new.hkx, old.hkx, FNIS.pex", string.Join(", ", ToolRunner.Steps.NemesisStep.Written(before, ToolRunner.Steps.NemesisStep.Snapshot(ow)).Select(Path.GetFileName)),
			"a new file (one copied with its old time too) and a rewritten one, under its own folders only");

		// an error in a log written since the step began stops it; an old log does not
		var log = Path.Combine(ow, "PatchLog.txt");
		File.WriteAllText(log, "[01-01-2026 10:00:00] Processing behavior: 0_master.hkx\r\n[01-01-2026 10:00:01] ERROR(1027): Unable to open file\r\n");
		Equal("[01-01-2026 10:00:01] ERROR(1027): Unable to open file", ToolRunner.Steps.NemesisStep.ErrorIn(log, DateTime.UtcNow.AddMinutes(-1)), "its error line");
		Equal(null, ToolRunner.Steps.NemesisStep.ErrorIn(log, DateTime.UtcNow.AddMinutes(5)), "a log older than the step is not this run's");
		Equal(null, ToolRunner.Steps.NemesisStep.ErrorIn(Path.Combine(ow, "none.txt"), DateTime.MinValue), "no log, no error");
		Equal("SkyrimDataDirectory=C:\\My Game\\Data\r\nMaxAnimation=20000\r\n", ToolRunner.Steps.NemesisStep.WithGame("SkyrimDataDirectory=auto\r\nMaxAnimation=20000\r\n", @"C:\My Game"), "Nemesis is told the game Mod Organizer runs");
		Equal("SkyrimDataDirectory=D:\\Theirs\\Data\\\r\n", ToolRunner.Steps.NemesisStep.WithGame("SkyrimDataDirectory=D:\\Theirs\\Data\\\r\n", @"C:\My Game"), "a folder the player set is left as it is");

		// the files it writes over where they stand loose in a mod (Mod Organizer writes such a change into that mod): kept first
		foreach (var rel in new[] { @"meshes\actors\character\behaviors\0_master.hkx", @"meshes\actors\character\characters\defaultmale.hkx",
			         @"meshes\actors\character\characters female\defaultfemale.hkx", @"meshes\actors\character\_1stperson\behaviors\0_master.hkx",
			         @"meshes\animationdatasinglefile.txt", @"MESHES\AnimationSetDataSingleFile.txt", @"scripts\FNIS.pex", "meshes/actors/horse/behaviors/horsebehavior.hkx",
			         @"scripts\FNIS_aa.pex", @"scripts\Nemesis_AA_Core.pex", @"meshes\actors\canine\behaviors wolf\wolfbehavior.hkx", @"meshes\actors\canine\Characters Dog\dog.hkx" }) {
			Check(ToolRunner.Steps.NemesisStep.IsItsFile(rel), "one of its files: " + rel);
		}
		foreach (var rel in new[] { @"meshes\actors\character\animations\mt_idle.hkx", @"meshes\actors\character\behaviors\notes.txt", @"meshes\armor\behaviors\x.hkx",
			         @"meshes\animations\animationdatasinglefile.txt", @"scripts\source\FNIS.psc", @"scripts\source\FNIS_aa.psc", @"scripts\Nemesis_PCEA_MCM.pex", @"scripts\MyScript.pex", "0_master.hkx", @"textures\behaviors\x.hkx" }) {
			Check(!ToolRunner.Steps.NemesisStep.IsItsFile(rel), "not one of its files: " + rel);
		}
		// what its PCEA patch writes: the plugin it writes into where it stands, its script, the animations it copies in
		foreach (var rel in new[] { "Nemesis PCEA.esp", @"scripts\Nemesis_PCEA_Core.pex", @"meshes\actors\character\Animations\Nemesis_PCEA\PCEA_animations\My Pack\mt_idle.hkx" }) {
			Check(ToolRunner.Steps.NemesisStep.IsItsFile(rel), "one of its PCEA files: " + rel);
		}
		foreach (var rel in new[] { "Other.esp", @"meshes\actors\character\Animations\Nemesis_PCEA\PCEA_animations", @"meshes\actors\character\Animations\Nemesis_PCEA\readme.txt" }) {
			Check(!ToolRunner.Steps.NemesisStep.IsItsFile(rel), "not one of its PCEA files: " + rel);
		}
		File.WriteAllText(Path.Combine(ow, ToolRunner.Steps.NemesisStep.PceaPlugin), "plugin");
		Check(ToolRunner.Steps.NemesisStep.Snapshot(ow).ContainsKey(Path.Combine(ow, ToolRunner.Steps.NemesisStep.PceaPlugin)), "its plugin in overwrite is looked at with the rest");

		// an animation copied over one of the same size and time is still told by its bytes
		var anim = Path.Combine(ow, "meshes", "actors", "same.hkx");
		File.WriteAllText(anim, "aaaa");
		var animAt = new DateTime(2021, 1, 1, 0, 0, 0, DateTimeKind.Utc);
		File.SetLastWriteTimeUtc(anim, animAt);
		var stamped = ToolRunner.Steps.NemesisStep.Snapshot(ow);
		var bytes = ToolRunner.Steps.NemesisStep.Contents([anim]);
		File.WriteAllText(anim, "bbbb");
		File.SetLastWriteTimeUtc(anim, animAt);
		Check(!ToolRunner.Steps.NemesisStep.Written(stamped, ToolRunner.Steps.NemesisStep.Snapshot(ow)).Contains(anim), "by time and size alone it looks untouched");
		Check(ToolRunner.Steps.NemesisStep.Written(stamped, ToolRunner.Steps.NemesisStep.Snapshot(ow), bytes).Contains(anim), "by its bytes it is written");

		// its files left in overwrite by an earlier run stop the step, with what to do: they would win over the new build
		var master = Path.Combine(ow, "meshes", "actors", "character", "behaviors", "0_master.hkx");
		Directory.CreateDirectory(Path.GetDirectoryName(master)!);
		File.WriteAllText(master, "graph");
		var left = ToolRunner.Steps.NemesisStep.InOverwrite(ow);
		Check(left.Contains(master) && !left.Contains(Path.Combine(ow, "meshes", "actors", "old.hkx")) && !left.Any(x => x.EndsWith("not its.dds", StringComparison.Ordinal)),
			"its files in overwrite, only its: " + string.Join(", ", left));
		Equal("TR-329", RunnerErrors.Find(ToolRunner.Steps.NemesisStep.OverwriteRefusal(left.Count))?.Code, "the refusal comes with what to do");

		// Pandora set to use its old output counts as switched on: that output is on during the run, and Nemesis would build on it
		var kept = Setup.FromJson((JsonObject)both.Root.DeepClone(), both.File);
		foreach (var s in kept.Root["steps"]!.AsArray().OfType<JsonObject>()) {
			s["on"] = true;
			if (Setup.Str(s, "step") == "pandora") {
				s[OldOutput.Key] = true;
			}
		}
		Check(kept.KeptSteps.Any(s => s.Key == "pandora"), "Pandora uses its old output");
		var refusedKept = Preflight.Run(kept, mo2, ["nemesis"]).Where(i => i.Blocking && i.Text.Contains("both switched on", StringComparison.Ordinal)).ToList();
		Check(refusedKept.Count == 1 && RunnerErrors.Find(refusedKept[0].Text)?.Code == "TR-325", "Nemesis with Pandora's old output on is refused too");

		// a Pandora that Mod Organizer still lists but whose program is gone never switches Nemesis off in a new setup
		File.Delete(Path.Combine(f.Mods, "Pandora Tool", "Pandora Behaviour Engine+.exe"));
		var gone = SetupMaker.Make(f.Exe, f.Instance, "Test", "Gone", f.Data);
		Check(!gone.Steps.Single(s => s.Key == "pandora").On && gone.Steps.Single(s => s.Key == "nemesis").On, "Nemesis is the one switched on");

		// none ticked is said by the check, before a run parks anything
		var issues = new ToolRunner.Steps.NemesisStep().Check(new CheckContext { Setup = both, Mo2 = mo2, Profile = new Profile(mo2, "Test", () => false) }, new StepSettings(nem.Settings)).ToList();
		Check(issues.Any(i => i.Blocking && i.Text == ToolRunner.Steps.NemesisStep.NoneTicked), "the check says no patches are ticked: " + string.Join(" | ", issues.Select(i => i.Text)));
		var picks = Path.Combine(f.Overwrite, "Nemesis_Engine", "cache", "mod settings");
		Directory.CreateDirectory(Path.GetDirectoryName(picks)!);
		File.WriteAllText(picks, RealPicks + "\n");
		issues = new ToolRunner.Steps.NemesisStep().Check(new CheckContext { Setup = both, Mo2 = mo2, Profile = new Profile(mo2, "Test", () => false) }, new StepSettings(nem.Settings)).ToList();
		Check(!issues.Any(i => i.Text == ToolRunner.Steps.NemesisStep.NoneTicked), "and with the file the real Nemesis writes it does not");
	}

	// what Nemesis v0.84 keeps for two ticked rows (its "cache\mod settings")
	const string RealPicks = "Ultimate Combat / TK Dodge (https://www.nexusmods.com/skyrim/mods/36006)\nThe Ultimate Dodge Mod (https://www.nexusmods.com/skyrim/mods/12345)";
}
