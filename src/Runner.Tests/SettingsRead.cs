// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json.Nodes;
using ToolRunner;
using ToolRunner.Steps;

namespace ToolRunner.Tests;

// Every setting offered and read, setups from elsewhere, the command line, starts Windows answers late
public static partial class Program
{
	// Every setting a step reads off its own settings is one the Settings window can show: written by a new setup, or offered
	// with its default when the step's file does not hold it. Read off the source, so a setting added to a step without its
	// row in the window fails here
	static void T_EverySettingAStepReadsIsOffered()
	{
		var steps = Path.Combine(SourceDir(), "Steps");
		if (!Directory.Exists(steps)) {
			throw new NotNowException($"the source is not at {steps}");
		}
		var reads = new System.Text.RegularExpressions.Regex(@"\ba_s\.(?:Str|Req|Int|Num|Bool|List)\(""(\w+)""");
		var classAt = new System.Text.RegularExpressions.Regex(@"(?m)^public (?:sealed |abstract |static |partial )*class (\w+)(?: : (\w+))?");
		var keyAt = new System.Text.RegularExpressions.Regex(@"string Key => ""(\w+)""");
		// what a new setup writes for the step, or the step cannot run without (the check names it)
		string[] basics = ["executable", "output_mod", "then_move_to_mod", "output_dir", "launch_executable", "exe", "by", "fasterngio_exe", "reads", "dyndolod", "worldspaces",
			"interior_cell", "wait_s", "dyndolod_wait_s", "dyndolod_off", "save", "shader_mod", "settings_mod", "file", "sha", "image", "replaces"];
		HashSet<string> KeysIn(string a_text) => [.. reads.Matches(a_text).Select(m => m.Groups[1].Value)];
		var keysOf = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
		var baseOf = new Dictionary<string, string>(StringComparer.Ordinal);
		var stepOf = new Dictionary<string, string>(StringComparer.Ordinal);
		foreach (var file in Directory.GetFiles(steps, "*.cs")) {
			var text = File.ReadAllText(file);
			var marks = classAt.Matches(text);
			for (var i = 0; i < marks.Count; i++) {
				var body = text[marks[i].Index..(i + 1 < marks.Count ? marks[i + 1].Index : text.Length)];
				var name = marks[i].Groups[1].Value;
				keysOf[name] = KeysIn(body);
				if (marks[i].Groups[2].Success) {
					baseOf[name] = marks[i].Groups[2].Value;
				}
				if (keyAt.Match(body) is { Success: true } k) {
					stepOf[name] = k.Groups[1].Value;
				}
			}
		}
		Check(stepOf.Count >= 13, $"the steps were found in the source ({stepOf.Count}): {string.Join(", ", stepOf.Values)}");
		foreach (var (name, step) in stepOf) {
			var read = new HashSet<string>(keysOf[name], StringComparer.Ordinal);
			if (baseOf.TryGetValue(name, out var parent) && keysOf.TryGetValue(parent, out var theirs)) {
				read.UnionWith(theirs);
			}
			var offered = ToolRunner.App.SettingsPanel.OfferedKeys(step);
			var hidden = read.Where(k => !offered.Contains(k) && !basics.Contains(k)).Order(StringComparer.Ordinal).ToList();
			Check(hidden.Count == 0, $"{step} reads {hidden.Count} setting(s) its page never offers: {string.Join(", ", hidden)}");
		}
		// ... and none is offered that nothing reads (outside the step's class: what its game starts, its launcher and the run read for it)
		var elsewhere = Directory.GetFiles(SourceDir(), "*.cs").Append(Path.Combine(steps, "StepBase.cs")).SelectMany(p => KeysIn(File.ReadAllText(p))).Append("deadline_min").ToHashSet(StringComparer.Ordinal);
		foreach (var (name, step) in stepOf) {
			var read = keysOf[name].Concat(baseOf.TryGetValue(name, out var parent) ? keysOf.GetValueOrDefault(parent, []) : []).Concat(elsewhere).ToHashSet(StringComparer.Ordinal);
			var idle = ToolRunner.App.SettingsPanel.OfferedKeys(step).Where(k => !read.Contains(k) && k != "replaces" && k != ToolRunner.Steps.XLodGenStep.IntoModSetting).Order(StringComparer.Ordinal).ToList();
			Check(idle.Count == 0, $"{step}'s page offers {idle.Count} setting(s) nothing reads: {string.Join(", ", idle)}");
		}
		// What the game steps share: a game start that loads a save (InGame). Each save step is held to what IT reads - the
		// InGame functions its own class calls, and the ones those call - on its own page: a setting both read is on both pages
		var inGameText = File.ReadAllText(Path.Combine(SourceDir(), "InGame.cs"));
		var methodAt = new System.Text.RegularExpressions.Regex(@"(?m)^\t(?:public |internal |private )*static [^\n=;]*?\b(\w+)(?:<[^>\n]*>)?\(");
		var methods = methodAt.Matches(inGameText);
		var bodyOf = new Dictionary<string, string>(StringComparer.Ordinal);
		for (var i = 0; i < methods.Count; i++) {
			var body = inGameText[methods[i].Index..(i + 1 < methods.Count ? methods[i + 1].Index : inGameText.Length)];
			bodyOf[methods[i].Groups[1].Value] = bodyOf.GetValueOrDefault(methods[i].Groups[1].Value, "") + body;
		}
		var callAt = new System.Text.RegularExpressions.Regex(@"\b(\w+)\(");
		HashSet<string> ReadThrough(IEnumerable<string> a_calls)
		{
			var seen = new HashSet<string>(StringComparer.Ordinal);
			var todo = new Stack<string>(a_calls.Where(bodyOf.ContainsKey));
			var keys = new HashSet<string>(StringComparer.Ordinal);
			while (todo.Count > 0) {
				var m = todo.Pop();
				if (!seen.Add(m)) {
					continue;
				}
				keys.UnionWith(KeysIn(bodyOf[m]));
				foreach (var c in callAt.Matches(bodyOf[m]).Select(x => x.Groups[1].Value).Where(bodyOf.ContainsKey)) {
					todo.Push(c);
				}
			}
			return keys;
		}
		var gameSteps = File.ReadAllText(Path.Combine(steps, "GameSteps.cs"));
		var stepClasses = classAt.Matches(gameSteps);
		var inGameAll = new HashSet<string>(StringComparer.Ordinal);
		// (a phase the run itself carries out for a step - the clean save's first half, before every output goes off - calls
		// InGame from the run, not from the step's class: counted for that step too)
		var phases = new System.Text.RegularExpressions.Regex(@"RunPhase\([^,]+,\s*""(\w+)""[^\n]*?\bInGame\.(\w+)\(")
			.Matches(File.ReadAllText(Path.Combine(SourceDir(), "Runner.cs"))).Select(m => (Step: m.Groups[1].Value, Call: m.Groups[2].Value)).ToList();
		Check(phases.Any(p => p is { Step: "cleansave", Call: "Deactivate" }), "the clean save's first half was found in the run: " + string.Join(", ", phases));
		foreach (var (cls, step) in new[] { ("CleanSaveStep", "cleansave"), ("PlaySaveStep", "playsave") }) {
			var at = stepClasses.FirstOrDefault(m => m.Groups[1].Value == cls);
			Check(at != null, $"{cls} was found in the source");
			if (at == null) {
				continue;
			}
			var next = stepClasses.FirstOrDefault(m => m.Index > at.Index)?.Index ?? gameSteps.Length;
			var calls = new System.Text.RegularExpressions.Regex(@"\bInGame\.(\w+)\(").Matches(gameSteps[at.Index..next]).Select(x => x.Groups[1].Value)
				.Concat(phases.Where(p => p.Step == step).Select(p => p.Call));
			var stepReads = ReadThrough(calls);
			// (so the page's own wait is held to it: the clean save's first half reads it before its save)
			Check(stepReads.Contains("settle_s"), $"{step} is found to read its wait before a save (settle_s): taken off its page, that would fail here");
			inGameAll.UnionWith(stepReads);
			var offered = ToolRunner.App.SettingsPanel.OfferedKeys(step);
			var lost = stepReads.Where(k => !offered.Contains(k) && !basics.Contains(k)).Order(StringComparer.Ordinal).ToList();
			Check(lost.Count == 0, $"{step} reads, through the game's own steps, settings its page never offers: {string.Join(", ", lost)}");
		}
		Check(inGameAll.Count >= 6, $"the save steps' settings were found in the source ({inGameAll.Count})");
		var offer = KeysIn(File.ReadAllText(Path.Combine(SourceDir(), "GameMods.cs")));
		Check(offer.Contains("max_offers") && offer.Contains("offer_wait_min"), "Faster Archives' two settings were found in the source");
		foreach (var step in (string[])["cleansave", "playsave", "shaders", "grass"]) {
			var offered = ToolRunner.App.SettingsPanel.OfferedKeys(step);
			Check(offer.All(offered.Contains), $"{step} offers what Faster Archives' wait reads");
		}
		// each has words of its own, never the setting's raw name
		foreach (var step in StepCatalog.DefaultOrder) {
			var bare = ToolRunner.App.SettingsPanel.OfferedKeys(step).Where(k => !ToolRunner.App.SettingsPanel.StepLabels.Contains(ToolRunner.App.SettingsPanel.LabelOf(k, step))).ToList();
			Check(bare.Count == 0, $"{step}: no label for {string.Join(", ", bare)}");
		}
		// the two save steps have no time limit of their own, so none is offered; every other step's is
		Check(!ToolRunner.App.SettingsPanel.OfferedKeys("cleansave").Contains("deadline_min") && !ToolRunner.App.SettingsPanel.OfferedKeys("playsave").Contains("deadline_min") &&
		      ToolRunner.App.SettingsPanel.OfferedKeys("grass").Contains("deadline_min"), "a time limit is offered where one is read");
		Equal("Wait after the teleport (seconds)", ToolRunner.App.SettingsPanel.LabelOf("settle_s", "playsave"), "the save steps' wait is named for what it is");
		Equal("Wait before closing (seconds)", ToolRunner.App.SettingsPanel.LabelOf("settle_s", "shaders"), "the shader step's too");
		Check(ToolRunner.App.SettingsPanel.OfferedKeys("playsave").Contains("save") && ToolRunner.App.SettingsPanel.LabelOf("save", "playsave") != ToolRunner.App.SettingsPanel.LabelOf("save", "cleansave"),
			"the final save's own save is offered, under words of its own");
	}

