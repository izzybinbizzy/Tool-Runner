// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
using System.Diagnostics;
using System.Text.RegularExpressions;
using System.Windows.Automation;

namespace ToolRunner.Steps;

// xLODGen terrain LOD into a scratch folder, then ACMOS paints the roads into it and it becomes the terrain LOD mod
public sealed class XLodGenStep : IStep
{
	public string Key => "xlodgen";

	// on (the default): the terrain LOD goes into the step's output mod once it is built; off: it stays in its output folder
	public const string IntoModSetting = "into_mod";

	public IEnumerable<Issue> Check(CheckContext a_c, StepSettings a_s)
	{
		foreach (var i in StepKit.CheckExecutable(a_c, Key, a_s.Str("executable"))) yield return i;
		if (a_s.Str("output_dir") is not { Length: > 0 }) yield return new Issue(Key, true, "no output folder is set");
		foreach (var i in StepKit.CheckOutputDir(a_c, Key, a_s.Str("output_dir"))) yield return i;
	}

	public void Run(RunContext a_ctx, StepSettings a_s)
	{
		var outDir = a_s.Req("output_dir");
		var image = StepKit.Image(a_ctx.Mo2, a_s, "xLODGen", "xLODGenx64.exe");
		StepKit.ParkDir(a_ctx, outDir, "xLODGen output");
		var deadline = a_s.Deadline(120);
		// one limit for the whole step: the wait for its options and the generation after it share it
		var clock = AwakeClock.Begin();
		using (new Toggle(a_ctx, [.. a_s.List("enable_during"), .. StepKit.ToolMods(a_ctx, a_s)], a_s.List("disable_during"), "xLODGen", a_ctx.Cancel)) {
			try {
				// xLODGen writes where its -o: says - and that is in Mod Organizer's entry for it, not here: the step puts its own
				// output folder into the arguments it starts xLODGen with
				// the game MO2 runs is named whatever the arguments came from (a setup's own too), unless they name one themselves
				var args = Arguments(a_s.Str("args"), a_ctx.Mo2.Executable(a_s.Req("executable"))?.Arguments, outDir, a_ctx.Mo2.GameDir);
				a_ctx.Log.Detail("xLODGen's arguments: " + args);
				using var proc = a_ctx.Control.RunExecutable(a_s.Req("executable"), image, args, a_ctx.Cancel);
				var main = StepKit.WaitWindow(a_ctx, image, t => t.Contains("LODGen", StringComparison.Ordinal), TimeSpan.FromMinutes(10), "xLODGen's window");
				a_ctx.Activity(Key, Reasons.Of(Doings.ReadsLoadOrder, "xLODGen"));
				var logBox = new LogBox(Uia.WindowOf(main), 4000);
				var opts = Find(a_ctx, main, e => Uia.Name(e) == "LODGen Options" && Uia.Type(e) == ControlType.Window, TimeSpan.FromMinutes(15), "xLODGen's options",
					proc, logBox, (clock, deadline));
				var list = WorldspaceList(a_ctx, opts, TimeSpan.FromSeconds(30));
				var worlds = new WorldsBuilt(CheckList.Worldspaces(a_ctx, "xLODGen", list, a_s.List("worldspaces")));
				Uia.Press(StepKit.WaitButton(a_ctx, opts, "Generate") ?? throw new StepFailedException("xLODGen's options have no Generate button"));
				a_ctx.Activity(Key, Doings.Terrain);
				var told = AwakeClock.Begin();
				Waits.Tool(a_ctx, Key, proc, deadline, () => {
					var tail = logBox.Tail();
					if (told.Elapsed >= TimeSpan.FromMinutes(5)) {
						told.Restart();
						a_ctx.Log.Detail($"xLODGen's log: {logBox.Length} characters, last line: {LastLine(tail)}");
					}
					if (tail.Contains("LOD generation done", StringComparison.Ordinal)) {
						return Waits.Poll.Done;
					}
					var end = WholeLines(tail, 600);
					if (Stopped(end)) {
						throw new StepFailedException("xLODGen reported an error: " + ErrorOf(end));
					}
					if (proc.HasExited) {
						throw new StepFailedException("xLODGen closed before it finished" + StepKit.EndedWith(proc));
					}
					if (worlds.Look(tail) is { } now) {
						a_ctx.Activity(Key, Reasons.Of(Doings.TerrainOf, now.World, now.Nth, worlds.All), (now.Nth - 1) / (double)worlds.All);
					}
					return Waits.Poll.Wait;
				}, a_every: TimeSpan.FromSeconds(5), a_clock: clock);
				a_ctx.Log.Detail("xLODGen: LOD generation done");
				Native.PostMessage(Uia.WindowOf(main), Native.WM_CLOSE, 0, 0);
				StepKit.LetClose(a_ctx, Key, proc, TimeSpan.FromMinutes(2), "xLODGen");
			} finally {
				StepKit.CloseTool(a_ctx, image);
			}
		}
		var n = Files.CountFiles(outDir);
		a_ctx.Log.Detail($"xLODGen wrote {n} file(s)");
		if (n < a_s.Int("min_files", 100)) {
			throw new StepFailedException($"xLODGen's output looks empty ({n} files)");
		}
		// no own output mod: ACMOS (the next step) moves the folder into its mod; a setup without ACMOS names "output_mod" here.
		// The player may keep the terrain LOD in the folder it was built into instead (IntoModSetting off), to install it by hand
		if (a_s.OutputMod is { } mod) {
			if (!a_s.Bool(IntoModSetting, true)) {
				a_ctx.Log.Say($"xLODGen's terrain LOD stays in {outDir}: moving it into {mod} is switched off");
				// the mod keeps what it held and the tick the profile gave it
				a_ctx.NotBuiltInto.Add(mod);
				return;
			}
			StepKit.IntoMod(a_ctx, Key, outDir, mod);
			a_ctx.SetAfter(mod);
		}
	}

	// How far xLODGen is, by the worldspaces its log has named: it builds them one after the other and says no share of its own.
	// (the two numbers behind each finished mesh, "[4131/28]", are what is in that mesh.) All: how many are ticked
	public sealed class WorldsBuilt(int a_all)
	{
		readonly List<string> _seen = [];
		public int All => Math.Max(a_all, _seen.Count);

		// a mesh or a texture it has made names its world, the texture in small letters: the name as first read is the one shown
		public (string World, int Nth)? Look(string a_tail)
		{
			foreach (Match m in Regex.Matches(a_tail, @"Finished LOD level (?<w>[^.\s]+)\.|\] \[(?<w>[^\]\s]+)\] Building terrain LOD|\\terrain\\(?<w>[^\\\s]+)\\[^\\\s]+\.dds", RegexOptions.IgnoreCase)) {
				if (!_seen.Contains(m.Groups["w"].Value, StringComparer.OrdinalIgnoreCase)) {
					_seen.Add(m.Groups["w"].Value);
				}
			}
			return _seen.Count == 0 ? null : (_seen[^1], _seen.Count);
		}
	}

	// what xLODGen is started with: the setup's own arguments in place of Mod Organizer's entry's, and either way the step's output
	// folder as its -o: (a setup's arguments without one leave xLODGen writing where its default says, and the step reads an empty
	// folder)
	public static string Arguments(string? a_setups, string? a_entrys, string a_outDir, string a_gameDir) =>
		WithData(WithOutput(a_setups ?? a_entrys ?? "", a_outDir), a_gameDir);

	// the tool's arguments with its output folder set to ours: an -o: already there is replaced, else one is put first
	public static string WithOutput(string a_args, string a_outDir)
	{
		var o = $"-o:\"{a_outDir.TrimEnd('\\')}\"";
		return Words(a_args).FirstOrDefault(w => IsSwitch(w, "o:", true)) is { } m ? a_args[..m.Index] + o + a_args[(m.Index + m.Length)..] : (o + " " + a_args).Trim();
	}

	// the folder an -o: among the arguments names (null: there is none)
	public static string? OutputIn(string a_args) => Words(a_args).FirstOrDefault(w => IsSwitch(w, "o:", true)) is { } m ? m.Value.Replace("\"", "", StringComparison.Ordinal)[3..] : null;

	// The words of a command line as the tool gets them: blanks part them, quotes hold blanks wherever they stand in a word. A
	// player may put them round the folder (-o:"C:\My Output") or round the whole word ("-o:C:\My Output"): taken for the first
	// alone, the second would be cut in its middle and xLODGen write into a folder nobody has named
	static MatchCollection Words(string a_args) => Regex.Matches(a_args, "(?:\"[^\"]*\"?|[^\\s\"])+");

	// whether a word is this switch, with - or / as xEdit's family takes both (a_begins: the word goes on behind it)
	static bool IsSwitch(Match a_word, string a_name, bool a_begins = false)
	{
		var bare = a_word.Value.Replace("\"", "", StringComparison.Ordinal);
		return bare.Length > 0 && (bare[0] is '-' or '/') && (a_begins ? bare[1..].StartsWith(a_name, StringComparison.OrdinalIgnoreCase) : bare[1..].Equals(a_name, StringComparison.OrdinalIgnoreCase));
	}

