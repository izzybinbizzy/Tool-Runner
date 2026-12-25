using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json.Nodes;
using ToolRunner;
using ToolRunner.Steps;

namespace ToolRunner.Tests;

// A modlist of thousands: "-big <folder with modlist.txt, plugins.txt, loadorder.txt> <folder to work in> <files>". Every mod of a
// player's real lists as a folder with files in it, every plugin a valid one with masters that stand before it, and each thing the
// program does to such a list held against what it must be, with the time and the memory it took. (Not one of the offline tests:
// it makes hundreds of thousands of files)
public static partial class Program
{
	sealed class BigList
	{
		public required string Root { get; init; }
		public string Exe => Path.Combine(Root, "MO2", "ModOrganizer.exe");
		public string Instance => Path.Combine(Root, "MO2");
		public string Mods => Path.Combine(Instance, "mods");
		public string ProfileDir => Path.Combine(Instance, "profiles", "Test");
		public string Game => Path.Combine(Root, "Game");
		public string Data => Path.Combine(Root, "RunnerData");
		public string Tools => Path.Combine(Root, "Tools");
		public string SetupFile => Path.Combine(Data, "Setups", "Big.json");
	}

	static readonly string[] s_bigTools = ["Synthesis.exe", "PGPatcher.exe", "xLODGenx64.exe", "TexGenx64.exe", "DynDOLODx64.exe", "Pandora Behaviour Engine+.exe", "Nemesis Unlimited Behavior Engine.exe"];

