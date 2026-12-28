// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json.Nodes;
using ToolRunner;
using ToolRunner.Steps;

namespace ToolRunner.Tests;

// Every failure and refusal with what to do about it, two runs in one second, the answers in JSON, what a run looks like from outside
public static partial class Program
{
	// The words of every StepFailedException one C# file makes, in the order they stand: "new StepFailedException(...)", and a
	// target-typed "new(...)" where the type it makes is a StepFailedException - a helper declared to return one (by => or by
	// return), or a local or field of that type. A call in a comment, and one that only hands on a text made elsewhere, has none
	static List<string> StepFailureTexts(string a_src)
	{
		var at = new SortedDictionary<int, int>();
		foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(a_src, @"\bnew StepFailedException\(")) {
			at[m.Index] = m.Index + m.Length;
		}
		// a local or field of the type, or a helper that gives one with =>
		foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(a_src, @"\bStepFailedException\??\s+\w+\s*(?:=|\([^()]*\)\s*=>)\s*(?://[^\n]*\n\s*)*(new)\(")) {
			at[m.Groups[1].Index] = m.Index + m.Length;
		}
		// a helper with a body: each "return new(" up to its closing bracket
		foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(a_src, @"\bStepFailedException\??\s+\w+\s*\([^()]*\)\s*\{")) {
			var depth = 1;
			var end = m.Index + m.Length;
			while (end < a_src.Length && depth > 0) {
				depth += a_src[end] == '{' ? 1 : a_src[end] == '}' ? -1 : 0;
				++end;
			}
			foreach (System.Text.RegularExpressions.Match r in System.Text.RegularExpressions.Regex.Matches(a_src[(m.Index + m.Length)..end], @"\breturn\s+(new)\(")) {
				var from = m.Index + m.Length;
				at[from + r.Groups[1].Index] = from + r.Index + r.Length;
			}
		}
		var texts = new List<string>();
		foreach (var (start, open) in at) {
			var line = a_src.LastIndexOf('\n', start) + 1;
			if (a_src.AsSpan(line, start - line).Contains("//", StringComparison.Ordinal)) {
				continue;
			}
			// (a failure that only hands on a text made elsewhere - a tool's own box, a check's finding - has no words of its own here)
			texts.AddRange(Sentences(a_src, open, out _));
		}
		return texts;
	}

	// ... and every text a step fails with: its own words, or the tool's, come with a code and what to do
	static void T_EveryFailureOfAStepIsInTheCatalog()
	{
		var core = SourceDir();
		if (!Directory.Exists(core)) {
			throw new NotNowException($"the source is not at {core}");
		}
		var missing = new List<string>();
		var seen = 0;
		// (the scan itself, on a made-up file: each way a failure is made is found, a target-typed new() in a helper included)
		var fixture = StepFailureTexts("""
			static StepFailedException Lost() => new("the fixture's helper found no usable input");
			static StepFailedException Away() =>
				// (a comment between the two)
				new("the fixture's helper with a comment");
			static StepFailedException Gone() { return new("the fixture's other helper found nothing"); }
			void A() { StepFailedException e = new("the fixture's local found nothing either"); throw e; }
			void B() => throw new StepFailedException("the fixture's plain one");
			void C(string? a) => throw new StepFailedException((a ?? "") == "" ? "the fixture's one side" : a == "b" ? $"the fixture's {a} side" :
				"the fixture's " + "last side" + (a == "c" ? ", c" : ""));
			// new StepFailedException("a comment is no failure")
			""");
		Equal("the fixture's helper found no usable input | the fixture's helper with a comment | the fixture's other helper found nothing | the fixture's local found nothing either | the fixture's plain one | " +
			"the fixture's one side | the fixture's  ...  side | the fixture's  last side c , c", string.Join(" | ", fixture), "every form of a step's failure is found, a comment's is not");
		foreach (var file in Directory.EnumerateFiles(core, "*.cs", SearchOption.AllDirectories).Where(p => !p.Contains(@"\obj\", StringComparison.Ordinal) && !p.Contains(@"\bin\", StringComparison.Ordinal))) {
			foreach (var text in StepFailureTexts(File.ReadAllText(file))) {
				++seen;
				if (RunnerErrors.Find(text + " ") == null) {
					missing.Add($"{Path.GetFileName(file)}: {text.Trim()}");
				}
			}
		}
		Check(seen >= 120, $"the scan found the steps' failures ({seen})");
		Check(missing.Count == 0, $"{missing.Count} failure(s) of a step with no catalog entry (RunnerErrors.cs) - " + string.Join(" || ", missing.Take(6)));
		// ... and no entry waits for words the program does not say any more
		var says = string.Concat(new[] { core, Path.Combine(Path.GetDirectoryName(core)!, "Runner.App") }.SelectMany(d => Directory.EnumerateFiles(d, "*.cs", SearchOption.AllDirectories))
			.Where(p => !p.Contains(@"\obj\", StringComparison.Ordinal) && !p.Contains(@"\bin\", StringComparison.Ordinal) && Path.GetFileName(p) != "RunnerErrors.cs").Select(File.ReadAllText));
		says = System.Text.RegularExpressions.Regex.Replace(says, @"(?<!\\)""\s*\+\s*[$@]*""", "").Replace("\\\"", "\"", StringComparison.Ordinal);
		var unsaid = RunnerErrors.All.SelectMany(e => e.Any.Where(a => !says.Contains(a.Trim(), StringComparison.OrdinalIgnoreCase)).Select(a => $"{e.Code}: {a}")).ToList();
		Check(unsaid.Count == 0, $"{unsaid.Count} phrase(s) of the catalog stand in no sentence of the program: " + string.Join(" || ", unsaid));
		// the nearer entry wins: a limit before "the window did not come", an empty result before the tool's name
		Equal("TR-408", RunnerErrors.Find("xLODGen's options did not appear within the step's 120 minute limit")?.Code, "the step's limit");
		Equal("TR-433", RunnerErrors.Find("xLODGen's options did not appear, and the tool's log said nothing new for 15 minutes")?.Code, "a window that never came");
		Equal("TR-411", RunnerErrors.Find("the grass cache looks empty (3 files)")?.Code, "almost nothing made");
		Equal("TR-433", RunnerErrors.Find("DynDOLOD: no Start button in its options window (DynDOLOD needs Expert mode)")?.Code, "the window, not the tool's own words");
		Equal(RunnerErrors.ToolsOwnWords, RunnerErrors.Find("Pandora: something only Pandora would say")?.Code, "what a tool itself said");
		Equal(RunnerErrors.ToolsOwnWords, RunnerErrors.Find("DynDOLOD reported an error: Error: could not start the export, did not write the file")?.Code,
			"the tool's own words choose no entry of the runner's");
		Equal(RunnerErrors.ToolsOwnWords, RunnerErrors.All[^1].Code, "and that entry is the last one asked");
		// every place a tool's or the game's own words follow the runner's: only the runner's words choose
		Equal(RunnerErrors.ToolsOwnWords, RunnerErrors.Find("Pandora logged errors: could not start the engine | the job ended with exit code 3")?.Code, "Pandora's log lines choose nothing");
		Equal(RunnerErrors.ToolsOwnWords, RunnerErrors.Find("PGPatcher asks a question this step does not answer: could not start the export?")?.Code, "nor a tool's question");
		Equal("TR-415", RunnerErrors.Find("the game shows a box this step does not answer: Mod Organizer is open | could not start the export")?.Code, "a game box's own words choose nothing");
		Equal("TR-415", RunnerErrors.Find("the game shows a Windows box this step does not answer: the command ended with exit code 1")?.Code, "nor a Windows box's");
		Equal("TR-433", RunnerErrors.Find("Landscape Fixer shows no usable Generate button. Its window shows: could not start, ended with exit code 2.")?.Code, "nor what a tool's window shows");
		Check(RunnerErrors.Find("the after-run command ended with exit code 4: cmd /c exit 4") is { } own && own.Code != RunnerErrors.ToolsOwnWords, "the runner's own exit-code words are never cut away");
		// a tool's own documented error goes before the catalog's general words for "the tool said so"
		var memory = Explain.For("dyndolod", "DynDOLOD: Error: Out of memory");
		Check(memory is { Code: null, Help: "https://dyndolod.info/FAQ" }, "the tool's own help first: " + memory);
		Check(Explain.For("pandora", "Pandora: something only Pandora would say") is { Code: RunnerErrors.ToolsOwnWords }, "the general words where the tool's help has none");
		// a place that is no place is named at the check, where it was read as "end"
		var odd = Setup.FromJson(new JsonObject { ["placement"] = JsonNode.Parse("[[\"Mine.esp\", \"afer:Skyrim.esm\"], [\"Other.esp\", \"after:Skyrim.esm\"], [\"Last.esp\", \"end\"], [\"Top.esp\", \"last_master\"]]") }).Problems();
		var named = odd.Where(p => p.Contains("a place is last_master", StringComparison.Ordinal)).ToList();
		Check(named.Count == 1 && named[0].Contains("Mine.esp", StringComparison.Ordinal) && RunnerErrors.Find(named[0])?.Code == "TR-118", "the one slip is named, the three places are not: " + string.Join(" | ", odd));
		// a plugin named twice under "placeAfter" in other letters is read once, the first time - never a throw after a step
		var twice = Setup.FromJson(new JsonObject { ["placeAfter"] = JsonNode.Parse("{\"DynDOLOD.esm\": \"PGPatcher.esp\", \"dyndolod.esm\": \"Other.esp\", \"Lone.esp\": 3}") });
		Equal(2, twice.PlaceAfter.Count, "each plugin once (a number is a value too)");
		Equal("PGPatcher.esp", twice.PlaceAfter["DYNDOLOD.ESM"], "the first one, found in any letter case");
	}

	// ... and that guard is a real one: a planted refusal nobody put in the catalog is caught, a note and a known one are not
	static void T_ARefusalWithoutAnEntryIsCaught()
	{
		var dir = Path.Combine(Path.GetTempPath(), "Tool Runner tests", "refusals " + Guid.NewGuid().ToString("N")[..8]);
		Directory.CreateDirectory(dir);
		try {
			File.WriteAllText(Path.Combine(dir, "Planted.cs"), """
				class Planted
				{
					IEnumerable<Issue> Check(string a_x, bool a_soft)
					{
						yield return new Issue(Key, true, $"the moon is in the wrong phase ({a_x}) - wait a week");
						yield return new Issue(Key, false, "the tide is out, which only slows things");
						yield return new Issue("", true, "the game is running (" + string.Join(", ", a_x) + ") - close it first");
						yield return new Issue(Key, a_soft, "decided elsewhere whether this one stops");
					}
					// return Refuse("a comment is no refusal");
					RunOutcome Go() => Refuse($"the stars said no: {1 + (2)} \"quoted\" (and bracketed)");
				}
				""");
			var missing = RefusalsNotInTheCatalog(dir, out var seen);
			Equal(3, seen, "the two stopping findings and the refusal were read, the note, the undecided one and the comment were not");
			Equal(2, missing.Count, "the two nobody put in the catalog: " + string.Join(" | ", missing));
			Check(missing.Any(x => x.Contains("the moon is in the wrong phase ( ... ) - wait a week", StringComparison.Ordinal)), "a finding, with a gap where its value goes: " + missing[0]);
			Check(missing.Any(x => x.Contains("the stars said no:  ...  \"quoted\" (and bracketed)", StringComparison.Ordinal)), "a refusal read to the bracket that closes it: " + string.Join(" | ", missing));
		} finally {
			Directory.Delete(dir, true);
		}
	}

	// the runner's own problems and the tools' documented errors answer through one door
	static void T_AProblemComesWithWhatToDo()
	{
		var game = Explain.For("", "the game is running (SkyrimSE.exe) - close it first");
		Check(game is { Code: "TR-203", Help: null } && game.Todo.Contains("Close the game", StringComparison.Ordinal), "the runner's own");
		Check(!game!.What.Contains("launcher", StringComparison.Ordinal), "only what is looked for is named: Skyrim's launcher holds no run back");
		var memory = Explain.For("dyndolod", "DynDOLOD's log ended with: Out of memory");
		Check(memory is { Code: null } && memory.Help == "https://dyndolod.info/FAQ" && memory.Todo.Contains("page file", StringComparison.Ordinal), "a tool's own, from its documentation");
		Check(Explain.For("pandora", "something nobody has seen before") == null, "nothing is made up for what nobody knows");
		// the nearer entry wins where two share words
		Equal("TR-407", RunnerErrors.Find("Steam did not start within 3 minutes - start it, then start the run again")?.Code, "Steam's own, not the tool start's");
		Equal("TR-406", RunnerErrors.Find("DynDOLOD did not start within 3 minutes")?.Code, "a tool that did not come up");
		Equal("TR-406", RunnerErrors.Find(Mo2Control.NotStarted("\"D:\\Tools\\Synthesis.exe\"") + " (code 9)")?.Code, "a tool Windows does not start");
		Equal("TR-451", RunnerErrors.Find(Mo2Control.NotStarted("\"D:\\MO2\\ModOrganizer.exe\" -p Test moshortcut://:TexGen") + $" ({Mo2Control.StartCode(8)})")?.Code, "Mod Organizer itself: never \"start it through Mod Organizer\"");
		Equal("TR-452", RunnerErrors.Find(Mo2Control.NotStarted("\"D:\\MO2\\ModOrganizer.exe\"") + " (its management service did not answer within 2 minutes)")?.Code, "Windows' own service, never the program it was to start");
		Equal("TR-116", RunnerErrors.Find("could not start: prepare.cmd")?.Code, "a setup's own command");
		Equal("TR-111", RunnerErrors.Find("Mod Organizer's program is not set")?.Code, "the setup's folder, not a step's setting");
		Equal("TR-410", RunnerErrors.Find("the step's setting \"executable\" is not set")?.Code, "a step's setting");
		var lines = Explain.Lines("", "another Mod Organizer is open (C:\\Other\\ModOrganizer.exe) - close it first");
		Check(lines.Count == 2 && lines[1].StartsWith("  What to do: ", StringComparison.Ordinal) && lines[1].EndsWith("[TR-211]", StringComparison.Ordinal), "as lines for a person: " + string.Join(" | ", lines));
	}

	// the program's own small files beside the setups are no setups; an output two steps name is
	// counted once; a shader cache (most runs build none) never refuses a start; a tool's own words are never taken for the runner's
	static void T_StoreFilesSharedOutputsAndAToolsOwnWords()
	{
		Check(Setup.IsStore(@"C:\x\Setups\tool versions.json") && Setup.IsStore(@"C:\x\Setups\Output Sizes.json") && !Setup.IsStore(@"C:\x\Setups\My Profile.json"),
			"the tools' versions and the outputs' sizes are the program's own files, a setup is not");
		using var f = new FakeMo2();
		var lod = Path.Combine(f.Root, "lod");
		var setup = f.WriteSetup(
			("shaders", new JsonObject { ["caches"] = new JsonArray(new JsonObject { ["shader_mod"] = "Base Mod", ["output_mod"] = "Output A" }) }),
			("xlodgen", new JsonObject { ["output_mod"] = "Output B", ["output_dir"] = lod }),
			("acmos", new JsonObject { ["then_move_to_mod"] = "Output B", ["reads"] = lod }));
		var mo2 = Mo2Instance.Load(f.Exe, f.Instance);
		const long gb = 1L << 30;
		var probes = new DiskForecast.Probes(_ => "X", _ => 100 * gb, _ => 10 * gb);
		var parts = DiskForecast.Build(setup, mo2, setup.EnabledSteps, probes).Disks.Single().Parts;
		Equal(1, parts.Count(p => p.Needed && p.What.Contains("Output B", StringComparison.Ordinal)), "the terrain LOD two steps name is one output");
		Check(parts.Any(p => p.What.Contains("Output A", StringComparison.Ordinal)) && parts.Where(p => p.What.Contains("Output A", StringComparison.Ordinal)).All(p => !p.Needed),
			"a shader cache's room is told, and never refuses a start");
		setup.Root["shaderRebuild"] = "always";
		Check(DiskForecast.Build(setup, mo2, setup.EnabledSteps, probes).Disks.Single().Parts.Any(p => p.Needed && p.What.Contains("Output A", StringComparison.Ordinal)),
			"unless the setup rebuilds the caches every run");
		Equal(RunnerErrors.ToolsOwnWords, RunnerErrors.Find("DynDOLOD: the output path is not set in this preset, and there are no steps left")?.Code,
			"a tool's own words are told as the tool's own, never taken for one of the runner's refusals");
		Equal("TR-112", RunnerErrors.Find("the setup has no steps")?.Code, "the setup's own are");
	}

	// a kept file whose backup is on a drive that is not there is asked
	// again; a folder half moved into the backup gets its part back beside what stayed; the cache that stood in overwrite never
	// comes back over a new cache; the grass wrapper's exit line stands alone; the window says a run ended only once it is over
	static void T_BackupsThatAreGoneAndHalfMovedFoldersComeRight()
	{
		using var f = new FakeMo2();
		f.WriteSetup(("landscapefixer", new JsonObject { ["output_mod"] = "Output A" }));
		var ctx = StepContext(f, "landscapefixer");
		using var ctxLog = ctx.Log;
		var ini = Path.Combine(f.Root, "tool.ini");
		File.WriteAllText(ini, "set for the run");
		if (Enumerable.Range('D', 23).Select(c => (char)c + @":\").FirstOrDefault(d => !Directory.Exists(d)) is { } noDrive) {
			ctx.Journal.Kept.Add(new KeptFile { Path = ini, Backup = Path.Combine(noDrive, "backup", "1 tool.ini") });
			Equal(1, StepKit.PutFilesBack(ctx).Count, "a backup on a drive that is not there: not put back");
			Check(!ctx.Journal.Kept[0].Done, "and asked again when the drive is back");
			ctx.Journal.Kept.Clear();
		}
		ctx.Journal.Kept.Add(new KeptFile { Path = ini, Backup = Path.Combine(f.Backups, "cleared away", "1 tool.ini") });
		Equal(0, StepKit.PutFilesBack(ctx).Count, "a backup that was cleared away holds no later put-back up");
		Check(ctx.Journal.Kept[0].Done && File.ReadAllText(ini) == "set for the run", "the file is left as it is");

		var grass = Path.Combine(f.Overwrite, "grass");
		var parked = Path.Combine(ctx.BackupFolder, "outputs", "overwrite grass (before)");
		Directory.CreateDirectory(grass);
		Directory.CreateDirectory(parked);
		File.WriteAllText(Path.Combine(grass, "stayed.cgid"), "the player's, never moved");
		File.WriteAllText(Path.Combine(parked, "moved.cgid"), "the player's, moved before the copy failed");
		ctx.Journal.Parked.Add(new ParkRecord { Step = "grass", Mod = "overwrite grass (before)", From = grass, To = parked, IsFolder = true });
		Equal(0, Runner.PutBackParked(ctx, "grass").Count, "a folder half moved into the backup is put back");
		Check(File.Exists(Path.Combine(grass, "stayed.cgid")) && File.Exists(Path.Combine(grass, "moved.cgid")), "both parts stand in overwrite again");
		Check(!Directory.Exists(Path.Combine(ctx.BackupFolder, "unfinished")), "nothing of the player's is taken for a half-written output");

		var owCache = Path.Combine(f.Overwrite, "ShaderCache");
		var oldCache = Path.Combine(ctx.BackupFolder, "outputs", "overwrite ShaderCache (before)");
		Directory.CreateDirectory(oldCache);
		File.WriteAllText(Path.Combine(oldCache, "old.bin"), "the cache from before the run");
		ctx.Journal.Parked.Add(new ParkRecord { Step = "shaders", Mod = "overwrite ShaderCache (before)", From = owCache, To = oldCache, IsFolder = true, Moved = true });
		var cache = new ShaderStep.Cache("Base Mod", "Output A", null);
		ShaderStep.Keep(ctx, [cache], cache, ctx.Profile.States());
		Equal(0, Runner.PutBackParked(ctx, "shaders").Count, "a later failure in the shaders step");
		Check(!File.Exists(Path.Combine(owCache, "old.bin")), "never brings the old cache back over the one just built");

		var wrapper = GrassStep.WrapperText(@"C:\x\FasterNGIO.exe", "--world all", @"C:\x\output.txt");
		var open = GrassStep.WrapperRefuses(@"C:\x\FasterNGIO.exe", "--world \"Tamriel");
		Check(open != null && RunnerErrors.Find(open) != null && GrassStep.WrapperRefuses(@"C:\x\FasterNGIO.exe", "--world \"Tamriel\"") == null, "a quote left open is refused, a closed one is not: " + open);
		Check(wrapper.Contains("set TRCODE=%ERRORLEVEL%\r\necho.>>", StringComparison.Ordinal) && wrapper.Contains("echo exit code %TRCODE% >>", StringComparison.Ordinal),
			"the wrapper writes a line break before its exit line: " + wrapper);
		Equal("0", GrassStep.WrapperExit("started\r\nGenerating 100%\r\nexit code 0 \r\n"), "which is then read as the end");

		Check(!ToolRunner.App.MainViewModel.RunEnded(true, true, RunState.Finished), "finished and still at its last chores: not said yet");
		Check(ToolRunner.App.MainViewModel.RunEnded(true, false, RunState.Finished), "over, with its verdict written: said");
		Check(ToolRunner.App.MainViewModel.RunEnded(true, false, RunState.Failed), "a run that failed is said too");
		Check(!ToolRunner.App.MainViewModel.RunEnded(false, false, RunState.Finished), "a run that was over at the first look is not news");
		Check(!ToolRunner.App.MainViewModel.RunEnded(true, false, RunState.Running), "an engine that died is the interrupted run's band, not this notice");
	}

	// a run is named by the second it began: one begun within the same second never takes the earlier one's folder (its record and
	// its copy of the order files - what an undo of the earlier run puts back)
	static void T_TwoRunsInOneSecondKeepTheirOwnRecords()
	{
		using var f = new FakeMo2();
		StepRegistry.Replace(new FakeStep("landscapefixer", (ctx, s) => WriteOutput(ctx, "landscapefixer", "Output A", "OutA.esp")));
		f.WriteSetup(("landscapefixer", new JsonObject { ["output_mod"] = "Output A" }));
		var runs = new List<RunOutcome>();
		for (var i = 0; i < 3; ++i) {
			runs.Add(Runner.Run(new RunRequest(f.SetupFile, f.Data)));
			Equal(RunState.Finished, runs[^1].State, runs[^1].Verdict);
		}
		Equal(3, runs.Select(r => r.Folder).Distinct(StringComparer.OrdinalIgnoreCase).Count(), "three runs, three record folders");
		Equal(3, Journal.All(Runner.RunsDir(f.Data)).Count(), "and three records");
		Check(runs.All(r => Directory.Exists(Path.Combine(r.Folder!, "profile before"))), "each with its own copy of the order files");
	}

	// The PC's clock goes back between two runs (the hour a daylight change repeats; hours, where Linux and Windows on one PC disagree
	// about it): the second is the last one all the same - an undo took the first back and laid its old outputs over the second's
	static void T_AClockThatGoesBackMixesUpNoRuns()
	{
		using var f = new FakeMo2();
		var n = 0;
		StepRegistry.Replace(new FakeStep("landscapefixer", (ctx, s) => {
			WriteOutput(ctx, "landscapefixer", "Output A", "OutA.esp");
			File.WriteAllText(Path.Combine(ctx.Mo2.ModDir("Output A"), "made.txt"), "run " + ++n);
		}));
		f.WriteSetup(("landscapefixer", new JsonObject { ["output_mod"] = "Output A" }));
		var made = Path.Combine(f.Mods, "Output A", "made.txt");
		File.WriteAllText(made, "the player's");
		var now = new DateTime(2026, 10, 25, 2, 30, 0, DateTimeKind.Local);
		try {
			foreach (var hours in new[] { 0, -1, -9, 0 }) {
				Runner.Clock = () => now.AddHours(hours);
				Equal(RunState.Finished, Runner.Run(new RunRequest(f.SetupFile, f.Data)).State, $"a run with the clock {hours} hours off");
				Equal($"run {n}", Journal.All(Runner.RunsDir(f.Data)).First() is var last && last.Started == now.AddHours(hours) ? $"run {n}" : "another one", "the newest is the one that ran last, with the time its clock had");
			}
			var runs = Journal.All(Runner.RunsDir(f.Data)).ToList();
			Equal(4, runs.Select(j => j.Id).Distinct().Count(), "four names: " + string.Join(", ", runs.Select(j => j.Id)));
			Check(runs.Zip(runs.Skip(1)).All(p => p.First.IsAfter(p.Second) && !p.Second.IsAfter(p.First)), "each after the one before it");
			Check(Runner.Undo(runs[1]).Verdict.Contains("only the last run can be undone", StringComparison.Ordinal), "never one before the last");
			foreach (var (j, left) in runs.Zip(["run 3", "run 2", "run 1", "the player's"])) {
				Equal(RunState.Restored, Runner.Undo(j).State, "undone, the newest first: " + j.Id);
				Equal(left, File.ReadAllText(made), "what stood before it is back");
			}
		} finally {
			Runner.Clock = () => DateTime.Now;
		}
	}

	// a step whose own check stops a run
	sealed class BlockedStep(string a_key, string a_why) : IStep
	{
		public string Key => a_key;
		public void Run(RunContext a_ctx, StepSettings a_s) => throw new InvalidOperationException("must not run");
		public IEnumerable<Issue> Check(CheckContext a_c, StepSettings a_s) => [new Issue(a_key, true, a_why), new Issue(a_key, false, "a note beside it")];
	}

	// a dry run goes through the very gate a start does, says what the start would, and writes nothing anywhere
	static void T_ADryRunSaysWhatAStartWouldAndChangesNothing()
	{
		using var f = new FakeMo2();
		var ran = false;
		StepRegistry.Replace(new FakeStep("landscapefixer", (ctx, s) => ran = true));
		f.WriteSetup(("landscapefixer", new JsonObject { ["output_mod"] = "Output A" }));
		static Dictionary<string, (long, DateTime)> Tree(string a_dir) =>
			Directory.EnumerateFiles(a_dir, "*", SearchOption.AllDirectories).ToDictionary(p => p, p => (new FileInfo(p).Length, File.GetLastWriteTimeUtc(p)));
		var req = new RunRequest(f.SetupFile, f.Data);
		var before = Tree(f.Root);
		var dry = DryRun.Make(req);
		Check(dry.Starts && dry.Preview != null && !ran, "it would start, and nothing ran: " + string.Join("; ", dry.Refusals.Select(x => x.Text)));
		var lines = dry.Lines(_ => null);
		Check(lines[0].Contains("would go ahead", StringComparison.Ordinal) && lines.Any(l => l.Contains("Landscape Fixer", StringComparison.Ordinal)) && lines[^1] == "Nothing has been changed yet.",
			"in words: " + string.Join(" | ", lines));
		var after = Tree(f.Root);
		Check(before.Count == after.Count && before.All(p => after.TryGetValue(p.Key, out var a) && a == p.Value), "not one file made, changed or removed");
		using (var free = Runner.HoldIfFree()) {
			Check(free != null, "the run lock is let go");
		}

		// every refusal reads as the start's own would
		void Same(string a_what)
		{
			var d = DryRun.Make(req);
			var r = Runner.Run(req);
			Check(!d.Starts && r.Folder == null, a_what + ": both refuse");
			Equal(r.Verdict, "not started: " + string.Join("; ", d.Refusals.Select(x => x.Step == "" ? x.Text : $"{StepCatalog.Name(x.Step)}: {x.Text}")), a_what);
		}
		StepRegistry.Replace(new BlockedStep("landscapefixer", "its tool is nowhere to be found"));
		Same("a step's own check");
		var blocked = DryRun.Make(req);
		Check(blocked.Refusals.Single().Step == "landscapefixer" && blocked.Notes.Any(n => n.Text == "a note beside it") && blocked.Preview != null,
			"the step is named, its note kept apart, and what the run would do is still shown");
		StepRegistry.Replace(new FakeStep("landscapefixer", (ctx, s) => ran = true));
		Preflight.GameCheck = () => ["SkyrimSE.exe"];
		try {
			Same("the game running");
			Check(DryRun.Make(req).Lines(_ => null).Any(l => l.Contains("What to do: Close the game", StringComparison.Ordinal)), "each reason with what to do");
		} finally {
			Preflight.GameCheck = () => [];
		}
		// while another run goes, that is the one answer
		using (var holding = new ManualResetEventSlim())
		using (var done = new ManualResetEventSlim()) {
			var other = new Thread(() => {
				using var h = Runner.HoldIfFree();
				holding.Set();
				done.Wait();
			});
			other.Start();
			holding.Wait();
			var busy = DryRun.Make(req);
			done.Set();
			other.Join();
			Check(!busy.Starts && busy.Refusals.Single().Text.Contains("another run is going", StringComparison.Ordinal) && busy.Preview == null, "another run going is said, and nothing else");
		}
		var cut = new Journal { Id = "2026-01-01 00-00-00 Test", Folder = Path.Combine(Runner.RunsDir(f.Data), "2026-01-01 00-00-00 Test"), SetupFile = f.SetupFile, SetupName = "Test",
			Profile = "Test", State = RunState.Running, Started = DateTime.Now.AddHours(-1) };
		Directory.CreateDirectory(cut.Folder);
		cut.Save();
		Same("an earlier run that was cut off");
		Directory.Delete(cut.Folder, true);
		File.WriteAllText(f.SetupFile, "{ not a setup");
		Same("a setup that does not read");
		Check(!ran, "and through all of it nothing ran");
	}

	// a run that ended is summed up: for the window's card, the end of the simple log and the command line
	static void T_ARunThatEndedIsSummedUp()
	{
		using var f = new FakeMo2();
		var realDyndolod = StepRegistry.For("dyndolod")!;
		var realPandora = StepRegistry.For("pandora")!;
		try {
			StepRegistry.Replace(new FakeStep("landscapefixer", (ctx, s) => WriteOutput(ctx, "landscapefixer", "Output A", "OutA.esp")));
			StepRegistry.Replace(new FakeStep("dyndolod", (ctx, s) => throw new StepFailedException("DynDOLOD's log ended with: Out of memory")));
			StepRegistry.Replace(new FakeStep("pandora", (ctx, s) => { }));
			f.WriteSetup(("landscapefixer", new JsonObject { ["output_mod"] = "Output A" }), ("dyndolod", new JsonObject { ["output_mod"] = "Output B" }), ("pandora", []));
			var r = Runner.Run(new RunRequest(f.SetupFile, f.Data));
			Equal(RunState.Failed, r.State, r.Verdict);
			var j = Journal.Load(r.Folder!);
			var s = RunSummary.Of(j);
			string Row(string a_label) => string.Join(" | ", s.Rows.Where(x => x.Label == a_label).Select(x => x.Text));
			Check(s.Kind == "bad" && s.Title.StartsWith("Stopped by a problem after ", StringComparison.Ordinal), s.Title);
			Check(Row("Steps") == "1 of 3 finished; DynDOLOD did not finish; not reached: Pandora Behaviour Engine+", Row("Steps"));
			Check(Row("Why").Contains("Out of memory", StringComparison.Ordinal) && Row("What to do").Contains("page file", StringComparison.Ordinal), "why, and the tool's own advice: " + Row("What to do"));
			Check(Row("New output").StartsWith("Output A (", StringComparison.Ordinal), "what it built, with its size: " + Row("New output"));
			Check(Row("Next").Contains("Run again from DynDOLOD", StringComparison.Ordinal), Row("Next"));
			var simple = File.ReadAllText(Path.Combine(r.Folder!, RunLog.SimpleName));
			Check(simple.Contains(s.Title, StringComparison.Ordinal) && simple.Contains("  Next: ", StringComparison.Ordinal), "the simple log ends with the same summary");

			StepRegistry.Replace(new FakeStep("dyndolod", (ctx, s) => WriteOutput(ctx, "dyndolod", "Output B", "OutB.esp")));
			r = Runner.Run(new RunRequest(f.SetupFile, f.Data));
			Equal(RunState.Finished, r.State, r.Verdict);
			j = Journal.Load(r.Folder!);
			s = RunSummary.Of(j);
			Check(s.Kind == "good" && s.Title.StartsWith("Finished in ", StringComparison.Ordinal) && Row("Steps") == "3 of 3 finished", s.Title + " / " + Row("Steps"));
			Check(Row("New outputs").Contains("Output A", StringComparison.Ordinal) && Row("New outputs").Contains("Output B", StringComparison.Ordinal), Row("New outputs"));
			Check(Row("Next").StartsWith("Nothing left to do", StringComparison.Ordinal) && Row("Old outputs").Contains(j.BackupDir, StringComparison.Ordinal), Row("Next") + " / " + Row("Old outputs"));
			Check(Row("Why") == "" && Row("What to do") == "", "nothing to explain after a run that finished");
			// what took longest: steps of seconds are not named, and a night the PC slept through is no tool's work
			j.Steps.Add(new StepRecord { Key = "synthesis", Name = "Synthesis", State = StepState.Done });
			foreach (var (x, minutes, awake) in j.Steps.Zip([0.3, 0.5, 0.4, 0.9]).Select(z => (z.First, z.Second, (double?)null)).ToList()) {
				(x.Started, x.Ended, x.AwakeSeconds) = (j.Started, j.Started.AddMinutes(minutes), awake);
			}
			s = RunSummary.Of(j);
			Equal("", Row("Took longest"), "every step took seconds: no such line");
			(j.Steps[0].Ended, j.Steps[0].AwakeSeconds) = (j.Started.AddHours(9), 300);
			j.Steps[3].Ended = j.Started.AddMinutes(20);
			s = RunSummary.Of(j);
			Equal("Synthesis 20 min, Landscape Fixer 5 min", Row("Took longest"), "the PC slept in the first one");
			// a damaged record: a number that is no time is none, and the clock counts
			foreach (var odd in new[] { 1e300, -5, double.MaxValue, 1e12 }) {
				j.Steps[0].AwakeSeconds = odd;
				Equal(TimeSpan.FromHours(9), j.Steps[0].Took!.Value, $"{odd} seconds");
				_ = RunSummary.Of(j).Lines().ToList();
			}
			// a run that was cut off says what to press
			j.State = RunState.Running;
			Check(RunSummary.Of(j) is { Kind: "bad", Title: "Did not finish" } cutOff && cutOff.Rows.Any(x => x.Label == "Next" && x.Text.Contains("Put the profile back", StringComparison.Ordinal)), "a run that was cut off");
			Check(RunSummary.Of(j).Rows.Any(x => x.Label.StartsWith("New output", StringComparison.Ordinal) && x.Text.Contains("switched on once the profile is put back", StringComparison.Ordinal)),
				"its outputs are built, not yet on");
			j.Undoing = true;
			Check(RunSummary.Of(j).Rows.Any(x => x.Label.StartsWith("New output", StringComparison.Ordinal) && x.Text.Contains("sets them aside", StringComparison.Ordinal)),
				"an undo that was cut off sets them aside when it is finished - never 'switched on'");
			j.Undoing = false;
		} finally {
			StepRegistry.Replace(realDyndolod);
			StepRegistry.Replace(realPandora);
		}
	}

	// DynDOLOD built from scratch over an output a save may have been played with: the check and the summary say that such a save needs the clean save - never
	// where nothing old was put away, a clean save is made, or the run is for a new game
	static void T_AnOldSaveIsToldOfItsCleanSave()
	{
		const string save = "needs DynDOLOD's clean save";
		using var f = new FakeMo2();
		var real = StepRegistry.For("dyndolod")!;
		try {
			StepRegistry.Replace(new FakeStep("dyndolod", (ctx, s) => {
				WriteOutput(ctx, "dyndolod", "Output B", "OutB.esp");
				FakeMo2.Plugin(Path.Combine(ctx.Mo2.ModDir("Output B"), "DynDOLOD.esp"), false);
			}));
			f.WriteSetup(("dyndolod", new JsonObject { ["output_mod"] = "Output B" }));
			(Journal J, string Next) Ran()
			{
				var r = Runner.Run(new RunRequest(f.SetupFile, f.Data));
				Equal(RunState.Finished, r.State, r.Verdict);
				var j = Journal.Load(r.Folder!);
				return (j, RunSummary.Of(j).Rows.Single(x => x.Label == "Next").Text);
			}
			Check(Ran().Next.StartsWith("Nothing left to do", StringComparison.Ordinal), "the first DynDOLOD of this profile: no save knows an older one");
			var second = Ran();
			Check(second.Next.Contains(save, StringComparison.Ordinal), "built again over it: " + second.Next);
			// a run that got no further than DynDOLOD says it beside what is next, one that was undone says nothing of it
			(second.J.State, second.J.Undone) = (RunState.Stopped, false);
			second.J.Steps.Add(new StepRecord { Key = "pandora", Name = "Pandora", State = StepState.Stopped });
			var rows = RunSummary.Of(second.J).Rows;
			Check(rows.Any(x => x.Label == "Note" && x.Text.Contains(save, StringComparison.Ordinal)) && !rows.Single(x => x.Label == "Next").Text.Contains(save, StringComparison.Ordinal), "as a note: " + string.Join(" | ", rows));
			second.J.Undone = true;
			Check(RunSummary.Of(second.J).Rows.All(x => !x.Text.Contains(save, StringComparison.Ordinal)), "undone: the old output is back");
			second.J.Undone = false;
			second.J.Step("dyndolod")!.State = StepState.Failed;
			Check(RunSummary.Of(second.J).Rows.All(x => !x.Text.Contains(save, StringComparison.Ordinal)), "DynDOLOD did not finish: its old output is back");

			string Told(Setup a_setup) => string.Join(" | ", new DynDolodStep().Check(new CheckContext { Setup = a_setup, Mo2 = Mo2Instance.Load(f.Exe, f.Instance), Profile = ProfileOf(f), States = ProfileOf(f).States() },
				new StepSettings(a_setup.StepSettings("dyndolod")!)).Where(i => i.Text.Contains(save, StringComparison.Ordinal)).Select(i => i.Blocking ? "stops" : "note"));
			Equal("note", Told(Setup.Load(f.SetupFile)), "said before the run, and nothing is held back by it");
			Equal("", Told(f.WriteSetup(("cleansave", []), ("dyndolod", new JsonObject { ["output_mod"] = "Output B" }))), "a clean save is made");
			var fresh = f.WriteSetup(("dyndolod", new JsonObject { ["output_mod"] = "Output B" }));
			fresh.Root["newGame"] = true;
			Equal("", Told(fresh), "a new game has no save to clean");
			Equal("", Told(f.WriteSetup(("dyndolod", new JsonObject { ["output_mod"] = "Output A" }))), "another mod's old output is none of this step's");
			Equal("note", Told(f.WriteSetup(("dyndolod", new JsonObject { ["output_mod"] = "Output A", ["replaces"] = new JsonArray("Output B") }))), "one the step replaces is");

			// told by what the run did, not by what the setup could: DynDOLOD alone, with the clean save left out
			f.WriteSetup(("cleansave", []), ("dyndolod", new JsonObject { ["output_mod"] = "Output B" }));
			var alone = Runner.Run(new RunRequest(f.SetupFile, f.Data, "dyndolod"));
			Equal(RunState.Finished, alone.State, alone.Verdict);
			Check(RunSummary.Of(Journal.Load(alone.Folder!)).Rows.Single(x => x.Label == "Next").Text.Contains(save, StringComparison.Ordinal), "a run of DynDOLOD alone makes no clean save");
			// ... and a run that goes on where one stopped has that one's clean save
			var day = new DateTime(2026, 1, 1, 12, 0, 0);
			Journal Made(int a_day, params (string Key, StepState State)[] a_steps) => new() { Id = $"2026-01-{a_day:00} 12-00-00", SetupFile = f.SetupFile, Started = day.AddDays(a_day - 1),
				Steps = [.. a_steps.Select((s, i) => new StepRecord { Key = s.Key, Name = s.Key, State = s.State, Started = day.AddDays(a_day - 1).AddMinutes(i), Ended = day.AddDays(a_day - 1).AddMinutes(i + 1) })] };
			var stopped = Made(3, ("cleansave", StepState.Done), ("dyndolod", StepState.Failed));
			Check(LastRuns.SaveIsClean([stopped, Made(1, ("dyndolod", StepState.Done))], f.SetupFile), "the clean save of the run before, with no DynDOLOD built since");
			Check(!LastRuns.SaveIsClean([Made(4, ("dyndolod", StepState.Done)), stopped], f.SetupFile), "one was built since: the save may have been played with it");
			Check(!LastRuns.SaveIsClean([Made(1, ("cleansave", StepState.Done), ("dyndolod", StepState.Done))], f.SetupFile) && !LastRuns.SaveIsClean([Made(2, ("cleansave", StepState.Failed))], f.SetupFile) &&
				!LastRuns.SaveIsClean([], f.SetupFile), "built in that very run, never made, or no run at all");
			stopped.Undone = true;
			Check(!LastRuns.SaveIsClean([stopped], f.SetupFile), "taken back");
		} finally {
			StepRegistry.Replace(real);
		}
	}

	// A setup has a step only for a tool Mod Organizer lists: one made without a tool that is on the PC, or with nothing to run, is asked about
	static void T_ASetupWithoutItsToolsIsAskedAbout()
	{
		Setup Of(params string[] a_steps) => Setup.FromJson(new JsonObject { ["steps"] = new JsonArray([.. a_steps.Select(s => new JsonObject { ["step"] = s, ["on"] = true })]) });
		Check(ToolRunner.App.NewSetupDialog.WithoutTools(Of("cleansave", "texgen"), []) == null, "every tool there is has its step");
		Check(ToolRunner.App.NewSetupDialog.WithoutTools(Of("texgen"), ["DynDOLOD", "Synthesis"]) is { } two && two.Text.Contains("DynDOLOD, Synthesis", StringComparison.Ordinal), "the ones the list lacks are named");
		Check(ToolRunner.App.NewSetupDialog.WithoutTools(Of("cleansave", "playsave"), []) is { } none && none.Text.Contains("nothing to run", StringComparison.Ordinal), "the save steps alone run no tool");
		Check(ToolRunner.App.NewSetupDialog.WithoutTools(Of("pandora"), []) == null, "one tool is enough");
	}

	// "status": what is going right now, read off the records - idle, a step working, the run waiting for the player, a run cut off
	static void T_StatusSaysWhatIsGoing()
	{
		using var f = new FakeMo2();
		var idle = RunStatus.Take(f.Data);
		Check(idle is { State: "idle", SafeToClose: true, Run: null, Last: null }, "nothing has run");
		RunStatus.Snapshot? working = null, waiting = null;
		StepRegistry.Replace(new FakeStep("landscapefixer", (ctx, s) => {
			ctx.Journal.Step("landscapefixer")!.Activity = "building";
			ctx.Journal.Step("landscapefixer")!.Progress = 0.5;
			ctx.Journal.Save();
			working = RunStatus.Take(f.Data);
			ctx.Journal.Step("landscapefixer")!.Activity = Runner.WaitingPrefix + "press Done in the window";
			ctx.Journal.Save();
			waiting = RunStatus.Take(f.Data);
			ctx.Journal.Step("landscapefixer")!.Activity = "";
			WriteOutput(ctx, "landscapefixer", "Output A", "OutA.esp");
		}));
		f.WriteSetup(("landscapefixer", new JsonObject { ["output_mod"] = "Output A" }));
		var r = Runner.Run(new RunRequest(f.SetupFile, f.Data));
		Equal(RunState.Finished, r.State, r.Verdict);
		Check(working is { State: "running", SafeToClose: false, Waiting: "" } && working.Step?.Key == "landscapefixer", "a step working: " + working?.State);
		Check(RunStatus.Lines(working!).Any(l => l.Contains("now: Landscape Fixer 50 % - building", StringComparison.Ordinal)), string.Join(" | ", RunStatus.Lines(working!)));
		Check(waiting is { State: "waiting", Waiting: "press Done in the window" }, "the run waiting for the player: " + waiting?.State);
		var after = RunStatus.Take(f.Data, f.SetupFile);
		Check(after is { State: "idle", SafeToClose: true } && after.Last?.State == RunState.Finished, "idle again, with the last run");
		Check(RunStatus.Lines(after).Any(l => l.Contains("last run: Test", StringComparison.Ordinal)) && RunStatus.Lines(after)[^1].Contains("safe to close", StringComparison.Ordinal), string.Join(" | ", RunStatus.Lines(after)));
		var json = JsonNode.Parse(Reports.Text(Reports.Status(working!, "1.0")))!;
		Check(json["state"]!.ToString() == "running" && json["currentStep"]!.ToString() == "landscapefixer" && json["safeToClose"]!.GetValue<bool>() == false &&
			json["run"]!["steps"]![0]!["progress"]!.GetValue<double>() == 0.5 && json["version"]!.ToString() == "1.0", "the same as JSON");
		// a run that was cut off (its record still says running, its program is gone)
		var cut = new Journal { Id = "2099-01-01 00-00-00 Test", Folder = Path.Combine(Runner.RunsDir(f.Data), "2099-01-01 00-00-00 Test"), SetupFile = f.SetupFile, SetupName = "Test",
			Profile = "Test", State = RunState.Running, Started = DateTime.Now.AddHours(-1) };
		Directory.CreateDirectory(cut.Folder);
		cut.Save();
		var interrupted = RunStatus.Take(f.Data);
		Check(interrupted is { State: "interrupted", Run: null } && interrupted.Interrupted != null && RunStatus.Lines(interrupted)[0].Contains("restore", StringComparison.Ordinal), "a run that was cut off");
	}

	// the command line's --json: the names a script reads stay, and a stopping finding carries its code and what to do
	static void T_JsonOutputKeepsItsNames()
	{
		using var f = new FakeMo2();
		StepRegistry.Replace(new FakeStep("landscapefixer", (ctx, s) => { }));
		var setup = f.WriteSetup(("landscapefixer", new JsonObject { ["output_mod"] = "Output A" }));
		var mo2 = Mo2Instance.Load(f.Exe, f.Instance);
		static void Has(JsonNode a_o, params string[] a_names)
		{
			foreach (var n in a_names) {
				Check(a_o.AsObject().ContainsKey(n), $"the name \"{n}\" is there: {string.Join(", ", a_o.AsObject().Select(p => p.Key))}");
			}
		}
		Preflight.GameCheck = () => ["SkyrimSE.exe"];
		try {
			var check = JsonNode.Parse(Reports.Text(Reports.Check(setup, Preflight.Run(setup, mo2, ["landscapefixer"]))))!;
			Has(check, "schema", "program", "command", "setup", "ready", "issues");
			Check(check["schema"]!.GetValue<int>() == Reports.Schema && check["command"]!.ToString() == "check" && check["program"]!.ToString() == Brand.Name && !check["ready"]!.GetValue<bool>(), "the head");
			var game = check["issues"]!.AsArray().Single(i => i!["text"]!.ToString().Contains("the game is running", StringComparison.Ordinal))!;
			Has(game, "step", "stepName", "blocks", "text", "code", "means", "todo", "help");
			Check(game["blocks"]!.GetValue<bool>() && game["code"]!.ToString() == "TR-203" && game["todo"]!.ToString().Length > 10, "a stopping finding carries its code and what to do");
			var dry = JsonNode.Parse(Reports.Text(Reports.DryRun(DryRun.Make(new RunRequest(f.SetupFile, f.Data)), _ => TimeSpan.FromMinutes(3))))!;
			Has(dry, "wouldStart", "refusals", "notes", "preview");
			Check(!dry["wouldStart"]!.GetValue<bool>() && dry["refusals"]!.AsArray().Count == 1 && dry["preview"]!["steps"]![0]!["key"]!.ToString() == "landscapefixer" &&
				dry["preview"]!["steps"]![0]!["usualSeconds"]!.GetValue<double>() == 180, "a dry run: refused, with what it would do");
		} finally {
			Preflight.GameCheck = () => [];
		}
		var preview = JsonNode.Parse(Reports.Text(Reports.Preview(setup, RunPreview.Build(setup, mo2, setup.EnabledSteps), _ => null)))!;
		Has(preview, "steps", "offForTheRun", "replacedForGood", "startsTheGame", "closesMo2", "leftOutForNewGame", "commandsBefore", "commandsAfter", "disk", "sizeNotKnown");
		Check(preview["steps"]![0]!["usualSeconds"] == null && preview["offForTheRun"]!.AsArray().Any(m => m!["mod"]!.ToString() == "Output A"), "a preview");
		var tools = Reports.Tools([new ToolFinder.Row(new ToolFinder.Tool("dyndolod", "DynDOLOD", ["DynDOLODx64.exe"], "", "https://dyndolod.info", "its own folder"), ToolFinder.Found.Missing, null)], null);
		Check(tools["tools"]![0]!["state"]!.ToString() == "notFound" && tools["added"] == null, "tools");
		var when = new DateTime(2026, 1, 2, 3, 4, 5);
		var changes = Reports.Changes(setup, when, 2, [new Mo2Changes.Change(when, "outside the runner", "A Mod", "ticked", ["Test"])]);
		Check(changes["watchedSince"]!.ToString() == "2026-01-02T03:04:05" && changes["newChanges"]!.GetValue<int>() == 2 && changes["changes"]![0]!["profiles"]![0]!.ToString() == "Test", "changes");
		var refused = Reports.Outcome(new RunOutcome(RunState.Failed, "not started: the game is running (SkyrimSE.exe) - close it first", null), null);
		Check(!refused["started"]!.GetValue<bool>() && refused["code"]!.ToString() == "TR-203" && refused["run"] == null, "a start that was refused");
		Equal("retry", Reports.Outcome(new RunOutcome(RunState.Failed, "no", null), null, "retry")["command"]!.ToString(), "a retry answers as one");
		var ended = Runner.Run(new RunRequest(f.SetupFile, f.Data));
		var outcome = JsonNode.Parse(Reports.Text(Reports.Outcome(ended, Journal.Load(ended.Folder!))))!;
		Has(outcome, "state", "started", "verdict", "run", "summary");
		Check(outcome["state"]!.ToString() == "finished" && outcome["run"]!["steps"]![0]!["state"]!.ToString() == "done" && outcome["summary"]!.AsArray().Any(x => x!["label"]!.ToString() == "Next"), "a run's end");
	}

	// the real program, started the way a script starts it: one JSON object on its output and an exit code - no window, nothing else
	static void T_TheProgramAnswersAScriptInJson()
	{
		Check(File.Exists(Path.Combine(AppContext.BaseDirectory, Brand.Name + ".exe")), "the program sits beside the tests");
		// a copy with a data folder of its own beside it (never under the temp folder: there its data would be elsewhere - AppPaths)
		var scratch = CopyPlace("json");
		try {
			foreach (var file in Directory.GetFiles(AppContext.BaseDirectory, "*", SearchOption.AllDirectories)) {
				var rel = Path.GetRelativePath(AppContext.BaseDirectory, file);
				if (!rel.StartsWith(Brand.Name + " Data", StringComparison.OrdinalIgnoreCase) && !rel.StartsWith("logs", StringComparison.OrdinalIgnoreCase)) {
					Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(scratch, rel))!);
					File.Copy(file, Path.Combine(scratch, rel));
				}
			}
			// its own data folder beside it before it starts: an app-data folder this PC chose for every copy never takes it
			Directory.CreateDirectory(Path.Combine(scratch, Brand.Name + " Data"));
			(int Exit, string Out) Ask(params string[] a_args)
			{
				var psi = new ProcessStartInfo(Path.Combine(scratch, Brand.Name + ".exe")) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, StandardOutputEncoding = new System.Text.UTF8Encoding(false), WorkingDirectory = scratch };
				foreach (var a in a_args) {
					psi.ArgumentList.Add(a);
				}
				using var p = Process.Start(psi)!;
				using var endP = new StandIn(p);
				// read beside a wait that ends: read first and to its end, a child that hangs with its output open held this
				// test - and every test after it - for good
				var reading = p.StandardOutput.ReadToEndAsync();
				if (!p.WaitForExit(300_000) || !reading.Wait(TimeSpan.FromMinutes(5))) {
					throw new InvalidOperationException("it was still running, or its output still open, after five minutes: " + string.Join(" ", a_args));
				}
				return (p.ExitCode, reading.Result);
			}
			var (exit, text) = Ask("status", "--json");
			var o = JsonNode.Parse(text)!;
			Check(exit == 0 && o["command"]!.ToString() == "status" && o["state"]!.ToString() == "idle" && o["safeToClose"]!.GetValue<bool>(), $"status as JSON (exit {exit}): {text}");
			(exit, text) = Ask("status");
			Check(exit == 0 && text.Contains("idle: no run is going", StringComparison.Ordinal) && text.Contains("safe to close", StringComparison.Ordinal), $"status in words (exit {exit}): {text}");
			// a command that cannot be carried out still answers a script in JSON
			(exit, text) = Ask("dryrun", "--setup", Path.Combine(scratch, "no such setup.json"), "--json");
			var refused = JsonNode.Parse(text)!;
			Check(exit == 1 && !refused["wouldStart"]!.GetValue<bool>() && refused["refusals"]![0]!["code"]!.ToString() == "TR-102", $"a dry run of a setup that is not there (exit {exit}): {text}");
			// and in words every letter arrives, whatever the PC's code page holds
			(exit, text) = Ask("dryrun", "--setup", Path.Combine(scratch, "Игры – 日本 Müller.json"));
			Check(exit == 1 && text.Contains("Игры – 日本 Müller", StringComparison.Ordinal), $"a name in other letters (exit {exit}): {text}");
			(exit, text) = Ask("preview", "--json");
			Check(exit == 3 && JsonNode.Parse(text)!["error"]!.ToString().Contains("--setup", StringComparison.Ordinal), $"a command with an argument missing (exit {exit}): {text}");
			// a setup that names no Mod Organizer, as one just brought in: said as that, with its code and what to do, both ways
			var bare = Path.Combine(scratch, "bare.json");
			File.WriteAllText(bare, """{ "schema": 2, "name": "Bare", "mo2": { "exe": "", "profile": "" }, "steps": [] }""");
			(exit, text) = Ask("check", "--setup", bare, "--json");
			var none = JsonNode.Parse(text)!;
			var first = none["issues"]?.AsArray().FirstOrDefault();
			Check(exit == 1 && !none["ready"]!.GetValue<bool>() && first?["text"]?.ToString().Contains("is not set", StringComparison.Ordinal) == true && first["code"]?.ToString() == "TR-111" && first["todo"]?.ToString() is { Length: > 0 },
				$"no Mod Organizer named (exit {exit}): {text}");
			(exit, text) = Ask("check", "--setup", bare);
			Check(exit == 1 && text.Contains("What to do: ", StringComparison.Ordinal) && text.Contains("[TR-111]", StringComparison.Ordinal), $"the same in words (exit {exit}): {text}");
		} finally {
			for (var i = 0; i < 20 && Directory.Exists(scratch); i++) {
				try {
					Directory.Delete(scratch, true);
				} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
					Thread.Sleep(250);
				}
			}
		}
	}

	// the window's answer to "may I close this now?", and its own work it is never closed in the middle of
	static void T_TheWindowSaysWhenItIsSafeToClose()
	{
		Equal(("good", "Safe to close"), ToolRunner.App.MainViewModel.CloseState(false, false, ""), "nothing going");
		var run = ToolRunner.App.MainViewModel.CloseState(true, false, "");
		Check(run.Kind == "warn" && run.Text == "Closing stops the run", "a run going: closing stops it cleanly");
		Check(ToolRunner.App.MainViewModel.CloseState(false, true, "").Text.Contains("starting", StringComparison.Ordinal), "a run starting");
		Equal(("bad", "Do not close yet: the profile is being put back"), ToolRunner.App.MainViewModel.CloseState(true, true, "the profile is being put back"), "the window's own work comes first");
		var work = new ToolRunner.App.WorkInHand();
		int changed = 0, freed = 0;
		work.Changed += () => ++changed;
		work.Freed += () => ++freed;
		Equal("", work.Now, "nothing in hand");
		var putBack = work.Begin("the profile is being put back");
		var learn = work.Begin("DynDOLOD is open to learn its settings");
		Equal("DynDOLOD is open to learn its settings", work.Now, "the newest is named");
		learn.Dispose();
		learn.Dispose();
		Check(work.Now == "the profile is being put back" && freed == 0, "one ended (let go twice changes nothing): the other is still in hand");
		putBack.Dispose();
		Check(work.Now == "" && freed == 1 && changed == 4, $"the last one ended: free, said once ({freed}, {changed})");
	}

	// the first start, step by step: what is done, what comes next
	static void T_TheFirstStartIsGuidedStepByStep()
	{
		var done = ToolRunner.App.Theme.Glyph("Done");
		var none = ToolRunner.App.MainViewModel.FirstSteps(false, false, false);
		Check(none.Count == 4 && none.Select(r => r.Mark).SequenceEqual(["1", "2", "3", "4"]) && none[0].Kind == "" && none.Skip(1).All(r => r.Kind == "muted"), "no setup yet: the first step is next");
		Check(none[0].Text.Contains("New setup", StringComparison.Ordinal) && none[2].Text.Contains("Nothing is started", StringComparison.Ordinal), "each says what to press and what it does");
		var made = ToolRunner.App.MainViewModel.FirstSteps(true, false, false);
		Check(made[0].Kind == "good" && made[0].Mark == done && made[1].Kind == "" && made[2].Kind == "muted", "a setup made: the check is next");
		var checkedClean = ToolRunner.App.MainViewModel.FirstSteps(true, true, false);
		Check(checkedClean[1].Mark == done && checkedClean[2].Kind == "" && checkedClean[3].Kind == "muted", "checked: the dry run is next");
		var dried = ToolRunner.App.MainViewModel.FirstSteps(true, true, true);
		Check(dried.Take(3).All(r => r.Kind == "good") && dried[3].Kind == "" && dried[3].Mark == "4", "all but the start done");
	}

	// No wait of the engine longer than a moment may be a plain sleep: a step waits with RunContext.Pause / Waits.Pause, which a
	// Stop ends at once
	static void T_NoStepWaitIsBlindToStop() => NoBlindSleeps(SourceDir());

	static string SourceDir([System.Runtime.CompilerServices.CallerFilePath] string a_here = "") => Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(a_here)!)!, "Runner.Core");

	static void NoBlindSleeps(string a_core)
	{
		if (!Directory.Exists(a_core)) {
			throw new NotNowException($"the source is not at {a_core}");
		}
		// "Again[i]": the file layer's own tries when another program holds a file for a moment (about two seconds in all)
		var allowed = new HashSet<string> { "Poll", "i == 0 ? BetweenReads : TimeSpan.FromMilliseconds(200)", "Again[i]" };
		var found = new List<string>();
		foreach (var file in Directory.EnumerateFiles(a_core, "*.cs", SearchOption.AllDirectories).Where(p => !p.Contains(@"\obj\", StringComparison.Ordinal) && !p.Contains(@"\bin\", StringComparison.Ordinal))) {
			var lines = File.ReadAllLines(file);
			for (var i = 0; i < lines.Length; ++i) {
				var m = System.Text.RegularExpressions.Regex.Match(lines[i], @"Thread\.Sleep\(([^;]*)\);");
				if (!m.Success) {
					continue;
				}
				var arg = m.Groups[1].Value.Trim();
				if (!allowed.Contains(arg) && !(int.TryParse(arg, out var ms) && ms <= 1500)) {
					found.Add($"{Path.GetFileName(file)}:{i + 1} Thread.Sleep({arg})");
				}
			}
		}
		Check(found.Count == 0, "a wait a Stop cannot end - use a_ctx.Pause(...) or Waits.Pause(..., a_ct): " + string.Join("; ", found));
	}

	// ... and the guard is a real one: a planted long sleep is caught, a pause and a short poll are not
	static void T_ABlindSleepIsCaught()
	{
		var dir = Path.Combine(Path.GetTempPath(), "Tool Runner tests", "sleeps " + Guid.NewGuid().ToString("N")[..8]);
		Directory.CreateDirectory(dir);
		try {
			File.WriteAllText(Path.Combine(dir, "Good.cs"), "a_ctx.Pause(TimeSpan.FromSeconds(30));\nThread.Sleep(500);\nThread.Sleep(Poll);\n");
			NoBlindSleeps(dir);
			File.WriteAllText(Path.Combine(dir, "Bad.cs"), "Thread.Sleep(TimeSpan.FromSeconds(a_s.Int(\"settle_s\", 30)));\n");
			string? caught = null;
			try {
				NoBlindSleeps(dir);
			} catch (InvalidOperationException e) {
				caught = e.Message;
			}
			Check(caught != null && caught.Contains("Bad.cs:1", StringComparison.Ordinal), "the planted sleep is caught and named: " + caught);
		} finally {
			Directory.Delete(dir, true);
		}
	}

	// A cache built for two ticked shader mods together is stale when either changes; a cache with no layers reads as before
	static void T_ShaderLayersArePartOfTheirCache()
	{
		using var f = new FakeMo2();
		var mo2 = Mo2Instance.Load(f.Exe, f.Instance);
		foreach (var m in new[] { "Layer", "Under" }) {
			Directory.CreateDirectory(Path.Combine(f.Mods, m, "SKSE", "Plugins"));
			File.WriteAllText(Path.Combine(f.Mods, m, "SKSE", "Plugins", "CommunityShaders.dll"), m + " 1");
			Directory.CreateDirectory(Path.Combine(f.Mods, m, "Shaders"));
			File.WriteAllText(Path.Combine(f.Mods, m, "Shaders", "Utility.hlsl"), m);
		}
		File.WriteAllText(Path.Combine(f.ProfileDir, "modlist.txt"), "+Layer\r\n+Under\r\n" + f.Text("modlist.txt"));
		var p = ProfileOf(f);
		var c = new ShaderStep.Cache("Layer", "Cache", null);
		var under = new ShaderStep.Cache("Under", "Cache - Under", null);
		var alone = ShaderStep.Fingerprint(mo2, c, p, ShaderStep.OtherCacheMods([c, under], c));
		Equal(alone, ShaderStep.Fingerprint(mo2, c, p, ShaderStep.OtherCacheMods([c, under], c), []), "no layers: the fingerprint an older stamp holds");
		List<string> none = ["Cache - Under"];
		var both = ShaderStep.Fingerprint(mo2, c, p, none, ["Under"]);
		Check(both != alone, "built together with the shader mod under it: another cache");
		File.WriteAllText(Path.Combine(f.Mods, "Under", "SKSE", "Plugins", "CommunityShaders.dll"), "Under 2");
		Check(both != ShaderStep.Fingerprint(mo2, c, p, none, ["Under"]), "the layer under it updated: the cache is stale");
		Equal(alone, ShaderStep.Fingerprint(mo2, c, p, ShaderStep.OtherCacheMods([c, under], c)), "while a cache that does not include it is untouched");
	}

	// an older output of the same tool still ticked would win over the fresh one (a new output sits at the bottom
	// of the left pane) - named before the run; once the step replaces it (kept off by the run) it is no longer named
	static void T_ASecondOutputOfTheSameToolIsNamed()
	{
		using var f = new FakeMo2();
		f.Mod("Old DynDOLOD");
		File.WriteAllText(Path.Combine(f.Mods, "Old DynDOLOD", "DynDOLOD.esp"), "x");
		f.Mod("Old Grass");
		Directory.CreateDirectory(Path.Combine(f.Mods, "Old Grass", "grass"));
		File.WriteAllText(Path.Combine(f.Mods, "Old Grass", "grass", "Tamrielx0000y0000.cgid"), "x");
		f.Mod("Unticked DynDOLOD");
		File.WriteAllText(Path.Combine(f.Mods, "Unticked DynDOLOD", "DynDOLOD.esm"), "x");
		File.WriteAllText(Path.Combine(f.ProfileDir, "modlist.txt"), "+Old DynDOLOD\r\n+Old Grass\r\n-Unticked DynDOLOD\r\n" + f.Text("modlist.txt"));
		var setup = f.WriteSetup(("dyndolod", new JsonObject { ["output_mod"] = "DynDOLOD Output" }), ("grass", new JsonObject { ["output_mod"] = "Grass Out" }));
		var mo2 = Mo2Instance.Load(setup.Mo2Exe, setup.Mo2Instance);
		var states = ProfileOf(f).States();
		var dyn = Duplicates.Check(setup, mo2, states, "dyndolod").ToList();
		Equal(1, dyn.Count, "one rival: " + string.Join(" | ", dyn.Select(i => i.Text)));
		Check(dyn[0].Text.Contains("Old DynDOLOD", StringComparison.Ordinal) && dyn[0].Text.Contains("DynDOLOD.esp", StringComparison.Ordinal) && !dyn[0].Blocking, "named with its file, as a note");
		Check(Duplicates.Check(setup, mo2, states, "grass").Any(i => i.Text.Contains("Old Grass", StringComparison.Ordinal)), "a grass cache of its kind counts too");
		// the step replaces it: the run keeps it off, so it is no rival
		var replaced = f.WriteSetup(("dyndolod", new JsonObject { ["output_mod"] = "DynDOLOD Output", ["replaces"] = new JsonArray("Old DynDOLOD") }));
		Equal(0, Duplicates.Check(replaced, mo2, states, "dyndolod").Count(), "a replaced mod is not named");
		Equal<string?>(null, Duplicates.Holds(Path.Combine(f.Mods, "Old DynDOLOD"), "pandora"), "a step with no own file is never guessed");
		// terrain LOD: a mod that adds a land of its own brings that land's, and is never told to be unticked
		void Terrain(string a_mod, string a_world)
		{
			f.Mod(a_mod);
			File.WriteAllText(Path.Combine(Directory.CreateDirectory(Path.Combine(f.Mods, a_mod, "meshes", "terrain", a_world)).FullName, a_world + ".4.0.0.btr"), "x");
			File.WriteAllText(Path.Combine(f.ProfileDir, "modlist.txt"), "+" + a_mod + "\r\n" + f.Text("modlist.txt"));
		}
		var terrain = f.WriteSetup(("xlodgen", new JsonObject { ["output_mod"] = "xLODGen Output" }));
		Terrain("A New Land", "BSHeartland");
		Equal(0, Duplicates.Check(terrain, mo2, ProfileOf(f).States(), "xlodgen").Count(), "a land of its own is no rival");
		Terrain("Old Terrain LOD", "tamriel");
		Check(Duplicates.Check(terrain, mo2, ProfileOf(f).States(), "xlodgen").Single().Text.StartsWith("\"Old Terrain LOD\" also holds", StringComparison.Ordinal), "Skyrim's own is");
		for (var n = 1; n <= 11; ++n) {
			Terrain("Terrain " + n, "Tamriel");
		}
		var many = Duplicates.Check(terrain, mo2, ProfileOf(f).States(), "xlodgen").Single().Text;
		Check(many.StartsWith("12 mods also hold", StringComparison.Ordinal) && many.Contains(", ... - with both ticked", StringComparison.Ordinal), "a dozen of them are one finding: " + many);
	}

	// the window knows a run is alive by its engine's process name: after a rename it knew only the old names, so every real run
	// read as dead - Stop now, Stop after, a guided step's Done and the close guard did nothing. The tests' own process
	// matched, which hid it: here the real names are asked, and the program's name is held
	// to its exe's name so a future rename cannot split them again
	static void T_TheEngineIsKnownByItsRealName()
	{
		foreach (var n in new[] { "Tool Runner", "output manager", "skyrim utility patcher", "MO2 Tool Runner", "Patcher Unification Project", "Runner.Tests" }) {
			Check(Journal.IsRunnerName(n), $"\"{n}\" is the program");
		}
		foreach (var n in new[] { "ModOrganizer", "Tool Runner Helper", "Another Tool Runner", "Runner", "SkyrimSE", "" }) {
			Check(!Journal.IsRunnerName(n), $"\"{n}\" is not the program");
		}
		Equal(Brand.Name, typeof(ToolRunner.App.App).Assembly.GetName().Name, "the program's name is its exe's name");
		Check(Journal.IsRunner(Environment.ProcessId), "this process (the tests) counts as the program");
	}

	// the credit whoever uses this code has to keep can only be kept where it stands: at the top of each source file (the two made from WPF's
	// own are not this program's to claim), in CREDIT.txt, in the program's own file and at the window's foot
	static void T_EverySourceFileCarriesTheCredit()
	{
		var src = Path.GetDirectoryName(SourceDir())!;
		if (!Directory.Exists(src)) {
			throw new NotNowException($"the source is not at {src}");
		}
		string[] kinds = [".cs", ".xaml", ".py", ".js", ".sh"], theirs = ["Accent.xaml", "AccentLight.xaml"];
		var files = Directory.EnumerateFiles(src, "*", SearchOption.AllDirectories).Where(f => kinds.Contains(Path.GetExtension(f)) && !theirs.Contains(Path.GetFileName(f)) &&
			!Path.GetRelativePath(src, f).Split(Path.DirectorySeparatorChar).Any(d => d is "obj" or "bin")).ToList();
		Check(files.Count > 140, $"the files were found ({files.Count})");
		Equal("", string.Join(", ", files.Where(f => !File.ReadLines(f).Take(2).Any(l => l.Contains(Brand.Notice, StringComparison.Ordinal))).Select(Path.GetFileName)), "without it");
		if (Path.Combine(Path.GetDirectoryName(src)!, "CREDIT.txt") is var credit && File.Exists(credit)) {
			Check(File.ReadAllText(credit).Contains("    " + Brand.Credit, StringComparison.Ordinal), "CREDIT.txt says the same line");
		}
		Equal(Brand.Notice, FileVersionInfo.GetVersionInfo(Path.Combine(AppContext.BaseDirectory, Brand.Name + ".exe")).LegalCopyright, "and so does the program's file");
	}

	// every look at the process list by name is one walk of it: found by an image's name in any case and with or without ".exe", a
	// process's own name read back, several names answered at once - and a process that ended is gone though its handle is still held
	static void T_AProcessIsFoundByItsImageInOneLook()
	{
		using var ping = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "PING.EXE"), "-n 30 127.0.0.1") { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true })!;
		try {
			Check(Procs.Pids("ping.exe").Contains(ping.Id) && Procs.Pids("PING").Contains(ping.Id), "its id, by its image in any case, with or without .exe");
			Check(Procs.Running("Ping.exe") && !Procs.Running("no such program 7f3a.exe") && !Procs.Running("pin.exe"), "running or not, by the whole name");
			var both = Procs.Running(["no such program 7f3a.exe", "PING.EXE"]);
			Check(both is [false, true], "several images answered from one look");
			Check(string.Equals("PING.EXE", Procs.Image(ping.Id), StringComparison.OrdinalIgnoreCase) && string.Equals("PING", Procs.Name(ping.Id), StringComparison.OrdinalIgnoreCase),
				"a process's own image and its name");
			var found = Procs.ByImage("ping.exe");
			Check(found.Any(p => p.Id == ping.Id), "the process itself for a caller that needs more than its id");
			found.ForEach(p => p.Dispose());
			Check(Procs.Snapshot().Contains((ping.Id, Environment.ProcessId)), "its parent is this process");
			Check(Procs.Tree(Environment.ProcessId).Contains(ping.Id), "so it is in this process's tree");
		} finally {
			ping.Kill();
			ping.WaitForExit();
		}
		Equal("", Procs.Image(ping.Id), "ended: no image, though this test still holds its handle");
		Check(Procs.Name(ping.Id) == null && !Procs.Pids("ping.exe").Contains(ping.Id), "and no name, and not in the list");
	}

	// the window follows the runs folder: a run record or a refused start written there wakes its look at
	// once (so it may look seldom while nothing runs); a log line or a new folder does not
	static void T_AChangedRunRecordWakesTheWindow()
	{
		var followed = ToolRunner.App.RunsWatch.Followed;
		Check(followed.Contains("journal.json") && followed.Contains(Path.GetFileName(ToolRunner.App.Engine.RefusalFile)), "every file the window's look reads is followed");
		var dir = Path.Combine(Path.GetTempPath(), "Tool Runner tests", "runs watch " + Guid.NewGuid().ToString("N")[..8]);
		try {
			using var woke = new ManualResetEventSlim();
			using var watch = new ToolRunner.App.RunsWatch(dir, woke.Set);
			Check(watch.Watching, "the runs folder is watched (and made when it was not there)");
			var run = Path.Combine(dir, "2026-11-10 21-00-00 My Profile");
			Directory.CreateDirectory(run);
			File.WriteAllText(Path.Combine(run, "log.txt"), "a line\n");
			Check(!woke.Wait(400), "a new run folder and a log line wake nothing");
			Files.WriteAtomic(Path.Combine(run, "journal.json"), "{}");
			Check(woke.Wait(TimeSpan.FromMinutes(5)), "a run record written wakes it");
			Thread.Sleep(300);
			woke.Reset();
			Files.WriteAtomic(Path.Combine(dir, Path.GetFileName(ToolRunner.App.Engine.RefusalFile)), "refused");
			Check(woke.Wait(TimeSpan.FromMinutes(5)), "a refused start's file too");
			Thread.Sleep(300);
			woke.Reset();
			File.Delete(Path.Combine(run, "journal.json"));
			Check(woke.Wait(TimeSpan.FromMinutes(5)), "and a record that goes");
		} finally {
			Directory.Delete(dir, true);
		}
		// a folder that cannot be made or watched leaves no watcher and no error: the timer alone looks
		var file = Path.GetTempFileName();
		try {
			using var none = new ToolRunner.App.RunsWatch(Path.Combine(file, "Runs"), () => { });
			Check(!none.Watching, "nowhere to watch: no watcher, nothing thrown");
		} finally {
			File.Delete(file);
		}
	}

	// a rename: what a player or a modder made under a name the program had before is still the program's own - an output mod's mark, an
	// add-on's folder, the ProgramData folders, and the Tools menu entry, which never shows twice. The name now is the tail of the oldest
	// one, so each kind is also asked with that old name and with a near miss
	static void T_WhatAnOlderNameMadeIsStillItsOwn()
	{
		Equal("Output Manager", Brand.OldNames[0], "the name it had last is the first old one");
		Check(Brand.Is("skyrim utility patcher") && Brand.Is("Tool Runner") && Brand.Is("output manager") && Brand.Is("MO2 Tool Runner") && !Brand.Is("Tool Runner 2") &&
		      !Brand.Is("Runner") && !Brand.Is("My Tool Runner") && !Brand.Is(null), "a name of its own, whole, any case");
		Check(Brand.Made("Skyrim Utility Patcher - ready to play") && Brand.Made("Output Manager - DynDOLOD off") && Brand.Made("Tool Runner - clean save") &&
		      Brand.Made("MO2 Tool Runner - clean save") && !Brand.Made("Another Tool Runner - clean save") && !Brand.Made("Tool Runners - clean save"), "saves under any of its names are its own, a near miss is not");
		Check(Profile.MadeByUs("[General]\r\ncomments=made by Skyrim Utility Patcher\r\n") && Profile.MadeByUs("comments=made by Tool Runner") &&
		      Profile.MadeByUs("comments=made by Output Manager") && Profile.MadeByUs("comments=made by MO2 Tool Runner") &&
		      !Profile.MadeByUs("comments=made by DynDOLOD"), "an output mod made under an old name is known as its own");
		Check(!Brand.Compact.Contains(' ', StringComparison.Ordinal) && Brand.OldCompact.Contains("SkyrimUtilityPatcher") && Brand.OldCompact.Contains("OutputManager") &&
		      Brand.OldWorkRoots.Any(r => r.EndsWith("\\SkyrimUtilityPatcher", StringComparison.Ordinal)) && Brand.OldWorkRoots.Any(r => r.EndsWith("\\MO2ToolRunner", StringComparison.Ordinal)) &&
		      Brand.WorkRoot.EndsWith("\\ToolRunner", StringComparison.Ordinal) && !Brand.OldWorkRoots.Contains(Brand.WorkRoot), "its ProgramData folder, and the old ones the clean removal still takes");
		Check(DataRemoval.WorkRoots.Count() == 1 + Brand.OldCompact.Length, "the clean removal looks in every one of them");

		using var f = new FakeMo2();
		var mo2 = Mo2Instance.Load(f.Exe, f.Instance);
		// an add-on a modder shipped for the old name: found in its old folder
		var mod = Path.Combine(f.Mods, "Base Mod");
		Directory.CreateDirectory(Path.Combine(mod, "Skyrim Utility Patcher"));
		Directory.CreateDirectory(Path.Combine(mod, "tools"));
		File.WriteAllText(Path.Combine(mod, "tools", "MyPatcher.exe"), "");
		File.WriteAllText(Path.Combine(mod, "Skyrim Utility Patcher", "patcher.json"),
			"""{ "schema": 1, "name": "My Patcher", "author": "A Modder", "page": "https://example.com/p", "program": "tools/MyPatcher.exe", "arguments": "--auto", "output": "My Patcher Output", "minutes": 30, "makes": "MyPatch.esp", "after": "synthesis" }""");
		var found = AddOns.Find(mo2, ProfileOf(f));
		Check(found.Count == 1 && found[0].Problems.Count == 0 && found[0].AddOn?.Name == "My Patcher", "an add-on in the old name's folder is found: " + string.Join("; ", found.SelectMany(x => x.Problems)));
		// an add-on folder that will not list is that folder's row: the add-ons of every other folder are still found
		var locked = new DirectoryInfo(Path.Combine(mod, AddOns.FolderInMod));
		locked.Create();
		using (Unlisted(locked)) {
			var withLocked = AddOns.Find(mo2, ProfileOf(f));
			// (on Linux nothing is closed to root)
			Check(OnWine() && withLocked.Count == 1 || withLocked.Count == 2 && withLocked.Any(x => x.AddOn?.Name == "My Patcher") &&
			      withLocked.Any(x => Files.SamePath(x.File, locked.FullName) && x.Problems.Single().StartsWith("its add-on folder could not be read", StringComparison.Ordinal)),
				"one folder that does not list is named, the rest still found: " + string.Join("; ", withLocked.Select(x => x.File + " " + string.Join(",", x.Problems))));
		}
		locked.Delete();
		Check(AddOns.IsFolderInMod("Skyrim Utility Patcher") && AddOns.IsFolderInMod(AddOns.FolderInMod) && !AddOns.IsFolderInMod("tools"), "and its folder is known by either name");

		// the Tools menu entry: the old-named file leaves when the new one is added; another author's file of that name stays
		const string Program = @"D:\Tools\Tool Runner.exe";
		var plugins = Path.Combine(Path.GetDirectoryName(f.Exe)!, "plugins");
		Directory.CreateDirectory(plugins);
		var old = Path.Combine(plugins, "skyrimutilitypatcher.py");
		var older = Path.Combine(plugins, "mo2toolrunner.py");
		var last = Path.Combine(plugins, "outputmanager.py");
		File.WriteAllText(old, Mo2MenuEntry.Text(@"D:\Tools\Skyrim Utility Patcher.exe"));
		File.WriteAllText(older, Mo2MenuEntry.Text(@"D:\Tools\MO2 Tool Runner.exe"));
		File.WriteAllText(last, Mo2MenuEntry.Text(@"D:\Tools\Output Manager.exe"));
		Check(!Mo2MenuEntry.Present(mo2) && Mo2MenuEntry.OldOnes(mo2).Order().SequenceEqual(new[] { old, older, last }.Order()), "only the old names' entries are there: none is this version's");
		Mo2MenuEntry.Add(mo2, Program);
		Check(Mo2MenuEntry.IsCurrent(mo2, Program) && !File.Exists(old) && !File.Exists(older) && !File.Exists(last), "the new entry is in and the old ones gone - the program is in the menu once");
		File.WriteAllText(old, "# someone else's plugin that happens to have this name\n");
		Check(!Mo2MenuEntry.OldOnes(mo2).Any() && Mo2MenuEntry.IsCurrent(mo2, Program), "a file of that name that is not the entry is not touched");
		Mo2MenuEntry.Add(mo2, Program);
		Check(File.Exists(old), "and stays");
	}

	// a setup keeps its newest 100 run records; an unfinished one and the running one are never removed, another setup's never
	static void T_OldRunRecordsAreTrimmed()
	{
		using var f = new FakeMo2();
		var runs = Runner.RunsDir(f.Data);
		Journal Make(int a_day, int a_minute, string a_setup, RunState a_state)
		{
			var id = $"2026-{1 + a_day / 28:00}-{1 + a_day % 28:00} 10-{a_minute:00}-00 x";
			var j = new Journal { Id = id, Folder = Path.Combine(runs, id), SetupFile = a_setup, SetupName = "x", Started = DateTime.Now, State = a_state };
			Directory.CreateDirectory(j.Folder);
			j.Save();
			return j;
		}
		var oldestUnfinished = Make(0, 0, f.SetupFile, RunState.Running);
		for (var i = 1; i <= 104; ++i) {
			Make(i, 0, f.SetupFile, RunState.Finished);
		}
		var other = Make(0, 30, @"C:\Other.json", RunState.Finished);
		// the oldest one's game made a save: when its game ran stays known without the record
		var oldest = Journal.All(runs).Last(j => j.SetupFile == f.SetupFile && !j.Unfinished);
		var ran = new DateTime(2026, 1, 2, 10, 5, 0, DateTimeKind.Utc);
		oldest.Profile = "Test | ü";
		oldest.Steps = [new StepRecord { Key = "cleansave", Started = ran, Ended = ran.AddMinutes(5) }, new StepRecord { Key = "dyndolod", Started = ran.AddMinutes(5), Ended = ran.AddMinutes(30) }];
		oldest.Save();
		var removed = Runner.PruneRunRecords(runs, f.SetupFile, null, 100, RunLog.Null);
		Equal(4, removed.Count, "105 records of this setup, 100 kept, the unfinished one kept too");
		Check(!Directory.Exists(oldest.Folder) && InGame.KeptTimes(runs, "test | Ü") is [var kept] && kept == (ran, ran.AddMinutes(5)), "the removed run's game step, and only that, is still known");
		Equal(0, InGame.KeptTimes(runs, "Another").Count, "for its own profile alone");
		InGame.KeepTimes(runs, oldest);
		Equal(1, InGame.KeptTimes(runs, "Test | ü").Count, "kept twice, it stands there once");
		Check(Directory.Exists(oldestUnfinished.Folder), "the run that did not finish stays (its put-back needs it)");
		Check(Directory.Exists(other.Folder), "another setup's record stays");
		Equal(101, Journal.All(runs).Count(j => j.SetupFile == f.SetupFile), "100 + the unfinished one");
		// a run whose backup still stands can be undone, by its record alone: it stays, and so does every later run in that undo's way
		var all = Journal.All(runs).Where(j => j.SetupFile == f.SetupFile && !j.Unfinished).ToList();
		var (undoable, inTheWay, undone) = (all[^3], all[^10], all[^1]);
		foreach (var j in new[] { undoable, inTheWay, undone }) {
			j.Built.Add("Output A");
			j.BackupDir = Path.Combine(f.Backups, j.Id);
			j.Undone = j == undone;
			j.Save();
		}
		Directory.CreateDirectory(undoable.BackupDir);
		Directory.CreateDirectory(undone.BackupDir);
		Equal(47, Runner.PruneRunRecords(runs, f.SetupFile, null, 51, RunLog.Null).Count, "100 records, 51 kept and the two of an undo that can still be made");
		Check(Directory.Exists(undoable.Folder) && Directory.Exists(inTheWay.Folder) && !Directory.Exists(undone.Folder), "the one undone already goes");
		Directory.Delete(undoable.BackupDir);
		Equal(2, Runner.PruneRunRecords(runs, f.SetupFile, null, 51, RunLog.Null).Count, "its backup gone, nothing is left to undo: both go");
		// a record that does not read may be one of this setup's newest: which are the newest is not known, so none goes
		var damaged = Path.Combine(runs, "2026-12-30 10-00-00 x");
		Directory.CreateDirectory(damaged);
		File.WriteAllText(Path.Combine(damaged, "journal.json"), "{ not a record");
		Equal(0, Runner.PruneRunRecords(runs, f.SetupFile, null, 50, RunLog.Null).Count, "nothing removed while a record does not read");
		Equal(52, Journal.All(runs).Count(j => j.SetupFile == f.SetupFile), "all of them still there");
	}

	// a PC low on memory is told before a run, never stopped (the LOD tools may still manage)
	static void T_LowMemoryIsToldNotBlocked()
	{
		var small = SystemChecks.Memory((6, 3)).ToList();
		Check(small.Count == 1 && !small[0].Blocking && small[0].Text.Contains("6 GB", StringComparison.Ordinal), "a 6 GB PC is told: " + string.Join(" | ", small.Select(i => i.Text)));
		var busy = SystemChecks.Memory((32, 1.5)).ToList();
		Check(busy.Count == 1 && !busy[0].Blocking && busy[0].Text.Contains("free", StringComparison.Ordinal), "little free memory is told");
		Equal(0, SystemChecks.Memory((32, 16)).Count(), "a roomy PC hears nothing");
		Equal(0, SystemChecks.Memory(null).Count(), "no reading, no note");
		Check(SystemChecks.MemoryProbe() is { } m && m.Total > 0, "the stand-in reads (the real probe is Windows' own)");
	}

	[System.Runtime.InteropServices.DllImport("user32.dll")]
	static extern uint GetGuiResources(nint a_process, uint a_flags);

	// what this process holds: the managed bytes that survive a full, compacting collection (GC.GetTotalMemory read negative on .NET
	// 10 here - the collector's own record of what it kept is used instead), kernel handles, GDI and USER objects
	static (long Managed, int Handles, uint Gdi, uint User) Held()
	{
		GC.Collect(2, GCCollectionMode.Forced, true, true);
		GC.WaitForPendingFinalizers();
		GC.Collect(2, GCCollectionMode.Forced, true, true);
		var kept = GC.GetGCMemoryInfo(GCKind.FullBlocking).PromotedBytes;
		using var me = System.Diagnostics.Process.GetCurrentProcess();
		me.Refresh();
		return (kept, me.HandleCount, GetGuiResources(me.Handle, 0), GetGuiResources(me.Handle, 1));
	}

	// every hot path a long run and the open window loop over (the process looks, the window and
	// box reads through UI Automation, the run records, a process tree's CPU, the run's command watcher) run thousands of times;
	// what the process holds afterwards must come back to where it started - a leak of a handle, a GDI / USER object or managed
	// memory shows here as growth that a collection does not take back. Set ToolRunnerSoak=<rounds> for a longer soak.
	static void T_HotPathsLeakNothing()
	{
		var rounds = int.TryParse(Environment.GetEnvironmentVariable("ToolRunnerSoak"), out var r) && r > 0 ? r : 600;
		using var f = new FakeMo2();
		var runs = Runner.RunsDir(f.Data);
		for (var i = 0; i < 40; ++i) {
			var id = $"2026-11-{1 + i % 28:00} 1{i % 10}-00-00 soak";
			var j = new Journal { Id = id, Folder = Path.Combine(runs, id), SetupFile = f.SetupFile, SetupName = "soak", Started = DateTime.Now, State = RunState.Finished,
				Steps = [new StepRecord { Key = "dyndolod", State = StepState.Done }] };
			Directory.CreateDirectory(j.Folder);
			j.Save();
		}
		var cache = new JournalCache(runs);
		var explorer = Procs.Pids("explorer.exe");
		var me = Environment.ProcessId;
		// each hot path on its own, so a growth names its path
		var parts = new (string Name, int Every, Action Run)[] {
			("process looks", 1, () => {
				_ = Procs.Running("ModOrganizer.exe");
				_ = Mo2Control.GameImages.Any(Procs.Running);
				_ = Procs.Pids("explorer.exe");
				_ = StepKit.PidsOf("svchost.exe")();
			}),
			("run records", 1, () => _ = cache.Read()),
			("process tree CPU", 1, () => {
				_ = Procs.TreeUsed(me);
				_ = Procs.StartTime(me);
				_ = Journal.IsRunner(me);
			}),
			("window list", 1, () => _ = Native.TopWindowsOf(explorer)),
			("UI Automation boxes", 1, () => _ = Uia.Boxes(explorer)),
		};
		// every path warmed up first: UI Automation's first use starts its own threads and connections (about 100 handles, once)
		foreach (var (_, every, run) in parts) {
			for (var i = 0; i < 100; i += every) {
				run();
			}
		}
		// Explorer's own dialogs that stand open on this PC right now (a Properties window, a copy in progress). Each look
		// makes UI Automation elements for those - that is what the look is for - and .NET's client keeps a little of every
		// element it makes (measured: about 10 KB a look for one Properties window, 6 MB over this soak, where the
		// same code kept nothing an hour earlier with no dialog open). They are the PC's state, not the program's: the
		// path's allowance grows with them, so the test judges the same thing on every PC - and still fails when elements
		// are made for windows that are no boxes (that keeps tens of megabytes over the soak).
		int BoxWindows() => Native.TopWindowsOf(explorer).Count(h => Uia.BoxClass(Native.ClassName(h)) || Native.ClassName(h).StartsWith("Qt", StringComparison.Ordinal));
		var grew = new List<string>();
		var before = Held();
		foreach (var (name, every, run) in parts) {
			// counted at each look of the path that reads them, and added up: the allowance is for the dialogs that stood
			// open when a look ran - never for one that came up after the last look, or stood there for a part of them only
			var readsDialogs = name == "UI Automation boxes";
			long dialogLooks = 0;
			var p0 = Held();
			var marks = new List<string>();
			for (var i = 1; i <= rounds; i += every) {
				if (readsDialogs) {
					dialogLooks += BoxWindows();
				}
				run();
				if (i % Math.Max(1, rounds / 3) == 0) {
					var m = Held();
					marks.Add($"{m.Managed / 1024} KB / {m.Handles} handles at {i}");
				}
			}
			var p1 = Held();
			Console.WriteLine($"      {name}: {rounds / every} calls, managed {p0.Managed / 1024} -> {p1.Managed / 1024} KB, handles {p0.Handles} -> {p1.Handles}  ({string.Join(", ", marks)})");
			if (dialogLooks > 0) {
				Console.WriteLine($"      (dialogs of Explorer's own stood open at its looks, {dialogLooks} dialog-look(s) in all: its allowance grows by 16 KB for each)");
			}
			// a leak: more growth over the whole path than a cache that fills once and stops can take (the marks above, printed for
			// each third, show where it grew)
			if (p1.Managed - p0.Managed > 1024 * 1024 + 16L * 1024 * dialogLooks || p1.Handles - p0.Handles > 20) {
				grew.Add($"{name} grew {(p1.Managed - p0.Managed) / 1024} KB and {p1.Handles - p0.Handles} handles");
			}
		}
		// the run's command watcher made and let go of, as every run does
		for (var i = 0; i < 50; ++i) {
			using var c = new Commands(new Journal { Folder = f.Data }, () => { });
			c.Start();
		}
		var after = Held();
		// for the record (not judged - it is .NET's own client; measured after the judged part, since its first use starts its own
		// threads): what UI Automation elements cost when made and dropped - the reason Uia.Boxes makes one only for a window that can
		// be a box, and the reason a whole window's text is read seldom
		var windows = Native.TopWindowsOf(explorer);
		if (windows.Count > 0) {
			_ = Uia.FromHandle(windows[0]);
			var u0 = Held();
			for (var i = 0; i < 300; ++i) {
				_ = Uia.FromHandle(windows[i % windows.Count]);
			}
			var u1 = Held();
			var tray = windows.Select(Uia.FromHandle).OfType<System.Windows.Automation.AutomationElement>().OrderByDescending(e => Uia.All(e).Count).First();
			var n = Uia.All(tray).Count;
			var t0 = Held();
			for (var i = 0; i < 30; ++i) {
				_ = Uia.TextOf(tray, int.MaxValue);
			}
			var t1 = Held();
			Console.WriteLine($"      (.NET's UI Automation client: 300 elements made and dropped kept {(u1.Managed - u0.Managed) / 1024} KB; a window's whole text " +
				$"({n} elements) read 30 times kept {(t1.Managed - t0.Managed) / 1024} KB)");
		}
		Console.WriteLine($"      soak of {rounds} rounds: managed {before.Managed} -> {after.Managed} bytes, handles {before.Handles} -> {after.Handles}, " +
			$"GDI {before.Gdi} -> {after.Gdi}, USER {before.User} -> {after.User}");
		Check(grew.Count == 0, "no hot path keeps memory or handles: " + string.Join("; ", grew));
		Check(after.Handles - before.Handles < 40, $"kernel handles come back (grew {after.Handles - before.Handles})");
		Check(after.Gdi <= before.Gdi + 5, $"GDI objects come back (grew {(int)after.Gdi - (int)before.Gdi})");
		Check(after.User <= before.User + 5, $"USER objects come back (grew {(int)after.User - (int)before.User})");
	}
}