	static readonly string[] s_games = ["sse", "tes5vr", "tes5", "tes4r", "tes4", "enderalse", "enderal", "fo3", "fnv", "fo4vr", "fo4", "fo76", "sf1"];

	// xLODGen, TexGen and DynDOLOD find the game through the registry; with a game copy of Mod Organizer's own that is a folder MO2
	// does not map ("DynDOLOD Resources SE version information not found"), so the game MO2 runs is named with -d:
	// They work for many games, and one told of none starts for Fallout 4: Skyrim Special Edition is named unless a game is
	public static string WithData(string a_args, string a_gameDir)
	{
		if (!Words(a_args).Any(w => s_games.Any(g => IsSwitch(w, g)))) {
			a_args = (a_args + " -sse").Trim();
		}
		if (Words(a_args).Any(w => IsSwitch(w, "d:", true))) {
			return a_args;
		}
		return (a_args + $" -d:\"{Path.Combine(a_gameDir, "Data")}\"").Trim();
	}

	static string LastLine(string a_text)
	{
		var last = a_text.TrimEnd().Split('\n').LastOrDefault()?.Trim() ?? "";
		return last.Length > 140 ? last[..140] : last;
	}

	// A tool's log box as a wait needs it: the last a_most letters of the memo the main window shows, looked up at every look (its
	// help pages are memos too, hidden behind their tabs, and longer than the log of a load that failed at once). A memo that
	// grew while it was watched is the log for good, whichever page the player turns to.
	// Which memo that is, is asked by length alone, and its text crosses from the tool's process only when that length is
	// new, or StaleAfter is over (fetching every memo's whole text at every look cost the tool's process and this one alike)
	internal sealed class LogBox(nint a_main, int a_most)
	{
		// (a tool that writes its progress again in place keeps the length: its line is read anew this often all the same)
		static readonly TimeSpan StaleAfter = TimeSpan.FromSeconds(10);

		char[] _buf = [];
		nint _memo, _log;
		string _tail = "";
		long _readAt;

		// how long the whole text was at the last look (0: none, or no answer)
		public int Length { get; private set; }

		public string Tail()
		{
			nint best = 0;
			var (shown, most) = (false, 0);
			foreach (var h in Native.ChildWindows(a_main)) {
				if (Native.ClassName(h) != "TMemo") {
					continue;
				}
				var n = Native.TextLength(h);
				if (n < 0) {
					// its window's thread does not answer: the other memos are that thread's too, and each would be waited for
					return Nothing();
				}
				if (h == _log) {
					(best, most) = (h, n);
					break;
				}
				var s = Native.IsWindowVisible(h);
				if (IsLog(s, n, shown, most)) {
					(best, shown, most) = (h, s, n);
				}
			}
			if (best == 0) {
				return Nothing();
			}
			if (best == _memo && most > Length) {
				_log = best;
			}
			if (best == _memo && most == Length && Environment.TickCount64 - _readAt < StaleAfter.TotalMilliseconds) {
				return _tail;
			}
			var (length, cut) = Native.ControlTail(best, a_most, ref _buf);
			if (length == 0) {
				return Nothing();
			}
			var tail = cut.Length < a_most ? cut : WholeLines(cut, cut.Length - 1);
			(_memo, Length, _tail, _readAt) = (best, length, tail, Environment.TickCount64);
			return tail;
		}

		string Nothing()
		{
			(_memo, Length) = (0, 0);
			return "";
		}
	}

	// whether a memo is the log rather than the best one so far: a shown one before a hidden one, then the fuller; never an empty one
	public static bool IsLog(bool a_shown, int a_length, bool a_bestShown, int a_most) =>
		a_length > 0 && (a_shown == a_bestShown ? a_length > a_most : a_shown || a_most == 0);

	// xLODGen's options hold more than one check list - its LOD levels ("", 4, 8, 16, 32) as well as the worldspaces, and UI
	// Automation's order put the levels first (real runs ticked the LOD levels and left the worldspaces
	// alone). The worldspace list is the one whose rows are names ("Tamriel [WRLD:0000003C]"), never bare numbers
	static AutomationElement WorldspaceList(RunContext a_ctx, AutomationElement a_opts, TimeSpan a_timeout)
	{
		var sw = AwakeClock.Begin();
		while (sw.Elapsed < a_timeout) {
			a_ctx.Cancel.ThrowIfCancellationRequested();
			Uia.Up(a_opts);
			var lists = Uia.All(a_opts, ControlType.List);
			var names = lists.Select(l => (IReadOnlyList<string>)Uia.Rows(l)).ToList();
			if (PickWorldspaces(names) is { } i) {
				a_ctx.Log.Detail($"the worldspace list: {names[i].Count} worldspace(s) offered ({lists.Count} list(s) in xLODGen's options)");
				return lists[i];
			}
			a_ctx.Pause(TimeSpan.FromSeconds(1));
		}
		throw new StepFailedException($"xLODGen's options show no worldspace list within {a_timeout.TotalSeconds:0} s");
	}

	// which of a window's lists holds worldspaces: the one with the most rows that are names (a letter in them)
	public static int? PickWorldspaces(IReadOnlyList<IReadOnlyList<string>> a_lists)
	{
		var best = a_lists.Select((l, i) => (i, n: l.Count(r => r.Any(char.IsLetter)))).Where(x => x.n > 0).OrderByDescending(x => x.n).FirstOrDefault();
		return best.n > 0 ? best.i : null;
	}

	// A line of the tool's own log that says it stopped while loading (a plugin with a missing master, a file it cannot read):
	// its loader's "Fatal: ..." wherever it stands in the line (the log puts a time and "Background Loader:" before it), or a
	// line that begins "Error: ..."
	public static string? LoadError(string a_log)
	{
		var tail = WholeLines(a_log, 2000);
		return Regex.Match(tail, @"^.*\bFatal: .*$|^\s*Error: .*$", RegexOptions.Multiline) is { Success: true } m ? m.Value.Trim() : null;
	}

	// The end of a log, begun at a line: cut anywhere, "[04:10] Error: record ..." can lose its time and read as the tool's own last word
	public static string WholeLines(string a_log, int a_most)
	{
		if (a_log.Length <= a_most) {
			return a_log;
		}
		var end = a_log[^a_most..];
		return end[(end.IndexOf('\n', StringComparison.Ordinal) + 1)..];
	}

	// Whether a tool of this family has stopped on an error: such a line begins with the word. One with the time before it ("[04:10] Error: record
	// NAVM contains unexpected ...") is a fault in some mod's record, and the tool goes on
	public static bool Stopped(string a_log) => Regex.IsMatch(a_log, "^Error:", RegexOptions.Multiline);

	// What a tool's log says went wrong: from its last line that begins with "Error:" on, without the paths and versions that stand
	// before it (cut off by length alone, the message can begin in the middle of a path)
	public static string ErrorOf(string a_log)
	{
		var at = Regex.Matches(a_log, "^Error:", RegexOptions.Multiline).LastOrDefault()?.Index ?? 0;
		var said = Regex.Replace(a_log[at..], "^Error: ?", "").Trim();
		return said.Length > 500 ? said[..500] + " ..." : said;
	}

	// A window of the tool that comes once it has read the load order. a_proc and a_log: the tool itself and what its log
	// box says - a tool that closed, or whose log names an error while it loads, is said at once with its own words
	// a_timeout runs from the last time its log said something new: a tool still reading a large load order (a slow disk, a
	// virus scanner reading every plugin with it) is waited for, one that has gone silent is not. a_most, the step's own
	// limit on the step's own clock, ends the wait either way
	internal static AutomationElement Find(RunContext a_ctx, AutomationElement a_root, Func<AutomationElement, bool> a_match, TimeSpan a_timeout, string a_what,
		Process? a_proc = null, LogBox? a_log = null, (AwakeClock Clock, TimeSpan Limit)? a_most = null)
	{
		var sw = AwakeClock.Begin();
		var quiet = AwakeClock.Begin();
		var read = TimeSpan.FromSeconds(-10);
		var said = "";
		var length = 0;
		while (quiet.Elapsed < a_timeout && (a_most is not { } most || most.Clock.Elapsed < most.Limit)) {
			a_ctx.Cancel.ThrowIfCancellationRequested();
			Uia.Up(a_root);
			var hit = Uia.All(a_root).FirstOrDefault(a_match);
			if (hit != null) {
				return hit;
			}
			// its log is asked every few seconds, not every look
			if (a_log != null && sw.Elapsed - read >= TimeSpan.FromSeconds(5)) {
				read = sw.Elapsed;
				var now = a_log.Tail();
				// (by its length too: a log that repeats a line grows while its end stays the same)
				if (a_log.Length != length || !string.Equals(now, said, StringComparison.Ordinal)) {
					quiet.Restart();
				}
				(said, length) = (now, a_log.Length);
				if (LoadError(said) is { } error) {
					throw new StepFailedException($"{a_what} never came - the tool stopped while it was loading: {error}");
				}
			}
			var gone = false;
			try {
				gone = a_proc?.HasExited == true;
			} catch (InvalidOperationException) {
				gone = true;
			}
			if (gone) {
				throw new StepFailedException($"the tool closed before {a_what} appeared" + LastSaid(said));
			}
			a_ctx.Pause(TimeSpan.FromSeconds(1));
		}
		throw new StepFailedException((quiet.Elapsed >= a_timeout
			? a_log == null ? $"{a_what} did not appear within {a_timeout.TotalMinutes:0.#} minutes" : $"{a_what} did not appear, and the tool's log said nothing new for {a_timeout.TotalMinutes:0.#} minutes"
			: $"{a_what} did not appear within the step's {a_most!.Value.Limit.TotalMinutes:0.#} minute limit") + LastSaid(said));
	}

