// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using ToolRunner;
using ToolRunner.Steps;

namespace ToolRunner.Tests;

// Damaged files: "-fuzz <seconds> [<seed>]". Every file the program reads - hand-edited, cut off by a power cut, merged by a sync tool,
// from another version - as thousands of broken ones, and nothing may come out but its answer or an error it has words for. Each fault
// is told once, with the smallest input found for it. (Not one of the offline tests: they hold the faults it found)
public static partial class Program
{
	static bool HasWords(Exception a_e) => a_e is IOException or UnauthorizedAccessException or JsonException or InvalidDataException or StepFailedException or Mo2BusyException
		// (Profile's own two refusals, not a dictionary's)
		or KeyNotFoundException && (a_e is not KeyNotFoundException || a_e.Message.StartsWith("not in the mod list", StringComparison.Ordinal) || a_e.Message.Contains("fixed entries", StringComparison.Ordinal));

	// a game archive of two files, one of them a translation
	static byte[] SmallArchive()
	{
		var (names, text) = ("other.txt\0translate_german.txt\0"u8.ToArray(), Encoding.Unicode.GetBytes("\uFEFF$Yes\tJa\r\n$No\tNein\r\n"));
		using var m = new MemoryStream();
		using var o = new BinaryWriter(m);
		var at = 36 + 24 + 11 + 2 * 16 + names.Length;
		foreach (var n in new uint[] { 0x00415342, 105, 36, 3, 1, 2, 10, (uint)names.Length, 0, 1, 0, 2, 0, 0, 0 }) {
			o.Write(n);
		}
		o.Write((byte)10);
		o.Write("interface\0"u8);
		foreach (var n in new uint[] { 1, 0, 4, (uint)at, 2, 0, (uint)text.Length, (uint)at + 4 }) {
			o.Write(n);
		}
		o.Write(names);
		o.Write("else"u8);
		o.Write(text);
		return m.ToArray();
	}