	static void T_EveryRefusalIsInTheCatalog()
	{
		Equal(RunnerErrors.All.Count, RunnerErrors.All.Select(e => e.Code).Distinct().Count(), "one code per entry");
		// The window shows what to do under the tool's message alone: it may not lean on the explanation, which stands in the wiki's table
		var leans = new System.Text.RegularExpressions.Regex(@"^(Close|Open|Start|Update|Read|Stop) (it|that|them)\b|lines of that (file|log)|(reason|named|setting) after it\b|untick it, or|^(Its|Choose in its|Finish the work in it)\b");
		Equal("", string.Join(", ", RunnerErrors.All.Where(e => leans.IsMatch(e.Todo)).Select(e => e.Code)), "what to do says by itself what it means");
		Check(RunnerErrors.All.All(e => System.Text.RegularExpressions.Regex.IsMatch(e.Code, @"^TR-\d{3}$") && e.What.Length > 20 && e.Todo.Length > 20 && e.Any.All(a => a.Trim().Length >= 6)),
			"each entry has its code, says what it means and what to do, and is found by real words");
		// what the engine words elsewhere and hands on as a refusal: the plan, Mod Organizer, the setup's own problems, the last run's record
		using var f = new FakeMo2();
		var setup = f.WriteSetup(("landscapefixer", new JsonObject { ["output_mod"] = "Output A" }), ("cleansave", []), ("dyndolod", new JsonObject { ["output_mod"] = "Output B" }));
		var said = new List<string>();
		void Thrown(Action a_act)
		{
			try {
				a_act();
			} catch (Exception e) when (e is ArgumentException or IOException) {
				said.Add(e.Message);
			}
		}
		Thrown(() => Runner.Plan(setup, "nosuchstep", null, null));
		Thrown(() => Runner.Plan(setup, null, "dyndolod", "landscapefixer"));
		setup.Root["newGame"] = true;
		Thrown(() => Runner.Plan(setup, "cleansave", null, null));
		Thrown(() => Mo2Instance.Load(Path.Combine(f.Root, "nowhere", "ModOrganizer.exe"), null));
		Equal(4, said.Count, "the four were refused: " + string.Join(" | ", said));
		said.AddRange(Setup.FromJson(new JsonObject()).Problems());
		said.AddRange(Setup.FromJson(new JsonObject { ["mo2"] = new JsonObject { ["exe"] = "x", ["profile"] = "p" }, ["backups"] = "relative folder", ["newGame"] = true,
			["steps"] = new JsonArray(new JsonObject { ["step"] = "cleansave" }, new JsonObject { ["step"] = "cleansave" }, new JsonObject { ["step"] = "snowfixer" },
				new JsonObject { ["step"] = "nosuchstep", ["settings"] = new JsonObject { ["output_mod"] = @"..\outside" } }) }).Problems());
		said.AddRange(Setup.FromJson(new JsonObject { ["steps"] = new JsonArray(new JsonObject { ["step"] = "synthesis", ["on"] = false }) }).Problems());
		// a plugin place without both its names is refused at the check, and never read as a rule (it threw at the put-back's end)
		var badPlace = Setup.FromJson(new JsonObject { ["placement"] = JsonNode.Parse("[[null, \"Skyrim.esm\"], [\"Only.esp\"], [\"\", \"Skyrim.esm\"], [\"Mine.esp\", \"  \"], [1, \"Skyrim.esm\"], [\"Mine.esp\", true], [\"Mine.esp\", \"Skyrim.esm\"]]") });
		Check(badPlace.Placement.Count == 1 && badPlace.Placement[0].ToString().Contains("Mine.esp", StringComparison.Ordinal), "only the whole entry is a plugin place");
		said.AddRange(badPlace.Problems().Where(p => p.Contains("placement", StringComparison.Ordinal)));
		Check(said[^1].Contains("placement", StringComparison.Ordinal), "and the check names the others");
		Check(said.Count >= 15, "the setup's own problems were all met: " + string.Join(" | ", said));
		// a blocked start, as a run says it
		var notes = Path.Combine(Runner.RunsDir(f.Data), "2026-01-01 00-00-00 Test");
		Directory.CreateDirectory(notes);
		File.WriteAllText(Path.Combine(notes, "journal.json"), "{ not a record");
		said.Add(Runner.CheckStart(new RunRequest(f.SetupFile, f.Data)).Why);
		Check(said[^1].Contains("is damaged", StringComparison.Ordinal), "a damaged record of the last run refuses a start: " + said[^1]);
		var none = said.Where(s => RunnerErrors.Find(s) == null).ToList();
		Check(none.Count == 0, "no catalog entry for: " + string.Join(" | ", none));

		var core = SourceDir();
		if (!Directory.Exists(core)) {
			throw new NotNowException($"the source scan skipped: the source is not at {core}");
		}
		var missing = RefusalsNotInTheCatalog(core, out var seen);
		Check(seen >= 60, $"the scan found the engine's refusals ({seen})");
		Check(missing.Count == 0, $"{missing.Count} refusal(s) with no catalog entry (RunnerErrors.cs) - " + string.Join(" || ", missing.Take(6)));
	}

	// a step's numbers come out of a file anyone may have written: one below zero is the step's own default, minutes are one at least
	static void T_AStepsNumbersAreHeldToWhatTheWindowAllows()
	{
		var s = new StepSettings(new JsonObject { ["start_min"] = -5, ["wait_s"] = -1, ["quiet_min"] = 0, ["idle_s"] = 0, ["crash_wait_min"] = -2.5, ["offer_wait_min"] = 0.02,
			["min_files"] = 0, ["max_restarts"] = 7, ["build_min"] = 2.9 });
		Equal(8, s.Int("start_min", 8), "minutes below zero: the default");
		Equal(60, s.Int("wait_s", 60), "seconds below zero: the default");
		Equal(1, s.Int("quiet_min", 5), "no minutes at all: one minute");
		Equal(0, s.Int("idle_s", 45), "no seconds is a number");
		Equal(0, s.Int("min_files", 100), "and so is no file");
		Equal(7, s.Int("max_restarts", 3), "a number as it stands");
		Equal(2, s.Int("build_min", 15), "a number with a fraction, where a whole one is read: its whole part");
		Equal(30.0, s.Num("crash_wait_min", 30), "a wait below zero: the default");
		Equal(0.02, s.Num("offer_wait_min", 30), "a part of a minute stands");
		Equal(15, s.Int("not there", 15), "what the file does not hold: the default");
		Equal(TimeSpan.FromMinutes(1), new StepSettings(new JsonObject { ["deadline_min"] = 0 }).Deadline(60), "a time limit of none is one minute");
		Equal(TimeSpan.FromMinutes(60), new StepSettings(new JsonObject { ["deadline_min"] = -3 }).Deadline(60), "one below zero is the step's own");
		// what Settings writes into the setup it shows: a whole number as a long, any other as a double
		var typed = new JsonObject { ["keepBackups"] = JsonValue.Create(20L), ["minFreeGb"] = JsonValue.Create(35L), ["guidedReminderMin"] = JsonValue.Create(2.5), ["idleMinutes"] = 4,
			["name"] = "a word", ["far"] = JsonValue.Create(5_000_000_000L) };
		Equal(20, Setup.Int(typed, "keepBackups"), "a whole number typed in Settings is that number before the setup is loaded again");
		Equal(35.0, Setup.Num(typed, "minFreeGb"), "... asked for either way");
		Equal(2.5, Setup.Num(typed, "guidedReminderMin"), "a number with a fraction");
		Equal(2, Setup.Int(typed, "guidedReminderMin"), "... and its whole part");
		Equal(4, Setup.Int(typed, "idleMinutes"), "a number the code put there");
		Equal(4.0, Setup.Num(typed, "idleMinutes"), "... asked for as one with a fraction");
		Check(Setup.Int(typed, "name") == null && Setup.Num(typed, "name") == null && Setup.Int(typed, "none") == null, "a word, and nothing, are no number");
		Check(Setup.Int(typed, "far") == null && Setup.Num(typed, "far") == 5_000_000_000d, "a number past what a whole one holds is none where a whole one is asked for");
		var read = Setup.RootOf("""{ "keepBackups": 20, "guidedReminderMin": 2.5, "name": "seven" }""")!;
		Check(Setup.Int(read, "keepBackups") == 20 && Setup.Num(read, "keepBackups") == 20d && Setup.Num(read, "guidedReminderMin") == 2.5 && Setup.Int(read, "name") == null,
			"read from a file, the same answers");
		Equal(20, new StepSettings(new JsonObject { ["min_files"] = JsonValue.Create(20L) }).Int("min_files", 100), "a step's number typed in Settings too");
		// written by hand: quotes round a number or a switch, one name where a list is read, a number past every time
		var hand = Setup.RootOf("""
			{ "deadline_min": "90", "wait_s": " 45 ", "crash_wait_min": "2.5", "on": "false", "newGame": "True", "replaces": "Old Output", "enable_during": ["A", "B", ""],
			  "word": "ninety", "comma": "1,5", "nan": "NaN", "far": "1e400", "huge": 1e300, "list": 7, "empty": "  ", "yes": "yes" }
			""")!;
		Check(Setup.Int(hand, "deadline_min") == 90 && Setup.Int(hand, "wait_s") == 45 && Setup.Num(hand, "crash_wait_min") == 2.5, "a number in quotes is that number");
		Check(Setup.Bool(hand, "on") == false && Setup.Bool(hand, "newGame") == true, "a switch in quotes is that switch");
		Check(Setup.Bool(hand, "yes") == null && Setup.Bool(hand, "deadline_min") == null && Setup.Bool(hand, "none") == null, "any other word is no switch");
		Check(Setup.Num(hand, "word") == null && Setup.Num(hand, "comma") == null && Setup.Num(hand, "nan") == null && Setup.Num(hand, "far") == null && Setup.Num(hand, "empty") == null,
			"a word, a comma, and what is no number are none");
		Equal("Old Output", string.Join("|", Setup.List(hand, "replaces")), "one name where a list is read is a list of it");
		Equal("A|B", string.Join("|", Setup.List(hand, "enable_during")), "a list as before");
		Check(Setup.List(hand, "list").Count == 0 && Setup.List(hand, "empty").Count == 0 && Setup.List(hand, "none").Count == 0, "a number, blanks and nothing are no list");
		Equal(30.0, new StepSettings(hand).Num("huge", 30), "a wait past every time: the default");
		Equal(TimeSpan.FromMinutes(90), new StepSettings(hand).Deadline(60), "the time limit in quotes is the step's");
		var byHand = Setup.FromJson(new JsonObject { ["beforeRun"] = "start.bat", ["steps"] = new JsonArray(new JsonObject { ["step"] = "texgen", ["on"] = "false" }) });
		Check(!byHand.Steps[0].On, "a step switched \"false\" is off");
		Equal(1, SetupShare.Share(byHand, "1.0", []).Removed.Count(r => r.Contains("beforeRun", StringComparison.Ordinal)), "one command given as a word is named when the setup is shared");
		Equal(1, byHand.TakeOutCommands(), "... and taken out of a setup that is brought in");
		Check(Setup.Num(Setup.RootOf("""{ "far": 1e400 }""")!, "far") == null, "a number past what a number holds is none");
		bool Due(double a_every) => ToolRunner.App.MainViewModel.ReminderDue(a_every, new DateTime(2026, 1, 1), new DateTime(2026, 1, 1, 0, 5, 0));
		Check(!Due(1e300) && !Due(double.NaN) && !Due(0) && !Due(6) && Due(5) && Due(1), "a reminder every 1e300 minutes is never due, and no error");
	}