	static string LastSaid(string a_log) => LastLine(a_log) is { Length: > 0 } last ? $" - the last line of its log: {last}" : "";
}

public sealed class AcmosStep : IStep
{
	public string Key => "acmos";

	public IEnumerable<Issue> Check(CheckContext a_c, StepSettings a_s)
	{
		if (a_s.Str("exe") is { Length: > 0 } exe) {
			if (!File.Exists(exe)) yield return new Issue(Key, true, "ACMOS's program is not found: " + exe);
		} else {
			foreach (var i in StepKit.CheckExecutable(a_c, Key, a_s.Str("executable"))) yield return i;
		}
		if (a_s.OutputMod == null) yield return new Issue(Key, true, "no output mod is set");
		if (a_s.Str("reads") is not { Length: > 0 }) yield return new Issue(Key, true, "the terrain LOD folder it reads is not set");
		// a mod there would be moved into itself (its LOD parked in the backup), and its painted copy made beside it in MO2's folders
		foreach (var i in StepKit.CheckOutputDir(a_c, Key, a_s.Str("reads"), "the terrain LOD folder it reads")) yield return i;
		if (QuoteIn(a_s.Str("roads"), a_s.Str("reads")) is { } quoted) yield return new Issue(Key, true, quoted);
	}

	// The road set and the LOD folder stand between quote marks on ACMOS's command line: a quote mark inside one would end it
	// early, and what follows would reach ACMOS as arguments of its own (another folder to write into). No road set and no
	// folder has one
	public static string? QuoteIn(params string?[] a_values) =>
		a_values.FirstOrDefault(v => v?.Contains('"') == true) is { } bad ? $"a quote mark (\") stands in {bad} - no road set and no folder has one" : null;

	public void Run(RunContext a_ctx, StepSettings a_s)
	{
		// ACMOS 4.1+'s own command line (its readme and source): -autorun presses Generate itself, skips the zip question and exits
		// when done. Its output goes to a folder of its OWN: with output = the LOD folder it still asks "overwrite the LOD textures?".
		// It needs no load order, so it runs on a hidden desktop - nothing on the player's screen. (Its Tk button ignores every click
		// not from the real mouse - UI Automation, BM_CLICK, posted mouse, the parent's WM_COMMAND, all measured.)
		var exe = a_s.Str("exe") ?? a_ctx.Mo2.Executable(a_s.Req("executable"))?.Binary ?? throw new StepFailedException("ACMOS's program is not found");
		var toolDir = Path.GetDirectoryName(exe)!;
		var logs = Path.Combine(toolDir, "logs");
		var before = Directory.Exists(logs) ? Directory.GetDirectories(logs).Select(Path.GetFileName).ToHashSet() : [];
		var mod = a_s.OutputMod!;
		var modDir = a_ctx.Mo2.ModDir(mod);
		var reads = a_s.Req("reads").TrimEnd('\\');
		var lod = LodFolder(reads, modDir) ?? throw new StepFailedException($"ACMOS: no terrain LOD to paint - neither {reads} nor the mod {mod} holds one");
		var inMod = Files.SamePath(lod, modDir);
		// the LOD already in the mod skips the move into it, and with it the move's count of files: counted here instead
		if (inMod && Files.CountFiles(modDir) is var have && have < a_s.Int("min_files", 100)) {
			throw new StepFailedException($"ACMOS: {mod} holds {have} file(s) - too few for a terrain LOD");
		}
		var roadsOut = reads + " roads";
		StepKit.ParkDir(a_ctx, roadsOut, "ACMOS roads");
		var roads = a_s.Str("roads") ?? AcmosRoads(StepKit.Shown(a_ctx.Mo2, a_ctx.Profile, Path.Combine(toolDir, "config.ini"))) ?? "Paths Only";
		a_ctx.Log.Detail($"ACMOS: the roads it paints: {roads}");
		if (QuoteIn(roads, lod, roadsOut) is { } quoted) {
			throw new StepFailedException("ACMOS: " + quoted);
		}
		var args = $"-autorun -t:\"{roads}\" -l:\"{lod}\" -o:\"{roadsOut}\"";
		var cmd = $"{Mo2Control.Quote(exe)} {args}";
		a_ctx.Activity(Key, Doings.Roads);
		a_ctx.Control.ReadBackInIfHeld(a_ctx.Cancel, true);
		string body;
		// Hidden unless the step's "hidden" is switched off (a setting lets players turn it off): on a PC where a hidden
		// start does not work the tool then runs in the open like the others - started as any program, never brought to the front
		using (var desk = a_s.Bool("hidden", true) ? new HiddenDesktop() : null) {
			using var proc = desk?.Start(cmd, toolDir) ??
				Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = toolDir }) ?? throw new StepFailedException("could not start " + exe);
			// one of the run's own processes: Stop's sweep ends it at once
			a_ctx.Control.Ours(proc.Id);
			string Log()
			{
				var fresh = Directory.Exists(logs) ? Directory.GetDirectories(logs).Where(d => !before.Contains(Path.GetFileName(d))).Order().LastOrDefault() : null;
				return fresh != null && File.Exists(Path.Combine(fresh, "log.log")) ? Files.ReadSharedText(Path.Combine(fresh, "log.log")) : "";
			}
			try {
				// (each of its errors is a box with an OK, and it waits for that: nobody can press it on a hidden desktop. The same
				// words are in its log the moment before)
				Waits.Tool(a_ctx, Key, proc, a_s.Deadline(60), () => {
					var over = true;
					try {
						over = proc.HasExited;
					} catch (InvalidOperationException) {
						// (gone)
					}
					if (Complaint(Log()) is { } says) {
						throw new StepFailedException("ACMOS: " + says);
					}
					return over ? Waits.Poll.Done : Waits.Poll.Wait;
				});
			} finally {
				StepKit.CloseTool(a_ctx, Path.GetFileName(exe));
			}
			if (desk?.Leak != null) {
				throw new StepFailedException("ACMOS: " + desk.Leak);
			}
			body = Log();
		}
		if (!Finished(body)) {
			var last = body.TrimEnd().Split('\n').LastOrDefault()?.Trim() ?? "(no log)";
			throw new StepFailedException(body == "" ? "ACMOS wrote no log - its version may be older than 4.1 (no -autorun); update ACMOS Road Generator" :
				"ACMOS did not finish: " + last);
		}
		var painted = Files.CountFiles(roadsOut);
		a_ctx.Log.Detail($"ACMOS: done ({painted} map texture(s) with roads)");
		if (painted == 0) {
			// (it says "All Done!" over no work as well, and makes no folder for it)
			Directory.CreateDirectory(roadsOut);
			var said = "ACMOS painted no roads: " + NothingToPaint(body);
			a_ctx.Log.Warn(said);
			a_ctx.Note(said);
		}
		// the terrain LOD becomes the mod (unless xLODGen put it there already), then ACMOS's painted map textures replace their
		// plain ones in it
		if (!inMod) {
			StepKit.IntoMod(a_ctx, Key, reads, mod, a_s.Int("min_files", 100));
		}
		// in the mod already, no park record covers the plain textures the painted ones replace: kept first, so a move that fails
		// half way puts them back (a crash: Restore); once every painted one is in, they are never put back
		var plain = inMod ? KeepReplaced(a_ctx, roadsOut, modDir) : [];
		try {
			Files.MoveContents(roadsOut, modDir);
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			foreach (var p in plain) {
				StepKit.PutFilesBack(a_ctx, p);
			}
			throw new StepFailedException($"ACMOS: its painted textures could not all go into {mod} ({e.Message}) - the plain ones are put back");
		}
		// (the mod on record as built in the same write: a crash right after left painted textures in a mod no record called this
		// run's, so no undo was offered and an earlier run's undo could lay its lists over them)
		StepKit.Settled(a_ctx, mod, plain);
		Files.DeleteDir(roadsOut);
		a_ctx.SetAfter(mod);
	}

	// Whether ACMOS's log says that it painted everything. Its last words are in the language picked in its window ("All Done!",
	// "Alles erledigt!", "Processo completato con successo!"): known by the first alone, a finished ACMOS of the other two was a failed
	// step. The line about its temporary files is English in all of them, and stands there only once every texture is painted
	public static bool Finished(string a_log) =>
		a_log.Contains("Removing temporary files", StringComparison.Ordinal) || a_log.Contains("All Done!", StringComparison.Ordinal);

	// why there was nothing to paint, by the worlds its road set has ("road_worldspaces: ['blackreach', 'tamriel']" in its log): of
	// those it paints the map's own textures alone, the ones of LOD level 32
	public static string NothingToPaint(string a_log)
	{
		var has = Regex.Match(a_log, @"road_worldspaces: \[([^\]\r\n]*)\]") is { Success: true } m ? m.Groups[1].Value.Replace("'", "", StringComparison.Ordinal) : "";
		return "the terrain LOD holds no level 32 texture of a worldspace its road set has" + (has == "" ? "" : $" ({has})") + " - the map shows no roads until xLODGen builds that level";
	}

	// what ACMOS shows in an error box, by its log (null: nothing). The one about a temporary file it could not delete is no box
	public static string? Complaint(string a_log) =>
		Regex.Match(a_log, @" - INFO - (Error[:!](?! ?OSError removing)[^\r\n]*|No default LOD exists for [^\r\n]*)") is { Success: true } m ? m.Groups[1].Value.Trim() : null;

	static List<string> KeepReplaced(RunContext a_ctx, string a_from, string a_into)
	{
		var kept = new List<string>();
		foreach (var f in Directory.EnumerateFiles(a_from, "*", SearchOption.AllDirectories)) {
			var dst = Path.Combine(a_into, Path.GetRelativePath(a_from, f));
			if (File.Exists(dst)) {
				StepKit.KeepFile(a_ctx, dst);
				kept.Add(dst);
			}
		}
		return kept;
	}

	// the terrain LOD ACMOS paints: the scratch folder xLODGen wrote, or - when xLODGen has its own output mod and moved it there
	// already - that mod; null when neither holds terrain LOD textures.
	// No trailing backslash: inside -l:"..." it would escape the closing quote.
	public static string? LodFolder(string a_reads, string a_modDir)
	{
		static bool HasLod(string a_dir)
		{
			var terrain = Path.Combine(a_dir, "textures", "terrain");
			return Directory.Exists(terrain) && Directory.EnumerateFiles(terrain, "*.dds", SearchOption.AllDirectories).Any();
		}
		var reads = a_reads.TrimEnd('\\');
		if (HasLod(reads)) {
			return reads;
		}
		var mod = a_modDir.TrimEnd('\\');
		return HasLod(mod) ? mod : null;
	}

	// the road set the player last picked in ACMOS (its config.ini "roads = ..."). The run starts it outside Mod Organizer, but
	// the player picks them in its window opened through it: a config.ini made there first stands in the overwrite
	public static string? AcmosRoads(string a_ini)
	{
		if (!File.Exists(a_ini)) {
			return null;
		}
		var line = Files.ReadSharedText(a_ini).Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.StartsWith("roads", StringComparison.OrdinalIgnoreCase) && l.Contains('='));
		return line?.Split('=', 2)[1].Trim() is { Length: > 0 } v ? v : null;
	}
}

