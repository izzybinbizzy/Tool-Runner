// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
using System.IO;
using System.Text;
using System.Text.Json.Nodes;
using ToolRunner;
using ToolRunner.Steps;

namespace ToolRunner.Tests;

// Files other programs write, read by those programs' own rules (Qt's ini, a plugin's header, Synthesis's log), and the file
// helpers at the edges Windows has: read-only folders, read-only targets, lists with two kinds of line ending
public static partial class Program
{
	// A read-only FOLDER inside is no bar to removing a folder, as a read-only file is none: Windows refuses to remove it with
	// "access denied", which .NET hands on as another kind of exception than a file's
	static void T_AReadOnlyFolderInsideIsRemovedToo()
	{
		var dir = Path.Combine(Path.GetTempPath(), "Tool Runner tests", "read-only folder " + Guid.NewGuid().ToString("N")[..8]);
		var inner = Path.Combine(dir, "a", "b");
		Directory.CreateDirectory(inner);
		File.WriteAllText(Path.Combine(inner, "x.txt"), "x");
		File.SetAttributes(Path.Combine(inner, "x.txt"), FileAttributes.ReadOnly);
		File.SetAttributes(inner, FileAttributes.Directory | FileAttributes.ReadOnly);
		File.SetAttributes(Path.Combine(dir, "a"), FileAttributes.Directory | FileAttributes.ReadOnly);
		try {
			Files.DeleteDir(dir);
			Check(!Directory.Exists(dir), "the folder is gone, its read-only folders and file with it");
		} finally {
			if (Directory.Exists(dir)) {
				File.SetAttributes(inner, FileAttributes.Directory);
				File.SetAttributes(Path.Combine(dir, "a"), FileAttributes.Directory);
				foreach (var f in new DirectoryInfo(dir).EnumerateFiles("*", SearchOption.AllDirectories)) {
					f.IsReadOnly = false;
				}
				Directory.Delete(dir, true);
			}
		}
	}

	// A read-only file that stands at the target is replaced by a move that replaces, as WriteAtomic replaces one
	static void T_AMoveReplacesAReadOnlyFile()
	{
		using var f = new FakeMo2();
		var (from, to) = (Path.Combine(f.Root, "from"), Path.Combine(f.Root, "to"));
		Directory.CreateDirectory(from);
		Directory.CreateDirectory(to);
		File.WriteAllText(Path.Combine(from, "out.dds"), "new");
		File.WriteAllText(Path.Combine(to, "out.dds"), "old");
		File.SetAttributes(Path.Combine(to, "out.dds"), FileAttributes.ReadOnly);
		Files.MoveContents(from, to);
		Equal("new", File.ReadAllText(Path.Combine(to, "out.dds")), "the new file stands there");
		Check(!File.Exists(Path.Combine(from, "out.dds")), "and is no longer where it was");
	}

	// A saved mod list with both kinds of line ending: every mod in it is seen, so an output that has a line gets no second one
	static void T_AMixedModListGetsNoSecondLine()
	{
		var list = Encoding.UTF8.GetBytes("# x\r\n+First\n-My Output\n+Last\r\n");
		var got = Files.DecodeText(Profile.KeepAdded(list, new Dictionary<string, char>(), ["My Output", "New One"]));
		Equal(1, got.Split("My Output").Length - 1, "one line of it: " + got.Replace("\r", "\\r").Replace("\n", "\\n"));
		Equal(1, got.Split("New One").Length - 1, "one line of the new one");
	}

	// A saved mod list in the PC's own code page, and a mod installed since whose name that page cannot hold: both names stand in the list put back
	static void T_AListPutBackHoldsEveryName()
	{
		byte[] saved = [.. Encoding.ASCII.GetBytes("+First\r\n-M"), 0xF3, .. Encoding.ASCII.GetBytes("d\r\n")];
		var its = Files.DecodeText(saved).Split("\r\n")[1];
		var got = Files.DecodeText(Profile.KeepAdded(saved, new Dictionary<string, char> { ["日本語 Mod"] = '+' }, ["日本語 Mod"]));
		Check(got.Contains("+日本語 Mod", StringComparison.Ordinal) && got.Contains(its, StringComparison.Ordinal), "both as they are: " + got);
		// (one the page holds changes nothing of how the list is written)
		var plain = Profile.KeepAdded(saved, new Dictionary<string, char>(), ["Plain Mod"]);
		Check(plain.AsSpan().EndsWith(saved) && plain.Length == saved.Length + "-Plain Mod\r\n".Length, "the list's own bytes stand");
	}

	// A plugin in Mod Organizer's overwrite is in the game's Data folder, over every mod's copy of it
	static void T_APluginInOverwriteCounts()
	{
		using var f = new FakeMo2();
		FakeMo2.Plugin(Path.Combine(f.Overwrite, "Made.esp"), false);
		FakeMo2.Plugin(Path.Combine(f.Overwrite, "OutA.esp"), true);
		var p = ProfileOf(f);
		var paths = p.PluginPaths();
		Check(paths.TryGetValue("Made.esp", out var at) && Files.SamePath(at, Path.Combine(f.Overwrite, "Made.esp")), "a plugin only overwrite holds has its place");
		Check(Files.SamePath(paths["OutA.esp"], Path.Combine(f.Overwrite, "OutA.esp")), "overwrite's copy wins over the mod's");
		var list = Path.Combine(f.ProfileDir, "plugins.txt");
		var before = SystemChecks.CountPlugins(p).Full;
		File.AppendAllText(list, "*Made.esp\r\n");
		Equal(before + 1, SystemChecks.CountPlugins(p).Full, "ticked, it counts toward the game's limit");
		p.DeactivatePlugins(["Output A"], true);
		Check(File.ReadAllText(list).Contains("*OutA.esp", StringComparison.Ordinal), "its mod gone off, a plugin overwrite still provides stays ticked");
	}

	// A master's name is in the PC's own code page (the game's) or in UTF-8 (some tools'), never always in one of the West's
	static void T_AMasterNameIsReadAsItWasWritten()
	{
		var file = Path.Combine(Path.GetTempPath(), "Tool Runner tests", Guid.NewGuid().ToString("N")[..8] + ".esp");
		Directory.CreateDirectory(Path.GetDirectoryName(file)!);
		void Write(byte[] a_master)
		{
			byte[] body = [.. "MAST"u8, .. BitConverter.GetBytes((ushort)(a_master.Length + 1)), .. a_master, 0];
			var head = new byte[24];
			"TES4"u8.CopyTo(head);
			BitConverter.GetBytes((uint)body.Length).CopyTo(head, 4);
			File.WriteAllBytes(file, [.. head, .. body]);
		}
		try {
			const string name = "Наёмники’s Pack.esm";
			Write(Encoding.UTF8.GetBytes(name));
			Equal(name, Plugins.Masters(file).Single(), "written in UTF-8");
			var ansi = Files.AnsiEncoding;
			var own = new string([.. "Jarl’s Pack é.esm".Where(c => ansi.GetString(ansi.GetBytes([c])) == c.ToString())]);
			Write(ansi.GetBytes(own));
			Equal(own, Plugins.Masters(file).Single(), "written in the PC's own code page");
		} finally {
			File.Delete(file);
		}
	}

