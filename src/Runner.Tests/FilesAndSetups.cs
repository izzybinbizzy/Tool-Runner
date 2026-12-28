// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json.Nodes;
using ToolRunner;
using ToolRunner.Steps;

namespace ToolRunner.Tests;

// Files, Mod Organizer's settings file, a profile's lists, setups and their order, the mods that stand in front of a game start
public static partial class Program
{
	// ------------------------------------------------------------------ files
	static void T_AtomicWriteReplacesAndLeavesNoTemp()
	{
		using var f = new FakeMo2();
		var p = Path.Combine(f.Root, "x.txt");
		File.WriteAllText(p, "old");
		Files.WriteAtomic(p, "new");
		Equal("new", File.ReadAllText(p), "content");
		Equal(1, Directory.GetFiles(f.Root, "*x.txt*").Length, "no temp file beside it");
	}

	static void T_DecodeKeepsUtf8Utf16AndBom()
	{
		Equal("é", Files.DecodeText([0xEF, 0xBB, 0xBF, 0xC3, 0xA9]), "utf-8 with bom");
		Equal("a", Files.DecodeText([0xFF, 0xFE, 0x61, 0x00]), "utf-16");
		Equal("abc", Files.DecodeText(Encoding.UTF8.GetBytes("abc")), "plain");
	}

	static void T_UnpackAnsiTwoBytesPerChar()
	{
		var packed = Encoding.Unicode.GetString(Encoding.ASCII.GetBytes("LOD generation done."));
		Check(Native.UnpackAnsi(packed).Contains("LOD generation done", StringComparison.Ordinal), "packed ANSI read back");
		Equal("normal text", Native.UnpackAnsi("normal text"), "plain text untouched");
		// the buffer as xLODGen fills it: the packed half, then as many empty characters (its answer counts bytes)
		var bytes = Encoding.ASCII.GetBytes("[17/17] Tamriel\r\nLOD generation done.");
		var buf = new char[bytes.Length + 1];
		var half = Encoding.Unicode.GetString(bytes);
		half.CopyTo(0, buf, 0, half.Length);
		Check(Native.FromBuffer(buf, bytes.Length).Contains("LOD generation done", StringComparison.Ordinal), "packed text with an empty tail read back");
		var plain = "plain log line".ToCharArray();
		Equal("plain log line", Native.FromBuffer(plain, plain.Length), "a plain buffer untouched");
		// only a log's end is made a text: packed or not is told by the whole of it, and its last letters stand in half as many
		// characters
		var log = string.Concat(Enumerable.Repeat("[00:01] Tamriel 12 34\r\n", 400)) + "LOD generation done.";
		Equal("generation done.", Native.TailOf(log, 16), "the end of a plain text");
		var end = Native.TailOf(Encoding.Unicode.GetString(Encoding.ASCII.GetBytes(log)), 40);
		Check(end.EndsWith("12 34\r\nLOD generation done.", StringComparison.Ordinal) && end.Length is >= 40 and <= 42, "the end of a packed one, unpacked: " + end);
		Equal("", Native.TailOf("", 40), "no text");
	}