	// a shader log is asked by what it says, kept as it grows: the answer is the whole log's, and the log itself is never kept
	static void T_AShaderLogIsKeptAsWhatItSays()
	{
		static ShaderStep.Look Of(string a_text, int a_files = 500) => new(a_text, a_files, 400, TimeSpan.FromSeconds(40), TimeSpan.FromSeconds(40), 0.2, 6.0, TimeSpan.FromSeconds(40), true);
		var noise = string.Concat(Enumerable.Range(0, 3000).Select(i => $"[12:00:{i % 60:00}.000] [info] compiled shader {i} in 12 ms\n"));
		var timing = string.Concat(Enumerable.Range(0, 500).Select(i => $"[12:01:{i % 60:00}.000] [info] [ShaderTiming] slow shader {i}: 900 ms, remaining={500 - i}\n"));
		// Open Shaders: its own lines open and close a compile
		var open = "Open Shaders 2.20.0\nLoading Settings Complete\n" + noise + "[12:00:05] Shader compilation started\n" + noise;
		var closed = open + "[12:20:00] Shader compilation completed in 1200 s\n";
		// Bottled Shaders: a count of what is left
		var counting = "Loaded theme\n" + noise + timing;
		var counted = counting + "[12:30:00.000] [info] [ShaderTiming] slow shader: 900 ms, remaining=0\n";
		foreach (var (name, log) in new[] { ("a compile still open", open), ("a compile that closed", closed), ("a count still above none", counting), ("a count at none", counted),
			         ("a shader mod that stood down", "Incompatible DLL found: Remove it to use this mod\n" + noise), ("a log that says nothing", noise) }) {
			// fed as it grows: in pieces that end anywhere, the last line not yet whole at some looks
			var digest = new ShaderStep.LogDigest();
			var whole = "";
			for (var at = 0; at < log.Length; at += 7919) {
				var piece = log[at..Math.Min(log.Length, at + 7919)];
				var before = whole.Length - (whole.LastIndexOf('\n') + 1);
				whole += piece;
				// (the lines this piece made whole: from the end of the last whole line before it to the last line end now)
				var from = whole.Length - piece.Length - before;
				var end = whole.LastIndexOf('\n') + 1;
				if (end > from) {
					digest.Take(whole[from..end]);
				}
				var text = digest.TextWith(whole[end..]);
				Equal(ShaderStep.Done(Of(whole), 50, TimeSpan.FromMinutes(5), TimeSpan.FromSeconds(30)), ShaderStep.Done(Of(text), 50, TimeSpan.FromMinutes(5), TimeSpan.FromSeconds(30)),
					$"{name}, {whole.Length} letters in: is the compile over - asked of what is kept as of the whole log");
				Equal(InGame.RemainingIn(whole), InGame.RemainingIn(text), $"{name}: the last count of what is left");
			}
			var kept = digest.Text;
			Check(kept.Length < 60_000 && kept.Length <= log.Length, $"{name}: what is kept stays small ({kept.Length} letters of {log.Length})");
			Equal(System.Text.RegularExpressions.Regex.IsMatch(log, "Loading Settings Complete|Loaded theme|Shader compilation started|ShaderTiming"),
				System.Text.RegularExpressions.Regex.IsMatch(kept, "Loading Settings Complete|Loaded theme|Shader compilation started|ShaderTiming"), $"{name}: whether the shader mod shows it runs");
			Equal(System.Text.RegularExpressions.Regex.Match(log, @"^.*(Incompatible DLL|Remove it to use|disabled itself|will not run).*$", System.Text.RegularExpressions.RegexOptions.Multiline).Value,
				System.Text.RegularExpressions.Regex.Match(kept, @"^.*(Incompatible DLL|Remove it to use|disabled itself|will not run).*$", System.Text.RegularExpressions.RegexOptions.Multiline).Value,
				$"{name}: the line it stood down with");
			digest.Restart();
			Equal("", digest.Text, "a log that began anew is asked anew");
		}
		// the reader that feeds it: only what a look found new, the log never kept
		var dir = Path.Combine(Path.GetTempPath(), "Tool Runner tests", "digest " + Guid.NewGuid().ToString("N")[..8]);
		Directory.CreateDirectory(dir);
		try {
			var file = Path.Combine(dir, "shader.log");
			File.WriteAllText(file, "first line\nsecond li");
			var reader = new GrowingText { KeepAll = false };
			Equal("first line\n", reader.Read(file), "the first look: every whole line");
			Check(reader.Restarted && reader.Added == "first line\n" && reader.Unfinished == "second li", "... told as a new beginning, with the line still being written apart");
			File.AppendAllText(file, "ne\nthird\n");
			Equal("second line\nthird\n", reader.Read(file), "the next look: only what it found new");
			Check(!reader.Restarted && reader.Unfinished == "", "... and no new beginning");
			Equal("", reader.Read(file), "a look that finds nothing new gives nothing");
			File.WriteAllText(file, "another log\n");
			Equal("another log\n", reader.Read(file), "a file that was replaced is read from its start");
			Check(reader.Restarted, "... and told as a new beginning");
			// files counted, summed and dated off the walk itself
			File.WriteAllBytes(Path.Combine(dir, "five.bin"), new byte[5]);
			Directory.CreateDirectory(Path.Combine(dir, "sub"));
			File.WriteAllBytes(Path.Combine(dir, "sub", "seven.bin"), new byte[7]);
			Equal(3, Files.CountFiles(dir), "every file under a folder is counted");
			Equal(Files.Under(dir).Sum(f => f.Length), Files.SizeOf(dir), "their sizes add up to what the files themselves say");
			Equal(Files.Under(dir).Max(f => f.LastWriteTimeUtc), Files.NewestWrite(dir), "and the newest of them is found");
			Equal(0, Files.CountFiles(Path.Combine(dir, "not there")), "a folder that is not there holds none");
		} finally {
			Directory.Delete(dir, true);
		}
	}