	// Qt puts quotes round a WHOLE value that holds a comma, a semicolon or an equals sign (QSettingsPrivate::iniEscapedString):
	// the game's folder is then "@ByteArray(...)" inside quotes. "@Invalid()" is no value, and a text that begins with "@" is
	// written with a second one before it
	static void T_AnIniValueInQuotesIsReadAsQtWritesIt()
	{
		static string Read(string a_value) => Mo2Instance.ReadQtIni("[General]\r\ngamePath=" + a_value + "\r\n")["General"]["gamePath"];
		Equal(@"D:\Games, Mods\Skyrim", Read(@"""@ByteArray(D:\\Games, Mods\\Skyrim)"""), "a folder with a comma");
		Equal(@"D:\A=B;C\Skyrim", Read(@"""@ByteArray(D:\\A=B;C\\Skyrim)"""), "with an equals sign and a semicolon");
		Equal(@"D:\Spiele für mich, alle", Read(@"""@ByteArray(D:\\Spiele f\xc3\xbcr mich, alle)"""), "with a letter Qt escapes beside the comma");
		Equal(@"D:\Games\Skyrim", Read(@"@ByteArray(D:\\Games\\Skyrim)"), "a plain one as before");
		Equal("a, b", Read("\"a, b\""), "a plain text in quotes");
		Equal("", Read("@Invalid()"), "no value at all");
		Equal("@home", Read("@@home"), "a text that begins with an at sign");
		Equal(@"D:\Games (old)\Skyrim", Read(@"@ByteArray(D:\\Games (old)\\Skyrim)"), "a bracket inside");
		using var f = new FakeMo2(a_deeper: "Mods, all; of=them");
		var ini = Path.Combine(f.Instance, "ModOrganizer.ini");
		var text = File.ReadAllText(ini);
		File.WriteAllText(ini, text.Replace($"gamePath=@ByteArray({f.Game.Replace("\\", "\\\\")})", $"gamePath=\"@ByteArray({f.Game.Replace("\\", "\\\\")})\""));
		Check(Files.SamePath(Mo2Instance.Load(f.Exe, f.Instance).GameDir, f.Game), "the game of a Mod Organizer in such a folder: " + Mo2Instance.Load(f.Exe, f.Instance).GameDir);
	}

	// an old copy of a setup marked read-only (a backup program does that) is tidied away like any other: it stopped every
	// later save of the setup
	static void T_AReadOnlyOldCopyNeverStopsASave()
	{
		using var f = new FakeMo2();
		var file = Path.Combine(f.Root, "One.json");
		var copies = Path.Combine(f.Root, "copies");
		File.WriteAllText(file, "{}");
		var at = new DateTime(2026, 1, 1, 12, 0, 0);
		for (var i = 0; i < Setup.CopiesKept + 3; ++i) {
			Equal<string?>(null, Setup.WriteKeepingACopy(file, $"{{\"n\":{i}}}", copies, at.AddMinutes(i)), $"save {i + 1}");
			foreach (var c in Directory.GetFiles(copies)) {
				File.SetAttributes(c, FileAttributes.ReadOnly);
			}
		}
		Equal(Setup.CopiesKept, Directory.GetFiles(copies).Length, "the older ones are tidied away");
	}

	// The preview and the run read a setup's bytes as every other look at it does: one saved in the PC's own code page too
	static void T_ASetupsBytesAreReadOneWay()
	{
		using var f = new FakeMo2();
		var ansi = Files.AnsiEncoding;
		if (ansi.GetString(ansi.GetBytes("é")) != "é") {
			throw new NotNowException("this PC's code page has no such letter");
		}
		var file = Path.Combine(f.Root, "Ansi.json");
		File.WriteAllBytes(file, ansi.GetBytes("{\"mo2\":{\"profile\":\"Café\"}}"));
		Equal("Café", Setup.Load(file).Profile, "read off its file");
		Equal("Café", Setup.Parse(File.ReadAllBytes(file), file).Profile, "read off its bytes");
	}

	// On Linux the player's name stands in every path, and Windows' own name for them is another one
	static void T_ThePlayersLinuxNameIsMasked()
	{
		var was = BugReport.LinuxHomes;
		try {
			BugReport.LinuxHomes = ["/home/samira", "/var/home/samira"];
			var names = BugReport.Names();
			Check(names.Contains(("samira", "<player>")), "the name itself");
			Equal(@"<user folder>\MO2, ""<user folder>\\MO2"", <user folder>/MO2, <user folder>/x, <user folder>/y, Z:\run\media\<player>\Games, C:\Games/home/samiras",
				BugReport.Mask(@"Z:\home\samira\MO2, ""Z:\\home\\samira\\MO2"", Z:/home/samira/MO2, /home/samira/x, /var/home/samira/y, Z:\run\media\samira\Games, C:\Games/home/samiras", names), "every way it is written");
			BugReport.LinuxHomes = ["/root"];
			Equal(@"mods/Root Builder, <user folder>/x", BugReport.Mask("mods/Root Builder, /root/x", BugReport.Names().Where(n => n.Name != "root").ToList()), "a folder that is an ordinary word");
		} finally {
			BugReport.LinuxHomes = was;
		}
		if (OnWine()) {
			Check(Wine.Homes().Count > 0 && Wine.About().Contains("Wine ", StringComparison.Ordinal) && BugReport.About("1.0", null).Contains("Linux: ", StringComparison.Ordinal), "asked of the real Linux: " +
				string.Join(" | ", Wine.Homes()) + " - " + Wine.About());
		}
	}

	// the player's user folder in the way a JSON file writes a letter outside plain English, and a two-letter name in it
	static void T_AShortUserFolderIsMaskedInJsonToo()
	{
		var real = BugReport.UserFolder;
		try {
			BugReport.UserFolder = @"C:\Users\Jö";
			Equal(@"""<user folder>\\x""", BugReport.Mask(@"""C:\\Users\\J\u00F6\\x""", []), "as a run record writes it");
			Equal(@"""<user folder>\\x""", BugReport.Mask(@"""C:\\Users\\J\u00f6\\x""", []), "in small letters");
			// as a web address has it, which some tools put into their messages
			BugReport.UserFolder = @"C:\Users\José Smith";
			Equal("at file:///<user folder>/MO2/x.dll, D:/<player>/y, D:/<player>/z", BugReport.Mask("at file:///C:/Users/Jos%C3%A9%20Smith/MO2/x.dll, D:/Jos%c3%a9%20Smith/y, D:/José Smith/z", [("José Smith", "<player>")]), "as a web address");
			// Mod Organizer has the player's name on Nexus in its title bar (a star behind it: a premium account)
			Equal("a window \"Skyrim Special Edition – Mod Organizer v2.5.2 (<Nexus name>)\"; Mod Organizer v2.5.2 shows no box (again)",
				BugReport.Mask("a window \"Skyrim Special Edition – Mod Organizer v2.5.2 (SomeOne99*)\"; Mod Organizer v2.5.2 shows no box (again)", []), "the Nexus name");
		} finally {
			BugReport.UserFolder = real;
		}
	}

