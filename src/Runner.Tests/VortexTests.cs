// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json.Nodes;
using ToolRunner;
using ToolRunner.Steps;

namespace ToolRunner.Tests;

// Vortex in Mod Organizer's place: what it is told, what it answers, a run with it from start to end
public static partial class Program
{
	// ------------------------------------------------------------------ Vortex
	// Vortex as this program meets it: its data folder, its record of the last deploy, and its extension's answers, off a folder of
	// the test's own. Asked holds each question; Boxes what Vortex would have asked the player (a file changed outside it)
	sealed class FakeVortex : IDisposable
	{
		readonly FakeMo2 _f;
		readonly Thread _answers;
		readonly Func<bool> _open = Vortex.OpenProbe;
		volatile bool _end;
		public readonly List<(string Id, bool On)> Mods = [];
		public string Game = "skyrimse";
		public readonly List<(string Name, bool On)> Plugins = [];
		public readonly List<string> Asked = [], Boxes = [];
		public string Method = "hardlink_activator";
		// this program under another name: one started as a tool is told from the tests themselves
		public string Tool { get; } = Path.Combine(AppContext.BaseDirectory, $"Vortex test tool {Environment.ProcessId}.exe");
		public string Refuses = "", Active = "Test";
		public string? ToolAt;
		public string ToolArgs = "";
		// further tools on its dashboard
		public readonly List<(string Name, string Path)> More = [];
		public string DataDir => Path.Combine(_f.Root, "Vortex data");
		public string Folder => Path.Combine(DataDir, "tool runner");
		public string Exe => Path.Combine(_f.Root, "Vortex.exe");
		public string GameData => Path.Combine(_f.Game, "Data");
		public string PluginsTxt => Path.Combine(_f.Root, "Local", "plugins.txt");
		public string ProfileDir => Path.Combine(Folder, "profiles", "Test");

		public FakeVortex(FakeMo2 a_f)
		{
			_f = a_f;
			Directory.CreateDirectory(Folder);
			Directory.CreateDirectory(Path.GetDirectoryName(PluginsTxt)!);
			File.WriteAllText(Exe, "");
			File.Copy(Path.Combine(AppContext.BaseDirectory, Path.GetFileNameWithoutExtension(typeof(Program).Assembly.Location) + ".exe"), Tool, true);
			Vortex.Extension.Add(DataDir, null);
			Vortex.OpenProbe = () => true;
			foreach (var m in new[] { "Master Mod", "Base Mod", "Replaced", "Output A", "Output B", "Needs B" }) {
				Mods.Add((m, true));
			}
			foreach (var p in new[] { "MasterMod.esm", "BaseMod.esp", "Old.esp", "OutA.esp", "OutB.esp", "NeedsB.esp" }) {
				Plugins.Add((p, true));
			}
			Deploy();
			Write();
			_answers = new Thread(() => {
				while (!_end) {
					foreach (var ask in Directory.GetFiles(Folder, "ask *.txt")) {
						try {
							var q = File.ReadAllText(ask);
							File.Delete(ask);
							string said;
							if (q == "deploy" && Question != "") {
								var waits = Path.Combine(Folder, "wait" + Path.GetFileName(ask)[3..]);
								Files.WriteAtomic(waits, "asks " + Question);
								for (var sw = Stopwatch.StartNew(); Question != "" && !_end; Thread.Sleep(20)) {
								}
								File.Delete(waits);
							}
							lock (Asked) {
								Asked.Add(q);
								said = Refuses != "" && q.StartsWith(Refuses, StringComparison.Ordinal) ? "not done: a test says so" : Answer(q);
							}
							Write();
							Files.WriteAtomic(Path.Combine(Folder, "done" + Path.GetFileName(ask)[3..]), said);
						} catch (IOException) {
							// (still being written: the next look finds it)
						}
					}
					Thread.Sleep(20);
				}
			}) { IsBackground = true };
			_answers.Start();
		}

		string Answer(string a_q)
		{
			var w = a_q.Split(' ', 3);
			switch (w[0]) {
			case "deploy":
				Deploy();
				return "deployed";
			case "rules":
				foreach (var o in JsonNode.Parse(a_q[6..])!.AsArray()) {
					var mod = (string)o!["mod"]!;
					Rules.RemoveAll(r => r.Ours && r.Mod == mod);
					Rules.AddRange(o["over"]!.AsArray().Select(x => (mod, (string)x!, true)).Where(r => !Rules.Any(p => !p.Ours && (p.Mod, p.Over) == (r.Item2, r.mod))));
				}
				return "ok";
			case "drop":
				if (!Made.Contains(a_q[5..]) || Directory.Exists(Path.Combine(_f.Mods, a_q[5..]))) {
					return "not taken out";
				}
				Mods.RemoveAll(m => m.Id == a_q[5..]);
				return "ok";
			case "order":
				Orders.Clear();
				foreach (var o in JsonNode.Parse(a_q[6..])!.AsArray()) {
					var (late, early) = ((string)o!["plugin"]!, (string)o["after"]!);
					Orders.Add(late + " after " + early);
					if (Plugins.FindIndex(p => p.Name == late) is var at && at < Plugins.FindIndex(p => p.Name == early)) {
						Plugins.Insert(Plugins.FindIndex(p => p.Name == early) + 1, Plugins[at]);
						Plugins.RemoveAt(at);
					}
				}
				File.WriteAllText(Path.Combine(Folder, "plugin rules.json"), a_q[6..]);
				return "ok";
			case "add":
				Mods.Add((a_q[4..], false));
				Made.Add(a_q[4..]);
				return "added " + a_q[4..];
			case "mod":
				Mods[Mods.FindIndex(m => m.Id == w[2])] = (w[2], w[1] == "1");
				return "ok";
			case "plugin":
				Plugins.RemoveAll(p => p.Name.Equals(w[2], StringComparison.OrdinalIgnoreCase));
				Plugins.Add((w[2], w[1] == "1"));
				return "ok";
			default:
				return "unknown question";
			}
		}

		public void Write()
		{
			File.WriteAllLines(PluginsTxt, ["# made by Vortex", .. Plugins.Select(p => (p.On ? "*" : "") + p.Name)]);
			// (another game managed: its name is all the extension tells)
			if (Game != "skyrimse") {
				Files.WriteAtomic(Path.Combine(Folder, "state.json"), new JsonObject { ["game"] = Game }.ToJsonString());
				return;
			}
			Files.WriteAtomic(Path.Combine(Folder, "state.json"), new JsonObject {
				["speaks"] = Vortex.Speaks, ["game"] = "skyrimse", ["gameDir"] = _f.Game, ["profile"] = Active, ["staging"] = _f.Mods, ["downloads"] = Path.Combine(_f.Root, "Downloads"), ["downloading"] = 0, ["pluginsTxt"] = PluginsTxt,
				["mods"] = new JsonArray([.. Mods.Select(m => (JsonNode)new JsonObject { ["id"] = m.Id, ["folder"] = m.Id, ["name"] = m.Id, ["on"] = m.On, ["made"] = Made.Contains(m.Id) })]),
				["tools"] = new JsonArray([.. More.Prepend(("The tool", ToolAt ?? Tool)).Select(t => (JsonNode)new JsonObject { ["name"] = t.Item1, ["path"] = t.Item2, ["args"] = ToolArgs })]),
			}.ToJsonString());
		}

		string Manifest => Path.Combine(GameData, "vortex.deployment.json");

		// "Mod after Over", the player's and Tool Runner's
		public readonly List<(string Mod, string Over, bool Ours)> Rules = [];

		// The order it deploys in (mod_management/util/sort.ts): the mods as its database lists them - by their names, once it was started
		// anew - and each behind the ones a rule puts before it
		List<string> InOrder()
		{
			var on = Mods.Where(m => m.On && Directory.Exists(Path.Combine(_f.Mods, m.Id))).Select(m => m.Id).ToList();
			if (Restarted) {
				on.Sort(StringComparer.Ordinal);
			}
			var order = new List<string>();
			void Visit(string a_id)
			{
				if (!order.Contains(a_id)) {
					foreach (var r in Rules.Where(r => r.Mod == a_id && on.Contains(r.Over))) {
						Visit(r.Over);
					}
					order.Add(a_id);
				}
			}
			on.ForEach(Visit);
			return order;
		}

		public bool Restarted;
		// a question of its own stands open: it deploys only once that is answered ("")
		public volatile string Question = "";
		public readonly List<string> Orders = [], Made = [];

		// the mods it asks about at its next start, "Mods changed on disk" (mod_management/util/refreshMods.ts)
		public List<string> ChangedOnDisk() => [.. Mods.Select(m => m.Id).Where(m => !Directory.Exists(Path.Combine(_f.Mods, m))),
			.. Directory.GetDirectories(_f.Mods).Select(d => Path.GetFileName(d)!).Where(d => !Mods.Any(m => m.Id.Equals(d, StringComparison.OrdinalIgnoreCase)))];

		// the pairs it refuses to start the game for (mod-dependency-manager/src/unsolvedConflictsCheck.ts): a file in both, no rule on it
		public List<string> Unresolved()
		{
			var held = InOrder().ToDictionary(m => m, m => Files.Under(Path.Combine(_f.Mods, m)).Where(f => f.Name != "meta.ini")
				.Select(f => Path.GetRelativePath(Path.Combine(_f.Mods, m), f.FullName)).ToHashSet(StringComparer.OrdinalIgnoreCase));
			return [.. from a in held.Keys from b in held.Keys where string.CompareOrdinal(a, b) < 0 && held[a].Overlaps(held[b]) &&
				!Rules.Any(r => (r.Mod, r.Over) == (a, b) || (r.Mod, r.Over) == (b, a)) select a + " / " + b];
		}

		// its deploy: what changed outside it since the last one is a question first, then the old links go and the ticked mods' files
		// are linked, the later mod's over the earlier's
		void Deploy()
		{
			var last = File.Exists(Manifest) ? JsonNode.Parse(File.ReadAllText(Manifest))!["files"]!.AsArray().Select(f => ((string)f!["relPath"]!, (string)f["source"]!)).ToList() : [];
			foreach (var (rel, source) in last) {
				var (own, there) = (Path.Combine(_f.Mods, source, rel), Path.Combine(GameData, rel));
				if (File.Exists(own) != File.Exists(there) || (File.Exists(own) && !Linked(own, there))) {
					Boxes.Add(rel);
				}
			}
			last.ForEach(l => File.Delete(Path.Combine(GameData, l.Item1)));
			var now = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
			foreach (var id in InOrder()) {
				foreach (var f in Files.Under(Path.Combine(_f.Mods, id)).Where(f => f.Name != "meta.ini")) {
					now[Path.GetRelativePath(Path.Combine(_f.Mods, id), f.FullName)] = id;
				}
			}
			foreach (var (rel, id) in now) {
				var there = Path.Combine(GameData, rel);
				Directory.CreateDirectory(Path.GetDirectoryName(there)!);
				// (a file of nobody's in the way is set aside, and comes back when the mod's goes: LinkingDeployment.ts, BACKUP_TAG)
				if (File.Exists(there)) {
					File.Move(there, there + ".vortex_backup");
				}
				Link(there, Path.Combine(_f.Mods, id, rel));
			}
			foreach (var aside in last.Select(l => l.Item1).Where(r => !now.ContainsKey(r) && File.Exists(Path.Combine(GameData, r + ".vortex_backup")))) {
				File.Move(Path.Combine(GameData, aside + ".vortex_backup"), Path.Combine(GameData, aside));
			}
			foreach (var gone in Plugins.Where(p => !File.Exists(Path.Combine(GameData, p.Name))).ToList()) {
				Plugins.Remove(gone);
			}
			foreach (var made in now.Keys.Where(r => Path.GetExtension(r) is ".esp" or ".esm" && !Plugins.Any(p => p.Name.Equals(r, StringComparison.OrdinalIgnoreCase)))) {
				Plugins.Add((made, false));
			}
			File.WriteAllText(Manifest, new JsonObject { ["version"] = 1, ["deploymentMethod"] = Method,
				["files"] = new JsonArray([.. now.Select(n => (JsonNode)new JsonObject { ["relPath"] = n.Key, ["source"] = n.Value, ["target"] = "",
					["time"] = new DateTimeOffset(File.GetLastWriteTimeUtc(Path.Combine(GameData, n.Key))).ToUnixTimeMilliseconds() })]) }.ToJsonString());
		}

		public void Link(string a_there, string a_own)
		{
			using var p = Process.Start(new ProcessStartInfo("cmd.exe", $"/d /c mklink /H \"{a_there}\" \"{a_own}\"") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true })!;
			p.WaitForExit();
		}

		// one file under two names: what is written through one is read through the other
		static bool Linked(string a_a, string a_b)
		{
			var at = File.GetLastWriteTimeUtc(a_a);
			try {
				File.SetLastWriteTimeUtc(a_a, new DateTime(2001, 2, 3, 4, 5, 6, DateTimeKind.Utc));
				return File.GetLastWriteTimeUtc(a_b) == new DateTime(2001, 2, 3, 4, 5, 6, DateTimeKind.Utc);
			} finally {
				File.SetLastWriteTimeUtc(a_a, at);
			}
		}

		public Setup SetupFor(params (string Step, JsonObject Settings)[] a_steps)
		{
			var setup = _f.WriteSetup(a_steps);
			setup.Root["mo2"] = new JsonObject { ["exe"] = Exe, ["instance"] = DataDir, ["profile"] = "Test" };
			setup.Save();
			return Setup.Load(_f.SetupFile);
		}

		public string List(string a_name) => File.ReadAllText(Path.Combine(ProfileDir, a_name)).ReplaceLineEndings(" ").Trim();
		public string OnNow => string.Join(" ", Mods.Where(m => m.On).Select(m => m.Id));