	// ------------------------------------------------------------------ MO2's ini
	static void T_QtIniReadsByteArraysAndExecutables()
	{
		using var f = new FakeMo2();
		var mo2 = Mo2Instance.Load(f.Exe, f.Instance);
		Equal(f.Game, mo2.GameDir, "game folder");
		Equal(Path.Combine(f.Instance, "mods"), mo2.ModsDir, "mods folder");
		Equal("Test", mo2.SelectedProfile, "selected profile");
		Check(mo2.Executable("skse") != null, "executables found case-insensitively");
		// an Executables entry's arguments as Qt escapes them: undone once (a share's \\ stays two backslashes)
		var ini = Mo2Instance.ReadQtIni("""
			[customExecutables]
			1\arguments=-o:\"D:\\LOD\\\" -x \\\\srv\\share
			""");
		Equal(@"-o:""D:\LOD\"" -x \\srv\share", ini["customExecutables"]["1\\arguments"], "quotes and backslashes unescaped once");
	}

	// a real Mod Organizer, read only: ToolRunnerRealMo2 = its ModOrganizer.exe, ToolRunnerRealBase = its instance folder (skipped
	// when unset - a build machine has none)
	static void T_RealIniReads()
	{
		var exe = Environment.GetEnvironmentVariable("ToolRunnerRealMo2");
		if (exe == null || !File.Exists(exe)) {
			throw new NotNowException("ToolRunnerRealMo2 not set");
		}
		var mo2 = Mo2Instance.Load(exe);
		if (Environment.GetEnvironmentVariable("ToolRunnerRealBase") is { } b) {
			Equal(b, mo2.BaseDir, "the instance folder");
		}
		Check(mo2.Executables.Any(e => e.Title == "SKSE"), "an SKSE entry");
		Check(Directory.Exists(mo2.GameDir), "the game folder exists");
	}

	// ------------------------------------------------------------------ the profile's files
	static void T_SetModsKeepsLineEndingsAndOtherLines()
	{
		using var f = new FakeMo2();
		var p = ProfileOf(f);
		var before = f.Text("modlist.txt");
		var changed = p.SetMods(["Replaced"], ["Output A"]);
		Equal(1, changed.Count, "only the one that changed is reported");
		var after = f.Text("modlist.txt");
		Check(after.Contains("-Output A\r\n", StringComparison.Ordinal) && after.Contains("+Replaced\r\n", StringComparison.Ordinal), "flags written, CRLF kept");
		Equal(before.Replace("+Output A", "-Output A"), after, "every other line byte for byte");
	}

	static void T_SetModsLfFileStaysLf()
	{
		using var f = new FakeMo2("\n");
		ProfileOf(f).SetMods([], ["Base Mod"]);
		Check(!f.Text("modlist.txt").Contains('\r'), "an LF file stays LF");
	}

	static void T_SetModsRefusesUnknownAndBoth()
	{
		using var f = new FakeMo2();
		var p = ProfileOf(f);
		Throws<KeyNotFoundException>(() => p.SetMods(["Nope"], []), "unknown mod");
		Throws<ArgumentException>(() => p.SetMods(["Base Mod"], ["Base Mod"]), "on and off at once");
	}

	static void T_ProfileRefusesWritesWhileMo2Open()
	{
		using var f = new FakeMo2();
		var p = new Profile(Mo2Instance.Load(f.Exe, f.Instance), "Test", () => true);
		Throws<InvalidOperationException>(() => p.SetMods([], ["Base Mod"]), "a write while MO2 is open");
	}

	static void T_EnsureModAddsFolderAndFirstLine()
	{
		using var f = new FakeMo2();
		var p = ProfileOf(f);
		p.EnsureMod("New Output");
		Check(File.Exists(Path.Combine(f.Mods, "New Output", "meta.ini")), "folder with meta.ini");
		var lines = f.Text("modlist.txt").Split("\r\n");
		Equal("-New Output", lines[1], "first mod line, unticked (the bottom of MO2's pane)");
	}

	static void T_SnapshotRestoreIsByteExactAndKeepsAdded()
	{
		using var f = new FakeMo2();
		var p = ProfileOf(f);
		var snap = p.Snapshot();
		p.EnsureMod("Added Output");
		p.SetMods([], ["Base Mod", "Output A"]);
		File.WriteAllText(Path.Combine(f.ProfileDir, "plugins.txt"), "garbage");
		p.Restore(snap);
		Equal(Encoding.UTF8.GetString(snap["plugins.txt"]), f.Text("plugins.txt"), "plugins.txt byte for byte");
		var ml = f.Text("modlist.txt");
		Check(ml.Contains("+Base Mod", StringComparison.Ordinal) && ml.Contains("+Output A", StringComparison.Ordinal), "ticks back");
		Check(ml.Contains("-Added Output", StringComparison.Ordinal), "the output mod this run added keeps its line");
	}

	static void T_PlacePluginsRules()
	{
		using var f = new FakeMo2();
		f.Mod("PG", ("PGPatcher.esp", false, []));
		f.Mod("Dyn", ("DynDOLOD.esm", true, []), ("DynDOLOD.esp", false, []), ("Occlusion.esp", false, []));
		File.WriteAllText(Path.Combine(f.ProfileDir, "modlist.txt"), "+Dyn\r\n+PG\r\n+Base Mod\r\n+Master Mod\r\n");
		File.WriteAllText(Path.Combine(f.ProfileDir, "plugins.txt"), "*Occlusion.esp\r\n*DynDOLOD.esp\r\n*DynDOLOD.esm\r\nPGPatcher.esp\r\n*MasterMod.esm\r\n*BaseMod.esp\r\nPG_1.esp\r\n");
		var p = ProfileOf(f);
		p.PlacePlugins([new("PGPatcher.esp", "last_master", true), new("DynDOLOD.esm", "after:PGPatcher.esp"), new("DynDOLOD.esp", "end"), new("Occlusion.esp", "end"), new("PG_1.esp", "end", true)]);
		var lines = f.Text("plugins.txt").Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
		Equal("*MasterMod.esm,*PGPatcher.esp,*DynDOLOD.esm,*BaseMod.esp,*DynDOLOD.esp,*Occlusion.esp,PG_1.esp", string.Join(",", lines), "placed and ticked, a plugin nothing provides left unticked");
	}

	static void T_ActivateNewMasterGoesToEndOfMasterBlock()
	{
		using var f = new FakeMo2();
		f.Mod("New", ("NewMaster.esm", true, []), ("NewPlugin.esp", false, []));
		var p = ProfileOf(f);
		p.SetMods(["Base Mod"], []);
		File.WriteAllText(Path.Combine(f.ProfileDir, "modlist.txt"), "+New\r\n" + f.Text("modlist.txt"));
		p.ActivatePlugins(["New"]);
		var lo = f.Text("loadorder.txt").Split("\r\n", StringSplitOptions.RemoveEmptyEntries).ToList();
		Equal(lo.IndexOf("MasterMod.esm") + 1, lo.IndexOf("NewMaster.esm"), "new master right after the last master");
		Equal("NewPlugin.esp", lo[^1], "new plugin at the end");
		Check(f.Text("plugins.txt").Contains("*NewMaster.esm", StringComparison.Ordinal), "ticked in plugins.txt");
	}

	static void T_DependentsFollowMasterChains()
	{
		using var f = new FakeMo2();
		var dep = ProfileOf(f).Dependents(["Output A"]);
		Check(dep.ContainsKey("Output B") && dep.ContainsKey("Needs B"), "a mod needing OutA, and one needing that, go off too: " + string.Join(", ", dep.Keys));
		// a setup that spells the mod otherwise than the list finds the same dependents
		var spelt = ProfileOf(f).Dependents(["output a"]);
		Check(spelt.ContainsKey("Output B") && spelt.ContainsKey("Needs B"), "the same dependents for another spelling: " + string.Join(", ", spelt.Keys));
		// a second ticked mod that ships the same master keeps it there: nothing needs to go off with the first
		f.Mod("Copy A", ("OutA.esp", false, []));
		var list = Path.Combine(f.ProfileDir, "modlist.txt");
		File.WriteAllText(list, File.ReadAllText(list).Replace("+Base Mod", "+Copy A\r\n+Base Mod", StringComparison.Ordinal));
		Equal(0, ProfileOf(f).Dependents(["Output A"]).Count, "another copy of its master stays on");
		Check(ProfileOf(f).Dependents(["Output A", "Copy A"]).ContainsKey("Output B"), "every copy going off takes it along");
		// a master the game's Data folder ships too is never missing when the only mod that also ships it goes off
		f.Mod("Output C", ("Skyrim.esm", true, []));
		f.Mod("Needs Sky", ("NeedsSky.esp", false, ["Skyrim.esm"]));
		File.WriteAllText(list, File.ReadAllText(list).Replace("+Base Mod", "+Output C\r\n+Needs Sky\r\n+Base Mod", StringComparison.Ordinal));
		Equal(0, ProfileOf(f).Dependents(["Output C"]).Count, "the game's own copy of the master keeps its dependent on");
	}

	static void T_DeactivatePluginsUnticksOnly()
	{
		using var f = new FakeMo2();
		ProfileOf(f).DeactivatePlugins(["Replaced"]);
		var t = f.Text("plugins.txt");
		Check(t.Contains("\r\nOld.esp\r\n", StringComparison.Ordinal) && !t.Contains("*Old.esp", StringComparison.Ordinal), "unticked, not removed");
	}

	static void T_PluginMastersRead()
	{
		using var f = new FakeMo2();
		Equal("OutA.esp", Plugins.Masters(Path.Combine(f.Mods, "Output B", "OutB.esp")).Single(), "MAST read");
		Check(Plugins.IsMaster(Path.Combine(f.Mods, "Master Mod", "MasterMod.esm")), "ESM flag");
		Check(!Plugins.IsMaster(Path.Combine(f.Mods, "Base Mod", "BaseMod.esp")), "not a master");

		// a field longer than 65,535 bytes carries its length in a field before it: the masters after it are still found
		using var body = new MemoryStream();
		void Field(string a_type, byte[] a_data, bool a_long = false)
		{
			if (a_long) {
				body.Write("XXXX"u8);
				body.Write(BitConverter.GetBytes((ushort)4));
				body.Write(BitConverter.GetBytes((uint)a_data.Length));
			}
			body.Write(Encoding.ASCII.GetBytes(a_type));
			body.Write(BitConverter.GetBytes((ushort)(a_long ? 0 : a_data.Length)));
			body.Write(a_data);
		}
		Equal("Мой мод.esp", Files.DecodeName("Мой мод.esp"u8), "a master named in other letters reads as its file's name");
		Equal("Plain.esm", Files.DecodeName("Plain.esm"u8), "and a plain one as ever");
		byte[] old = [0xC9, (byte)'t', 0xE9];
		Equal(Files.AnsiEncoding.GetString(old), Files.DecodeName(old), "bytes that are no UTF-8 are read in the PC's code page");
		Field("MAST", "First.esm\0"u8.ToArray());
		Field("ONAM", new byte[70000], true);
		Field("MAST", "Second.esm\0"u8.ToArray());
		var head = new byte[24];
		"TES4"u8.CopyTo(head);
		BitConverter.GetBytes((uint)body.Length).CopyTo(head, 4);
		var odd = Path.Combine(f.Root, "Odd.esp");
		File.WriteAllBytes(odd, [.. head, .. body.ToArray()]);
		Equal("First.esm, Second.esm", string.Join(", ", Plugins.Masters(odd)), "a long field is stepped over by its real length");

		// a plugin that ends inside its header is one whose masters are not known - never one that needs none
		var whole = File.ReadAllBytes(Path.Combine(f.Mods, "Output B", "OutB.esp"));
		File.WriteAllBytes(odd, whole[..30]);
		Throws<IOException>(() => Plugins.Masters(odd), "a plugin that ends inside its list of masters");
		File.WriteAllBytes(odd, whole[..10]);
		Throws<IOException>(() => Plugins.Masters(odd), "a plugin that ends inside its first bytes");
		File.WriteAllBytes(odd, [.. whole[..28], 0xFF, 0xFF, .. whole[30..]]);
		Throws<IOException>(() => Plugins.Masters(odd), "a field that runs past the header's end");
		File.WriteAllText(odd, "x");
		Equal(0, Plugins.Masters(odd).Count, "a file that is no plugin needs none");
		File.WriteAllBytes(odd, "TE"u8.ToArray());
		Throws<IOException>(() => Plugins.Masters(odd), "a plugin cut down to its first two bytes");
		var longer = (byte[])head.Clone();
		BitConverter.GetBytes((uint)body.Length + 3).CopyTo(longer, 4);
		File.WriteAllBytes(odd, [.. longer, .. body.ToArray(), 1, 2, 3]);
		Throws<IOException>(() => Plugins.Masters(odd), "bytes left over after the header's last field");
		File.WriteAllBytes(Path.Combine(f.Mods, "Needs B", "NeedsB.esp"), whole[..30]);
		Throws<IOException>(() => ProfileOf(f).Dependents(["Output A"]), "what goes off with a mod is not worked out past a plugin cut short");
	}

	// ------------------------------------------------------------------ setups and order
	static void T_OrderWarningsCatchTheOldOrder()
	{
		var old = new[] { "cleansave", "xlodgen", "acmos", "grass", "landscapefixer", "pgpatcher", "treelodgen", "texgen", "dyndolod", "synthesis", "pandora", "shaders" };
		var w = StepCatalog.OrderWarnings(old);
		Check(w.Any(x => x.StartsWith("Synthesis runs after DynDOLOD", StringComparison.Ordinal)), "Synthesis after DynDOLOD is warned");
		Check(w.Any(x => x.StartsWith("Landscape Fixer runs after xLODGen", StringComparison.Ordinal)), "Landscape Fixer after xLODGen is warned");
		Equal(2, w.Count, "those two warnings and no other: " + string.Join(" | ", w));
		Equal(0, StepCatalog.OrderWarnings(StepCatalog.DefaultOrder.ToList()).Count, "the default order is safe");
		foreach (var lod in new[] { "xlodgen", "dyndolod", "anvillod", "easylod" }) {
			Check(StepCatalog.OrderWarnings([lod, "cleansave"]) is [var late] && late.StartsWith("Clean save runs after " + StepCatalog.Name(lod), StringComparison.Ordinal), $"a clean save made with what {lod} just built switched on is warned about");
		}
		// AnvilLOD stands where DynDOLOD stands: before the patches it reads is warned about, as it is for DynDOLOD
		var anvil = StepCatalog.OrderWarnings(["anvillod", "pgpatcher", "grass", "playsave"]);
		Check(anvil.Count == 2 && anvil.Any(x => x.StartsWith("PGPatcher runs after AnvilLOD", StringComparison.Ordinal)) && anvil.Any(x => x.StartsWith("Grass cache runs after AnvilLOD", StringComparison.Ordinal)),
			"AnvilLOD before PGPatcher and the grass cache: " + string.Join(" | ", anvil));
		Equal(StepCatalog.OrderWarnings(old).Count, StepCatalog.OrderBreaks(old).Count, "each warning is one broken rule");
		var first = StepCatalog.OrderBreaks(old)[0];
		Equal(StepCatalog.OrderWarnings(old)[0], StepCatalog.RunsAfter.Replace("{0}", StepCatalog.Name(first.Before), StringComparison.Ordinal)
			.Replace("{1}", StepCatalog.Name(first.After), StringComparison.Ordinal).Replace("{2}", first.Why, StringComparison.Ordinal), "the window's text with its three places filled is the check's own line");
	}

	static void T_PlanOnlyFromUntil()
	{
		using var f = new FakeMo2();
		var s = f.WriteSetup(("landscapefixer", []), ("synthesis", []), ("pgpatcher", []), ("texgen", []));
		Equal("synthesis", string.Join(",", Runner.Plan(s, "synthesis", null, null).Select(x => x.Key)), "only");
		Equal("pgpatcher,texgen", string.Join(",", Runner.Plan(s, null, "pgpatcher", null).Select(x => x.Key)), "from");
		Equal("pgpatcher,texgen", string.Join(",", Runner.Plan(s, null, StepCatalog.Name("pgpatcher").ToLowerInvariant(), "TexGen").Select(x => x.Key)), "by the names the window shows");
		Equal("landscapefixer,synthesis", string.Join(",", Runner.Plan(s, null, null, "synthesis").Select(x => x.Key)), "until");
		Throws<ArgumentException>(() => Runner.Plan(s, null, "texgen", "landscapefixer"), "a range the wrong way round");
		Throws<ArgumentException>(() => Runner.Plan(s, "dyndolod", null, null), "a step the setup does not have");
	}

	// PGLite ticked in the profile switches the PGPatcher step off once, with a notice, and the player's own tick of it is kept
	// until PGLite is unticked
	static void T_PgLiteUnticksPgPatcherUntilThePlayerTicksIt()
	{
		using var f = new FakeMo2();
		var s = f.WriteSetup(("landscapefixer", []), ("pgpatcher", []));
		Equal(null, s.ApplyPgLiteRule(false), "no PGLite: nothing changes");
		var note = s.ApplyPgLiteRule(true);
		Check(note?.Contains("PGLite", StringComparison.Ordinal) == true, "PGLite ticked: PGPatcher switched off with a notice: " + note);
		Equal("landscapefixer", string.Join(",", Runner.Plan(s, null, null, null).Select(x => x.Key)), "PGPatcher left out of the run");
		Equal(null, s.ApplyPgLiteRule(true), "still unticked: it stays off, nothing new");
		s.Root["steps"]!.AsArray().OfType<JsonObject>().First(o => Setup.Str(o, "step") == "pgpatcher")["on"] = true;
		Equal("", s.ApplyPgLiteRule(true), "the player ticked it back: kept as their choice");
		Equal("landscapefixer,pgpatcher", string.Join(",", Runner.Plan(s, null, null, null).Select(x => x.Key)), "PGPatcher runs again");
		Equal(null, s.ApplyPgLiteRule(true), "their tick stays");
		Equal("", s.ApplyPgLiteRule(false), "PGLite unticked: their choice is cleared");
		Check(s.ApplyPgLiteRule(true) is { Length: > 0 }, "PGLite ticked again later: switched off again");
		Check(s.ApplyPgLiteRule(false)?.Contains("switched on again", StringComparison.Ordinal) == true, "PGLite gone while the step was still off by the rule: on again, and said");
		Equal("landscapefixer,pgpatcher", string.Join(",", Runner.Plan(s, null, null, null).Select(x => x.Key)), "so PGPatcher runs again without PGLite");
		Equal(null, s.ApplyPgLiteRule(false), "and nothing more to do");
		// PGLite is known by its own plugin, whatever the player's mod folder is called
		var profile = ProfileOf(f);
		Check(!Runner.PgLiteTicked(profile), "no PGLite in the profile");
		f.Mod("PG Lite 2.4 (my copy)");
		Directory.CreateDirectory(Path.Combine(f.Mods, "PG Lite 2.4 (my copy)", "SKSE", "Plugins"));
		File.WriteAllText(Path.Combine(f.Mods, "PG Lite 2.4 (my copy)", "SKSE", "Plugins", "PGLite.dll"), "x");
		var list = Path.Combine(f.ProfileDir, "modlist.txt");
		File.WriteAllText(list, File.ReadAllText(list).Replace("+Base Mod", "-PG Lite 2.4 (my copy)\r\n+Base Mod", StringComparison.Ordinal));
		Check(!Runner.PgLiteTicked(profile), "there but unticked: not counted");
		File.WriteAllText(list, File.ReadAllText(list).Replace("-PG Lite 2.4 (my copy)", "+PG Lite 2.4 (my copy)", StringComparison.Ordinal));
		Check(Runner.PgLiteTicked(profile), "ticked under another folder name: found by its plugin");
		// a start applies it: a dry run says it and writes nothing, a start keeps it in the setup too, the next one has nothing more to say
		var file = f.WriteSetup(("landscapefixer", []), ("pgpatcher", [])).File;
		var before = File.ReadAllText(file);
		foreach (var (keep, said) in new[] { (false, true), (true, true), (true, false) }) {
			var gate = Runner.CheckStart(new RunRequest(file, f.Data), keep);
			Equal("landscapefixer", string.Join(",", gate.Todo.Select(x => x.Key)), $"kept {keep}: PGPatcher does not run");
			Equal(said, gate.Check.Exists(i => i.Step == "pgpatcher" && i.Text.StartsWith("PGLite is ticked", StringComparison.Ordinal)), $"kept {keep}: the notice");
			Equal(!keep, File.ReadAllText(file) == before, $"kept {keep}: the setup's file");
		}
		Check(Setup.Load(file).Steps.Find(x => x.Key == "pgpatcher") is { On: false }, "it is switched off in the setup");
	}

	// every box of every process the run started is seen the whole run, named, answered when the
	// runner knows it, and one of the game's that nobody can answer stops the step with its words
	static void T_EveryBoxIsNamedAndTheKnownOnesAnswered()
	{
		using var f = new FakeMo2();
		using var log = new RunLog(Path.Combine(f.Data, "box log"));
		var lines = new List<string>();
		log.Line += (t, _) => lines.Add(t);
		var open = new List<BoxWatch.Open>();
		var pressed = new List<string>();
		var shown = new List<string>();
		var ended = 0;
		BoxWatch.Open Box(long a_id, string a_image, bool a_game, string a_title, string a_text, params string[] a_buttons) =>
			new(a_id, new BoxSeen(a_image, a_game, a_title, a_text, a_buttons), b => {
				lock (pressed) {
					pressed.Add($"{a_id}:{b}");
				}
			});
		BoxWatch Watch() => new(() => open, log, shown.Add, () => ++ended) { Wait = TimeSpan.FromSeconds(60) };
		var t0 = new DateTime(2026, 11, 14, 12, 0, 0, DateTimeKind.Utc);

		using (var w = Watch()) {
			w.LookOnce(t0);
			Equal(0, lines.Count + pressed.Count + shown.Count, "nothing open: nothing said");
			// the cache mod's question, as its own source words it
			open.Add(Box(1, "SkyrimSE.exe", true, "Cache Recursive Directory Walk", "Do you want to generate CRDW cache files?", "Yes", "No"));
			w.LookOnce(t0);
			Equal("1:Yes", string.Join(",", pressed), "its question is answered Yes");
			Check(lines.Any(l => l.StartsWith("a box is open - SkyrimSE.exe: \"Cache Recursive Directory Walk\"", StringComparison.Ordinal)), "named in the log: " + string.Join(" | ", lines));
			Check(lines.Contains(Crdw.Answered), "and why it was answered so");
			w.LookOnce(t0.AddSeconds(3));
			Equal(1, pressed.Count, "not pressed again at the next look");
			w.LookOnce(t0.AddSeconds(11));
			Equal(2, pressed.Count, "pressed again when it still stands ten seconds on");
			open.Clear();
			w.LookOnce(t0.AddSeconds(14));
			Equal(null, w.Blocked, "it closed: nothing is blocked");
			Equal(0, ended, "and the game goes on");
		}

		// the same question from a Skyrim the PLAYER started under the run's Mod Organizer: theirs to answer - only named
		pressed.Clear();
		shown.Clear();
		lines.Clear();
		using (var w = Watch()) {
			open.Add(Box(11, "SkyrimSE.exe", false, "Cache Recursive Directory Walk", "Do you want to generate CRDW cache files?", "Yes", "No"));
			w.LookOnce(t0);
			w.LookOnce(t0.AddSeconds(61));
			Equal(0, pressed.Count, "the cache mod's question in a game the player started is never answered for them");
			Check(lines.Any(l => l.StartsWith("a box is open - SkyrimSE.exe: \"Cache Recursive Directory Walk\"", StringComparison.Ordinal)) && !lines.Contains(Crdw.Answered), "it is named, and not said to be answered: " + string.Join(" | ", lines));
			Check(w.Blocked == null && ended == 0, "and it neither stops a step nor ends a game");
			open.Clear();
		}
		Equal(BoxMove.Press, KnownBoxes.Judge(new BoxSeen("SkyrimSE.exe", true, "Cache Recursive Directory Walk", "Do you want to generate CRDW cache files?", ["Yes", "No"])).Move, "the run's own game's is answered");
		Equal(BoxMove.Name, KnownBoxes.Judge(new BoxSeen("SkyrimSE.exe", false, "Cache Recursive Directory Walk", "Do you want to generate CRDW cache files?", ["Yes", "No"])).Move, "the player's game's is only named");
		// a box of the run's game that nothing here knows: closed by the button that takes nothing on,
		// unless the setup leaves such boxes to the player
		var notKnown = new BoxSeen("SkyrimSE.exe", true, "Some Mod", "Reset all of its settings?", ["Yes", "No"]);
		Equal(BoxMove.Stop, KnownBoxes.Judge(notKnown).Move, "left to the player where the setup says so: never guessed at");
		var closedBox = KnownBoxes.Judge(notKnown, true);
		Check(closedBox.Move == BoxMove.Press && closedBox.Button == "No" && closedBox.Note.Contains("does not know", StringComparison.Ordinal), "closed with its declining button, and named: " + closedBox.Note);
		Equal("Ignore", KnownBoxes.Judge(new BoxSeen("SkyrimSE.exe", true, "Error", "Something failed", ["Abort", "Retry", "Ignore"]), true).Button, "Windows' own three: Ignore");
		Equal(BoxMove.Stop, KnownBoxes.Judge(new BoxSeen("SkyrimSE.exe", true, "Working", "Packing the archives ...", ["Cancel"]), true).Move, "a box whose one button is Cancel shows something at work: never pressed");
		// a box in words, as the log and the run's notes name it: whose it is, its title, its words, its buttons
		Equal("SkyrimSE.exe: \"Error\" - Something failed [Abort / Retry / Ignore]",
			KnownBoxes.Describe(new BoxSeen("SkyrimSE.exe", true, "Error", "Something failed", ["Abort", "Retry", "Ignore"])), "a box in words");
		Equal("a program of the run: \"Note\"", KnownBoxes.Describe(new BoxSeen("", false, "Note", "  ", [])), "no program's name, no words, no buttons");
		Check(KnownBoxes.Describe(new BoxSeen("x.exe", false, "T", new string('a', 400), [])).EndsWith("a ...", StringComparison.Ordinal), "a long text cut short");
		// a plugin by its ending, in any letter case
		Check(Plugins.IsPlugin("Skyrim.ESM") && Plugins.IsPlugin("Patch.esl") && !Plugins.IsPlugin("Patch.esp.bak") && !Plugins.IsPlugin("esp"), "a plugin is known by its ending");
		Equal(BoxMove.Name, KnownBoxes.Judge(new BoxSeen("TexGenx64.exe", false, "TexGen", "Exit TexGen?", ["Yes", "No"]), true).Move, "a tool's own box is only named, whatever the setup says about the game's");

		pressed.Clear();
		shown.Clear();
		using (var w = Watch()) {
			open.Add(Box(2, "SkyrimSE.exe", true, "Some Mod", "Reset every setting?", "Yes", "No"));
			w.LookOnce(t0);
			Equal(0, pressed.Count, "a question nobody here knows is never answered for the player");
			Check(shown.Count == 1 && shown[0].Contains("Reset every setting?", StringComparison.Ordinal) && shown[0].Contains("60 seconds", StringComparison.Ordinal), "the window says it and how long it has: " + string.Join(" | ", shown));
			w.LookOnce(t0.AddSeconds(59));
			Equal(null, w.Blocked, "inside the wait a player may still answer it");
			w.LookOnce(t0.AddSeconds(61));
			Check(w.Blocked is { } b && b.Contains("Reset every setting?", StringComparison.Ordinal) && b.Contains("[Yes / No]", StringComparison.Ordinal) && b.Contains("run again from this step", StringComparison.Ordinal),
				"after it the step stops with the box's own words: " + w.Blocked);
			Equal(1, ended, "and its game is ended");
			w.LookOnce(t0.AddSeconds(70));
			Equal(1, ended, "once");
			open.Clear();
		}

		pressed.Clear();
		shown.Clear();
		ended = 0;
		using (var w = Watch()) {
			open.Add(Box(3, "DynDOLODx64.exe", false, "DynDOLOD", "Something to decide", "Yes", "No"));
			open.Add(Box(4, "FasterArchivesTool.exe", true, "Faster Archives", "Faster Archives has detected unconverted archives", "Repack now", "Cancel"));
			open.Add(Box(5, "skse64_loader.exe", true, "SKSE Plugin Loader", "A DLL plugin has failed to load correctly. Continue loading?", "Yes", "No"));
			open.Add(Box(6, "SkyrimSE.exe", true, "Notice", "Your settings were reset.", "OK"));
			w.LookOnce(t0);
			Equal("5:No,6:OK", string.Join(",", pressed), "SKSE's plugin question gets No, a one-button notice is acknowledged, the others are not pressed");
			Check(w.GameSaidWithin(TimeSpan.FromMinutes(2), t0.AddSeconds(30))?.Contains("Your settings were reset.", StringComparison.Ordinal) == true,
				"what the game last said in a box is kept for a step that finds it gone: " + w.GameSaidWithin(TimeSpan.FromMinutes(2), t0.AddSeconds(30)));
			Equal(null, w.GameSaidWithin(TimeSpan.FromMinutes(2), t0.AddMinutes(5)), "but not for a close long after it");
			open.RemoveAll(o => o.Id is 5 or 6);
			w.LookOnce(t0.AddMinutes(30));
			Equal(2, pressed.Count, "a tool's own box and Faster Archives' window are never pressed");
			Equal(null, w.Blocked, "nor a reason to stop: the step that runs the tool, and the player, answer those");
			Equal(0, ended, "no game is ended over them");
			Check(shown[^1].Contains("DynDOLODx64.exe", StringComparison.Ordinal) && shown[^1].Contains(Asks.Repack, StringComparison.Ordinal), "both are said in the window: " + shown[^1]);
			open.Clear();
			w.LookOnce(t0.AddMinutes(31));
			Equal("", shown[^1], "and no longer once they closed");
		}

		// a box of the game whose one button is Cancel (something is going on behind it): never pressed, and the step stops on it
		pressed.Clear();
		ended = 0;
		using (var w = Watch()) {
			open.Add(Box(8, "SkyrimSE.exe", true, "Working", "Rebuilding the cache, please wait.", "Cancel"));
			w.LookOnce(t0);
			w.LookOnce(t0.AddSeconds(61));
			Equal(0, pressed.Count, "a lone Cancel is not pressed");
			Check(w.Blocked?.Contains("Rebuilding the cache", StringComparison.Ordinal) == true && ended == 1, "the step stops with the box's words: " + w.Blocked);
			open.Clear();
		}

		// the watch on its own thread: a box that opens is answered within its beat, and it stops when the run ends
		var every = BoxWatch.Every;
		var endWait = BoxWatch.EndWait;
		BoxWatch.Every = TimeSpan.FromMilliseconds(40);
		BoxWatch.EndWait = TimeSpan.FromMilliseconds(300);
		try {
			// the run ends while a look is still out reading a window that does not answer: the end does not wait for it, and
			// when that look comes back it presses nothing and ends no game
			using var hung = new ManualResetEventSlim(false);
			using var isOut = new ManualResetEventSlim(false);
			var late = 0;
			var stuck = new BoxWatch(() => {
				isOut.Set();
				hung.Wait(TimeSpan.FromSeconds(30));
				return [new BoxWatch.Open(9, new BoxSeen("SkyrimSE.exe", true, "Notice", "Your settings were reset.", ["OK"]), _ => Interlocked.Increment(ref late))];
			}, log, _ => Interlocked.Increment(ref late), () => Interlocked.Increment(ref late));
			stuck.Start();
			Check(isOut.Wait(TimeSpan.FromSeconds(5)), "the look is out");
			var ending = Stopwatch.StartNew();
			stuck.Dispose();
			Check(InTime(ending.Elapsed, TimeSpan.FromSeconds(5)), "the run's end does not wait for a look that sits in a hung window: " + ending.Elapsed);
			hung.Set();
			Check(stuck.Ended(TimeSpan.FromSeconds(20)), "the look has come back and the watch's thread has ended");
			Equal(0, late, "a look that comes back after the run let go of the watch presses nothing, ends no game and tells the window nothing");

			// ... and a look held up INSIDE its acting (a log line the disk holds up) while the run ends: the end does not
			// wait for it for ever, and when the look goes on, no press and no game's end begins any more
			using var release = new ManualResetEventSlim(false);
			using var inLog = new ManualResetEventSlim(false);
			using var slowLog = new RunLog(Path.Combine(f.Data, "box log held up"));
			slowLog.Line += (t, _) => {
				if (t.StartsWith("a box is open", StringComparison.Ordinal) && !inLog.IsSet) {
					inLog.Set();
					release.Wait(TimeSpan.FromSeconds(30));
				}
			};
			var lateActs = 0;
			var heldUp = new BoxWatch(() => [
				new BoxWatch.Open(10, new BoxSeen("SkyrimSE.exe", true, "Notice", "Your settings were reset.", ["OK"]), _ => Interlocked.Increment(ref lateActs)),
				new BoxWatch.Open(11, new BoxSeen("SkyrimSE.exe", true, "Some Mod", "Reset every setting?", ["Yes", "No"]), _ => Interlocked.Increment(ref lateActs))],
				slowLog, _ => Interlocked.Increment(ref lateActs), () => Interlocked.Increment(ref lateActs)) { Wait = TimeSpan.Zero };
			heldUp.Start();
			Check(inLog.Wait(TimeSpan.FromSeconds(5)), "the look is held up in its log line");
			var letGo = Stopwatch.StartNew();
			heldUp.Dispose();
			Check(InTime(letGo.Elapsed, TimeSpan.FromSeconds(5)), "the run's end does not wait for it for ever: " + letGo.Elapsed);
			release.Set();
			Check(heldUp.Ended(TimeSpan.FromSeconds(20)), "the look has gone on and the watch's thread has ended");
			Equal(0, lateActs, "held up inside its acting while the run ended: no press, no game's end and no line for the window begins after");

			// a game the player started under the run's Mod Organizer is theirs with everything it starts
			Check(RunWindows.GameFlag(true, 5, pid => pid == 5) && !RunWindows.GameFlag(true, 5, pid => pid == 6), "a program under the run's own game is the game's; under the player's game it is not");
			Check(RunWindows.GameFlag(true, null, _ => false) && !RunWindows.GameFlag(false, 5, _ => true) && RunWindows.GameFlag(true, 5, null), "one under no game keeps its own flag, and none is made up");

			pressed.Clear();
			var live = new List<BoxWatch.Open>();
			using var w = new BoxWatch(() => {
				lock (live) {
					return live.ToList();
				}
			}, log, _ => { }, null);
			w.Start();
			lock (live) {
				live.Add(Box(7, "SkyrimSE.exe", true, "Cache Recursive Directory Walk", "Do you want to generate CRDW cache files?", "Yes", "No"));
			}
			var sw = Stopwatch.StartNew();
			while (sw.Elapsed < TimeSpan.FromSeconds(5)) {
				lock (pressed) {
					if (pressed.Count > 0) {
						break;
					}
				}
				Thread.Sleep(20);
			}
			Equal("7:Yes", pressed.FirstOrDefault(), "answered by the running watch");
		} finally {
			BoxWatch.Every = every;
			BoxWatch.EndWait = endWait;
		}
	}

	// Faster Archives closes the game itself for its offer (no crash), and Cached Recursive Directory Walk keeps a list of the
	// game's files that a run makes old: both are known by their own files, and a setting changed for a run goes back
	static void T_TheTwoModsThatStandInFrontOfAGameStart()
	{
		const string handOff = "[22:28:13.215] [67820] [info] handed off to D:\\Game\\data\\SKSE\\Plugins\\FasterArchives\\FasterArchivesTool.exe --dialog \"D:\\Game\\Data\" --mode mo2-in-place; closing the game until it is done";
		Check(FasterArchives.HandedOff("[22:28:12.638] [info] Faster Archives v1.1.0\n" + handOff), "its own last line says it closed the game");
		Check(!FasterArchives.HandedOff("[22:28:12.638] [info] Faster Archives v1.1.0\n[info] 2 archives to repack"), "a start that goes on is none");
		Check(FasterArchives.OfferOn("[Repack]\r\nbOfferRepack=1\r\n") && FasterArchives.OfferOn("[Repack]\r\n;bOfferRepack=0\r\n") && !FasterArchives.OfferOn("[Repack]\r\nbOfferRepack=0\r\n") &&
			!FasterArchives.OfferOn("[Repack]\nbOfferRepack = 0 ; off\n"), "whether it offers, off its own file");
		Check(FasterArchives.IsTool("FasterArchivesTool.exe") && !FasterArchives.IsTool("SkyrimSE.exe"), "its own program by its name");
		Check(InGame.IsCrashReport("crash-2026-11-07-23-07-14.log") && !InGame.IsCrashReport("CrashLogger.log") && !InGame.IsCrashReport("CrashLoggerSSE.log"),
			"a crash logger's own plugin log is no crash report (a game that only closed was once called crashed over it)");

		const string crdwIni = "; CRDW INI\r\n[General]\r\nShowPopUp=b:false\r\nMode=s:LOAD\r\nLogging=b:true\r\n";
		Equal((false, "LOAD"), Crdw.Parse(crdwIni), "its question off and LOAD behind it");
		Equal((true, "LOAD"), Crdw.Parse("[General]\r\nLogging=b:true\r\n"), "its own defaults for missing lines");
		Equal((false, "CACHE"), Crdw.Parse("[General]\nShowPopUp = b:false\nMode = s:cache\n"), "spaces and case");
		var blind = new Crdw.State("x", false, "LOAD");
		var asks = new Crdw.State("x", true, "LOAD");
		Equal(null, Crdw.AfterRun(null, true, false, false), "the mod is not there: nothing to say");
		Equal(null, Crdw.AfterRun(blind, false, false, false), "a run that built nothing made nothing old");
		Check(Crdw.AfterRun(blind, true, false, true)?.Contains("CACHE", StringComparison.Ordinal) == true, "it loads its old list without asking, and the game made none anew after the run's last change: said after the run");
		Equal(null, Crdw.AfterRun(blind, true, true, true), "the game made its list anew after the last thing the run changed: nothing left to do");
		Equal(null, Crdw.AfterRun(asks, true, false, true), "its question was answered Yes at the run's last game start");
		Check(Crdw.AfterRun(asks, true, false, false)?.Contains("answer Yes", StringComparison.Ordinal) == true, "no game start after the last tool: answer Yes next time");
		// a command of the setup ran after the game last made its list: whether it changed a game file nobody can tell from
		// here, so the list is never called current after it - the player is told what to do if it does
		Check(Crdw.AfterRun(blind, true, false, true, true)?.Contains("command after the run", StringComparison.Ordinal) == true, "a command after the run, after the game's last list: said, with what to do if it changes game files");
		Check(Crdw.AfterRun(blind, false, false, false, true)?.Contains("command after the run", StringComparison.Ordinal) == true, "also after a run that changed nothing itself");
		Check(Crdw.AfterRun(blind, true, false, false, false)?.Contains("older than what this run changed", StringComparison.Ordinal) == true, "a list the run itself left old is said as that, command or no command");
		Equal(null, Crdw.AfterRun(asks, true, false, true, true), "with its question on, the mod asks at the next game start itself");
		// when the run has it make a new list: a new list when files changed during the run is the rule for a setup that says
		// nothing
		Equal(Crdw.Renew.Changed, Crdw.When(Setup.FromJson(new JsonObject())), "a setup that says nothing: a new list when the run changed files");
		Equal(Crdw.Renew.Always, Crdw.When(Setup.FromJson(new JsonObject { [Crdw.SettingName] = "always" })), "at every game start, when the setup says so");
		Equal(Crdw.Renew.Never, Crdw.When(Setup.FromJson(new JsonObject { [Crdw.SettingName] = "Never" })), "or never");
		Equal(Crdw.Renew.Changed, Crdw.When(Setup.FromJson(new JsonObject { ["crdwCache"] = "leave" })), "the first builds' \"leave\" was written by every save of the settings, chosen or not: it says nothing");
		Equal(Crdw.Renew.Always, Crdw.When(Setup.FromJson(new JsonObject { ["crdwCache"] = "refresh" })), "their \"refresh\" had to be picked: it still counts");
		Equal(Crdw.Renew.Never, Crdw.When(Setup.FromJson(new JsonObject { ["crdwCache"] = "refresh", [Crdw.SettingName] = "never" })), "and what is picked now outranks it");
		// a setup written by hand or by an older version: an empty value or blanks under the new key say nothing (the old key's
		// "refresh" stands), and a word the setting does not have is the rule for a setup that says nothing
		Equal(Crdw.Renew.Always, Crdw.When(Setup.FromJson(new JsonObject { [Crdw.SettingName] = "", ["crdwCache"] = "refresh" })), "an empty value under the new key says nothing");
		Equal(Crdw.Renew.Always, Crdw.When(Setup.FromJson(new JsonObject { [Crdw.SettingName] = "  ", ["crdwCache"] = "refresh" })), "nor does one of blanks");
		Equal(Crdw.Renew.Changed, Crdw.When(Setup.FromJson(new JsonObject { [Crdw.SettingName] = "sometimes" })), "a word it does not know is the rule for a setup that says nothing");
		Check(Crdw.Writes("landscapefixer") && Crdw.Writes("grass") && !Crdw.Writes("cleansave") && !Crdw.Writes("playsave") && !Crdw.Writes("shaders"), "a step that only starts the game and saves changes no file the mod lists");

		using var f = new FakeMo2();
		f.Mod("CRDW Low");
		f.Mod("CRDW High");
		f.Mod("Faster Archives");
		var modlist = Path.Combine(f.ProfileDir, "modlist.txt");
		File.WriteAllText(modlist, File.ReadAllText(modlist).Replace("+Base Mod", "+CRDW Low\r\n+CRDW High\r\n+Faster Archives\r\n+Base Mod", StringComparison.Ordinal));
		void Put(string a_mod, string a_rel, string a_text)
		{
			var p = Path.Combine(a_mod == "" ? f.Overwrite : Path.Combine(f.Mods, a_mod), a_rel);
			Directory.CreateDirectory(Path.GetDirectoryName(p)!);
			File.WriteAllText(p, a_text);
		}
		Put("CRDW Low", @"SKSE\Plugins\CRDW.dll", "x");
		Put("CRDW Low", Crdw.IniRel, crdwIni);
		Put("CRDW High", Crdw.IniRel, crdwIni.Replace("LOAD", "NATIVE", StringComparison.Ordinal));
		Put("Faster Archives", @"SKSE\Plugins\FasterArchives.dll", "x");
		Put("Faster Archives", FasterArchives.IniRel, "[General]\r\nbEnableParallel=1\r\n\r\n[Repack]\r\n; 1 = offer\r\nbOfferRepack=1\r\n");
		var setup = f.WriteSetup(("landscapefixer", []));
		var mo2 = Mo2Instance.Load(f.Exe, f.Instance);
		var profile = new Profile(mo2, "Test", () => false);
		var order = profile.ModOrder();
		var winner = order.First(m => m.StartsWith("CRDW", StringComparison.Ordinal));
		Equal(Path.Combine(f.Mods, winner, Crdw.IniRel), GameStart.Winning(profile, Crdw.IniRel), "the copy the game reads: the mod that wins");
		Put("", Crdw.IniRel, crdwIni);
		Equal(Path.Combine(f.Overwrite, Crdw.IniRel), GameStart.Winning(profile, Crdw.IniRel), "overwrite outranks every mod");
		Check(Crdw.Read(profile) is { PopUp: false, Mode: "LOAD" }, "read as the game reads it");

		// this PC's own SKSE logs are not this test's business
		setup.Root["skseLogs"] = Path.Combine(f.Root, "no logs here");
		setup.Save();
		var notes = Preflight.Run(setup, mo2, ["landscapefixer"]);
		Check(notes.Any(i => !i.Blocking && i.Text.StartsWith(Crdw.OffForTheRun, StringComparison.Ordinal) && i.Text.Contains("answer Yes", StringComparison.Ordinal)),
			"a setup with no Final save last is told to have the list made again at the next game start: " + string.Join(" | ", notes.Select(i => i.Text)));
		Equal("CRDW Low", string.Join("|", Crdw.Mods(profile)), "the mod switched off for the run: the one that holds the copy the game loads");
		// a second ticked mod holding the plugin goes off too: with it left on the game would still load one
		Put("CRDW High", @"SKSE\Plugins\CRDW.dll", "x");
		Equal(2, Crdw.Mods(profile).Count, "every ticked mod that holds the plugin is switched off for the run");
		File.Delete(Path.Combine(f.Mods, "CRDW High", @"SKSE\Plugins\CRDW.dll"));
		setup.Root["steps"]!.AsArray().Add(new JsonObject { ["step"] = "playsave", ["on"] = true, ["settings"] = new JsonObject() });
		Equal(null, Crdw.Check(setup, profile), "with the Final save last there is nothing to say");
		setup.Root[Crdw.SettingName] = "never";
		Check(Crdw.Check(setup, profile) is { Blocking: false } never && never.Text.Contains("Final save would load a list made before the run", StringComparison.Ordinal),
			"but a setup that never lets the run make a new list, with the mod set to load its old one without asking, is told before the run");
		setup.Root.Remove(Crdw.SettingName);
		// a copy of the plugin in the overwrite: no run switches it, so the notice never says it is switched off
		setup.Root["steps"]!.AsArray().RemoveAt(setup.Root["steps"]!.AsArray().Count - 1);
		Put("", @"SKSE\Plugins\CRDW.dll", "x");
		Check(Crdw.Check(setup, profile) is { } ow && ow.Text.StartsWith(Crdw.InOverwrite, StringComparison.Ordinal) && !ow.Text.Contains(Crdw.OffForTheRun, StringComparison.Ordinal),
			"in the overwrite it stays on during the run, and the notice says so");
		File.Delete(Path.Combine(f.Overwrite, @"SKSE\Plugins\CRDW.dll"));
		Check(notes.Any(i => !i.Blocking && i.Text.StartsWith("Faster Archives is ticked", StringComparison.Ordinal)), "and that Faster Archives may ask at a game start");
		// the family of the run's processes: a Skyrim the run did not start is never the run's game
		var fam = new RunWindows.Family();
		var me = Environment.ProcessId;
		Check(fam.Now([me]).ContainsKey(me) && !fam.Now([me])[me].Game, "a process that is no game is none");

		// a run that has changed nothing yet touches neither mod's own settings; once it has changed the game's files, the
		// cache mod makes a new list at the next step's game starts, and its own file goes back after that step
		var crdwOwn = Path.Combine(f.Overwrite, Crdw.IniRel);
		var crdwAsWas = File.ReadAllBytes(crdwOwn);
		var ctx = StepContext(f, "landscapefixer");
		using (ctx.Log) {
			GameStart.Prepare(ctx);
			Equal(0, ctx.Journal.Kept.Count, "a run that has changed nothing yet changes neither mod's own settings");
			Crdw.StepEnded(ctx, true, true);
			Equal(1, ctx.Journal.FilesChanged, "a step that writes files ended: the game's files have changed");
			GameStart.Prepare(ctx);
			Equal((false, "CACHE"), Crdw.Parse(File.ReadAllText(crdwOwn)), "the next game start makes the list anew");
			Equal(1, ctx.Journal.Kept.Count, "only the cache mod's file is touched for it");
			Crdw.StepEnded(ctx, false, false);
			Equal(1, ctx.Journal.FilesChanged, "a game step that did not finish leaves the list as old as it was");
			Equal(0, StepKit.PutFilesBack(ctx).Count, "its file goes back after the failed step");
			GameStart.Prepare(ctx);
			GameStart.Prepare(ctx);
			Equal((false, "CACHE"), Crdw.Parse(File.ReadAllText(crdwOwn)), "set again for the next step, and a second game start of that step changes nothing more");
			Crdw.StepEnded(ctx, true, false);
			Equal(0, ctx.Journal.FilesChanged, "a game step that finished with a new list: the list is current");
			Equal(0, StepKit.PutFilesBack(ctx).Count, "the mod's own file goes back when the step ends");
			Check(File.ReadAllBytes(crdwOwn).SequenceEqual(crdwAsWas), "byte for byte as the player had it");
			GameStart.Prepare(ctx);
			Equal((false, "LOAD"), Crdw.Parse(File.ReadAllText(crdwOwn)), "nothing changed since: the next game start leaves the mod as the player set it");
			// a step that starts the game with a new list and then writes files itself (the grass cache): changed again
			ctx.Journal.FilesChanged = 1;
			GameStart.Prepare(ctx);
			Crdw.StepEnded(ctx, true, true);
			Equal(1, ctx.Journal.FilesChanged, "what a step wrote after its own game start counts as changed again");
			Equal(0, StepKit.PutFilesBack(ctx).Count, "and its file goes back as well");
			// A game step that switches a mod off for its game start: the list the game makes
			// then is of the mods as they are switched. With the mod back, that list is old again - also when the step itself
			// writes nothing, where it once stayed "current" and no later game start made a new one
			ctx.Journal.FilesChanged = 0;
			using (new Toggle(ctx, [], ["Faster Archives"], "the test")) {
				Equal(1, ctx.Journal.FilesChanged, "mods switched for a step: the game would find other files than its list names");
				GameStart.Prepare(ctx);
				Equal((false, "CACHE"), Crdw.Parse(File.ReadAllText(crdwOwn)), "so this step's game start makes the list anew");
			}
			Crdw.StepEnded(ctx, true, false);
			Equal(1, ctx.Journal.FilesChanged, "the list was made with the mod switched off: with the mod back it is old again, though the step wrote nothing");
			Equal(0, StepKit.PutFilesBack(ctx).Count, "(the mod's own file back)");
			GameStart.Prepare(ctx);
			Equal((false, "CACHE"), Crdw.Parse(File.ReadAllText(crdwOwn)), "and the next game start makes a new one");
			Crdw.StepEnded(ctx, true, false);
			Equal(0, ctx.Journal.FilesChanged, "which is current: nothing was switched for that start");
			Equal(0, StepKit.PutFilesBack(ctx).Count, "(and back again)");
			// mods switched for a tool and put back, with no game start in between, change nothing for the game's list
			using (new Toggle(ctx, [], ["Faster Archives"], "the test")) {
			}
			Equal(0, ctx.Journal.FilesChanged, "switched and put back with no list made meanwhile: as it was");
			// a step that asks for a mod as it already stands switches nothing: the game's files are what its list names
			using (new Toggle(ctx, ["Faster Archives"], [], "the test")) {
				Equal(0, ctx.Journal.FilesChanged, "a mod asked on that is on already: nothing switched, nothing changed for the game's list");
				ctx.FreshList = true;
			}
			Check(!ctx.SwitchedBack, "and with nothing switched there is nothing to put back after the list was made");
			ctx.FreshList = false;
			// The final save runs after the run's record says finished. A file kept for it is on record as "to put back" in
			// the very write that records the file - before the file is changed (said only after the change, a crash in
			// between left a changed file that nothing offered to put back)
			var forPlay = Path.Combine(f.Root, "changed for the final save.ini");
			File.WriteAllText(forPlay, "as it was");
			ctx.Journal.InGameAfter = true;
			ctx.Journal.NeedsRestore = false;
			StepKit.KeepFile(ctx, forPlay);
			var onDisk = Journal.Load(ctx.Journal.Folder);
			Check(onDisk.NeedsRestore && onDisk.Unfinished && onDisk.Kept.Any(k => k.Path == forPlay && !k.Done), "the record on disk says there is something to put back, with the file named");
			Equal("as it was", File.ReadAllText(forPlay), "before the file itself is touched");
			Equal(0, StepKit.PutFilesBack(ctx).Count, "(put back)");
			// a file put at a kept file's place after a crash, before the put-back, is kept in the run's backup before the old
			// copy goes back over it
			StepKit.KeepFile(ctx, forPlay);
			File.WriteAllText(forPlay, "the player's");
			Equal(0, StepKit.PutFilesBack(ctx, forPlay).Count, "(put back again)");
			Equal("as it was", File.ReadAllText(forPlay), "the old copy is back");
			var stood = Path.Combine(ctx.BackupFolder, "files", "stood there before the put-back");
			Check(Directory.Exists(stood) && Directory.GetFiles(stood).Any(x => File.ReadAllText(x) == "the player's"), "and the file that stood there is kept");
			ctx.Journal.InGameAfter = false;
			ctx.Journal.NeedsRestore = false;
		}
		setup.Root[Crdw.SettingName] = "never";
		setup.Save();
		ctx = StepContext(f, "landscapefixer");
		using (ctx.Log) {
			ctx.Journal.FilesChanged = 3;
			GameStart.Prepare(ctx);
			Equal(0, ctx.Journal.Kept.Count, "a setup that says never: the mod is left alone whatever the run changed");
		}
		setup.Root[Crdw.SettingName] = "always";
		setup.Root[FasterArchives.SettingName] = "skip";
		setup.Save();
		Check(!Preflight.Run(Setup.Load(f.SetupFile), mo2, ["landscapefixer"]).Any(i => i.Text.StartsWith("Faster Archives is ticked", StringComparison.Ordinal)), "a setup that passes the offer over is not warned of it");
		var crdwFile = Path.Combine(f.Overwrite, Crdw.IniRel);
		var faFile = Path.Combine(f.Mods, "Faster Archives", FasterArchives.IniRel);
		var crdwBefore = File.ReadAllBytes(crdwFile);
		var faBefore = File.ReadAllBytes(faFile);
		ctx = StepContext(f, "landscapefixer");
		using (ctx.Log) {
			GameStart.Prepare(ctx);
			Equal((false, "CACHE"), Crdw.Parse(File.ReadAllText(crdwFile)), "always: it makes its list anew at this step's game starts, whether or not anything changed");
			Check(!FasterArchives.OfferOn(File.ReadAllText(faFile)), "skip: no offer at this step's game starts");
			Check(File.ReadAllText(faFile).Contains("bEnableParallel=1", StringComparison.Ordinal) && File.ReadAllText(faFile).Contains("; 1 = offer", StringComparison.Ordinal), "every other line of the file as it was");
			GameStart.Prepare(ctx);
			Equal(2, ctx.Journal.Kept.Count, "a second game start of the step keeps nothing twice");
			Equal(0, StepKit.PutFilesBack(ctx).Count, "both files go back when the step ends");
			Check(File.ReadAllBytes(crdwFile).SequenceEqual(crdwBefore) && File.ReadAllBytes(faFile).SequenceEqual(faBefore), "byte for byte as the player had them");
		}

		// the game closed for the offer: known by the mod's own log of that start
		var logs = Path.Combine(f.Root, "skse logs");
		Directory.CreateDirectory(logs);
		File.WriteAllText(Path.Combine(logs, "FasterArchives.log"), "[info] Faster Archives v1.1.0\n" + handOff + "\n");
		Check(FasterArchives.Offered([logs], DateTime.Now.AddSeconds(-30), new StartedSet()), "its log of this start says it closed the game");
		Check(!FasterArchives.Offered([logs], DateTime.Now.AddMinutes(10), new StartedSet()), "a log from before this start says nothing about it");
		// with nothing left to repack by its own last log, the check stays quiet about it
		setup.Root["skseLogs"] = logs;
		setup.Root.Remove(FasterArchives.SettingName);
		setup.Save();
		Check(Preflight.Run(Setup.Load(f.SetupFile), mo2, ["landscapefixer"]).Any(i => i.Text.StartsWith("Faster Archives is ticked", StringComparison.Ordinal)), "archives left to repack: said");
		File.WriteAllText(Path.Combine(logs, "FasterArchives.log"), "[22:28:13.209] [67820] [info] 0 archives to repack (0 into the Vortex mod), 67 already repacked\n");
		Check(!Preflight.Run(Setup.Load(f.SetupFile), mo2, ["landscapefixer"]).Any(i => i.Text.StartsWith("Faster Archives is ticked", StringComparison.Ordinal)), "nothing left: not said");
	}

	// A folder nobody can list until this is let go. (Linux's own rights under Wine: it refuses to set Windows' for a user who is not
	// root, and minds none that it took)
	static Undo Unlisted(DirectoryInfo a_dir)
	{
		if (OnWine()) {
			Wine.Sh("chmod 000 -- \"$1\"", a_dir.FullName);
			return new(() => Wine.Sh("chmod 755 -- \"$1\"", a_dir.FullName));
		}
		var me = System.Security.Principal.WindowsIdentity.GetCurrent().User!;
		var deny = new System.Security.AccessControl.FileSystemAccessRule(me, System.Security.AccessControl.FileSystemRights.ListDirectory, System.Security.AccessControl.AccessControlType.Deny);
		var acl = System.IO.FileSystemAclExtensions.GetAccessControl(a_dir);
		acl.AddAccessRule(deny);
		System.IO.FileSystemAclExtensions.SetAccessControl(a_dir, acl);
		return new(() => {
			acl.RemoveAccessRule(deny);
			System.IO.FileSystemAclExtensions.SetAccessControl(a_dir, acl);
		});
	}

	sealed class Undo(Action a_undo) : IDisposable
	{
		public void Dispose() => a_undo();
	}

	// A stand-in program of a test, ended when the test lets go of it - also when a check fails first. One left running keeps
	// the PC busy and holds open whatever it inherited from the tests (a script that read the tests' output through a pipe
	// waited an hour on one)
	sealed class StandIn(Process a_p) : IDisposable
	{
		public void Dispose()
		{
			try {
				if (!a_p.HasExited) {
					Procs.KillWhole(a_p);
					// (an end is asked of Windows, not waited for: its program may still be held when the test's folder goes)
					a_p.WaitForExit(10_000);
				}
			} catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception or AggregateException or NotSupportedException) {
			}
		}
	}