	static BigList MakeBig(string a_lists, string a_root, int a_files)
	{
		var b = new BigList { Root = a_root };
		if (File.Exists(Path.Combine(a_root, "made.txt"))) {
			return b;
		}
		var any = new Random(20261224);
		var clock = Stopwatch.StartNew();
		foreach (var d in new[] { b.ProfileDir, b.Mods, b.Tools, Path.Combine(b.Game, "Data"), Path.Combine(b.Instance, "overwrite") }) {
			Directory.CreateDirectory(d);
		}
		foreach (var list in new[] { "modlist.txt", "plugins.txt", "loadorder.txt" }) {
			File.Copy(Path.Combine(a_lists, list), Path.Combine(b.ProfileDir, list), true);
		}
		File.WriteAllText(Path.Combine(b.ProfileDir, "archives.txt"), "");
		File.WriteAllText(Path.Combine(b.ProfileDir, "settings.ini"), "[General]\r\nLocalSaves=true\r\nLocalSettings=true\r\n");
		File.WriteAllText(b.Exe, "");
		var ini = new StringBuilder($"[General]\r\ngameName=Skyrim Special Edition\r\ngamePath=@ByteArray({b.Game.Replace("\\", "\\\\")})\r\nselected_profile=@ByteArray(Test)\r\nfirst_start=false\r\nversion=2.5.2\r\n[customExecutables]\r\nsize={s_bigTools.Length + 1}\r\n");
		ini.Append($"1\\title=SKSE\r\n1\\binary={b.Game.Replace('\\', '/')}/skse64_loader.exe\r\n");
		for (var i = 0; i < s_bigTools.Length; ++i) {
			var exe = Path.Combine(b.Tools, s_bigTools[i]);
			File.WriteAllText(exe, "");
			ini.Append($"{i + 2}\\title={Path.GetFileNameWithoutExtension(exe).Replace("x64", "")}\r\n{i + 2}\\binary={exe.Replace('\\', '/')}\r\n");
		}
		File.WriteAllText(Path.Combine(b.Instance, "ModOrganizer.ini"), ini.Append($"[Settings]\r\nbase_directory={b.Instance.Replace('\\', '/')}\r\n").ToString());

		var lines = File.ReadAllLines(Path.Combine(b.ProfileDir, "modlist.txt")).Where(l => l.Length > 1 && l[0] is '+' or '-').ToList();
		var on = lines.Where(l => l[0] == '+').Select(l => l[1..]).ToList();
		var order = File.ReadAllLines(Path.Combine(b.ProfileDir, "loadorder.txt")).Where(l => l != "" && !l.StartsWith('#')).ToList();
		// each mod's share of the files: most have a handful, a few have thousands
		// (some players' lists hold a mod twice: the program gets the list as it is)
		var weights = lines.DistinctBy(l => l[1..], StringComparer.OrdinalIgnoreCase).ToDictionary(l => l[1..], l => l.EndsWith("_separator", StringComparison.Ordinal) ? 0 : Math.Pow(any.NextDouble(), -0.8), StringComparer.OrdinalIgnoreCase);
		var whole = weights.Values.Sum();
		string[] kinds = ["meshes/architecture", "textures/landscape", "scripts", "sound/fx", "interface", "SKSE/Plugins", "textures/actors/character", "meshes/terrain/tamriel"];
		string[] ends = [".nif", ".dds", ".pex", ".wav", ".swf", ".ini", ".dds", ".btr"];
		foreach (var line in lines) {
			var dir = Path.Combine(b.Mods, line[1..]);
			Directory.CreateDirectory(dir);
			File.WriteAllText(Path.Combine(dir, "meta.ini"), "[General]\r\nmodid=" + (line.Contains("output", StringComparison.OrdinalIgnoreCase) ? 0 : any.Next(1, 200000)) + "\r\nversion=1." + any.Next(9) + "\r\ninstallationFile=\r\nrepository=Nexus\r\n");
			for (var n = (int)(weights[line[1..]] / whole * a_files); n > 0; --n) {
				var k = any.Next(kinds.Length);
				var at = Path.Combine(dir, kinds[k].Replace('/', '\\'), "part " + (n / 40));
				if (n % 40 == 0 || !Directory.Exists(at)) {
					Directory.CreateDirectory(at);
				}
				File.WriteAllBytes(Path.Combine(at, "f" + n + ends[k]), new byte[any.Next(1, 64)]);
			}
		}
		var before = new List<string>();
		var full = 0;
		foreach (var plugin in order) {
			var own = plugin.StartsWith("cc", StringComparison.OrdinalIgnoreCase) || plugin.ToLowerInvariant() is "skyrim.esm" or "update.esm" or "dawnguard.esm" or "hearthfires.esm" or "dragonborn.esm";
			var words = Path.GetFileNameWithoutExtension(plugin).Split([' ', '-', '_'], StringSplitOptions.RemoveEmptyEntries);
			var mod = own ? null : on.FirstOrDefault(m => words.Length > 1 && m.Contains(words[0] + " " + words[1], StringComparison.OrdinalIgnoreCase)) ?? on[any.Next(on.Count)];
			var masters = before.Count == 0 ? [] : before.Take(1).Concat(Enumerable.Range(0, any.Next(0, 6)).Select(_ => before[any.Next(before.Count)])).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
			// (a list this long is a playable one only with nearly all of them light: 254 full plugins are the most the game takes)
			var light = !own && full >= 180;
			full += light || own && plugin.EndsWith(".esl", StringComparison.OrdinalIgnoreCase) ? 0 : 1;
			BigPlugin(Path.Combine(mod == null ? Path.Combine(b.Game, "Data") : Path.Combine(b.Mods, mod), plugin), !plugin.EndsWith(".esp", StringComparison.OrdinalIgnoreCase), light, masters);
			before.Add(plugin);
		}
		Console.WriteLine($"made {lines.Count} mods, {order.Count} plugins, {a_files} files in {clock.Elapsed.TotalSeconds:0} s");
		File.WriteAllText(Path.Combine(a_root, "made.txt"), "");
		return b;
	}

	static void BigPlugin(string a_path, bool a_master, bool a_light, string[] a_masters)
	{
		FakeMo2.Plugin(a_path, a_master, a_masters);
		if (a_light) {
			using var f = new FileStream(a_path, FileMode.Open, FileAccess.ReadWrite);
			f.Position = 9;
			f.WriteByte(2);
		}
	}