	// Synthesis writes each group's plugin as that group ends and goes on with the next one (its RunAllGroups, RunAGroup): a
	// first plugin that lies quiet is not the end of the run. Its log says which groups began and when the run was over
	static void T_APipelineOfSeveralGroupsIsWaitedOut()
	{
		static string Group(string a_name) => $"2026-10-27 16:04:36.640 -04:00 [INF] [T16] ================= Starting Group Run: {a_name} =================\r\n";
		const string over = "2026-10-27 16:07:45.911 -04:00 [INF] [T2] Finished patcher run\r\n";
		const string error = "2026-10-27 16:05:45.899 -04:00 [ERR] [T35] System.InvalidOperationException: a record was missing\r\n";
		static SynthesisStep.LogDigest Log(string a_text)
		{
			var d = new SynthesisStep.LogDigest();
			d.Take(a_text);
			return d;
		}
		// (its look for newer library versions, over the network and beside the run, that did not go: seen in a run where all went well)
		const string versions = "2026-12-25 10:30:01.120 +00:00 [ERR] [T31] Error querying for latest nuget versions.  Purging and trying again\r\n";
		Equal(null, Log(Group("Synthesis") + versions + over).Failure, "a look for newer versions that failed is no patcher's failure");
		Check(Log(Group("Synthesis") + versions + error + over).Failure?.Contains("a record was missing", StringComparison.Ordinal) == true, "and hides none");
		var now = DateTime.UtcNow;
		(string, DateTime) Made(string a_name, int a_secondsAgo) => (a_name, now.AddSeconds(-a_secondsAgo));
		var first = Group("Synthesis");
		var both = first + Group("My NPC Patch");
		Equal((false, (string?)null), SynthesisStep.Judge(Log(first), [Made("Synthesis.esp", 600)], now, null), "the first group's plugin is quiet and nothing says the run is over");
		Equal((false, (string?)null), SynthesisStep.Judge(Log(both), [Made("Synthesis.esp", 600)], now, null), "the second group works");
		Equal((true, (string?)null), SynthesisStep.Judge(Log(both + over), [Made("Synthesis.esp", 600), Made("My NPC Patch.esp", 5)], now, null), "over, with a plugin of each group");
		Equal((true, (string?)null), SynthesisStep.Judge(Log(both + over), [Made("synthesis.ESP", 600), Made("My NPC Patch.esm", 5), Made("My NPC Patch_2.esm", 5)], now, null), "as master files, one split over the master limit");
		Equal((false, (string?)null), SynthesisStep.Judge(Log(both + over), [Made("Synthesis.esp", 600), Made("My NPC Patch.esp", 1)], now, null), "a plugin written this very moment is given a moment");
		var (done, why) = SynthesisStep.Judge(Log(both + error + over), [Made("Synthesis.esp", 600)], now, null);
		Check(!done && why!.Contains("\"My NPC Patch\"", StringComparison.Ordinal) && why.Contains("a record was missing", StringComparison.Ordinal), "a later group that failed is named, never a finished step: " + why);
		(done, why) = SynthesisStep.Judge(Log(first + over), [], now, null);
		Check(!done && why!.Contains("\"Synthesis\"", StringComparison.Ordinal) && why.Contains("no error", StringComparison.Ordinal), "a run that ended and wrote nothing is said at once: " + why);
		Equal("TR-434", RunnerErrors.Find(why!)?.Code, "with what to do about it");
		(done, why) = SynthesisStep.Judge(Log(first), [Made("Synthesis.esp", 40)], now, TimeSpan.FromSeconds(31));
		Check(!done && why!.Contains("before its run was over", StringComparison.Ordinal), "closed in the middle: " + why);
		Equal("TR-408", RunnerErrors.Find(why!)?.Code, "with what to do about it");
		Equal((false, (string?)null), SynthesisStep.Judge(Log(first), [], now, TimeSpan.FromSeconds(5)), "closed a moment ago: its last write is waited for");
		Equal((true, (string?)null), SynthesisStep.Judge(null, [Made("Synthesis.esp", 21)], now, null), "no log to read: a quiet plugin is the end, as it was");
		Equal((false, (string?)null), SynthesisStep.Judge(null, [Made("Synthesis.esp", 10)], now, null), "and not yet while it is fresh");
		// a line cut off in the middle counts, and leaves the digest it was read with as it was
		var log = Log(first);
		Equal(2, log.With(Group("Two").TrimEnd()).Groups.Count, "the group of a line without its end");
		Equal(1, log.Groups.Count, "the digest itself is as it was");
	}

	static void T_AGroupsPluginIsNamedByTheGroup()
	{
		var got = SynthesisStep.GroupPluginsOf("""
			{ "$type": "x", "Version": 2, "Profiles": [
				{ "$type": "SynthesisProfile", "ExportAsMasterFiles": false, "Groups": [ { "On": true, "Name": "Synthesis" }, { "On": false, "Name": "Late: patch" }, { "On": true, "Name": "NPCs" } ] },
				{ "ExportAsMasterFiles": true, "Groups": [ { "On": true, "Name": "World" }, { "Name": "" } ] }, { "Nickname": "none" } ] }
			""");
		Equal("Synthesis.esp|NPCs.esp|World.esm", string.Join('|', got), "each group's plugin, a name no file can have left out");
		Equal(0, SynthesisStep.GroupPluginsOf("not json").Count, "settings that do not read name none");
	}

	// What a Synthesis run made in overwrite is its output, whole: every group's plugin, string files, a patcher's own files. What
	// stood there before stays, and an undo brings back a plugin of the player's that the run wrote over
	static void T_ASynthesisRunsWholeOutputGoesIntoItsMod()
	{
		using var f = new FakeMo2();
		var mod = Path.Combine(f.Mods, "Output A");
		File.WriteAllText(Path.Combine(mod, "Synthesis.esp"), "the old patch");
		File.WriteAllText(Path.Combine(mod, "Gone.esp"), "a group since removed");
		foreach (var old in Directory.GetFiles(mod, "*.esp")) {
			File.SetLastWriteTimeUtc(old, DateTime.UtcNow.AddDays(-1));
		}
		var theirs = Path.Combine(f.Overwrite, "theirs.ini");
		File.WriteAllText(theirs, "theirs");
		StepRegistry.Replace(new FakeStep("synthesis", (ctx, s) => {
			var before = Runner.OverwriteFiles(ctx);
			var began = DateTime.UtcNow;
			Directory.CreateDirectory(Path.Combine(f.Overwrite, "Strings"));
			Directory.CreateDirectory(Path.Combine(f.Overwrite, "Root"));
			File.WriteAllText(Path.Combine(f.Overwrite, "Synthesis.esp"), "one");
			File.WriteAllText(Path.Combine(f.Overwrite, "NPCs.esp"), "two");
			File.WriteAllText(Path.Combine(f.Overwrite, "Strings", "Synthesis_English.STRINGS"), "three");
			File.WriteAllText(Path.Combine(f.Overwrite, "Root", "d3dx9.dll"), "Root Builder's");
			SynthesisStep.Collect(ctx, s.OutputMod!, before, began.AddSeconds(-1), began);
			ctx.SetAfter(s.OutputMod!);
		}));
		var setup = f.WriteSetup(("synthesis", new JsonObject { ["output_mod"] = "Output A" }));
		setup.Root["zipBackups"] = false;
		setup.Save();
		var r = Runner.Run(new RunRequest(f.SetupFile, f.Data));
		Equal(RunState.Finished, r.State, "finished: " + r.Verdict);
		Equal("one|two|three", string.Join('|', new[] { "Synthesis.esp", "NPCs.esp", @"Strings\Synthesis_English.STRINGS" }.Select(p => File.ReadAllText(Path.Combine(mod, p)))), "the whole output is in the mod");
		Check(!File.Exists(Path.Combine(mod, "Gone.esp")), "nothing of the old output is left among it");
		Check(!File.Exists(Path.Combine(f.Overwrite, "Synthesis.esp")) && !File.Exists(Path.Combine(f.Overwrite, "NPCs.esp")), "nothing of it is left in overwrite");
		Check(File.Exists(theirs) && File.Exists(Path.Combine(f.Overwrite, "Root", "d3dx9.dll")), "what is not the run's stays there");
		Equal(RunState.Restored, Runner.Undo(Journal.Load(r.Folder!)).State, "undone");
		Equal("the old patch", File.ReadAllText(Path.Combine(mod, "Synthesis.esp")), "the old patch is back");
		Check(File.Exists(Path.Combine(mod, "Gone.esp")) && !File.Exists(Path.Combine(mod, "NPCs.esp")), "with the rest of the old output, and nothing of the new one");
	}