	// the game closed for Faster Archives' offer: its own program is what the run waits for (ping stands in for it, under its name)
	static void T_FasterArchivesOfferIsWaitedOutNeverCalledACrash()
	{
		using var f = new FakeMo2();
		f.WriteSetup(("shaders", []));
		var ctx = StepContext(f, "shaders");
		using var log = ctx.Log;
		var said = new List<string>();
		ctx.Control.WaitingForPlayer = said.Add;
		var tool = Path.Combine(f.Root, FasterArchives.ToolImage);
		File.Copy(Path.Combine(Environment.SystemDirectory, "PING.EXE"), tool);
		// in a run its program is the game's child, and the game the run's own: here this test stands in for the game
		ctx.Control.Started.Add(Environment.ProcessId);
		var since = DateTime.Now;
		using var p = Process.Start(new ProcessStartInfo(tool, "-n 4 127.0.0.1") { UseShellExecute = false, CreateNoWindow = true })!;
		using var endP = new StandIn(p);
		Check(FasterArchives.Offered([], since, ctx.Control.Started), "its own program runs since this game start: the game was closed for its offer");
		FasterArchives.Wait(ctx, "shaders", new StepSettings([]), 1, since);
		Check(p.HasExited, "the wait ends when its window has closed");
		Check(said.Count == 2 && said[0] == Asks.Repack && said[1] == "", "the window says the run waits for the player, then no longer: " + string.Join(" | ", said));
		Check(!FasterArchives.Offered([], DateTime.Now.AddSeconds(5), ctx.Control.Started), "an old window says nothing about a later start");
		Throws<StepFailedException>(() => FasterArchives.Wait(ctx, "shaders", new StepSettings([]), 4, since), "an offer more often than the step allows stops it, in words");

		// one this run did not start (another game of the player's opened it in the same seconds) is not the run's to wait for,
		// and never ended by it
		var noGame = StepContext(f, "shaders");
		using var log0 = noGame.Log;
		var since0 = DateTime.Now;
		using var theirs = Process.Start(new ProcessStartInfo(tool, "-n 60 127.0.0.1") { UseShellExecute = false, CreateNoWindow = true })!;
		using var endTheirs = new StandIn(theirs);
		Check(!FasterArchives.Offered([], since0, noGame.Control.Started), "a window of that program the run did not start says nothing about the run's game");
		Throws<StepFailedException>(() => FasterArchives.Wait(noGame, "shaders", new StepSettings([]), 4, since0), "the offer limit still stops the step");
		Check(!theirs.HasExited, "and the window the run did not start is left open");
		theirs.Kill();

		// at the offer limit a window that is repacking by then is never cut off: it is waited out (a busy program stands in)
		var look = FasterArchives.OfferLook;
		FasterArchives.OfferLook = TimeSpan.FromMilliseconds(500);
		try {
			var busyDir = Path.Combine(f.Root, "busy");
			Directory.CreateDirectory(busyDir);
			var busyTool = Path.Combine(busyDir, FasterArchives.ToolImage);
			File.Copy(Path.Combine(Environment.SystemDirectory, "cmd.exe"), busyTool);
			var lines = new List<string>();
			var sinceBusy = DateTime.Now;
			// (a loop that ends by itself after a few minutes at most, whatever becomes of this test)
			using var busy = Process.Start(new ProcessStartInfo(busyTool, "/d /c for /l %i in (1,1,200000000) do @rem") { UseShellExecute = false, CreateNoWindow = true })!;
			using var endBusy = new StandIn(busy);
			// the tests may run at the lowest priority beside a busy PC: the stand-in must get its share to count as working
			busy.PriorityClass = ProcessPriorityClass.Normal;
			var aliveWhenEnded = false;
			// it ends "by itself" a second after the run has said that it is repacking (a clock of its own could run out
			// before a slow PC got that far). Nothing may leave this callback: an error on its thread would end the tests
			using var ender = new Timer(_ => {
				try {
					aliveWhenEnded = !busy.HasExited;
					busy.Kill();
				} catch (Exception e) when (e is not OutOfMemoryException) {
				}
			}, null, Timeout.Infinite, Timeout.Infinite);
			ctx.Log.Line += (t, _) => {
				lock (lines) {
					lines.Add(t);
				}
				if (t.Contains("this time it is repacking", StringComparison.Ordinal)) {
					ender.Change(1000, Timeout.Infinite);
				}
			};
			FasterArchives.Wait(ctx, "shaders", new StepSettings([]), 4, sinceBusy);
			lock (lines) {
				Check(lines.Any(l => l.Contains("this time it is repacking", StringComparison.Ordinal)), "past the limit, a program that works is said to be repacking: " + string.Join(" | ", lines.TakeLast(4)));
			}
			Check(aliveWhenEnded, "and was never cut off: it ran until it ended by itself");

			// ... and one that only sits there past the limit is LEFT OPEN, the run's own too: whether the player is choosing
			// "Repack now" in it this very moment cannot be told for certain, so a late choice is never cut off
			var sinceLate = DateTime.Now;
			using var late = Process.Start(new ProcessStartInfo(tool, "-n 60 127.0.0.1") { UseShellExecute = false, CreateNoWindow = true })!;
			using var endLate = new StandIn(late);
			string? atLimit = null;
			try {
				FasterArchives.Wait(ctx, "shaders", new StepSettings([]), 4, sinceLate);
			} catch (StepFailedException e) {
				atLimit = e.Message;
			}
			Check(atLimit?.Contains("left open", StringComparison.Ordinal) == true && !late.HasExited, "past the limit the step stops and its window stays open: " + atLimit);
			late.Kill();
		} finally {
			FasterArchives.OfferLook = look;
		}

		// nobody chooses: a window that only waits is closed, as its Cancel would, and the step stops in words
		var since2 = DateTime.Now;
		using var idle = Process.Start(new ProcessStartInfo(tool, "-n 60 127.0.0.1") { UseShellExecute = false, CreateNoWindow = true })!;
		using var endIdle = new StandIn(idle);
		string? gaveUp = null;
		try {
			FasterArchives.Wait(ctx, "shaders", new StepSettings(new JsonObject { ["offer_wait_min"] = 0.02 }), 1, since2);
		} catch (StepFailedException e) {
			gaveUp = e.Message;
		}
		Check(gaveUp?.Contains("nobody chose", StringComparison.Ordinal) == true, "nobody chose within the wait: the step stops and says so: " + gaveUp);
		Check(idle.WaitForExit(5000), "and the window that only waited is closed, so Mod Organizer can close");

		// a Stop never closes its window, the run's own too: whether it only waits or a repack began a moment ago cannot be
		// told for certain from outside, and a repack cut off leaves archives half written
		var since3 = DateTime.Now;
		using var stopMe = Process.Start(new ProcessStartInfo(tool, "-n 60 127.0.0.1") { UseShellExecute = false, CreateNoWindow = true })!;
		using var endStopMe = new StandIn(stopMe);
		using var stop = new CancellationTokenSource(TimeSpan.FromMilliseconds(700));
		var stopping = StepContext(f, "shaders", a_cancel: stop.Token);
		stopping.Control.Started.Add(Environment.ProcessId);
		using var log2 = stopping.Log;
		var atStop = new List<string>();
		stopping.Log.Line += (t, _) => {
			lock (atStop) {
				atStop.Add(t);
			}
		};
		Throws<OperationCanceledException>(() => FasterArchives.Wait(stopping, "shaders", new StepSettings([]), 1, since3), "a Stop ends the wait");
		Check(!stopMe.WaitForExit(1500), "and leaves its window open, one that only waits too");
		lock (atStop) {
			Check(atStop.Any(l => l.Contains(FasterArchives.LeftAtStop, StringComparison.Ordinal)), "said in words, with what to do: " + string.Join(" | ", atStop.TakeLast(3)));
		}
		stopMe.Kill();

		// ... and the choice at the edge: a window that sits idle up to the Stop and starts to work right after it (the
		// player chose "Repack now" as Stop was pressed) is not cut off, at the offer limit either
		var edgeDir = Path.Combine(f.Root, "edge");
		Directory.CreateDirectory(edgeDir);
		var edgeTool = Path.Combine(edgeDir, FasterArchives.ToolImage);
		File.Copy(Path.Combine(Environment.SystemDirectory, "cmd.exe"), edgeTool);
		foreach (var time in new[] { 1, 4 }) {
			var sinceEdge = DateTime.Now;
			// idle for about a second, then busy (a loop that ends by itself after a few minutes at most)
			using var edge = Process.Start(new ProcessStartInfo(edgeTool, "/d /c \"ping -n 2 127.0.0.1 >nul & for /l %i in (1,1,200000000) do @rem\"") { UseShellExecute = false, CreateNoWindow = true })!;
			using var endEdge = new StandIn(edge);
			using var stopEdge = new CancellationTokenSource(TimeSpan.FromMilliseconds(600));
			var edgeCtx = StepContext(f, "shaders", a_cancel: stopEdge.Token);
			edgeCtx.Control.Started.Add(Environment.ProcessId);
			using var edgeLog = edgeCtx.Log;
			Throws<OperationCanceledException>(() => FasterArchives.Wait(edgeCtx, "shaders", new StepSettings([]), time, sinceEdge), $"a Stop ends the wait (offer {time})");
			Check(!edge.WaitForExit(2000), $"a window that began to work as the Stop came is left to it (offer {time})");
		}
	}