// TreeLODGen (Cl3mus, GPL-3.0): a command-line run that reads the profile off the disk (MO2 closed) and writes 3D tree LOD
// models; after PGPatcher, before TexGen and DynDOLOD (its author's order)
public sealed class TreeLodGenStep : IStep
{
	public string Key => "treelodgen";

	public IEnumerable<Issue> Check(CheckContext a_c, StepSettings a_s)
	{
		if (a_s.Str("exe") is not { Length: > 0 } exe || !File.Exists(exe)) yield return new Issue(Key, true, "TreeLODGen's program is not found (set it in Settings > Steps: Program)");
		if (a_s.Str("dyndolod") is { Length: > 0 } dyn && !Directory.Exists(dyn)) yield return new Issue(Key, true, $"TreeLODGen is to read DynDOLOD's folder, and {dyn} is not there");
		if (a_s.OutputMod == null) yield return new Issue(Key, true, "no output mod is set");
		var preset = a_s.Str("preset");
		if (preset != null && (!File.Exists(preset) || !Regex.IsMatch(Files.ReadSharedText(preset), @"(?mi)^UltraTreeLOD=1\s*$"))) {
			yield return new Issue(Key, true, "DynDOLOD's preset does not use Ultra tree LOD, so it would ignore TreeLODGen's models");
		}
	}

	public void Run(RunContext a_ctx, StepSettings a_s)
	{
		var mod = a_s.OutputMod ?? throw new StepFailedException("no output mod is set");
		// Told the instance, it looks for "mods" and "profiles" in that very folder (its source, 1.0.9: Vfs.FromMo2Profile): with the
		// mods kept elsewhere, another drive most often, it found none, and made the trees of the bare game without a word. There it
		// is started inside Mod Organizer, the way its author names first, and reads Data and the profile's plugin list
		// (with Vortex the Data folder, with everything deployed, and the plugin list of the game)
		var inside = a_ctx.Mo2.Vortex == null && !ReadsInstance(a_ctx.Mo2);
		var args = new List<string> { "--data", Path.Combine(a_ctx.Mo2.GameDir, "Data"), "--output", a_ctx.Mo2.ModDir(mod), "--no-pause" };
		args.AddRange(a_ctx.Mo2.Vortex is { } vortex ? ["--plugins", vortex.PluginsTxt] : inside ? ["--plugins", a_ctx.Profile.PluginsTxt] : ["--mo2", a_ctx.Mo2.BaseDir, "--profile", a_ctx.Profile.Name]);
		if (a_s.Str("dyndolod") is { Length: > 0 } dyn) {
			args.AddRange(["--dyndolod", dyn]);
		}
		args.AddRange(a_s.List("extra_args"));
		var report = Path.Combine(a_ctx.Mo2.ModDir(mod), "TreeLODGen_report.csv");
		var t0 = DateTime.UtcNow;
		using (new Toggle(a_ctx, a_s.List("enable_during"), [mod, .. a_s.List("disable_during")], "TreeLODGen", a_ctx.Cancel)) {
			StepKit.ParkMod(a_ctx, Key, mod);
			if (inside) {
				RunInside(a_ctx, a_s, args, Reported);
			} else {
				var (code, text) = Cli.Run(a_ctx, Key, a_s.Req("exe"), args, a_s.Deadline(60), Path.Combine(a_ctx.Journal.Folder, "TreeLODGen" + BugReport.ToolOutput));
				if (code != 0 || !text.Contains("Done in", StringComparison.Ordinal)) {
					throw new StepFailedException($"TreeLODGen ended with exit code {Procs.CodeWords(code)} without its last line");
				}
			}
		}
		// (the last file it moves into its output)
		bool Reported() => File.Exists(report) && File.GetLastWriteTimeUtc(report) >= t0;
		if (!Reported()) {
			throw new StepFailedException("TreeLODGen wrote no new report - it did not finish");
		}
		a_ctx.SetAfter(mod);
	}

	static bool ReadsInstance(Mo2Instance a_mo2) =>
		Files.SamePath(a_mo2.ModsDir, Path.Combine(a_mo2.BaseDir, "mods")) && Files.SamePath(a_mo2.ProfilesDir, Path.Combine(a_mo2.BaseDir, "profiles"));

	void RunInside(RunContext a_ctx, StepSettings a_s, IEnumerable<string> a_args, Func<bool> a_reported)
	{
		var exe = a_s.Req("exe");
		var image = Path.GetFileName(exe);
		// Its words go into a log beside it: from inside a mod, into Mod Organizer's overwrite. They are kept with the run instead
		var logs = new[] { Path.Combine(a_ctx.Mo2.OverwriteDir, "TreeLODGen.log"), Path.Combine(Path.GetDirectoryName(exe)!, "TreeLODGen.log") };
		var since = DateTime.UtcNow;
		var stood = File.Exists(logs[0]);
		string Said()
		{
			try {
				if (logs.FirstOrDefault(l => File.Exists(l) && File.GetLastWriteTimeUtc(l) >= since) is not { } log) {
					return "";
				}
				var text = Files.ReadSharedText(log);
				Files.WriteAtomic(Path.Combine(a_ctx.Journal.Folder, "TreeLODGen" + BugReport.ToolOutput), text);
				if (log == logs[0] && !stood) {
					File.Delete(log);
				}
				return text.Split('\n').Select(l => l.Trim()).LastOrDefault(l => l != "") ?? "";
			} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
				return "";
			}
		}
		try {
			using var proc = a_ctx.Control.RunThrough(exe, image, string.Join(' ', a_args.Select(Mo2Control.Quote)), a_reported, null, true, a_ctx.Cancel);
			a_ctx.Activity(Key, Doings.Trees);
			var code = proc == null ? 0 : Waits.Exit(a_ctx, Key, proc, a_s.Deadline(60));
			var last = Said();
			if (code is { } n and not 0) {
				throw new StepFailedException($"TreeLODGen ended with exit code {Procs.CodeWords(n)}{(last == "" ? "" : ": " + last)}");
			}
		} finally {
			StepKit.CloseTool(a_ctx, image);
		}
	}
}