	// Plugins Mod Organizer sends straight into the mod, with a further file in overwrite: the mod holds this run's output
	// already and is never moved to the backup with it
	static void T_ASynthesisThatWritesIntoItsModKeepsIt()
	{
		using var f = new FakeMo2();
		var mod = Path.Combine(f.Mods, "Output A");
		File.WriteAllText(Path.Combine(mod, "Synthesis.esp"), "the old patch");
		f.WriteSetup(("synthesis", new JsonObject { ["output_mod"] = "Output A" }));
		var ctx = StepContext(f, "synthesis");
		StepKit.KeepInPlace(ctx, "Output A", "Synthesis.esp");
		var before = Runner.OverwriteFiles(ctx);
		var began = DateTime.UtcNow;
		File.SetLastWriteTimeUtc(Path.Combine(mod, "OutA.esp"), began.AddDays(-1));
		File.WriteAllText(Path.Combine(mod, "Synthesis.esp"), "one");
		File.SetLastWriteTimeUtc(Path.Combine(mod, "Synthesis.esp"), began.AddSeconds(1));
		File.WriteAllText(Path.Combine(f.Overwrite, "NPCs.esp"), "two");
		SynthesisStep.Collect(ctx, "Output A", before, began, began);
		Equal("one", File.ReadAllText(Path.Combine(mod, "Synthesis.esp")), "what was written into the mod stands");
		Equal("two", File.ReadAllText(Path.Combine(mod, "NPCs.esp")), "what landed in overwrite is beside it");
		Equal(0, ctx.Journal.Parked.Count, "the mod was not moved to the backup");
		Throws<StepFailedException>(() => SynthesisStep.Collect(ctx, "Output B", Runner.OverwriteFiles(ctx), DateTime.UtcNow.AddMinutes(1), DateTime.UtcNow.AddMinutes(1)), "a run that wrote no plugin");
	}

	// A run record with a "null" where a word, a list or a step belongs reads as if that were empty: the window looks at every
	// record again and again, and one such record threw at each look
	static void T_ANullInARunRecordIsPassedOver()
	{
		using var f = new FakeMo2();
		var folder = Path.Combine(Runner.RunsDir(f.Data), "2026-11-02 21-00-00 Test");
		Directory.CreateDirectory(folder);
		var whole = new Journal { Id = "r", Folder = folder, SetupFile = f.SetupFile, SetupName = "Test", Profile = "Test", Started = DateTime.Now.AddHours(-1), Ended = DateTime.Now, State = RunState.Failed,
			Verdict = "stopped", Steps = [new StepRecord { Key = "texgen", State = StepState.Done }, new StepRecord { Key = "dyndolod", State = StepState.Failed }], Built = ["A"],
			Parked = [new ParkRecord { Step = "texgen", Mod = "A", From = f.Mods, To = f.Backups, Replaced = true, Seq = 1 }], Notes = ["n"], Mo2Instance = f.Instance };
		whole.Save();
		var text = File.ReadAllText(whole.File);
		JsonObject Record() => (JsonObject)JsonNode.Parse(text)!;
		void Reads(string a_what, Action<JsonObject> a_bend)
		{
			var o = Record();
			a_bend(o);
			File.WriteAllText(whole.File, o.ToJsonString());
			var j = Journal.Load(folder);
			_ = RunSummary.Of(j).Lines().ToList();
			_ = LastRuns.Of([j], f.SetupFile);
			_ = Retry.FromStep(j);
			_ = RunUndo.WhyNot(j, [j]);
			Check(j.Steps.All(s => s != null && s.Key != null) && j.Notes != null && j.Built != null && j.Parked.All(p => p?.From != null), a_what);
		}
		foreach (var key in Record().Select(p => p.Key).Where(k => k is not ("Pid" or "Started" or "State" or "LastSeq" or "FilesChanged")).ToList()) {
			if (Record()[key] is not JsonValue v || v.GetValueKind() == System.Text.Json.JsonValueKind.String) {
				Reads(key + " null", o => o[key] = null);
			}
		}
		Reads("a step null", o => ((JsonArray)o["Steps"]!)[1] = null);
		Reads("a step's name null", o => ((JsonArray)o["Steps"]!)[0]!["Key"] = null);
		Reads("a built mod null", o => ((JsonArray)o["Built"]!)[0] = null);
		Reads("a moved mod's place null", o => ((JsonArray)o["Parked"]!)[0]!["From"] = null);
		// and a whole one is written and read as before
		File.WriteAllText(whole.File, text);
		var again = Journal.Load(folder);
		again.Save();
		Equal(text, File.ReadAllText(whole.File), "a record read and written again is the same, byte for byte");
	}

	// A program is found in a mod's own folders and never looked for in the game's (a modlist's meshes and textures are most of its files)
	static void T_AProgramIsFoundWithoutReadingTheGamesFolders()
	{
		using var f = new FakeMo2();
		string Put(params string[] a_at)
		{
			var file = Path.Combine([f.Mods, .. a_at]);
			Directory.CreateDirectory(Path.GetDirectoryName(file)!);
			File.WriteAllText(file, "x");
			return file;
		}
		var right = Put("A tool", "Tools", "Deep", "fasterngio.EXE");
		var odd = Put("Textures", "FasterNGIO.exe");
		Put("Some mod", "meshes", "FasterNGIO.exe");
		Put("Some mod", "Tools", "Textures", "FasterNGIO.exe");
		Put("Some mod", "a", "b", "c", "FasterNGIO.exe");
		Put("Some mod", "NotFasterNGIO.exe");
		Check(Files.Named(f.Mods, ["FasterNGIO.exe"], 3, true).Order(StringComparer.Ordinal).SequenceEqual(new[] { right, odd }.Order(StringComparer.Ordinal)), "a mod that is called Textures is looked into, a folder of that name in a mod is not");
		Equal(right, Files.Named(Path.Combine(f.Mods, "A tool"), ["FasterNGIO.exe"], 3, false).Single(), "and in one mod alone");
		Equal(0, Files.Named(Path.Combine(f.Mods, "Some mod"), ["FasterNGIO.exe"], 2, false).Count(), "neither in the game's folders nor deeper than asked");
	}