	// StartAndLoad's own loop around Faster Archives' offer. The game closes a few seconds into its
	// start for the offer (its program runs, the game does not): never taken for a crash - the run waits for that window, then
	// starts the game again. A stand-in starts the "game" (ping under the offer program's name, this test standing in for the
	// game); DevBench never answers here (a port nothing listens on), and the second start stops the step
	static void T_AGameClosedForTheRepackOfferIsStartedAgain()
	{
		using var f = new FakeMo2();
		f.WriteSetup(("shaders", []));
		var probe = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
		probe.Start();
		var dead = ((System.Net.IPEndPoint)probe.LocalEndpoint).Port;
		probe.Stop();
		using var cts = new CancellationTokenSource();
		var ctx = StepContext(f, "shaders", new DevBench($"http://127.0.0.1:{dead}/api/tool/"), cts.Token);
		using var log = ctx.Log;
		var tool = Path.Combine(f.Root, FasterArchives.ToolImage);
		File.Copy(Path.Combine(Environment.SystemDirectory, "PING.EXE"), tool);
		var lines = new List<string>();
		ctx.Log.Line += (t, _) => {
			lock (lines) {
				lines.Add(t);
			}
		};
		var launches = 0;
		Process? offer = null;
		var offerGoneAtSecond = false;
		InGame.LaunchStandIn = (c, _) => {
			if (++launches == 1) {
				// its program outlives the start loop's first looks for an offer (each ask of a DevBench that is not there can
				// take a few seconds to be refused), then closes by itself
				c.Control.Started.Add(Environment.ProcessId);
				offer = Process.Start(new ProcessStartInfo(tool, "-n 20 127.0.0.1") { UseShellExecute = false, CreateNoWindow = true });
			} else {
				offerGoneAtSecond = offer?.HasExited == true;
				cts.Cancel();
			}
		};
		try {
			Throws<OperationCanceledException>(() => InGame.StartAndLoad(ctx, "shaders", new StepSettings([]), "Some Save"), "(the second start stops the step)");
		} finally {
			InGame.LaunchStandIn = null;
			try {
				offer?.Kill();
			} catch (InvalidOperationException) {
			}
			offer?.Dispose();
		}
		Equal(2, launches, "the game was started again after the offer");
		Check(offerGoneAtSecond, "only once the offer's window had closed");
		lock (lines) {
			Check(lines.All(l => !l.Contains("while it was starting", StringComparison.Ordinal)), "and the close was never taken for a crash: " + string.Join(" | ", lines.TakeLast(5)));
		}
	}