	// a run's record holds what the run wrote, never what is worked out from it at the moment it is asked: who is alive is
	// a question to Windows, and a record that stored the answer stored it out of date
	static void T_ARecordHoldsWhatWasWrittenNotWhatIsWorkedOut()
	{
		var dir = Path.Combine(Path.GetTempPath(), "Tool Runner tests", "record " + Guid.NewGuid().ToString("N")[..8], "2026-11-01 10-00-00 worked out");
		Directory.CreateDirectory(dir);
		try {
			var j = new Journal { Id = Path.GetFileName(dir), Folder = dir, SetupName = "worked out", Started = DateTime.Now, State = RunState.Running, Pid = Environment.ProcessId,
				Steps = [new StepRecord { Key = "texgen", State = StepState.Running }] };
			j.Save();
			var text = File.ReadAllText(j.File);
			Check(!text.Contains("OwnerAlive", StringComparison.Ordinal) && !text.Contains("Unfinished", StringComparison.Ordinal) && !text.Contains("\"Live\"", StringComparison.Ordinal),
				"none of the three worked-out answers is in the file");
			Check(text.Contains("\"State\": \"Running\"", StringComparison.Ordinal) && text.Contains("\"Pid\"", StringComparison.Ordinal), "what they are worked out from is");
			var read = Journal.Load(dir);
			Check(read.Unfinished && read.Live, "read back, a run that is going is unfinished and live");
			// a record an older version wrote still names them - with answers of the moment it was saved: they are passed over
			// (the run's own state, at the record's top level - a step's state further in stays as it is)
			File.WriteAllText(j.File, text.Replace("\n  \"State\": \"Running\"", "\n  \"State\": \"Finished\", \"Unfinished\": true, \"OwnerAlive\": true", StringComparison.Ordinal).
				Replace("\"Pid\": " + Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture), "\"Pid\": 0", StringComparison.Ordinal));
			var old = Journal.Load(dir);
			Check(old.State == RunState.Finished && !old.Unfinished && !old.OwnerAlive, "an older record's stored answers are not believed: the run finished, and nobody owns it");
		} finally {
			Directory.Delete(Path.GetDirectoryName(dir)!, true);
		}
	}

	// the window's look: every run folder is asked about only when something says a record changed - where the folder is watched
	static void T_ALookDoesNotWalkEveryRunFolderWhileNothingChanged()
	{
		using var f = new FakeMo2();
		var runs = Runner.RunsDir(f.Data);
		Journal Record(string a_id, RunState a_state)
		{
			var j = new Journal { Id = a_id, Folder = Path.Combine(runs, a_id), SetupFile = f.SetupFile, SetupName = "walk", Started = DateTime.Now, State = a_state,
				Steps = [new StepRecord { Key = "texgen", State = StepState.Done }] };
			Directory.CreateDirectory(j.Folder);
			j.Save();
			return j;
		}
		var first = Record("2026-11-01 10-00-00 walk", RunState.Finished);
		Record("2026-11-02 10-00-00 walk", RunState.Finished);
		var every = JournalCache.WholeEvery;
		try {
			// a command: nothing watches, every read is whole
			var plain = new JournalCache(runs);
			Equal(2, plain.Read().Count, "both records");
			_ = plain.Read();
			Equal(2, plain.WholeReads, "with no watcher every read looks at every run folder, as it always did");
			// the window: watched
			var cache = new JournalCache(runs) { Watched = true };
			Equal(2, cache.Read().Count, "both records, read whole the first time");
			for (var i = 0; i < 5; ++i) {
				Equal(2, cache.Read().Count, "... and handed out again");
			}
			Equal(1, cache.WholeReads, "while nothing changed the run folders are not looked at again");
			var handed = cache.Read();
			handed.Clear();
			Equal(2, cache.Read().Count, "what a caller does to the list it was handed is its own");
			// this process writes a record (an undo, a put-back): seen at once, without the watcher's word
			first.Undone = true;
			first.Save();
			Check(cache.Read().First(j => j.Id == first.Id).Undone && cache.WholeReads == 2, "a record this process wrote is read at the very next look");
			// a run folder comes: the runs folder's own time says so
			var third = Record("2026-11-03 10-00-00 walk", RunState.Finished);
			Equal(3, cache.Read().Count, "a new run is there at the next look");
			var wholeNow = cache.WholeReads;
			_ = cache.Read();
			Equal(wholeNow, cache.WholeReads, "... and then nothing is looked at again");
			// another program changed a record: the watcher says so
			cache.Touch();
			_ = cache.Read();
			Equal(wholeNow + 1, cache.WholeReads, "the watcher's word makes the next look a whole one");
			// a run folder goes
			Directory.Delete(third.Folder, true);
			Equal(2, cache.Read().Count, "a run that is gone is gone at the next look");
			// the trusted time over: looked at whole again, watcher or not
			JournalCache.WholeEvery = TimeSpan.Zero;
			wholeNow = cache.WholeReads;
			Thread.Sleep(20);
			_ = cache.Read();
			Equal(wholeNow + 1, cache.WholeReads, "past the trusted time every run folder is looked at again");
		} finally {
			JournalCache.WholeEvery = every;
		}
		// the look's pace
		Equal(TimeSpan.FromSeconds(1), ToolRunner.App.MainWindow.Pace(true, false, true, false), "something going: every second, wherever the window is");
		Equal(TimeSpan.FromSeconds(3), ToolRunner.App.MainWindow.Pace(false, false, false, true), "nothing going, the program in front");
		Equal(TimeSpan.FromSeconds(10), ToolRunner.App.MainWindow.Pace(false, false, false, false), "another program in front");
		Equal(TimeSpan.FromSeconds(20), ToolRunner.App.MainWindow.Pace(false, true, false, true), "minimised");
		Equal(TimeSpan.FromSeconds(20), ToolRunner.App.MainWindow.Pace(false, false, true, true), "the player's own game running");
	}

	// two tools set to write into one output mod: refused before anything is switched - but the terrain LOD and its roads are one output
	static void T_TwoToolsWithOneOutputModAreRefused()
	{
		static JsonObject Step(string a_key, string a_setting, string a_mod, bool a_on = true) =>
			new() { ["step"] = a_key, ["on"] = a_on, ["settings"] = new JsonObject { [a_setting] = a_mod } };
		var one = Setup.FromJson(new JsonObject { ["steps"] = new JsonArray(Step("synthesis", "output_mod", "My Outputs"), Step("xlodgen", "output_mod", "Terrain"),
			Step("acmos", "then_move_to_mod", "terrain"), Step("texgen", "output_mod", "my outputs"), Step("dyndolod", "output_mod", "DynDOLOD Output"), Step("pandora", "output_mod", "My Outputs", false)) });
		var all = one.EnabledSteps.Select(s => s.Key).ToList();
		var found = Preflight.SharedOutputs(one, all).ToList();
		Equal(1, found.Count, "one pair shares a mod; the terrain LOD and its roads are one output, and a step that is off writes nothing: " + string.Join(" | ", found.Select(i => i.Text)));
		Check(found[0].Blocking && found[0].Text.StartsWith(StepCatalog.Name("synthesis") + " and " + StepCatalog.Name("texgen") + " have the same output mod, \"My Outputs\"", StringComparison.Ordinal),
			"both are named, with the mod: " + found[0].Text);
		Equal("TR-324", RunnerErrors.Find(found[0].Text)?.Code, "... and it comes with what to do");
		Equal(0, Preflight.SharedOutputs(one, ["texgen", "dyndolod"]).Count(), "a run of only one of the two is no clash");
		// a shader cache's own output mod counts too: two caches set to one mod, or a cache set to another step's output
		static JsonObject Caches(params string[] a_outputs) => new() { ["step"] = "shaders", ["on"] = true, ["settings"] = new JsonObject {
			["caches"] = new JsonArray([.. a_outputs.Select(o => (JsonNode)new JsonObject { ["shader_mod"] = "Shaders " + o, ["output_mod"] = o })]) } };
		var twoCaches = Setup.FromJson(new JsonObject { ["steps"] = new JsonArray(Caches("Shader Cache", "shader cache")) });
		var cacheFound = Preflight.SharedOutputs(twoCaches, ["shaders"]).ToList();
		Check(cacheFound.Count == 1 && cacheFound[0].Text.StartsWith(StepCatalog.Name("shaders") + " have the same output mod", StringComparison.Ordinal),
			"two caches with one output mod: " + string.Join(" | ", cacheFound.Select(i => i.Text)));
		var cacheAndStep = Setup.FromJson(new JsonObject { ["steps"] = new JsonArray(Caches("Shared Output"), Step("synthesis", "output_mod", "Shared Output")) });
		Equal(1, Preflight.SharedOutputs(cacheAndStep, ["shaders", "synthesis"]).Count(), "a cache and another step with one output mod");
		Equal(0, Preflight.SharedOutputs(Setup.FromJson(new JsonObject { ["steps"] = new JsonArray(Caches("One", "Two")) }), ["shaders"]).Count(), "two caches of their own");
		// what a pattern without {output} makes of a new setup's names
		Equal(SetupMaker.OutputName("{profile} outputs", "TexGen Output", "P"), SetupMaker.OutputName("{profile} outputs", "DynDOLOD Output", "P"), "a pattern without {output} names every output alike");
	}

	// what a setup starts on this PC by itself is listed, and marked so that the window asks about it once
	static void T_WhatASetupStartsIsListedAndMarked()
	{
		var s = Setup.FromJson(new JsonObject {
			["mo2"] = new JsonObject { ["exe"] = @"D:\MO2\ModOrganizer.exe", ["profile"] = "P" }, ["beforeRun"] = new JsonArray("first.bat"), ["afterRun"] = "last.bat",
			["steps"] = new JsonArray(
				new JsonObject { ["step"] = "xlodgen", ["on"] = true, ["settings"] = new JsonObject { ["exe"] = @"D:\Tools\xLODGenx64.exe", ["output_mod"] = "xLODGen Output", ["executable"] = "xLODGen" } },
				new JsonObject { ["step"] = "texgen", ["on"] = false, ["settings"] = new JsonObject { ["wrapper"] = @"D:\Tools\wrap.cmd", ["deadline_min"] = 30 } }) }, @"D:\Data\Setups\Mine.json");
		var lines = s.Starts();
		Equal(@"Mod Organizer: D:\MO2\ModOrganizer.exe|a command before each run: first.bat|a command after each run: last.bat|" +
			StepCatalog.Name("xlodgen") + @" (exe): D:\Tools\xLODGenx64.exe|" + StepCatalog.Name("xlodgen") + " (Mod Organizer's entry): xLODGen|" +
			StepCatalog.Name("texgen") + @" (wrapper): D:\Tools\wrap.cmd", string.Join("|", lines),
			"Mod Organizer, its commands, each program a step names and each entry of Mod Organizer's list it starts - of a step that is off too");
		var mark = s.StartsMark();
		((JsonObject)s.Root["steps"]![1]!)["on"] = true;
		((JsonObject)s.Root["steps"]![0]!["settings"]!)["output_mod"] = "Another Output";
		s.Root["minFreeGb"] = 30;
		Equal(mark, s.StartsMark(), "a step switched, a mod's name, a number: what it starts is the same, and so is its mark");
		var steps = (JsonArray)s.Root["steps"]!;
		var second = steps[1]!;
		steps.RemoveAt(1);
		steps.Insert(0, second);
		Equal(mark, s.StartsMark(), "a step moved starts nothing new");
		// an add-on step starts the program its mod brings, as it was allowed: another one, or a leave for all of them, is asked about
		steps.Add(new JsonObject { ["step"] = AddOns.KeyPrefix + "My Patcher", ["on"] = true, ["settings"] = new JsonObject { ["sha"] = "0123456789ABCDEF", ["output_mod"] = "X" } });
		var withAddOn = s.StartsMark();
		Check(withAddOn != mark && s.Starts().Single(l => l.Contains("My Patcher", StringComparison.Ordinal)).Contains("0123456789AB", StringComparison.Ordinal), "an add-on is among what it starts: " + string.Join(" | ", s.Starts()));
		steps[2]!["settings"]!["sha"] = "FEDCBA9876543210";
		Check(s.StartsMark() != withAddOn, "another file allowed is another mark");
		steps.RemoveAt(2);
		foreach (var leave in new[] { AddOns.NoAskSetting, Setup.AiSetting }) {
			s.Root[leave] = false;
			Equal(mark, s.StartsMark(), leave + " switched off is nothing");
			s.Root[leave] = true;
			Check(s.StartsMark() != mark, leave + " is asked about");
			s.Root.Remove(leave);
		}
		s.Root["afterRun"] = "other.bat";
		Check(s.StartsMark() != mark, "another command is another mark");
		Equal("starts.allowed.mine", ToolRunner.App.MainViewModel.StartsAllowedKey(s.File), "kept per setup, by its file's name");
		Equal(2, s.TakeOutCommands(), "brought in from elsewhere, its commands go");
		s.TakeOutWhatStartsPrograms();
		// (a step's entry of Mod Organizer's list stays: it names only a program the player put on that list, and the step needs
		// it - so the setup still asks before it starts it)
		Equal(StepCatalog.Name("xlodgen") + " (Mod Organizer's entry): xLODGen", string.Join("|", s.Starts()), "... and its programs: only its step's entry is left, and asked about");
		Equal(0, Setup.FromJson(new JsonObject { ["steps"] = new JsonArray() }).Starts().Count, "a setup with nothing in it starts nothing");
		// a program a step starts is one by the setting's name, whatever its file is called
		var odd = Setup.FromJson(new JsonObject { ["steps"] = new JsonArray(new JsonObject { ["step"] = "synthesis", ["settings"] = new JsonObject {
			["exe_path"] = @"D:\Tools\Synthesis\Synthesis", ["fasterngio_exe"] = @"D:\Tools\ngio.bin", ["output_mod"] = "Synthesis Output", ["note"] = "a saver.scr", ["image"] = "Synthesis.exe" } }) });
		Equal(3, odd.Starts().Count, "Synthesis's own program path, a program under any name, a value that ends like one: " + string.Join(" | ", odd.Starts()));
		Check(!odd.Starts().Any(l => l.Contains("(image)", StringComparison.Ordinal)), "the name a tool's process runs under starts nothing, and is not listed");
		Equal(4, odd.TakeOutWhatStartsPrograms().Count, "... and each is taken out of a setup that is brought in (that name with them, as before)");
		Equal("Synthesis Output", Setup.Str(odd.Steps[0].Settings, "output_mod"), "what names no program stays");
	}

	// a setup file from another player: brought in with nothing left that starts a program here, under a name that is free
	static void T_ASetupFromElsewhereIsBroughtInUnderAFreeName()
	{
		var dir = Path.Combine(Path.GetTempPath(), "Tool Runner tests", "bring in " + Guid.NewGuid().ToString("N")[..8]);
		Directory.CreateDirectory(dir);
		try {
			var from = Path.Combine(dir, "Their Setup (shared).json");
			File.WriteAllText(from, """
				{ "name": "Their Setup", "mo2": { "exe": "C:\\Their\\ModOrganizer.exe", "profile": "Default" }, "backups": "C:\\Their\\Backups", "beforeRun": "start.bat",
				  "steps": [ { "step": "texgen", "settings": { "executable": "TexGen", "exe": "C:\\Their\\TexGenx64.exe", "output_mod": "TexGen Output" } } ] }
				""");
			var setups = Path.Combine(dir, "Setups");
			var first = SetupShare.BringIn(from, null, setups);
			Check(first.File == Path.Combine(setups, "Their Setup.json") && File.Exists(first.File), "brought in under its own name: " + string.Join(" | ", first.Lines));
			var read = Setup.Load(first.File!);
			Check(read.Mo2Exe == "" && read.BeforeRun.Count == 0 && read.BackupDir == "" && Setup.Str(read.Steps[0].Settings, "exe") == null, "nothing in it starts a program or names a path of the other PC");
			Equal("TexGen Output", Setup.Str(read.Steps[0].Settings, "output_mod"), "what is no path and no program stays");
			Check(first.Lines.Any(l => l.Contains("the setup's 1 command(s)", StringComparison.Ordinal)) && first.Lines.Any(l => l.StartsWith("taken out", StringComparison.Ordinal)),
				"what went is said: " + string.Join(" | ", first.Lines));
			var again = SetupShare.BringIn(from, null, setups);
			Check(again.File == null && !again.NoName && again.Lines[0].StartsWith("a setup with that name exists", StringComparison.Ordinal), "a name that is taken is said, and nothing is written");
			var free = SetupShare.BringIn(from, null, setups, true);
			Equal<string?>(Path.Combine(setups, "Their Setup (2).json"), free.File, "the window brings it in under the next free name");
			Equal("Their Setup (2)", Setup.Load(free.File!).Name, "... which is its name inside too");
			Equal<string?>(Path.Combine(setups, "Their Setup (3).json"), SetupShare.BringIn(from, null, setups, true).File, "and the one after it");
			Equal<string?>(Path.Combine(setups, "Mine.json"), SetupShare.BringIn(from, "Mine", setups).File, "a name given for it");
			var kept = SetupShare.BringIn(from, "Kept Here", setups, false, dir);
			Check(Setup.Load(kept.File!).BackupDir == Path.Combine(dir, "Backups") && Setup.Str(Setup.Load(kept.File!).Root, "scratch") == Path.Combine(dir, "Scratch") &&
				kept.Lines.Any(l => l.Contains("where a new setup keeps them", StringComparison.Ordinal)), "its backups and scratch are this program's own, as a new setup's are");
			var store = SetupShare.BringIn(from, "output sizes", setups);
			Check(store.File == null && store.NoName && !File.Exists(Path.Combine(setups, "output sizes.json")), "the name of one of the program's own files is no setup's name");
			Equal<string?>(Path.Combine(setups, "output sizes (2).json"), SetupShare.BringIn(from, "output sizes", setups, true).File, "... the window gives it the next free one");
			var none = SetupShare.BringIn(from, "..", setups);
			Check(none.File == null && none.NoName, "a name with nothing plain in it");
			// brought in from the New setup box: for the Mod Organizer and profile picked there, its outputs named after that profile
			File.WriteAllText(from, """
				{ "name": "Friend", "mo2": { "exe": "", "profile": "Their Profile" }, "outputPattern": "{output} - {profile}", "lodOutputs": ["DynDOLOD Output - Their Profile", "Kept As It Is"],
				  "steps": [ { "step": "texgen", "settings": { "output_mod": "TexGen Output - Their Profile", "disable_during": ["DynDOLOD Output - their profile", "Some Mod"], "deadline_min": 30 } },
				             { "step": "shaders", "settings": { "caches": [ { "shader_mod": "Open Shaders - Their Profile", "output_mod": "Shader Cache - Their Profile" } ] } } ] }
				""");
			var mine = SetupShare.BringIn(from, null, setups, true, dir, new SetupShare.ForProfile(@"D:\MO2\ModOrganizer.exe", @"D:\MO2", "My Profile"));
			var m = Setup.Load(mine.File!);
			Check(m.Mo2Exe == @"D:\MO2\ModOrganizer.exe" && m.Mo2Instance == @"D:\MO2" && m.Profile == "My Profile", "it is made for the Mod Organizer and profile picked: " + string.Join(" | ", mine.Lines));
			Equal("TexGen Output - My Profile", Setup.Str(m.Steps[0].Settings, "output_mod"), "an output named after the other profile is named after this one");
			Equal("DynDOLOD Output - My Profile|Some Mod", string.Join("|", Setup.List(m.Steps[0].Settings, "disable_during")), "... in a list too, whatever its letters' case; a mod of the player's stays");
			Equal("DynDOLOD Output - My Profile|Kept As It Is", string.Join("|", m.LodOutputs), "... and among the LOD outputs");
			var cache = (JsonObject)((JsonArray)m.Steps[1].Settings["caches"]!)[0]!;
			Check(Setup.Str(cache, "output_mod") == "Shader Cache - My Profile" && Setup.Str(cache, "shader_mod") == "Open Shaders - Their Profile", "a cache's output too - never the shader mod it is built for, which is a mod of the player's");
			Check(mine.Lines.Any(l => l.StartsWith("4 output mod name(s) made for the profile \"Their Profile\"", StringComparison.Ordinal)), "how many were named anew is said: " + string.Join(" | ", mine.Lines));
			Equal(30, Setup.Int(m.Steps[0].Settings, "deadline_min"), "what is no name stays");
			var same = SetupShare.BringIn(from, "Same Profile", setups, false, dir, new SetupShare.ForProfile(@"D:\MO2\ModOrganizer.exe", @"D:\MO2", "their profile"));
			Equal("TexGen Output - Their Profile", Setup.Str(Setup.Load(same.File!).Steps[0].Settings, "output_mod"), "for a profile of the same name nothing is named anew");
			File.WriteAllText(from, """{ "name": "..", "mo2": {}, "steps": [] }""");
			Equal<string?>(Path.Combine(setups, "Their Setup (shared).json"), SetupShare.BringIn(from, null, setups).File, "a file whose own name is none is kept under its file's name");
			File.WriteAllText(from, """{ "steps": "none" }""");
			Check(SetupShare.BringIn(from, null, setups).Lines[0].StartsWith("not a setup file", StringComparison.Ordinal), "a file that is no setup");
			Equal("Example", ToolRunner.App.Cli.ImportName("Example. "), "the command line's name for it is the same one");
			// the data moved away while the import waited for its turn to write: refused, and the folder it stood in is not made again
			File.WriteAllText(from, """{ "name": "Late", "mo2": {}, "steps": [] }""");
			var left = Path.Combine(dir, "left", "Tool Runner Data");
			Check(Thrown<IOException>(() => SetupShare.BringIn(from, null, Path.Combine(left, "Setups"), true, left), "an import into a data folder that is gone").Message.Contains("no longer in", StringComparison.Ordinal) && !Directory.Exists(left),
				"nothing is written where the data stood");
		} finally {
			Directory.Delete(dir, true);
		}
	}

	// what the command line prints once nobody reads it any more is dropped: never an error, never another exit code
	static void T_PrintingToAReaderThatIsGoneIsNoError()
	{
		using var to = new ClosingWriter();
		using var o = new ToolRunner.App.ConsoleAttach.ReaderGone(to);
		o.WriteLine("one");
		o.Write("two");
		o.Write('!');
		Equal("one" + Environment.NewLine + "two!", to.Text, "while it is read, every write goes through");
		to.Gone = true;
		o.WriteLine("three");
		o.Write('x');
		o.Flush();
		to.Gone = false;
		o.WriteLine("four");
		Equal("one" + Environment.NewLine + "two!", to.Text, "after the first write that failed nothing more is tried");
		Equal(1, to.Failed, "... the reader is asked once, not at every line");
	}

	sealed class ClosingWriter() : StringWriter(System.Globalization.CultureInfo.InvariantCulture)
	{
		public bool Gone;
		public int Failed;
		public string Text => ToString();

		public override void Write(char a_value)
		{
			Fail();
			base.Write(a_value);
		}

		public override void Write(string? a_value)
		{
			Fail();
			base.Write(a_value);
		}

		public override void WriteLine(string? a_value)
		{
			Fail();
			base.WriteLine(a_value);
		}

		void Fail()
		{
			if (Gone) {
				++Failed;
				throw new IOException("The pipe is being closed.");
			}
		}
	}

	// the command line: an option its command does not have, one without what it names, a stray word - refused, never passed over
	static void T_TheCommandLineRefusesWhatACommandDoesNotTake()
	{
		static string? Not(params string[] a_args) => ToolRunner.App.Cli.NotTaken(a_args);
		Check(ToolRunner.App.Cli.Refused(new Mo2BusyException("close Mod Organizer first")) && ToolRunner.App.Cli.Refused(new IOException()) && !ToolRunner.App.Cli.Refused(new InvalidOperationException()),
			"an open Mod Organizer is a refusal in plain words, never a fault of the program");
		Check(Not("run", "--setup", "x.json", "--form", "texgen")?.StartsWith("--form is no option of run (it takes: --setup, --only, --from, --until, --json)", StringComparison.Ordinal) == true,
			"a misspelt option is said, with the ones the command has: " + Not("run", "--setup", "x.json", "--form", "texgen"));
		Equal("--only needs what it names right after it", Not("run", "--setup", "x.json", "--only"), "an option at the end with nothing after it");
		Equal("--setup needs what it names right after it", Not("run", "--setup", "--only", "texgen"), "an option followed by another option");
		Check(Not("run", "--setup", "x.json", "texgen")?.StartsWith("\"texgen\" is not expected there", StringComparison.Ordinal) == true, "a word that belongs to no option");
		Check(Not("check", "--setup", @"D:\My", @"Setups\x.json")?.Contains("goes in quotes", StringComparison.Ordinal) == true, "a path with a blank typed without quotes");
		Equal("--setup is given twice", Not("run", "--setup", "a.json", "--setup", "b.json"), "one setup per run");
		Equal<string?>(null, Not("run", "--setup", @"D:\My Setups\x.json", "--only", "addon:My Tool", "--json"), "what the window itself starts a run with");
		Equal<string?>(null, Not("run", "--setup", "x.json", "--from", "texgen", "--until", "dyndolod"), "a run from one step to another");
		foreach (var other in new[] { "--from", "--until" }) {
			Equal("--only runs one step: it does not go with --from or --until", Not("run", "--setup", "x.json", other, "texgen", "--only", "dyndolod"), "one step, and a stretch of them");
		}
		Equal<string?>(null, Not("tools", "--mo2", "ModOrganizer.exe", "--instance", "D:\\MO2", "--add", "--json"), "every option of a command at once");
		Equal<string?>(null, Not("status"), "a command alone");
		Equal<string?>(null, Not("addon-check", "my addon.json"), "the one command that takes a word of its own");
		Check(Not("addon-check", "my", "addon.json") != null, "... and only one");
		Equal("--json is no option of stop (it takes: --run)", Not("stop", "--json"), "stop takes only the run it stops");
		Equal("--json is no option of mcp (it takes none)", Not("mcp", "--json"), "a command that takes nothing");
		Equal("--json is no option of lod (it takes: --setup, --step)", Not("lod", "--setup", "x.json", "--step", "grass", "--json"), "--json where a command prints no JSON");
		Equal<string?>(null, Not("frobnicate", "--anything"), "a word that is no command is said to be none elsewhere");
		Equal<string?>(null, Not(), "nothing typed");
		// every command the help line names takes its options from the table (one left out would take anything again) - read off
		// the source, when it is there (the checks above run without it)
		var cliFile = Path.Combine(Path.GetDirectoryName(SourceDir())!, "Runner.App", "Cli.cs");
		if (!File.Exists(cliFile)) {
			throw new NotNowException($"the help line's scan skipped: the source is not at {cliFile}");
		}
		var cli = File.ReadAllText(cliFile);
		var help = System.Text.RegularExpressions.Regex.Match(cli, "Console\\.WriteLine\\(\"Tool Runner - ([^\"]+)\"\\)").Groups[1].Value.Split('|').Select(c => c.Trim()).Where(c => c != "").ToList();
		Check(help.Count >= 19, "the help line's commands were read: " + help.Count);
		foreach (var command in help) {
			Check(Not(command, "--no-such-option") is { } said && said.Contains("is no option of " + command, StringComparison.Ordinal), command + " refuses an option it does not have");
		}
	}

	// a name written twice in one object: the file does not read, said where it is read - never an error at the first look into it
	static void T_ANameTwiceInAFileIsAFileThatDoesNotRead()
	{
		Throws<System.Text.Json.JsonException>(() => Setup.RootOf("""{ "minFreeGb": 20, "steps": [], "minFreeGb": 30 }"""), "a setup with a setting twice");
		Throws<System.Text.Json.JsonException>(() => Setup.RootOf("""{ "steps": [ { "step": "texgen", "settings": { "deadline_min": 60, "deadline_min": 90 } } ] }"""), "... or a step's setting twice");
		Throws<System.Text.Json.JsonException>(() => Setup.Parse(System.Text.Encoding.UTF8.GetBytes("""{ "name": "a", "name": "b" }"""), "x.json"), "... read as the preview reads it");
		Check(Setup.RootOf("""{ "name": "a", "Name": "b", /* a note */ "steps": [], }""") is { Count: 3 }, "two names that differ by their case are two names; a comment and a last comma as before");
		var addOn = AddOns.Problems("""{ "schema": 1, "name": "A", "name": "B" }""");
		Check(addOn.Count == 1 && addOn[0].StartsWith("it is not valid JSON", StringComparison.Ordinal), "an add-on file with a name twice is said to its author: " + string.Join("; ", addOn));
		Check(LauncherStep.SettingsProblem("""{ "Mo2InstancePath": "a", "Mo2InstancePath": "b" }""", "Landscape Fixer") is { } why && why.Contains("does not read as settings", StringComparison.Ordinal),
			"a tool's settings file with one stops its step before anything is changed");
	}

	// A start Windows' management service answered too late may have reached the open Mod Organizer all the same: the tool it
	// starts is waited for and comes back to the run, which puts it on its record (left off it, it held Mod Organizer open)
	static void T_AToolStartedAfterALateAnswerIsTheRuns() => FastReady(() => {
		using var f = new FakeMo2();
		var c = new Mo2Control(Mo2Instance.Load(f.Exe, f.Instance), "Test", RunLog.Null) {
			ReadyProbe = () => new(true, true, TimeSpan.FromSeconds(9), null),
			Launch = (_, _) => throw new Mo2Control.StartUnansweredException("Windows could not start x (its management service did not answer within 2 minutes)", Task.FromResult(0)),
		};
		var looks = 0;
		Equal<int?>(4242, c.LaunchTool("x", () => ++looks >= 3 ? 4242 : 0, TimeSpan.FromSeconds(10), default), "the tool that came is handed back");
		var none = new Mo2Control(Mo2Instance.Load(f.Exe, f.Instance), "Test", RunLog.Null) {
			ReadyProbe = () => new(true, true, TimeSpan.FromSeconds(9), null),
			Launch = (_, _) => throw new Mo2Control.StartUnansweredException("late", Task.FromResult(0)),
		};
		Equal<int?>(null, none.LaunchTool("x", () => 0, TimeSpan.FromSeconds(2), default), "and none that never came is made up");
		// a Stop pressed while Windows still had not answered: a tool Mod Organizer started meanwhile goes on the run's record,
		// so the Stop ends it (a stand-in program of the test's own plays the tool)
		using var cts = new CancellationTokenSource();
		using var tool = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "PING.EXE"), "-n 30 127.0.0.1") { CreateNoWindow = true, UseShellExecute = false })!;
		try {
			var stopped = new Mo2Control(Mo2Instance.Load(f.Exe, f.Instance), "Test", RunLog.Null) {
				ReadyProbe = () => new(true, true, TimeSpan.FromSeconds(9), null),
				Launch = (_, _) => {
					cts.Cancel();
					throw new Mo2Control.StartUnansweredException("late", Task.FromResult(0));
				},
			};
			Thrown<OperationCanceledException>(() => stopped.LaunchTool("x", () => tool.Id, TimeSpan.FromSeconds(10), cts.Token), "the Stop ends the wait");
			Check(stopped.Started.Contains(tool.Id), "the tool that came meanwhile is on the run's record");
		} finally {
			tool.Kill();
			tool.WaitForExit(10_000);
		}
	});

	// A start of Mod Organizer is on the run's record from before it is asked until Windows answers it, and one that cannot be
	// put on record is never asked. One Windows answered too late: nothing counts as closed - so no profile is written - until
	// its own answer comes, and the process that answer names is never taken for the run's (its number may have changed hands
	// before the answer came), so a Mod Organizer the player opens is never closed as the run's
	static void T_ALateModOrganizerStartIsWaitedFor() => FastReady(() => {
		using var f = new FakeMo2();
		var answer = new TaskCompletionSource<int>();
		var keep = Mo2Control.LateStartWait;
		Mo2Control.LateStartWait = TimeSpan.FromSeconds(1);
		// (a stand-in program of the test's own plays the Mod Organizer that came up late)
		using var late = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "PING.EXE"), "-n 30 127.0.0.1") { CreateNoWindow = true, UseShellExecute = false })!;
		try {
			var told = new List<DateTime?>();
			var c = new Mo2Control(Mo2Instance.Load(f.Exe, f.Instance), "Test", RunLog.Null) {
				RunningProbe = () => false,
				ReadyProbe = () => new(true, true, TimeSpan.FromSeconds(9), null),
				Launch = (_, _) => {
					Check(told.Count == 1 && told[0] != null, "the start is on record before it is asked (a crash while Windows works on it leaves it there)");
					throw new Mo2Control.StartUnansweredException("late", answer.Task);
				},
				UnansweredChanged = a_at => {
					told.Add(a_at);
					return true;
				},
			};
			Thrown<Mo2Control.StartUnansweredException>(() => c.Start(default), "the start says it was not answered");
			Check(told.Count == 2 && told[1] == told[0], "and stays on record while it is not answered");
			Check(c.UnansweredSince is { } since && DateTime.UtcNow - since < TimeSpan.FromMinutes(1), "when it was asked is there to be kept in the run's record");
			Thrown<Mo2BusyException>(() => c.Close(), "nothing counts as closed while its answer is still to come");
			answer.SetResult(late.Id);
			c.Close();
			Check(!c.RunProcesses().Contains(late.Id) && c.UnansweredSince == null, "the process a late answer names is never taken for the run's own");
			Check(told.Count == 3 && told[2] == null, "and once it is answered, none is left to keep");
			// a start answered in time is on record only while it is asked
			var quick = new List<DateTime?>();
			var answered = new Mo2Control(Mo2Instance.Load(f.Exe, f.Instance), "Test", RunLog.Null) {
				RunningProbe = () => false,
				ReadyProbe = () => new(true, true, TimeSpan.FromSeconds(9), null),
				Launch = (_, _) => late.Id,
				UnansweredChanged = a_at => {
					quick.Add(a_at);
					return true;
				},
			};
			answered.Start(default);
			Check(quick.Count == 2 && quick[0] != null && quick[1] == null && answered.UnansweredSince == null, "a start answered in time leaves nothing on record");
			// the run's record would not take it: Mod Organizer is not started at all, and the refusal is said
			var launched = false;
			var refused = new Mo2Control(Mo2Instance.Load(f.Exe, f.Instance), "Test", RunLog.Null) {
				RunningProbe = () => false,
				ReadyProbe = () => new(true, true, TimeSpan.FromSeconds(9), null),
				Launch = (_, _) => {
					launched = true;
					return late.Id;
				},
				UnansweredChanged = a_at => a_at == null,
			};
			var e = Thrown<IOException>(() => refused.Start(default), "a start that cannot be put on record is refused");
			Check(!launched && refused.UnansweredSince == null && RunnerErrors.Find(e.Message)?.Code == "TR-217", "and never asked of Windows: " + e.Message);
		} finally {
			Mo2Control.LateStartWait = keep;
			late.Kill();
			late.WaitForExit(10_000);
		}
	});

	// A Mod Organizer a late answer names that Windows does not list yet still counts as running for the seconds one started at
	// once gets: the close after that answer does not read "closed" in that moment (a put-back would write under it) - and the
	// process stays someone else's all the same
	static void T_ALateModOrganizerNotListedYetStillCountsAsRunning() => FastReady(() => {
		using var f = new FakeMo2();
		var keepWait = Mo2Control.LateStartWait;
		var keepGrace = Mo2Control.StartingGrace;
		Mo2Control.LateStartWait = TimeSpan.FromSeconds(1);
		Mo2Control.StartingGrace = TimeSpan.FromSeconds(3);
		// (a stand-in program of the test's own plays the Mod Organizer that is up but not listed under its name yet)
		using var late = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "PING.EXE"), "-n 30 127.0.0.1") { CreateNoWindow = true, UseShellExecute = false })!;
		try {
			var answer = new TaskCompletionSource<int>();
			var c = new Mo2Control(Mo2Instance.Load(f.Exe, f.Instance), "Test", RunLog.Null) {
				ReadyProbe = () => new(true, true, TimeSpan.FromSeconds(9), null),
				Launch = (_, _) => throw new Mo2Control.StartUnansweredException("late", answer.Task),
				TheirsProbe = () => [],
			};
			// (asked the way a tool is: the start of Mod Organizer itself would first look for programs left in its virtual folder)
			Equal<int?>(null, c.LaunchTool("x", () => 0, TimeSpan.FromSeconds(1), default), "(a request not answered in time)");
			answer.SetResult(late.Id);
			var took = Stopwatch.StartNew();
			c.Close();
			Check(took.Elapsed >= TimeSpan.FromSeconds(2.5), $"the close waits out the seconds a new Mod Organizer may go unlisted ({took.Elapsed.TotalSeconds:0.0} s)");
			Check(!c.RunProcesses().Contains(late.Id), "and the process is still never the run's own");
		} finally {
			Mo2Control.LateStartWait = keepWait;
			Mo2Control.StartingGrace = keepGrace;
			late.Kill();
			late.WaitForExit(10_000);
		}
	});

	// a put-back that stopped on a start Windows had not answered keeps that start's time in the run's record: pressed again
	// soon, it is refused and says until when; after that it asks the player whether that start has settled, and goes ahead
	// only on their word (the window's box, the command line's --late-start-settled)
	static void T_APutBackWaitsForAStartWindowsHadNotAnswered()
	{
		using var f = new FakeMo2();
		f.WriteSetup(("landscapefixer", new JsonObject { ["output_mod"] = "Output A" }));
		var j = new Journal { Id = "late", Folder = Path.Combine(Runner.RunsDir(f.Data), "late"), SetupFile = Path.GetFullPath(f.SetupFile), SetupName = "Test", Profile = "Test",
			Mo2Exe = f.Exe, Mo2Instance = f.Instance, Started = DateTime.Now.AddHours(-1), State = RunState.Failed, NeedsRestore = true, UnansweredStartAt = DateTime.UtcNow };
		Directory.CreateDirectory(j.Folder);
		j.Save();
		var held = Runner.Restore(Journal.Load(j.Folder), true);
		Check(held.State == RunState.Failed && held.Verdict.Contains("has not answered a start", StringComparison.Ordinal) && RunnerErrors.Find(held.Verdict)?.Code == "TR-215",
			"refused while that start could still come, even with the player's word, and said: " + held.Verdict);
		Check(!Runner.AsksAboutALateStart(Journal.Load(j.Folder)), "(nothing is asked of the player while it is held)");
		var old = Journal.Load(j.Folder);
		old.UnansweredStartAt = DateTime.UtcNow - Runner.UnansweredStartHold - TimeSpan.FromMinutes(1);
		old.Save();
		Check(Runner.AsksAboutALateStart(Journal.Load(j.Folder)), "after the hold the player is asked");
		var asked = Runner.Restore(Journal.Load(j.Folder));
		Check(asked.State == RunState.Failed && RunnerErrors.Find(asked.Verdict)?.Code == "TR-218" && Journal.Load(j.Folder).NeedsRestore,
			"without the player's word nothing is written and the put-back stays on offer: " + asked.Verdict);
		var after = Runner.Restore(Journal.Load(j.Folder), true);
		Check(after.State == RunState.Restored && Journal.Load(j.Folder).UnansweredStartAt == null, "with it, the profile is put back and the start is let go of: " + after.Verdict);
	}

	// A run that kept Mod Organizer open is cut off while it reads its lists in: the change the read-in took out of the lists is set
	// again off the companion's copy - the mods the run itself had switched are not, a plugin's tick alone is named - and a run whose
	// ticks were all kept (its copy is gone) is put back as ever. Ticks put back in Mod Organizer count only as it has saved them
	// since: what the player changed back by then stays so. A copy that is not readable is named, and never holds the put-back up
	static void T_ACutOffReadInsChangesComeBackFromTheKeptCopy()
	{
		foreach (var (name, savedSince, comes) in new[] { ("kept 0a1b {0}.json", false, true), ("kept 0a1b {0}.json", true, true), ("kept 0a1b {0} back.json", false, true),
				("kept 0a1b {0} back.json", true, false), ("kept 0a1b another.json", false, false), ("held", false, false) }) {
			using var f = new FakeMo2();
			f.WriteSetup(("landscapefixer", new JsonObject { ["output_mod"] = "Output A" }));
			var mo2 = Mo2Instance.Load(f.Exe, f.Instance);
			var profile = new Profile(mo2, "Test", () => false);
			const string id = "11112222333344445555666677778888";
			var j = new Journal { Id = "cut", Folder = Path.Combine(Runner.RunsDir(f.Data), "cut"), SetupFile = Path.GetFullPath(f.SetupFile), SetupName = "Test", Profile = "Test",
				Mo2Exe = f.Exe, Mo2Instance = f.Instance, BackupDir = f.Backups, Started = DateTime.Now.AddHours(-1), State = RunState.Failed, NeedsRestore = true, Mo2KeptOpen = true, KeepsAsked = { id } };
			Directory.CreateDirectory(j.Folder);
			j.SaveSnapshot(profile.Snapshot());
			j.Save();
			// the run switched its output and a replaced mod off; then the player unticked one mod, installed another and unticked
			// a plugin, and the read-in took all three out of the lists again
			f.Mod("New Mod", ("NewMod.esp", false, []));
			profile.OursFile = Path.Combine(j.Folder, Profile.WatchFileName);
			profile.WatchForOthers();
			profile.SetMods([], ["Output A", "Replaced"]);
			var folder = Companion.Folder(mo2);
			Directory.CreateDirectory(folder);
			var copy = Path.Combine(folder, name == "held" ? $"kept 0a1b {id}.json" : string.Format(System.Globalization.CultureInfo.InvariantCulture, name, id));
			File.WriteAllText(copy, System.Text.Json.JsonSerializer.Serialize(new Dictionary<string, bool> {
				["mod Needs B"] = true, ["mod Output B"] = true, ["mod Output A"] = false, ["mod Replaced"] = false, ["mod Master Mod"] = true, ["mod Base Mod"] = false,
				["mod New Mod"] = true, ["mod DLC: Dawnguard"] = false, ["mod Other_separator"] = false, ["mod Overwrite"] = false,
				["plugin MasterMod.esm"] = true, ["plugin NeedsB.esp"] = false, ["plugin OutB.esp"] = true, ["plugin NewMod.esp"] = true,
			}));
			File.SetLastWriteTimeUtc(profile.ModList, File.GetLastWriteTimeUtc(copy).AddMinutes(savedSince ? 1 : -1));
			using var held = name == "held" ? new FileStream(copy, FileMode.Open, FileAccess.ReadWrite, FileShare.None) : null;
			var done = Runner.Restore(Journal.Load(j.Folder));
			Equal(RunState.Restored, done.State, "put back: " + done.Verdict);
			var now = new Profile(mo2, "Test", () => false).States();
			Check(now["Output A"] == '+' && now["Replaced"] == '+' && now["Needs B"] == '+' && now["DLC: Dawnguard"] == '*' && now["Other_separator"] == '-', $"{name}: what the run had switched is as before it");
			Equal(comes ? '-' : '+', now["Base Mod"], name + ": the mod unticked just before the read-in");
			Equal(comes ? '+' : '-', now.GetValueOrDefault("New Mod", '-'), name + ": the mod installed and ticked just before it");
			var said = string.Join("\n", Directory.GetFiles(j.Folder, "*.txt").Select(Files.ReadSharedText));
			Equal(comes, said.Contains("off NeedsB.esp", StringComparison.Ordinal), name + ": a plugin's tick alone is named, not set");
			Equal(held != null, said.Contains("could not be read (" + copy, StringComparison.Ordinal), name + ": a copy that does not read is named");
			var after = Journal.Load(j.Folder);
			Check(after.KeepsAsked.Count == 0 && after.Theirs == null, "and the record lets go of it");
		}
	}

	// ... also one cut off before it had switched anything (no lists of before the run to put back), and of two copies the newer
	// one is the player's last word: what was changed back by then is not set again off the older one
	static void T_ACutOffReadInBeforeTheRunsFirstSwitchComesBackToo()
	{
		using var f = new FakeMo2();
		f.WriteSetup(("landscapefixer", new JsonObject { ["output_mod"] = "Output A" }));
		var mo2 = Mo2Instance.Load(f.Exe, f.Instance);
		const string older = "aaaabbbbccccddddeeeeffff00001111", newer = "11112222333344445555666677778888";
		var j = new Journal { Id = "early", Folder = Path.Combine(Runner.RunsDir(f.Data), "early"), SetupFile = Path.GetFullPath(f.SetupFile), SetupName = "Test", Profile = "Test",
			Mo2Exe = f.Exe, Mo2Instance = f.Instance, BackupDir = f.Backups, Started = DateTime.Now.AddHours(-1), State = RunState.Failed, NeedsRestore = true, Mo2KeptOpen = true, KeepsAsked = { older, newer } };
		Directory.CreateDirectory(j.Folder);
		j.Save();
		var folder = Companion.Folder(mo2);
		Directory.CreateDirectory(folder);
		void Copy(string a_name, bool a_base, bool a_master) => File.WriteAllText(Path.Combine(folder, a_name), System.Text.Json.JsonSerializer.Serialize(new Dictionary<string, bool> {
			["mod Needs B"] = true, ["mod Output B"] = true, ["mod Output A"] = true, ["mod Replaced"] = true, ["mod Master Mod"] = a_master, ["mod Base Mod"] = a_base,
			["mod DLC: Dawnguard"] = false, ["mod Other_separator"] = false,
		}));
		Copy($"kept 0a1b {older} back.json", true, false);
		Copy($"kept 0a1b {newer}.json", false, true);
		var done = Runner.Restore(Journal.Load(j.Folder));
		Equal(RunState.Restored, done.State, "put back: " + done.Verdict);
		var now = new Profile(mo2, "Test", () => false).States();
		Equal("-Base Mod +Master Mod +Needs B +Output A +Output B +Replaced", string.Join(" ", now.Where(p => p.Value != '*' && !p.Key.EndsWith("_separator", StringComparison.Ordinal))
			.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => p.Value + p.Key)), "only the change the newest copy holds is set again");
		var after = Journal.Load(j.Folder);
		Check(after.KeepsAsked.Count == 0 && after.Theirs == null, "and the record lets go of it");
	}

	// What the player changed during the run, kept before a put-back's lists go back: the newer of the run's record and the
	// backup folder's file is the one read; and a put-back cut off after its lists went back (the program stopped) brings the
	// player's switches back from it
	static void T_ThePlayersChangesAreKeptAcrossACutOffPutBack()
	{
		using var f = new FakeMo2();
		f.WriteSetup(("landscapefixer", new JsonObject { ["output_mod"] = "Output A" }));
		var ctx = StepContext(f, "landscapefixer");
		using var ctxLog = ctx.Log;
		Directory.CreateDirectory(ctx.BackupFolder);
		var file = Path.Combine(ctx.BackupFolder, "changes made during the run.json");
		var t0 = DateTime.UtcNow.AddMinutes(-10);
		TheirsKept Kept(DateTime a_at, char a_base) => new() { At = a_at, Mods = new(StringComparer.OrdinalIgnoreCase) { ["Base Mod"] = a_base } };
		// the file newer than the record: the file's is read
		ctx.Journal.Theirs = Kept(t0, '+');
		File.WriteAllText(file, System.Text.Json.JsonSerializer.Serialize(Kept(t0.AddMinutes(1), '-')));
		Equal('-', Runner.KeepTheirs(ctx, new Dictionary<string, char>()).Mods["Base Mod"], "the newer keeping (the file's) is the one read");
		// the record newer than the file: the record's
		ctx.Journal.Theirs = Kept(t0.AddMinutes(2), '+');
		File.WriteAllText(file, System.Text.Json.JsonSerializer.Serialize(Kept(t0.AddMinutes(1), '-')));
		Equal('+', Runner.KeepTheirs(ctx, new Dictionary<string, char>()).Mods["Base Mod"], "the newer keeping (the record's) is the one read");
		// and what the player changes now wins over both
		Equal('-', Runner.KeepTheirs(ctx, new Dictionary<string, char> { ["Base Mod"] = '-' }).Mods["Base Mod"], "what is read now wins");
		// a put-back cut off after its lists went back: the profile is as before the run, the player's switch only in the record
		Runner.LetGoOfTheirs(ctx);
		var snap = ctx.Profile.Snapshot();
		ctx.Journal.Theirs = Kept(DateTime.UtcNow, '-');
		ctx.Journal.Save();
		Check(ctx.Profile.IsOn("Base Mod"), "(the lists went back: the player's switch is not in them)");
		Runner.PutBack(ctx, snap);
		Check(!ctx.Profile.IsOn("Base Mod"), "the put-back brings the player's switch back from what it had kept");
		Check(ctx.Journal.Theirs == null && !File.Exists(file), "and lets go of what it kept once all of it is set again");
		// a tick the player set on a plugin the lists had unticked: after the lists went back, the tick read now is the lists'
		// (unticked), and the tick the player had set (kept) stands - one the player changes again since would win
		var mods = Path.Combine(f.ProfileDir, "modlist.txt");
		var plugins = Path.Combine(f.ProfileDir, "plugins.txt");
		File.WriteAllText(mods, File.ReadAllText(mods).Replace("+Base Mod", "-Base Mod", StringComparison.Ordinal));
		File.WriteAllText(plugins, File.ReadAllText(plugins).Replace("*BaseMod.esp", "BaseMod.esp", StringComparison.Ordinal));
		var before = ctx.Profile.Snapshot();
		ctx.Journal.Theirs = new TheirsKept { At = DateTime.UtcNow, Mods = new(StringComparer.OrdinalIgnoreCase) { ["Base Mod"] = '+' },
			Marks = new(StringComparer.OrdinalIgnoreCase) { ["BaseMod.esp"] = true } };
		ctx.Journal.Save();
		Runner.PutBack(ctx, before);
		Check(ctx.Profile.IsOn("Base Mod") && f.Text("plugins.txt").Contains("*BaseMod.esp", StringComparison.Ordinal),
			"the player's mod and their tick are back, never the lists' untick in their place: " + f.Text("plugins.txt"));
		// the backup folder's file of what the player changed is there but does not read: it may hold the newer changes, so the
		// put-back stops before anything is written, and the file and the record stay as they are
		Directory.CreateDirectory(ctx.BackupFolder);
		File.WriteAllText(file, "{ not whole");
		var keptRecord = ctx.Journal.Theirs;
		var listsBefore = File.ReadAllBytes(mods);
		var ticksBefore = File.ReadAllBytes(plugins);
		var unread = Thrown<IOException>(() => Runner.PutBack(ctx, before), "a put-back whose kept changes do not read stops");
		Check(RunnerErrors.Find(unread.Message)?.Code == "TR-219", "and says why: " + unread.Message);
		Check(File.ReadAllText(file) == "{ not whole" && ctx.Journal.Theirs == keptRecord, "the file and the record are kept as they were");
		Check(File.ReadAllBytes(mods).AsSpan().SequenceEqual(listsBefore) && File.ReadAllBytes(plugins).AsSpan().SequenceEqual(ticksBefore), "nothing of the profile was written");
		Thrown<IOException>(() => Runner.KeepTheirs(ctx, new Dictionary<string, char> { ["Base Mod"] = '-' }, before), "a step's put-back stops on it too");
		File.Delete(file);
		// one that cannot even be looked at (a folder in its place: Windows' "is it there" answers no, opening it is refused) is
		// not taken for one that is not there
		Directory.CreateDirectory(file);
		Check(!File.Exists(file), "(the plain look says no file is there)");
		var unseen = Thrown<IOException>(() => Runner.PutBack(ctx, before), "a put-back whose kept changes cannot be looked at stops");
		Check(RunnerErrors.Find(unseen.Message)?.Code == "TR-219" && File.ReadAllBytes(mods).AsSpan().SequenceEqual(listsBefore), "and writes nothing: " + unseen.Message);
		Directory.Delete(file);
		// neither the run's record nor its backup folder takes a write: the put-back stops before its lists go back - the
		// player's changes stay in the profile, never held in memory alone - and says so
		var listsNow = File.ReadAllBytes(mods);
		var ticksNow = File.ReadAllBytes(plugins);
		var blocked = Path.Combine(f.Data, "no folder here");
		Directory.CreateDirectory(f.Data);
		File.WriteAllText(blocked, "");
		ctx.Journal.Folder = blocked;
		Directory.Delete(ctx.BackupFolder, true);
		File.WriteAllText(ctx.BackupFolder, "");
		ctx.Journal.Theirs = new TheirsKept { At = DateTime.UtcNow, Mods = new(StringComparer.OrdinalIgnoreCase) { ["Base Mod"] = '+' } };
		var refused = Thrown<IOException>(() => Runner.PutBack(ctx, before), "a put-back that cannot keep the player's changes anywhere stops");
		Check(RunnerErrors.Find(refused.Message)?.Code == "TR-216", "and says why: " + refused.Message);
		Check(File.ReadAllBytes(mods).AsSpan().SequenceEqual(listsNow) && File.ReadAllBytes(plugins).AsSpan().SequenceEqual(ticksNow), "before its lists went back: the profile is as it was");
		File.Delete(ctx.BackupFolder);
	}

	// a ticked mod whose folder would not be read: the player's marks of its plugins are never dropped for it - every mark no
	// other ticked mod's plugin explains is set as they had it - and the log says so
	static void T_APlayersPluginMarksStayWhenAModDoesNotRead()
	{
		using var f = new FakeMo2();
		f.Mod("Locked Mod", ("Locked.esp", false, []));
		File.AppendAllText(Path.Combine(f.ProfileDir, "modlist.txt"), "+Locked Mod\r\n");
		File.AppendAllText(Path.Combine(f.ProfileDir, "plugins.txt"), "*Locked.esp\r\n");
		f.WriteSetup(("landscapefixer", new JsonObject { ["output_mod"] = "Output A" }));
		var ctx = StepContext(f, "landscapefixer");
		// (closed on every way out, so the scratch folder goes; closed again early below to read it, which does no harm)
		using var ctxLog = ctx.Log;
		var locked = new DirectoryInfo(Path.Combine(f.Mods, "Locked Mod"));
		using (Unlisted(locked)) {
			if (Plugins.TryInMod(locked.FullName, out _)) {
				throw new NotNowException("the folder still reads here");
			}
			Runner.ReapplyTheirs(ctx, new Dictionary<string, char>(StringComparer.OrdinalIgnoreCase) { ["Locked Mod"] = '+' },
				new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase) { ["Locked.esp"] = false, ["BaseMod.esp"] = false });
			var plugins = f.Text("plugins.txt");
			Check(plugins.Contains("\nLocked.esp", StringComparison.Ordinal) && !plugins.Contains("*Locked.esp", StringComparison.Ordinal), "its plugin is as the player had it: " + plugins);
			Check(plugins.Contains("*BaseMod.esp", StringComparison.Ordinal), "a plugin a ticked mod that reads holds is left to that mod");
			Check(ctx.MarksLeft.Contains("Locked Mod"), "and the put-back stays on offer, naming the mod: " + string.Join(", ", ctx.MarksLeft));
			ctx.Log.Dispose();
			Check(File.ReadAllText(Path.Combine(ctx.Journal.Folder, "log.txt")).Contains("Locked Mod could not be read", StringComparison.Ordinal), "and the log names the mod");
		}
	}

	// More of a setup file that comes from anywhere, read as meant: the entry of Mod Organizer's list a step starts is among what
	// the setup starts; a negative fraction is no number; a shader step's cache named both ways is one output; lodOutputs as one
	// name is named after the profile too; a file that is no setup is said so, apart from a name that is taken
	static void T_MoreOfASetupFromAnywhereIsReadAsMeant()
	{
		var withEntry = Setup.FromJson(new JsonObject { ["mo2"] = new JsonObject(), ["steps"] = new JsonArray(new JsonObject { ["step"] = "pgpatcher", ["on"] = true, ["settings"] = new JsonObject { ["executable"] = "PGPatcher" } }) });
		Check(withEntry.Starts().Any(l => l.Contains("PGPatcher", StringComparison.Ordinal) && l.Contains("Mod Organizer's entry", StringComparison.Ordinal)), "a step's entry is among what it starts: " + string.Join(" | ", withEntry.Starts()));
		var changed = Setup.FromJson(new JsonObject { ["mo2"] = new JsonObject(), ["steps"] = new JsonArray(new JsonObject { ["step"] = "pgpatcher", ["on"] = true, ["settings"] = new JsonObject { ["executable"] = "Something Else" } }) });
		Check(withEntry.StartsMark() != changed.StartsMark(), "another entry asks again");
		Equal(60, new StepSettings(new JsonObject { ["deadline_min"] = -0.5 }).Int("deadline_min", 60), "a negative fraction is no number: the default stands");
		Equal(1, new StepSettings(new JsonObject { ["deadline_min"] = 0 }).Int("deadline_min", 60), "a zero of minutes is one");
		Equal(2, new StepSettings(new JsonObject { ["deadline_min"] = 2.7 }).Int("deadline_min", 60), "a positive fraction is made whole");
		var shaders = Setup.FromJson(new JsonObject { ["mo2"] = new JsonObject(), ["steps"] = new JsonArray(new JsonObject { ["step"] = "shaders", ["on"] = true,
			["settings"] = new JsonObject { ["output_mod"] = "Cache", ["shader_mod"] = "Shader Mod", ["caches"] = new JsonArray(new JsonObject { ["shader_mod"] = "Shader Mod", ["output_mod"] = "Cache" }) } }) });
		Equal(0, Preflight.SharedOutputs(shaders, ["shaders"]).Count(), "one cache named both ways is one output, never shared with itself");
		var dir = Path.Combine(Path.GetTempPath(), "Tool Runner tests", "lod outputs " + Guid.NewGuid().ToString("N")[..8]);
		Directory.CreateDirectory(dir);
		try {
			var from = Path.Combine(dir, "shared.json");
			File.WriteAllText(from, """{ "name": "Shared", "mo2": { "profile": "Old" }, "lodOutputs": "DynDOLOD Output - Old", "steps": [ { "step": "dyndolod", "on": true, "settings": { "output_mod": "DynDOLOD Output - Old" } } ] }""");
			var setups = Path.Combine(dir, "Setups");
			var got = SetupShare.BringIn(from, null, setups, true, dir, new SetupShare.ForProfile(@"D:\MO2\ModOrganizer.exe", @"D:\MO2", "New"));
			Check(got.File != null, "brought in: " + string.Join(" | ", got.Lines));
			var root = Setup.Load(got.File!).Root;
			Equal("DynDOLOD Output - New", root["lodOutputs"]?.ToString(), "lodOutputs given as one name follows the step's output");
			var notOne = Path.Combine(dir, "not one.json");
			File.WriteAllText(notOne, """{ "steps": "none" }""");
			var refused = SetupShare.BringIn(notOne, "Not One", setups, false, dir);
			Check(refused.File == null && refused.NotASetup && !refused.NoName, "a file that is no setup is said to be none: " + string.Join(" | ", refused.Lines));
			var taken = SetupShare.BringIn(from, Path.GetFileNameWithoutExtension(got.File!), setups, false, dir);
			Check(taken.File == null && !taken.NotASetup, "a name that is taken is no fault of the file");
		} finally {
			Directory.Delete(dir, true);
		}
	}

	// A growing log read by what each look added gives only that: a line still being written comes once, with the look that
	// ends it - never also from the look that found it unfinished
	static void T_AGrowingLogGivesAnUnfinishedLineOnce()
	{
		var dir = Path.Combine(Path.GetTempPath(), "Tool Runner tests", "growing " + Guid.NewGuid().ToString("N")[..8]);
		Directory.CreateDirectory(dir);
		try {
			var file = Path.Combine(dir, "tool.log");
			File.WriteAllText(file, "progress");
			var g = new GrowingText { KeepAll = false };
			Equal("", g.Read(file), "an unfinished first line is not given yet");
			Equal("progress", g.Unfinished, "it is the unfinished one");
			File.AppendAllText(file, "\nnext");
			Equal("progress\n", g.Read(file), "it comes once, with the look that ends it");
		} finally {
			Directory.Delete(dir, true);
		}
	}

	// a put-back whose run's Mod Organizer is no longer where its record says is refused - the setup's Mod Organizer of today,
	// with a profile of the same name, is never written in its place
	static void T_APutBackNeverWritesIntoAnotherModOrganizer()
	{
		using var f = new FakeMo2();
		using var other = new FakeMo2();
		other.WriteSetup(("landscapefixer", new JsonObject { ["output_mod"] = "Output A" }));
		var j = new Journal { Id = "gone", Folder = Path.Combine(Runner.RunsDir(other.Data), "gone"), SetupFile = Path.GetFullPath(other.SetupFile), SetupName = "Test", Profile = "Test",
			Mo2Exe = f.Exe, Mo2Instance = f.Instance, Started = DateTime.Now.AddHours(-1), State = RunState.Failed, NeedsRestore = true };
		Directory.CreateDirectory(j.Folder);
		j.Save();
		// the run's Mod Organizer moved away since
		File.Delete(Path.Combine(f.Instance, "ModOrganizer.ini"));
		var list = Path.Combine(other.ProfileDir, "modlist.txt");
		var before = File.ReadAllBytes(list);
		var r = Runner.Restore(Journal.Load(j.Folder));
		Check(r.State == RunState.Failed && r.Verdict.Contains("no longer where its record says", StringComparison.Ordinal), "refused, and said: " + r.Verdict);
		Check(before.AsSpan().SequenceEqual(File.ReadAllBytes(list)), "the other Mod Organizer's profile is as it was");
	}

	// a bug report is made when a file it would hold cannot be read: that file's place says why
	static void T_ABugReportIsMadeWithAFileItCannotRead()
	{
		using var f = new FakeMo2();
		f.WriteSetup(("landscapefixer", new JsonObject { ["output_mod"] = "Output A" }));
		var j = new Journal { Id = "r1", Folder = Path.Combine(Runner.RunsDir(f.Data), "r1"), SetupFile = Path.GetFullPath(f.SetupFile), SetupName = "Test", Profile = "Test",
			Started = DateTime.Now, State = RunState.Finished };
		Directory.CreateDirectory(j.Folder);
		j.Save();
		var outDir = Path.Combine(f.Root, "Reports");
		string zip;
		// (held open by nobody else's leave: no read of it goes through while this handle stands)
		using (new FileStream(f.SetupFile, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) {
			zip = BugReport.Make(f.Data, j, outDir, "1.0");
		}
		using var z = System.IO.Compression.ZipFile.OpenRead(zip);
		using var setupEntry = new StreamReader(z.GetEntry("setup.json")!.Open());
		Check(setupEntry.ReadToEnd().StartsWith("(this file could not be read", StringComparison.Ordinal), "the setup's place says it could not be read");
	}
}