// a command-line tool, no window: its output kept, a deadline, the idle rule
public static class Cli
{
	public static (int Code, string Text) Run(RunContext a_ctx, string a_step, string a_exe, IEnumerable<string> a_args, TimeSpan a_deadline, string a_outFile)
	{
		if (a_ctx.Mo2.Vortex != null) {
			// (it reads the game folder itself: the mods as the step has them are deployed there first)
			a_ctx.Control.Start(a_ctx.Cancel);
		}
		try {
			return RunIt(a_ctx, a_step, a_exe, a_args, a_deadline, a_outFile);
		} finally {
			a_ctx.Control.ToolEnded();
		}
	}

	static (int Code, string Text) RunIt(RunContext a_ctx, string a_step, string a_exe, IEnumerable<string> a_args, TimeSpan a_deadline, string a_outFile)
	{
		var psi = new ProcessStartInfo(a_exe) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
			RedirectStandardInput = true, WorkingDirectory = Path.GetDirectoryName(a_exe)!, StandardOutputEncoding = System.Text.Encoding.Latin1, StandardErrorEncoding = System.Text.Encoding.Latin1 };
		foreach (var a in a_args) {
			psi.ArgumentList.Add(a);
		}
		a_ctx.Log.Detail(Path.GetFileName(a_exe) + " " + string.Join(" ", psi.ArgumentList.Select(Mo2Control.Quote)));
		// (no start of Mod Organizer's reads the lists back in for a tool that runs beside it)
		a_ctx.Control.ReadBackInIfHeld(a_ctx.Cancel, true);
		using var p = Process.Start(psi) ?? throw new StepFailedException("could not start " + a_exe);
		// one of the run's own processes: Stop's sweep ends it at once
		a_ctx.Control.Ours(p.Id);
		p.StandardInput.Close();
		// Its output goes into its file as it comes, every line; only its last lines are held here (a tool that prints a line per
		// file it makes printed hundreds of megabytes, all of it held in memory for the step's life). The file stays readable
		// while the tool runs. A file that cannot be written must not hide why the step ended: said, and the step goes on
		var tail = new Queue<string>();
		StreamWriter? kept = null;
		// set once the step is done with the file: a line that comes after (a child that kept the pipe) is held, never written
		var closed = false;
		string? latest = null;
		// each stream's end (its last line has arrived)
		var outEnd = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var errEnd = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		// the output arrives on other threads: kept here, shown by the run's own thread (the run record is not thread-safe)
		void Add(string? a_bytes, TaskCompletionSource a_end)
		{
			if (a_bytes == null) {
				a_end.TrySetResult();
				return;
			}
			// (each line as the bytes it came in, a letter to a byte, then read as any tool's file is: by itself .NET takes them
			// for the console's code page, and a run started in a console would show a path with an "ö" in it as one nobody has)
			var line = Files.DecodeText(System.Text.Encoding.Latin1.GetBytes(a_bytes));
			lock (tail) {
				tail.Enqueue(line);
				if (tail.Count > TailLines) {
					tail.Dequeue();
				}
				latest = line;
				try {
					if (!closed) {
						kept?.WriteLine(line);
					}
				} catch (Exception e) when (e is IOException or ObjectDisposedException) {
					// a disk that stopped taking it: the lines held here are what is left
				}
			}
		}
		string Tail()
		{
			lock (tail) {
				return string.Join(Environment.NewLine, tail) + (tail.Count > 0 ? Environment.NewLine : "");
			}
		}
		// (held to the method's end; the guarded close below is the one that counts, and a second close does nothing)
		using var file = OpenOutput(a_outFile, out var notKept);
		kept = file;
		try {
			if (notKept != null) {
				a_ctx.Log.Warn($"{Path.GetFileName(a_exe)}'s output could not be kept in {a_outFile} ({notKept})");
			}
			p.OutputDataReceived += (_, e) => Add(e.Data, outEnd);
			p.ErrorDataReceived += (_, e) => Add(e.Data, errEnd);
			p.BeginOutputReadLine();
			p.BeginErrorReadLine();
			try {
				Waits.Tool(a_ctx, a_step, p, a_deadline, () => {
					string? line;
					lock (tail) {
						line = latest;
						latest = null;
					}
					if (line != null) {
						a_ctx.Activity(a_step, line.Length > 160 ? line[..160] : line);
					}
					try {
						return p.HasExited ? Waits.Poll.Done : Waits.Poll.Wait;
					} catch (InvalidOperationException) {
						return Waits.Poll.Done;
					}
				});
			} catch {
				Procs.End(p);
				throw;
			}
			// The last output lines: both streams read to their end (a wait on the process alone returns the moment it has ended,
			// before its last lines have arrived - a finished tool's "Done" line was then missed). Never for long: a child process
			// that kept the output pipe open would hold it - and a Stop ends the wait at once
			Task.WaitAll([outEnd.Task, errEnd.Task], 30000, a_ctx.Cancel);
		} finally {
			// the file is closed here, inside the guard: its last write can fail on a full disk, and that must never stand in
			// for how the tool ended (or for a Stop or a time limit on its way out)
			lock (tail) {
				closed = true;
				try {
					kept?.Dispose();
				} catch (IOException e) {
					a_ctx.Log.Warn($"{Path.GetFileName(a_exe)}'s output in {a_outFile} is incomplete ({e.Message})");
				}
			}
		}
		var all = Tail();
		foreach (var ln in all.TrimEnd().Split('\n').TakeLast(10)) {
			a_ctx.Log.Detail("| " + ln.TrimEnd());
		}
		return (p.ExitCode, all);
	}

	// how many of a tool's last lines are held to judge its end (its "Done" line is among its last)
	const int TailLines = 500;

	// the file a tool's output goes into as it comes, readable while the tool runs (null, and why, when it cannot be written)
	static StreamWriter? OpenOutput(string a_path, out string? a_why)
	{
		a_why = null;
		try {
			Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(a_path))!);
			return new StreamWriter(a_path, new System.Text.UTF8Encoding(false),
				new FileStreamOptions { Mode = FileMode.Create, Access = FileAccess.Write, Share = FileShare.ReadWrite | FileShare.Delete });
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			a_why = e.Message;
			return null;
		}
	}
}

// TexGen and DynDOLOD: the options window started with the loaded preset, the log box read for "done", the last question
// answered (TexGen: plain Exit; DynDOLOD: the button that SAVES and does not zip - zip deletes the output folder)
public abstract class DynDolodFamily : IStep
{
	public abstract string Key { get; }
	protected abstract string Tool { get; }
	protected abstract string DoneRx { get; }
	protected virtual IEnumerable<string> ExtraOff(StepSettings a_s) => [];

	public virtual IEnumerable<Issue> Check(CheckContext a_c, StepSettings a_s)
	{
		foreach (var i in StepKit.CheckExecutable(a_c, Key, a_s.Str("executable"))) yield return i;
		if (a_s.Str("output_dir") is not { Length: > 0 }) yield return new Issue(Key, true, "no output folder is set");
		if (a_s.OutputMod == null) yield return new Issue(Key, true, "no output mod is set");
		foreach (var i in StepKit.CheckOutputDir(a_c, Key, a_s.Str("output_dir"))) yield return i;
		if (WritesElsewhere(a_c.Setup, a_c.Mo2, a_c.Profile, Key, a_s) is { } elsewhere) yield return new Issue(Key, true, elsewhere);
		var exe = a_c.Mo2.Executable(a_s.Str("executable") ?? "")?.Binary;
		if (exe != null && File.Exists(exe)) {
			var root = Path.GetDirectoryName(exe)!;
			var ini = Path.Combine(root, "Edit Scripts", "DynDOLOD", Tool == "TexGen" ? "TexGen_SSE.ini" : "DynDOLOD_SSE.ini");
			if (Tool == "DynDOLOD" && File.Exists(ini) && !Regex.IsMatch(Files.ReadSharedText(ini), @"(?mi)^Expert=1\s*$")) {
				yield return new Issue(Key, true, "DynDOLOD is not in Expert mode (its settings file, Expert=1) - Tool Runner needs its Expert window to start it");
			}
			var logs = Path.Combine(root, "Logs");
			if (Directory.Exists(logs)) {
				var exeTime = File.GetLastWriteTimeUtc(exe);
				var newestLog = Files.NewestWrite(logs);
				if (newestLog != DateTime.MinValue && newestLog < exeTime) {
					yield return new Issue(Key, true, "DynDOLOD looks unpacked over an older version (its Logs folder is older than its program) - " +
						"TexGen will refuse to start. Unpack the new version into a new, empty folder (dyndolod.info/Updating), keeping the preset and settings files.");
				}
			}
		}
	}