	// work cut off part way (a park, a put-back, a file written in place) loses nothing, and a few small rules of the same kind
	static void T_WorkCutOffPartWayLosesNothing()
	{
		using var f = new FakeMo2();
		f.WriteSetup(("landscapefixer", []));
		var ctx = StepContext(f, "landscapefixer");
		using var log = ctx.Log;
		var mod = Path.Combine(f.Mods, "Output A");

		// a park cut off part way: what still stands in the mod is the rest of the player's old output, never a tool's
		File.WriteAllText(Path.Combine(mod, "old one.txt"), "1");
		File.WriteAllText(Path.Combine(mod, "old two.txt"), "2");
		StepKit.ParkMod(ctx, "landscapefixer", "Output A");
		var park = ctx.Journal.Parked[^1];
		Check(!park.Parking && File.Exists(Path.Combine(park.To, "old two.txt")), "a park that ended is on record as ended, the files in the backup");
		File.Move(Path.Combine(park.To, "old two.txt"), Path.Combine(mod, "old two.txt"));
		park.Parking = true;
		Equal(0, Runner.PutBackParked(ctx, "landscapefixer").Count, "the put-back after a park that was cut off");
		Check(File.Exists(Path.Combine(mod, "old one.txt")) && File.Exists(Path.Combine(mod, "old two.txt")), "both of the player's old files are in the mod again");
		Check(!Directory.Exists(Path.Combine(ctx.BackupFolder, "unfinished", "Output A")), "none of them was taken for half-written output");

		// a put-back cut off part way: what is back in the mod already stays there at the next try
		StepKit.ParkMod(ctx, "landscapefixer", "Output A");
		var again = ctx.Journal.Parked[^1];
		File.Move(Path.Combine(again.To, "old one.txt"), Path.Combine(mod, "old one.txt"));
		again.Returning = true;
		Equal(0, Runner.PutBackParked(ctx, "landscapefixer").Count, "the put-back tried again");
		Check(File.Exists(Path.Combine(mod, "old one.txt")) && File.Exists(Path.Combine(mod, "old two.txt")) && again.PutBack, "all of the old output is in the mod");
		Check(!Directory.Exists(Path.Combine(ctx.BackupFolder, "unfinished", "Output A")), "what was back already was not taken for half-written output");
		// ... and cut off after the last file had moved, before the record could say so
		StepKit.ParkMod(ctx, "landscapefixer", "Output A");
		var last = ctx.Journal.Parked[^1];
		Files.MoveContents(last.To, last.From);
		Directory.Delete(last.To, true);
		last.Returning = true;
		Equal(0, Runner.PutBackParked(ctx, "landscapefixer").Count, "nothing left to move");
		Check(last.PutBack && !last.Lost && File.Exists(Path.Combine(mod, "old two.txt")), "put back, never written off as lost");

		// two steps that wrote the same file in place: an undo goes back to what stood there before the first
		var twice = new List<KeptFile> { new() { Path = @"X:\mod\patch.esp", Backup = null, Settled = true }, new() { Path = @"x:\MOD\patch.esp", Backup = "the first step's output", Settled = true },
			new() { Path = @"X:\mod\other.esp", Backup = "its own old bytes", Settled = true } };
		var firsts = RunUndo.FirstStates(twice);
		Check(firsts.Count == 2 && firsts[0].Backup == null && firsts[1].Backup == "its own old bytes", "each file's first record is the state to go back to");

		// a list of processes Windows would not give is no proof that Mod Organizer is closed, even when the look after it works
		var open = new Mo2Control(ctx.Mo2, "Test", RunLog.Null);
		Check(!open.Running, "no Mod Organizer of this instance runs");
		Procs.FailLooks = 1;
		Check(open.Running, "one look failed: it counts as open");
		Check(!open.Running, "and as closed again once Windows answers");

		Equal("Theme CON.demo copy", ToolRunner.App.Theme.FileSafe("CON.demo copy"), "a name Windows keeps for a device gets a word in front");
		Check(ToolRunner.App.Theme.PlainFont("Segoe UI Variable Text, Segoe UI"), "a font's family names are a font");
		foreach (var place in new[] { @"\\server\share\#Font", "file:///C:/fonts/#Font", "./#Font", @"C:\fonts\Font.ttf", " " }) {
			Check(!ToolRunner.App.Theme.PlainFont(place), $"a theme's font is a name, never a place to load one from: {place}");
		}
		Equal("Ocean  dark copy", ToolRunner.App.Theme.FileSafe("Ocean: dark copy"), "a character Windows refuses in a name is taken out");
		Equal("Theme", ToolRunner.App.Theme.FileSafe("..."), "a name with nothing left is given one");

		// a file a tool writes new, straight into a mod: kept as "was not there", gone again when the step fails, and on record
		// as built in the same write that settles it
		var fresh = Path.Combine(mod, "New Patch.esp");
		StepKit.KeepInPlace(ctx, "Output A", "New Patch.esp");
		Check(ctx.Journal.Kept.Any(k => k.Path == fresh && k.Backup == null && !k.Done), "a file that is not there yet is kept as not there");
		File.WriteAllText(fresh, "half written");
		Equal(0, StepKit.PutFilesBack(ctx, fresh).Count, "the step failed: its files go back");
		Check(!File.Exists(fresh), "the half-written new file is taken out");
		StepKit.KeepInPlace(ctx, "Output A", "New Patch.esp");
		File.WriteAllText(fresh, "whole");
		ctx.Journal.Built.Clear();
		StepKit.Settled(ctx, "Output A", [fresh]);
		var saved = Journal.Load(ctx.Journal.Folder);
		Check(saved.Built.Contains("Output A") && saved.Kept.Any(k => k.Path == fresh && k.Settled && k.Done), "settled and on record as built, in one write");
		Equal(0, StepKit.PutFilesBack(ctx).Count, "the step's own clean-up");
		Check(File.Exists(fresh), "leaves the settled file where it is");

		// the folder a Mod Organizer plugin maps SKSE's logs to, made only later by the game
		var plugins = Path.Combine(f.Root, "mo2 plugins");
		Directory.CreateDirectory(plugins);
		var later = Path.Combine(f.Root, "redirected logs");
		File.WriteAllText(Path.Combine(plugins, "skse log redirector.py"), "class Redirect(mobase.IPluginFileMapper):\n    # SKSE logs\n    target = r\"" + later + "\"\n");
		Equal(0, InGame.MappedLogFolders(plugins).Count, "not there yet: not searched");
		Directory.CreateDirectory(later);
		File.WriteAllText(Path.Combine(later, "skse64.log"), "x");
		Equal(1, InGame.MappedLogFolders(plugins).Count, "there now: found, though the plugin's own file did not change");

		// the start-up pass of a shader mod, read out of its log in its folder (the call once handed the log's lines on as folders)
		var logs = Path.Combine(f.Root, "shader logs");
		Directory.CreateDirectory(logs);
		var stamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture);
		File.WriteAllText(Path.Combine(logs, "BottledShaders.log"), $"[{stamp}.123] [info] [DDC] 120 entries queued for trim\n");
		Check(InGame.BootPassOverIn([logs], DateTime.Now.AddSeconds(-5)), "the pass is over, by this start's own line");
		Check(!InGame.BootPassOverIn([logs], DateTime.Now.AddMinutes(5)), "a log from before this start says nothing");