	// A PGPatcher that was never set up will not save without an output folder: the box that opens it names the step's own, until it has settings
	static void T_ThePgPatcherNeverSetUpIsToldItsOutputFolder()
	{
		using var f = new FakeMo2();
		var pg = Path.Combine(f.Root, "Tools", "PGPatcher", "PGPatcher.exe");
		Directory.CreateDirectory(Path.GetDirectoryName(pg)!);
		File.WriteAllText(pg, "");
		var ini = Path.Combine(f.Instance, "ModOrganizer.ini");
		File.WriteAllText(ini, ToolFinder.WithExecutable(File.ReadAllText(ini), "PGPatcher", pg, ""));
		var setup = f.WriteSetup(("pgpatcher", new JsonObject { ["executable"] = "PGPatcher", ["output_mod"] = "PG Out" }), ("synthesis", new JsonObject { ["executable"] = "PGPatcher", ["output_mod"] = "Syn Out" }));
		ToolSettings.ToSet Row(string a_step) => ToolSettings.ToSetUp(setup).Single(t => t.Step == a_step);
		Equal(Path.Combine(f.Mods, "PG Out"), Row("pgpatcher").AsksFor, "never set up: the step's output mod");
		Equal(null, Row("synthesis").AsksFor, "no other tool asks for one");
		Directory.CreateDirectory(Path.Combine(Path.GetDirectoryName(pg)!, "cfg"));
		File.WriteAllText(Path.Combine(Path.GetDirectoryName(pg)!, "cfg", "settings.json"), "{\"params\":{}}");
		Equal(null, Row("pgpatcher").AsksFor, "with settings of its own: nothing to tell");
	}

	// A question no step knows ends the step once it stands: never at the first look, which can find its words half put in
	static void T_AnUnknownQuestionIsLookedAtTwice()
	{
		var open = new OpenQuestions();
		Check(!open.Stands("Yes | No | Cancel | Saved.") && !open.Stands("Save and Exit | Exit | Saved."), "each at its first look");
		Check(open.Stands("Save and Exit | Exit | Saved."), "one that says the same again");
		open = new OpenQuestions();
		Equal("False False False True", string.Join(' ', Enumerable.Range(1, 4).Select(n => open.Stands($"Closes in {n}"))), "one that counts down ends it too");
	}

	// A tool opened to be set up is shown in front once, and only to a player who is still there waiting for it
	static void T_AToolThePlayerAskedForIsShown()
	{
		foreach (var (front, shown, why) in new[] { (1, true, "this program in front"), (2, true, "Mod Organizer in front"), (0, true, "nothing in front"), (3, false, "the tool in front already"), (9, false, "the player is somewhere else") }) {
			Equal(shown, Native.MayShow(front, 1, [3, 4], [2]), why);
		}
		Check(!Native.ShowAsked([int.MaxValue]) || !Native.MayShow(Native.ForegroundPid(), Environment.ProcessId, [int.MaxValue], []), "a tool without a window yet is looked for again");
	}

	// The repository's front page, held to the program: the steps in their order and by their names, each command line and option it shows, the
	// options it leaves out nowhere, the keys, how many languages the window has, and the steps a new setup has switched off
	static void T_ReadmeSaysWhatTheProgramDoes()
	{
		using var stream = typeof(Program).Assembly.GetManifestResourceStream("README.md")!;
		using var reader = new StreamReader(stream);
		var readme = reader.ReadToEnd().ReplaceLineEndings("\n");
		var steps = System.Text.RegularExpressions.Regex.Matches(readme, @"^\| `([a-z]+)` \| ([^|]+?) \| ([^|]+?) \|$", System.Text.RegularExpressions.RegexOptions.Multiline);
		Equal(string.Join("\n", StepCatalog.All.Select(s => $"{s.Key}: {s.Name}")), string.Join("\n", steps.Select(m => $"{m.Groups[1].Value}: {m.Groups[2].Value}")), "the steps, their names and their order");
		using var f = new FakeMo2();
		var made = SetupMaker.Make(f.Exe, null, "Test", "New", f.Data);
		foreach (var m in steps.Where(m => made.Steps.Any(s => s.Key == m.Groups[1].Value && s.Key is "cleansave" or "playsave"))) {
			Equal(made.Steps.Single(s => s.Key == m.Groups[1].Value).On, !m.Groups[3].Value.Contains("Off in a new setup", StringComparison.Ordinal), m.Groups[2].Value + " in a new setup");
		}

		// each line of the command block: with everything it shows in brackets, and as short as it allows
		var shown = readme.Split('\n').Where(l => l.StartsWith("\"Tool Runner.exe\" ", StringComparison.Ordinal)).Select(l => l["\"Tool Runner.exe\" ".Length..]).ToList();
		Check(shown.Count > 8, "the command block is there: " + shown.Count);
		foreach (var line in shown) {
			var words = line.Replace("<file>", "x", StringComparison.Ordinal).Replace("<step>", "texgen", StringComparison.Ordinal).Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(w => w.Trim('[', ']')).ToList();
			var bars = words.Select((w, i) => (w, i)).Where(p => p.w == "|").Select(p => p.i).ToList();
			// ("stop | stop-after", "help | version": each a command; "[--only .. | [--from ..] [--until ..]]": either)
			var ways = bars.Count == 0 ? [words] : words.Contains("--setup") ? new[] { words[..bars[0]], [.. words.Take(words.IndexOf("--only")), .. words.Skip(bars[0] + 1)] } : words.Where(w => w != "|").Select(w => new List<string> { w });
			foreach (var way in ways) {
				Equal(null, ToolRunner.App.Cli.NotTaken([.. way]), string.Join(" ", way));
				if (way[0] is not ("help" or "version")) {
					Check(ToolRunner.App.Cli.NotTaken([way[0], "--no-such"]) != null, way[0] + " is a command of the program");
				}
			}
		}
		var json = readme.Split('\n').Single(l => l.StartsWith("`--json` after ", StringComparison.Ordinal));
		foreach (var command in json[..json.IndexOf("prints one JSON", StringComparison.Ordinal)].Split('`').Where((_, i) => i % 2 == 1).Skip(1)) {
			Equal(null, ToolRunner.App.Cli.NotTaken([command, "--json"]), command + " --json");
		}
		foreach (var key in System.Text.RegularExpressions.Regex.Matches(readme, @"\((Ctrl\+\w+|F5)\)").Select(m => m.Groups[1].Value).Distinct()) {
			Check(ToolRunner.App.MainWindow.KeyList.Any(k => k.Keys == key), key + " is a key of the window");
		}
		foreach (var (words, key) in new[] { ("**New setup** (Ctrl+N)", "Ctrl+N"), ("**Check** (F5)", "F5"), ("**Dry run** (Ctrl+D)", "Ctrl+D"), ("**Start** (Ctrl+Enter)", "Ctrl+Enter") }) {
			Check(readme.Contains(words, StringComparison.Ordinal) && words.Contains(ToolRunner.App.MainWindow.KeyList.Single(k => k.Keys == key).What, StringComparison.Ordinal), words);
		}
		Equal(13, ToolRunner.App.WindowWords.Shipped().Append("English").Distinct(StringComparer.Ordinal).Count(), "the window in thirteen languages");
		Check(readme.Contains("the window in thirteen languages", StringComparison.Ordinal), "and it says so");
	}

