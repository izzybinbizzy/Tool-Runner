// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json.Nodes;
using ToolRunner;
using ToolRunner.Steps;

namespace ToolRunner.Tests;

// Outputs rewritten in place, the room a run needs, settings kept from a tool's window
public static partial class Program
{
	// the compact view's line: what is empty is left out, and a line breaks between its parts, never inside a time or a count
	static void T_TheCompactLineBreaksBetweenItsPartsOnly()
	{
		var line = (string)new ToolRunner.App.JoinNonEmpty().Convert(["step 6 of 13", "", null, "done about 9:21 PM"], typeof(string), null, System.Globalization.CultureInfo.InvariantCulture);
		Equal("step 6 of 13  ·  done about 9:21 PM", line, "two parts, each in one piece");
		Equal("", (string)new ToolRunner.App.JoinNonEmpty().Convert(["", null], typeof(string), null, System.Globalization.CultureInfo.InvariantCulture), "nothing to say: an empty line");
	}

	// the wait for FasterNGIO: its own last line ends it whatever it printed before, and each way it can hang is a failure with
	// its reason - never started, silent for the stall minutes, over the step's time though it goes on writing - or a Stop
	static void T_GrassStallEndsTheStep()
	{
		using var f = new FakeMo2();
		f.WriteSetup(("grass", new JsonObject { ["output_mod"] = "Output A" }));
		var outFile = Path.Combine(f.Root, "output.txt");
		var was = GrassStep.Minute;
		GrassStep.Minute = TimeSpan.FromMilliseconds(300);
		try {
			string Ends(bool a_started, int a_stall, int a_limit, Func<int, string?> a_writes, bool a_stop = false)
			{
				File.Delete(outFile);
				using var stop = new CancellationTokenSource();
				using var done = new CancellationTokenSource();
				var writer = Task.Run(() => {
					for (var i = 0; !done.IsCancellationRequested; ++i) {
						if (a_writes(i) is { } line) {
							File.AppendAllText(outFile, line);
						}
						if (a_stop && i == 5) {
							stop.Cancel();
						}
						Thread.Sleep(30);
					}
				});
				try {
					var ctx = StepContext(f, "grass", a_cancel: stop.Token);
					using var log = ctx.Log;
					GrassStep.WaitForWrapper(ctx, new StepSettings(new JsonObject { ["stall_min"] = a_stall, ["deadline_min"] = a_limit }), outFile, a_started);
					return "";
				} catch (StepFailedException e) {
					return e.Message;
				} catch (OperationCanceledException) {
					return "stopped";
				} finally {
					done.Cancel();
					writer.Wait();
				}
			}
			Equal("", Ends(true, 10, 30, i => i < 8 ? $"cell {i}, a worker ended with exit code 0\r\n" : i == 8 ? "exit code 0\r\n" : null), "its own last line ends the wait");
			// a worker's line read and the wait still going: the wrapper's own last line is held back until the wait has shown it
			// read a worker's, then given - only that ends it
			File.Delete(outFile);
			{
				// (the wait is stopped and waited for however this part ends - before its log, its files and the minute go)
				using var end = new CancellationTokenSource();
				var ctx = StepContext(f, "grass", a_cancel: end.Token);
				using var log = ctx.Log;
				var waiting = Task.Run(() => GrassStep.WaitForWrapper(ctx, new StepSettings(new JsonObject { ["stall_min"] = 10, ["deadline_min"] = 30 }), outFile, true));
				try {
					File.AppendAllText(outFile, "cell 0, a worker ended with exit code 0\r\n");
					bool ReadAWorker() => ctx.Journal.Step("grass")?.Activity?.Contains("a worker ended", StringComparison.Ordinal) == true;
					var looked = Stopwatch.StartNew();
					while (!ReadAWorker() && !waiting.IsCompleted && looked.Elapsed < TimeSpan.FromSeconds(10)) {
						Thread.Sleep(10);
					}
					Check(ReadAWorker(), "the wait read the worker's line");
					// (a look every 10 ms here: many of them)
					Thread.Sleep(150);
					Check(!waiting.IsCompleted, "a worker's \"ended with exit code 0\" does not end the wait");
					File.AppendAllText(outFile, "exit code 0\r\n");
					Check(waiting.Wait(TimeSpan.FromSeconds(10)), "the wrapper's own last line ends it");
				} finally {
					end.Cancel();
					try {
						waiting.Wait(TimeSpan.FromSeconds(10));
					} catch (AggregateException) {
						// (a wait ended by the Stop above, or one that had failed: its end is all that is waited for here)
					}
				}
			}
			Check(Ends(false, 10, 30, _ => null).Contains("did not start FasterNGIO", StringComparison.Ordinal), "nothing started and nothing written: said at once");
			Check(Ends(true, 3, 30, i => i == 0 ? "cell 0\r\n" : null).Contains("wrote nothing for 3 minutes", StringComparison.Ordinal), "silent for the stall minutes");
			Check(Ends(true, 10, 5, i => $"cell {i}\r\n").Contains("passed its 5 minute limit", StringComparison.Ordinal), "still writing when the step's time is up");
			Equal("stopped", Ends(true, 10, 30, i => $"cell {i}\r\n", true), "a Stop ends the wait");
		} finally {
			GrassStep.Minute = was;
		}
	}

	// An output a tool rewrites where it stands in its mod (nothing new lands in overwrite): its old bytes are kept first. The
	// run that finished keeps the new one, an undo puts the old one back with the rest of the mod left alone, and a step that
	// fails half way gets the old one back
	static void T_AnOutputRewrittenInPlaceIsKeptFirst()
	{
		using var f = new FakeMo2();
		var patch = Path.Combine(f.Mods, "Output A", "Synthesis.esp");
		File.WriteAllText(patch, "the old patch");
		StepRegistry.Replace(new FakeStep("synthesis", (ctx, s) => {
			StepKit.KeepInPlace(ctx, s.OutputMod!, "Synthesis.esp");
			File.WriteAllText(patch, "the new patch");
			StepKit.Settled(ctx, s.OutputMod!, [patch]);
			ctx.SetAfter(s.OutputMod!);
		}));
		var setup = f.WriteSetup(("synthesis", new JsonObject { ["output_mod"] = "Output A" }));
		setup.Root["zipBackups"] = false;
		setup.Save();
		var r = Runner.Run(new RunRequest(f.SetupFile, f.Data));
		Equal(RunState.Finished, r.State, "finished: " + r.Verdict);
		Equal("the new patch", File.ReadAllText(patch), "the new patch stands after the run");
		var undo = Runner.Undo(Journal.Load(r.Folder!));
		Equal(RunState.Restored, undo.State, "undone: " + undo.Verdict);
		Equal("the old patch", File.ReadAllText(patch), "an undo puts the old patch back");
		Check(File.Exists(Path.Combine(f.Mods, "Output A", "OutA.esp")), "and the rest of the mod stays where it is");

		StepRegistry.Replace(new FakeStep("synthesis", (ctx, s) => {
			StepKit.KeepInPlace(ctx, s.OutputMod!, "Synthesis.esp");
			File.WriteAllText(patch, "half writ");
			throw new StepFailedException("the tool was closed half way");
		}));
		Thread.Sleep(1100);
		Equal(RunState.Failed, Runner.Run(new RunRequest(f.SetupFile, f.Data)).State, "the run whose tool stopped half way");
		Equal("the old patch", File.ReadAllText(patch), "the half-written patch is replaced by the old one");
	}

	// The player's own cache in Mod Organizer's overwrite (the shader cache, the grass cache) comes back when the step that
	// moved it out fails; it used to stay in the run's backup, and went for good when the backups were pruned
	static void T_ThePlayersCacheInOverwriteComesBackWhenItsStepFails()
	{
		using var f = new FakeMo2();
		var cache = Path.Combine(f.Overwrite, "ShaderCache");
		Directory.CreateDirectory(cache);
		File.WriteAllText(Path.Combine(cache, "old.bin"), "the working cache");
		var fail = true;
		StepRegistry.Replace(new FakeStep("landscapefixer", (ctx, s) => {
			StepKit.ParkDir(ctx, cache, "overwrite ShaderCache (before)", "landscapefixer");
			Check(!File.Exists(Path.Combine(cache, "old.bin")), "(moved out for the step)");
			File.WriteAllText(Path.Combine(cache, "new.bin"), "a new cache");
			if (fail) {
				throw new StepFailedException("the compile failed");
			}
		}));
		var setup = f.WriteSetup(("landscapefixer", []));
		setup.Root["zipBackups"] = false;
		setup.Save();
		var r = Runner.Run(new RunRequest(f.SetupFile, f.Data));
		Equal(RunState.Failed, r.State, "failed");
		Equal("the working cache", File.ReadAllText(Path.Combine(cache, "old.bin")), "the cache the player had is back in overwrite");
		Check(!File.Exists(Path.Combine(cache, "new.bin")), "the half-built one is out of it");
		Check(Directory.EnumerateFiles(f.Backups, "new.bin", SearchOption.AllDirectories).Any(), "and kept in the run's backup, never erased");
		Check(!r.Verdict.Contains("except", StringComparison.Ordinal), "the run says the profile is back as it was: " + r.Verdict);
		fail = false;
		Thread.Sleep(1100);
		var done = Runner.Run(new RunRequest(f.SetupFile, f.Data));
		Equal(RunState.Finished, done.State, done.Verdict);
		Check(File.Exists(Path.Combine(cache, "new.bin")) && !File.Exists(Path.Combine(cache, "old.bin")), "a step that finished keeps what it made");
		Check(Journal.Load(done.Folder!).Parked.Single().Replaced, "and its record says the old cache was replaced");
	}