	// Where TexGen or DynDOLOD writes: the OutputPath of its section in the preset its window saves, which it loads as it opens (its debug log says both; the
	// "Using Output Path" of its log comes before that and is no answer) - the copy kept from that window, which a run puts in place, before the file that
	// stands there - else the folder an -o: on its command line names, else its folder beside the program. A preset carried over to a new folder still names
	// the old one. Null: it cannot be told (an -o: and a preset that name two folders: no page of its author's says which one counts)
	public static string? WritesInto(Setup a_setup, Mo2Instance a_mo2, Profile a_profile, string a_step, StepSettings a_s)
	{
		if (a_mo2.Executable(a_s.Str("executable") ?? "") is not { } entry || !File.Exists(entry.Binary)) {
			return null;
		}
		static string? Whole(string a_dir) => Path.IsPathFullyQualified(a_dir) && !a_dir.Contains('\0') ? Path.TrimEndingDirectorySeparator(Path.GetFullPath(a_dir)) : null;
		var (section, name) = a_step == "texgen" ? ("TexGen", "DynDOLOD_SSE_TexGen.ini") : ("DynDOLOD", "DynDOLOD_SSE_Default.ini");
		var root = Path.GetDirectoryName(entry.Binary)!;
		var preset = StepKit.Shown(a_mo2, a_profile, Path.Combine(root, "Edit Scripts", "DynDOLOD", "Presets", name));
		// (kept twice, for a tool inside a mod: the overwrite's is the one it reads)
		if (ToolSettings.Load(a_setup, a_step)?.Files.Where(f => Path.GetFileName(f.Live).Equals(name, StringComparison.OrdinalIgnoreCase)).OrderBy(f => Files.IsUnder(f.Live, a_mo2.OverwriteDir) ? 0 : 1)
			    .Select(f => Path.Combine(ToolSettings.Folder(a_setup, a_step), f.Stored)).FirstOrDefault(File.Exists) is { } kept) {
			preset = kept;
		}
		var named = File.Exists(preset) ? InSection(Files.ReadSharedText(preset), section, "OutputPath") : null;
		var told = XLodGenStep.OutputIn(a_s.Str("args") ?? entry.Arguments);
		if (string.IsNullOrWhiteSpace(named)) {
			return told == null ? Path.Combine(root, section + "_Output") : Whole(told);
		}
		var into = Whole(named);
		return told == null || (into != null && Whole(told) is { } there && Files.SamePlace(into, there)) ? into : null;
	}

	static string? InSection(string a_ini, string a_section, string a_key)
	{
		var inside = false;
		foreach (var line in a_ini.Split('\n').Select(l => l.Trim())) {
			if (line.StartsWith('[')) {
				inside = line.Equals($"[{a_section}]", StringComparison.OrdinalIgnoreCase);
			} else if (inside && line.Split('=', 2) is [var key, var value] && key.Trim().Equals(a_key, StringComparison.OrdinalIgnoreCase)) {
				return value.Trim();
			}
		}
		return null;
	}

	// The tool is set to write into another folder than the step takes its output from: hours of LOD would be built and none of it found (null: it is not, or
	// that cannot be told)
	static string? WritesElsewhere(Setup a_setup, Mo2Instance a_mo2, Profile a_profile, string a_step, StepSettings a_s) =>
		a_s.Str("output_dir") is { Length: > 0 } from && WritesInto(a_setup, a_mo2, a_profile, a_step, a_s) is { } into && !Files.SamePlace(into, from)
			? $"{StepCatalog.Name(a_step)} writes into {into}, and this step takes its output from {from} - nothing it builds would be found" : null;

	public virtual void Run(RunContext a_ctx, StepSettings a_s)
	{
		var outDir = a_s.Req("output_dir");
		// (asked again: a command of the setup, or the tool opened by hand since the check, may have changed what it reads)
		if (WritesElsewhere(a_ctx.Setup, a_ctx.Mo2, a_ctx.Profile, Key, a_s) is { } elsewhere) {
			throw new StepFailedException(elsewhere);
		}
		var image = StepKit.Image(a_ctx.Mo2, a_s, Tool, Tool + "x64.exe");
		StepKit.ParkDir(a_ctx, outDir, Tool + " output");
		var began = DateTime.UtcNow;
		using (new Toggle(a_ctx, [.. a_s.List("enable_during"), .. StepKit.ToolMods(a_ctx, a_s)], [.. ExtraOff(a_s), .. a_s.List("disable_during")], Tool, a_ctx.Cancel)) {
			try {
				var args = XLodGenStep.WithData(a_s.Str("args") ?? a_ctx.Mo2.Executable(a_s.Req("executable"))?.Arguments ?? "", a_ctx.Mo2.GameDir);
				using var proc = a_ctx.Control.RunExecutable(a_s.Req("executable"), image, args, a_ctx.Cancel);
				var main = StepKit.WaitWindow(a_ctx, image, t => Regex.IsMatch(t, "^" + Tool + @" \d"), TimeSpan.FromMinutes(5), Tool + "'s window");
				a_ctx.Activity(Key, Reasons.Of(Doings.ReadsLoadOrder, Tool));
				var startedRun = false;
				var logBox = new XLodGenStep.LogBox(Uia.WindowOf(main), 3000);
				var open = new OpenQuestions();
				Waits.Tool(a_ctx, Key, proc, a_s.Deadline(120), () => {
					foreach (var box in Uia.Boxes(StepKit.PidsOf(image)())) {
						if (Regex.IsMatch(box.Text, @"Installation Error|\bError\b") && !box.Text.Contains("PBR textures detected", StringComparison.Ordinal)) {
							throw new StepFailedException($"{Tool} reported an error: {box.Text}");
						}
						if (Uia.Button(box.Element, "No") != null) {
							// questions: the known ones answered, an unknown one is never guessed (a "delete the output?" would get Yes)
							var answer = box.Text.Contains("PBR textures detected", StringComparison.Ordinal) ? "Yes" :
								Regex.IsMatch(box.Text, "new version|update available|download", RegexOptions.IgnoreCase) ? "No" : null;
							if (answer == null) {
								if (!open.Stands(box.Text)) {
									continue;
								}
								throw new StepFailedException($"{Tool} asks a question this step does not answer: {box.Text}");
							}
							// (not there in this look, in a window that is just coming or going: the next one finds it, or finds the box gone)
							if (Uia.Button(box.Element, answer) is { } says) {
								a_ctx.Log.Detail($"{Tool} asks: {box.Text} - {answer}");
								Uia.Press(says);
							}
						} else if (Uia.Button(box.Element, "OK", "Close") is { } b) {
							a_ctx.Log.Detail($"{Tool} notice: {box.Text}");
							Uia.Press(b);
						}
					}
					if (!startedRun) {
						Uia.Up(main);
						var opts = Uia.Children(main).FirstOrDefault(c => Uia.Type(c) == ControlType.Window &&
							(Regex.IsMatch(Uia.Name(c), "Options|Expert") || Uia.ClassName(c) is "TfrmTexGen" or "TfrmDynDOLODAdvanced" or "TfrmDynDOLOD"));
						if (opts != null) {
							a_ctx.Pause(TimeSpan.FromSeconds(3));
							DriveOptions(a_ctx, opts, a_s);
							startedRun = true;
							a_ctx.Activity(Key, Reasons.Of(Doings.Generates, Tool));
						}
					}
					var txt = logBox.Tail();
					if (Regex.IsMatch(txt, DoneRx, RegexOptions.IgnoreCase)) {
						return Waits.Poll.Done;
					}
					if (XLodGenStep.Stopped(txt)) {
						throw new StepFailedException($"{Tool} reported an error: {XLodGenStep.ErrorOf(txt)}");
					}
					if (proc.HasExited) {
						throw new StepFailedException($"{Tool} closed before it finished{StepKit.EndedWith(proc)}");
					}
					var last = txt.TrimEnd().Split('\n').LastOrDefault()?.Trim() ?? "";
					if (startedRun && last != "") {
						a_ctx.Activity(Key, last.Length > 140 ? last[..140] : last);
					}
					return Waits.Poll.Wait;
				});
				a_ctx.Log.Detail($"{Tool} finished");
				FinalQuestion(a_ctx, image, main);
				Saved(a_ctx, outDir, began);
				StepKit.LetClose(a_ctx, Key, proc, TimeSpan.FromMinutes(3), Tool);
			} finally {
				StepKit.CloseTool(a_ctx, image);
			}
		}
		StepKit.IntoMod(a_ctx, Key, outDir, a_s.OutputMod!, a_s.Int("min_files", 1));
		a_ctx.SetAfter(a_s.OutputMod!);
	}

	// what the tool writes after its last question, waited for before it may be closed (TexGen: nothing)
	protected virtual void Saved(RunContext a_ctx, string a_outDir, DateTime a_sinceUtc) { }

	// the words the start button may have: the setup's, else "Start" - and "OK" either way
	public static string[] StartButtons(StepSettings a_s) => [.. a_s.List("start_buttons").DefaultIfEmpty("Start"), "OK"];

	protected virtual void DriveOptions(RunContext a_ctx, AutomationElement a_opts, StepSettings a_s)
	{
		var b = StepKit.WaitButton(a_ctx, a_opts, StartButtons(a_s)) ??
		        throw new StepFailedException($"{Tool}: no Start button in its options window (DynDOLOD needs Expert mode)");
		Uia.Press(b);
	}