		// a Learn cut off under ANOTHER setup of the same profile: this setup's start switches that mod off too
		var profile = ProfileOf(f);
		profile.SetMods(["Base Mod"], []);
		var setups = Path.GetDirectoryName(f.SetupFile)!;
		var others = Path.Combine(setups, "Other.json.tool on");
		var elsewhere = Path.Combine(setups, "Third.json.tool on");
		File.WriteAllText(others, ToolSettings.SwitchText("Base Mod", ctx.Mo2, "Test"));
		File.WriteAllText(elsewhere, ToolSettings.SwitchText("Base Mod", ctx.Mo2, "Another Profile"));
		ToolSettings.UndoLeftSwitch(ctx.Setup, profile, ctx.Log);
		Check(!profile.IsOn("Base Mod") && !File.Exists(others), "the mod another setup's Learn left on in this profile is off again, its record gone");
		Check(File.Exists(elsewhere), "a record for another profile is left for that profile");

		Check(RunnerErrors.All.Select(e => e.Code).Distinct().Count() == RunnerErrors.All.Count, "every catalog code is given once");

		// a failed step that started the game: a file of the player's in overwrite that the game rewrote stays, what is new goes
		var began = DateTime.UtcNow.AddMinutes(-10);
		var beforeOw = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase) { ["a mod's settings.json"] = began.AddDays(-3), ["untouched.ini"] = began.AddDays(-3) };
		string[] madeOw = ["a mod's settings.json", "half a cache.bin"];
		Equal("a mod's settings.json", string.Join(",", Runner.RewrittenByTheGame(madeOw, beforeOw, began.AddMinutes(1).ToLocalTime(), began)), "the game ran in this step: its rewrite of a file that was there stays");
		Equal("", string.Join(",", Runner.RewrittenByTheGame(madeOw, beforeOw, began.AddHours(-1).ToLocalTime(), began)), "the game last ran in an earlier step: a tool's rewrite goes with the rest");
		Equal("", string.Join(",", Runner.RewrittenByTheGame(madeOw, beforeOw, null, began)), "no game in this run: as before");

		// a Mod Organizer set up for another game is said before anything runs
		Equal(0, Preflight.Run(Setup.Load(f.SetupFile), Mo2Instance.Load(f.Exe, f.Instance), ["landscapefixer"]).Count(i => i.Text.Contains("another game", StringComparison.Ordinal)), "Skyrim Special Edition: nothing said");
		var ini = Path.Combine(f.Instance, "ModOrganizer.ini");
		File.WriteAllText(ini, File.ReadAllText(ini).Replace("gameName=Skyrim Special Edition", "gameName=Skyrim VR", StringComparison.Ordinal));
		var vr = Preflight.Run(Setup.Load(f.SetupFile), Mo2Instance.Load(f.Exe, f.Instance), ["landscapefixer"]);
		Check(vr.Any(i => i.Blocking && i.Text.Contains("Skyrim VR", StringComparison.Ordinal)), "Skyrim VR's Mod Organizer stops the start, named: " + string.Join(" | ", vr.Select(i => i.Text)));
		Check(Explain.For("", vr.First(i => i.Text.Contains("Skyrim VR", StringComparison.Ordinal)).Text)?.Code == "TR-213", "with its entry in the catalog");
	}

	// a new game has no save to keep clean - the clean save and the final save are left out while it is on
	static void T_NewGameLeavesOutTheSaveSteps()
	{
		using var f = new FakeMo2();
		var s = f.WriteSetup(("cleansave", []), ("landscapefixer", []), ("synthesis", []), ("playsave", []));
		Equal("cleansave,landscapefixer,synthesis,playsave", string.Join(",", Runner.Plan(s, null, null, null).Select(x => x.Key)), "an existing save: every step");
		s.Root["newGame"] = true;
		s.Save();
		var ng = Setup.Load(f.SetupFile);
		Check(ng.NewGame, "the tick is kept in the setup");
		Equal("landscapefixer,synthesis", string.Join(",", Runner.Plan(ng, null, null, null).Select(x => x.Key)), "a new game: the save steps left out");
		Equal("landscapefixer,synthesis", string.Join(",", ng.EnabledSteps.Select(x => x.Key)), "the check and the run see the same steps");
		ArgumentException? refusal = null;
		try {
			Runner.Plan(ng, "cleansave", null, null);
		} catch (ArgumentException e) {
			refusal = e;
		}
		Check(refusal?.Message.Contains("New game", StringComparison.Ordinal) == true, "only the clean save on a new game is refused, naming the tick: " + refusal?.Message);
		Equal(0, Preflight.Run(ng, Mo2Instance.Load(f.Exe, f.Instance), ng.EnabledSteps.Select(x => x.Key).ToList()).Count(i => i.Step is "cleansave" or "playsave"),
			"no save step asks for a save");
		var lines = RunPreview.Build(ng, Mo2Instance.Load(f.Exe, f.Instance), Runner.Plan(ng, null, null, null)).Lines(_ => null);
		Check(lines.Any(l => l.Contains("new game", StringComparison.Ordinal) && l.Contains("Clean save", StringComparison.Ordinal) && l.Contains("Final save", StringComparison.Ordinal)),
			"the preview says what is left out: " + string.Join(" | ", lines));
		Check(!lines.Any(l => l.StartsWith("The game starts", StringComparison.Ordinal)), "and that the game does not start");
		var hidSave = ng.Clone();
		hidSave.Root["steps"]!.AsArray().OfType<JsonObject>().First(o => Setup.Str(o, "step") == "cleansave")[Setup.HiddenKey] = true;
		var hidLeft = RunPreview.Build(hidSave, Mo2Instance.Load(f.Exe, f.Instance), Runner.Plan(hidSave, null, null, null)).LeftOutForNewGame;
		Equal("Final save", string.Join(",", hidLeft), "a hidden save step is not named as left out for a new game");
		ng.Root["steps"]!.AsArray().OfType<JsonObject>().Where(o => Setup.Str(o, "step") is "landscapefixer" or "synthesis").ToList().ForEach(o => o["on"] = false);
		Check(ng.Problems().Any(p => p.Contains("new game", StringComparison.Ordinal)), "only save steps on, on a new game: said plainly");
	}

	static void T_HiddenStepsNeverRunAndOnlyAddOnStepsDelete()
	{
		using var f = new FakeMo2();
		var s = f.WriteSetup(("landscapefixer", []), ("synthesis", []), ("addon:Example Patcher", []));
		Equal("landscapefixer,synthesis,addon:Example Patcher", string.Join(",", s.OnSteps.Select(x => x.Key)), "no step hidden: every ticked step is on");
		s.Root["steps"]!.AsArray().OfType<JsonObject>().First(o => Setup.Str(o, "step") == "synthesis")[Setup.HiddenKey] = true;
		s.Save();
		var hid = Setup.Load(f.SetupFile);
		Check(hid.Steps.First(x => x.Key == "synthesis").Hidden, "the hidden mark is kept in the setup file");
		var all = hid.Clone();
		foreach (var o in all.Root["steps"]!.AsArray().OfType<JsonObject>()) {
			o[Setup.HiddenKey] = true;
		}
		Check(all.Problems().Any(x => x.Contains("a hidden step does not run", StringComparison.Ordinal)) && !all.Problems().Any(x => x.Contains("new game", StringComparison.Ordinal)), "every step hidden is said as that: " + string.Join(" | ", all.Problems()));
		Check(hid.Steps.First(x => x.Key == "synthesis").On, "hiding a step leaves its tick as it was");
		Equal("landscapefixer,addon:Example Patcher", string.Join(",", hid.OnSteps.Select(x => x.Key)), "a hidden step is not on");
		Equal("landscapefixer,addon:Example Patcher", string.Join(",", hid.EnabledSteps.Select(x => x.Key)), "a hidden step does not run");
		Equal("landscapefixer,addon:Example Patcher", string.Join(",", Runner.Plan(hid, null, null, null).Select(x => x.Key)), "nor is it in the plan");
		var odd = hid.Clone();
		var syn = odd.Root["steps"]!.AsArray().OfType<JsonObject>().First(o => Setup.Str(o, "step") == "synthesis");
		syn["settings"] = new JsonObject { ["output_dir"] = "relative", ["output_mod"] = "bad:name" };
		Check(!odd.Problems().Any(x => x.Contains("relative", StringComparison.Ordinal) || x.Contains("bad:name", StringComparison.Ordinal)),
			"what a hidden step names blocks no check: " + string.Join(" | ", odd.Problems()));
		syn.Remove(Setup.HiddenKey);
		Check(odd.Problems().Any(x => x.Contains("relative", StringComparison.Ordinal)) && odd.Problems().Any(x => x.Contains("bad:name", StringComparison.Ordinal)),
			"shown again, its folder and mod name are judged: " + string.Join(" | ", odd.Problems()));
		foreach (var (only, from) in new (string?, string?)[] { ("synthesis", null), (null, "synthesis") }) {
			ArgumentException? refusal = null;
			try {
				Runner.Plan(hid, only, from, null);
			} catch (ArgumentException e) {
				refusal = e;
			}
			Check(refusal?.Message.Contains("hidden", StringComparison.Ordinal) == true, "a run of only a hidden step, or from one, is refused naming why: " + refusal?.Message);
		}
		var twice = f.WriteSetup(("landscapefixer", []), ("synthesis", []), ("synthesis", []));
		twice.Root["steps"]!.AsArray().OfType<JsonObject>().First(o => Setup.Str(o, "step") == "synthesis")[Setup.HiddenKey] = true;
		twice.Save();
		twice = Setup.Load(f.SetupFile);
		Check(twice.Problems().Any(p => p.Contains("listed twice: synthesis", StringComparison.Ordinal)), "a step listed twice is refused, also with one row hidden");
		Equal("TR-113", RunnerErrors.Find(Thrown<ArgumentException>(() => Runner.Plan(twice, "landscapefixer", null, null), "the preview").Message)?.Code, "and by the preview's plan, with the same words");
		twice.Root["steps"]!.AsArray().OfType<JsonObject>().First(o => Setup.Str(o, "step") == "synthesis").Remove(Setup.HiddenKey);
		twice.Save();
		Check(Setup.Load(f.SetupFile).Problems().Any(p => p.Contains("listed twice", StringComparison.Ordinal)), "and with both shown");
		Equal(3, hid.Steps.Count, "a hidden step keeps its place in the setup");
		Equal(1, hid.Steps.Select(x => x.Key).ToList().IndexOf("synthesis"), "and its place in the order");
		var old = Setup.FromJson(new JsonObject { ["steps"] = new JsonArray(new JsonObject { ["step"] = "synthesis" }) });
		Check(!old.Steps[0].Hidden && old.OnSteps.Count == 1, "a setup written before hiding existed reads every step as shown");
		Check(Setup.CanDelete("addon:Example Patcher"), "a step another author's add-on brought can be deleted");
		Check(!Setup.DeletesOurSteps && !Setup.CanDelete("synthesis") && !Setup.CanDelete("cleansave"), "steps that come with the program cannot, while that switch stays off");
	}

	static void T_SetupProblems()
	{
		var s = Setup.FromJson(new JsonObject { ["steps"] = new JsonArray(new JsonObject { ["step"] = "nonsense" }) });
		var p = s.Problems();
		Check(p.Any(x => x.Contains("Mod Organizer", StringComparison.Ordinal)), string.Join("; ", p));
		// a step this version does not have (an older version's, or a name never known) is left out, never a refusal: an older
		// setup file still loads and runs its other steps
		Equal("nonsense", string.Join(",", s.NotKnown), "named as not known");
		Check(s.OnSteps.Count == 0 && p.Any(x => x.StartsWith("none of the steps it has switched on is one this version has: nonsense", StringComparison.Ordinal)), "and left out of the run, which then has nothing to run: " + string.Join("; ", p));
		var mixed = Setup.FromJson(new JsonObject { ["steps"] = new JsonArray(new JsonObject { ["step"] = "nonsense" }, new JsonObject { ["step"] = "synthesis" }) });
		Equal("synthesis", string.Join(",", mixed.EnabledSteps.Select(x => x.Key)), "the steps it knows still run");
	}

	static void T_SetupSaveKeepsUnknownKeys()
	{
		using var f = new FakeMo2();
		var s = f.WriteSetup(("landscapefixer", new JsonObject { ["_note"] = "the player's note 🔁", ["custom"] = 3 }));
		var back = Setup.Load(f.SetupFile);
		Equal("the player's note 🔁", Setup.Str(back.StepSettings("landscapefixer")!, "_note"), "a note key kept");
		Equal(3, Setup.Int(back.StepSettings("landscapefixer")!, "custom"), "an unknown key kept");
		_ = s;
	}
}