		public void Dispose()
		{
			_end = true;
			_answers.Join();
			// (a test that failed half way leaves one running, and every test after it would find its file in use)
			EndFrom(Path.GetFileName(Tool), AppContext.BaseDirectory);
			File.Delete(Tool);
			Vortex.OpenProbe = _open;
		}
	}

	// Each output wins over the mods it shares a file with and over the outputs of earlier steps, whatever order Vortex lists them in; a
	// rule of the player's stays, a mod without such a file gets none, and Vortex has no conflict left to refuse a start for
	static void T_AnOutputWinsInVortex()
	{
		using var f = new FakeMo2();
		using var v = new FakeVortex(f);
		void Mesh(string a_mod, string a_rel)
		{
			Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(f.Mods, a_mod, a_rel))!);
			File.WriteAllText(Path.Combine(f.Mods, a_mod, a_rel), a_mod);
		}
		foreach (var m in new[] { "Zebra meshes", "Zebra sounds", "The player's last word" }) {
			v.Mods.Add((m, true));
		}
		Mesh("Zebra meshes", @"meshes\rocks\a.nif");
		Mesh("Zebra meshes", @"meshes\rocks\b.nif");
		Mesh("Zebra sounds", @"sound\a.wav");
		Mesh("The player's last word", @"Meshes\Rocks\C.nif");
		Mesh("Output A", @"meshes\rocks\a.nif");
		Mesh("Output A", @"meshes\rocks\c.nif");
		Mesh("Output B", @"meshes\rocks\a.nif");
		Mesh("Output B", @"meshes\rocks\b.nif");
		v.Rules.Add(("The player's last word", "Output A", false));
		v.Restarted = true;
		v.Write();
		// (the step of B is the earlier one)
		var setup = v.SetupFor(("xlodgen", new JsonObject { ["output_mod"] = "Output B" }), ("pgpatcher", new JsonObject { ["output_mod"] = "Output A" }));
		var mo2 = Mo2Instance.Load(v.Exe, v.DataDir).Making(setup);
		Check(v.Unresolved().Count > 0, "without a rule Vortex would refuse to start the game");
		mo2.Vortex!.Push("Test", RunLog.Null, CancellationToken.None);
		string Now(string a_file) => File.ReadAllText(Path.Combine(v.GameData, "meshes", "rocks", a_file));
		Equal("Output A|Output B|The player's last word", $"{Now("a.nif")}|{Now("b.nif")}|{Now("c.nif")}", "the later step's file, the output's over the mod's, the player's rule");
		Equal("", string.Join(", ", v.Unresolved()), "nothing left to ask");
		// (the sorting had the later step's plugin first: OutA.esp, OutB.esp)
		Equal("OutA.esp after OutB.esp", string.Join(", ", v.Orders), "a plugin rule, only where the sorting has them the wrong way round");
		var asked = v.Asked.Count(q => q.StartsWith("order", StringComparison.Ordinal));
		mo2.Vortex.Push("Test", RunLog.Null, CancellationToken.None);
		Equal(asked, v.Asked.Count(q => q.StartsWith("order", StringComparison.Ordinal)), "and it is not asked for again");
		Equal("Output A>Output B, Output A>Zebra meshes, Output B>Zebra meshes", string.Join(", ", v.Rules.Where(r => r.Ours).Select(r => r.Mod + ">" + r.Over).Order(StringComparer.Ordinal)),
			"a rule for each mod that shares a file, no other");
		// the next build holds another file: its rules go with it
		File.Delete(Path.Combine(f.Mods, "Output B", "meshes", "rocks", "a.nif"));
		File.Delete(Path.Combine(f.Mods, "Output B", "meshes", "rocks", "b.nif"));
		Mesh("Output B", @"sound\a.wav");
		Mo2Instance.Load(v.Exe, v.DataDir).Making(setup).Vortex!.Push("Test", RunLog.Null, CancellationToken.None);
		Equal("Output A>Zebra meshes, Output B>Zebra sounds", string.Join(", ", v.Rules.Where(r => r.Ours).Select(r => r.Mod + ">" + r.Over).Order(StringComparer.Ordinal)), "another build, other rules");
	}

	// Vortex's mods, plugins and tools read as an instance's; what the player switched there comes in, what a run switched stays
	static void T_VortexReadsAsAnInstance()
	{
		using var f = new FakeMo2();
		using var v = new FakeVortex(f);
		var mo2 = Mo2Instance.Load(v.Exe, v.DataDir);
		Check(mo2.Vortex != null, "it is Vortex's");
		Equal("Test", mo2.SelectedProfile, "its active profile");
		Check(Files.SamePath(f.Game, mo2.GameDir) && Files.SamePath(f.Mods, mo2.ModsDir) && mo2.Executable("The tool") != null, "the game, the staging folder and the tools: " + mo2.GameDir + " " + mo2.ModsDir);
		var profile = new Profile(mo2, "Test", () => false);
		Equal(6, profile.States().Count(s => s.Value == '+'), "the ticked mods");
		Equal("*MasterMod.esm *BaseMod.esp *Old.esp *OutA.esp *OutB.esp *NeedsB.esp", v.List("plugins.txt"), "the plugins in Vortex's order");
		// a switch of a run's not yet in Vortex, and one of the player's in Vortex: both stand after the next look
		profile.SetMods([], ["Replaced"], RunLog.Null);
		v.Mods[v.Mods.FindIndex(m => m.Id == "Base Mod")] = ("Base Mod", false);
		v.Mods.Add(("New Mod", true));
		v.Mods.RemoveAll(m => m.Id == "Needs B");
		v.Write();
		_ = Mo2Instance.Load(v.Exe, v.DataDir);
		var list = v.List("modlist.txt");
		Check(list.StartsWith("+New Mod +Output B +Output A -Replaced", StringComparison.Ordinal) && list.Contains("-Replaced", StringComparison.Ordinal) && list.Contains("-Base Mod", StringComparison.Ordinal) && !list.Contains("Needs B", StringComparison.Ordinal), "both changes: " + list);
		// a tool set up here stays in the ini when Vortex's are read again
		File.WriteAllText(Path.Combine(f.Root, "Other.exe"), "");
		var ini = Path.Combine(v.Folder, "ModOrganizer.ini");
		File.WriteAllText(ini, ToolFinder.WithExecutable(File.ReadAllText(ini), "Other", Path.Combine(f.Root, "Other.exe"), ""));
		Check(Mo2Instance.Load(v.Exe, v.DataDir) is var again && again.Executable("Other") != null && again.Executable("The tool") != null, "each tool stays");
		// a plugin another program wrote into the list a second time is one plugin
		v.Plugins.Add(("OLD.esp", false));
		v.Write();
		_ = Mo2Instance.Load(v.Exe, v.DataDir);
		Equal(1, v.List("plugins.txt").Split(' ').Count(p => p.Contains("old.esp", StringComparison.OrdinalIgnoreCase)), "listed twice, it stands once: " + v.List("plugins.txt"));
	}

	// the sentences that are not true of Vortex with its name put in have their own, in every language the program comes with
	static void T_VortexHasItsOwnSentences()
	{
		var own = new Dictionary<string, string>(ToolRunner.App.WindowWords.OnVortex, StringComparer.Ordinal);
		// (what to do about a problem and what the engine says, where it is something else on Vortex)
		foreach (var todo in RunnerErrors.All.Select(e => e.Todo).Concat(ToolErrors.Advice).Concat(Verdicts.Forms).Concat(Verdicts.Tails).Concat(Reasons.Forms).Concat(Doings.Forms).Concat(Shares.Forms).Where(Vortex.SaysElse)) {
			own[todo] = Vortex.Words(todo);
			Equal(own[todo], ToolRunner.App.WindowWords.Word(todo, true), "said its own way");
		}
		Check(own.Count > ToolRunner.App.WindowWords.OnVortex.Count + 5, "the advice was looked at");
		foreach (var lang in ToolRunner.App.WindowWords.Shipped()) {
			var words = JsonNode.Parse(ToolRunner.App.WindowWords.ShippedText(lang)!)!.AsObject();
			foreach (var (mo2, vortex) in own) {
				Check(words.ContainsKey(mo2), $"{lang}: it still says {mo2}");
				var said = (string?)words[vortex] ?? "";
				Check(said != "" && !said.Contains("Mod Organizer", StringComparison.Ordinal) && !said.Contains("MO2", StringComparison.Ordinal), $"{lang}: {vortex}");
				Equal(vortex.Count(c => c == '{'), said.Count(c => c == '{'), $"{lang}: the places in {vortex}");
			}
		}
		const string undo = "Each output goes back to what it was before this run, and the mod and plugin lists too. Mod Organizer closes for it. Mods ticked, unticked or installed since stay as they are; a change of order goes back with the lists. This run's outputs stay in its backup.";
		Check(ToolRunner.App.WindowWords.Word(undo, true).Contains("Vortex stays open", StringComparison.Ordinal), "the undo's question on Vortex");
		Equal(undo, ToolRunner.App.WindowWords.Word(undo, false), "and on Mod Organizer");
		Equal("Vortex open", ToolRunner.App.WindowWords.Word("Mod Organizer open", true), "a text of no sentence of its own has the name put in");
		// a language that bends the name says the other one bent as well: no text of any language is left with a piece of the first
		try {
			foreach (var lang in ToolRunner.App.WindowWords.Shipped()) {
				var words = ToolRunner.App.WindowWords.Read(ToolRunner.App.WindowWords.ShippedText(lang)!, out _)!;
				ToolRunner.App.WindowWords.Use(words, lang);
				foreach (var key in words.Keys.Where(k => k.Contains("Mod Organizer", StringComparison.Ordinal) && !k.Contains('\\', StringComparison.Ordinal))) {
					// (the file of that name is there with Vortex too: this program's own)
					var said = ToolRunner.App.WindowWords.Word(key, true).Replace("ModOrganizer.ini", "", StringComparison.Ordinal);
					Check(!said.Contains("Organizer", StringComparison.Ordinal) && !said.Contains("Vortex'ı", StringComparison.Ordinal) && !said.Contains("Vortex'd", StringComparison.Ordinal), $"{lang}: {said}");
				}
			}
		} finally {
			ToolRunner.App.WindowWords.Use(new Dictionary<string, string>());
		}
	}

	// what a check finds or a run stops with reaches the window in Vortex's words: each is found again and said in its language, of Vortex
	static void T_WhatVortexIsToldIsInTheWindowsLanguage()
	{
		var spoken = Vortex.Spoken;
		try {
			foreach (var lang in ToolRunner.App.WindowWords.Shipped()) {
				var words = ToolRunner.App.WindowWords.Read(ToolRunner.App.WindowWords.ShippedText(lang)!, out _)!;
				ToolRunner.App.WindowWords.Use(words, lang);
				Vortex.Spoken = true;
				var seen = 0;
				foreach (var key in words.Keys.Where(k => k.Length > 14 && !k.Contains('\n', StringComparison.Ordinal) && !k.Contains("{0}", StringComparison.Ordinal) && Vortex.Words(k) != k)) {
					// (what only the window itself says has its own words there: OnVortex)
					if (ToolRunner.App.WindowWords.OnVortex.ContainsKey(key) || words.ContainsKey(Vortex.Words(key))) {
						continue;
					}
					++seen;
					var said = ToolRunner.App.WindowWords.Reason(Vortex.Words(key));
					Equal(ToolRunner.App.WindowWords.Word(key), said, $"{lang}: {key}");
					Check(said != Vortex.Words(key) && !said.Contains("Mod Organizer", StringComparison.Ordinal), $"{lang}: {said}");
				}
				Check(seen > 40, $"{lang}: {seen} looked at");
			}
			ToolRunner.App.WindowWords.Use(ToolRunner.App.WindowWords.Read(ToolRunner.App.WindowWords.ShippedText("Deutsch")!, out _)!, "Deutsch");
			foreach (var (mo2, german) in new[] {
				("Mod Organizer's executable \"xLODGen\" points at C:\\Vortex\\x.exe, which does not exist", "das Tool „xLODGen“ in Vortex zeigt auf C:\\Vortex\\x.exe, das es nicht gibt"),
				("Mod Organizer has no profile \"MO2 one\"", "Vortex hat kein Profil „MO2 one“"),
			}) {
				Equal(german.Replace("MO2 one", Vortex.Words("MO2 one"), StringComparison.Ordinal), ToolRunner.App.WindowWords.Reason(Vortex.Words(mo2)), "with values in it");
			}
			// what the extension answers (AddOn\vortex\index.js) stands in the refusal, and is said in the language too
			using (var js = new StreamReader(typeof(Vortex).Assembly.GetManifestResourceStream("VortexIndex")!)) {
				var answers = System.Text.RegularExpressions.Regex.Matches(js.ReadToEnd(), @"return (['`])((?:not deployed|Vortex )(?:\\.|[^\n\\])*?)\1(?:\s*\+ '([^']*)')?").Select(m => (m.Groups[2].Value + m.Groups[3].Value)
					.Replace("\\'", "'", StringComparison.Ordinal).Replace("${left.join(', ')}", "a.exe, b.exe", StringComparison.Ordinal)).Select(a => a.EndsWith(": ", StringComparison.Ordinal) ? a + "EBUSY" : a).ToList();
				Check(answers.Count == 6 && answers.Contains("not deployed: Vortex still takes a.exe, b.exe for running") && answers.Contains("not deployed: EBUSY"), "each answer found in it: " + string.Join(" | ", answers));
				foreach (var lang in ToolRunner.App.WindowWords.Shipped()) {
					ToolRunner.App.WindowWords.Use(ToolRunner.App.WindowWords.Read(ToolRunner.App.WindowWords.ShippedText(lang)!, out _)!, lang);
					foreach (var a in answers) {
						var (said, why) = (ToolRunner.App.WindowWords.Reason($"Vortex refused \"deploy\": {a}"), ToolRunner.App.WindowWords.Reason(a));
						Check(why != a && !said.Contains(a, StringComparison.Ordinal) && said.EndsWith(why, StringComparison.Ordinal), $"{lang}: {said}");
					}
				}
			}
			ToolRunner.App.WindowWords.Use(ToolRunner.App.WindowWords.Read(ToolRunner.App.WindowWords.ShippedText("Deutsch")!, out _)!, "Deutsch");
			Equal("Vortex ist nicht offen –", ToolRunner.App.WindowWords.Reason("Vortex is not open - open it on Skyrim Special Edition: a run switches mods and deploys through it")[..24], "what only Vortex is told");
			Equal("Vortex fragt etwas („A, b“) – antworte dort, der Lauf geht danach weiter", ToolRunner.App.WindowWords.Asked("Vortex asks something (\"A, b\") - answer it there, the run goes on after it"), "what a run waits for");
		} finally {
			Vortex.Spoken = spoken;
			ToolRunner.App.WindowWords.Use(new Dictionary<string, string>());
		}
	}

	// the engine's own messages: what is not true of Vortex is said another way, and each still finds its advice
	static void T_VortexMessagesKeepTheirAdvice()
	{
		foreach (var (mo2, vortex) in new[] {
			("Mod Organizer has no executable called \"xLODGen\" (Executables list)", "Vortex's dashboard has no tool called \"xLODGen\""),
			("Faster Archives' window is left open - choose Cancel in it, or let it finish; Mod Organizer closes once that window has", "Faster Archives' window is left open - choose Cancel in it, or let it finish; the run goes on once that window has closed"),
			("Synthesis still wants a build inside Mod Organizer: 1 error", "Synthesis still wants a build: 1 error"),
		}) {
			Equal(vortex, Vortex.Words(mo2), "said of Vortex");
		}
		// (but the one of a Mod Organizer that does not start: this program never starts Vortex, so nobody is told that of it)
		foreach (var part in RunnerErrors.All.SelectMany(e => e.Any).Where(p => p != "could not start Mod Organizer: ")) {
			var said = Vortex.Words(part);
			Equal(RunnerErrors.Find(part)?.Code, RunnerErrors.Find(said)?.Code, $"the advice for \"{said}\"");
		}
		foreach (var text in RunnerErrors.All.SelectMany(e => new[] { e.What, e.Todo }).Select(Vortex.Words)) {
			Check(!new[] { "Vortex's Executables", "gears button", "left pane", "last row of the mod list", "F5 in Vortex", "Vortex's overwrite" }.Any(w => text.Contains(w, StringComparison.Ordinal)), text);
		}
	}

	// a text about the mod manager in a Vortex player's words, a path in it as it is
	static void T_VortexWordsLeavePathsAlone()
	{
		Equal("close Vortex first (Vortex's list, Vortex.exe)", Vortex.Words("close Mod Organizer first (MO2's list, ModOrganizer.exe)"), "the words");
		Equal("the program (ModOrganizer.exe or Vortex.exe)", Vortex.Words("the program (ModOrganizer.exe or Vortex.exe)"), "one that names both");
		Equal("(or run it from Vortex) or Vortex, whichever", Vortex.Words("(or run it from Mod Organizer 2) or Mod Organizer 2, whichever"), "its full name");
		Equal("it is not in Vortex's dashboard", Vortex.Words("it is not in Mod Organizer's Executables list"), "where Vortex keeps its tools");
		Equal("Vortex를 닫으세요, 关闭Vortex后", Vortex.Words("Mod Organizer를 닫으세요, 关闭Mod Organizer后"), "with a letter that is not Latin right beside it");
		foreach (var path in new[] { @"C:\Games\MO2\mods\A", @"C:\Mod Organizer 2\ModOrganizer.exe", @"D:\Mod Organizer\x.txt", "D:/MO2/x", "SOMO2 MO2x" }) {
			Equal(path, Vortex.Words(path), "a path");
		}
		Equal("no Mod Organizer here", Vortex.Own("no Mod Organizer here"), "said only for a Vortex setup");
		// what the command line prints is said through this one: the warnings about old outputs, the plan, the check
		var spoken = Vortex.Spoken;
		try {
			Vortex.Spoken = true;
			var (mod, path) = ("Old Mod", @"C:\MO2\mods\A");
			Equal(@"Old Mod is switched off in Vortex now (C:\MO2\mods\A)", Reasons.English($"{mod} is switched off in Mod Organizer now ({path})"), "on the command line");
		} finally {
			Vortex.Spoken = spoken;
		}
	}

	// what stops a start with Vortex, in its own words, each with its entry
	static void T_VortexIsCheckedBeforeARun()
	{
		using var f = new FakeMo2();
		using var v = new FakeVortex(f);
		var setup = v.SetupFor(("shaders", new JsonObject()));
		List<Issue> Found(string a_profile = "Test") => [.. Mo2Instance.Load(v.Exe, v.DataDir).Vortex!.Check(a_profile, ["shaders"])];
		Equal(0, Found().Count, "all as it should be: " + string.Join(" | ", Found().Select(i => i.Text)));
		void Says(string a_part, string a_code, string a_profile = "Test")
		{
			var i = Found(a_profile).Find(x => x.Text.Contains(a_part, StringComparison.Ordinal));
			Check(i is { Blocking: true }, a_part + ": " + string.Join(" | ", Found(a_profile).Select(x => x.Text)));
			Equal(a_code, RunnerErrors.Find(i!.Text)?.Code, a_part);
		}
		Vortex.OpenProbe = () => false;
		Says("Vortex is not open", "TR-454");
		Vortex.OpenProbe = () => true;
		Says("has the profile", "TR-454", "Another");
		Directory.CreateDirectory(Path.Combine(v.GameData, "ShaderCache"));
		Equal(0, Found().Count, "an empty folder is no cache");
		File.WriteAllText(Path.Combine(v.GameData, "ShaderCache", "a.bin"), "x");
		Says("loose ShaderCache", "TR-454");
		Directory.Delete(Path.Combine(v.GameData, "ShaderCache"), true);
		File.WriteAllText(Path.Combine(v.GameData, "vortex.deployment.json"), "{\"deploymentMethod\":\"move_activator\",\"files\":[]}");
		Says("moving files", "TR-454");
		// just started, Vortex has written no plugin list yet: that is waited for, no plugin is lost by it and nothing is called damaged
		var (written, lists) = (File.ReadAllBytes(v.PluginsTxt), v.List("plugins.txt"));
		foreach (var there in new[] { true, false }) {
			if (there) {
				File.WriteAllText(v.PluginsTxt, "");
			} else {
				File.Delete(v.PluginsTxt);
			}
			Says("not written its plugin list yet", "TR-454");
			Equal(lists, v.List("plugins.txt"), "the list here stays as it was");
		}
		// ... and one with no plugin in it, or no mod, is no damaged one either
		var mods = v.Mods.ToList();
		v.Mods.Clear();
		v.Write();
		File.WriteAllText(v.PluginsTxt, "# Automatically generated by Vortex\r\n");
		Check(!Found().Any(i => i.Text.Contains("plugin list", StringComparison.Ordinal)) && !Mo2Instance.Load(v.Exe, v.DataDir).DamagedLists("Test").Any(), "empty lists: " + string.Join(" | ", Mo2Instance.Load(v.Exe, v.DataDir).DamagedLists("Test")));
		v.Mods.AddRange(mods);
		v.Write();
		File.WriteAllBytes(v.PluginsTxt, written);
		Equal(lists, (Found(), v.List("plugins.txt")).Item2, "and all of them are back");
		// the whole check says Vortex, never Mod Organizer
		var all = Preflight.Run(setup, Mo2Instance.Load(v.Exe, v.DataDir), ["shaders"]);
		Check(!all.Any(i => i.Text.Contains("Mod Organizer", StringComparison.Ordinal) || i.Text.Contains("MO2", StringComparison.Ordinal)), string.Join(" | ", all.Select(i => i.Text)));
		// no list yet, and no extension
		File.Delete(Path.Combine(v.Folder, "state.json"));
		Equal("TR-454", RunnerErrors.Find(Thrown<FileNotFoundException>(() => Mo2Instance.Load(v.Exe, v.DataDir), "no list").Message)?.Code, "no list yet");
		Directory.Delete(Path.Combine(v.DataDir, "plugins"), true);
		Check(Thrown<FileNotFoundException>(() => Mo2Instance.Load(v.Exe, v.DataDir), "no extension").Message.Contains("Add to Vortex", StringComparison.Ordinal), "it says how to add it");
		Check(!Vortex.Extension.Present(v.DataDir), "nothing was added by itself");
	}

	// a whole run with Vortex: a tool writes into Data, its files reach the output mod, Vortex holds the mod and its plugin at the end
	// and never had to ask the player about a changed file; then the run undone, and Vortex holds what it held
	static void T_AWholeRunWithVortex()
	{
		using var f = new FakeMo2();
		using var v = new FakeVortex(f);
		// a file of the player's own, loose in Data, and one Vortex deployed that the tool writes over
		File.WriteAllText(Path.Combine(v.GameData, "mine.txt"), "mine");
		var before = v.OnNow;
		var setup = v.SetupFor(("landscapefixer", new JsonObject { ["output_mod"] = "Output A" }), ("synthesis", new JsonObject { ["output_mod"] = "Made Here" }));
		var image = Path.GetFileName(v.Tool);
		string? inData = null;
		var firstSeen = false;
		void Tool(RunContext a_ctx, string a_mod, string a_plugin)
		{
			StepKit.ParkMod(a_ctx, "landscapefixer", a_mod);
			StepKit.EnsureOutput(a_ctx, a_mod);
			using (var p = a_ctx.Control.RunExecutable("The tool", image, $"generate --output \"{Path.Combine(v.GameData, "textures", a_mod)}\"", a_ctx.Cancel)) {
				p.WaitForExit();
				firstSeen = File.Exists(Path.Combine(v.GameData, "textures", "Output A", "tree 0.nif"));
				// (what it writes over a deployed file: a new one in its place, as programs that save safely do)
				File.Delete(Path.Combine(v.GameData, "Old.esp"));
				FakeMo2.Plugin(Path.Combine(v.GameData, "Old.esp"), false, "MasterMod.esm");
				FakeMo2.Plugin(Path.Combine(v.GameData, a_plugin), false);
			}
			StepKit.CloseTool(a_ctx, image);
			var ow = a_ctx.Mo2.OverwriteDir;
			inData = string.Join(" ", Files.Under(ow).Select(x => Path.GetRelativePath(ow, x.FullName)).Order(StringComparer.Ordinal));
			Files.Move(Path.Combine(ow, a_plugin), Path.Combine(a_ctx.Mo2.ModDir(a_mod), a_plugin), true);
			Directory.Move(Path.Combine(ow, "textures"), Path.Combine(a_ctx.Mo2.ModDir(a_mod), "textures"));
			File.Delete(Path.Combine(ow, "Old.esp"));
			a_ctx.SetAfter(a_mod);
		}
		StepRegistry.Replace(new FakeStep("landscapefixer", (ctx, s) => Tool(ctx, "Output A", "OutA.esp")));
		StepRegistry.Replace(new FakeStep("synthesis", (ctx, s) => Tool(ctx, "Made Here", "Made.esp")));
		var r = Runner.Run(new RunRequest(f.SetupFile, f.Data));
		Equal(RunState.Finished, r.State, r.Verdict);
		var log = File.ReadAllText(Path.Combine(r.Folder!, "log.txt"));
		Check(inData == @"Made.esp Old.esp textures\Made Here\TreeLODGen_report.csv textures\Made Here\told.txt textures\Made Here\tree 0.nif textures\Made Here\tree 1.nif textures\Made Here\tree 2.nif", "what a tool wrote into Data was collected: " + inData);
		Check(firstSeen, "the second tool saw the first one's output in the game folder");
		Equal(0, v.Boxes.Count, "Vortex never had to ask: " + string.Join(" ", v.Boxes));
		Check(v.Mods.Contains(("Made Here", true)) && v.Mods.Contains(("Output A", true)), "the outputs are mods of Vortex's, on: " + v.OnNow);
		Check(v.Plugins.Contains(("Made.esp", true)) && v.Plugins.Contains(("OutA.esp", true)), "and their plugins: " + string.Join(" ", v.Plugins));
		Equal("BaseMod.esp Made.esp MasterMod.esm NeedsB.esp Old.esp OutA.esp OutB.esp", string.Join(" ", v.Plugins.Where(p => p.On).Select(p => p.Name).Order(StringComparer.Ordinal)), "every plugin is on, those of the mods switched off for a while too");
		Equal("mine", File.ReadAllText(Path.Combine(v.GameData, "mine.txt")), "the player's own file");
		Check(File.Exists(Path.Combine(v.GameData, "textures", "Made Here", "tree 1.nif")), "the output stands in the game folder");
		Check(File.ReadAllBytes(Path.Combine(v.GameData, "Old.esp")).SequenceEqual(File.ReadAllBytes(Path.Combine(f.Mods, "Replaced", "Old.esp"))), "a deployed file a tool replaced is the mod's own again");
		Check(!log.Contains("Mod Organizer", StringComparison.Ordinal), "the log speaks of Vortex: " + string.Join(" | ", log.Split('\n').Where(l => l.Contains("Mod Organizer", StringComparison.Ordinal)).Take(5)));
		Check(!File.Exists(Path.Combine(v.Folder, "changed before the run.json")), "nothing of the run is left beside it");

		// undone: Vortex holds what it held
		Check(Runner.Undo(Journal.Load(r.Folder!)) is var undone && Journal.Load(r.Folder!).Undone, "undone: " + undone.Verdict);
		Equal(before, string.Join(" ", v.Mods.Where(m => m.On && m.Id != "Made Here").Select(m => m.Id)), "the mods on");
		Equal("", string.Join(", ", v.ChangedOnDisk()), "Vortex has nothing to ask about its mods at its next start");
		Check(!v.Mods.Exists(m => m.Id == "Made Here"), "the mod the run made is out of its list");
		Equal("BaseMod.esp MasterMod.esm NeedsB.esp Old.esp OutA.esp OutB.esp", string.Join(" ", v.Plugins.Where(p => p.On).Select(p => p.Name).Order(StringComparer.Ordinal)), "the plugins on");
		Equal(0, v.Boxes.Count, "and never asked: " + string.Join(" ", v.Boxes));
	}

	// the player deploys while a tool runs: what Vortex itself puts into Data then is no work of the tool's. A tool that writes into a
	// deployed file changes the mod's own, which is said
	static void T_VortexsOwnFilesInDataAreLeftAlone()
	{
		using var f = new FakeMo2();
		using var v = new FakeVortex(f);
		var vortex = Mo2Instance.Load(v.Exe, v.DataDir).Vortex!;
		vortex.Look();
		Equal(0, vortex.Collect() + vortex.WrittenInto.Count, "a tool that did nothing");
		vortex.Look();
		var made = Path.Combine(v.GameData, "meshes", "new");
		Directory.CreateDirectory(made);
		File.WriteAllText(Path.Combine(made, "__folder_managed_by_vortex"), "");
		File.WriteAllText(Path.Combine(v.GameData, "game.ini.vortex_backup"), "the player's");
		File.WriteAllText(Path.Combine(made, "a.nif"), "the tool's");
		File.AppendAllText(Path.Combine(v.GameData, "BaseMod.esp"), "more");
		Equal(1, vortex.Collect(), "only the tool's file");
		Equal("the player's", File.ReadAllText(Path.Combine(v.GameData, "game.ini.vortex_backup")), "the file Vortex set aside is there for it to put back");
		Check(File.Exists(Path.Combine(made, "__folder_managed_by_vortex")), "and its mark in the folder it made");
		Equal("BaseMod.esp", string.Join(", ", vortex.WrittenInto), "the mod's file the tool wrote into");
		Equal(0, vortex.Collect() + vortex.WrittenInto.Count, "told once, not again after every step");
	}

	// a tool that is a mod is listed by its mod and started from Data, where Vortex deployed it, with the settings it finds there
	static void T_AToolThatIsAModStartsFromData()
	{
		using var f = new FakeMo2();
		using var v = new FakeVortex(f);
		var own = Path.Combine(f.Mods, "Base Mod", "Nemesis_Engine", "The engine.exe");
		Directory.CreateDirectory(Path.GetDirectoryName(own)!);
		File.WriteAllText(own, "");
		// the player added it to Vortex's dashboard from the game folder, where it stands deployed
		var there = Path.Combine(v.GameData, "Nemesis_Engine", "The engine.exe");
		Mo2Instance.Load(v.Exe, v.DataDir).Vortex!.Push("Test", RunLog.Null, CancellationToken.None);
		v.ToolAt = there;
		v.Write();
		var mo2 = Mo2Instance.Load(v.Exe, v.DataDir);
		Equal(own, mo2.Executable("The tool")!.Binary, "it is listed by its mod, where its settings are");
		string Started()
		{
			var said = "";
			var control = new Mo2Control(mo2, "Test", RunLog.Null) { Launch = (line, cwd) => { said = line + " in " + cwd; throw new StepFailedException("enough"); } };
			Throws<StepFailedException>(() => control.RunExecutable("The tool", "The engine.exe", "-a", CancellationToken.None), "started");
			return said;
		}
		Equal($"\"{there}\" -a in {Path.GetDirectoryName(there)}", Started(), "and started where Vortex deployed it");
		Equal(Path.Combine(mo2.OverwriteDir, "Nemesis_Engine", "Settings.json"), PandoraStep.SettingsOf(mo2, "The tool"), "what is beside it there comes from the overwrite folder");
		// ... but a tool the player ran by hand left it in Data, in no mod: that is the one it reads
		var (byHand, cfg) = (Path.Combine(v.GameData, "Nemesis_Engine", "Settings.json"), Path.Combine(v.GameData, "Nemesis_Engine", "cfg", "settings.json"));
		Directory.CreateDirectory(Path.GetDirectoryName(cfg)!);
		File.WriteAllText(byHand, "{}");
		File.WriteAllText(cfg, "{}");
		Equal(byHand, PandoraStep.SettingsOf(mo2, "The tool"), "one the player's own start left there");
		Equal(cfg, PgPatcherStep.LiveSettings(mo2, new Profile(mo2, "Test", () => false), new StepSettings(new JsonObject { ["executable"] = "The tool" })), "PGPatcher's too");
		File.WriteAllText(Path.Combine(f.Mods, "Base Mod", "Nemesis_Engine", "in the mod.json"), "{}");
		mo2.Vortex!.Push("Test", RunLog.Null, CancellationToken.None);
		Equal(Path.Combine(mo2.OverwriteDir, "Nemesis_Engine", "in the mod.json"), mo2.Kept(@"Nemesis_Engine\in the mod.json"), "never a mod's own file");
		// one that is no mod stays where it is
		var tools = Path.Combine(f.Root, "Tools", "Pandora.exe");
		Directory.CreateDirectory(Path.GetDirectoryName(tools)!);
		File.WriteAllText(tools, "");
		v.ToolAt = tools;
		v.Write();
		mo2 = Mo2Instance.Load(v.Exe, v.DataDir);
		Equal($"\"{tools}\" -a in {Path.GetDirectoryName(tools)}", Started(), "a tool outside the mods");
		Equal(Path.Combine(f.Root, "Tools", "Settings.json"), PandoraStep.SettingsOf(mo2, "The tool"), "and its settings beside it");
	}

	// SKSE and its like: Vortex deploys them beside the game's program, their files under Data included, and keeps a record of its own there.
	// Such a file is that mod's like any other
	static void T_AFileOfSkseInDataIsItsMods()
	{
		using var f = new FakeMo2();
		using var v = new FakeVortex(f);
		var own = Path.Combine(f.Mods, "Base Mod", "Data", "Scripts", "Actor.pex");
		var there = Path.Combine(v.GameData, "Scripts", "Actor.pex");
		foreach (var p in new[] { own, there }) {
			Directory.CreateDirectory(Path.GetDirectoryName(p)!);
		}
		File.WriteAllText(own, "SKSE's");
		v.Link(there, own);
		File.WriteAllText(Path.Combine(f.Game, "vortex.deployment.dinput.json"), new JsonObject { ["files"] = new JsonArray(
			new JsonObject { ["relPath"] = @"Data\Scripts\Actor.pex", ["source"] = "Base Mod", ["target"] = "", ["time"] = new DateTimeOffset(File.GetLastWriteTimeUtc(own)).ToUnixTimeMilliseconds() },
			new JsonObject { ["relPath"] = "skse64_loader.exe", ["source"] = "Base Mod", ["target"] = "" }) }.ToJsonString());
		var vortex = Mo2Instance.Load(v.Exe, v.DataDir).Vortex!;
		Equal(own, vortex.Winning(@"Scripts\Actor.pex"), "whose it is");
		Equal(null, vortex.Winning("skse64_loader.exe"), "what stands beside the game is none of Data's");
		vortex.Look();
		File.Delete(there);
		File.WriteAllText(there, "a tool's");
		Equal(1, vortex.Collect(), "a tool that replaces it: the new one is collected");
		Equal("SKSE's|SKSE's|a tool's", File.ReadAllText(there) + "|" + File.ReadAllText(own) + "|" + File.ReadAllText(Path.Combine(vortex.Overwrite, "Scripts", "Actor.pex")), "and SKSE's own is back in its place");
	}

	// a tool that runs as administrator only: the check says it before a run, a start that meets one says it too, and this program's own start as
	// administrator is noted with Vortex as with Mod Organizer
	static void T_AToolThatRunsAsAdministratorOnlyIsSaid()
	{
		using var f = new FakeMo2();
		using var v = new FakeVortex(f);
		_ = v.SetupFor(("texgen", new JsonObject()));
		File.WriteAllText(Path.Combine(f.Game, "skse64_loader.exe"), "");
		Directory.CreateDirectory(Path.Combine(f.Mods, "Base Mod", "SKSE", "Plugins"));
		File.WriteAllText(Path.Combine(f.Mods, "Base Mod", "SKSE", "Plugins", "devbench.dll"), "");
		var game = Path.Combine(f.Game, "SkyrimSE.exe");
		var (self, flagged) = (SystemChecks.SelfAdmin, SystemChecks.AdminFlagged);
		try {
			foreach (var vortex in new[] { true, false }) {
				var mo2 = vortex ? Mo2Instance.Load(v.Exe, v.DataDir) : Mo2Instance.Load(f.Exe, f.Instance);
				var entry = mo2.Executables.First(e => File.Exists(e.Binary));
				CheckContext Context() => new() { Setup = Setup.Load(f.SetupFile), Mo2 = mo2, Profile = new Profile(mo2, "Test", () => false) };
				List<Issue> Found() => [.. StepKit.CheckExecutable(Context(), "texgen", entry.Title)];
				// a step that starts the game: its starter, and the game's own program behind it
				List<string> Held(string a_launcher) => [.. StepRegistry.For("playsave")!.Check(Context(), new StepSettings(new JsonObject { ["launch_executable"] = a_launcher })).Where(i => i.Blocking).Select(i => i.Text)];
				(SystemChecks.SelfAdmin, SystemChecks.AdminFlagged) = (() => false, exe => Files.SamePath(exe, game));
				Equal(SystemChecks.AdminOnly(game), string.Join(" | ", Held("SKSE")), $"{vortex}: the game's own program, which the starter starts");
				SystemChecks.SelfAdmin = () => true;
				Equal("", string.Join(" | ", Held("SKSE")), $"{vortex}: started as administrator too, nothing holds it back");
				(SystemChecks.SelfAdmin, SystemChecks.AdminFlagged) = (() => false, _ => false);
				Equal(0, Found().Count, $"{vortex}: nothing to say of {entry.Binary}");
				SystemChecks.AdminFlagged = exe => Files.SamePath(exe, entry.Binary);
				Check(Found() is [{ Blocking: true } i] && i.Text == SystemChecks.AdminOnly(entry.Binary) && RunnerErrors.Find(i.Text)?.Code == "TR-210", $"{vortex}: " + string.Join(" | ", Found().Select(x => x.Text)));
				SystemChecks.SelfAdmin = () => true;
				Equal(0, Found().Count, $"{vortex}: started as administrator too, it can start it");
				var notes = SystemChecks.Run(mo2, new Profile(mo2, "Test", () => false), []);
				Equal(1, notes.Count(i => i.Text.Contains("was started as administrator", StringComparison.Ordinal)), $"{vortex}: and that is noted: " + string.Join(" | ", notes.Select(x => x.Text)));
			}
		} finally {
			(SystemChecks.SelfAdmin, SystemChecks.AdminFlagged) = (self, flagged);
		}
		Equal(SystemChecks.AdminOnly("xEdit.exe"), HiddenDesktop.NotStarted("\"C:\\My tools\\xEdit.exe\" -sse", 740).Message, "a start Windows refuses for it");
		Equal("Windows could not start C:\\x.exe -a (error 2)", HiddenDesktop.NotStarted("C:\\x.exe -a", 2).Message, "any other reason by its number");
	}

	// a question of Vortex's own is told to the player and waited out, a Stop ends that wait, and so does a Vortex that was closed
	static void T_VortexsOwnQuestionIsWaitedFor()
	{
		using var f = new FakeMo2();
		using var v = new FakeVortex(f);
		var mo2 = Mo2Instance.Load(v.Exe, v.DataDir);
		var told = new List<string>();
		mo2.Vortex!.WaitsForPlayer = told.Add;
		var (deploy, closed, open) = (Vortex.DeployWait, Vortex.ClosedWait, Vortex.OpenProbe);
		// (the question stands longer than an answer is waited for; both long enough for a PC that works at its limit)
		(Vortex.DeployWait, Vortex.ClosedWait) = (TimeSpan.FromSeconds(20), TimeSpan.FromMilliseconds(100));
		try {
			v.Question = "External Changes";
			using (new Timer(_ => v.Question = "", null, 25000, Timeout.Infinite)) {
				mo2.Vortex.Push("Test", RunLog.Null, CancellationToken.None);
			}
			Check(told.Count == 2 && told[0].Contains("\"External Changes\"", StringComparison.Ordinal) && told[1] == "", "the player is told what Vortex asks, and when it is over: " + string.Join(" | ", told));
			// Stop ends the wait
			v.Question = "External Changes";
			using (var stop = new CancellationTokenSource(2500)) {
				Throws<OperationCanceledException>(() => mo2.Vortex.Push("Test", RunLog.Null, stop.Token), "Stop while Vortex asks");
			}
			// closed in the middle of it: said at once, not after the whole wait
			Vortex.DeployWait = TimeSpan.FromMinutes(5);
			Vortex.OpenProbe = () => false;
			var sw = Stopwatch.StartNew();
			var why = Thrown<StepFailedException>(() => mo2.Vortex.Push("Test", RunLog.Null, CancellationToken.None), "Vortex closed").Message;
			Check(sw.Elapsed < TimeSpan.FromSeconds(20) && why.Contains("Vortex was closed", StringComparison.Ordinal) && RunnerErrors.Find(why)?.Code == "TR-455", $"{sw.Elapsed.TotalSeconds:0} s: {why}");
		} finally {
			v.Question = "";
			(Vortex.DeployWait, Vortex.ClosedWait, Vortex.OpenProbe) = (deploy, closed, open);
		}
	}

	// a deploy Vortex refuses, and an answer that never comes: the step ends with the words, all put back
	static void T_VortexRefusingStopsTheStep()
	{
		using var f = new FakeMo2();
		using var v = new FakeVortex(f);
		_ = v.SetupFor(("landscapefixer", new JsonObject { ["output_mod"] = "Output A" }));
		var before = v.OnNow;
		StepRegistry.Replace(new FakeStep("landscapefixer", (ctx, s) => {
			StepKit.ParkMod(ctx, "landscapefixer", "Output A");
			lock (v.Asked) {
				v.Refuses = "deploy";
			}
			try {
				ctx.Control.Start(ctx.Cancel);
			} finally {
				lock (v.Asked) {
					v.Refuses = "";
				}
			}
		}));
		var r = Runner.Run(new RunRequest(f.SetupFile, f.Data));
		Equal(RunState.Failed, r.State, r.Verdict);
		var j = Journal.Load(r.Folder!);
		var why = j.Steps[0].Note ?? "";
		Check((r.Verdict + why).Contains("Vortex refused", StringComparison.Ordinal), "its words: " + r.Verdict + " | " + why);
		Check(!j.NeedsRestore, "nothing left to put back");
		Equal(before, v.OnNow, "Vortex holds what it held");
		Check(File.Exists(Path.Combine(f.Mods, "Output A", "OutA.esp")) && File.Exists(Path.Combine(v.GameData, "OutA.esp")), "and the output stands as before, deployed");
		Equal(0, v.Boxes.Count, "it never had to ask: " + string.Join(" ", v.Boxes));
		// no answer in time
		var wait = Vortex.AnswerWait;
		Vortex.AnswerWait = TimeSpan.FromMilliseconds(300);
		try {
			var mo2 = Mo2Instance.Load(v.Exe, v.DataDir);
			v.Dispose();
			new Profile(mo2, "Test", () => false).SetMods([], ["Replaced"], RunLog.Null);
			Equal("TR-455", RunnerErrors.Find(Thrown<StepFailedException>(() => mo2.Vortex!.Push("Test", RunLog.Null, CancellationToken.None), "no answer").Message)?.Code, "an answer that never comes ends the wait");
		} finally {
			Vortex.AnswerWait = wait;
		}
		Check(!Directory.GetFiles(v.Folder, "ask *.txt").Any(), "a question nobody answered is taken back");
	}

	// Vortex refuses during the put-back too: the next one still takes the output nothing was built into out of both lists
	static void T_ASecondPutBackTakesTheEmptyOutputOut()
	{
		using var f = new FakeMo2();
		using var v = new FakeVortex(f);
		_ = v.SetupFor(("landscapefixer", new JsonObject { ["output_mod"] = "Made Here" }));
		StepRegistry.Replace(new FakeStep("landscapefixer", (ctx, s) => {
			StepKit.EnsureOutput(ctx, "Made Here");
			ctx.Control.Start(ctx.Cancel);
			lock (v.Asked) {
				v.Refuses = "deploy";
			}
			throw new StepFailedException("nothing came of it");
		}));
		var r = Runner.Run(new RunRequest(f.SetupFile, f.Data));
		Check(Journal.Load(r.Folder!).NeedsRestore, "(the first put-back could not end: " + r.Verdict + ")");
		lock (v.Asked) {
			v.Refuses = "";
		}
		Equal(RunState.Restored, Runner.Restore(Journal.Load(r.Folder!)).State, "the second one does");
		Check(!v.List("modlist.txt").Contains("Made Here", StringComparison.Ordinal), "out of the mod list: " + v.List("modlist.txt"));
		Equal("", string.Join(", ", v.ChangedOnDisk()), "and out of Vortex's");
	}

	// the player picks another game or profile in Vortex while a tool works: the run ends in words, the put-back stays on offer and works
	// once Vortex is back on it
	static void T_TheRunsProfileLeftMeanwhileIsSaid()
	{
		foreach (var game in new[] { true, false }) {
			using var f = new FakeMo2();
			using var v = new FakeVortex(f);
			_ = v.SetupFor(("landscapefixer", new JsonObject { ["output_mod"] = "Made Here" }));
			var before = v.OnNow;
			StepRegistry.Replace(new FakeStep("landscapefixer", (ctx, s) => {
				StepKit.EnsureOutput(ctx, "Made Here");
				ctx.Control.Start(ctx.Cancel);
				(v.Game, v.Active) = game ? ("fallout4", v.Active) : (v.Game, "Another");
				v.Write();
				StepKit.CloseTool(ctx, "no such tool.exe");
				ctx.Control.Start(ctx.Cancel);
			}));
			var r = Runner.Run(new RunRequest(f.SetupFile, f.Data));
			var j = Journal.Load(r.Folder!);
			Check(r.State == RunState.Failed && j.NeedsRestore && r.Verdict.Contains("Vortex", StringComparison.Ordinal) && Explain.For("", r.Verdict) != null, $"{game}: said, with advice, and still on offer: {r.State} {j.NeedsRestore} {r.Verdict}");
			(v.Game, v.Active) = ("skyrimse", "Test");
			v.Write();
			Equal(RunState.Restored, Runner.Restore(Journal.Load(r.Folder!)).State, "put back once Vortex is on it again");
			Equal(before, v.OnNow, "as it was");
			Equal("", string.Join(", ", v.ChangedOnDisk()), "and nothing left over");
		}
	}

	// each profile of Vortex's keeps its own record of how both stood, and a run of one never reaches into another
	static void T_VortexProfilesAreKeptApart()
	{
		using var f = new FakeMo2();
		using var v = new FakeVortex(f);
		void Is(string a_mod, bool a_on) => v.Mods[v.Mods.FindIndex(m => m.Id == a_mod)] = (a_mod, a_on);
		_ = Mo2Instance.Load(v.Exe, v.DataDir);
		v.Active = "Second";
		Is("Replaced", false);
		v.Write();
		_ = Mo2Instance.Load(v.Exe, v.DataDir);
		v.Active = "Test";
		Is("Replaced", true);
		v.Write();
		_ = Mo2Instance.Load(v.Exe, v.DataDir);
		v.Active = "Second";
		v.Write();
		var mo2 = Mo2Instance.Load(v.Exe, v.DataDir);
		Check(File.ReadAllText(Path.Combine(v.Folder, "profiles", "Second", "modlist.txt")).Contains("+Replaced", StringComparison.Ordinal), "a mod switched on in the second profile is on here");
		Check(Thrown<StepFailedException>(() => mo2.Vortex!.Push("Test", RunLog.Null, CancellationToken.None), "the other profile").Message.Contains("switch to it", StringComparison.Ordinal), "a run of one never writes into another");
	}

	// Vortex shared by all users of the PC keeps its data, and its extensions, in ProgramData
	static void T_TheVortexInUseIsFound()
	{
		using var f = new FakeMo2();
		var (own, shared) = (Path.Combine(f.Root, "own"), Path.Combine(f.Root, "shared"));
		Equal(own, Vortex.InUse([own, shared]), "neither there: this user's");
		foreach (var (dir, days) in new[] { (own, 9), (shared, 1) }) {
			Directory.CreateDirectory(Path.Combine(dir, "state.v2"));
			File.WriteAllText(Path.Combine(dir, "state.v2", "000005.log"), "x");
			File.SetLastWriteTimeUtc(Path.Combine(dir, "state.v2", "000005.log"), DateTime.UtcNow.AddDays(-days));
		}
		Equal(shared, Vortex.InUse([own, shared]), "the shared one, written last");
		File.SetLastWriteTimeUtc(Path.Combine(own, "state.v2", "000005.log"), DateTime.UtcNow);
		Equal(own, Vortex.InUse([own, shared]), "set back to this user's own");
	}

	// Vortex on another game, or its record cut off: a start, a put-back and an undo say so, and none ends in an error of its own
	static void T_VortexOnAnotherGameIsSaidInWords()
	{
		using var f = new FakeMo2();
		using var v = new FakeVortex(f);
		_ = v.SetupFor(("landscapefixer", new JsonObject { ["output_mod"] = "Output A" }));
		StepRegistry.Replace(new FakeStep("landscapefixer", (ctx, s) => {
			StepKit.ParkMod(ctx, "landscapefixer", "Output A");
			StepKit.EnsureOutput(ctx, "Output A");
			FakeMo2.Plugin(Path.Combine(ctx.Mo2.ModDir("Output A"), "OutA.esp"), false);
			ctx.SetAfter("Output A");
		}));
		var r = Runner.Run(new RunRequest(f.SetupFile, f.Data));
		Equal(RunState.Finished, r.State, r.Verdict);
		File.WriteAllText(Path.Combine(v.Folder, "state.json"), "{\"game\":\"fallout4\"}");
		foreach (var (what, o) in new[] { ("an undo", Runner.Undo(Journal.Load(r.Folder!))), ("a put-back", Runner.Restore(Journal.Load(r.Folder!))), ("a start", Runner.Run(new RunRequest(f.SetupFile, f.Data))) }) {
			Check(o.State != RunState.Finished && o.State != RunState.Restored && o.Verdict.Contains("Vortex manages no", StringComparison.Ordinal), what + ": " + o.Verdict);
		}
		v.Write();
		var vortex = Mo2Instance.Load(v.Exe, v.DataDir).Vortex!;
		File.WriteAllText(Path.Combine(v.GameData, "vortex.deployment.json"), "{\"files\":[{");
		Equal("TR-454", RunnerErrors.Find(Thrown<InvalidDataException>(() => vortex.Check("Test", []).ToList(), "a cut-off record").Message)?.Code, "its record of the deploy");
	}

	// a deployed file that is read-only or held by another program, and a crash between a start and its end
	static void T_VortexFilesSurviveACrash()
	{
		using var f = new FakeMo2();
		using var v = new FakeVortex(f);
		var vortex = Mo2Instance.Load(v.Exe, v.DataDir).Vortex!;
		vortex.Pull("Test");
		// the mod's file is replaced by another one, and the deployed copy is read-only
		var (own, there) = (Path.Combine(f.Mods, "Replaced", "Old.esp"), Path.Combine(v.GameData, "Old.esp"));
		File.Move(own, own + ".was");
		FakeMo2.Plugin(own, false, "MasterMod.esm");
		File.SetAttributes(there, FileAttributes.ReadOnly);
		using (new FileStream(Path.Combine(v.GameData, "BaseMod.esp"), FileMode.Open, FileAccess.Read, FileShare.Delete)) {
			using var held = new FileStream(Path.Combine(f.Mods, "Master Mod", "MasterMod.esm"), FileMode.Open, FileAccess.ReadWrite, FileShare.None);
			// (looked at only: a deploy of the stand-in's needs its files)
			vortex.Ended();
			vortex.Pull("Test");
		}
		File.Delete(Path.Combine(v.Folder, "changed before the run.json"));
		File.WriteAllText(Path.Combine(v.Folder, "changed before the run.json"), "[]");
		vortex.Push("Test", RunLog.Null, CancellationToken.None);
		Equal(0, v.Boxes.Count, "a read-only file is brought level: " + string.Join(" ", v.Boxes));
		Check(File.ReadAllBytes(own).SequenceEqual(File.ReadAllBytes(there)), "by the mod's own copy");
		// the overwrite holds a newer copy of a deployed file, given to a start; the program is gone before the start's end
		Directory.CreateDirectory(vortex.Overwrite);
		File.WriteAllText(Path.Combine(vortex.Overwrite, "BaseMod.esp"), "newer");
		vortex.Look();
		Equal("newer", File.ReadAllText(Path.Combine(v.GameData, "BaseMod.esp")), "the overwrite wins for the start");
		File.WriteAllText(Path.Combine(v.GameData, "half made.nif"), "x");
		vortex = Mo2Instance.Load(v.Exe, v.DataDir).Vortex!;
		vortex.Collect();
		Equal("newer", File.ReadAllText(Path.Combine(vortex.Overwrite, "BaseMod.esp")), "after a crash the given file is back");
		Check(!File.Exists(Path.Combine(v.GameData, "half made.nif")) && File.Exists(Path.Combine(vortex.Overwrite, "half made.nif")), "and what the tool wrote is collected");
		vortex.Push("Test", RunLog.Null, CancellationToken.None);
		Equal(0, v.Boxes.Count, "nothing for Vortex to ask");
	}

	// the PC goes down while a tool writes into Data: put back, neither its half-made files nor its new output stay in the game
	static void T_ACutOffRunLeavesNothingInVortex()
	{
		using var f = new FakeMo2();
		using var v = new FakeVortex(f);
		File.WriteAllText(Path.Combine(v.GameData, "mine.txt"), "mine");
		var built = Path.Combine(f.Mods, "Built Before");
		Directory.CreateDirectory(built);
		v.Mods.Add(("Built Before", false));
		v.Write();
		var (before, inData) = (v.OnNow, InData(v));
		v.SetupFor(("landscapefixer", new JsonObject { ["output_mod"] = "Made Here" }));
		StepRegistry.Replace(new FakeStep("landscapefixer", (ctx, s) => {
			StepKit.EnsureOutput(ctx, "Made Here");
			using (var p = ctx.Control.RunExecutable("The tool", Path.GetFileName(v.Tool), $"generate --output \"{Path.Combine(v.GameData, "textures", "cut")}\"", ctx.Cancel)) {
				p.WaitForExit();
			}
			File.WriteAllText(Path.Combine(v.GameData, "half made.nif"), "x");
			// (an output the run had finished: the put-back switches it on, and takes Vortex's list anew for it)
			FakeMo2.Plugin(Path.Combine(built, "Before.esp"), false);
			ctx.Journal.Built.Add("Built Before");
			ctx.Journal.Pid = 999999;
			ctx.Journal.Save();
			throw new CrashForTest();
		}));
		try {
			RunUntilCrash(f);
		} catch (CrashForTest) {
		}
		var j = Journal.Interrupted(Runner.RunsDir(f.Data))!;
		Check(v.Mods.Exists(m => m.Id == "Made Here"), "(Vortex holds the new output)");
		Equal(RunState.Restored, Runner.Restore(j).State, "put back");
		Equal(inData.Replace(" MasterMod", " Before.esp MasterMod"), InData(v), "the game's Data folder is as it was");
		Equal("half made.nif", string.Join(" ", Files.Under(Path.Combine(j.BackupDir, "unfinished", "overwrite")).Select(x => x.Name).Where(n => n == "half made.nif")), "what was half made is in the backup");
		Equal(before + " Built Before", v.OnNow, "the mods on");
		Check(!v.Mods.Exists(m => m.Id == "Made Here"), "the output nothing was built into is out of Vortex's list");
		Equal("", string.Join(", ", v.ChangedOnDisk()), "Vortex has nothing to ask about its mods at its next start");
		static string InData(FakeVortex a_v) => string.Join(" ", Files.Under(a_v.GameData).Select(x => Path.GetRelativePath(a_v.GameData, x.FullName)).Order(StringComparer.Ordinal));
	}

	// the overwrite wins over a mod's file for a start, never over one the player put into Data
	static void T_AStartNeverReplacesAPlayersLooseFile()
	{
		using var f = new FakeMo2();
		using var v = new FakeVortex(f);
		var vortex = Mo2Instance.Load(v.Exe, v.DataDir).Vortex!;
		var (mine, edited) = (Path.Combine(v.GameData, "mine.ini"), Path.Combine(v.GameData, "BaseMod.esp"));
		File.WriteAllText(mine, "the player's");
		File.Delete(edited);
		File.WriteAllText(edited, "edited in Data");
		Directory.CreateDirectory(vortex.Overwrite);
		Directory.CreateDirectory(Path.Combine(vortex.Overwrite, "a tool's", "deeper"));
		foreach (var n in new[] { "mine.ini", "BaseMod.esp", "OutA.esp", @"a tool's\deeper\x.txt" }) {
			File.WriteAllText(Path.Combine(vortex.Overwrite, n), "a tool's");
		}
		vortex.Look();
		Equal("a tool's", File.ReadAllText(Path.Combine(v.GameData, "a tool's", "deeper", "x.txt")), "a file with folders of its own");
		Equal("the player's", File.ReadAllText(mine), "a file no mod holds, for the start");
		Equal("a tool's", File.ReadAllText(Path.Combine(v.GameData, "OutA.esp")), "a mod's file gives way");
		vortex.Collect();
		Equal("the player's", File.ReadAllText(mine), "and after it");
		Equal("edited in Data", File.ReadAllText(edited), "a deployed file the player changed stays Vortex's question");
		Check(File.ReadAllBytes(Path.Combine(v.GameData, "OutA.esp")).SequenceEqual(File.ReadAllBytes(Path.Combine(f.Mods, "Output A", "OutA.esp"))), "the mod's own is back");
		Equal(4, Files.Under(vortex.Overwrite).Count(x => File.ReadAllText(x.FullName) == "a tool's"), "the overwrite holds what it held");
		Check(!Directory.Exists(Path.Combine(v.GameData, "a tool's")), "and the folders made in Data for it are gone with it");
	}

	// a tool Vortex starts from a new folder, one told a single folder, one started by a small command file, another game
	static void T_VortexToolsAreFoundAndStarted()
	{
		using var f = new FakeMo2();
		using var v = new FakeVortex(f);
		_ = v.SetupFor(("treelodgen", new JsonObject()));
		var newer = Path.Combine(f.Root, "New folder", Path.GetFileName(v.Tool));
		Directory.CreateDirectory(Path.GetDirectoryName(newer)!);
		File.WriteAllText(newer, "");
		_ = Mo2Instance.Load(v.Exe, v.DataDir);
		v.ToolAt = newer;
		v.Write();
		var mo2 = Mo2Instance.Load(v.Exe, v.DataDir);
		var entry = mo2.Executable("The tool")!;
		Check(Files.SamePath(newer, entry.Binary) && mo2.Executables.Count(e => e.Title == "The tool") == 1 && Files.SamePath(Path.GetDirectoryName(newer)!, entry.WorkingDirectory), "a tool's new place is taken over: " + entry.Binary);
		// two of one name on the dashboard: the first is the tool at every look, never the one and then the other
		v.More.Add(("the tool", v.Tool));
		v.Write();
		for (var i = 0; i < 3; ++i) {
			Equal(newer, Mo2Instance.Load(v.Exe, v.DataDir).Executable("The tool")!.Binary, "look " + i);
		}
		v.More.Clear();
		v.Write();
		// a program is started with this one's own surroundings, never through Windows' management service
		var said = Path.Combine(f.Root, "surroundings.txt");
		Environment.SetEnvironmentVariable("ToolRunnerTestWord", "heard");
		try {
			var pid = HiddenDesktop.StartBeside($"\"{Path.Combine(Environment.SystemDirectory, "cmd.exe")}\" /c echo %ToolRunnerTestWord%> \"{said}\"", f.Root);
			for (var sw = Stopwatch.StartNew(); sw.Elapsed < TimeSpan.FromSeconds(10) && Procs.StartTime(pid) != null;) {
				Thread.Sleep(50);
			}
			Equal("heard", File.ReadAllText(said).Trim(), "what this program was given");
		} finally {
			Environment.SetEnvironmentVariable("ToolRunnerTestWord", null);
		}
		// TreeLODGen and AnvilLOD: told the game's Data folder and plugin list, the mods of the step deployed there before they start
		f.Mod("LOD Output");
		v.Mods.Add(("LOD Output", false));
		v.Write();
		var settings = new JsonObject { ["exe"] = v.Tool, ["output_mod"] = "LOD Output", ["enable_during"] = new JsonArray("Needs B") };
		Equal(0, new TreeLodGenStep().Check(new CheckContext { Setup = Setup.Load(f.SetupFile), Mo2 = mo2, Profile = new Profile(mo2, "Test", () => false) }, new StepSettings(settings)).Count(i => i.Blocking), "TreeLODGen is not refused");
		var ctx = StepContext(f, "treelodgen");
		try {
			lock (v.Asked) {
				v.Asked.Clear();
			}
			new TreeLodGenStep().Run(ctx, new StepSettings(settings));
			var told = File.ReadAllText(Path.Combine(f.Mods, "LOD Output", "told.txt")).Split('|');
			Equal($"--data|{v.GameData}|--output|{Path.Combine(f.Mods, "LOD Output")}|--no-pause|--plugins|{v.PluginsTxt}", string.Join("|", told[..7]), "TreeLODGen is told");
			Check(v.Asked.Contains("deploy"), "the game folder was deployed for it");
			new AnvilLodStep().Run(ctx, new StepSettings(new JsonObject { ["exe"] = v.Tool, ["output_mod"] = "LOD Output", ["dyndolod"] = f.Root, ["min_files"] = 1 }));
			told = File.ReadAllText(Path.Combine(f.Mods, "LOD Output", "told.txt")).Split('|');
			Equal($"generate|--data|{v.GameData}|--plugins|{v.PluginsTxt}|--dyndolod", string.Join("|", told[..6]), "AnvilLOD is told");
			// a program behind a command file, done before it was seen
			var keep = Mo2Control.QuickToolSettle;
			Mo2Control.QuickToolSettle = TimeSpan.FromSeconds(1);
			try {
				Equal(null, ctx.Control.RunInside(Path.Combine(Environment.SystemDirectory, "cmd.exe"), "/c exit 1", "no such tool.exe", CancellationToken.None), "never seen: no process, and no wait of a minute");
			} finally {
				Mo2Control.QuickToolSettle = keep;
			}
		} finally {
			ctx.Log.Dispose();
			ctx.Control.ReleaseOwned();
		}
		File.WriteAllText(Path.Combine(v.Folder, "state.json"), "{\"game\":\"fallout4\"}");
		Equal("TR-454", RunnerErrors.Find(Thrown<InvalidDataException>(() => Mo2Instance.Load(v.Exe, v.DataDir), "another game").Message)?.Code, "another game stops it before anything is changed");
	}

	// a plugin the player edited in Data, while a record of an earlier start still stood there, is never lost
	static void T_APlayersEditOfADeployedFileIsSetAside()
	{
		using var f = new FakeMo2();
		using var v = new FakeVortex(f);
		var vortex = Mo2Instance.Load(v.Exe, v.DataDir).Vortex!;
		vortex.Pull("Test");
		// (as an editor saves: a new file in the old one's place)
		var there = Path.Combine(v.GameData, "BaseMod.esp");
		File.Delete(there);
		File.WriteAllText(there, "hours of work");
		File.SetLastWriteTimeUtc(there, DateTime.UtcNow.AddMinutes(1));
		vortex.Push("Test", RunLog.Null, CancellationToken.None);
		Equal(0, v.Boxes.Count, "Vortex never had to ask: " + string.Join(" ", v.Boxes));
		Check(File.ReadAllBytes(there).SequenceEqual(File.ReadAllBytes(Path.Combine(f.Mods, "Base Mod", "BaseMod.esp"))), "the mod's own file is deployed");
		Equal("hours of work", File.ReadAllText(Path.Combine(v.Folder, "set aside", "BaseMod.esp")), "the edited one is kept");
		// (a file copied into Data keeps the date it had, which can be older than the deploy)
		File.Delete(there);
		File.WriteAllText(there, "an older version");
		File.SetLastWriteTimeUtc(there, new DateTime(2020, 1, 2, 3, 4, 5, DateTimeKind.Utc));
		vortex.Push("Test", RunLog.Null, CancellationToken.None);
		Equal("an older version", File.ReadAllText(Path.Combine(v.Folder, "set aside", "BaseMod (2).esp")), "and so is one older than the deploy");
		// (a mod built anew leaves the old deployed file in Data, as it was deployed: nothing of the player's)
		var own = Path.Combine(f.Mods, "Base Mod", "BaseMod.esp");
		var built = File.ReadAllBytes(own);
		File.Delete(own);
		File.WriteAllBytes(own, [.. built, 0]);
		vortex.Push("Test", RunLog.Null, CancellationToken.None);
		Equal(built.Length + 1, File.ReadAllBytes(there).Length, "the mod's new file is deployed");
		Equal(2, Files.Under(Path.Combine(v.Folder, "set aside")).Count(), "and the old deployed one is not kept");
		Equal(0, v.Boxes.Count, "nothing for Vortex to ask in all of it");
	}

	// a tool set up in its own window: an earlier step's output is on while it is open, and Vortex holds what it held after it
	static void T_VortexIsLevelAfterAToolsSetUp()
	{
		using var f = new FakeMo2();
		using var v = new FakeVortex(f);
		f.Mod("LOD Output");
		File.WriteAllText(Path.Combine(f.Mods, "LOD Output", "lod.nif"), "x");
		v.Mods.Add(("LOD Output", false));
		v.ToolArgs = $"generate --output \"{Path.Combine(v.GameData, "made")}\"";
		v.Write();
		var before = v.OnNow;
		var setup = v.SetupFor(("treelodgen", new JsonObject { ["exe"] = v.Tool, ["output_mod"] = "LOD Output" }),
			("dyndolod", new JsonObject { ["executable"] = "The tool", ["image"] = Path.GetFileName(v.Tool), ["output_mod"] = "Output A", ["output_dir"] = Path.Combine(f.Root, "DynDOLOD_Output") }));
		using var log = new RunLog(Directory.CreateDirectory(Path.Combine(f.Root, "log")).FullName);
		try {
			_ = ToolSettings.Learn(setup, "dyndolod", log, CancellationToken.None);
		} catch (StepFailedException) {
			// (this stand-in saves no settings)
		}
		lock (v.Asked) {
			Check(v.Asked.Contains("mod 1 LOD Output"), "on while the tool was open: " + string.Join(" | ", v.Asked));
		}
		Equal(before, v.OnNow, "off again in Vortex");
		Check(File.Exists(Path.Combine(v.GameData, "made", "told.txt")) && !File.Exists(Path.Combine(v.GameData, "lod.nif")), "the game folder as the tool left it, the output out of it");
		Check(!File.Exists(Path.Combine(v.Folder, "changed before the run.json")), "nothing of it is left beside the lists");
		Equal(0, v.Boxes.Count, "nothing for Vortex to ask: " + string.Join(" ", v.Boxes));
	}

	// FasterNGIO as its command line works (apps/FasterNGIO/CommandLine.cpp): the later of two options counts, and with no Mod Organizer
	// around it the game and the output folder must be named
	static int FakeNgioByItself(string[] a_args)
	{
		string? Of(string a_name) => Array.LastIndexOf(a_args, a_name) is >= 0 and var i ? a_args[i + 1] : null;
		if (Of("--data") is not { } data || Of("--out") is not { } to) {
			Console.Error.WriteLine((Of("--data") == null ? "--data" : "--out") + " is required (or run FasterNGIO from Mod Organizer 2)");
			return 1;
		}
		var on = File.ReadLines(Of("--plugins") ?? throw new InvalidOperationException("no plugin list")).Count(l => l.StartsWith('*') && File.Exists(Path.Combine(data, l[1..])));
		Directory.CreateDirectory(to);
		for (var i = 0; i < 120; ++i) {
			File.WriteAllText(Path.Combine(to, $"Tamriel x{i}y1.cgid"), $"{on} plugins");
		}
		Console.WriteLine("done");
		return 0;
	}

	// a player who has used Nemesis on Vortex has its files in Data, in no mod: its ticked patches are read there, its new files
	// all go into the output mod, and the old ones come back with the undo
	static void T_NemesisFindsWhatItLeftInDataOnVortex()
	{
		using var f = new FakeMo2();
		using var v = new FakeVortex(f);
		var (engine, behaviors) = (Path.Combine(v.GameData, "Nemesis_Engine"), Path.Combine(v.GameData, "meshes", "actors", "character", "behaviors"));
		foreach (var (file, text) in new[] { (Path.Combine(engine, "cache", "mod settings"), "tkuc\r\nzcbe\r\n"), (Path.Combine(engine, "cache", "order list"), "zcbe\r\ntkuc\r\n"),
			         (Path.Combine(engine, "PatchLog.txt"), "an older run"), (Path.Combine(behaviors, "0_master.hkx"), "old") }) {
			Directory.CreateDirectory(Path.GetDirectoryName(file)!);
			File.WriteAllText(file, text);
			File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddDays(-3));
		}
		using var stage = new ToolStage("Nemesis Unlimited Behavior Engine.exe");
		File.WriteAllLines(Path.Combine(stage.Folder, "stand-in.txt"), ["overwrite " + v.GameData]);
		v.ToolAt = stage.Exe;
		v.Write();
		v.SetupFor(("nemesis", new JsonObject { ["output_mod"] = "Made Here", ["executable"] = "The tool", ["image"] = Path.GetFileName(stage.Exe) }));
		var r = Runner.Run(new RunRequest(f.SetupFile, f.Data));
		Equal(RunState.Finished, r.State, r.Verdict);
		Equal("update,launch", string.Join(",", File.ReadAllLines(Path.Combine(stage.Folder, "did.txt"))), "both of its buttons, in their order");
		var made = Path.Combine(f.Mods, "Made Here", "meshes", "actors", "character", "behaviors");
		Equal("0_master.hkx built", string.Join(", ", Files.Under(made).Select(x => x.Name + " " + File.ReadAllText(x.FullName))), "its file in the output mod");
		Equal("built", File.ReadAllText(Path.Combine(behaviors, "0_master.hkx")), "the game reads the new one");
		Check(Runner.Undo(Journal.Load(r.Folder!)) is var undone && Journal.Load(r.Folder!).Undone, "undone: " + undone.Verdict);
		Equal("0_master.hkx old", string.Join(", ", Files.Under(behaviors).Select(x => x.Name + " " + File.ReadAllText(x.FullName))), "what stood in Data before is there again");
	}

	static void T_FasterNgioIsToldTheGameOnVortex()
	{
		// (a folder of plain letters: Wine's command line reads no others from a command file. T_TheGrassWrapperReadsAnyPathAndItsOwnLastLine has them)
		using var f = new FakeMo2(a_folder: "A player's game & mods");
		using var v = new FakeVortex(f);
		v.SetupFor(("grass", new JsonObject { ["output_mod"] = "Made Here", ["fasterngio_exe"] = v.Tool }));
		var r = Runner.Run(new RunRequest(f.SetupFile, f.Data));
		Equal(RunState.Finished, r.State, r.Verdict + " | " + string.Join(" ", File.ReadLines(Path.Combine(r.Folder!, "log.txt")).Where(l => l.Contains("| ", StringComparison.Ordinal))));
		Equal("6 plugins", File.ReadAllText(Path.Combine(f.Mods, "Made Here", "Grass", "Tamriel x7y1.cgid")), "built from the plugins the game has on, into the output mod");
		Check(File.Exists(Path.Combine(v.GameData, "Grass", "Tamriel x7y1.cgid")), "and deployed");
	}

	// Landscape Fixer's kind, told to work alone: its code and its output's folder come first in the setting, its log lies beside its settings
	static int FakeLauncher(string[] a_args, string a_told)
	{
		var (code, folder) = (int.Parse(a_told[..1], System.Globalization.CultureInfo.InvariantCulture), a_told[1..]);
		Thread.Sleep(2500);
		if (code == 0) {
			var into = JsonNode.Parse(File.ReadAllText(Path.Combine(folder, "settings.json")))!["OutputLocation"]!.ToString();
			File.WriteAllText(Path.Combine(into, "mesh.nif"), "made");
			File.WriteAllText(Path.Combine(into, "LandscapeFixer.esp"), "made");
		}
		File.WriteAllText(Path.Combine(folder, "autostart.log"), $"2026-12-24T10:00:00 exit code {code}\r\n{(code == 0 ? "Done" : "No game folder")}\r\n\r\n{string.Join(' ', a_args)}");
		return code;
	}

	// one that can do its run by itself (Landscape Fixer 2.0.4 and newer) is asked to, and judged by its exit code and its log
	static void T_OnVortexALauncherThatWorksAloneIsLeftTo()
	{
		foreach (var (version, alone) in new[] { ("2.0.3.0", false), ("2.0.4.0", true), ("2.0.7.0", true), ("", false), (null, false) }) {
			Equal(alone, LandscapeFixerStep.KnowsAutostart(version), "version " + version);
		}
		foreach (var code in new[] { 0, 1, 2 }) {
			using var f = new FakeMo2();
			using var v = new FakeVortex(f);
			v.SetupFor(("landscapefixer", new JsonObject { ["executable"] = "The tool", ["output_mod"] = "Made Here", ["min_files"] = 2, ["deadline_min"] = 1 }));
			var ctx = StepContext(f, "landscapefixer");
			Environment.SetEnvironmentVariable("ToolRunnerFakeLauncher", code + f.Root);
			try {
				string? failed = null;
				try {
					new PaperLauncher(Path.Combine(f.Root, "settings.json"), true).Run(ctx, new StepSettings(ctx.Setup.StepSettings("landscapefixer")!));
				} catch (StepFailedException e) {
					failed = e.Message;
				}
				if (code == 0) {
					Check(failed == null, failed ?? "");
					Check(File.Exists(Path.Combine(f.Mods, "Made Here", "LandscapeFixer.esp")), "its output");
				} else {
					Check(failed != null && failed.Contains(code == 2 ? "did not start its run" : "stopped on an error", StringComparison.Ordinal) && failed.Contains("No game folder", StringComparison.Ordinal), "its code and its words: " + failed);
					Equal("TR-417", RunnerErrors.Find(failed!)?.Code, "and what to do about it is known");
				}
				Check(File.ReadAllText(Path.Combine(ctx.Journal.Folder, "Landscape Fixer output.txt")).Contains("--autostart", StringComparison.Ordinal), "what it said is kept with the run");
			} finally {
				Environment.SetEnvironmentVariable("ToolRunnerFakeLauncher", null);
				ctx.Log.Dispose();
			}
		}
	}

	// a mod of the player's that holds a cache keeps the folder in Data from being joined: what the game adds beside it still counts
	static void T_VortexCountsACacheBesideAModsOwn()
	{
		using var f = new FakeMo2();
		using var v = new FakeVortex(f);
		Directory.CreateDirectory(Path.Combine(f.Mods, "His Cache", "ShaderCache"));
		File.WriteAllText(Path.Combine(f.Mods, "His Cache", "ShaderCache", "old.bin"), "1");
		v.Mods.Add(("His Cache", true));
		v.Write();
		var mo2 = Mo2Instance.Load(v.Exe, v.DataDir);
		var (vortex, there) = (mo2.Vortex!, Path.Combine(v.GameData, "ShaderCache"));
		vortex.Pull("Test");
		vortex.Push("Test", RunLog.Null, CancellationToken.None);
		vortex.Look();
		Equal(0, mo2.CountWritten("ShaderCache"), "a mod's own file is none of the game's");
		File.WriteAllText(Path.Combine(there, "new.bin"), "2");
		var report = Path.Combine(v.GameData, "NetScriptFramework", "Crash", "Crash_2026_12_24_01-02-03.txt");
		Directory.CreateDirectory(Path.GetDirectoryName(report)!);
		File.WriteAllText(report, "it crashed");
		Equal(1, mo2.CountWritten("ShaderCache"), "one the game wrote, while it runs");
		Check(InGame.CrashNote([], [.. mo2.ToolWrites("")], DateTime.Now.AddMinutes(-1)).Contains(report, StringComparison.Ordinal), "a crash report the game has just left in Data is named");
		vortex.Collect();
		Equal(1, mo2.CountWritten("ShaderCache"), "and after it");
		Equal("old.bin", string.Join(" ", Files.Under(there).Select(x => x.Name)), "the mod's own stays in Data");
	}

	// the folder a shader mod writes its cache into is watched in the overwrite while the game runs, also across a second start
	static void T_VortexJoinsTheCacheFolderForAStart()
	{
		using var f = new FakeMo2();
		using var v = new FakeVortex(f);
		var vortex = Mo2Instance.Load(v.Exe, v.DataDir).Vortex!;
		var (there, own) = (Path.Combine(v.GameData, "ShaderCache"), Path.Combine(vortex.Overwrite, "ShaderCache"));
		vortex.Look();
		File.WriteAllText(Path.Combine(there, "a.bin"), "1");
		Check(File.Exists(Path.Combine(own, "a.bin")), "seen in the overwrite while it runs");
		vortex.Collect();
		Check(!Directory.Exists(there) && File.Exists(Path.Combine(own, "a.bin")), "the join goes, the cache stays");
		vortex.Look();
		Check(File.Exists(Path.Combine(there, "a.bin")), "a second start finds what the first made");
		vortex.Collect();
		File.Delete(Path.Combine(own, "a.bin"));
		vortex.Look();
		vortex.Collect();
		Check(!Directory.Exists(there) && !Directory.Exists(own), "an empty one leaves nothing");
	}

	// two names of one file are told from two files, also while another program holds it, and from a folder's list as from the file itself
	static void T_OneFileIsKnownByBothItsNames()
	{
		using var f = new FakeMo2();
		var deep = Directory.CreateDirectory(Path.Combine(f.Root, new string('d', 120), new string('e', 120))).FullName;
		foreach (var dir in new[] { f.Root, deep }) {
			var (one, two, copy) = (Path.Combine(dir, "one.txt"), Path.Combine(dir, "two.txt"), Path.Combine(dir, "copy.txt"));
			File.WriteAllText(one, "x");
			Check(CreateHardLink(AnyLength(two), AnyLength(one), 0), "a second name for it");
			File.Copy(one, copy);
			File.SetLastWriteTimeUtc(copy, File.GetLastWriteTimeUtc(one));
			using (new FileStream(one, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) {
				Check(Files.Id(one) is { } id && id == Files.Id(two) && id != Files.Id(copy) && Files.Id(copy) != null, $"one file: {Files.Id(one)} {Files.Id(two)}, another: {Files.Id(copy)}");
			}
			var list = Files.Numbers(dir);
			foreach (var file in new[] { one, two, copy }) {
				Equal(Files.Id(file)!.Value, list[Path.GetFileName(file)], "by its folder's list: " + Path.GetFileName(file));
			}
		}
		Equal(null, Files.Id(Path.Combine(f.Root, "gone.txt")), "one that is not there");
		static string AnyLength(string a_path) => a_path.Length < 248 ? a_path : @"\\?\" + a_path;
	}

	[System.Runtime.InteropServices.DllImport("kernel32.dll", EntryPoint = "CreateHardLinkW", CharSet = System.Runtime.InteropServices.CharSet.Unicode, ExactSpelling = true)]
	[return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
	static extern bool CreateHardLink(string a_new, string a_there, nint a_none);

	// a link is made whatever its path holds, and none is left where it leads nowhere
	static void T_AJunctionTakesAnyPath()
	{
		using var f = new FakeMo2();
		var odd = Directory.CreateDirectory(Path.Combine(f.Root, "a %TEMP% & b")).FullName;
		var (to, link, none) = (Directory.CreateDirectory(Path.Combine(odd, "to")).FullName, Path.Combine(odd, "link"), Path.Combine(odd, "none"));
		File.WriteAllText(Path.Combine(to, "x.txt"), "x");
		Check(Files.Junction(link, to) && Files.IsLink(link), "the link is made");
		Check(File.ReadAllText(Path.Combine(link, "x.txt")) == "x" && Files.SamePath(new DirectoryInfo(link).LinkTarget!, to), "and leads there");
		Directory.Delete(link);
		Check(File.Exists(Path.Combine(to, "x.txt")), "taken off, it leaves what it led to");
		Check(!Files.Junction(none, Path.Combine(odd, "gone")) && !Directory.Exists(none), "one that leads nowhere is no link, and none is left");
		Check(!Files.Junction(to, odd) && File.Exists(Path.Combine(to, "x.txt")) && !Files.IsLink(to), "a folder that holds something is never made one");
	}

	// a cache folder the player keeps on another disk through a link in Data stays that link, whatever a run starts
	static void T_APlayersOwnLinkInDataStays()
	{
		using var f = new FakeMo2();
		using var v = new FakeVortex(f);
		var vortex = Mo2Instance.Load(v.Exe, v.DataDir).Vortex!;
		var (there, disk) = (Path.Combine(v.GameData, "Grass"), Directory.CreateDirectory(Path.Combine(f.Root, "Other disk")).FullName);
		Junction(there, disk);
		Check(vortex.Check("Test", ["grass"]).Any(i => i.Blocking && i.Text.Contains("loose Grass", StringComparison.Ordinal)), "the grass step says it");
		Check(!vortex.Check("Test", ["texgen"]).Any(i => i.Text.Contains("Grass", StringComparison.Ordinal)), "another step has nothing to say");
		vortex.Look();
		Check(Files.IsLink(there), "it stands for a start");
		vortex.Collect();
		File.WriteAllText(Path.Combine(disk, "a.cgid"), "x");
		vortex.Look();
		vortex.Collect();
		vortex.GiveBack();
		Check(Files.IsLink(there) && File.Exists(Path.Combine(there, "a.cgid")), "and after it, with what it holds");
	}

	// What Vortex costs a start on a big setup: ToolRunnerBigVortex = a folder with "game" and "mods", deployed (skipped when unset).
	// Vortex's own deploy is not in it; its answers come at once
	static void T_ABigVortexSetupIsQuick()
	{
		if (Environment.GetEnvironmentVariable("ToolRunnerBigVortex") is not { Length: > 0 } big) {
			throw new NotNowException("ToolRunnerBigVortex not set");
		}
		using var f = new FakeMo2();
		var data = Path.Combine(f.Root, "Vortex data");
		var folder = Path.Combine(data, "tool runner");
		Directory.CreateDirectory(folder);
		var exe = Path.Combine(f.Root, "Vortex.exe");
		File.WriteAllText(exe, "");
		var plugins = Path.Combine(f.Root, "plugins.txt");
		File.WriteAllText(plugins, "");
		var mods = Directory.GetDirectories(Path.Combine(big, "mods")).Select(m => Path.GetFileName(m)!).Order(StringComparer.Ordinal).ToList();
		File.WriteAllText(Path.Combine(folder, "state.json"), new JsonObject {
			["game"] = "skyrimse", ["gameDir"] = Path.Combine(big, "game"), ["profile"] = "Test", ["staging"] = Path.Combine(big, "mods"), ["downloads"] = f.Root, ["pluginsTxt"] = plugins,
			["mods"] = new JsonArray([.. mods.Select(m => (JsonNode)new JsonObject { ["id"] = m, ["folder"] = m, ["name"] = m, ["on"] = true })]), ["tools"] = new JsonArray(),
		}.ToJsonString());
		var end = false;
		var answers = new Thread(() => {
			for (; !Volatile.Read(ref end); Thread.Sleep(5)) {
				foreach (var ask in Directory.GetFiles(folder, "ask *.txt")) {
					try {
						var said = File.ReadAllText(ask).StartsWith("deploy", StringComparison.Ordinal) ? "deployed" : "ok";
						File.Delete(ask);
						Files.WriteAtomic(Path.Combine(folder, "done" + Path.GetFileName(ask)[3..]), said);
					} catch (IOException) {
					}
				}
			}
		}) { IsBackground = true };
		answers.Start();
		try {
			T Took<T>(string a_what, Func<T> a_do)
			{
				var (sw, held) = (Stopwatch.StartNew(), GC.GetTotalAllocatedBytes());
				var got = a_do();
				Console.WriteLine($"      {a_what}: {sw.Elapsed.TotalSeconds:0.0} s, {(GC.GetTotalAllocatedBytes() - held) / 1048576} MB");
				return got;
			}
			var setup = f.WriteSetup(("pgpatcher", new JsonObject { ["output_mod"] = mods[^1] }), ("xlodgen", new JsonObject { ["output_mod"] = mods[^2] }));
			var v = Took("opened", () => Mo2Instance.Load(exe, data).Making(setup).Vortex!);
			Took("the first look (Pull)", () => { v.Pull("Test"); return 0; });
			for (var i = 0; i < 2; ++i) {
				Took("before a start: Push", () => { v.Push("Test", RunLog.Null, CancellationToken.None); return 0; });
				Took("before a start: Look", () => { v.Look(); return 0; });
				var made = Path.Combine(big, "game", "Data", "textures", "made by the tool.dds");
				File.WriteAllText(made, "x");
				Equal(1, Took("after it: Collect", v.Collect), "the one new file");
				File.Delete(Path.Combine(v.Overwrite, "textures", "made by the tool.dds"));
			}
			v.Ended();
		} finally {
			Volatile.Write(ref end, true);
			answers.Join();
		}
	}

	// the real Vortex on a made-up game, in a data folder and a Windows user folder of the test's own, on a desktop nobody sees:
	// ToolRunnerRealVortex = its Vortex.exe (skipped when unset). A state file sets it up (--merge), its extension answers a whole
	// run and the undo
	static void T_ARealVortexCarriesARun()
	{
		if (Environment.GetEnvironmentVariable("ToolRunnerRealVortex") is not { Length: > 0 } exe || !File.Exists(exe)) {
			throw new NotNowException("ToolRunnerRealVortex not set");
		}
		using var f = new FakeMo2();
		var user = Path.Combine(f.Root, "User");
		var roaming = Path.Combine(user, "AppData", "Roaming");
		var data = Path.Combine(roaming, "vortex");
		var was = new Dictionary<string, string?>();
		void Env(string a_name, string a_value)
		{
			was[a_name] = Environment.GetEnvironmentVariable(a_name);
			Environment.SetEnvironmentVariable(a_name, a_value);
		}
		var ids = new List<int>();
		using var desk = new HiddenDesktop("Tool-Runner-test-vortex");
		try {
			foreach (var d in new[] { data, Path.Combine(user, "AppData", "Local"), Path.Combine(user, "Documents"), Path.Combine(user, "Desktop") }) {
				Directory.CreateDirectory(d);
			}
			Env("USERPROFILE", user);
			Env("APPDATA", roaming);
			Env("LOCALAPPDATA", Path.Combine(user, "AppData", "Local"));
			Env("VORTEX_E2E", "1");
			Env("ELECTRON_USERDATA", data);
			Env("ELECTRON_APPDATA", roaming);
			// the user's own folders are never reached: Windows itself answers a program started like this with the test's
			// (arguments of the test's own: Wine has no PowerShell to ask, and shows Vortex only without its window)
			var more = Environment.GetEnvironmentVariable("ToolRunnerRealVortexArgs") ?? "";
			if (more == "") {
				using var p = Process.Start(new ProcessStartInfo("powershell.exe", "-NoProfile -Command [Console]::OutputEncoding=[Text.Encoding]::UTF8;[Environment]::GetFolderPath('MyDocuments')") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, StandardOutputEncoding = Encoding.UTF8 })!;
				Equal(Path.Combine(user, "Documents"), p.StandardOutput.ReadToEnd().Trim(), "the documents folder of a program started here");
			}

			var head = new byte[512];
			"MZ"u8.CopyTo(head);
			head[0x3C] = 0x40;
			"PE\0\0"u8.CopyTo(head.AsSpan(0x40));
			head[0x44] = 0x64;
			head[0x45] = 0x86;
			foreach (var name in new[] { "SkyrimSE.exe", "SkyrimSELauncher.exe" }) {
				File.WriteAllBytes(Path.Combine(f.Game, name), head);
			}
			foreach (var name in new[] { "binkw64.dll", "steam_api64.dll" }) {
				File.WriteAllText(Path.Combine(f.Game, name), "");
			}
			File.WriteAllText(Path.Combine(f.Mods, "__vortex_staging_folder"), "{\"instance\":\"toolrunner\",\"game\":\"skyrimse\"}");
			JsonObject Of(params (string Key, JsonNode? Value)[] a_values) => new(a_values.Select(v => KeyValuePair.Create(v.Key, v.Value)));
			string[] mods = ["Master Mod", "Base Mod", "Replaced", "Output A", "Output B", "Needs B"];
			var had = Path.Combine(user, "state.json");
			File.WriteAllText(had, Of(
				("app", Of(("instanceId", "toolrunner"))),
				("settings", Of(
					("nexus", Of(("associateNXM", false))), ("update", Of(("channel", "none"))), ("automation", Of(("deploy", false))), ("plugins", Of(("autoSort", false))),
					("profiles", Of(("activeProfileId", "p1"), ("nextProfileId", "p1"), ("lastActiveProfile", Of(("skyrimse", "p1"))))),
					("gameMode", Of(("discovered", Of(("skyrimse", Of(("path", f.Game), ("pathSetManually", true), ("store", "steam"), ("tools", Of()))))))),
					("mods", Of(("installPath", Of(("skyrimse", f.Mods))), ("activator", Of(("skyrimse", "hardlink_activator"))))))),
				("persistent", Of(
					("profiles", Of(("p1", Of(("id", "p1"), ("gameId", "skyrimse"), ("name", "Test"), ("lastActivated", 1),
						("modState", Of([.. mods.Select(m => (m, (JsonNode?)Of(("enabled", true), ("enabledTime", 1))))])))))),
					("mods", Of(("skyrimse", Of([.. mods.Select(m => (m, (JsonNode?)Of(("id", m), ("state", "installed"), ("type", ""), ("installationPath", m), ("attributes", Of(("name", m))))))]))))))).ToJsonString());
			// a mod of the player's with the files the outputs will hold too, behind them in Vortex's own list
			foreach (var name in new[] { "Output A", "Made Here" }) {
				Directory.CreateDirectory(Path.Combine(f.Mods, "Replaced", "textures"));
				File.WriteAllText(Path.Combine(f.Mods, "Replaced", "textures", name + ".dds"), "the mod's own");
			}
			Process Start(string a_args)
			{
				var p = desk.Start(Mo2Control.Quote(exe) + " " + a_args, Path.GetDirectoryName(exe)!);
				ids.Add(p.Id);
				return p;
			}
			Vortex.Extension.Add(data, null);
			var state = Path.Combine(data, "tool runner", "state.json");
			using var vortex = Start(more + " --merge " + Mo2Control.Quote(had));
			for (var sw = Stopwatch.StartNew(); !File.Exists(state); Thread.Sleep(250)) {
				Check(!vortex.HasExited && sw.Elapsed < TimeSpan.FromMinutes(3), $"Vortex wrote its state ({(vortex.HasExited ? "it ended with " + vortex.ExitCode : "still open")}); its windows: " +
					string.Join(" | ", desk.Windows().Where(Native.IsWindowVisible).Select(Native.WindowText)));
			}
			Console.WriteLine($"      its state after {(DateTime.Now - vortex.StartTime).TotalSeconds:0} s: {File.ReadAllText(state).ReplaceLineEndings(" ")[..400]}");
			Vortex.PluginsWait = TimeSpan.FromMinutes(1);
			var mo2 = Mo2Instance.Load(exe, data);
			mo2.Vortex!.Push("Test", RunLog.Null, CancellationToken.None);
			Check(File.Exists(Path.Combine(f.Game, "Data", "OutA.esp")), "its first deploy");
			// (Vortex lists a new plugin unticked: the player's ticks, set as a player's click there would)
			mo2.Vortex.Pull("Test");
			new Profile(mo2, "Test", () => false).ActivatePlugins(mods);
			mo2.Vortex.Push("Test", RunLog.Null, CancellationToken.None);
			mo2.Vortex.Ended();
			Equal(6, File.ReadAllLines(mo2.Vortex.Read().PluginsTxt).Count(l => l.StartsWith('*')), "every plugin ticked");

			void Tool(RunContext a_ctx, string a_mod, string a_plugin)
			{
				StepKit.ParkMod(a_ctx, a_ctx.Journal.Steps.Find(s => s.State == StepState.Running)!.Key, a_mod);
				StepKit.EnsureOutput(a_ctx, a_mod);
				a_ctx.Control.Start(a_ctx.Cancel);
				FakeMo2.Plugin(Path.Combine(f.Game, "Data", a_plugin), false);
				Directory.CreateDirectory(Path.Combine(f.Game, "Data", "textures"));
				// (as the tools write: a new file in the place of the one there)
				File.Delete(Path.Combine(f.Game, "Data", "textures", a_mod + ".dds"));
				File.WriteAllText(Path.Combine(f.Game, "Data", "textures", a_mod + ".dds"), a_mod);
				a_ctx.Control.ToolEnded();
				var ow = a_ctx.Mo2.OverwriteDir;
				Files.Move(Path.Combine(ow, a_plugin), Path.Combine(a_ctx.Mo2.ModDir(a_mod), a_plugin), true);
				Directory.CreateDirectory(Path.Combine(a_ctx.Mo2.ModDir(a_mod), "textures"));
				Files.Move(Path.Combine(ow, "textures", a_mod + ".dds"), Path.Combine(a_ctx.Mo2.ModDir(a_mod), "textures", a_mod + ".dds"), true);
				a_ctx.SetAfter(a_mod);
			}
			StepRegistry.Replace(new FakeStep("landscapefixer", (ctx, s) => Tool(ctx, "Output A", "OutA.esp")));
			StepRegistry.Replace(new FakeStep("synthesis", (ctx, s) => Tool(ctx, "Made Here", "Made.esp")));
			var setup = f.WriteSetup(("landscapefixer", new JsonObject { ["output_mod"] = "Output A" }), ("synthesis", new JsonObject { ["output_mod"] = "Made Here" }));
			setup.Root["mo2"] = new JsonObject { ["exe"] = exe, ["instance"] = data, ["profile"] = "Test" };
			setup.Save();
			var r = Runner.Run(new RunRequest(f.SetupFile, f.Data));
			Console.WriteLine("      " + string.Join("\n      ", File.ReadAllLines(Path.Combine(r.Folder!, "log.txt")).Where(l => l.Contains("Vortex", StringComparison.Ordinal))));
			Equal(RunState.Finished, r.State, r.Verdict);
			var now = mo2.Vortex.Read();
			Check(now.Mods.Exists(m => m is { Folder: "Made Here", On: true }) && now.Mods.Exists(m => m is { Folder: "Output A", On: true }), "the outputs are mods of Vortex's, on");
			var ticks = File.ReadAllText(now.PluginsTxt);
			foreach (var p in new[] { "MasterMod.esm", "BaseMod.esp", "Old.esp", "OutA.esp", "OutB.esp", "NeedsB.esp", "Made.esp" }) {
				Check(ticks.Contains("*" + p, StringComparison.OrdinalIgnoreCase) && File.Exists(Path.Combine(f.Game, "Data", p)), p + " is on, in its place: " + ticks.ReplaceLineEndings(" "));
			}
			foreach (var name in new[] { "Output A", "Made Here" }) {
				Equal(name, File.ReadAllText(Path.Combine(f.Game, "Data", "textures", name + ".dds")), "the output wins over the mod it was built from");
			}
			var undone = Runner.Undo(Journal.Load(r.Folder!));
			Check(Journal.Load(r.Folder!).Undone, "undone: " + undone.Verdict);
			now = mo2.Vortex.Read();
			Check(!now.Mods.Exists(m => m is { Folder: "Made Here", On: true }) && now.Mods.Count(m => m.On) == 6, "Vortex holds what it held: " + string.Join(" ", now.Mods.Select(m => m.Folder + (m.On ? "+" : "-"))));
			Check(!File.Exists(Path.Combine(f.Game, "Data", "Made.esp")) && File.Exists(Path.Combine(f.Game, "Data", "OutA.esp")), "and so does the game folder");
			Equal("the mod's own", File.ReadAllText(Path.Combine(f.Game, "Data", "textures", "Made Here.dds")), "the mod's own file is back");
			Check(desk.Leak == null, "it showed on the player's screen: " + desk.Leak);
		} catch (Exception) {
			foreach (var log in Directory.GetFiles(data, "vortex*.log")) {
				Console.WriteLine("      " + string.Join("\n      ", Files.ReadSharedText(log).Split('\n').TakeLast(40)));
			}
			throw;
		} finally {
			ids.ForEach(Procs.KillTree);
			foreach (var (name, value) in was) {
				Environment.SetEnvironmentVariable(name, value);
			}
			Thread.Sleep(1000);
			Files.DeleteDir(user);
		}
	}
}