	void FinalQuestion(RunContext a_ctx, string a_image, AutomationElement a_main)
	{
		var sw = AwakeClock.Begin();
		var pressed = false;
		while (sw.Elapsed < TimeSpan.FromMinutes(2)) {
			a_ctx.Cancel.ThrowIfCancellationRequested();
			Uia.Up(a_main);
			foreach (var box in Uia.Boxes(StepKit.PidsOf(a_image)())) {
				var names = box.Buttons.Select(Uia.Name).ToList();
				var hit = Tool == "DynDOLOD" ?
					box.Buttons.FirstOrDefault(x => Regex.IsMatch(Uia.Name(x), "save", RegexOptions.IgnoreCase) && !Regex.IsMatch(Uia.Name(x), "zip", RegexOptions.IgnoreCase)) :
					box.Buttons.FirstOrDefault(x => Regex.IsMatch(Uia.Name(x).Trim(), $"^Exit( {Tool})?$"));
				if (hit != null) {
					a_ctx.Log.Detail($"pressed {Uia.Name(hit)}");
					Uia.Press(hit);
					pressed = true;
					// a press can land while the box is still busy (TexGen opens its summary page then): the same question still up 10 s
					// later is answered again. (One taken closes at once, and DynDOLOD then writes DynDOLOD.esm / .esp and
					// Occlusion.esp: Saved waits for them)
					a_ctx.Pause(TimeSpan.FromSeconds(10));
					if (Uia.Boxes(StepKit.PidsOf(a_image)()).Any(b => b.Text == box.Text)) {
						a_ctx.Log.Detail($"{Tool}'s last question is still up - pressing again");
						break;
					}
					return;
				}
				if (names.Count > 0) {
					a_ctx.Log.Detail($"{Tool}'s last question offers: {string.Join(", ", names)}");
				}
			}
			a_ctx.Pause(TimeSpan.FromSeconds(2));
		}
		if (pressed) {
			// (it has the button and was pressed: what the tool does now says how it went)
			return;
		}
		throw new StepFailedException($"{Tool} finished but its last question has no {(Tool == "DynDOLOD" ? "save" : "Exit")} button");
	}
}

public sealed class TexGenStep : DynDolodFamily
{
	public override string Key => "texgen";
	protected override string Tool => "TexGen";
	protected override string DoneRx => "TexGen completed successfully|TexGen generation (finished|completed)";
}

public sealed class DynDolodStep : DynDolodFamily
{
	public override string Key => "dyndolod";
	protected override string Tool => "DynDOLOD";
	protected override string DoneRx => "Save DynDOLOD plugins, save plugins and zip output";
	protected override IEnumerable<string> ExtraOff(StepSettings a_s) => a_s.Replaces;

	public override IEnumerable<Issue> Check(CheckContext a_c, StepSettings a_s)
	{
		foreach (var i in base.Check(a_c, a_s)) yield return i;
		if (LeavesTheSave(a_c.Setup, a_c.Mo2, a_c.States, a_s)) {
			yield return new Issue(Key, false, "DynDOLOD's plugins are built from scratch, and a save played with the old ones needs DynDOLOD's clean save - tick Clean save and Final save, or \"New game\" beside START for a new character");
		}
		if (a_s.Bool("no_terrain_underside", false)) {
			if (a_s.Str("preset") is not { } preset) {
				yield return new Issue(Key, true, "\"Never make a terrain underside\" is on, but no DynDOLOD preset file is set - the underside is switched off in that file");
			} else if (!File.Exists(preset)) {
				yield return new Issue(Key, true, "DynDOLOD's preset file is not found: " + preset);
			}
		}
	}

	// A run builds DynDOLOD's plugins from scratch, and a save played with the ones it puts away needs DynDOLOD's clean save then (dyndolod.info/Help/Clean-Save:
	// only plugins that are updated need none). True: such plugins are there to be put away, and no clean save is made. a_cleaned: whether one is, for a run
	// that is known (null: whether the setup makes one)
	public static bool LeavesTheSave(Setup a_setup, Mo2Instance a_mo2, IReadOnlyDictionary<string, char> a_states, StepSettings a_s, bool? a_cleaned = null)
	{
		bool Holds(string a_mod) => Duplicates.Holds(a_mo2.ModDir(a_mod), "dyndolod") != null;
		return !a_setup.NewGame && !(a_cleaned ?? a_setup.EnabledSteps.Any(s => s.Key == "cleansave")) &&
			((a_s.OutputMod is { } own && Holds(own)) || a_s.Replaces.Any(m => a_states.TryGetValue(m, out var flag) && flag == '+' && Holds(m)));
	}

	public override void Run(RunContext a_ctx, StepSettings a_s)
	{
		// a setup's own rule: no terrain underside - written into the preset the options window loads, read back
		if (a_s.Bool("no_terrain_underside", false) && a_s.Str("preset") is { } preset) {
			UndersideOff(a_ctx, preset);
		}
		base.Run(a_ctx, a_s);
	}

	public static void UndersideOff(RunContext a_ctx, string a_preset)
	{
		// read as single bytes (an ANSI preset keeps every accented letter); [ \t]* keeps the line's own \r
		var raw = System.Text.Encoding.Latin1.GetString(Files.ReadShared(a_preset));
		var fixedText = Regex.Replace(raw, @"(?mi)^(DoTerrainUnderside)=[ \t]*1[ \t]*(?=\r?$)", "$1=0");
		if (fixedText != raw) {
			StepKit.KeepFile(a_ctx, a_preset);
			Files.WriteAtomic(a_preset, System.Text.Encoding.Latin1.GetBytes(fixedText));
			a_ctx.Log.Detail("DynDOLOD preset: terrain underside switched off (setup rule) - the old one is in the run's backup");
		}
		if (!Regex.IsMatch(Files.ReadSharedText(a_preset), @"(?mi)^DoTerrainUnderside=[ \t]*0[ \t]*\r?$")) {
			throw new StepFailedException("DynDOLOD's preset still makes a terrain underside");
		}
	}

	// how long its plugins must stand unchanged before they count as saved, and how long the save may take (the offline tests
	// shorten both)
	public static TimeSpan SaveQuiet { get; set; } = TimeSpan.FromSeconds(10);
	public static TimeSpan SaveLimit { get; set; } = TimeSpan.FromMinutes(15);

	protected override void Saved(RunContext a_ctx, string a_outDir, DateTime a_sinceUtc) => WaitSaved(a_ctx, a_outDir, a_sinceUtc);

	// DynDOLOD's plugins are what its save writes: waited for until a fresh DynDOLOD.esp stands in the output folder and no
	// plugin there has changed for a while. Only then may the tool be closed - a fixed twenty seconds once let the close
	// reach it in the middle of the save on a large load order
	public static void WaitSaved(RunContext a_ctx, string a_outDir, DateTime a_sinceUtc)
	{
		var esp = Path.Combine(a_outDir, "DynDOLOD.esp");
		var sw = AwakeClock.Begin();
		(DateTime Newest, long Bytes)? last = null;
		var quietSince = TimeSpan.Zero;
		while (true) {
			a_ctx.Cancel.ThrowIfCancellationRequested();
			if (File.Exists(esp) && File.GetLastWriteTimeUtc(esp) > a_sinceUtc) {
				var plugins = new DirectoryInfo(a_outDir).EnumerateFiles("*.es?").ToList();
				var now = (plugins.Max(f => f.LastWriteTimeUtc), plugins.Sum(f => f.Length));
				if (now != last) {
					last = now;
					quietSince = sw.Elapsed;
				} else if (sw.Elapsed - quietSince >= SaveQuiet) {
					a_ctx.Log.Detail($"DynDOLOD's plugins are saved ({string.Join(", ", plugins.Select(f => f.Name))})");
					return;
				}
			}
			if (sw.Elapsed > SaveLimit) {
				throw new StepFailedException($"DynDOLOD did not save its plugins within {SaveLimit.TotalMinutes:0} minutes of its last question - no new DynDOLOD.esp in {a_outDir}");
			}
			a_ctx.Pause(TimeSpan.FromSeconds(1));
		}
	}

	protected override void DriveOptions(RunContext a_ctx, AutomationElement a_opts, StepSettings a_s)
	{
		// the worldspace list by its rows, never the window's first list (xLODGen's first one is its LOD levels)
		AutomationElement? list = null;
		for (var sw = AwakeClock.Begin(); list == null && sw.Elapsed < TimeSpan.FromSeconds(30);) {
			Uia.Up(a_opts);
			var lists = Uia.All(a_opts, ControlType.List);
			list = XLodGenStep.PickWorldspaces(lists.Select(l => (IReadOnlyList<string>)Uia.Rows(l)).ToList()) is { } i ? lists[i] : null;
			if (list == null) {
				a_ctx.Pause(TimeSpan.FromSeconds(1));
			}
		}
		if (list != null) {
			CheckList.Worldspaces(a_ctx, Tool, list, a_s.List("worldspaces"));
		} else if (a_s.List("worldspaces") is { Count: > 0 } want && !want.Contains("all", StringComparer.OrdinalIgnoreCase)) {
			// (gone on with, it built the worldspaces its preset ticks, and nobody was told that the setup's were not looked at)
			throw new StepFailedException($"{Tool}'s options show no worldspace list, so {string.Join(", ", want)} could not be picked");
		} else {
			a_ctx.Log.Warn($"{Tool}'s options show no worldspace list - the worldspaces its preset ticks are built");
		}
		base.DriveOptions(a_ctx, a_opts, a_s);
	}
}