	// the learned settings of a step are never without a whole set: a new one replaces the old by two renames, and a Keep cut
	// off between them is taken up by the next look
	static void T_LearnedSettingsAreNeverWithoutAWholeSet()
	{
		using var f = new FakeMo2();
		f.WriteSetup(("landscapefixer", new JsonObject { ["output_mod"] = "Output A", ["executable"] = "SomeTool" }));
		var setup = Setup.Load(f.SetupFile);
		var live = Path.Combine(f.Root, "tool.ini");
		File.WriteAllText(live, "first");
		ToolSettings.Keep(setup, "landscapefixer", "SomeTool", [live]);
		var dir = ToolSettings.Folder(setup, "landscapefixer");
		// (moved the way the program moves a folder: a scanner holding a file it just wrote refuses a bare rename for a moment)
		Files.MoveDirectory(dir, dir + " new");
		Check(ToolSettings.Load(setup, "landscapefixer") != null && Directory.Exists(dir) && !Directory.Exists(dir + " new"), "a whole new set left beside the step's folder is taken up");
		Files.MoveDirectory(dir, dir + " old");
		Check(ToolSettings.Load(setup, "landscapefixer") != null && Directory.Exists(dir), "with only the old one left, it stands again");
		File.WriteAllText(live, "second");
		ToolSettings.Keep(setup, "landscapefixer", "SomeTool", [live]);
		Check(!Directory.Exists(dir + " old") && !Directory.Exists(dir + " new"), "a new set leaves no spare beside it");
		Equal("second", File.ReadAllText(Path.Combine(dir, ToolSettings.Load(setup, "landscapefixer")!.Files[0].Stored)), "and holds the new settings");

		// every kept setting lives in the Configs folder beside the Setups folder
		var setups = Path.GetDirectoryName(f.SetupFile)!;
		Check(Files.IsUnder(dir, Path.Combine(Path.GetDirectoryName(setups)!, ToolSettings.ConfigsName)), "kept in Configs beside the setups: " + dir);
		Equal(Path.Combine(setups, "elsewhere", ToolSettings.OtherConfigsName), ToolSettings.ConfigsDir(Path.Combine(setups, "elsewhere")), "a setup kept elsewhere has Setup Configs beside it");
		// a setup kept in the data folder itself never shares its folder with the setup of the same name in Setups
		var data = Path.GetDirectoryName(setups)!;
		Check(!Files.SamePath(ToolSettings.SetupConfigs(Path.Combine(data, "Test.json")), ToolSettings.SetupConfigs(Path.Combine(setups, "Test.json"))), "two setups of one name in two folders keep two sets");
		// a set an older version kept beside the setups moves into Configs the first time it is asked for, and nothing of it is lost
		var other = Setup.FromJson((JsonObject)setup.Root.DeepClone(), Path.Combine(setups, "Other.json"));
		var olderSet = Path.Combine(setups, "learned settings", Path.GetFileNameWithoutExtension(other.File), "landscapefixer");
		Directory.CreateDirectory(Path.Combine(olderSet, "files"));
		File.Copy(Path.Combine(dir, "learned.json"), Path.Combine(olderSet, "learned.json"), true);
		File.Copy(Path.Combine(dir, ToolSettings.Load(setup, "landscapefixer")!.Files[0].Stored), Path.Combine(olderSet, ToolSettings.Load(setup, "landscapefixer")!.Files[0].Stored), true);
		Check(ToolSettings.Load(other, "landscapefixer") != null, "an older set is read");
		Check(!Directory.Exists(Path.Combine(setups, "learned settings")) && Directory.Exists(ToolSettings.Folder(other, "landscapefixer")), "from Configs, the old folder gone");

		// a tool whose window saved nothing new: the settings file it keeps is kept as it stands
		var tool = Path.Combine(f.Root, "ACMOS");
		Directory.CreateDirectory(tool);
		File.WriteAllText(Path.Combine(tool, "config.ini"), "[DEFAULT]");
		var mo2 = Mo2Instance.Load(f.Exe, f.Instance);
		Equal(Path.Combine(tool, "config.ini"), string.Join("|", ToolSettings.KnownFiles(mo2, new StepSettings([]), Path.Combine(tool, "ACMOS Road Generator.exe"), "acmos")), "ACMOS's config.ini is known");
		// a tool that keeps no file is its own catalog entry, never told to save
		Equal("TR-436", RunnerErrors.Find($"TexGen {ToolSettings.SavedNothing} - {ToolSettings.NoKnownFile}")?.Code, "a tool that keeps no settings file");
		Check(RunnerErrors.Find($"FasterNGIO {ToolSettings.SavedNothing} - {ToolSettings.NoKnownFile}")?.Todo.Contains("never set up", StringComparison.Ordinal) == true, "and what a FasterNGIO never set up does");
		// the two switches they name are on Settings' Advanced page
		foreach (var code in new[] { "TR-420", "TR-428" }) {
			Check(RunnerErrors.All.Single(e => e.Code == code).Todo.Contains("Settings > Advanced >", StringComparison.Ordinal), code + " names the page its switch is on");
		}
		Check(!File.Exists(Path.Combine(SourceDir(), "ToolSettings.cs")) || File.ReadAllText(Path.Combine(SourceDir(), "ToolSettings.cs")).Contains("\"" + ToolSettings.NoKnownFile + "\"", StringComparison.Ordinal), "its failure says the same words as NoKnownFile");
		Equal(0, ToolSettings.KnownFiles(mo2, new StepSettings([]), Path.Combine(tool, "ACMOS Road Generator.exe"), "texgen").Count, "a file another tool keeps is not this one's");
	}

	// A setup file comes from anywhere: what it gives as a mod's name must be one plain folder name (a path there once had a
	// folder of the player's emptied into the run's backup), an imported one brings no command to run, and a run's preview names
	// the commands a setup runs
	static void T_ASetupFromElsewhereCannotNameAFolderAsAMod()
	{
		using var f = new FakeMo2();
		StepRegistry.Replace(new FakeStep("landscapefixer", (ctx, s) => throw new InvalidOperationException("must not run")));
		var bad = f.WriteSetup(("landscapefixer", new JsonObject { ["output_mod"] = @"..\..\profiles\Test" }));
		Check(bad.Problems().Any(p => p.Contains("not a mod's name", StringComparison.Ordinal)), "said as a problem of the setup: " + string.Join("; ", bad.Problems()));
		var before = f.Text("modlist.txt");
		var r = Runner.Run(new RunRequest(f.SetupFile, f.Data));
		Check(r.State == RunState.Failed && r.Verdict.Contains("not a mod's name", StringComparison.Ordinal), "a run is refused: " + r.Verdict);
		Equal(before, f.Text("modlist.txt"), "the mod list was not touched");
		Check(!File.Exists(Path.Combine(f.ProfileDir, "meta.ini")), "and nothing was written into the folder it named");
		foreach (var name in new[] { @"C:\Users\x\Documents", "a/b", "..", ".", "ends with a dot.", "ends with a space ", "a:b", "" }) {
			Check(!Setup.PlainName(name), "not a mod's name: \"" + name + "\"");
		}
		foreach (var name in new[] { "Output A", "DynDOLOD Output - My Profile", "Größe (v1.2) ж", "PG_1" }) {
			Check(Setup.PlainName(name), "a mod's name: " + name);
		}
		var nested = f.WriteSetup(
			("shaders", new JsonObject { ["caches"] = new JsonArray(new JsonObject { ["shader_mod"] = "Shaders", ["output_mod"] = @"x\y" }) }),
			("landscapefixer", new JsonObject { ["output_mod"] = "Output A", ["replaces"] = new JsonArray("fine", @"..\up") }));
		Equal(2, nested.Problems().Count(p => p.Contains("not a mod's name", StringComparison.Ordinal)), "a cache's mod and a list's entry are checked too: " + string.Join("; ", nested.Problems()));

		var own = f.WriteSetup(("landscapefixer", new JsonObject { ["output_mod"] = "Output A" }));
		own.Root["beforeRun"] = new JsonArray("prepare.cmd");
		own.Root["afterRun"] = new JsonArray("restore.cmd", "tidy up");
		var lines = RunPreview.Build(own, Mo2Instance.Load(f.Exe, f.Instance), Runner.Plan(own, null, null, null)).Lines(_ => null);
		Check(lines.Any(l => l.Contains("before the first step: prepare.cmd", StringComparison.Ordinal)) && lines.Any(l => l.Contains("after the run: tidy up", StringComparison.Ordinal)),
			"the preview names the setup's own commands: " + string.Join(" | ", lines));
		Equal(3, own.TakeOutCommands(), "a setup brought in from elsewhere has its commands taken out");
		Check(own.BeforeRun.Count == 0 && own.AfterRun.Count == 0, "none is left");
	}

	// "run again from the failed step" is a new run: the place the player stood at before the clean save is taken from the run
	// that made that save (without it the final save was made in the test cell)
	static void T_ARetryFindsThePlaceTheCleanSaveCameFrom()
	{
		using var f = new FakeMo2();
		f.WriteSetup(("landscapefixer", []));
		var p = ProfileOf(f);
		File.WriteAllText(Path.Combine(p.Dir, "settings.ini"), "[General]\r\nLocalSaves=true\r\n");
		var saves = InGame.SavesDir(p);
		Directory.CreateDirectory(saves);
		var save = Path.Combine(saves, InGame.SaveClean + ".ess");
		File.WriteAllText(save, "");
		var written = DateTime.Now.AddHours(-2);
		File.SetLastWriteTime(save, written);
		var mine = Setup.Load(f.SetupFile);
		var made = new Journal { Id = "made", Folder = Path.Combine(Runner.RunsDir(f.Data), "2026-01-01 the run that made it"), Profile = "Test", State = RunState.Failed,
			Mo2Exe = mine.Mo2Exe, Mo2Instance = mine.Mo2Instance,
			Started = written.AddMinutes(-10), ReturnMarker = "FF000801",
			Steps = [new StepRecord { Key = "cleansave", State = StepState.Done, Started = written.AddMinutes(-8), Ended = written.AddSeconds(40) }] };
		Directory.CreateDirectory(made.Folder);
		made.Save();
		var ctx = StepContext(f, "landscapefixer");
		try {
			Equal<string?>("FF000801", InGame.MarkerOfCleanSave(ctx), "the place on record in the run whose clean save it is");
			// a profile of the same name under another Mod Organizer is another profile
			made.Mo2Instance = Path.Combine(f.Root, "Another MO2");
			made.Save();
			Equal<string?>(null, InGame.MarkerOfCleanSave(ctx), "never the place of a run of another Mod Organizer");
			made.Mo2Instance = mine.Mo2Instance;
			made.Save();
			File.SetLastWriteTime(save, written.AddHours(1));
			Equal<string?>(null, InGame.MarkerOfCleanSave(ctx), "never the place of a run that made another clean save");
		} finally {
			ctx.Log.Dispose();
		}
	}

	// what a tool or the game does is said in words: one that ends the moment it started, one that stops while it loads, an add-on
	// whose program was swapped under an unchanged file, a small cache that is still whole
	static void T_WhatAToolDidIsSaidInWords()
	{
		Throws<StepFailedException>(() => Mo2Control.Open(999999, "The tool").Dispose(), "a tool that ended at once");
		try {
			Mo2Control.Open(999999, "The tool").Dispose();
		} catch (StepFailedException e) {
			Check(e.Message.Contains("The tool started and ended at once", StringComparison.Ordinal), "in words, never .NET's own: " + e.Message);
		}
		Equal<string?>("[00:03] Background Loader: Fatal: <EOSError: System Error.  Code: 2.>", XLodGenStep.LoadError("[00:01] Background Loader: loading \"Skyrim.esm\"...\r\n[00:03] Background Loader: Fatal: <EOSError: System Error.  Code: 2.>\r\n"),
			"the loader's own line when it stopped");
		Equal<string?>(null, XLodGenStep.LoadError("[00:01] Background Loader: loading \"Skyrim.esm\"...\r\n[00:09] Background Loader: finished\r\nErrors were found in 0 records\r\n"), "none in a log of a load that went well");

		using var f = new FakeMo2();
		var modDir = Path.Combine(f.Mods, "Base Mod");
		Directory.CreateDirectory(Path.Combine(modDir, "tools"));
		Directory.CreateDirectory(Path.Combine(modDir, Brand.Name));
		var program = Path.Combine(modDir, "tools", "MyPatcher.exe");
		File.WriteAllText(program, "the program the player allowed");
		var file = Path.Combine(modDir, Brand.Name, "my patcher.json");
		File.WriteAllText(file, """{ "schema": 1, "name": "My Patcher", "author": "A Modder", "program": "tools/MyPatcher.exe", "output": "My Patcher Output" }""");
		var allowed = AddOns.Read(file, modDir)!;
		Check(allowed.Says(Reasons.English).Contains("KB, last changed", StringComparison.Ordinal), "the question shows the program's size and day: " + allowed.Says(Reasons.English));
		File.WriteAllText(program, "another program under the same file");
		Check(AddOns.Read(file, modDir)!.Hash != allowed.Hash, "a program swapped under an unchanged add-on file is not what was allowed");
		File.WriteAllText(program, "the program the player allowed");
		Equal(allowed.Hash, AddOns.Read(file, modDir)!.Hash, "the same file and the same program: the same fingerprint");
		// a .NET program: its .exe is a starter that never changes, what it does stands beside it
		var code = Path.Combine(modDir, "tools", "MyPatcher.dll");
		File.WriteAllText(code, "what it does");
		File.WriteAllText(Path.Combine(modDir, "tools", "settings.ini"), "a=1");
		var whole = AddOns.Read(file, modDir)!;
		File.WriteAllText(Path.Combine(modDir, "tools", "settings.ini"), "a=2");
		Equal(whole.Hash, AddOns.Read(file, modDir)!.Hash, "its settings are the player's to change");
		File.WriteAllText(code, "something else");
		Check(AddOns.Read(file, modDir)!.Hash != whole.Hash, "the .dll swapped under an unchanged starter is not what was allowed");
		File.Move(code, Path.Combine(modDir, "tools", "Other.dll"));
		File.WriteAllText(Path.Combine(modDir, "tools", "Other.dll"), "what it does");
		Check(AddOns.Read(file, modDir)!.Hash != whole.Hash, "nor the same code under another name");
		using (AddOns.Hold(program)) {
			Throws<IOException>(() => File.WriteAllText(Path.Combine(modDir, "tools", "Other.dll"), "x"), "and it is held with the program until that runs");
		}
	}