	static int Big(string a_lists, string a_root, int a_files)
	{
		Environment.SetEnvironmentVariable("ToolRunnerBig", Path.GetFullPath(a_root));
		Runner.LockScope = " big " + Environment.ProcessId;
		Preflight.GameCheck = () => [];
		Mo2Control.GameProbe = () => [];
		SystemChecks.Mo2Version = _ => new Version(2, 5, 2);
		SystemChecks.SteamRunning = () => false;
		var b = MakeBig(a_lists, Path.GetFullPath(a_root), a_files);
		var failed = 0;
		T Timed<T>(string a_what, Func<T> a_do)
		{
			GC.Collect();
			var had = GC.GetAllocatedBytesForCurrentThread();
			var w = Stopwatch.StartNew();
			var r = a_do();
			Console.WriteLine($"{w.Elapsed.TotalMilliseconds,9:0} ms  {(GC.GetAllocatedBytesForCurrentThread() - had) / 1048576.0,7:0.0} MB  {a_what}{(r is System.Collections.ICollection c ? $" ({c.Count})" : "")}");
			return r;
		}
		void Must(bool a_ok, string a_what)
		{
			if (!a_ok) {
				++failed;
				Console.WriteLine("  WRONG: " + a_what);
			}
		}
		Dictionary<string, string> Lists() => new[] { "modlist.txt", "plugins.txt", "loadorder.txt" }.ToDictionary(f => f, f => File.ReadAllText(Path.Combine(b.ProfileDir, f)));

		var mo2 = Timed("Mod Organizer's settings read", () => Mo2Instance.Load(b.Exe, b.Instance));
		var p = new Profile(mo2, "Test", () => false);
		var start = Lists();
		var states = Timed("the mods' states", p.States);
		Must(states.Count == start["modlist.txt"].Split('\n').Where(l => l.Length > 1 && l[0] is '+' or '-' or '*').Select(l => l[1..].Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Count(), "every line of the list is a mod");
		var paths = Timed("where each plugin lies", p.PluginPaths);
		Must(p.ActivePlugins().All(paths.ContainsKey), "every ticked plugin is found: missing " + string.Join(", ", p.ActivePlugins().Where(x => !paths.ContainsKey(x)).Take(5)));
		Timed("each ticked plugin's masters", () => p.ActivePlugins().Where(paths.ContainsKey).ToDictionary(x => x, x => Plugins.Masters(paths[x])));
		if (File.Exists(b.SetupFile)) {
			File.Delete(b.SetupFile);
		}
		var made = Timed("a new setup", () => SetupMaker.Make(b.Exe, b.Instance, "Test", "Big", b.Data));
		made = Setup.FromJson((JsonObject)made.Root.DeepClone(), b.SetupFile);
		made.Save();
		Console.WriteLine("            steps: " + string.Join(", ", made.Steps.Select(s => s.Key + (s.On ? "" : " (off)"))));
		// (PGPatcher with settings, as one that was opened once)
		Directory.CreateDirectory(Path.Combine(b.Tools, "cfg"));
		File.WriteAllText(Path.Combine(b.Tools, "cfg", "settings.json"), "{\"params\":{}}");
		var issues = Timed("the check before a run", () => Preflight.Whole(made));
		foreach (var i in issues.Where(i => i.Blocking)) {
			Console.WriteLine("            blocks: " + i.Step + ": " + (i.Text.Length > 220 ? i.Text[..220] + " ..." : i.Text));
		}
		foreach (var kind in issues.GroupBy(i => (i.Blocking, Kind: System.Text.RegularExpressions.Regex.Replace(i.Text, @"\d+|""[^""]*""|[\w' !-]+\.es[pml]\b", "#") is var t && t.Length > 90 ? t[..90] : t)).OrderByDescending(g => g.Count()).Take(12)) {
			Console.WriteLine($"            {kind.Count()} x {(kind.Key.Blocking ? "BLOCKS" : "note")}: {kind.First().Step}: {(kind.First().Text.Length > 260 ? kind.First().Text[..260] : kind.First().Text)}");
		}
		Timed("the check again", () => Preflight.Whole(made));
		var todo = made.EnabledSteps;
		Timed("the preview", () => RunPreview.Build(made, mo2, todo));
		Timed("the room it takes", () => DiskForecast.Build(made, mo2, todo));
		Timed("add-ons looked for", () => AddOns.Find(mo2, p));
		Timed("Mod Organizer looked at for changes", () => Mo2Changes.Record(mo2, b.Data, "a test"));
		var any = new Random(7);
		var some = states.Where(s => s.Value == '+').Select(s => s.Key).OrderBy(_ => any.Next()).Take(300).ToList();
		Timed("what hangs on 300 mods", () => p.Dependents(some));
		Timed("300 mods switched off", () => p.SetMods([], some));
		Must(p.States().Count == states.Count, "no line lost");
		Must(some.All(m => !p.IsOn(m)), "all of them off");
		Timed("their plugins with them", () => p.DeactivatePlugins(some));
		Timed("looked at for changes", () => Mo2Changes.Record(mo2, b.Data, "a test"));
		Timed("300 mods switched on again", () => p.SetMods(some, []));
		Timed("and their plugins", () => p.ActivatePlugins(some));
		var back = Lists();
		Must(back["modlist.txt"].ReplaceLineEndings("\n").TrimEnd() == start["modlist.txt"].ReplaceLineEndings("\n").TrimEnd(), "the mod list is the very same after it");
		static string[] Sorted(string a_t) => [.. a_t.ReplaceLineEndings("\n").Split('\n', StringSplitOptions.RemoveEmptyEntries).Order(StringComparer.Ordinal)];
		Must(Sorted(back["loadorder.txt"]).SequenceEqual(Sorted(start["loadorder.txt"])), "no plugin lost from the order");
		var order = back["loadorder.txt"].ReplaceLineEndings("\n").Split('\n').Where(l => l != "" && l[0] != '#').Select((l, i) => (l, i)).ToDictionary(x => x.l, x => x.i, StringComparer.OrdinalIgnoreCase);
		var late = order.Keys.Where(paths.ContainsKey).SelectMany(x => Plugins.Masters(paths[x]).Where(m => order.TryGetValue(m, out var at) && at > order[x]).Select(m => $"{x} before {m}")).Take(5).ToList();
		Must(late.Count == 0, "no plugin stands before its master: " + string.Join("; ", late));
		foreach (var (f, text) in start) {
			File.WriteAllText(Path.Combine(b.ProfileDir, f), text);
		}

		// (kept with every step, for a look at it in the window)
		File.Copy(b.SetupFile, Path.Combine(b.Root, "Big, every step.json"), true);

		// whole runs, of EasyLod's step with its stand-in
		var own = Path.Combine(AppContext.BaseDirectory, Path.GetFileNameWithoutExtension(typeof(Program).Assembly.Location) + ".exe");
		foreach (var s in (JsonArray)made.Root["steps"]!) {
			var set = (JsonObject)s!["settings"]!;
			if ((string?)s["step"] == "easylod") {
				set["exe"] = own;
			}
		}
		made.Root["steps"] = new JsonArray(new JsonObject { ["step"] = "easylod", ["on"] = true, ["settings"] = new JsonObject { ["exe"] = own, ["output_mod"] = EasyLod.UsualOutput, ["min_files"] = 3 } });
		made.Save();
		var first = Timed("a whole run (EasyLod's step, its program a stand-in)", () => Runner.Run(new RunRequest(b.SetupFile, b.Data)));
		Must(first.State == RunState.Finished, "it finishes: " + first.Verdict);
		var after = Lists();
		Must(after["modlist.txt"].ReplaceLineEndings("\n").Split('\n').Where(l => !l.Contains(EasyLod.UsualOutput, StringComparison.Ordinal)).SequenceEqual(start["modlist.txt"].ReplaceLineEndings("\n").Split('\n').Where(l => !l.Contains(EasyLod.UsualOutput, StringComparison.Ordinal))), "nothing of the player's moved in the mod list");
		if (first.Folder == null) {
			return 1;
		}
		var again = Timed("a second one", () => Runner.Run(new RunRequest(b.SetupFile, b.Data)));
		Must(again.State == RunState.Finished, "it finishes: " + again.Verdict);
		Must(Timed("the second undone", () => Runner.Undo(Journal.Load(again.Folder!))).State != RunState.Failed, "undone");
		Must(Timed("the first undone", () => Runner.Undo(Journal.Load(first.Folder!))).State != RunState.Failed, "undone");
		var end = Lists();
		foreach (var f in start.Keys) {
			Must(end[f] == start[f], $"{f} is as it was before both, byte for byte");
		}
		using var me = Process.GetCurrentProcess();
		Console.WriteLine($"most memory: {me.PeakWorkingSet64 / 1048576} MB; {failed} wrong");
		return failed == 0 ? 0 : 1;
	}
}