// AnvilLOD in place of DynDOLOD: a command line that reads the profile off the disk; every mod it replaces stays off after
public sealed class AnvilLodStep : IStep
{
	public string Key => "anvillod";

	public IEnumerable<Issue> Check(CheckContext a_c, StepSettings a_s)
	{
		if (a_s.Str("exe") is not { Length: > 0 } exe || !File.Exists(exe)) yield return new Issue(Key, true, "AnvilLOD's program is not found (set it in Settings > Steps: Program)");
		if (a_s.Str("dyndolod") is not { Length: > 0 } dyn) {
			yield return new Issue(Key, true, "AnvilLOD needs DynDOLOD's folder (its rule files) - set it in Settings > Steps: DynDOLOD's folder");
		} else if (!Directory.Exists(dyn)) {
			// (moved since, or a drive that is not there: said now, never at its step, hours into the run)
			yield return new Issue(Key, true, $"AnvilLOD needs DynDOLOD's folder (its rule files), and {dyn} is not there");
		}
		if (a_s.OutputMod == null) yield return new Issue(Key, true, "no output mod is set");
	}

	public void Run(RunContext a_ctx, StepSettings a_s)
	{
		var mod = a_s.OutputMod!;
		// (with Vortex it reads the game folder with everything deployed, as its window does with "Vortex" picked)
		List<string> args = ["generate", .. a_ctx.Mo2.Vortex is { } vortex ? ["--data", Path.Combine(a_ctx.Mo2.GameDir, "Data"), "--plugins", vortex.PluginsTxt] :
			(string[])["--mo2", a_ctx.Mo2.IniDir, "--mo2-mods", a_ctx.Mo2.ModsDir, "--mo2-profiles", a_ctx.Mo2.ProfilesDir,
				"--mo2-overwrite", a_ctx.Mo2.OverwriteDir, "--mo2-game", a_ctx.Mo2.GameDir, "--profile", a_ctx.Profile.Name],
			"--dyndolod", a_s.Req("dyndolod"), "--preset", a_s.Str("preset") ?? "high", "--output", a_ctx.Mo2.ModDir(mod),
			"--report", Path.Combine(a_ctx.Journal.Folder, "AnvilLOD report.json")];
		// left out, AnvilLOD reads the game's version itself and puts in the plugin made for it
		if (a_s.Str("skse_dll") is { Length: > 0 } dll) {
			args.AddRange(["--skse-dll", dll]);
		}
		args.AddRange(a_s.List("extra_args"));
		using (new Toggle(a_ctx, a_s.List("enable_during"), [.. a_s.Replaces, .. a_s.List("disable_during")], "AnvilLOD", a_ctx.Cancel)) {
			StepKit.ParkMod(a_ctx, Key, mod);
			var (code, text) = Cli.Run(a_ctx, Key, a_s.Req("exe"), args, a_s.Deadline(60), Path.Combine(a_ctx.Journal.Folder, "AnvilLOD" + BugReport.ToolOutput));
			// (what it warns of at its end - no grass cache found, its SKSE plugin not put in - stands in that file alone)
			foreach (var said in text.Split('\n').Select(l => l.Trim()).Where(l => l.StartsWith("WARNING: ", StringComparison.Ordinal)).Distinct().Take(10)) {
				a_ctx.Log.Warn("AnvilLOD: " + said["WARNING: ".Length..]);
			}
			if (code != 0) {
				throw new StepFailedException($"AnvilLOD ended with exit code {Procs.CodeWords(code)}");
			}
		}
		var n = Files.CountFiles(a_ctx.Mo2.ModDir(mod));
		if (n < a_s.Int("min_files", 50)) {
			throw new StepFailedException($"{mod} came out with {n} file(s)");
		}
		a_ctx.SetAfter(mod);
	}
}

// EasyLod in place of the other LOD tools: its program reads the profile off the disk and builds into its mod, going on from the build
// that is there - only what changed is built again. So the old output is kept whole in the backup and a copy of it is what it works on
public sealed class EasyLodStep : IStep
{
	public string Key => "easylod";

	// the LOD tools whose work it makes too: its files win over theirs
	public static readonly IReadOnlyList<string> Doubles = ["xlodgen", "acmos", "treelodgen", "texgen"];

	public IEnumerable<Issue> Check(CheckContext a_c, StepSettings a_s)
	{
		if (EasyLod.Program(a_c.Mo2, a_s.Str("exe")) == null) yield return new Issue(Key, true, "EasyLod's program (lodlite_cli.exe) is not found (set it in Settings > Steps: Program)");
		if (a_s.OutputMod is not { } mod) {
			yield return new Issue(Key, true, "no output mod is set");
			yield break;
		}
		var watches = EasyLod.Watches(a_c.Mo2);
		if (watches && EasyLod.Output(a_c.Mo2) is var its && !its.Equals(mod, StringComparison.OrdinalIgnoreCase)) {
			yield return new Issue(Key, true, $"EasyLod's plugin in Mod Organizer builds into the mod \"{its}\", and this step into \"{mod}\" - all of it would be built a second time at the next start of the game");
		}
		if (watches && a_s.List("extra_args").Count > 0) {
			yield return new Issue(Key, false, "EasyLod's plugin in Mod Organizer starts it without this step's extra arguments, and may build again at the next start of the game");
		}
		if (!a_c.States.Where(m => m.Value == '+').Select(m => a_c.Mo2.ModDir(m.Key)).Append(a_c.Mo2.OverwriteDir).Append(Path.Combine(a_c.Mo2.GameDir, "Data"))
			    .Any(d => File.Exists(Path.Combine(d, "SKSE", "Plugins", "lodlite.dll")))) {
			yield return new Issue(Key, false, "EasyLod's mod for the game (SKSE\\Plugins\\lodlite.dll) is not ticked in this profile - landmarks in the middle distance, cities and moving LOD do not show without it");
		}
	}

	public void Run(RunContext a_ctx, StepSettings a_s)
	{
		var mod = a_s.OutputMod ?? throw new StepFailedException("no output mod is set");
		var dir = a_ctx.Mo2.ModDir(mod);
		var printed = Path.Combine(a_ctx.Journal.Folder, "EasyLod" + BugReport.ToolOutput);
		var args = EasyLod.Arguments(a_ctx.Mo2, a_ctx.Profile, dir);
		args.AddRange(a_s.List("extra_args"));
		EasyLod.Outcome went;
		using (new Toggle(a_ctx, a_s.List("enable_during"), [.. a_s.Replaces, .. a_s.List("disable_during")], "EasyLod", a_ctx.Cancel)) {
			StepKit.ParkMod(a_ctx, Key, mod);
			if (a_ctx.Journal.Parked.LastOrDefault(p => p.Step == Key && p.Mod.Equals(mod, StringComparison.OrdinalIgnoreCase)) is { } park && EasyLod.IsItsOutput(park.To)) {
				a_ctx.Activity(Key, Doings.CopiesOld);
				Files.CopyTree(park.To, dir, a_ctx.Cancel);
			}
			var exe = EasyLod.Program(a_ctx.Mo2, a_s.Str("exe")) ?? throw new StepFailedException("EasyLod's program (lodlite_cli.exe) is not found (set it in Settings > Steps: Program)");
			var (code, text) = Cli.Run(a_ctx, Key, exe, args, a_s.Deadline(120), printed);
			// (all it printed is in that file; the last lines alone where it could not be kept)
			went = EasyLod.Read(File.Exists(printed) ? Files.ReadSharedText(printed).Split('\n').Select(l => l.TrimEnd('\r')) : text.Split(Environment.NewLine));
			if (code != 0) {
				throw new StepFailedException(went.Error != null ? $"EasyLod reported an error: {went.Error}" : $"EasyLod ended with exit code {Procs.CodeWords(code)}");
			}
		}
		if (went.Worlds == null) {
			throw new StepFailedException("EasyLod ended without its last line - it did not finish");
		}
		if (went.Worlds == 0) {
			throw new StepFailedException("EasyLod found no world to build LOD for in this profile");
		}
		var n = Files.CountFiles(dir);
		if (n < a_s.Int("min_files", 50)) {
			throw new StepFailedException($"{mod} came out with {n} file(s)");
		}
		if (went.Failed > 0) {
			a_ctx.Log.Warn($"EasyLod could not make {went.Failed} texture(s) or tree picture(s) - its output, kept with this run, names them");
		}
		a_ctx.Note(went.Built == 0 ? $"EasyLod: nothing had changed in its {went.Worlds} world(s)" : $"EasyLod: {went.Built} of {went.Worlds} world(s) built");
		a_ctx.SetAfter(mod);
	}
}