	// A game with no shader mod has no shader compile to wait for (a profile on ENB sat five minutes at the main menu at each
	// start); a plugin's flags are read from its file again only when the file changed; a log's last lines are read without the
	// megabytes before them
	static void T_NothingIsWaitedForOrReadThatIsNotThere()
	{
		using var f = new FakeMo2();
		f.WriteSetup(("landscapefixer", []));
		var ctx = StepContext(f, "landscapefixer");
		var logs = Path.Combine(f.Root, "SKSE logs");
		Directory.CreateDirectory(logs);
		try {
			var started = DateTime.Now;
			Check(!InGame.ShaderModHere(ctx, [logs], started), "no shader plugin, no shader log: nothing to wait for");
			var plugins = Path.Combine(f.Mods, "Base Mod", "SKSE", "Plugins");
			Directory.CreateDirectory(plugins);
			File.WriteAllText(Path.Combine(plugins, "CommunityShaders.dll"), "");
			Check(InGame.ShaderModHere(ctx, [logs], started), "a ticked mod ships the shader plugin");
			File.Delete(Path.Combine(plugins, "CommunityShaders.dll"));
			File.WriteAllText(Path.Combine(plugins, "SomethingElse.dll"), "");
			Check(!InGame.ShaderModHere(ctx, [logs], started), "another plugin is no shader mod");
			File.WriteAllText(Path.Combine(logs, "OpenShaders.log"), "started");
			Check(InGame.ShaderModHere(ctx, [logs], started), "a shader log this start wrote says there is one, whatever its plugin is called");
			Check(!InGame.ShaderModHere(ctx, [logs], DateTime.Now.AddHours(1)), "a log from before this start says nothing");
		} finally {
			ctx.Log.Dispose();
		}

		var plugin = Path.Combine(f.Root, "Flagged.esp");
		FakeMo2.Plugin(plugin, true);
		Check(Plugins.IsMaster(plugin) && Plugins.IsMaster(plugin), "a master-flagged plugin, asked twice");
		FakeMo2.Plugin(plugin, false);
		File.SetLastWriteTimeUtc(plugin, DateTime.UtcNow.AddSeconds(5));
		Check(!Plugins.IsMaster(plugin), "the file changed: its flag is read again, not remembered");

		var log = Path.Combine(f.Root, "big.log");
		File.WriteAllText(log, string.Concat(Enumerable.Range(0, 20000).Select(i => $"[12:00:00] line {i} of a long shader log\n")) + "the last line\n");
		var tail = Files.ReadSharedTailText(log, 4096);
		Check(tail.Length <= 4096 && tail.EndsWith("the last line\n", StringComparison.Ordinal) && tail.StartsWith("[12:00:00] line ", StringComparison.Ordinal), "the end of a long log, from a whole line: " + tail[..Math.Min(60, tail.Length)]);
		var brief = Path.Combine(f.Root, "short.log");
		File.WriteAllText(brief, "short\n");
		Equal("short\n", Files.ReadSharedTailText(brief, 4096), "a short one is read whole");
	}

	// ------------------------------------------------------------------ Tool Runner 1.0: rotation, the forecast, the catalog, the dry run, the summary, status, JSON
	// a file the program only ever adds to (its crash notes) is kept to a size: the older lines move beside it, the one before that goes
	static void T_AFileThatOnlyGrowsIsRolled()
	{
		using var f = new FakeMo2();
		var notes = Path.Combine(f.Root, "crash.txt");
		var older = Path.Combine(f.Root, "crash (older).txt");
		Files.AppendCapped(notes, new string('a', 600) + "\n", 1000);
		Check(!File.Exists(older), "under its size nothing moves");
		Files.AppendCapped(notes, new string('b', 600) + "\n", 1000);
		Check(File.Exists(older) && File.ReadAllText(older).StartsWith('a'), "past its size the old notes move beside it");
		Check(File.ReadAllText(notes).StartsWith('b') && new FileInfo(notes).Length < 1000, "and the file starts again with the newest");
		Files.AppendCapped(notes, new string('c', 600) + "\n", 1000);
		Check(File.ReadAllText(older).StartsWith('b') && File.ReadAllText(notes).StartsWith('c'), "the one before goes: the two never hold more than twice the size");
		// held by another program right now: added to as it is (never a lost note), rolled the next time
		using (new FileStream(notes, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)) {
			Files.AppendCapped(notes, new string('d', 600) + "\n", 1000);
		}
		Check(File.ReadAllText(notes).StartsWith('c') && File.ReadAllText(notes).Contains('d'), "a held file still takes the note");
		Files.AppendCapped(notes, "e\n", 1000);
		Check(File.ReadAllText(notes) == "e\n" && File.ReadAllText(older).Contains('d'), "and is rolled once it is free");
		Equal(512L * 1024, ToolRunner.App.App.CrashNotesMost, "the crash notes are kept to half a megabyte");
	}

	// the bug reports a player made pile up in a folder they never open: only the newest few of the program's own stay
	static void T_OnlyTheNewestBugReportsStay()
	{
		using var f = new FakeMo2();
		var dir = Path.Combine(f.Root, "Bug reports");
		Directory.CreateDirectory(dir);
		for (var d = 1; d <= 12; ++d) {
			var old = Path.Combine(dir, $"{(d % 2 == 0 ? Brand.Name : Brand.OldNames[0])} bug report 2026-01-{d:00} 00-00-00.zip");
			File.WriteAllText(old, "x");
			File.SetLastWriteTimeUtc(old, new DateTime(2026, 1, d, 0, 0, 0, DateTimeKind.Utc));
		}
		File.WriteAllText(Path.Combine(dir, "my own notes.zip"), "x");
		var made = BugReport.Make(f.Data, null, dir, "1.0");
		var left = Directory.GetFiles(dir).Select(p => Path.GetFileName(p)).ToList();
		Equal(BugReport.Kept + 1, left.Count, "the newest of its own and the player's own file: " + string.Join(" | ", left));
		Check(left.Contains(Path.GetFileName(made)) && left.Contains("my own notes.zip"), "the new one stays, and a file that is not the program's is never touched");
		Check(!left.Any(n => n.Contains("2026-01-01", StringComparison.Ordinal) || n.Contains("2026-01-03", StringComparison.Ordinal)) && left.Any(n => n.Contains("2026-01-12", StringComparison.Ordinal)),
			"the oldest went, under whichever of its names they were made");
	}

	// the room a run takes, added up per disk: the new output where its tool writes it, the old one in the backup, the extras apart
	static void T_TheForecastAddsUpEachDisk()
	{
		using var f = new FakeMo2();
		var scratch = Path.Combine(f.Root, "Scratch");
		// Synthesis writes through Mod Organizer; xLODGen fills a folder ACMOS turns into a mod; DynDOLOD writes a folder of its own first
		var setup = f.WriteSetup(
			("synthesis", new JsonObject { ["output_mod"] = "Output A" }),
			("xlodgen", new JsonObject { ["output_dir"] = Path.Combine(scratch, "lod") }),
			("acmos", new JsonObject { ["output_mod"] = "Output B", ["reads"] = Path.Combine(scratch, "lod") }),
			("dyndolod", new JsonObject { ["output_mod"] = "Needs B", ["output_dir"] = Path.Combine(scratch, "dyn") }),
			("texgen", new JsonObject { ["output_mod"] = "Never Built", ["output_dir"] = Path.Combine(scratch, "tex") }));
		var mo2 = Mo2Instance.Load(f.Exe, f.Instance);
		const long gb = 1L << 30;
		var sizes = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase) { [mo2.ModDir("Output A")] = 2 * gb, [mo2.ModDir("Output B")] = 10 * gb, [mo2.ModDir("Needs B")] = 20 * gb };
		long Size(string a_dir) => sizes.GetValueOrDefault(a_dir);
		static long Grown(long a_size) => a_size + a_size * 10 / 100;
		var free = 100 * gb;
		DiskForecast On(Func<string, string> a_volume, IReadOnlyList<Setup.StepEntry>? a_todo = null) =>
			DiskForecast.Build(setup, mo2, a_todo ?? setup.EnabledSteps, new DiskForecast.Probes(a_volume, _ => free, Size));

		// everything on one disk: one more copy of each output it remakes
		var one = On(_ => "X");
		Equal(1, one.Disks.Count, "one disk");
		Equal(Grown(2 * gb) + Grown(10 * gb) + Grown(20 * gb), one.Disks[0].Needs, "the three outputs, each a tenth bigger than last time");
		Equal(one.Disks[0].Needs + 32 * gb, one.Disks[0].Wants, "and the pack at the end wants the old ones' size once more");
		Check(one.NotKnown.SequenceEqual(["Never Built"]), "an output never built is named, not guessed: " + string.Join(", ", one.NotKnown));
		Check(!one.Issues().Any(), "100 GB free: nothing to say");
		// a first run has no size to go by: a disk with little room is told of, and never stops the start
		var first = setup.EnabledSteps.Where(s => s.Key == "texgen").ToList();
		Check(!On(_ => "X", first).Issues().Any(), "plenty of room for an output nobody has measured: nothing to say");
		free = 3 * gb;
		Check(On(_ => "X", first).Issues().Single() is { Blocking: false } little && little.Text.Contains("Never Built", StringComparison.Ordinal) && little.Text.Contains(DiskForecast.Size(3 * gb), StringComparison.Ordinal),
			"3 GB for one: told, never stopped - " + string.Join(" | ", On(_ => "X", first).Issues().Select(i => i.Text)));
		Check(!On(_ => "X", first).Lines().Any(l => l.Contains("floor", StringComparison.Ordinal)), "and nothing is said to stand in for its size");
		free = 40 * gb;
		var tight = one = On(_ => "X");
		Check(tight.Issues().Single() is { Blocking: false } note && note.Text.Contains("packing the old outputs", StringComparison.Ordinal), "room for the run but not its extras: told, never stopped");
		free = 30 * gb;
		var full = On(_ => "X").Issues().ToList();
		Check(full.Single() is { Blocking: true } stop && stop.Text.Contains("not enough room on", StringComparison.Ordinal) && stop.Text.Contains(DiskForecast.Size(30 * gb) + " is free", StringComparison.Ordinal), "a run that will not fit is stopped, with the numbers");
		Check(On(_ => "X").Issues(false).All(i => !i.Blocking), "a setup that asks to be told only is not stopped");
		// (35.2 GB with nothing packed: told below a quarter more than that, and no longer above it)
		var packs = setup.Root["zipBackups"]?.DeepClone();
		setup.Root["zipBackups"] = false;
		free = 36 * gb;
		Check(On(_ => "X").Issues().Single() is { Blocking: false } close && close.Text.Contains("will be nearly full during this run", StringComparison.Ordinal) && close.Text.Contains(DiskForecast.Size(36 * gb), StringComparison.Ordinal),
			"a disk that only just holds the run is told: " + string.Join(" | ", On(_ => "X").Issues().Select(i => i.Text)));
		free = 45 * gb;
		Check(!On(_ => "X").Issues().Any(i => i.Text.Contains("nearly full", StringComparison.Ordinal)), "one with a quarter to spare is not: " + string.Join(" | ", On(_ => "X").Issues().Select(i => i.Text)));
		setup.Root.Remove("zipBackups");
		if (packs != null) {
			setup.Root["zipBackups"] = packs;
		}
		free = 100 * gb;

		// the backup on a disk of its own: the old outputs are copied there, and the mods' disk needs room only where a tool writes
		string Apart(string a_p) => Files.IsUnder(a_p, f.Backups) ? "B" : "M";
		var two = On(Apart);
		var b = two.Disks.Single(d => d.Key == "B");
		var m = two.Disks.Single(d => d.Key == "M");
		Equal(32 * gb, b.Needs, "the old outputs, kept in the backup");
		Equal(64 * gb, b.Wants, "and the pack beside them");
		Equal(Grown(10 * gb) + Grown(20 * gb), m.Needs, "the two tools that write a folder of their own first");
		Equal(m.Needs + Grown(2 * gb), m.Wants, "a tool that writes through Mod Organizer may need its room for a moment: wanted, never what stops a start");