	// What a run is said to take, against what it takes: whole runs over outputs of 24 MB, one tool writing into its mod and one by way of a work
	// folder, with the backups and the work folder on this drive or another, the bytes on each counted all the while. The peak is never over what was
	// said - that is what a start is refused by -, nor is what was said far over the peak
	static void T_TheForecastHoldsForARealRun()
	{
		var other = OnWine() ? @"Z:\dev\shm" : DriveInfo.GetDrives().Where(d => d is { DriveType: DriveType.Fixed, IsReady: true, AvailableFreeSpace: > 2L << 30 })
			.Select(d => d.RootDirectory.FullName).FirstOrDefault(d => !d.Equals(Path.GetPathRoot(Path.GetTempPath()), StringComparison.OrdinalIgnoreCase));
		if (other == null) {
			Console.WriteLine("      (this PC has one drive: only that one is looked at)");
		}
		const int Old = 24 << 20, New = Old + Old / 10;
		static void Fill(string a_dir, int a_bytes, string a_name)
		{
			// (nothing that packs well: the pack is as big as what goes into it)
			for (var i = 0; i < 8; ++i) {
				var bytes = new byte[a_bytes / 8];
				new Random(i).NextBytes(bytes);
				File.WriteAllBytes(Path.Combine(a_dir, $"{a_name} {i}.bin"), bytes);
			}
		}
		static long Held(string a_dir)
		{
			// (each big file has a name of its own: one that is moved while this looks is met in both its places and is still one)
			var all = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
			try {
				foreach (var file in new DirectoryInfo(a_dir).EnumerateFiles("*", SearchOption.AllDirectories)) {
					try {
						var name = file.Name.Replace(Files.Moving, "", StringComparison.Ordinal);
						all[name] = Math.Max(all.GetValueOrDefault(name), new FileInfo(file.FullName).Length);
					} catch (IOException) {
					}
				}
			} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			}
			return all.Values.Sum();
		}
		foreach (var (backupsApart, workApart, pack) in new[] { (false, false, false), (false, false, true), (true, false, false), (true, false, true), (false, true, false), (true, true, false) }) {
			if (other == null && (backupsApart || workApart)) {
				continue;
			}
			using var f = CutOffSetup();
			var there = Path.Combine(other ?? f.Root, "Tool Runner tests " + Guid.NewGuid().ToString("N"));
			Directory.CreateDirectory(there);
			try {
				var work = Path.Combine(workApart ? there : f.Root, "Work");
				foreach (var mod in new[] { "Output A", "Output B" }) {
					Fill(Path.Combine(f.Mods, mod), Old, "old " + mod);
				}
				StepRegistry.Replace(new FakeStep("landscapefixer", (ctx, _) => {
					WriteOutput(ctx, "landscapefixer", "Output A", "OutA.esp");
					Fill(ctx.Mo2.ModDir("Output A"), New, "new Output A");
				}));
				StepRegistry.Replace(new FakeStep("pgpatcher", (ctx, _) => {
					StepKit.ParkDir(ctx, work, "Work");
					Fill(work, New, "new Output B");
					FakeMo2.Plugin(Path.Combine(work, "OutB.esp"), false);
					StepKit.IntoMod(ctx, "pgpatcher", work, "Output B");
					ctx.SetAfter("Output B");
				}));
				f.WriteSetup(("landscapefixer", new JsonObject { ["output_mod"] = "Output A" }), ("pgpatcher", new JsonObject { ["output_mod"] = "Output B", ["output_dir"] = work }));
				var setup = Setup.Load(f.SetupFile);
				setup.Root["backups"] = Path.Combine(backupsApart ? there : f.Root, "Backups");
				setup.Root["zipBackups"] = pack;
				setup.Save();
				var said = DiskForecast.Build(setup, Mo2Instance.Load(f.Exe, f.Instance), setup.EnabledSteps, DiskForecast.Real with { Volume = p => Files.IsUnder(p, there) ? "there" : "here" });
				var places = new Dictionary<string, string> { ["here"] = f.Root, ["there"] = there };
				var before = places.ToDictionary(p => p.Key, p => Held(p.Value));
				var peak = before.ToDictionary();
				var over = false;
				var looks = 0;
				var watch = new Thread(() => {
					while (!Volatile.Read(ref over)) {
						foreach (var (name, dir) in places) {
							peak[name] = Math.Max(peak[name], Held(dir));
						}
						++looks;
					}
				});
				watch.Start();
				RunOutcome r;
				try {
					r = Runner.Run(new RunRequest(f.SetupFile, f.Data));
				} finally {
					Volatile.Write(ref over, true);
					watch.Join();
				}
				Equal(RunState.Finished, r.State, r.Verdict);
				if (pack) {
					var zip = Directory.GetFiles(setup.BackupDir, "*.zip", SearchOption.AllDirectories).Single();
					Check(new FileInfo(zip).Length < 2 * Old + (1 << 18), $"what does not shrink is not made bigger by the pack: {new FileInfo(zip).Length:#,0} for {2 * Old:#,0}");
				}
				var how = $"backups {(backupsApart ? "on another drive" : "here")}, work folder {(workApart ? "on another drive" : "here")}{(pack ? ", packed" : "")}";
				foreach (var name in places.Keys) {
					var disk = said.Disks.FirstOrDefault(d => d.Key == name);
					var (took, needs, wants) = (peak[name] - before[name], disk?.Needs ?? 0, disk?.Wants ?? 0);
					Console.WriteLine($"      {how}: {name} took {took >> 20} MB at most, said {needs >> 20} needed, {wants >> 20} wanted ({looks} looks)");
					// (a few KB of records and lists beside the outputs)
					Check(took <= (pack ? wants : needs) + (2 << 20) || !pack && took <= wants + (2 << 20) && backupsApart, $"{how}: {name} took {took:#,0} bytes, said {needs:#,0} needed and {wants:#,0} wanted");
					// (what is only wanted stops nothing: with the backups on another drive it holds a moment most tools have not)
					Check(needs <= took + took / 4 + (2 << 20), $"{how}: {name}: far more needed than taken: {needs:#,0} for {took:#,0}");
				}
			} finally {
				Directory.Delete(there, true);
			}
		}
	}

	// Mod lists made up at random - who needs whose plugin, which steps run, are off, or use their old output - and a whole run over each. At every
	// tool the profile is read as that tool would: no plugin that is on lacks a master that is on, nor stands before one. And after the run every
	// mod that was on is on, in the order it had. A run that is refused is refused for an old output, with the plugin and what it lacks
	static void T_NoToolEverMeetsAMissingMaster()
	{
		string[] keys = ["synthesis", "landscapefixer", "pgpatcher", "texgen", "dyndolod"];
		var (began, runs, refusals, kept, broke, halts) = (System.Diagnostics.Stopwatch.StartNew(), 0, 0, 0, 0, 0);
		var from = int.TryParse(Environment.GetEnvironmentVariable("ToolRunnerSeed"), out var named) ? named : 1;
		var most = int.TryParse(Environment.GetEnvironmentVariable("ToolRunnerSeeds"), out var many) ? many : 400;
		// (half a minute of them, and on a busy PC as long as enough of them take)
		for (var seed = from; seed < from + most && (many > 0 || began.Elapsed < TimeSpan.FromSeconds(30) || (runs <= 5 || kept <= 3) && began.Elapsed < TimeSpan.FromMinutes(10)); ++seed) {
			var r = new Random(seed);
			using var f = new FakeMo2();
			// each mod has one plugin; masters are among the ones before it in the load order
			var all = keys.Select(k => (Mod: "Out " + k, Out: true)).Concat(Enumerable.Range(0, 6).Select(i => (Mod: $"Player {i}", Out: false))).OrderBy(_ => r.Next()).ToList();
			static string PluginOf(string a_mod) => a_mod + ".esp";
			var masters = all.Select((m, i) => (m.Mod, Of: all.Take(i).Where(_ => r.Next(4) == 0).Select(x => PluginOf(x.Mod)).Prepend("Skyrim.esm").ToArray())).ToDictionary(x => x.Mod, x => x.Of);
			foreach (var (mod, _) in all) {
				f.Mod(mod, (PluginOf(mod), false, masters[mod]));
			}
			// (off at first: one that nothing which is on needs)
			var off = new HashSet<string>();
			foreach (var (mod, _) in Enumerable.Reverse(all)) {
				if (r.Next(5) == 0 && !all.Any(x => !off.Contains(x.Mod) && masters[x.Mod].Contains(PluginOf(mod)))) {
					off.Add(mod);
				}
			}
			var on = all.Select(x => x.Mod).Where(m => !off.Contains(m)).ToList();
			File.WriteAllLines(Path.Combine(f.ProfileDir, "modlist.txt"), all.Select(x => x.Mod).OrderBy(_ => r.Next()).Select(m => (off.Contains(m) ? "-" : "+") + m).Prepend("# This file was automatically generated by Mod Organizer."));
			File.WriteAllLines(Path.Combine(f.ProfileDir, "plugins.txt"), on.Select(m => "*" + PluginOf(m)).Prepend("# comment"));
			File.WriteAllLines(Path.Combine(f.ProfileDir, "loadorder.txt"), on.Select(PluginOf).Prepend("Skyrim.esm"));
			// (one in four has a tool that fails, half of its new output written)
			var fails = r.Next(4) == 0 ? keys[r.Next(keys.Length)] : "";
			// (and in one of six the player presses Stop in the middle of a tool, and goes on from there later)
			var stops = fails == "" && r.Next(6) == 0 ? keys[r.Next(keys.Length)] : "";
			// (and one in three has a tool whose output takes the place of a player's mod for good)
			var (heir, replaced) = r.Next(3) == 0 ? (keys[r.Next(keys.Length)], $"Player {r.Next(6)}") : ("", "");
			var wrong = new List<string>();
			List<string> Loaded(Mo2Instance a_mo2)
			{
				var p = new Profile(a_mo2, "Test", () => false);
				var paths = p.PluginPaths();
				return [.. File.ReadAllLines(Path.Combine(f.ProfileDir, "plugins.txt")).Where(l => l.StartsWith('*')).Select(l => l[1..]).Where(paths.ContainsKey).Prepend("Skyrim.esm").Distinct()];
			}
			void Look(Mo2Instance a_mo2, string a_when)
			{
				var loaded = Loaded(a_mo2);
				var paths = new Profile(a_mo2, "Test", () => false).PluginPaths();
				for (var i = 1; i < loaded.Count; ++i) {
					foreach (var m in Plugins.Masters(paths[loaded[i]])) {
						var at = loaded.IndexOf(m);
						if (at < 0 || at > i) {
							wrong.Add($"{a_when}: {loaded[i]} {(at < 0 ? "lacks" : "stands before")} {m}");
						}
					}
				}
			}
			foreach (var key in keys) {
				StepRegistry.Replace(new FakeStep(key, (ctx, s) => {
					Look(ctx.Mo2, key);
					// (built from what is there: its plugin needs some of what is loaded)
					var needs = Loaded(ctx.Mo2).Where(p => p == "Skyrim.esm" || p != PluginOf("Out " + key) && r.Next(3) == 0).ToArray();
					StepKit.ParkMod(ctx, key, "Out " + key);
					if (key == fails) {
						File.WriteAllText(Path.Combine(ctx.Mo2.ModDir("Out " + key), "half.txt"), "half made");
						throw new StepFailedException("made up: it fails here");
					}
					if (key == stops) {
						stops = "";
						File.WriteAllText(Path.Combine(ctx.Mo2.ModDir("Out " + key), "half.txt"), "half made");
						Commands.Send(ctx.Journal.Folder, "stop");
						ctx.Pause(TimeSpan.FromSeconds(30));
						throw new StepFailedException("a Stop that nothing came of");
					}
					FakeMo2.Plugin(Path.Combine(ctx.Mo2.ModDir("Out " + key), PluginOf("Out " + key)), false, needs);
					ctx.SetAfter("Out " + key);
				}));
			}
			var setup = f.WriteSetup([.. keys.Select(k => (k, k == heir ? new JsonObject { ["output_mod"] = "Out " + k, ["replaces"] = new JsonArray(replaced) } : new JsonObject { ["output_mod"] = "Out " + k }))]);
			var uses = 0;
			foreach (var step in ((JsonArray)setup.Root["steps"]!).OfType<JsonObject>()) {
				switch (r.Next(5)) {
				case 0:
					step["on"] = false;
					break;
				case 1 or 2:
					step[OldOutput.Key] = true;
					++uses;
					break;
				}
			}
			setup.Save();
			var gate = Runner.CheckStart(new RunRequest(f.SetupFile, f.Data));
			if (!gate.Starts) {
				Check(gate.Why.Contains("its old output cannot be used", StringComparison.Ordinal) || setup.EnabledSteps.Count == 0, $"seed {seed}: refused for something else: {gate.Why}");
				++refusals;
				continue;
			}
			var before = Loaded(Mo2Instance.Load(f.Exe, f.Instance));
			// the lists and every mod's files, byte for byte (Mod Organizer's own note of a mod apart)
			Dictionary<string, string> Everything() => new[] { "modlist.txt", "plugins.txt", "loadorder.txt" }.Select(n => Path.Combine(f.ProfileDir, n))
				.Concat(Directory.GetFiles(f.Mods, "*", SearchOption.AllDirectories).Where(x => !x.EndsWith("meta.ini", StringComparison.OrdinalIgnoreCase)))
				.ToDictionary(x => Path.GetRelativePath(f.Instance, x), x => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(x))));
			var all0 = Everything();
			string Lists() => string.Join(" / ", new[] { "modlist.txt", "plugins.txt", "loadorder.txt" }.Select(n => string.Join(" ", File.ReadAllLines(Path.Combine(f.ProfileDir, n)).Skip(1))));
			var lists0 = Lists();
			var told = RunPreview.Build(setup, Mo2Instance.Load(f.Exe, f.Instance), setup.EnabledSteps).LeftOffWithThem.Select(m => PluginOf(m.Mod)).Order(StringComparer.Ordinal).ToList();
			var halt = setup.EnabledSteps.Any(s => s.Key == stops) ? stops : "";
			var went = Runner.Run(new RunRequest(f.SetupFile, f.Data));
			Journal? stopped = null;
			if (halt != "") {
				Equal(RunState.Stopped, went.State, $"seed {seed}: stopped: {went.Verdict}");
				Look(Mo2Instance.Load(f.Exe, f.Instance), "after the Stop");
				Check(Directory.GetFiles(f.Mods, "half.txt", SearchOption.AllDirectories).Length == 0, $"seed {seed}: nothing half made is left by the Stop");
				stopped = Journal.Load(went.Folder!);
				went = Runner.Run(new RunRequest(f.SetupFile, f.Data, From: halt));
				++halts;
			}
			var failed = setup.EnabledSteps.Any(s => s.Key == fails);
			Equal(failed ? RunState.Failed : RunState.Finished, went.State, $"seed {seed}: {went.Verdict}");
			Check(!File.Exists(Path.Combine(f.Mods, "Out " + fails, "half.txt")), $"seed {seed}: nothing half made is left");
			var mo2 = Mo2Instance.Load(f.Exe, f.Instance);
			Look(mo2, "after the run");
			Check(wrong.Count == 0, $"seed {seed}: " + string.Join("; ", wrong.Take(4)));
			var after = Loaded(mo2);
			var goneFor = Journal.Load(went.Folder!).Step(heir)?.State == StepState.Done || stopped?.Step(heir)?.State == StepState.Done ? PluginOf(replaced) : "";
			// (and off with it: what needs it, by way of others too)
			var gone = goneFor == "" || !before.Contains(goneFor) ? [] : new HashSet<string> { goneFor };
			for (var found = gone.Count > 0; found;) {
				found = before.Where(p => p != "Skyrim.esm" && !gone.Contains(p) && Plugins.Masters(Path.Combine(f.Mods, p[..^4], p)).Any(gone.Contains)).ToList() is { Count: > 0 } more && more.Select(gone.Add).ToList().Count > 0;
			}
			Equal("", string.Join(", ", before.Except(after).Except(gone)), $"seed {seed}: what was on is on");
			Equal("", string.Join(", ", gone.Except(before.Except(after))), $"seed {seed}: what needs a replaced one is off");
			if (goneFor != "") {
				Equal(string.Join(", ", told), string.Join(", ", gone.Where(p => p != goneFor).Order(StringComparer.Ordinal)), $"seed {seed}: and the preview had said so");
			}
			Check(goneFor == "" || !after.Contains(goneFor), $"seed {seed}: {replaced} is replaced, and off");
			var fresh = setup.EnabledSteps.Select(s => PluginOf("Out " + s.Key)).ToHashSet();
			// (and what needs one of them, by way of others too, moves behind it when it has to)
			for (var found = true; found;) {
				found = masters.Where(m => !fresh.Contains(PluginOf(m.Key)) && m.Value.Any(fresh.Contains)).Select(m => fresh.Add(PluginOf(m.Key))).ToList().Count > 0;
			}
			Equal(string.Join(", ", before.Where(p => !fresh.Contains(p) && !gone.Contains(p))), string.Join(", ", after.Where(p => before.Contains(p) && !fresh.Contains(p))), $"seed {seed}: in the order it had");
			var back = Runner.Undo(Journal.Load(went.Folder!));
			// (its first tool failed: nothing to undo, and all as it was already)
			Check(back.State == RunState.Restored || failed && back.Verdict == "this run built nothing to undo", $"seed {seed}: undone: {back.Verdict}");
			if (stopped != null) {
				// (the one before it too: back to where it all began)
				var first = Runner.Undo(Journal.Load(stopped.Folder));
				Check(first.State == RunState.Restored || first.Verdict == "this run built nothing to undo", $"seed {seed}: the stopped one undone: {first.Verdict}");
			}
			var all1 = Everything();
			Equal("", string.Join(", ", all0.Keys.Union(all1.Keys).Where(k => all0.GetValueOrDefault(k) != all1.GetValueOrDefault(k))), $"seed {seed}: undone ({back.Verdict}), every list and file as before the run: {lists0} | now {Lists()} | the run: {went.Verdict}");
			++runs;
			kept += uses;
			broke += failed ? 1 : 0;
		}
		Console.WriteLine($"      {runs} runs, {refusals} refused, {broke} with a tool that failed, {halts} stopped and carried on, {kept} old outputs used");
		Check(many > 0 || runs > 5 && kept > 3, $"enough of them ran: {runs}, {kept}");
	}

	// A plugin built again that needs one further down goes right behind it, and what needs it goes along; the rest keep their places. Two that need
	// each other come to rest, a master-flagged one never goes behind one that is not, and with nothing out of place nothing is written
	static void T_ARebuiltPluginGoesBehindWhatItNeeds()
	{
		(string Order, string Moved, bool Written) After(params (string Plugin, bool Master, string[] Needs)[] a_plugins)
		{
			using var f = new FakeMo2();
			f.Mod("Made", (a_plugins[0].Plugin, a_plugins[0].Master, a_plugins[0].Needs));
			f.Mod("Rest", [.. a_plugins.Skip(1)]);
			File.WriteAllLines(Path.Combine(f.ProfileDir, "modlist.txt"), ["+Rest", "+Made"]);
			// (the list's order is the names' own)
			var order = a_plugins.Select(p => p.Plugin).Order(StringComparer.Ordinal).ToList();
			var (plugins, load) = (Path.Combine(f.ProfileDir, "plugins.txt"), Path.Combine(f.ProfileDir, "loadorder.txt"));
			File.WriteAllLines(plugins, order.Select(p => "*" + p).Prepend("# comment"));
			File.WriteAllLines(load, order.Prepend("Skyrim.esm"));
			var written = false;
			var moved = ProfileOf(f).BehindTheirMasters(["Made"], () => written = true);
			var now = File.ReadAllLines(plugins);
			Equal("# comment", now[0], "the comment stays on top");
			Equal(string.Join(",", now.Skip(1).Select(l => l.TrimStart('*'))), string.Join(",", File.ReadAllLines(load).Skip(1)), "both lists alike");
			Check(now.Skip(1).All(l => l.StartsWith('*')), "every tick kept");
			return (string.Join(" ", now.Skip(1).Select(l => l[1..^4])), string.Join(" ", moved.Select(m => m[..^4])), written);
		}
		Equal(("a b c d", "", false), After(("c.esp", false, ["a.esp"]), ("a.esp", false, []), ("b.esp", false, []), ("d.esp", false, ["c.esp"])), "in place: nothing written");
		Equal(("b c a d", "a", true), After(("a.esp", false, ["c.esp"]), ("b.esp", false, []), ("c.esp", false, []), ("d.esp", false, ["a.esp"])), "behind the one it needs, no further");
		Equal(("c d a b", "a b", true), After(("a.esp", false, ["d.esp"]), ("b.esp", false, ["a.esp"]), ("c.esp", false, []), ("d.esp", false, [])), "and what needs it, behind it");
		Equal(("b a c", "a", true), After(("a.esp", false, ["b.esp", "gone.esp"]), ("b.esp", false, []), ("c.esp", false, [])), "one that is not there moves nothing");
		Equal(("a b c", "", false), After(("a.esm", true, ["b.esp"]), ("b.esp", false, []), ("c.esp", false, [])), "a master never goes behind a plugin that is none");
		var round = After(("a.esp", false, ["b.esp"]), ("b.esp", false, ["a.esp"]), ("c.esp", false, []));
		Equal("a b c", string.Join(" ", round.Order.Split(' ').Order(StringComparer.Ordinal)), "two that need each other: it ends, and none is lost");
	}
}