	static int Fuzz(double a_seconds, int a_seed)
	{
		var any = new Random(a_seed);
		Runner.LockScope = " fuzz " + Environment.ProcessId;
		Preflight.GameCheck = () => [];
		Mo2Control.GameProbe = () => [];
		SystemChecks.Mo2Version = _ => new Version(2, 5, 2);
		using var f = new FakeMo2();
		AddEasyLod(f);
		var faults = new Dictionary<string, (string Input, string What, int Times)>(StringComparer.Ordinal);
		var ran = new SortedDictionary<string, (long Times, double Slowest, string Input, double All)>(StringComparer.Ordinal);

		// ---- how a file gets broken
		JsonNode? Odd() => any.Next(16) switch {
			0 => null, 1 => 0, 2 => -1, 3 => long.MaxValue, 4 => 1e308, 5 => 0.5, 6 => true, 7 => "", 8 => " ", 9 => "..", 10 => "C:\\", 11 => new string('x', 5000), 12 => new JsonArray(), 13 => new JsonObject(),
			14 => new JsonArray(null, 1, "a", new JsonObject()), _ => "\0\u0001\uD800",
		};
		void Nodes(JsonNode? a_node, List<(JsonNode Parent, string? Key, int At)> a_into)
		{
			if (a_node is JsonObject o) {
				foreach (var (k, v) in o) {
					a_into.Add((o, k, 0));
					Nodes(v, a_into);
				}
			} else if (a_node is JsonArray a) {
				for (var i = 0; i < a.Count; ++i) {
					a_into.Add((a, null, i));
					Nodes(a[i], a_into);
				}
			}
		}
		string Json(string a_text)
		{
			if (any.Next(5) == 0) {
				return Text(a_text);
			}
			var root = JsonNode.Parse(a_text)!;
			for (var times = any.Next(1, 4); times > 0; --times) {
				var at = new List<(JsonNode Parent, string? Key, int At)>();
				Nodes(root, at);
				if (at.Count == 0) {
					break;
				}
				var (parent, key, i) = at[any.Next(at.Count)];
				switch (any.Next(4)) {
				case 0 when parent is JsonObject o: o.Remove(key!); break;
				case 1 when parent is JsonArray a: a.Add(Odd()); break;
				default:
					if (parent is JsonObject o2) o2[key!] = Odd(); else ((JsonArray)parent)[i] = Odd();
					break;
				}
			}
			try {
				return root.ToJsonString();
			} catch (Exception e) when (e is ArgumentException or InvalidOperationException) {
				return "{";
			}
		}
		string Text(string a_text)
		{
			var s = new StringBuilder(a_text);
			for (var times = any.Next(1, 6); times > 0 && s.Length > 0; --times) {
				var at = any.Next(s.Length);
				switch (any.Next(8)) {
				case 0: s.Length = at; break;
				case 1: s.Remove(at, Math.Min(any.Next(1, 40), s.Length - at)); break;
				case 2: s.Insert(at, "\r\n"); break;
				case 3: s.Insert(at, (char)any.Next(0, 0x300)); break;
				case 4: s.Insert(at, s.ToString(at, Math.Min(any.Next(1, 60), s.Length - at))); break;
				case 5: s[at] = "\"\\{}[],:=*+-# \t\0%"[any.Next(17)]; break;
				case 6: s.Insert(at, new string('\n', any.Next(1, 5))); break;
				default: s.Insert(at, any.Next(2) == 0 ? "99999999999999999999" : "-1"); break;
				}
			}
			return s.ToString();
		}
		byte[] Bytes(byte[] a_bytes)
		{
			var b = a_bytes.ToList();
			for (var times = any.Next(1, 6); times > 0 && b.Count > 0; --times) {
				var at = any.Next(b.Count);
				switch (any.Next(4)) {
				case 0: b.RemoveRange(at, b.Count - at); break;
				case 1: b[at] = (byte)any.Next(256); break;
				case 2: b[at] = 255; break;
				default: b.InsertRange(at, Enumerable.Range(0, any.Next(1, 9)).Select(_ => (byte)any.Next(256))); break;
				}
			}
			return [.. b];
		}

		// ---- what is read
		var full = f.WriteSetup(("cleansave", []), ("synthesis", new JsonObject { ["executable"] = "Synthesis", ["output_mod"] = "Synthesis Output" }),
			("pgpatcher", new JsonObject { ["executable"] = "PGPatcher", ["output_mod"] = "PGPatcher Output", ["pglite_check"] = true }),
			("xlodgen", new JsonObject { ["executable"] = "xLODGen", ["output_dir"] = Path.Combine(f.Root, "x"), ["output_mod"] = "xLODGen Output", ["worldspaces"] = new JsonArray("all"), ["options"] = new JsonObject { ["a"] = "b" } }),
			("grass", new JsonObject { ["by"] = "game", ["output_mod"] = "Grass Output" }), ("texgen", new JsonObject { ["executable"] = "TexGen", ["output_dir"] = Path.Combine(f.Root, "t"), ["output_mod"] = "Output A" }),
			("dyndolod", new JsonObject { ["executable"] = "DynDOLOD", ["output_dir"] = Path.Combine(f.Root, "d"), ["output_mod"] = "Output B", ["replaces"] = new JsonArray("Replaced"), ["disable_during"] = new JsonArray("Needs B") }),
			("easylod", new JsonObject { ["exe"] = "x.exe", ["output_mod"] = EasyLod.UsualOutput, ["extra_args"] = new JsonArray("--a") }),
			("pandora", new JsonObject { ["executable"] = "Pandora", ["output_dir"] = Path.Combine(f.Root, "p"), ["output_mod"] = "Pandora Output" }),
			("shaders", new JsonObject { ["caches"] = new JsonArray(new JsonObject { ["shader_mod"] = "Base Mod", ["output_mod"] = "Shader Cache" }) }), ("playsave", []));
		foreach (var (k, v) in new (string, JsonNode)[] { ("placement", new JsonArray(new JsonArray("OutA.esp", "last_master"))), ("placeAfter", new JsonObject { ["OutB.esp"] = "OutA.esp" }), ("beforeRun", new JsonArray("echo")), ("afterRun", new JsonArray("echo")),
			         ("lodOutputs", new JsonArray("Output B")), ("alerts", new JsonObject { ["sound"] = true }), ("minFreeGb", 20), ("outputPattern", "{output} - {profile}"), ("scratch", Path.Combine(f.Root, "s")), ("newGame", false) }) {
			full.Root[k] = v;
		}
		full.Save();
		var setupText = File.ReadAllText(f.SetupFile);
		var runs = Runner.RunsDir(f.Data);
		var folder = Directory.CreateDirectory(Path.Combine(runs, "2026-12-01 10-00-00 Test")).FullName;
		var j = new Journal { Id = "r", Folder = folder, SetupFile = f.SetupFile, SetupName = "Test", Profile = "Test", Started = DateTime.Now, State = RunState.Failed, BackupDir = Path.Combine(f.Backups, "r"), Verdict = "stopped at Synthesis: x",
			Steps = [new StepRecord { Key = "synthesis", Name = "Synthesis", State = StepState.Done, Started = DateTime.Now, Ended = DateTime.Now, Output = "Synthesis Output", OutputBytes = 5 }, new StepRecord { Key = "texgen", Name = "TexGen", State = StepState.Failed, Note = "x" }],
			Parked = [new ParkRecord { Step = "synthesis", Mod = "Output A", From = Path.Combine(f.Mods, "Output A"), To = Path.Combine(f.Backups, "r", "a") }], Kept = [new KeptFile { Path = Path.Combine(f.Root, "k"), Backup = "b" }],
			Built = ["Output A"], Retire = ["Replaced"], Added = ["Synthesis Output"], Notes = ["n"], UsedOld = [new OldUse { Mod = "Output B" }], CommandsOwed = ["c"] };
		j.Save();
		var journalText = File.ReadAllText(j.File);
		var iniFile = Path.Combine(f.Instance, "ModOrganizer.ini");
		var iniText = File.ReadAllText(iniFile) + "[Plugins]\r\nlodlite\\output_mod=\"a, b\"\r\nx=\\xe4\\x41\\0l\r\n[PluginPersistance]\r\nlodlite\\enabled=true\r\n";
		var lists = new[] { "modlist.txt", "plugins.txt", "loadorder.txt" }.ToDictionary(n => n, f.Text);
		Directory.CreateDirectory(Path.Combine(f.Root, "saves"));
		Directory.CreateDirectory(Path.Combine(f.Root, "words", "Data"));
		var archive = SmallArchive();
		File.WriteAllBytes(Path.Combine(f.Root, "words", "a.bsa"), archive);
		Equal(1, GameWords.TranslationsIn(Path.Combine(f.Root, "words", "a.bsa")).Count, "(whole, it reads)");
		var plugin = File.ReadAllBytes(Path.Combine(f.Mods, "Output B", "OutB.esp"));
		var addOn = new JsonObject { ["schema"] = 1, ["name"] = "My patcher", ["author"] = "a", ["page"] = "https://a.b", ["program"] = "Runner.exe", ["arguments"] = "--x", ["output"] = "Out", ["minutes"] = 5, ["makes"] = "a.esp", ["before"] = "texgen", ["after"] = "synthesis" }.ToJsonString();
		File.WriteAllText(Path.Combine(f.Mods, "Base Mod", "Runner.exe"), "");
		var mcp = new[] { """{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-06-18","capabilities":{},"clientInfo":{"name":"a","version":"1"}}}""", """{"jsonrpc":"2.0","id":2,"method":"tools/list","params":{}}""",
			"""{"jsonrpc":"2.0","id":3,"method":"tools/call","params":{"name":"check","arguments":{"setup":"Test","step":"texgen"}}}""", """[{"jsonrpc":"2.0","id":4,"method":"ping"}]""" };
		var words = """{"Start":"Starten","Stop {0} of {1}":"Halt {1} {0}"}""";
		var synthesis = "[10:00:00 INF] ================ Starting Group Run: Synthesis ================\n[INF] Starting Patcher A\n[ERR] x failed\n[INF] Finished patcher run\n";
		var lodSaid = "TinyWorld: up to date\n--- Tamriel (new)\ntree impostors: 4 baked (0.1 s), 1 failed\nerror: x\n2 worlds, 0 not found; 0.2 s";
		var crash = "Unhandled exception \"EXCEPTION_ACCESS_VIOLATION\" at 0x7FF6\nPOSSIBLE RELEVANT OBJECTS (1)\n[RSP+0  ] 0x1 (TESNPC*)\n";
		var steps = StepCatalog.DefaultOrder.ToList();
		System.Windows.Threading.Dispatcher? window = null;
		(string Name, Func<object> Make, Action<object> Read)[] all = [
			("a setup", () => Json(setupText), x => {
				File.WriteAllText(f.SetupFile, (string)x);
				var s = Setup.Load(f.SetupFile);
				_ = (s.Name, s.Profile, s.Mo2Exe, s.BackupDir, s.IdleMinutes, s.EnabledSteps.Count, s.LodOutputs.Count, s.Placement.Count, s.PlaceAfter.Count, s.ModNames().Count(), s.Twice, s.BeforeRun.Count);
				var issues = Preflight.Whole(s);
				foreach (var i in issues) {
					Explain.For(i.Step, i.Text);
				}
				Reports.Check(s, issues).ToJsonString();
				var mo2 = Mo2Instance.Load(f.Exe, f.Instance);
				RunPreview.Build(s, mo2, s.EnabledSteps);
				DiskForecast.Build(s, mo2, s.EnabledSteps);
				SetupShare.Share(s, "1.0").Setup.ToJsonString();
				LastRuns.OwnMods(s);
				ToolSettings.ToSetUp(s);
			}),
			("a setup brought in", () => Json(setupText), x => {
				var file = Path.Combine(f.Root, "from elsewhere.json");
				File.WriteAllText(file, (string)x);
				var into = Path.Combine(f.Root, "brought");
				if (SetupShare.BringIn(file, "Brought", into, true, f.Data, new SetupShare.ForProfile(f.Exe, f.Instance, "Test")).File is { } made) {
					var s = Setup.Load(made);
					var text = File.ReadAllText(made);
					if (s.BeforeRun.Count + s.AfterRun.Count > 0) throw new InvalidOperationException("a command came in with it");
					Preflight.Whole(s);
					File.Delete(made);
				}
			}),
			("two windows' edits put together", () => (Json(setupText), Json(setupText)), x => {
				var (a, b) = ((string, string))x;
				if (Setup.RootOf(a) is { } one && Setup.RootOf(b) is { } two) {
					Setup.TextOf(Setup.MergeEdits(Setup.RootOf(setupText)!, one, two));
				}
			}),
			("a run's record", () => Json(journalText), x => {
				File.WriteAllText(Path.Combine(folder, "journal.json"), (string)x);
				var r = Journal.Load(folder);
				_ = (r.Unfinished, r.Live, r.OwnerAlive, r.LastKnown);
				RunSummary.Of(r).Marked();
				Retry.FromStep(r);
				Reports.Outcome(new RunOutcome(r.State, r.Verdict, r.Folder), r).ToJsonString();
				var s = Setup.Parse(Encoding.UTF8.GetBytes(setupText), f.SetupFile);
				LastRuns.Of([r], f.SetupFile);
				foreach (var section in LastRuns.Build(s, Mo2Instance.Load(f.Exe, f.Instance), [r], f.Data)) {
					LastRuns.Line(section);
				}
				RunStatus.Lines(RunStatus.Take(f.Data));
				foreach (var step in r.Steps) {
					r.Gone(step);
				}
			}),
			("Mod Organizer's settings", () => Text(iniText), x => {
				File.WriteAllText(iniFile, (string)x);
				try {
					var m = Mo2Instance.Load(f.Exe, f.Instance);
					_ = (m.Language, m.GlobalName, m.RootBuilderOn, m.Executables.Count, EasyLod.Output(m), EasyLod.Watches(m), m.Profiles().Count());
					foreach (var e in m.Executables) {
						m.Executable(e.Title);
					}
					SetupMaker.Make(f.Exe, f.Instance, "Test", "Made", f.Data);
					ToolFinder.WithExecutable((string)x, "New", @"C:\a b\c.exe", "--x \"y\"");
				} finally {
					File.WriteAllText(iniFile, iniText);
				}
			}),
			("a profile's lists", () => lists.ToDictionary(l => l.Key, l => any.Next(3) == 0 ? l.Value : Text(l.Value)), x => {
				foreach (var (n, t) in (Dictionary<string, string>)x) {
					File.WriteAllText(Path.Combine(f.ProfileDir, n), t);
				}
				var p = ProfileOf(f);
				var was = p.States();
				var snap = p.Snapshot();
				_ = (p.ModOrder().Count, p.PluginPaths().Count, p.ActivePlugins().Count, p.PluginMarks().Count);
				p.Dependents(["Output A"]);
				p.SetMods(["Replaced"], ["Output A"]);
				p.DeactivatePlugins(["Output A"]);
				p.EnsureMod("Synthesis Output");
				p.SetMods(["Output A"], []);
				p.ActivatePlugins(["Output A"]);
				p.PlacePlugins([new("OutA.esp", "last_master"), new("OutB.esp", "end")]);
				foreach (var (m, c) in was.Where(s => s.Key is not ("Replaced" or "Output A"))) {
					if (p.States().GetValueOrDefault(m) != c) throw new InvalidOperationException("a mod nobody asked about changed: " + m);
				}
				p.Restore(snap);
				p.UnlistMod("Synthesis Output");
				foreach (var (n, t) in (Dictionary<string, string>)x) {
					if (n != "modlist.txt" && !File.ReadAllBytes(Path.Combine(f.ProfileDir, n)).AsSpan().SequenceEqual(snap[n])) throw new InvalidOperationException(n + " is not as it was put back");
				}
				Mo2Changes.Pane(p.ModOrder());
				Preflight.Whole(Setup.Parse(Encoding.UTF8.GetBytes(setupText), f.SetupFile));
			}),
			("a plugin", () => Bytes(plugin), x => {
				var file = Path.Combine(f.Root, "a.esp");
				File.WriteAllBytes(file, (byte[])x);
				try {
					Plugins.Masters(file);
				} catch (IOException) {
				}
				_ = (Plugins.IsMaster(file), Plugins.LightOrNot(file), Plugins.Kinds(file, false).Count, Plugins.Kinds(file, true).Count);
			}),
			("a save", () => Bytes([.. "TESV_SAVEGAME"u8, 100, 0, 0, 0, 12, 0, 0, 0, 7, 0, 0, 0, 5, 0, .. "Lydia"u8, .. new byte[64]]), x => {
				var file = Path.Combine(f.Root, "saves", "a.ess");
				File.WriteAllBytes(file, (byte[])x);
				SaveHeader.PlayerName(file);
				SaveHeader.SavesPerCharacter(Path.GetDirectoryName(file)!);
			}),
			("a game archive", () => Bytes(archive), x => {
				File.WriteAllBytes(Path.Combine(f.Root, "words", "Data", "Skyrim - Interface.bsa"), (byte[])x);
				GameWords.Read(Path.Combine(f.Root, "words"), _ => "x");
			}),
			("an add-on", () => Json(addOn), x => {
				var file = Path.Combine(f.Root, "add-on.json");
				File.WriteAllText(file, (string)x);
				var wrong = AddOns.Problems((string)x, Path.Combine(f.Mods, "Base Mod"));
				var read = AddOns.Read(file, Path.Combine(f.Mods, "Base Mod"));
				if ((read == null) != (wrong.Count > 0)) throw new InvalidOperationException("read although it has problems, or the other way round: " + string.Join("; ", wrong));
				if (read != null) {
					AddOns.AddToSetup(Setup.RootOf(setupText)!, read, "Test");
				}
			}),
			("a question of an AI app's", () => Json(mcp[any.Next(mcp.Length)]), x => ToolRunner.App.Mcp.Reply((string)x, Path.GetDirectoryName(f.SetupFile)!, (_, _) => ("{}", 0))?.ToJsonString()),
			("a language file", () => Json(words), x => {
				if (ToolRunner.App.WindowWords.Read((string)x, out _) is { } w) {
					ToolRunner.App.WindowWords.Use(w);
					ToolRunner.App.WindowWords.Format("Stop {0} of {1}", 1, 2);
					ToolRunner.App.WindowWords.Use(new Dictionary<string, string>());
				}
			}),
			("what tools say", () => Text(any.Next(3) switch { 0 => synthesis, 1 => lodSaid, _ => crash }), x => {
				var t = (string)x;
				EasyLod.Read(t.Split('\n'));
				var d = new SynthesisStep.LogDigest();
				d.Take(t);
				SynthesisStep.Judge(d, [("Synthesis.esp", DateTime.UtcNow)], DateTime.UtcNow, null);
				SynthesisStep.Failure(t);
				SynthesisStep.Blocked(t);
				XLodGenStep.ErrorOf(t);
				PgPatcherStep.LogSaysDone(t, DateTime.UtcNow);
				PgPatcherStep.Counts(t);
				NemesisStep.Ticked(t);
				InGame.RemainingIn(t);
				InGame.BootPassOver(t.Split('\n'), DateTime.UtcNow);
				foreach (var key in steps) {
					Explain.For(key, t);
				}
				RunnerErrors.Find(t);
				Mo2Instance.Unescape(t);
				BugReport.Mask(t, [("Tama", "<player>")]);
			}),
			("the program's own notes", () => Json("""{"language":"German","theme":"Midnight","width":1200.5,"tools.offered.test":true,"left":-32000}"""), x => {
				File.WriteAllText(Path.Combine(Path.GetDirectoryName(f.SetupFile)!, "output sizes.json"), (string)x);
				File.WriteAllText(Path.Combine(Path.GetDirectoryName(f.SetupFile)!, "tool versions.json"), (string)x);
				var s = Setup.Parse(Encoding.UTF8.GetBytes(setupText), f.SetupFile);
				OutputSizes.Load(s);
				ToolVersions.Load(s);
			}),
			("a theme", () => Json(ToolRunner.App.Theme.ShippedText(any.Next(2) == 0 ? "Midnight" : "Slate")), x => {
				File.WriteAllText(Path.Combine(ToolRunner.App.Theme.Folder, "Fuzz.json"), (string)x);
				OnWindow(() => {
					foreach (var (shown, file) in ToolRunner.App.Theme.List()) {
						ToolRunner.App.Theme.LookOf(shown, file);
						ToolRunner.App.Theme.Apply(shown, false);
					}
					ToolRunner.App.Theme.Apply(ToolRunner.App.Theme.Default, false);
				});
			}),
			("what the window remembers", () => Json("""{"theme":"Midnight","font":"Cinzel","width":1200.5,"height":-7,"left":-32000,"tray":true,"columns":[1,2],"sizes":{"history":{"w":1,"h":1e308}}}"""), x => {
				var file = Path.Combine(f.Root, "window.json");
				File.WriteAllText(file, (string)x);
				ToolRunner.App.UiState.FileForTests = file;
				foreach (var key in new[] { "theme", "font", "width", "height", "left", "tray", "columns", "sizes", "nothing" }) {
					ToolRunner.App.UiState.Fit(ToolRunner.App.UiState.Number(key), 900, 300, 1200);
					ToolRunner.App.UiState.Text(key);
					ToolRunner.App.UiState.Flag(key);
				}
				ToolRunner.App.UiState.Set("width", 5.0);
				ToolRunner.App.UiState.Save();
				Check(JsonNode.Parse(File.ReadAllText(file)) is JsonObject, "what is written reads again");
			}),
		];
		Directory.CreateDirectory(ToolRunner.App.Theme.Folder);
		using var up = new ManualResetEventSlim();
		var windowThread = new Thread(() => {
			var app = new ToolRunner.App.App();
			app.InitializeComponent();
			window = System.Windows.Threading.Dispatcher.CurrentDispatcher;
			up.Set();
			System.Windows.Threading.Dispatcher.Run();
		}) { IsBackground = true };
		windowThread.SetApartmentState(ApartmentState.STA);
		windowThread.Start();
		up.Wait();
		void OnWindow(Action a_do) => window!.Invoke(a_do);
		var clock = Stopwatch.StartNew();
		for (var n = 0L; clock.Elapsed.TotalSeconds < a_seconds; ++n) {
			var (name, make, read) = all[(int)(n % all.Length)];
			var input = make();
			var one = Stopwatch.StartNew();
			string Shown() => input is byte[] b ? Convert.ToHexString(b) : input is Dictionary<string, string> d ? string.Join(" / ", d.Select(v => v.Key + ": " + Plain(v.Value))) : Plain(input.ToString()!);
			// (every letter that does not show, or not as itself, by its number)
			static string Plain(string a_t) => string.Concat(a_t.Select(c => c is >= ' ' and < (char)127 ? c.ToString() : c == '\n' ? "\\n" : c == '\r' ? "\\r" : $"\\u{(int)c:X4}"));
			try {
				read(input);
			} catch (Exception e) when (HasWords(e)) {
				// (said to the player as it is)
			} catch (Exception e) {
				var where = string.Join(" < ", (e.StackTrace ?? "").Split('\n').Where(l => l.Contains("ToolRunner.", StringComparison.Ordinal)).Take(3).Select(l => System.Text.RegularExpressions.Regex.Replace(l.Trim(), @" in .*[\\/]([^\\/]+:line \d+)", " $1")));
				var key = name + ": " + e.GetType().Name + " " + where;
				var had = faults.GetValueOrDefault(key);
				faults[key] = (had.Times == 0 || Shown().Length < had.Input.Length ? Shown() : had.Input, e.Message, had.Times + 1);
			}
			var r = ran.GetValueOrDefault(name);
			ran[name] = (r.Times + 1, Math.Max(r.Slowest, one.Elapsed.TotalMilliseconds), one.Elapsed.TotalMilliseconds > r.Slowest ? Shown() : r.Input, r.All + one.Elapsed.TotalMilliseconds);
			File.WriteAllText(f.SetupFile, setupText);
			foreach (var (list, text) in lists) {
				File.WriteAllText(Path.Combine(f.ProfileDir, list), text);
			}
		}
		foreach (var (name, r) in ran) {
			Console.WriteLine($"{r.Times,7} x {name}, {r.All / r.Times:0} ms, the slowest {r.Slowest:0} ms");
		}
		foreach (var (key, (input, what, times)) in faults.OrderByDescending(x => x.Value.Times)) {
			Console.WriteLine($"FAULT {times} x {key}\n      {what}\n      from: {(input.Length > 2500 ? input[..2500] + " ..." : input)}");
		}
		Console.WriteLine($"{faults.Count} fault(s), seed {a_seed}");
		return faults.Count == 0 ? 0 : 1;
	}
}