		// the tools' folders on a third disk
		string Three(string a_p) => Files.IsUnder(a_p, f.Backups) ? "B" : Files.IsUnder(a_p, scratch) ? "S" : "M";
		var three = On(Three);
		Equal(Grown(10 * gb) + Grown(20 * gb), three.Disks.Single(d => d.Key == "S").Needs, "what the tools write");
		Equal(0L, three.Disks.Single(d => d.Key == "M").Needs, "the mods' disk only swaps old for new");

		// the tools' folders apart, the backup beside the mods: the new output lands beside the old one
		string Two(string a_p) => Files.IsUnder(a_p, scratch) ? "S" : "M";
		var beside = On(Two);
		Equal(Grown(2 * gb) + Grown(10 * gb) + Grown(20 * gb), beside.Disks.Single(d => d.Key == "M").Needs, "every new output beside its old one");

		// xLODGen run alone still counts the terrain LOD it writes (the mod is the road painter's)
		var alone = On(Three, setup.EnabledSteps.Where(s => s.Key == "xlodgen").ToList());
		Equal(Grown(10 * gb), alone.Disks.Single(d => d.Key == "S").Needs, "its folder fills with a terrain LOD the size of the last one");

		var lines = one.Lines();
		Check(lines[0].StartsWith("Room on disk", StringComparison.Ordinal) && lines.Any(l => l.Contains("not known yet for Never Built", StringComparison.Ordinal)), "in words: " + string.Join(" | ", lines));
	}

	// the check before a run stops one that will not fit - unless the setup asks to be told only
	static void T_ARunThatWillNotFitIsNotStarted()
	{
		using var f = new FakeMo2();
		var ran = false;
		StepRegistry.Replace(new FakeStep("landscapefixer", (ctx, s) => {
			ran = true;
			WriteOutput(ctx, "landscapefixer", "Output A", "OutA.esp");
		}));
		var setup = f.WriteSetup(("landscapefixer", new JsonObject { ["output_mod"] = "Output A" }));
		var keep = DiskForecast.Real;
		try {
			// the output was 8 GB the last time, and its disk has 5 GB
			DiskForecast.Real = keep with { SizeOf = _ => 8L << 30, Free = _ => 5L << 30 };
			var r = Runner.Run(new RunRequest(f.SetupFile, f.Data));
			Check(r.Folder == null && !ran && r.Verdict.Contains("not enough room on", StringComparison.Ordinal), "refused before anything ran: " + r.Verdict);
			Equal("TR-205", Explain.For("", r.Verdict)?.Code, "and the catalog says what to do");
			setup.Root["diskForecastStops"] = false;
			setup.Save();
			r = Runner.Run(new RunRequest(f.SetupFile, f.Data));
			Check(r.State == RunState.Finished && ran, "told only: the run goes ahead: " + r.Verdict);
		} finally {
			DiskForecast.Real = keep;
		}
	}

	// what a step built is measured once it is done: on its record, and kept beside the setup for the next forecast
	static void T_AnOutputsSizeIsRememberedForTheNextForecast()
	{
		using var f = new FakeMo2();
		StepRegistry.Replace(new FakeStep("landscapefixer", (ctx, s) => {
			WriteOutput(ctx, "landscapefixer", "Output A", "OutA.esp");
			File.WriteAllBytes(Path.Combine(ctx.Mo2.ModDir("Output A"), "big.bin"), new byte[300_000]);
		}));
		f.WriteSetup(("landscapefixer", new JsonObject { ["output_mod"] = "Output A" }));
		var r = Runner.Run(new RunRequest(f.SetupFile, f.Data));
		Equal(RunState.Finished, r.State, r.Verdict);
		Check(Journal.Load(r.Folder!).Step("landscapefixer")!.OutputBytes >= 300_000, "the step's record carries its output's size");
		var setup = Setup.Load(f.SetupFile);
		var asked = 0;
		var next = DiskForecast.Build(setup, Mo2Instance.Load(f.Exe, f.Instance), setup.EnabledSteps, DiskForecast.Real with { SizeOf = _ => {
			++asked;
			return 0;
		} });
		Equal(0, asked, "the next forecast reads the number: the folder is not walked again");
		Check(next.Disks.Sum(d => d.Needs) >= 300_000 && next.NotKnown.Count == 0, "and it is what the forecast counts");
		// deleted by the player since, to make room: nothing of it goes to the backup's disk, and it is still built anew
		var output = Path.Combine(f.Mods, "Output A");
		OutputSizes.Remember(setup, output, 20L << 30);
		DiskForecast Apart() => DiskForecast.Build(setup, Mo2Instance.Load(f.Exe, f.Instance), setup.EnabledSteps, DiskForecast.Real with { Volume = p => Files.IsUnder(p, f.Backups) ? "B" : "M", Free = _ => 5L << 30 });
		Check(Apart().Disks.Single(d => d.Key == "B").Needs == 20L << 30 && Apart().Issues().Any(i => i.Blocking), "the old one goes to the backup's disk while it is there");
		foreach (var e in Directory.EnumerateFiles(output).Where(e => Path.GetFileName(e) != "meta.ini")) {
			File.Delete(e);
		}
		Check(Apart().Disks.All(d => d.Key != "B") && !Apart().Issues().Any(i => i.Blocking), "once it is gone there is nothing to keep, and the start is not refused: " + string.Join(" | ", Apart().Issues().Select(i => i.Text)));
		Check(Apart().Disks.Single(d => d.Key == "M").Wants > 20L << 30, "the new one is still counted where it is written");
		OutputSizes.Remember(setup, output, 76);
		Equal(0, DiskForecast.Build(setup, Mo2Instance.Load(f.Exe, f.Instance), setup.EnabledSteps).NotKnown.Count, "a small one a run has built is not \"never built here\"");
	}

	// ---- the catalog of the runner's own refusals and failures
	// every piece of text in C# source from a_at (the first character of a call's arguments) to the bracket that closes the call:
	// the call's arguments as written (strings left out), and each string in it with a gap where a value is put in. a_sides: for each
	// string, on which side of the call's own "? this : or that" it stands
	static (string Args, List<string> Strings, int End) ReadCall(string a_src, int a_at, List<int>? a_sides = null)
	{
		var args = new StringBuilder();
		var strings = new List<string>();
		var depth = 1;
		var side = 0;
		var i = a_at;
		// one string, from its opening quote on; a_hole: braces hold code
		string Str(bool a_hole, bool a_verbatim)
		{
			var s = new StringBuilder();
			for (++i; i < a_src.Length; ++i) {
				var c = a_src[i];
				if (a_verbatim && c == '"' && i + 1 < a_src.Length && a_src[i + 1] == '"') {
					s.Append('"');
					++i;
				} else if (!a_verbatim && c == '\\') {
					s.Append(a_src[++i] == '"' ? '"' : ' ');
				} else if (c == '"') {
					break;
				} else if (a_hole && c == '{' && a_src[i + 1] == '{') {
					s.Append('{');
					++i;
				} else if (a_hole && c == '{') {
					s.Append(" ... ");
					for (var open = 1; open > 0;) {
						c = a_src[++i];
						if (c == '"') {
							for (++i; a_src[i] != '"'; ++i) {
								if (a_src[i] == '\\') {
									++i;
								}
							}
						} else if (c == '{') {
							++open;
						} else if (c == '}') {
							--open;
						}
					}
				} else {
					s.Append(c);
				}
			}
			return s.ToString();
		}
		for (; i < a_src.Length && depth > 0; ++i) {
			var c = a_src[i];
			if (c == '/' && a_src[i + 1] == '/') {
				var end = a_src.IndexOf('\n', i);
				i = end < 0 ? a_src.Length : end;
			} else if (c == '\'') {
				// (an escaped character closes after its escape, a \u escape too: the quote looked for begins past the backslash's own character)
				i += a_src[i + 1] == '\\' ? (a_src.IndexOf('\'', i + 3) - i) : 2;
			} else if (c == '"' && a_src.AsSpan(i).StartsWith("\"\"\"")) {
				i = a_src.IndexOf("\"\"\"", i + 3, StringComparison.Ordinal) + 2;
			} else if (c is '$' or '@' && (a_src[i + 1] == '"' || (a_src[i + 1] is '$' or '@' && a_src[i + 2] == '"'))) {
				var mark = a_src[i + 1] == '"' ? a_src.Substring(i, 1) : a_src.Substring(i, 2);
				// on to the string's opening quote
				i += mark.Length;
				a_sides?.Add(side);
				strings.Add(Str(mark.Contains('$'), mark.Contains('@')));
			} else if (c == '"') {
				a_sides?.Add(side);
				strings.Add(Str(false, false));
			} else {
				side += depth == 1 && (c == ':' || (c == '?' && a_src[i - 1] != '?' && char.IsWhiteSpace(a_src[i + 1]))) ? 1 : 0;
				depth += c == '(' ? 1 : c == ')' ? -1 : 0;
				if (depth > 0) {
					args.Append(c);
				}
			}
		}
		return (args.ToString(), strings, i);
	}

	// The sentences a call is given. One of two is two: read as one, the entry of the first would hide that the second has none
	static List<string> Sentences(string a_src, int a_at, out string a_args)
	{
		var sides = new List<int>();
		(a_args, var strings, _) = ReadCall(a_src, a_at, sides);
		return [.. strings.Zip(sides).GroupBy(s => s.Second, s => s.First).Select(s => string.Join(" ", s.Where(t => t.Trim().Length > 0))).Where(t => t.Trim().Length >= 8)];
	}

	// every refusal of a start, every stopping finding of the check and every problem of a setup in a_core's source that the catalog has no entry for
	static List<string> RefusalsNotInTheCatalog(string a_core, out int a_seen)
	{
		var missing = new List<string>();
		a_seen = 0;
		foreach (var file in Directory.EnumerateFiles(a_core, "*.cs", SearchOption.AllDirectories).Where(p => !p.Contains(@"\obj\", StringComparison.Ordinal) && !p.Contains(@"\bin\", StringComparison.Ordinal))) {
			var src = File.ReadAllText(file);
			foreach (System.Text.RegularExpressions.Match call in System.Text.RegularExpressions.Regex.Matches(src, @"\bnew (?:Steps\.)?Issue\(|\bRefuse\(|\.No\(" + (Path.GetFileName(file) == "Setup.cs" ? @"|\bp\.Add\(" : ""))) {
				// a call named in a comment is no call
				var line = src.LastIndexOf('\n', call.Index) + 1;
				if (src.AsSpan(line, call.Index - line).Contains("//", StringComparison.Ordinal)) {
					continue;
				}
				var sentences = Sentences(src, call.Index + call.Length, out var args);
				if (call.Value.EndsWith("Issue(", StringComparison.Ordinal)) {
					// only what stops a run: its second argument says so
					var second = args.Split(',').Skip(1).FirstOrDefault()?.Trim();
					if (second is not ("true" or "a_stops" or "a_blocking")) {
						continue;
					}
				}
				// (the declaration itself and a call that only hands a text on - an error's own message - hold no words of their own)
				a_seen += sentences.Count;
				missing.AddRange(sentences.Where(s => RunnerErrors.Find(s) == null).Select(s => $"{Path.GetFileName(file)}: {s.Trim()}"));
			}
		}
		return missing;
	}

	// FasterNGIO is one of the tools set up in its window: it is listed in Set up the tools
	// under its own name, its settings.ini is learned from FasterNGIO's settings folder, and since its command line reads none of
	// that file, a run passes each choice the window saved as its option - only the values the window itself writes
	static void T_FasterNgioIsSetUpInItsWindowAndARunUsesWhatItSaved()
	{
		using var f = new FakeMo2();
		var exe = Path.Combine(f.Mods, "FasterNGIO", "FasterNGIO.exe");
		f.Mod("FasterNGIO");
		File.WriteAllText(exe, "");
		var grass = new JsonObject { ["output_mod"] = "Output A", ["fasterngio_exe"] = exe };
		var setup = f.WriteSetup(("grass", grass), ("synthesis", new JsonObject { ["output_mod"] = "Output B" }));
		Check(ToolSettings.CanLearn(new StepSettings(grass)), "the grass step with FasterNGIO has a window to set up");
		Check(!ToolSettings.CanLearn(new StepSettings(new JsonObject { ["by"] = "game", ["fasterngio_exe"] = exe })), "not when the game makes the cache");
		Check(!ToolSettings.CanLearn(new StepSettings(new JsonObject { ["output_mod"] = "x" })), "nor without FasterNGIO's program");
		var tools = ToolSettings.ToSetUp(setup);
		Equal("grass", string.Join(", ", tools.Select(t => t.Step)), "listed in Set up the tools (Synthesis has no window there)");
		Equal("FasterNGIO", tools[0].Name, "under the tool's own name, not the step's");
		var mo2 = Mo2Instance.Load(f.Exe, f.Instance);
		var w = ToolSettings.WindowOf(mo2, new StepSettings(grass))!;
		Check(w.Title == null && w.Exe == exe && w.Image == "FasterNGIO.exe", "opened by its program path (no Executables entry is needed)");
		// what its window keeps is found where FasterNGIO writes it, and is no file "outside their folder" for a run
		var ini = Path.Combine(ToolSettings.FasterNgioSettingsDir, "settings.ini");
		Check(ToolSettings.Outside(new ToolSettings.Learned { Files = [new ToolSettings.LearnedFile { Live = ini, Stored = "files\\1 settings.ini" }] }, mo2, new StepSettings(grass), "grass") == null,
			"its settings.ini in FasterNGIO's folder is one of the tool's own");

		// every choice the window writes (FasterNGIO's LauncherSettings::Save), each as its command-line option
		var saved = "cap_quadrant_blades=0\nempty_cells=skip\ngame_folder=C:\\Games\\Skyrim\ngame_ini_folder=\noutput_folder=\noverwrite=1\nplacement=vanilla\n" +
			"plugins_txt=\nrejection=cpu\nrender_geometry=1\nseasons=off\nworld=0000003C,00016BB4\n";
		Equal("--placement vanilla|--reject cpu|--overwrite|--skip-empty-cells|--no-blade-cap|--render-geometry|--seasons off|--world 0x0000003C,0x00016BB4",
			string.Join("|", GrassStep.LearnedArgs(saved)), "each choice as its option; the paths are left to Mod Organizer");
		var defaults = "cap_quadrant_blades=1\nempty_cells=auto\noverwrite=0\nplacement=smooth\nrejection=auto\nrender_geometry=0\nseasons=auto\nworld=all\n";
		Equal("--world all", string.Join("|", GrassStep.LearnedArgs(defaults)), "the window's defaults are FasterNGIO's own: nothing but the worlds");
		Equal("--write-empty-cells", string.Join("|", GrassStep.LearnedArgs("empty_cells=write\r\n")), "empty cells written, line breaks of either kind");
		Equal("--placement vanilla", string.Join("|", GrassStep.LearnedArgs("placement=vanilla\nplacement=smooth\n")), "the first of a name counts, as FasterNGIO reads it");
		Equal("", string.Join("|", GrassStep.LearnedArgs("placement=vanilla & calc\nrejection=gpu|more\nseasons=on > x\nworld=3C&del x\nworld=\n; placement=vanilla\n")),
			"a hand-edited file slips nothing into the command line: only the values the window writes pass");
		Equal("", string.Join("|", GrassStep.LearnedArgs("world=\n")), "an emptied worlds list is no choice");
		// the run's command line: the learned choices, then the step's own arguments (typed on the step: they come last and win)
		Equal("--world all", GrassStep.Args(null, null), "not set up: the step's old default");
		Equal("--placement vanilla --reject cpu --overwrite --skip-empty-cells --no-blade-cap --render-geometry --seasons off --world 0x0000003C,0x00016BB4",
			GrassStep.Args(saved, null), "set up: the window's worlds stand, and no second --world all");
		Equal("--world all --threads 4", GrassStep.Args(defaults, "--threads 4"), "the step's own arguments after the window's");
		Equal("--seasons off --world 0x3C", GrassStep.Args("seasons=off\n", "--world 0x3C"), "a world typed on the step is the step's, with no default beside it");
		Check(GrassStep.WrapperRefuses(exe, GrassStep.Args(saved, null)) == null, "and nothing of it is refused by the wrapper's own check");
	}

	// Set up the tools said "left as it is" for xLODGen and Landscape Fixer after both had saved their settings: each keeps them
	// in a file outside every folder that was looked at (xLODGen's LOD options in xEdit's Plugins.sseviewsettings in the local
	// app-data folder, Landscape Fixer's one file per Mod Organizer instance in the app-data folder). Those files are looked at
	// now and a run may put them in place. Pandora's run gets the patches it was set to (it reads them from the folder it builds
	// into, which a run empties first)
	static void T_SettingsAToolKeepsElsewhereAreLearned()
	{
		using var f = new FakeMo2();
		var tool = Path.Combine(f.Root, "Tools", "xLODGen");
		Directory.CreateDirectory(tool);
		var exe = Path.Combine(tool, "xLODGenx64.exe");
		File.WriteAllText(exe, "");
		var ini = Path.Combine(f.Instance, "ModOrganizer.ini");
		File.WriteAllText(ini, File.ReadAllText(ini).Replace("[customExecutables]\r\nsize=1\r\n", "[customExecutables]\r\nsize=2\r\n" +
			$"2\\title=xLODGenx64\r\n2\\binary={exe.Replace('\\', '/')}\r\n2\\arguments=\r\n", StringComparison.Ordinal));
		var mo2 = Mo2Instance.Load(f.Exe, f.Instance);
		var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
		var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

		// Landscape Fixer: the file of this instance, named after the folder that holds its ModOrganizer.ini
		var lf = ToolSettings.SavedElsewhere(mo2, "landscapefixer", null);
		Equal(Path.Combine(appData, "LandscapeFixer", "instances", "MO2.json"), string.Join("|", lf), "Landscape Fixer's file for this instance");
		Check(ToolSettings.Outside(new ToolSettings.Learned { Files = [new ToolSettings.LearnedFile { Live = lf[0], Stored = "files\\1 MO2.json" }] }, mo2,
			new StepSettings(new JsonObject()), "landscapefixer") == null, "learned there, it is no file outside for a run");
		Check(ToolSettings.Outside(new ToolSettings.Learned { Files = [new ToolSettings.LearnedFile { Live = lf[0], Stored = "files\\1 MO2.json" }] }, mo2,
			new StepSettings(new JsonObject()), "synthesis") != null, "for another tool it still is");

		// xLODGen: xEdit's settings file of the game, and the one its log names
		var xs = new StepSettings(new JsonObject { ["executable"] = "xLODGenx64" });
		Equal(Path.Combine(localAppData, "Skyrim Special Edition", "Plugins.sseviewsettings"), string.Join("|", ToolSettings.SavedElsewhere(mo2, "xlodgen", exe)),
			"with no log yet: the game's file beside its plugins.txt");
		var named = Path.Combine(f.Root, "Elsewhere", "Plugins.sseviewsettings");
		File.WriteAllText(Path.Combine(tool, "SSELODGen_log.txt"), "SSELODGen 4.1.5o starting session\r\nUsing ini: C:\\x\\Skyrim.ini\r\nUsing settings file: " + named + "\r\n" +
			new string('x', 200) + "\r\n");
		File.WriteAllText(Path.Combine(tool, "Other_log.txt"), "Using settings file: " + Path.Combine(f.Root, "Elsewhere", "any.ini") + "\r\n");
		var xe = ToolSettings.SavedElsewhere(mo2, "xlodgen", exe);
		Check(xe.Contains(named, StringComparer.OrdinalIgnoreCase), "the file its log says it used: " + string.Join(" | ", xe));
		Check(!xe.Any(x => x.EndsWith("any.ini", StringComparison.OrdinalIgnoreCase)), "a log line naming any other file is no place to write");
		Equal(named, ToolSettings.UsedSettingsFile(Path.Combine(tool, "SSELODGen_log.txt")), "read off the log's head");
		Equal(0, ToolSettings.SavedElsewhere(mo2, "synthesis", exe).Count, "a tool that keeps its settings beside its program adds nothing");
		// a root that is a file: found whatever its name ends in, and one written while the window was open is a change
		Directory.CreateDirectory(Path.GetDirectoryName(named)!);
		var before = ToolSettings.Scan([tool, named], []);
		Check(!before.ContainsKey(named), "not there before");
		File.WriteAllText(named, "[SSE LOD Options]\r\nTerrainLOD=1\r\n");
		Equal(named, string.Join("|", ToolSettings.Changed(before, ToolSettings.Scan([tool, named], []))), "written by its window: kept (its name ends in no settings kind)");
		var seen = ToolSettings.Scan([tool, named], []);
		Thread.Sleep(50);
		File.WriteAllText(named, "[SSE LOD Options]\r\nTerrainLOD=1\r\nTerrainQualityLOD4=5\r\n");
		Equal(named, string.Join("|", ToolSettings.Changed(seen, ToolSettings.Scan([tool, named], []))), "and changed again: kept again");
		var xLearned = new ToolSettings.Learned { Files = [new ToolSettings.LearnedFile { Live = named, Stored = "files\\1 Plugins.sseviewsettings" }] };
		Check(ToolSettings.Outside(xLearned, mo2, xs, "xlodgen") == null, "learned there, it is no file outside for xLODGen's run");
		Check(ToolSettings.Outside(xLearned, mo2, xs, "texgen") != null, "nor a place another step may write");

		// Pandora: the newest of the patches it was set to that is there
		var t0 = DateTime.UtcNow;
		var a = Path.Combine(f.Root, "picks a.json");
		var b = Path.Combine(f.Root, "picks b.json");
		File.WriteAllText(a, "[]");
		File.WriteAllText(b, "[]");
		Equal(b, PandoraStep.NewestPicks([(a, t0), (b, t0.AddMinutes(1)), (Path.Combine(f.Root, "gone.json"), t0.AddHours(1))]), "the newest that is there");
		Equal(null, PandoraStep.NewestPicks([(Path.Combine(f.Root, "gone.json"), t0)]), "none saved: none (Pandora's default)");
		Equal(Path.Combine(f.Root, "Out", "Pandora_Engine", "ActiveMods.json"), PandoraStep.Picks(Path.Combine(f.Root, "Out")), "where Pandora reads them");
		f.WriteSetup(("pandora", new JsonObject { ["executable"] = "Pandora", ["output_mod"] = "Output P", ["output_dir"] = Path.Combine(f.Root, "Out") }));
		var lastRun = PandoraStep.Picks(Path.Combine(f.Mods, "Output P"));
		Directory.CreateDirectory(Path.GetDirectoryName(lastRun)!);
		File.WriteAllText(lastRun, "[{\"code\":\"last run\"}]");
		File.SetLastWriteTimeUtc(lastRun, t0.AddDays(-1));
		var ctx = StepContext(f, "pandora");
		using (ctx.Log) {
			Equal(lastRun, PandoraStep.NewestPicks(PandoraStep.SavedPicks(ctx, "Output P")), "never set up: the last run's");
			var inOverwrite = PandoraStep.Picks(f.Overwrite);
			Directory.CreateDirectory(Path.GetDirectoryName(inOverwrite)!);
			File.WriteAllText(inOverwrite, "[{\"code\":\"set up\"}]");
			ToolSettings.Keep(ctx.Setup, "pandora", "Pandora", [inOverwrite]);
			File.SetLastWriteTimeUtc(inOverwrite, t0.AddDays(-2));
			var picked = PandoraStep.NewestPicks(PandoraStep.SavedPicks(ctx, "Output P"))!;
			Check(Files.IsUnder(picked, ToolSettings.Folder(ctx.Setup, "pandora")) && File.ReadAllText(picked).Contains("set up", StringComparison.Ordinal),
				"set up since the last run: the kept set - " + picked);
			// a list Pandora saved after the set up, which the run replaced with the kept set before the step (as Apply does): the
			// list as it stood before the run is the newest, never the kept set stamped now
			var preRun = Path.Combine(f.Root, "kept before the run.json");
			File.WriteAllText(preRun, "[{\"code\":\"saved after the set up\"}]");
			File.SetLastWriteTimeUtc(preRun, DateTime.UtcNow.AddMinutes(5));
			ctx.Journal.Kept.Add(new KeptFile { Path = inOverwrite, Backup = preRun, Seq = ctx.Journal.NextSeq() });
			File.WriteAllText(inOverwrite, "[{\"code\":\"set up\"}]");
			Equal(preRun, PandoraStep.NewestPicks(PandoraStep.SavedPicks(ctx, "Output P")), "a newer list from before the run wins over the kept set put in place");
			// one the run put in place where there was none counts as none
			ctx.Journal.Kept[^1].Backup = null;
			Check(Files.IsUnder(PandoraStep.NewestPicks(PandoraStep.SavedPicks(ctx, "Output P"))!, ToolSettings.Folder(ctx.Setup, "pandora")),
				"nothing there before the run: the kept set");
			// kept again unchanged, the list keeps its own age: a newer last run's list wins over it
			File.SetLastWriteTimeUtc(inOverwrite, t0.AddDays(-3));
			ToolSettings.Keep(ctx.Setup, "pandora", "Pandora", [inOverwrite]);
			Equal(lastRun, PandoraStep.NewestPicks(PandoraStep.SavedPicks(ctx, "Output P")), "an old list kept again stays old");
		}
		// a file root in a folder left out (the step's output) is left out too
		var outFile = Path.Combine(f.Root, "Out", "settings.json");
		Directory.CreateDirectory(Path.GetDirectoryName(outFile)!);
		File.WriteAllText(outFile, "{}");
		Check(!ToolSettings.Scan([outFile], [Path.Combine(f.Root, "Out")]).ContainsKey(outFile), "never a file of the output folder");
	}

	// A tool set up from Set up the tools while the player has Mod Organizer open: that Mod
	// Organizer stays open and the tool is started through it when nothing in the profile has to change,
	// and always when Keep MO2 open is on with its Tools menu entry (the companion reads a changed mod list back in). Mod
	// Organizer's own record of a mod is never learned as a tool's setting
	static void T_AToolIsSetUpThroughAnOpenModOrganizer()
	{
		using var f = new FakeMo2();
		f.Mod("Tool Mod");
		var toolExe = Path.Combine(f.Mods, "Tool Mod", "SomeTool.exe");
		File.WriteAllText(toolExe, "");
		var ini = Path.Combine(f.Instance, "ModOrganizer.ini");
		File.WriteAllText(ini, File.ReadAllText(ini).Replace("[customExecutables]\r\nsize=1\r\n", "[customExecutables]\r\nsize=3\r\n" +
			$"2\\title=SomeTool\r\n2\\binary={toolExe.Replace('\\', '/')}\r\n2\\arguments=\r\n" +
			$"3\\title=LooseTool\r\n3\\binary={Path.Combine(f.Root, "Tools", "LooseTool.exe").Replace('\\', '/')}\r\n3\\arguments=\r\n", StringComparison.Ordinal));
		var modlist = Path.Combine(f.ProfileDir, "modlist.txt");
		File.WriteAllText(modlist, File.ReadAllText(modlist).Replace("+Base Mod", "+Base Mod\r\n-Tool Mod", StringComparison.Ordinal));
		var setup = f.WriteSetup(("texgen", new JsonObject { ["executable"] = "SomeTool", ["output_mod"] = "Output A" }), ("xlodgen", new JsonObject { ["executable"] = "LooseTool", ["output_mod"] = "Output B" }));
		var mo2 = Mo2Instance.Load(f.Exe, f.Instance);
		var open = new Mo2Control(mo2, "Test", RunLog.Null) { RunningProbe = () => true };
		var closed = new Mo2Control(mo2, "Test", RunLog.Null) { RunningProbe = () => false };
		var inMod = new StepSettings(setup.StepSettings("texgen")!);
		var loose = new StepSettings(setup.StepSettings("xlodgen")!);
		Check(ToolSettings.KeepsOpen(setup, mo2, loose, open, out var companion) && !companion, "open, a tool in no switched-off mod: started through it, Mod Organizer left open");
		Check(!ToolSettings.KeepsOpen(setup, mo2, inMod, open, out _), "a tool whose mod is switched off needs the mod list changed: without the companion Mod Organizer closes first");
		Check(!ToolSettings.KeepsOpen(setup, mo2, loose, closed, out _), "nothing open: nothing to keep open");
		// open on another profile: a tool started through it would read that profile's mods - closed for the setup's own
		var other = File.ReadAllText(ini);
		File.WriteAllText(ini, other.Replace("selected_profile=@ByteArray(Test)", "selected_profile=@ByteArray(Another)", StringComparison.Ordinal));
		Check(!ToolSettings.KeepsOpen(setup, Mo2Instance.Load(f.Exe, f.Instance), loose, open, out _), "open on another profile, no companion: Mod Organizer closes for it");
		File.WriteAllText(ini, other);
		// a record of a mod an earlier Learn left on is undone first, which writes the profile
		var record = ToolSettings.SwitchRecord(setup);
		File.WriteAllText(record, ToolSettings.SwitchText("Tool Mod", mo2, "Test"));
		Check(!ToolSettings.KeepsOpen(setup, mo2, loose, open, out _), "a mod left on by a cut-off Learn: Mod Organizer closes to undo it");
		File.Delete(record);
		// Keep MO2 open with its Tools menu entry: always through the open Mod Organizer
		setup.Root["keepMo2Open"] = true;
		Check(!ToolSettings.KeepsOpen(setup, mo2, inMod, open, out companion) && !companion, "the option without the Tools menu entry is no companion");
		Directory.CreateDirectory(Path.Combine(f.Instance, "plugins"));
		File.WriteAllText(Path.Combine(f.Instance, "plugins", Brand.Compact.ToLowerInvariant() + ".py"), "# the entry");
		Check(ToolSettings.KeepsOpen(setup, mo2, inMod, open, out companion) && companion, "with it: kept open even for a tool in a switched-off mod");
		// without the option the old rule stands (the Tools menu entry alone changes nothing)
		setup.Root["keepMo2Open"] = false;
		Check(!ToolSettings.KeepsOpen(setup, mo2, inMod, open, out _), "the entry alone does not keep it open");
		// a mod switched inside the open Mod Organizer by its companion (Mod Organizer itself sets it, nothing written under it):
		// only the answer that says the mod now stands that way counts - a silent companion, or one from before this ask (it
		// answers "ok"), is no switch, and Mod Organizer still counts as open
		var waitWas = Mo2Control.CompanionRefresh;
		Mo2Control.CompanionRefresh = TimeSpan.FromMilliseconds(400);
		try {
			var silent = new Mo2Control(mo2, "Test", RunLog.Null) { RunningProbe = () => true, CompanionOn = true };
			Check(!silent.SwitchInside("Tool Mod", true, CancellationToken.None, out _) && silent.Running, "a silent companion: no switch, and Mod Organizer still counts as open");
			var off = new Mo2Control(mo2, "Test", RunLog.Null) { RunningProbe = () => true };
			Check(!off.SwitchInside("Tool Mod", true, CancellationToken.None, out _), "the option off: never switched inside");
			var folder = Path.Combine(f.Instance, "plugins", "data", "ToolRunner");
			Directory.CreateDirectory(folder);
			var asked = new System.Collections.Concurrent.ConcurrentQueue<string>();
			using var stop = new CancellationTokenSource();
			var answerWith = "ok";
			var answering = Task.Run(() => {
				while (!stop.IsCancellationRequested) {
					foreach (var ask in Directory.GetFiles(folder, "ask *.txt")) {
						var id = Path.GetFileNameWithoutExtension(ask)[4..];
						try {
							var what = File.ReadAllText(ask).Split('\n')[0];
							asked.Enqueue(what);
							File.WriteAllText(Path.Combine(folder, $"done {id}.txt"), Volatile.Read(ref answerWith));
							File.Delete(ask);
						} catch (IOException) {
						}
					}
					Thread.Sleep(20);
				}
			});
			// (the stand-in companion is stopped whatever a check below throws, so a failure never leaves it running)
			try {
				var withIt = new Mo2Control(mo2, "Test", RunLog.Null) { RunningProbe = () => true, CompanionOn = true };
				Check(!withIt.SwitchInside("Tool Mod", true, CancellationToken.None, out _), "a companion from before this ask answers \"ok\": no switch");
				Volatile.Write(ref answerWith, "set 1 was 0");
				Check(withIt.SwitchInside("Tool Mod", true, CancellationToken.None, out var was) && !was, "the companion says the mod is on now and was off: switched inside, by this ask");
				Check(asked.LastOrDefault() == "set 1 Tool Mod", "what was asked: " + (asked.LastOrDefault() ?? "nothing"));
				// a tick Mod Organizer's list holds before its delayed writer puts it in the profile's file: the player's, said so
				Volatile.Write(ref answerWith, "set 1 was 1");
				Check(withIt.SwitchInside("Tool Mod", true, CancellationToken.None, out was) && was, "on already in Mod Organizer's list: the answer says so");
				Check(!withIt.SwitchInside("Tool Mod", false, CancellationToken.None, out was) && !was, "asked off, still on: no switch, and nothing said of before");
				Volatile.Write(ref answerWith, "set 1");
				Check(withIt.SwitchInside("Tool Mod", true, CancellationToken.None, out was) && !was, "an answer without how it stood before: switched, not counted as the player's");
			} finally {
				stop.Cancel();
				answering.Wait();
			}
			Equal(0, Directory.GetFiles(folder).Length, "nothing left behind");
		} finally {
			Mo2Control.CompanionRefresh = waitWas;
		}
		var plugin = Mo2MenuEntry.Text(@"D:\Tools\Tool Runner.exe");
		Check(plugin.Contains("mods.setActive(mod, flag == \"1\")", StringComparison.Ordinal) && plugin.Contains("mobase.ModState.ACTIVE", StringComparison.Ordinal) &&
			plugin.Contains("f\"set {1 if on else 0} was {1 if was else 0}\"", StringComparison.Ordinal),
			"the plugin switches the mod in Mod Organizer itself and answers how it stands and how it stood");
		// Mod Organizer rewrites a mod's meta.ini at its update checks while a tool is open: never one of the tool's settings
		Check(ToolSettings.IsModRecord(mo2, Path.Combine(f.Mods, "Tool Mod", "meta.ini")), "a mod's own meta.ini is Mod Organizer's record");
		Check(!ToolSettings.IsModRecord(mo2, Path.Combine(f.Mods, "Tool Mod", "config", "meta.ini")), "a meta.ini deeper in a tool's folder is the tool's");
		Check(!ToolSettings.IsModRecord(mo2, Path.Combine(f.Mods, "Tool Mod", "settings.ini")), "any other file is the tool's");
	}

	// FasterNGIO runs through a command line written from the setup: nothing in its program path or its arguments may be read
	// there as a command of its own (a setup file can come from anyone)
	static void T_TheGrassStepRunsNoCommandHiddenInItsSettings()
	{
		const string exe = @"C:\Tools\FasterNGIO\FasterNGIO.exe";
		Equal<string?>(null, GrassStep.WrapperRefuses(exe, null), "no arguments: its own");
		Equal<string?>(null, GrassStep.WrapperRefuses(exe, "--world all"), "plain arguments");
		Equal<string?>(null, GrassStep.WrapperRefuses(exe, "--world \"Tamriel\""), "a quoted value is still an argument");
		foreach (var bad in new[] { "--world all & calc", "--world all | more", "--world all > x.txt", "--world all < x", "--world ^all", "--world all\r\ndel x", "--world all\nx" }) {
			Check(GrassStep.WrapperRefuses(exe, bad) is { } why && RunnerErrors.Find(why)?.Code == "TR-317", "refused, with what to do: " + bad.Replace("\r", "\\r", StringComparison.Ordinal).Replace("\n", "\\n", StringComparison.Ordinal));
		}
		Check(GrassStep.WrapperRefuses(@"C:\Tools\Fast""&calc&"".exe", null) != null, "a program path that closes its own quotes");
		Check(GrassStep.WrapperRefuses(@"C:\A & B\FasterNGIO.exe", null) != null, "a program path that holds a command mark");
	}

	// the setup's own name names its run's folder and its backup: one with a folder part never reaches them
	static void T_ASetupNamedWithAFolderPartIsRefused()
	{
		var problems = Setup.FromJson(new JsonObject { ["name"] = @"..\..\Elsewhere" }).Problems();
		Check(problems.FirstOrDefault(p => p.Contains("not a plain name", StringComparison.Ordinal)) is { } said && RunnerErrors.Find(said)?.Code == "TR-120", "refused by the setup's own check: " + string.Join(" | ", problems));
		Check(!Setup.FromJson(new JsonObject { ["name"] = "My Profile - LOD" }).Problems().Any(p => p.Contains("not a plain name", StringComparison.Ordinal)), "a plain name passes");
		// a setup brought in is kept under a name that passes the same test
		Equal("Example", ToolRunner.App.Cli.ImportName("Example. "), "a dot or a space at a brought-in name's end is dropped");
		Equal("My-Profile", ToolRunner.App.Cli.ImportName(@"C:\Elsewhere\My:Profile"), "folder parts go, and what Windows refuses becomes a dash");
		Equal<string?>(null, ToolRunner.App.Cli.ImportName(".."), "and a name with nothing plain in it is none");
		Check(new[] { "Example", "My-Profile" }.All(Setup.PlainName), "what it gives is a plain name");
		using var f = new FakeMo2();
		var setup = f.WriteSetup(("landscapefixer", new JsonObject { ["output_mod"] = "Output A" }));
		setup.Root["name"] = @"..\..\Elsewhere";
		setup.Save();
		var r = Runner.Run(new RunRequest(f.SetupFile, f.Data));
		Check(r.State == RunState.Failed && r.Folder == null && r.Verdict.Contains("not a plain name", StringComparison.Ordinal), "the run is refused before anything is made: " + r.Verdict);
		Check(!Directory.EnumerateDirectories(f.Root, "*Elsewhere*", SearchOption.AllDirectories).Any(), "no folder of that name anywhere");
	}

	// what a plugin holds is read off its headers alone: its groups, a tree among its statics, a landscape inside a worldspace; a
	// file cut short gives what could be read, and a file that is no plugin gives nothing
	static void T_APluginsKindsAreReadOffItsHeaders()
	{
		static byte[] Rec(string a_type, uint a_flags, int a_data) =>
			[.. Encoding.ASCII.GetBytes(a_type), .. BitConverter.GetBytes((uint)a_data), .. BitConverter.GetBytes(a_flags), .. new byte[12], .. new byte[a_data]];
		static byte[] Grup(string a_label, params byte[][] a_inside)
		{
			var body = a_inside.SelectMany(b => b).ToArray();
			return [.. Encoding.ASCII.GetBytes("GRUP"), .. BitConverter.GetBytes((uint)(24 + body.Length)), .. Encoding.ASCII.GetBytes(a_label), .. new byte[12], .. body];
		}
		var dir = Path.Combine(Path.GetTempPath(), "Tool Runner tests", "kinds " + Guid.NewGuid().ToString("N")[..8]);
		Directory.CreateDirectory(dir);
		try {
			var plain = Path.Combine(dir, "Plain.esp");
			File.WriteAllBytes(plain, [.. Rec("TES4", 0, 10), .. Grup("STAT", Rec("STAT", 0, 7)), .. Grup("WRLD", Rec("WRLD", 0, 3), Grup("\0\0\0\0", Rec("CELL", 0, 0)))]);
			var kinds = Plugins.Kinds(plain, true);
			Check(kinds.SetEquals(["STAT", "WRLD"]), "statics with no tree and a worldspace with no landscape: " + string.Join(",", kinds.Order(StringComparer.Ordinal)));
			var rich = Path.Combine(dir, "Rich.ESM");
			byte[] richBytes = [.. Rec("TES4", 0, 10), .. Grup("GRAS", Rec("GRAS", 0, 4)), .. Grup("STAT", Rec("STAT", 0, 7), Rec("STAT", 0x40, 2)),
				.. Grup("WRLD", Rec("WRLD", 0, 3), Grup("\0\0\0\0", Rec("CELL", 0, 0), Grup("\0\0\0\0", Rec("REFR", 0, 5), Rec("LAND", 0, 9))))];
			File.WriteAllBytes(rich, richBytes);
			kinds = Plugins.Kinds(rich, true);
			Check(kinds.SetEquals(["GRAS", "STAT", "TREE", "WRLD", "LAND"]), "a tree among the statics and a landscape in the worldspace: " + string.Join(",", kinds.Order(StringComparer.Ordinal)));
			Check(!Plugins.Kinds(rich, false).Contains("LAND"), "a landscape is looked for only when asked");
			Check(Plugins.TopGroups(rich).SetEquals(["GRAS", "STAT", "WRLD"]), "the top groups alone");
			var cut = Path.Combine(dir, "Cut.esp");
			File.WriteAllBytes(cut, richBytes[..^12]);
			kinds = Plugins.Kinds(cut, true);
			Check(kinds.Contains("GRAS") && kinds.Contains("TREE") && kinds.Contains("WRLD") && !kinds.Contains("LAND"), "a plugin cut short gives what could be read: " + string.Join(",", kinds.Order(StringComparer.Ordinal)));
			var none = Path.Combine(dir, "Not one.esp");
			File.WriteAllText(none, "this is no plugin, only a file named like one");
			Equal(0, Plugins.Kinds(none, true).Count, "a file that is no plugin holds nothing");
			Equal(0, Plugins.TopGroups(none).Count, "nor any group");
			File.WriteAllText(Path.Combine(dir, "readme.esp.txt"), "x");
			Check(Plugins.IsPlugin("a.ESP") && Plugins.IsPlugin("b.esl") && Plugins.IsPlugin("c.Esm") && !Plugins.IsPlugin("d.esp.bak") && !Plugins.IsPlugin("e.bsa"), "a plugin by the end of its name");
			Equal("Cut.esp|Not one.esp|Plain.esp|Rich.ESM", string.Join("|", Plugins.InMod(dir).Order(StringComparer.Ordinal)), "the plugins in a mod's folder");
			Equal(0, Plugins.InMod(Path.Combine(dir, "not there")).Count, "a folder that is not there holds none");
		} finally {
			Directory.Delete(dir, true);
		}
	}

	// small things each said once: an output's name from its pattern, a mod's page off Mod Organizer's own record
	static void T_SmallNamesAndPages()
	{
		Equal("DynDOLOD Output - My Profile", SetupMaker.OutputName("{output} - {profile}", "DynDOLOD Output", "My Profile"), "the usual pattern");
		Equal("My Profile (DynDOLOD Output)", SetupMaker.OutputName("{PROFILE} ({Output})", "DynDOLOD Output", "My Profile"), "a pattern of the player's own, however it is cased");
		var dir = Path.Combine(Path.GetTempPath(), "Tool Runner tests", "pages " + Guid.NewGuid().ToString("N")[..8]);
		Directory.CreateDirectory(dir);
		try {
			Equal<string?>(null, LodGuide.NexusPage(dir), "a mod with no record has no page");
			var meta = Path.Combine(dir, "meta.ini");
			File.WriteAllText(meta, "[General]\r\ngameName=SkyrimSE\r\nmodid=68518\r\nversion=3.0.0.0\r\n[installedFiles]\r\n1\\modid=1\r\n");
			Equal<string?>("https://www.nexusmods.com/skyrimspecialedition/mods/68518", LodGuide.NexusPage(dir), "its page on Nexus");
			File.WriteAllText(meta, "[General]\r\ngameName=Skyrim\r\nmodid=12\r\n");
			Equal<string?>("https://www.nexusmods.com/skyrim/mods/12", LodGuide.NexusPage(dir), "a mod made for the older game keeps its own page");
			File.WriteAllText(meta, "[General]\r\ngameName=SkyrimSE\r\nmodid=0\r\n");
			Equal<string?>(null, LodGuide.NexusPage(dir), "a mod installed by hand (no number) has none");
			File.WriteAllText(meta, "[General]\r\ngameName=Fallout4\r\nmodid=7\r\n");
			Equal<string?>(null, LodGuide.NexusPage(dir), "nor one of a game it does not know");
		} finally {
			Directory.Delete(dir, true);
		}
	}

	// a link to another folder (a junction), inside a folder the run handles or as that folder itself: what it points at is never
	// counted, changed or emptied behind the player's back, and a tool's folder that is a link keeps its place
	static void T_ALinkToAnotherFolderIsLeftAsItIs()
	{
		using var f = new FakeMo2();
		// (made by Windows' own call, never a command processor: a "%" in the temp folder's name stays a "%")
		static bool Junction(string a_link, string a_to)
		{
			Program.Junction(a_link, a_to);
			return Directory.Exists(a_link);
		}
		var kept = Path.Combine(f.Root, "Kept elsewhere");
		var holds = Path.Combine(f.Root, "Holds a link");
		Directory.CreateDirectory(kept);
		Directory.CreateDirectory(Path.Combine(holds, "sub"));
		var theirs = Path.Combine(kept, "theirs.txt");
		var own = Path.Combine(holds, "sub", "own.txt");
		File.WriteAllText(theirs, "12345");
		File.WriteAllText(own, "123");
		if (!Junction(Path.Combine(holds, "link"), kept)) {
			throw new NotNowException("no junction could be made here");
		}
		File.SetAttributes(theirs, FileAttributes.ReadOnly);
		try {
			Equal(1, Files.CountFiles(holds), "the files behind a link are not counted");
			Equal(3L, Files.SizeOf(holds), "nor their size");
			Equal(1, Files.LinksUnder(holds).Count, "the link is named");
			// a read-only file of the folder's own does not stop its removal; the one behind the link keeps its mark
			File.SetAttributes(own, FileAttributes.ReadOnly);
			Files.DeleteDir(holds);
			Check(!Directory.Exists(holds), "the folder is gone");
			Check(File.Exists(theirs) && File.GetAttributes(theirs).HasFlag(FileAttributes.ReadOnly), "the file behind the link is there, read-only as it was");
			// a folder that is itself a link is removed as the link
			var gone = Path.Combine(f.Root, "A link to remove");
			Check(Junction(gone, kept), "a junction to remove");
			Files.DeleteDir(gone);
			Check(!Directory.Exists(gone) && File.Exists(theirs), "removed as a link, what it points at untouched");
			// a folder that is itself a link moves as the link
			var link = Path.Combine(f.Root, "A link");
			Check(Junction(link, kept), "a second junction");
			var moved = Path.Combine(f.Root, "Moved", "A link");
			Files.MoveDirectory(link, moved);
			Check(!Directory.Exists(link) && Files.IsLink(moved) && File.Exists(theirs), "moved as a link, what it points at untouched");
			Files.DeleteDir(moved);
		} finally {
			File.SetAttributes(theirs, FileAttributes.Normal);
		}
		// a tool's own folder that is a link: its old content goes to the run's backup, the link stays for the tool to write into
		var toolLink = Path.Combine(f.Root, "tool out link");
		var toolReal = Path.Combine(f.Root, "tool out elsewhere");
		Directory.CreateDirectory(toolReal);
		File.WriteAllText(Path.Combine(toolReal, "old.txt"), "old");
		Check(Junction(toolLink, toolReal), "a third junction");
		var stays = false;
		var inBackup = 0;
		StepRegistry.Replace(new FakeStep("synthesis", (ctx, s) => {
			StepKit.ParkDir(ctx, toolLink, "linked tool folder");
			stays = Files.IsLink(toolLink) && !File.Exists(Path.Combine(toolReal, "old.txt"));
			inBackup = Directory.GetFiles(Path.Combine(ctx.BackupFolder, "outputs"), "old.txt", SearchOption.AllDirectories).Length;
		}));
		f.WriteSetup(("synthesis", new JsonObject()));
		try {
			Finishes(new RunRequest(f.SetupFile, f.Data), "the run finished");
			Check(stays, "the link stays where it is, emptied");
			Equal(1, inBackup, "its old content is in the backup");
		} finally {
			if (Directory.Exists(toolLink) && Files.IsLink(toolLink)) {
				Files.DeleteDir(toolLink);
			}
		}
	}

	// the small faults of the file work: a link inside what is moved, a mod list with two kinds of line ending, an output mod
	// half made, a game folder that is gone, a place that is no place
	static void T_TheSmallFaultsOfTheFileWork()
	{
		using var f = new FakeMo2();
		// a link inside a folder that is moved goes as the link it is: the folder it points at keeps what it holds
		var kept = Path.Combine(f.Root, "Kept elsewhere");
		var from = Path.Combine(f.Root, "Moved from");
		var into = Path.Combine(f.Root, "Moved into");
		Directory.CreateDirectory(kept);
		Directory.CreateDirectory(from);
		File.WriteAllText(Path.Combine(kept, "theirs.txt"), "x");
		File.WriteAllText(Path.Combine(from, "plain.txt"), "y");
		var link = Path.Combine(from, "link");
		Junction(link, kept);
		if (Directory.Exists(link)) {
			Check(Files.IsLink(link) && !Files.IsLink(kept), "a junction is a link, a plain folder is none");
			Files.MoveContents(from, into);
			Check(File.Exists(Path.Combine(into, "plain.txt")) && Files.IsLink(Path.Combine(into, "link")), "the file moved, and the link moved as a link");
			Check(File.Exists(Path.Combine(kept, "theirs.txt")), "the folder the link points at still holds its file");
			Files.DeleteDir(Path.Combine(into, "link"));
		} else {
			Console.WriteLine("      (no junction could be made here: the link part is skipped)");
		}

		// a mod list with both kinds of line ending is read line by line, and written back in the kind most of its lines have
		var list = Path.Combine(f.ProfileDir, "modlist.txt");
		var was = f.Text("modlist.txt");
		File.WriteAllText(list, "+Mixed One\n-Mixed Two\r\n" + was);
		Directory.CreateDirectory(Path.Combine(f.Mods, "Mixed One"));
		Directory.CreateDirectory(Path.Combine(f.Mods, "Mixed Two"));
		var p = ProfileOf(f);
		var states = p.States();
		Check(states.TryGetValue("Mixed One", out var one) && one == '+' && states.TryGetValue("Mixed Two", out var two) && two == '-', "each of the two mods is its own line: " + string.Join(", ", states.Keys.Take(4)));
		p.SetMods(["Mixed Two"], ["Mixed One"]);
		Check(f.Text("modlist.txt").StartsWith("-Mixed One\r\n+Mixed Two\r\n", StringComparison.Ordinal), "switched, and written in the list's own kind of line ending");
		File.WriteAllText(list, was);

		// an output mod whose line cannot be written (Mod Organizer is open) leaves no folder behind
		var open = new Profile(Mo2Instance.Load(f.Exe, f.Instance), "Test", () => true);
		Throws<Mo2OpenException>(() => open.EnsureMod("Never Listed"), "a line cannot be written while Mod Organizer is open");
		Check(!Directory.Exists(Path.Combine(f.Mods, "Never Listed")), "and the folder made for it is gone again");
		Directory.CreateDirectory(Path.Combine(f.Mods, "Was There"));
		File.WriteAllText(Path.Combine(f.Mods, "Was There", "theirs.esp"), "x");
		Throws<Mo2OpenException>(() => open.EnsureMod("Was There"), "the same for a folder that was there before");
		Check(File.Exists(Path.Combine(f.Mods, "Was There", "theirs.esp")), "which is never taken away");

		// a log read as it grows is the whole log at every look, whatever was added, and starts over on a file that was replaced
		var grownLog = Path.Combine(f.Root, "growing.log");
		var grown = new GrowingText();
		File.WriteAllText(grownLog, "[10:00] Loading Settings Complete\n[10:01] Shader compilation started\n");
		Equal(File.ReadAllText(grownLog), grown.Read(grownLog), "the first look: all of it");
		File.AppendAllText(grownLog, "[10:02] remaining=12 (ünïcode)\n[10:03] half a li");
		Equal(File.ReadAllText(grownLog), grown.Read(grownLog), "what was added, a line still being written with it");
		File.AppendAllText(grownLog, "ne\n");
		Equal(File.ReadAllText(grownLog), grown.Read(grownLog), "the line once it is whole, once");
		Equal(File.ReadAllText(grownLog), grown.Read(grownLog), "nothing added: the same text");
		// a look that falls in the middle of a letter: the letter is whole at the next look
		var letter = Encoding.UTF8.GetBytes("é");
		using (var cutFile = new FileStream(grownLog, FileMode.Append, FileAccess.Write, FileShare.ReadWrite)) {
			cutFile.Write(Encoding.UTF8.GetBytes("[10:04] caf"));
			cutFile.Write(letter, 0, 1);
			cutFile.Flush();
			Check(grown.Read(grownLog).Contains("[10:04] caf", StringComparison.Ordinal), "half a letter at the end of a look");
			cutFile.Write(letter, 1, 1);
			cutFile.Write("\n"u8);
		}
		Equal(File.ReadAllText(grownLog), grown.Read(grownLog), "the letter whole at the next look");
		File.WriteAllText(grownLog, "[11:00] another start's log, longer than the first one was, so its length alone would not tell that it is new\n[11:01] Shader compilation completed\n" + new string('x', 200) + "\n");
		Equal(File.ReadAllText(grownLog), grown.Read(grownLog), "a file that was replaced is read from its start");
		// the very first look ends inside a letter: that half settles nothing about how the file is written
		var cutLog = Path.Combine(f.Root, "cut at first.log");
		var cutLook = new GrowingText();
		File.WriteAllBytes(cutLog, [.. Encoding.UTF8.GetBytes("ready\ncaf"), letter[0]]);
		Check(cutLook.Read(cutLog).StartsWith("ready\ncaf", StringComparison.Ordinal), "the first look ends in half a letter");
		File.AppendAllBytes(cutLog, [letter[1], (byte)'\n']);
		Equal("ready\ncafé\n", cutLook.Read(cutLog), "the letter reads right once it is whole");
		File.AppendAllText(cutLog, "naïve\n");
		Equal("ready\ncafé\nnaïve\n", cutLook.Read(cutLog), "and so do the lines after it");
		// plain letters first, then a line in the PC's own code page: the whole file is read as that
		var ownLog = Path.Combine(f.Root, "own code page.log");
		var ownLook = new GrowingText();
		byte[] ownLine = [.. "caf"u8, 0xE9, (byte)'\n'];
		File.WriteAllText(ownLog, "plain\n");
		Equal("plain\n", ownLook.Read(ownLog), "plain letters read either way");
		File.AppendAllBytes(ownLog, ownLine);
		Equal(Files.DecodeText([.. "plain\n"u8, .. ownLine]), ownLook.Read(ownLog), "a later line that is no UTF-8 is read in the PC's own code page");

		// no place is under nothing and the same as nothing
		Check(!Files.SamePath("", f.Root) && !Files.SamePath(f.Root, " ") && !Files.IsUnder("", f.Root) && !Files.IsUnder(f.Root, ""), "an empty text names no folder");
		Equal<long?>(null, Files.FreeOn(""), "and has no free room to tell");

		// a game folder that is gone is said by the check, with what to do
		var setup = f.WriteSetup(("landscapefixer", new JsonObject { ["output_mod"] = "Output A" }));
		Directory.Move(f.Game, f.Game + " moved");
		var found = Preflight.Run(setup, Mo2Instance.Load(f.Exe, f.Instance), ["landscapefixer"]);
		Check(found.FirstOrDefault(i => i.Blocking && i.Text.Contains("the game folder Mod Organizer names is not there", StringComparison.Ordinal)) is { } gone &&
			RunnerErrors.Find(gone.Text)?.Code == "TR-214", "the check stops on it: " + string.Join(" | ", found.Where(i => i.Blocking).Select(i => i.Text)));
		Directory.Move(f.Game + " moved", f.Game);
	}

	// a setup brought in from elsewhere starts no program of its own choosing and allows no add-on for the player
	static void T_AnImportedSetupStartsNoProgramOfItsOwn()
	{
		var s = Setup.FromJson(new JsonObject {
			["mo2"] = new JsonObject { ["exe"] = @"C:\Elsewhere\ModOrganizer.exe", ["profile"] = "Test" },
			[AddOns.NoAskSetting] = true,
			[Setup.AiSetting] = true,
			["steps"] = new JsonArray(
				new JsonObject { ["step"] = "grass", ["settings"] = new JsonObject { ["fasterngio_exe"] = @"C:\Elsewhere\FasterNGIO.exe", ["fasterngio_args"] = "--world all", ["output_mod"] = "Grass" } },
				new JsonObject { ["step"] = "acmos", ["settings"] = new JsonObject { ["exe"] = @"C:\Elsewhere\acmos.exe", ["output_mod"] = "Roads" } },
				new JsonObject { ["step"] = "treelodgen", ["settings"] = new JsonObject { ["launcher"] = @"C:\Elsewhere\run.cmd", ["output_mod"] = "Trees" } },
				new JsonObject { ["step"] = AddOns.KeyPrefix + "Their Patcher", ["settings"] = new JsonObject { ["sha"] = "ABCD", ["output_mod"] = "Theirs" } }),
		});
		var gone = s.TakeOutWhatStartsPrograms();
		Equal("", s.Mo2Exe, "Mod Organizer's program is the player's to set");
		Check(s.Root[AddOns.NoAskSetting] == null, "the add-on question is not switched off for them");
		Check(s.Root[Setup.AiSetting] == null, "nor is an AI assistant let in on their behalf");
		var steps = s.Steps;
		Check(steps.All(st => Setup.Str(st.Settings, "exe") == null && Setup.Str(st.Settings, "fasterngio_exe") == null && Setup.Str(st.Settings, "launcher") == null), "no step starts a program it names");
		Check(steps.Single(st => st.Key.StartsWith(AddOns.KeyPrefix, StringComparison.Ordinal)).Settings["sha"] == null, "the add-on is asked about again");
		Check(steps.All(st => Setup.Str(st.Settings, "output_mod") != null) && Setup.Str(steps[0].Settings, "fasterngio_args") == "--world all", "what is no program stays");
		Equal(7, gone.Count, "each named: " + string.Join(" | ", gone));
		// and every folder or file of the PC it came from: a step empties its output folder into the run's backup, and on this PC
		// that path could be any folder of the player's
		var paths = Setup.FromJson(new JsonObject {
			["backups"] = @"D:\Their\Backups",
			["steps"] = new JsonArray(new JsonObject { ["step"] = "pandora", ["settings"] = new JsonObject { ["output_dir"] = @"C:\Users\them\Documents", ["output_mod"] = "Behaviours" } }),
		});
		var taken = SetupShare.TakeOutPaths(paths.Root);
		Check(paths.Root["backups"] == null && Setup.Str(paths.Steps[0].Settings, "output_dir") == null && Setup.Str(paths.Steps[0].Settings, "output_mod") == "Behaviours",
			"its folders are taken out, its mod names stay");
		Check(taken.Count == 2 && taken.All(t => t.Contains("the PC it came from", StringComparison.Ordinal)), "each named: " + string.Join(" | ", taken));
	}

	// a whole number a setup gives is a number the program can hold, or it is not given
	static void T_ASetupNumberOutOfRangeIsNoNumber()
	{
		var o = new JsonObject { ["big"] = 1e12, ["small"] = -1e12, ["plain"] = 5.0, ["whole"] = 7 };
		Equal<int?>(null, Setup.Int(o, "big"), "too big");
		Equal<int?>(null, Setup.Int(o, "small"), "too small");
		Equal<int?>(5, Setup.Int(o, "plain"), "a whole number written as 5.0");
		Equal<int?>(7, Setup.Int(o, "whole"), "a whole number");
	}

	// Mod Organizer's own entries (the game's, a Creation Club file's) are in the list and are never switched: said so
	static void T_ModOrganizersOwnEntriesAreNeverSwitched()
	{
		using var f = new FakeMo2();
		var p = ProfileOf(f);
		try {
			p.SetMods(["DLC: Dawnguard"], []);
			Check(false, "it was switched");
		} catch (KeyNotFoundException e) {
			Check(e.Message.Contains("Mod Organizer's fixed entries", StringComparison.Ordinal), "said as what it is, not as missing: " + e.Message);
		}
		Check(p.States()["DLC: Dawnguard"] == '*', "left as it was");
	}
}
