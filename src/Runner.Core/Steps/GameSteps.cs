// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace ToolRunner.Steps;

public sealed class CleanSaveStep : IStep
{
	public string Key => "cleansave";

	public IEnumerable<Issue> Check(CheckContext a_c, StepSettings a_s)
	{
		if (!DevBench.InProfile(a_c.Profile)) {
			yield return new Issue(Key, false, "DevBench is not in this profile - the clean save asks for its in-game part by hand");
		}
		// (the run starts the game either way)
		foreach (var i in InGame.CheckLauncher(a_c, Key, a_s)) yield return i;
		if (InGame.NamedSave(a_s) is { } named) {
			if (InGame.SaveTime(a_c.Profile, named) == null) {
				yield return new Issue(Key, true, $"the save this step starts from (\"{named}\") is not in this profile's saves folder");
			}
		} else if (InGame.NewestSave(a_c.Profile) == null) {
			yield return new Issue(Key, true, "this profile has no save to start the clean save from");
		}
		if (!InGame.IsCell(InGame.CellOf(a_s))) {
			yield return new Issue(Key, true, $"the cell the clean save is made in is no cell's name: {InGame.CellOf(a_s)}");
		}
	}

	// phase 1 runs before the outputs go off (Runner); this is phase 2
	public void Run(RunContext a_ctx, StepSettings a_s) => InGame.CleanSaves(a_ctx, a_s);
}

public sealed class PlaySaveStep : IStep
{
	public string Key => "playsave";

	public IEnumerable<Issue> Check(CheckContext a_c, StepSettings a_s)
	{
		if (!DevBench.InProfile(a_c.Profile)) {
			yield return new Issue(Key, false, "DevBench is not in this profile - the final save asks for the load and the save by hand");
		}
		foreach (var i in InGame.CheckLauncher(a_c, Key, a_s)) yield return i;
	}

	public void Run(RunContext a_ctx, StepSettings a_s) => InGame.PlaySave(a_ctx, a_s);
}

// The grass precache NGIO and DynDOLOD read. FasterNGIO builds it offline in seconds (inside MO2 through a cmd wrapper - MO2
// cannot start it straight: it ends in 2 s with code -1); the old route is the game itself with NGIO's PrecacheGrass.txt.
public sealed class GrassStep : IStep
{
	public string Key => "grass";

	public IEnumerable<Issue> Check(CheckContext a_c, StepSettings a_s)
	{
		if (a_s.OutputMod == null) yield return new Issue(Key, true, "no output mod is set");
		if (!ByGame(a_s) && !ByFasterNgio(a_s)) {
			yield return new Issue(Key, true, $"\"by\" is \"{a_s.Str("by")}\" - it is \"fasterngio\" or \"game\"");
		} else if (ByFasterNgio(a_s)) {
			if (a_s.Str("fasterngio_exe") is not { Length: > 0 } exe || !File.Exists(exe)) {
				yield return new Issue(Key, true, "FasterNGIO's program is not found (set it in Settings > Steps: FasterNGIO's program)");
			} else if (WrapperRefuses(exe, a_s.Str("fasterngio_args")) is { } refused) {
				yield return new Issue(Key, true, refused);
			}
		} else if (Setup.Bool(a_c.Setup.Root, "gameFolderWrites") != true) {
			yield return new Issue(Key, true, "the game route needs NGIO's PrecacheGrass.txt in the game folder, and this setup does not allow writing there");
		} else {
			foreach (var i in InGame.CheckLauncher(a_c, Key, a_s)) yield return i;
			if (GameBuildsNone(a_c.Profile) is { } none) yield return new Issue(Key, true, none);
			if (WouldDelete(a_c.Mo2, a_c.States, Duplicates.Off(a_c.Setup, a_c.States).Append(a_s.OutputMod ?? "").Concat(a_s.List("disable_during")), a_s.List("enable_during")) is { } others) {
				yield return new Issue(Key, true, others);
			}
		}
		foreach (var note in NgioNotes(a_c.Profile, a_c.Setup.OnSteps.Any(s => s.Key == "dyndolod"))) {
			yield return new Issue(Key, false, note);
		}
	}

	const string NgioIni = @"SKSE\Plugins\GrassControl.ini", NgioDll = @"SKSE\Plugins\GrassControl.dll";

	// No Grass In Objects builds a cache in the game only with its cache switched on: with the setting off, or not there (off is
	// what it takes then), it passes over PrecacheGrass.txt (its source, 1.0.9 to 2.4: Config.cpp, Hooks.cpp). Left alone, the game
	// stands at its main menu, is started again for being stuck, and the step fails an hour later. Null: it is on, or not this No
	// Grass In Objects
	static string? GameBuildsNone(Profile a_profile)
	{
		try {
			var file = GameStart.Winning(a_profile, NgioIni);
			return file == null && GameStart.Winning(a_profile, NgioDll) == null ? null : GameBuildsNone(file == null ? null : Files.ReadSharedText(file));
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			return null;
		}
	}

	public static string? GameBuildsNone(string? a_ini) => a_ini != null && IsOn(IniValue(a_ini, "Use-grass-cache")) ? null :
		$"the game builds no grass cache while {(a_ini == null ? "No Grass In Objects has no GrassControl.ini yet, and so its cache is off" : "Use-grass-cache is not on in No Grass In Objects' GrassControl.ini")}";

	// (as its reader takes a word for yes: SimpleIni)
	static bool IsOn(string? a_value) => a_value is { Length: > 0 } v && (v[0] is 't' or 'T' or 'y' or 'Y' or '1' || v.StartsWith("on", StringComparison.OrdinalIgnoreCase));

	static string? IniValue(string a_ini, string a_key) =>
		Regex.Match(a_ini, $@"(?mi)^[ \t]*{Regex.Escape(a_key)}[ \t]*=[ \t]*([^\r\n;]*)") is { Success: true } m ? m.Groups[1].Value.Trim() : null;

	// As it begins a new cache in the game, No Grass In Objects deletes every cache file it sees in the game's Grass folder (its GidFileCache.cpp):
	// through Mod Organizer that is out of whichever ticked mod holds it, for good. Null: none is there but what this run puts away
	// (a_on: the mods switched on for the step, which stay on whatever else says off, as the step's switch has it)
	public static string? WouldDelete(Mo2Instance a_mo2, IReadOnlyDictionary<string, char> a_states, IEnumerable<string> a_off, IReadOnlyList<string> a_on)
	{
		static bool Holds(string a_dir)
		{
			try {
				var grass = Path.Combine(a_dir, "Grass");
				return Directory.Exists(grass) && Directory.EnumerateFiles(grass).Any(f => Path.GetExtension(f).ToLowerInvariant() is ".cgid" or ".dgid" or ".fail");
			} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
				return false;
			}
		}
		var off = a_off.ToHashSet(StringComparer.OrdinalIgnoreCase);
		var holding = a_states.Where(s => (a_on.Contains(s.Key, StringComparer.OrdinalIgnoreCase) || s.Value == '+' && !off.Contains(s.Key)) && Holds(a_mo2.ModDir(s.Key))).Select(s => $"the mod \"{s.Key}\"").ToList();
		if (Holds(Path.Combine(a_mo2.GameDir, "Data"))) {
			holding.Add("the game's Data folder");
		}
		return holding.Count == 0 ? null : $"the game would delete the grass cache in {string.Join(", ", holding)}: it clears every one it sees before it builds a new one";
	}

	// What the game does with the cache this step builds is set in No Grass In Objects' file, not here: with the cache switched
	// off there the game never reads it, and grass LOD shows only in its DynDOLOD mode. Said, never changed
	static List<string> NgioNotes(Profile a_profile, bool a_dynDolod)
	{
		try {
			return GameStart.Winning(a_profile, NgioIni) is { } file ? NgioNotes(Files.ReadSharedText(file), a_dynDolod) : [];
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			return [];
		}
	}

	public static List<string> NgioNotes(string a_ini, bool a_dynDolod)
	{
		string? Value(string a_key) => IniValue(a_ini, a_key);
		var notes = new List<string>();
		if (Value("Use-grass-cache") is { } use && (use.Equals("false", StringComparison.OrdinalIgnoreCase) || use == "0")) {
			notes.Add("the game will not read the grass cache this step builds: Use-grass-cache is off in No Grass In Objects' GrassControl.ini - set it to true there");
		}
		if (a_dynDolod && Value("DynDOLOD-Grass-Mode") == "0") {
			notes.Add("grass LOD from DynDOLOD will not line up with the grass in the game: DynDOLOD-Grass-Mode is 0 in No Grass In Objects' GrassControl.ini - set it to the mode DynDOLOD's grass LOD is built for (1 or 2), or leave it when no grass LOD is built");
		}
		return notes;
	}

	// which of the two makes the cache, read in one place (any letter case). A word that is neither is no choice: taken for the
	// game, "FasterNGIO" started a game that builds for hours, and the preview had not said so
	public static bool ByFasterNgio(StepSettings a_s) => By(a_s) == "fasterngio";

	public static bool ByGame(StepSettings a_s) => By(a_s) == "game";

	static string By(StepSettings a_s) => (a_s.Str("by") ?? "fasterngio").Trim().ToLowerInvariant();

	public void Run(RunContext a_ctx, StepSettings a_s)
	{
		if (ByFasterNgio(a_s)) {
			FasterNgio(a_ctx, a_s);
		} else if (ByGame(a_s)) {
			InTheGame(a_ctx, a_s);
		} else {
			throw new StepFailedException($"\"by\" is \"{a_s.Str("by")}\" - it is \"fasterngio\" or \"game\"");
		}
	}

	static string OverwriteGrass(RunContext a_ctx) => Path.Combine(a_ctx.Mo2.OverwriteDir, "grass");

	// FasterNGIO's wrapper, written as UTF-8: its second line makes cmd read the rest that way, so a path with an accent or a
	// non-Latin letter reaches FasterNGIO as it is
	// The exit code is kept first and a line break written before it: FasterNGIO's last line may end without one (a progress line),
	// and the wrapper's own line glued to it would never be read as the end
	// The program and its arguments go into the wrapper's command line as they are: a character there that cmd reads as a command
	// of its own would run something else than FasterNGIO. Refused, never escaped - a setup file can come from anyone
	public static string? WrapperRefuses(string a_exe, string? a_args) =>
		a_exe.IndexOfAny(['&', '|', '<', '>', '^', '"', '\r', '\n']) >= 0
			? "FasterNGIO's program path holds a character that the command line it runs through would read as a command (& | < > ^ \" or a line break) - move FasterNGIO to a folder whose path has none"
			: (a_args ?? "").IndexOfAny(['&', '|', '<', '>', '^', '\r', '\n']) >= 0
				? "FasterNGIO's arguments hold a character that the command line it runs through would read as a command (& | < > ^ or a line break) - take it out of FasterNGIO's arguments (Settings > Advanced)"
				// (one quote too few, and what it prints and its end code go into the argument: the step would read as "did not
				// start")
				: (a_args ?? "").Count(c => c == '"') % 2 == 1
					? "FasterNGIO's arguments hold a quote (\") that is not closed - close it, or take it out of FasterNGIO's arguments (Settings > Advanced)"
					: null;

	// a_dir: the folder the program is started in (null: the one the command file runs in); a_codeFile: a file that gets the end code
	// alone, once the program has ended (what it prints itself can end on any line)
	public static string WrapperText(string a_exe, string a_args, string a_outFile, string? a_dir = null, string? a_codeFile = null) =>
		$"@echo off\r\nchcp 65001 >nul\r\n" + (a_dir == null ? "" : $"cd /d \"{Files.ForCommandFile(a_dir).Replace("%", "%%", StringComparison.Ordinal)}\"\r\n") +
		$"echo started %DATE% %TIME% > \"{a_outFile}\"\r\n\"{Files.ForCommandFile(a_exe).Replace("%", "%%", StringComparison.Ordinal)}\" {a_args} >> \"{a_outFile}\" 2>&1\r\n" +
		$"set TRCODE=%ERRORLEVEL%\r\necho.>> \"{a_outFile}\"\r\necho exit code %TRCODE% >> \"{a_outFile}\"\r\n" +
		(a_codeFile == null ? "" : $">\"{a_codeFile}\" echo %TRCODE%\r\n");

	// What FasterNGIO's window was set to (its settings.ini, learned in "Set up the tools"), as its command line takes it: the
	// command line reads none of the window's file, so each choice is passed as its option. Only values the window itself
	// writes are passed (a hand-edited file cannot slip anything else into the command line); the paths it keeps are left to
	// Mod Organizer, which gives FasterNGIO the profile's game, plugins and output folder
	public static List<string> LearnedArgs(string a_settingsIni)
	{
		var v = new Dictionary<string, string>(StringComparer.Ordinal);
		foreach (var raw in a_settingsIni.Replace("\r", "", StringComparison.Ordinal).Split('\n')) {
			var line = raw.Trim();
			var eq = line.IndexOf('=', StringComparison.Ordinal);
			if (line.Length == 0 || line[0] is ';' or '#' || eq <= 0) {
				continue;
			}
			// the first of a name counts, as FasterNGIO reads it
			v.TryAdd(line[..eq].Trim(), line[(eq + 1)..].Trim());
		}
		var outList = new List<string>();
		string? Get(string a_key) => v.GetValueOrDefault(a_key);
		// (smooth is its default: only the other choice is passed)
		if (Get("placement") == "vanilla") {
			outList.Add("--placement vanilla");
		}
		if (Get("rejection") is "gpu" or "cpu" or "none") {
			outList.Add("--reject " + Get("rejection"));
		}
		if (Get("overwrite") == "1") {
			outList.Add("--overwrite");
		}
		if (Get("empty_cells") == "write") {
			outList.Add("--write-empty-cells");
		} else if (Get("empty_cells") == "skip") {
			outList.Add("--skip-empty-cells");
		}
		if (Get("cap_quadrant_blades") == "0") {
			outList.Add("--no-blade-cap");
		}
		if (Get("render_geometry") == "1") {
			outList.Add("--render-geometry");
		}
		if (Get("seasons") is "on" or "off") {
			outList.Add("--seasons " + Get("seasons"));
		}
		// "all", or the form ids the window's list was narrowed to (hex, as it writes them); an empty list is no choice
		if (Get("world") is { } world) {
			var ids = world.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
			if (world == "all") {
				outList.Add("--world all");
			} else if (ids.Length > 0 && ids.All(i => i.Length <= 8 && i.All(Uri.IsHexDigit))) {
				outList.Add("--world " + string.Join(",", ids.Select(i => "0x" + i)));
			}
		}
		return outList;
	}

	// the command line a run gives FasterNGIO: the window's learned choices, then the step's arguments. An option with a value
	// typed on the step (--world, --reject, --placement, --seasons) stands over the window's, since FasterNGIO takes the later
	// one; a switch the window turned on (--overwrite, --render-geometry, ...) has no "off" form and is changed in the window
	// (Set up again). "--world all" when neither names the worlds
	public static string Args(string? a_learnedIni, string? a_stepArgs)
	{
		var learned = a_learnedIni == null ? [] : LearnedArgs(a_learnedIni);
		var own = a_stepArgs ?? (learned.Any(a => a.StartsWith("--world ", StringComparison.Ordinal)) ? "" : "--world all");
		return string.Join(" ", learned.Append(own).Where(a => a.Trim() != ""));
	}

	// Mod Organizer tells FasterNGIO the game, its plugin list and where to write; started without one it has to be told (its
	// CommandLine.cpp ends with "--data is required"). First in the line, so the same option typed on the step counts in its place
	static string Places(Mo2Instance a_mo2) => a_mo2.Vortex is not { } vortex ? "" :
		$"--data \"{Path.Combine(a_mo2.GameDir, "Data")}\" --plugins \"{vortex.PluginsTxt}\" --out \"{Path.Combine(a_mo2.OverwriteDir, "Grass")}\" ";

	// the learned settings.ini of FasterNGIO's window for this setup, as text (null: not set up)
	static string? LearnedIni(RunContext a_ctx, string a_step)
	{
		if (ToolSettings.Load(a_ctx.Setup, a_step) is not { } l) {
			return null;
		}
		var f = l.Files.FirstOrDefault(f => Path.GetFileName(f.Live).Equals("settings.ini", StringComparison.OrdinalIgnoreCase) && Files.IsUnder(f.Live, ToolSettings.FasterNgioSettingsDir));
		var stored = f == null ? null : Path.Combine(ToolSettings.Folder(a_ctx.Setup, a_step), f.Stored);
		return stored != null && File.Exists(stored) ? Files.ReadSharedText(stored) : null;
	}

	// the exit code the wrapper wrote as its own LAST line (null: it has not ended). The words "exit code" in a line of
	// FasterNGIO's own - it reports its child processes - are not the end: read as the end, they would close a FasterNGIO still at
	// work
	public static string? WrapperExit(string a_output) =>
		Regex.Match(a_output, @"^exit code (-?\d+)\s*\z", RegexOptions.Multiline) is { Success: true } m ? m.Groups[1].Value : null;

	// The folder of the small command file Mod Organizer starts FasterNGIO through. No space and no quote in its path: Mod
	// Organizer passes it through cmd /c (the user's temp folder holds the user name, which often has a space - ProgramData does
	// not). And this user's own: what is started from it is never another user's to change
	public static string WrapperFolder()
	{
		var root = Brand.WorkRoot;
		var work = Path.Combine(root, "fasterngio");
		if (work.IndexOfAny([' ', '"', '&', '^']) >= 0) {
			throw new StepFailedException("FasterNGIO's wrapper needs a folder path without spaces - this PC's ProgramData has one: " + work);
		}
		Directory.CreateDirectory(work);
		return !Files.IsSomeoneElses(root) && !Files.IsSomeoneElses(work) ? work :
			throw new StepFailedException($"the folder FasterNGIO is started from ({work}) belongs to another user of this PC, who could change what runs - remove that folder, then run again");
	}

	// The command file of one start of FasterNGIO and the file it writes, under names no other start has: what an earlier one left, or
	// still writes, is never read as this one's. What earlier ones left goes, and one of them that was not run yet starts nothing
	public static (string Command, string Written) StartFiles(string a_what)
	{
		var work = WrapperFolder();
		foreach (var left in Directory.GetFiles(work, a_what + "*")) {
			Files.TryDelete(left);
		}
		var id = Guid.NewGuid().ToString("N")[..12];
		return (Path.Combine(work, $"{a_what}-{id}.cmd"), Path.Combine(work, $"{a_what}-{id}.txt"));
	}

	// how much of the wrapper's output a look reads: its last lines, the wrapper's own last line among them
	const int OutputEnd = 64 * 1024;

	// how long a minute of the wait below is (the offline tests shorten it)
	public static TimeSpan Minute { get; set; } = TimeSpan.FromMinutes(1);

	// FasterNGIO at work, followed by what its wrapper writes: until the wrapper's own last line, or a failure - it was never
	// started, it wrote nothing for the setup's minutes, or the step's time is up
	public static void WaitForWrapper(RunContext a_ctx, StepSettings a_s, string a_outFile, bool a_started)
	{
		var stall = Math.Max(a_ctx.Setup.IdleMinutes, a_s.Int("stall_min", 10));
		var limit = a_s.Deadline(30).TotalMinutes;
		var sw = AwakeClock.Begin();
		var last = AwakeClock.Begin();
		var size = -1L;
		while (true) {
			a_ctx.Cancel.ThrowIfCancellationRequested();
			a_ctx.Pause(Minute / 30);
			// asked by its length, and only its end read when that is new: everything FasterNGIO has said so far was read whole
			// at every look
			var written = new FileInfo(a_outFile);
			var length = written.Exists ? written.Length : -1;
			// the wrapper's first line writes the file: with no FasterNGIO seen and no file, Mod Organizer never started it - said
			// now, not as "wrote nothing for 10 minutes"
			if (!a_started && length < 0 && sw.Elapsed > Minute / 3) {
				throw new StepFailedException("Mod Organizer did not start FasterNGIO (its wrapper never ran) - look at Mod Organizer for a box it shows, then run again");
			}
			if (length != size) {
				size = length;
				last.Restart();
				var end = length > 0 ? Files.ReadSharedTailText(a_outFile, OutputEnd) : "";
				if (WrapperExit(end) != null) {
					return;
				}
				var lastLine = end.TrimEnd().Split('\n').LastOrDefault()?.Trim() ?? "";
				if (lastLine != "") {
					a_ctx.Activity("grass", lastLine.Length > 140 ? lastLine[..140] : lastLine);
				}
			}
			if (last.Elapsed > Minute * stall) {
				throw new StepFailedException($"FasterNGIO wrote nothing for {stall} minutes");
			}
			if (sw.Elapsed > Minute * limit) {
				throw new StepFailedException($"FasterNGIO passed its {limit:0} minute limit");
			}
		}
	}

	void FasterNgio(RunContext a_ctx, StepSettings a_s)
	{
		var exe = a_s.Req("fasterngio_exe");
		var mod = a_s.OutputMod!;
		var ow = OverwriteGrass(a_ctx);
		if (Directory.Exists(ow) && Directory.EnumerateFileSystemEntries(ow).Any()) {
			StepKit.ParkDir(a_ctx, ow, "overwrite grass (before)", Key);
		}
		var (cmd, outFile) = StartFiles("run");
		if (WrapperRefuses(exe, a_s.Str("fasterngio_args")) is { } refused) {
			throw new StepFailedException(refused);
		}
		var learnedIni = LearnedIni(a_ctx, Key);
		var args = (Places(a_ctx.Mo2) + Args(learnedIni, a_s.Str("fasterngio_args"))).Replace("%", "%%", StringComparison.Ordinal);
		if (learnedIni != null) {
			a_ctx.Log.Detail("FasterNGIO runs with the settings set up in its window: " + args);
		}
		Files.WriteAtomic(cmd, WrapperText(exe, args, outFile), new System.Text.UTF8Encoding(false));
		var image = Path.GetFileName(exe);
		using (new Toggle(a_ctx, a_s.List("enable_during"), [mod, .. a_s.List("disable_during")], "the grass cache", a_ctx.Cancel)) {
			var sw = AwakeClock.Begin();
			try {
				var start = Quiet.For(cmd, a_ctx.Mo2);
				var started = a_ctx.Control.RunInside(start.Program, start.Args, image, a_ctx.Cancel,
					() => new FileInfo(outFile) is { Exists: true, Length: > 0 } && WrapperExit(Files.ReadSharedTailText(outFile, OutputEnd)) != null);
				a_ctx.Activity(Key, Doings.GrassByTool);
				WaitForWrapper(a_ctx, a_s, outFile, started != null);
			} finally {
				// (the command file first: one that has not come to its program yet starts nothing)
				Files.TryDelete(cmd);
				// a stop or a stall: the run's own FasterNGIO ended by its PID
				StepKit.CloseTool(a_ctx, image);
				StepKit.CloseTool(a_ctx, "cmd.exe");
				AddOnStep.KeepOutput(a_ctx, outFile, "FasterNGIO");
			}
			var body = File.Exists(outFile) ? Files.ReadSharedText(outFile) : "";
			var lines = body.TrimEnd().Split('\n');
			foreach (var ln in lines.Where(l => l.Contains("warning", StringComparison.OrdinalIgnoreCase) || l.Contains("error", StringComparison.OrdinalIgnoreCase)).Take(8).Concat(lines.TakeLast(3))) {
				a_ctx.Log.Detail("| " + ln.TrimEnd());
			}
			var code = WrapperExit(body);
			if (code != "0") {
				throw new StepFailedException($"FasterNGIO ended with exit code {(int.TryParse(code, out var number) ? Procs.CodeWords(number) : code)}");
			}
			var n = Files.CountFiles(ow);
			a_ctx.Log.Detail($"FasterNGIO done in {sw.Elapsed.TotalSeconds:0} s: {n} grass file(s)");
			if (n < a_s.Int("min_files", 100)) {
				throw new StepFailedException($"the grass cache looks empty ({n} files)");
			}
			StepKit.ParkMod(a_ctx, Key, mod);
			Files.MoveContents(ow, Path.Combine(a_ctx.Mo2.ModDir(mod), "grass"));
			Files.DeleteDir(ow);
		}
		a_ctx.SetAfter(mod);
	}

	// the old route: NGIO's PrecacheGrass.txt in the game folder, the game started until the cache is complete; a crash is resumed
	// by starting again. The limits: a first start that dies within 5 minutes is a broken setup; after that short
	// crashes are normal, but more than 15 restarts, or 3 in a row that add no grass file, stop the step - and so does the
	// step's own time limit (the time Faster Archives' window stands open is not counted).
	void InTheGame(RunContext a_ctx, StepSettings a_s)
	{
		var mod = a_s.OutputMod!;
		var off = a_ctx.Profile.Dependents([mod]).Keys.Concat(a_s.List("disable_during")).Append(mod).ToList();
		var flag = Path.Combine(a_ctx.Mo2.GameDir, "PrecacheGrass.txt");
		// (asked again: a mod can be ticked after the check)
		if ((GameBuildsNone(a_ctx.Profile) ?? WouldDelete(a_ctx.Mo2, a_ctx.Profile.States(), off, a_s.List("enable_during"))) is { } refused) {
			throw new StepFailedException(refused);
		}
		var ow = OverwriteGrass(a_ctx);
		if (Directory.Exists(ow) && Directory.EnumerateFileSystemEntries(ow).Any()) {
			StepKit.ParkDir(a_ctx, ow, "overwrite grass (before)", Key);
		}
		using (new Toggle(a_ctx, a_s.List("enable_during"), off, "the grass cache", a_ctx.Cancel)) {
			// the flag in the game folder is in the run record first: a crash leaves no game that precaches at every start
			StepKit.KeepFile(a_ctx, flag);
			File.WriteAllText(flag, "");
			var launches = 0;
			var idle = 0;
			var offers = 0;
			// (this start's game stood still and was ended here: no crash)
			var stuck = false;
			var whole = AwakeClock.Begin();
			try {
				while (File.Exists(flag)) {
					a_ctx.Cancel.ThrowIfCancellationRequested();
					// (how many starts are too many is one setting, max_restarts, judged after each start that crashed)
					++launches;
					var have = a_ctx.Mo2.CountWritten("Grass");
					a_ctx.Activity(Key, Reasons.Of(Doings.GrassByGame, launches, have));
					InGame.NoGameRunning(a_ctx);
					var sw = AwakeClock.Begin();
					var launched = DateTime.Now;
					a_ctx.GameLaunched = launched;
					GameStart.Prepare(a_ctx);
					using var g = Mo2Control.Open(a_ctx.Control.LaunchGame(InGame.Launcher(a_s), InGame.FreshGamePid(), a_ctx.Cancel), "the game");
					var lastN = -1;
					var still = AwakeClock.Begin();
					stuck = false;
					while (!g.HasExited) {
						a_ctx.Cancel.ThrowIfCancellationRequested();
						var n = a_ctx.Mo2.CountWritten("Grass");
						if (n != lastN) {
							lastN = n;
							still.Restart();
						}
						if (!File.Exists(flag) && still.Elapsed > TimeSpan.FromMinutes(1)) {
							Procs.End(g);
							break;
						}
						if (File.Exists(flag) && still.Elapsed > TimeSpan.FromMinutes(Math.Max(1, a_s.Int("stuck_min", 20)))) {
							a_ctx.Log.Detail($"no new grass file for {still.Elapsed.TotalMinutes:0} minutes - the game is stuck, starting it again");
							stuck = true;
							Procs.End(g);
							break;
						}
						if (whole.Elapsed > a_s.Deadline(360)) {
							throw new StepFailedException($"the grass cache passed its {a_s.Deadline(360).TotalMinutes:0} minute limit");
						}
						a_ctx.Pause(TimeSpan.FromSeconds(10));
					}
					if (a_ctx.BlockedBy is { } box) {
						throw new StepFailedException(box);
					}
					// Faster Archives closed the game for its offer: no crash, and not one of the cache's own starts
					if (File.Exists(flag) && FasterArchives.Offered(InGame.LogFolders(a_ctx.Setup, a_ctx.Mo2), launched, a_ctx.Control.Started)) {
						whole.Stop();
						FasterArchives.Wait(a_ctx, Key, a_s, ++offers, launched);
						whole.Start();
						--launches;
						continue;
					}
					if (File.Exists(flag)) {
						if (!stuck && launches == 1 && sw.Elapsed < TimeSpan.FromMinutes(a_s.Int("first_start_min", 5))) {
							throw new StepFailedException($"the first start crashed after {sw.Elapsed.TotalMinutes:0.0} minutes - the game or one of its mods is broken, this is not a normal grass-cache crash" +
								InGame.CrashNote(InGame.LogFolders(a_ctx.Setup, a_ctx.Mo2), [.. a_ctx.Mo2.ToolWrites("")], a_ctx.GameLaunched ?? a_ctx.Journal.Started));
						}
						idle = a_ctx.Mo2.CountWritten("Grass") <= have ? idle + 1 : 0;
						if (launches - 1 >= a_s.Int("max_restarts", 15)) {
							throw new StepFailedException($"the game was started {launches} times and the grass cache is still not whole - more starts than is normal");
						}
						// (none allowed means the first one that adds nothing stops the step - never a restart that added files)
						if (idle >= Math.Max(1, a_s.Int("max_idle_restarts", 3))) {
							throw new StepFailedException($"{idle} restarts in a row built no new grass file - the cache is stuck");
						}
					}
					a_ctx.Pause(TimeSpan.FromSeconds(5));
				}
			} finally {
				StepKit.PutFilesBack(a_ctx, flag);
				InGame.CloseGame(a_ctx);
			}
			var total = a_ctx.Mo2.CountWritten("Grass");
			if (total < a_s.Int("min_files", 100)) {
				throw new StepFailedException($"the grass cache looks empty ({total} files)");
			}
			StepKit.ParkMod(a_ctx, Key, mod);
			Files.MoveContents(ow, Path.Combine(a_ctx.Mo2.ModDir(mod), "grass"));
			Files.DeleteDir(ow);
		}
		a_ctx.SetAfter(mod);
	}
}

// The shader caches: the game sits at its main menu while the shader mod compiles every shader into Data\ShaderCache (=
// overwrite), then the cache moves into that shader mod's own cache mod. A setup lists `caches` (one per shader mod: its
// mod, its output mod, an optional settings mod). The cache the profile itself runs is built first, with every ticked shader
// mod on as the game loads them; a shader mod that is switched off gets one only when the setup asks (Plan). A cache is rebuilt
// only when what it is built from changed since it was made (Fingerprint: the shader mod, the shader files, the features
// switched off at the game's start, the game's version) - the setup's "shaderRebuild".
public sealed class ShaderStep : IStep
{
	public string Key => "shaders";

	public sealed record Cache(string ShaderMod, string OutputMod, string? SettingsMod);

	internal static List<Cache> Caches(StepSettings a_s)
	{
		var list = (a_s.Raw["caches"] as JsonArray)?.OfType<JsonObject>()
			.Select(o => new Cache(Setup.Str(o, "shader_mod") ?? "", Setup.Str(o, "output_mod") ?? "", Setup.Str(o, "settings_mod"))).Where(c => c.ShaderMod != "" && c.OutputMod != "").ToList() ?? [];
		if (list.Count == 0 && a_s.Str("shader_mod") is { } sm && a_s.OutputMod is { } om) {
			list.Add(new Cache(sm, om, a_s.Str("settings_mod")));
		}
		return list;
	}

	// would a run build any cache of these in this profile: a shader mod there (one switched off only when the setup asks) whose
	// cache is not current, or any at all when the setup always rebuilds them. What cannot be read counts as one to build
	static bool Builds(CheckContext a_c, StepSettings a_s, IReadOnlyList<Cache> a_caches)
	{
		var states = a_c.States.Count > 0 ? a_c.States : a_c.Profile.States();
		var builds = Plan(a_caches, states, a_c.Profile.ModOrder(), a_s.Bool("build_for_off", false), [], []).Builds;
		try {
			return a_c.Setup.ShaderRebuild switch {
				ShaderRebuild.Never => false,
				ShaderRebuild.Always => builds.Count > 0,
				_ => builds.Any(b => WhyStale(a_c.Mo2, b.Cache, a_c.Profile, Theirs(a_caches, b), b.Layers) != null),
			};
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			return true;
		}
	}

	// the other caches' mods, left out of this one's fingerprint; its layers are part of it
	static List<string> Theirs(IReadOnlyList<Cache> a_all, Build a_b) => [.. OtherCacheMods(a_all, a_b.Cache).Except(a_b.Layers, StringComparer.OrdinalIgnoreCase)];

	public IEnumerable<Issue> Check(CheckContext a_c, StepSettings a_s)
	{
		var caches = Caches(a_s);
		if (caches.Count == 0) {
			yield return new Issue(Key, true, "no shader cache is set (each needs its shader mod and its output mod)");
		}
		// (only a cache that is built starts the game; the caches are read only when there is something to say about its starter)
		var starter = InGame.CheckLauncher(a_c, Key, a_s).ToList();
		if (starter.Count > 0 && caches.Count > 0 && Builds(a_c, a_s, caches)) {
			foreach (var i in starter) yield return i;
		}
		// Which listed shader mods are in the profile, ticked or not, is never a finding: players name their shader mods their own
		// way and use shader plugins this program does not know, so a cache that is not built is only said in the run's log
		// (`Plan`'s notes)
		if (a_s.Str("on_crash") is { Length: > 0 } how && how.Trim().ToLowerInvariant() is not ("ask" or "restart" or "stop")) {
			yield return new Issue(Key, true, $"\"on_crash\" is \"{how}\" - it is \"ask\", \"restart\" or \"stop\"");
		}
	}

	// what the cache is built from: the shader mod (its DLLs, meta.ini, settings), its settings mod and - with the profile - every
	// shader file a ticked mod ships (a Community Shaders feature can be its own mod) and the game's version. Nothing a generator
	// writes (plugins, meshes, textures, LOD, grass, animations) is in it: those never make the cache stale
	public static readonly string[] ShaderFileKinds = [".hlsl", ".hlsli", ".ini", ".json", ".fx", ".fxh", ".csh", ".vsh", ".psh"];

	// the part of a Community Shaders settings file that names the features left out when the game starts: a feature switched
	// there changes which shaders exist at all
	public const string BootKey = "Disable at Boot";

	// a_otherCaches: the mods of the setup's OTHER caches (shader, output and settings mod) - left out, so switching the tick
	// between two shader mods or updating one never makes the other's cache stale
	// a_layers: the other ticked shader mods this cache is built together with - part of it, hashed with it (none = the
	// fingerprint a cache had before layers were known, so an older stamp still reads)
	// a_winners: false = the fingerprint as it was before it knew which mod wins a shader file two mods ship (an older stamp)
	// a_bootOnly: false = the fingerprint as it was while a settings file counted with every value in it (an older stamp)
	// a_metaVersion: false = the fingerprint as it was while the shader mod's meta.ini counted whole (an older stamp). Mod
	// Organizer writes its update checks into that file (lastNexusQuery, lastNexusUpdate, endorsed): counted whole, a check
	// for updates made the next run compile the whole cache again
	public static string Fingerprint(Mo2Instance a_mo2, Cache a_c, Profile? a_profile = null, IReadOnlyCollection<string>? a_otherCaches = null,
		IReadOnlyCollection<string>? a_layers = null, bool a_winners = true, bool a_bootOnly = true, bool a_metaVersion = true)
	{
		using var sha = SHA256.Create();
		void Add(string a_file)
		{
			if (!File.Exists(a_file)) {
				return;
			}
			var name = System.Text.Encoding.UTF8.GetBytes(Path.GetFileName(a_file).ToLowerInvariant());
			sha.TransformBlock(name, 0, name.Length, null, 0);
			var data = File.ReadAllBytes(a_file);
			sha.TransformBlock(data, 0, data.Length, null, 0);
		}
		// A settings file counts by the one part of it that says what is built: the features it switches off at the game's start
		// (BootKey). Its other values are not part of the cache, and the game rewrites some of them by itself at a start: counted,
		// the file would never match and every run build the whole cache again, twenty minutes for nothing. What the shader mod
		// itself decides to compile again at a start, the run waits for before it loads a save (InGame.WaitCompile) and says in its
		// notes.
		void AddSettings(string a_file)
		{
			if (!a_bootOnly) {
				Add(a_file);
				return;
			}
			if (!File.Exists(a_file)) {
				return;
			}
			string boot;
			try {
				// (a file saved with a byte order mark reads all the same)
				var text = Files.ReadShared(a_file).AsSpan();
				if (text.StartsWith<byte>([0xEF, 0xBB, 0xBF])) {
					text = text[3..];
				}
				boot = JsonNode.Parse(text, null, JsonRead.ByHand)
					is JsonObject o && o[BootKey] is JsonObject off
					? string.Join("|", off.Select(kv => kv.Key + "=" + (kv.Value?.ToJsonString() ?? "null")).Order(StringComparer.Ordinal))
					: "";
			} catch (Exception e) when (e is System.Text.Json.JsonException or ArgumentException) {
				// a file that does not read as settings (no JSON, or a name twice in one object) counts whole, as before
				Add(a_file);
				return;
			}
			var line = System.Text.Encoding.UTF8.GetBytes(Path.GetFileName(a_file).ToLowerInvariant() + "|boot|" + boot);
			sha.TransformBlock(line, 0, line.Length, null, 0);
		}
		// Mod Organizer's record of the mod by what says which version is installed: its version, its download's file name, its
		// Nexus number and file. What Mod Organizer itself writes into it later (update checks, an endorsement, notes) is no part
		// of what the cache is built from
		void AddMeta(string a_file)
		{
			if (!File.Exists(a_file)) {
				return;
			}
			var keep = Files.ReadSharedText(a_file).Split('\n').Select(l => l.Trim())
				.Where(l => l.StartsWith("version=", StringComparison.OrdinalIgnoreCase) || l.StartsWith("installationFile=", StringComparison.OrdinalIgnoreCase) ||
					l.StartsWith("modid=", StringComparison.OrdinalIgnoreCase) || l.Contains("\\fileid=", StringComparison.OrdinalIgnoreCase));
			var line = System.Text.Encoding.UTF8.GetBytes("meta.ini|version|" + string.Join("|", keep));
			sha.TransformBlock(line, 0, line.Length, null, 0);
		}
		// each shader file by the mods that ship it: where two do, which one wins is part of what the cache is built from
		var shippedBy = new Dictionary<string, List<string>>(StringComparer.Ordinal);
		void AddShaders(string a_mod)
		{
			var shaders = Path.Combine(a_mo2.ModDir(a_mod), "Shaders");
			if (!Directory.Exists(shaders)) {
				return;
			}
			foreach (var f in Directory.EnumerateFiles(shaders, "*", SearchOption.AllDirectories)
				         .Where(f => ShaderFileKinds.Contains(Path.GetExtension(f).ToLowerInvariant())).Order(StringComparer.OrdinalIgnoreCase)) {
				var file = Path.GetRelativePath(shaders, f).ToLowerInvariant();
				if (!shippedBy.TryGetValue(file, out var by)) {
					shippedBy[file] = by = [];
				}
				if (!by.Contains(a_mod, StringComparer.OrdinalIgnoreCase)) {
					by.Add(a_mod);
				}
				var rel = System.Text.Encoding.UTF8.GetBytes(a_mod + "|" + Path.GetRelativePath(shaders, f).ToLowerInvariant());
				sha.TransformBlock(rel, 0, rel.Length, null, 0);
				var data = File.ReadAllBytes(f);
				sha.TransformBlock(data, 0, data.Length, null, 0);
			}
		}
		var dir = a_mo2.ModDir(a_c.ShaderMod);
		if (Directory.Exists(dir)) {
			foreach (var f in Directory.EnumerateFiles(dir, "*.dll", SearchOption.AllDirectories).Order(StringComparer.OrdinalIgnoreCase)) {
				Add(f);
			}
			if (a_metaVersion) {
				AddMeta(Path.Combine(dir, "meta.ini"));
			} else {
				Add(Path.Combine(dir, "meta.ini"));
			}
			foreach (var f in Directory.EnumerateFiles(dir, "Settings*.json", SearchOption.AllDirectories).Order(StringComparer.OrdinalIgnoreCase)) {
				AddSettings(f);
			}
		}
		if (a_c.SettingsMod != null && Directory.Exists(a_mo2.ModDir(a_c.SettingsMod))) {
			foreach (var f in Directory.EnumerateFiles(a_mo2.ModDir(a_c.SettingsMod), "Settings*.json", SearchOption.AllDirectories).Order(StringComparer.OrdinalIgnoreCase)) {
				AddSettings(f);
			}
		}
		var layers = (a_layers ?? []).Where(l => !l.Equals(a_c.ShaderMod, StringComparison.OrdinalIgnoreCase) && !l.Equals(a_c.SettingsMod, StringComparison.OrdinalIgnoreCase))
			.Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase).ToList();
		foreach (var layer in layers.Where(l => Directory.Exists(a_mo2.ModDir(l)))) {
			var name = System.Text.Encoding.UTF8.GetBytes("layer " + layer.ToLowerInvariant());
			sha.TransformBlock(name, 0, name.Length, null, 0);
			foreach (var f in Directory.EnumerateFiles(a_mo2.ModDir(layer), "*.dll", SearchOption.AllDirectories)
				         .Concat(Directory.EnumerateFiles(a_mo2.ModDir(layer), "Settings*.json", SearchOption.AllDirectories)).Order(StringComparer.OrdinalIgnoreCase)) {
				if (f.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) {
					AddSettings(f);
				} else {
					Add(f);
				}
			}
			if (a_metaVersion) {
				AddMeta(Path.Combine(a_mo2.ModDir(layer), "meta.ini"));
			} else {
				Add(Path.Combine(a_mo2.ModDir(layer), "meta.ini"));
			}
			AddShaders(layer);
		}
		if (a_profile != null) {
			// the cache's own shader mod and settings mod count ticked or not: the compile ticks both, whatever the player has ticked
			AddShaders(a_c.ShaderMod);
			if (a_c.SettingsMod != null) {
				AddShaders(a_c.SettingsMod);
			}
			var skip = new HashSet<string>(a_otherCaches ?? [], StringComparer.OrdinalIgnoreCase) { a_c.ShaderMod, a_c.OutputMod };
			if (a_c.SettingsMod != null) {
				skip.Add(a_c.SettingsMod);
			}
			skip.UnionWith(layers);
			foreach (var mod in a_profile.States().Where(kv => kv.Value == '+' && !skip.Contains(kv.Key))
				         .Select(kv => kv.Key).Order(StringComparer.OrdinalIgnoreCase)) {
				AddShaders(mod);
			}
			// Two mods that ship the same shader file: the game reads the winner's, so a change of the mod order that changes
			// the winner changes what the cache is built from. Only such files are added - an order that changes no winner
			// leaves the fingerprint as it was, and so does a profile where no two mods share a shader file
			var shared = shippedBy.Where(s => s.Value.Count > 1).OrderBy(s => s.Key, StringComparer.Ordinal).ToList();
			if (a_winners && shared.Count > 0) {
				var place = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
				foreach (var m in a_profile.ModOrder()) {
					place.TryAdd(m, place.Count);
				}
				foreach (var (file, by) in shared) {
					var winner = by.OrderBy(m => place.GetValueOrDefault(m, int.MaxValue)).ThenBy(m => m, StringComparer.OrdinalIgnoreCase).First();
					var line = System.Text.Encoding.UTF8.GetBytes("wins|" + file + "|" + winner.ToLowerInvariant());
					sha.TransformBlock(line, 0, line.Length, null, 0);
				}
			}
			var exe = Path.Combine(a_mo2.GameDir, "SkyrimSE.exe");
			if (File.Exists(exe)) {
				var v = System.Text.Encoding.UTF8.GetBytes("game " + System.Diagnostics.FileVersionInfo.GetVersionInfo(exe).FileVersion);
				sha.TransformBlock(v, 0, v.Length, null, 0);
			}
		}
		sha.TransformFinalBlock([], 0, 0);
		return Convert.ToHexString(sha.Hash!);
	}

	static string StampFile(Mo2Instance a_mo2, Cache a_c, string a_brand = Brand.Name) => Path.Combine(a_mo2.ModDir(a_c.OutputMod), a_brand + " cache.json");

	// the newest stamp under any name the program had (an older copy may have rebuilt the cache after this one did)
	static string ReadStampFile(Mo2Instance a_mo2, Cache a_c) =>
		Brand.AllNames.Select(b => StampFile(a_mo2, a_c, b)).Where(File.Exists).OrderByDescending(File.GetLastWriteTimeUtc)
			.FirstOrDefault() ?? StampFile(a_mo2, a_c);

	public static bool UpToDate(Mo2Instance a_mo2, Cache a_c, Profile? a_profile = null, IReadOnlyCollection<string>? a_otherCaches = null,
		IReadOnlyCollection<string>? a_layers = null) => WhyStale(a_mo2, a_c, a_profile, a_otherCaches, a_layers) == null;

	// why the cache is built again (null: it is current) - said in the run's log, so a rebuild is never a riddle
	public static string? WhyStale(Mo2Instance a_mo2, Cache a_c, Profile? a_profile = null, IReadOnlyCollection<string>? a_otherCaches = null,
		IReadOnlyCollection<string>? a_layers = null)
	{
		var stamp = ReadStampFile(a_mo2, a_c);
		if (!File.Exists(stamp)) {
			return "it has no record of a build by this program";
		}
		try {
			var o = JsonNode.Parse(Files.ReadSharedText(stamp), documentOptions: JsonRead.Plain) as JsonObject;
			// The cache must still hold what it held when it was stamped (nearly all of it), judged by its own count. Judged by a
			// fixed number, a small shader mod's cache that the step has accepted with fewer would read as out of date at every
			// run. A stamp from before the count was kept is held to the old 50
			var stamped = o?["files"] is JsonValue fv && fv.TryGetValue<int>(out var count) ? count : 50;
			var cache = Path.Combine(a_mo2.ModDir(a_c.OutputMod), "ShaderCache");
			var holds = o?["counts"]?.ToString() == StampCounts ? CountShaders(cache) : Files.CountFiles(cache);
			if (holds < Math.Max(1, stamped * 9 / 10)) {
				return $"it holds {holds} shader(s), and held {stamped} when it was built";
			}
			// a cache that ended by quiet (the log never said it was done) is built again
			if (o?["verified"]?.GetValue<bool>() == false) {
				return "its last build ended without the shader mod saying it was done";
			}
			// A stamp from before the fingerprint knew which mod wins a shared shader file ("winners"), or from while a settings
			// file counted with every value in it (no "settings"), is read by the fingerprint it was written with: the cache it
			// stands for is still that cache, and read the new way every such cache would be built again for nothing. The next
			// build stamps it the new way
			var winners = o?["winners"] is JsonValue wv && wv.TryGetValue<bool>(out var w) && w;
			var bootOnly = o?["settings"]?.ToString() == StampSettings;
			var metaVersion = o?["meta"]?.ToString() == StampMeta;
			return o?["fingerprint"]?.ToString() == Fingerprint(a_mo2, a_c, a_profile, a_otherCaches, a_layers, winners, bootOnly, metaVersion) ? null :
				"what it is built from changed since its build: the shader mod or its version, a shader file of a ticked mod, " +
				(bootOnly ? "the features switched off at the game's start" : "a settings file of the shader mod") + ", or the game's version";
		} catch (Exception e) when (e is System.Text.Json.JsonException or InvalidOperationException or FormatException) {
			return "its record of the last build does not read";
		}
	}

	// The shaders in a cache. Community Shaders keeps a store of what it has compiled beside them from 2.1 on
	// (ShaderCache\ContentStore), which it trims, and which can be cleared or switched off in its menu: counted too, each shader
	// would stand there twice, and a cache whose store has gone be half a cache, and built again (its source: ShaderContentStore.h)
	public static int CountShaders(string a_cache) => Math.Max(0, Files.CountFiles(a_cache) - Files.CountFiles(Path.Combine(a_cache, "ContentStore")));

	// the same of the cache the game is writing (with Vortex a part of it can stand in Data itself)
	static int ShadersWritten(Mo2Instance a_mo2) => Math.Max(0, a_mo2.CountWritten("ShaderCache") - a_mo2.CountWritten(@"ShaderCache\ContentStore"));

	// how a stamp says that its count is of the shaders alone (one without it counted every file)
	const string StampCounts = "shaders";

	// how a stamp says its fingerprint takes a settings file by its boot part only
	const string StampSettings = "boot";

	// how a stamp says its fingerprint takes the shader mod's meta.ini by what names the installed version only
	const string StampMeta = "version";

	// one cache to build: its switches for the compile, the other ticked shader mods it is built together with (Layers), and
	// whether it is the cache the profile itself runs
	public sealed record Build(Cache Cache, List<string> On, List<string> Off, List<string> Layers, bool Runs);

	// What a run builds, in order. The profile's own shader setup first: every TICKED shader mod together, as the game loads
	// them, into the cache of the one that wins (the first in modlist.txt = the lowest in Mod Organizer's left pane). A shader
	// mod that is switched off gets its cache only when the setup asks ("build_for_off"), after that one, alone. (A run once
	// built the cache of a shader mod the profile does not run first, then tried a ticked layer without the shader mod under
	// it.)
	public static (List<Build> Builds, List<string> Notes) Plan(IReadOnlyList<Cache> a_all, IReadOnlyDictionary<string, char> a_states, IReadOnlyList<string> a_order,
		bool a_buildForOff, IReadOnlyList<string> a_enable, IReadOnlyList<string> a_disable)
	{
		var builds = new List<Build>();
		var notes = new List<string>();
		var have = a_all.Where(c => a_states.ContainsKey(c.ShaderMod)).ToList();
		foreach (var c in a_all.Except(have)) {
			notes.Add($"({c.ShaderMod} is not in this profile - its cache is not built)");
		}
		int Place(Cache a_c)
		{
			var i = a_order.ToList().FindIndex(m => m.Equals(a_c.ShaderMod, StringComparison.OrdinalIgnoreCase));
			return i < 0 ? int.MaxValue : i;
		}
		static IEnumerable<string> ModsOf(IEnumerable<Cache> a_caches) => a_caches.SelectMany(c => new[] { c.ShaderMod, c.SettingsMod }).OfType<string>();
		var outputs = have.Select(c => c.OutputMod).ToList();
		var ticked = have.Where(c => a_states[c.ShaderMod] == '+').OrderBy(Place).ToList();
		var off = have.Except(ticked).ToList();
		if (ticked.Count > 0) {
			var winner = ticked[0];
			var layers = ModsOf(ticked.Skip(1)).ToList();
			if (ticked.Count > 1) {
				notes.Add($"{string.Join(" and ", ticked.Select(c => c.ShaderMod))} are ticked together: one cache for them as the profile runs them ({winner.ShaderMod} wins) -> {winner.OutputMod}");
			}
			builds.Add(new Build(winner, [.. ModsOf(ticked), .. a_enable], [.. ModsOf(off), .. outputs, .. a_disable], layers, true));
		} else if (have.Count > 0) {
			notes.Add("none of the shader mods this step lists is ticked in this profile - no cache is built for it");
		}
		foreach (var c in off) {
			if (a_buildForOff) {
				builds.Add(new Build(c, [.. ModsOf([c]), .. a_enable], [.. ModsOf(have.Where(o => o != c)), .. outputs, .. a_disable], [], false));
			} else {
				notes.Add($"({c.ShaderMod} is switched off in this profile - its cache is not built; to have it too, switch on \"Also build the cache of a shader mod that is switched off\" in Settings > Steps)");
			}
		}
		return (builds, notes);
	}

	public void Run(RunContext a_ctx, StepSettings a_s)
	{
		var st = a_ctx.Profile.States();
		var all = Caches(a_s);
		var (builds, notes) = Plan(all, st, a_ctx.Profile.ModOrder(), a_s.Bool("build_for_off", false), a_s.List("enable_during"), a_s.List("disable_during"));
		foreach (var n in notes) {
			a_ctx.Log.Detail(n);
		}
		var mode = a_ctx.Setup.ShaderRebuild;
		var built = 0;
		foreach (var b in builds) {
			// a Stop pressed while the last cache was put back never starts the next one
			a_ctx.Cancel.ThrowIfCancellationRequested();
			var c = b.Cache;
			if (mode == ShaderRebuild.Never) {
				a_ctx.Log.Detail($"the {c.ShaderMod} cache: not rebuilt (setup: never)");
				continue;
			}
			var theirs = Theirs(all, b);
			if (mode == ShaderRebuild.WhenChanged) {
				if (WhyStale(a_ctx.Mo2, c, a_ctx.Profile, theirs, b.Layers) is not { } why) {
					// left exactly as the player has it: a cache this run did not build is never recorded as this run's output
					a_ctx.Log.Detail($"the {c.ShaderMod} cache is current (nothing it depends on changed) - not rebuilt");
					continue;
				}
				a_ctx.Log.Say($"the {c.ShaderMod} cache is built again: {why}");
			}
			StepKit.EnsureOutput(a_ctx, c.OutputMod);
			if (c.SettingsMod != null) {
				StepKit.EnsureOutput(a_ctx, c.SettingsMod);
			}
			a_ctx.Log.Detail($"the {c.ShaderMod} cache -> {c.OutputMod}" + (b.Runs ? " (the one this profile runs)" : " (switched off in this profile; the setup asks for it too)"));
			if (!Compile(a_ctx, a_s, b, theirs)) {
				continue;
			}
			if (b.Runs) {
				Keep(a_ctx, all, c, st);
			} else {
				// built for a shader mod switched off in the profile: kept, its line in the mod list too, and left off
				a_ctx.Journal.SaveWith(() => {
					if (!a_ctx.Journal.BuiltOff.Contains(c.OutputMod, StringComparer.OrdinalIgnoreCase)) {
						a_ctx.Journal.BuiltOff.Add(c.OutputMod);
					}
					a_ctx.Replaced(c.OutputMod);
				});
			}
			++built;
		}
		if (built == 0) {
			a_ctx.Note(builds.Count == 0 ? "shader caches: nothing to build for this profile" : "shader caches: every cache was current");
		}
		// a setup naming its one cache the older way (output_mod on the step): that mod is switched on by the run only when its cache
		// was built here for the profile's own shader mod (Keep: Finished); built for one switched off it keeps its line and stays
		// off (BuiltOff); else it stays as the profile has it
		if (a_s.OutputMod is { } single && !a_ctx.Journal.Built.Contains(single, StringComparer.OrdinalIgnoreCase)) {
			a_ctx.NotBuiltInto.Add(single);
		}
	}

	// the cache the profile runs stays on from here whatever comes later in the step (a finished part is never lost to a later
	// failure), and the cache mod of every other shader mod of the setup goes off: two cache mods ticked at once hand the game
	// one cache's files for the other's shader mod, and it throws the cache away
	public static void Keep(RunContext a_ctx, List<Cache> a_all, Cache a_c, Dictionary<string, char> a_states)
	{
		var others = a_all.Where(o => o != a_c && !o.OutputMod.Equals(a_c.OutputMod, StringComparison.OrdinalIgnoreCase) && a_states.TryGetValue(o.OutputMod, out var f) && f == '+')
			.Select(o => o.OutputMod).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
		// (all of it on record in one write with the new cache itself: Finished)
		a_ctx.Finished(a_c.OutputMod, () => {
			// the cache that stood in overwrite before the run is replaced with it: brought back by a later failure in this step, it
			// would win over the new cache's mod and the game would read the old one
			foreach (var p in a_ctx.Journal.Parked.Where(p => p.Step == "shaders" && p.IsFolder && !p.PutBack)) {
				p.Replaced = true;
			}
			a_ctx.Journal.Retire.AddRange(others.Where(m => !a_ctx.Journal.Retire.Contains(m, StringComparer.OrdinalIgnoreCase)));
		});
		if (others.Count == 0) {
			return;
		}
		a_ctx.Log.Detail($"kept off from here: {string.Join(", ", others)} - the cache of a shader mod this profile does not run would be read in place of {a_c.OutputMod}");
		a_ctx.Control.Close(null, a_ctx.Cancel);
		a_ctx.Profile.SetMods([], others, a_ctx.Log);
	}

	public static List<string> OtherCacheMods(IEnumerable<Cache> a_all, Cache a_c) => a_all.Where(o => o != a_c)
		.SelectMany(o => new[] { o.ShaderMod, o.OutputMod, o.SettingsMod }).OfType<string>().ToList();

	// the ticked mods (and the overwrite) that hold a shader cache, but for a_except: where a shader mod reads one from
	public static List<string> CacheHolders(RunContext a_ctx, string a_except)
	{
		var outList = a_ctx.Profile.States().Where(kv => kv.Value == '+' && !kv.Key.Equals(a_except, StringComparison.OrdinalIgnoreCase) &&
			Directory.Exists(Path.Combine(a_ctx.Mo2.ModDir(kv.Key), "ShaderCache"))).Select(kv => kv.Key).ToList();
		if (Directory.Exists(Path.Combine(a_ctx.Mo2.OverwriteDir, "ShaderCache"))) {
			outList.Add("the overwrite folder");
		}
		return outList;
	}

	// what one look at a compile sees. LogText: the shader mod's log of THIS start ("" = none found). Files: shaders in the cache,
	// NewThisStart of them compiled by this start. Cores: the game's processor use since the last look (null = not readable);
	// LowFor: how long it has stayed under IdleLine of its peak
	public sealed record Look(string LogText, int Files, int NewThisStart, TimeSpan SinceNewFile, TimeSpan SinceLogWrite, double? Cores, double PeakCores, TimeSpan LowFor, bool Sane);

	// What the step asks a shader log, kept as the log grows - never the log itself. The step looks every five seconds for as long
	// as the compile runs (twenty minutes and more): the whole log kept as one text, made anew at every look that finds a new line
	// and split into its lines again, is megabytes made and thrown away each time. Of every line the log gains, only these are
	// kept: one that says a compile began or ended, one by which the shader mod shows it runs or that it stood down, and the last
	// count of what is left. Its Text answers Done, and the step's own two questions, as the whole log did.
	public sealed class LogDigest
	{
		// (lines that say the same thing over and over are kept once: a "[ShaderTiming]" line comes for every shader)
		const int Most = 400;

		readonly List<string> _kept = [];
		string? _timing, _remaining;

		// the words the step and Done look for in a log
		static readonly string[] Marks = ["Shader compilation started", "Shader compilation completed", "Loading Settings Complete", "Loaded theme", "Incompatible DLL", "Remove it to use",
			"disabled itself", "will not run"];

		public void Restart()
		{
			_kept.Clear();
			(_timing, _remaining) = (null, null);
		}

		// the whole lines a look found new
		public void Take(string a_added)
		{
			foreach (var raw in a_added.Split('\n', StringSplitOptions.RemoveEmptyEntries)) {
				var line = raw.TrimEnd('\r');
				var counts = InGame.RemainingIn(line) != null;
				if (counts) {
					_remaining = line;
				}
				// (a count that also says a compile began or ended is kept among the marks too: the next count takes its place
				// as the newest count, never what it said)
				if (Marks.Any(m => line.Contains(m, StringComparison.Ordinal))) {
					// (never without end: the oldest go first, and the newest are the ones that are asked about)
					if (_kept.Count >= Most) {
						_kept.RemoveAt(0);
					}
					_kept.Add(line);
				} else if (!counts && _timing == null && line.Contains("ShaderTiming", StringComparison.Ordinal)) {
					_timing = line;
				}
			}
		}

		// what is kept, as lines in the order the log has them (the last count stands last: it is the newest of its kind)
		public string Text => string.Join("\n", new[] { _timing }.Concat(_kept).Append(_remaining).OfType<string>());

		// ... with the line still being written, which may be the one that says the compile ended
		public string TextWith(string a_unfinished) => a_unfinished == "" ? Text : Text + "\n" + a_unfinished;
	}

	// a compile was seen working once the game used this many cores
	public const double BusyCores = 1.5;

	// the game is "low" under a third of its own peak and never above two cores (compiling uses every core; the main menu a
	// fraction of one or two). A PC whose main menu sits above this line is never read as quiet - the quiet fallback ends it
	public static double IdleLine(double a_peak) => Math.Max(0.75, Math.Min(2.0, a_peak * 0.35));

	// Is the compile over? In order: (1) the shader mod says so - Open Shaders' "Shader compilation completed", or a last
	// "remaining=0"; (2) the game itself went quiet - it was seen compiling (BusyCores), no shader has landed for a_idle and its
	// processor use has stayed under IdleLine of its peak that long (a long gap WITH the processor busy is a slow shader, never
	// the end); (3) the old fallback, for when neither speaks (the processor cannot be read, never showed the compile, or the
	// menu itself is busy): nothing new in the cache or the log for a_quiet - such a cache is stamped unverified and built again
	// next time
	public static (string Result, bool Verified)? Done(Look a_l, int a_minFiles, TimeSpan a_quiet, TimeSpan a_idle)
	{
		// (a "started" after the last "completed" is the next batch: Open Shaders ends one and begins again when more is asked of it)
		var began = a_l.LogText.LastIndexOf("Shader compilation started", StringComparison.Ordinal);
		var ended = a_l.LogText.LastIndexOf("Shader compilation completed", StringComparison.Ordinal);
		if (ended > began) {
			var from = a_l.LogText.LastIndexOf('\n', ended) + 1;
			var to = a_l.LogText.IndexOf('\n', ended);
			return (a_l.LogText[from..(to < 0 ? a_l.LogText.Length : to)].Trim(), true);
		}
		var enough = a_l.Files >= a_minFiles;
		// (a last count above 0 says nothing about now: Bottled Shaders writes that line only for a slow shader - InGame.RemainingIn)
		if (InGame.RemainingIn(a_l.LogText) == 0 && enough && a_l.SinceNewFile > TimeSpan.FromSeconds(30)) {
			return ($"compile finished: remaining=0 ({a_l.Files} files)", true);
		}
		if (!a_l.Sane || !enough) {
			return null;
		}
		// Open Shaders opens a compile with "started" and always closes it with "completed": while it is open, only its own line ends it
		var open = began >= 0;
		// NewThisStart: a start that only loads (a restart with the earlier start's shaders already in the cache) is quiet too -
		// only shaders THIS start compiled show its compile ran and ended
		if (!open && a_l.NewThisStart > 0 && a_l.Cores is { } now && a_l.PeakCores >= BusyCores && a_l.SinceNewFile >= a_idle && a_l.LowFor >= a_idle) {
			return ($"compile finished: no new shader for {a_l.SinceNewFile.TotalSeconds:0} s and the game's processor use fell from {a_l.PeakCores:0.0} to {now:0.0} cores ({a_l.Files} files)", true);
		}
		if (a_l.SinceNewFile > a_quiet && a_l.SinceLogWrite > a_quiet) {
			return ($"compile finished by quiet: no new shader and no shader log line for {a_quiet.TotalMinutes:0} minutes ({a_l.Files} files)", false);
		}
		return null;
	}

	// A compile's end has to last (the step's "settle_s"): the first batch of shaders can be over seconds before the shader mod
	// queues the next, and a game closed in between leaves a cache with a part of them
	public sealed class LastingEnd(TimeSpan a_for)
	{
		TimeSpan _since;

		// the end as it was last seen, while nothing has taken it back (null: none)
		public (string Result, bool Verified)? Seen { get; private set; }

		// one look's verdict, and when (on a clock that only runs forward): the end once it has lasted; a_again: work began again
		public (string Result, bool Verified)? Take((string Result, bool Verified)? a_end, TimeSpan a_now, out bool a_again)
		{
			a_again = a_end == null && Seen != null;
			if (a_end == null) {
				Seen = null;
				return null;
			}
			if (Seen == null) {
				_since = a_now;
			}
			Seen = a_end;
			return a_now - _since >= a_for ? a_end : null;
		}
	}

	// The game ended before the compile did. It is named for what it was, with the crash report the game wrote, and never restarted silently:
	// the setup's "on_crash" is "ask" (the default: the player presses Done to carry on, or Stop; with no answer for "crash_wait_min" the
	// game starts again, since the shaders compiled so far are kept and a run at night has nobody to press), "restart" (carry on at once) or
	// "stop". Each way is held by "max_restarts".
	public static void GameEnded(RunContext a_ctx, StepSettings a_s, Cache a_c, int a_start, int a_files)
	{
		// the run's watch ended the game under a box nobody could answer: the step stops with that box, never as a crash
		if (a_ctx.BlockedBy is { } box) {
			throw new StepFailedException(box);
		}
		var reports = InGame.CrashReports(InGame.LogFolders(a_ctx.Setup, a_ctx.Mo2), [.. a_ctx.Mo2.ToolWrites("")], a_ctx.GameLaunched ?? a_ctx.Journal.Started);
		var what = reports.Count > 0
			? $"the game CRASHED while it compiled the {a_c.ShaderMod} shaders (start {a_start}, {a_files} shader(s) written so far) - its crash report: {string.Join(" and ", reports)}"
			: $"the game closed while it compiled the {a_c.ShaderMod} shaders (start {a_start}, {a_files} shader(s) written so far) - no crash report was written (a crash logger such as Crash Logger SSE names the cause of the next one)";
		what += InGame.LastBox(a_ctx);
		a_ctx.Log.Warn(what);
		a_ctx.Log.Simple("Note: " + what, Level.Warn);
		a_ctx.Note(what);
		var max = a_s.Int("max_restarts", 3);
		if (a_start > max) {
			throw new StepFailedException($"{what} - that is {a_start} times, more than the {max} restart(s) this step allows");
		}
		var how = (a_s.Str("on_crash") ?? "ask").Trim().ToLowerInvariant();
		if (how == "stop") {
			throw new StepFailedException(what + " - the step stops here (its setting \"When the game crashes while compiling\" says stop)");
		}
		if (how == "restart") {
			a_ctx.Log.Detail($"starting the game again to carry on (the setup's \"on_crash\" is \"restart\") - start {a_start + 1}");
			return;
		}
		// (no minutes at all is the usual wait: a question cancelled the moment it is asked would end the step on the first crash)
		var wait = TimeSpan.FromMinutes(a_s.Num("crash_wait_min", 30) is > 0 and var minutes ? minutes : 30);
		a_ctx.Log.Warn($"waiting up to {wait.TotalMinutes:0} minutes for an answer: Done (the window's button, or the command \"continue\") starts the game again, Stop ends the run; with no answer the game starts again");
		using var asked = CancellationTokenSource.CreateLinkedTokenSource(a_ctx.Cancel);
		asked.CancelAfter(wait);
		try {
			a_ctx.Guide.Ask("shaders", Asks.Lines(what + ".", Asks.ShadersKept, Asks.CarryOn, Asks.Of(Asks.CarriesOn, wait.TotalMinutes.ToString("0", InvariantCulture))), asked.Token);
		} catch (OperationCanceledException) when (!a_ctx.Cancel.IsCancellationRequested) {
			// (the question is over: left standing, the window would go on asking it)
			a_ctx.Activity("shaders", "");
			var alone = $"nobody answered in {wait.TotalMinutes:0} minutes: the game starts again (start {a_start + 1})";
			a_ctx.Log.Warn(alone);
			a_ctx.Log.Simple("Note: " + alone, Level.Warn);
			return;
		}
		a_ctx.Log.Detail($"carrying on, as asked - start {a_start + 1}");
	}

	static bool Compile(RunContext a_ctx, StepSettings a_s, Build a_b, List<string> a_otherCaches)
	{
		a_ctx.Cancel.ThrowIfCancellationRequested();
		var c = a_b.Cache;
		var owCache = Path.Combine(a_ctx.Mo2.OverwriteDir, "ShaderCache");
		if (Directory.Exists(owCache) && Directory.EnumerateFileSystemEntries(owCache).Any()) {
			StepKit.ParkDir(a_ctx, owCache, "overwrite ShaderCache (before)", "shaders");
			Files.DeleteDir(owCache);
		}
		var logs = InGame.LogFolders(a_ctx.Setup, a_ctx.Mo2);
		string? result = null;
		string? readWhole = null;
		var verified = true;
		var count = 0;
		var states = a_ctx.Profile.States();
		using (new Toggle(a_ctx, a_b.On, a_b.Off.Where(states.ContainsKey).ToList(), "the shader cache", a_ctx.Cancel)) {
			var restarts = 0;
			var offers = 0;
			var total = AwakeClock.Begin();
			var minFiles = a_s.Int("min_files", 50);
			var quiet = TimeSpan.FromMinutes(a_s.Int("quiet_min", 5));
			var idle = TimeSpan.FromSeconds(a_s.Int("idle_s", 45));
			var toldNoLog = false;
			Process? g = null;
			// any failure or Stop: the game this step started is closed here, inside the Toggle, so MO2 can close for the put-back
			try {
				while (result == null) {
					a_ctx.Cancel.ThrowIfCancellationRequested();
					var started = DateTime.UtcNow;
					InGame.NoGameRunning(a_ctx);
					var sw = AwakeClock.Begin();
					g?.Dispose();
					var launched = DateTime.Now;
					a_ctx.GameLaunched = launched;
					// shaders already in the cache came from an earlier start of this step: only new ones show THIS start works
					var atLaunch = ShadersWritten(a_ctx.Mo2);
					GameStart.Prepare(a_ctx);
					g = Mo2Control.Open(a_ctx.Control.LaunchGame(InGame.Launcher(a_s), InGame.FreshGamePid(), a_ctx.Cancel), "the game");
					a_ctx.Activity("shaders", Reasons.Of(Doings.ShadersAtMenu, c.ShaderMod));
					var sane = false;
					var lastN = -1;
					var lastChange = AwakeClock.Begin();
					var logQuiet = AwakeClock.Begin();
					var logWrote = DateTime.MinValue;
					TimeSpan? lastCpu = null;
					var lastCpuAt = AwakeClock.Begin();
					var peak = 0.0;
					double? cores = null;
					AwakeClock? low = null;
					AwakeClock? passOver = null;
					// this start's shader log, read as it grows and asked by what it says (LogDigest): its first lines say whether
					// the shader mod runs and whether a compile is open
					var grown = new GrowingText { KeepAll = false };
					var said = new LogDigest();
					var lasting = new LastingEnd(TimeSpan.FromSeconds(Math.Max(0, a_s.Int("settle_s", 30))));
					while (!g.HasExited) {
						a_ctx.Cancel.ThrowIfCancellationRequested();
						// (looked up again at every look: a mapped log folder may only be made during this start)
						logs = InGame.LogFolders(a_ctx.Setup, a_ctx.Mo2);
						var log = InGame.NewestShaderLog(logs);
						var logFresh = log != null && File.GetLastWriteTimeUtc(log) >= started.AddSeconds(-5);
						var text = "";
						if (logFresh) {
							grown.Read(log!);
							if (grown.Restarted) {
								said.Restart();
							}
							said.Take(grown.Added);
							text = said.TextWith(grown.Unfinished);
						}
						var n = ShadersWritten(a_ctx.Mo2);
						// the shader mod must show it runs within a few minutes (it stands down beside a DLL it refuses). Shaders
						// arriving in the cache ARE that sign: a log can be elsewhere (SKSE's log folder moved) or late
						if (!sane && sw.Elapsed > TimeSpan.FromSeconds(45)) {
							var bad = Regex.Match(text, @"^.*(Incompatible DLL|Remove it to use|disabled itself|will not run).*$", RegexOptions.Multiline);
							if (bad.Success) {
								Procs.End(g);
								throw new StepFailedException("the shader mod stood down at start - nothing will compile: " + bad.Value.Trim());
							}
							if (n > atLaunch || logFresh && Regex.IsMatch(text, "Loading Settings Complete|Loaded theme|Shader compilation started|ShaderTiming")) {
								sane = true;
								if (!logFresh && !toldNoLog) {
									toldNoLog = true;
									a_ctx.Log.Detail($"no shader log of this start in {string.Join(" or ", logs)} - the compile's end is judged by the game itself (new shaders, its processor use); " +
										"if the SKSE logs are written elsewhere, name that folder in Settings > Advanced > SKSE log folder");
								}
							} else if (sw.Elapsed > TimeSpan.FromMinutes(a_s.Int("sanity_min", 3))) {
								// never blamed on the shader mod while something else holds the game: what is on screen is named
								var shows = InGame.WhatTheGameShows(a_ctx, started);
								Procs.End(g);
								throw new StepFailedException(shows != "" ?
									$"the game stopped at something this step does not know - {shows}. Answer or close it in game once (or turn off the mod that shows it), then run again from this step" :
									$"the shader mod gave no sign of running in {a_s.Int("sanity_min", 3)} minutes (no log, no shaders written) - is it ticked and loading?");
							}
						}
						if (n != lastN) {
							lastN = n;
							lastChange.Restart();
							a_ctx.Activity("shaders", Reasons.Of(Doings.ShadersMade, c.ShaderMod, n));
						}
						// the game's own processor use between two looks, in cores
						if (Procs.CpuOrNull(g.Id) is { } cpu) {
							if (lastCpu is { } was && lastCpuAt.Elapsed.TotalSeconds >= 1) {
								cores = Math.Max(0, (cpu - was).TotalSeconds / lastCpuAt.Elapsed.TotalSeconds);
								peak = Math.Max(peak, cores.Value);
								if (cores < IdleLine(peak)) {
									low ??= AwakeClock.Begin();
								} else {
									low = null;
								}
							}
							lastCpu = cpu;
							lastCpuAt.Restart();
						} else {
							cores = null;
							low = null;
							lastCpu = null;
						}
						// (by a clock of this look's own: by the file's date, a night the PC slept through was a log gone quiet)
						if (logFresh && File.GetLastWriteTimeUtc(log!) is var wrote && wrote != logWrote) {
							logWrote = wrote;
							logQuiet.Restart();
						}
						var sinceLog = logFresh ? logQuiet.Elapsed : TimeSpan.MaxValue;
						// The shader mod's own word, where it gives one (Open Shaders through DevBench): its pass over, and no new shader for ten
						// seconds, ends the wait. Every shader read from a cache it already had (none compiled) is a cache that is whole already,
						// wherever it lies - a mod of the player's that holds one is read too, and then no file comes to the overwrite
						if (InGame.ShaderPassNow(a_ctx) is { Over: true } pass) {
							passOver ??= AwakeClock.Begin();
							if (passOver.Elapsed >= TimeSpan.FromSeconds(10) && lastChange.Elapsed >= TimeSpan.FromSeconds(10)) {
								if (pass.Compiled == 0 && n - atLaunch == 0) {
									readWhole = InGame.ShaderPassSaid(pass);
									result = readWhole;
								} else {
									(result, verified) = ($"{InGame.ShaderPassSaid(pass)}; shader files made: {n}", true);
								}
								break;
							}
						} else {
							passOver = null;
						}
						var looksDone = Done(new Look(text, n, n - atLaunch, lastChange.Elapsed, sinceLog, cores, peak, low?.Elapsed ?? TimeSpan.Zero, sane), minFiles, quiet, idle);
						if (lasting.Take(looksDone, sw.Elapsed, out var again) is { } end) {
							(result, verified) = end;
							break;
						}
						if (again) {
							a_ctx.Log.Detail("the compile went on after it had looked finished - waiting for its real end");
						}
						if (total.Elapsed > a_s.Deadline(180)) {
							Procs.End(g);
							throw new StepFailedException($"the shader cache passed its {a_s.Deadline(180).TotalMinutes:0} minute limit");
						}
						// a Stop ends the wait at once (the game is ended by the stop itself)
						a_ctx.Cancel.WaitHandle.WaitOne(5000);
					}
					// (a game that went down after the compile's end took nothing with it)
					if (result == null && !a_ctx.Cancel.IsCancellationRequested && lasting.Seen is { } seen) {
						(result, verified) = seen;
					}
					if (result != null) {
						break;
					}
					// a game ended by Stop is never started again
					a_ctx.Cancel.ThrowIfCancellationRequested();
					// the time spent waiting for the player's answer is not the compile's: it never counts against the step's limit
					total.Stop();
					// Faster Archives closed the game for its offer: no crash, and not one of the step's restarts
					if (a_ctx.BlockedBy == null && FasterArchives.Offered(logs, launched, a_ctx.Control.Started)) {
						FasterArchives.Wait(a_ctx, "shaders", a_s, ++offers, launched);
					} else {
						GameEnded(a_ctx, a_s, c, ++restarts, ShadersWritten(a_ctx.Mo2));
					}
					total.Start();
					a_ctx.Pause(TimeSpan.FromSeconds(5));
				}
				a_ctx.Log.Detail(result);
				// (a Stop leaves through the catch below, which closes the game before Mod Organizer is asked to close)
				a_ctx.Cancel.ThrowIfCancellationRequested();
			} catch {
				InGame.CloseGame(a_ctx);
				throw;
			} finally {
				g?.Dispose();
			}
			InGame.CloseGame(a_ctx);
			count = ShadersWritten(a_ctx.Mo2);
			if (readWhole != null && count == 0) {
				// nothing to build: the cache the shader mod reads is whole. Its place is named; this step's output stays empty (an
				// empty output is taken out of the mod list at the end of the run) and is never stamped as built
				var holders = CacheHolders(a_ctx, c.OutputMod);
				var where = holders.Count > 0 ? ", in " + string.Join(", ", holders) : "";
				a_ctx.Log.Say($"the {c.ShaderMod} cache is whole already{where}: {readWhole} - nothing to build");
				a_ctx.Note($"the {c.ShaderMod} cache is whole already{where} - {c.OutputMod} was not needed");
				// the cache that stood in the overwrite before this pass comes back: nothing replaces it (a pass that built marks
				// its parks replaced in Keep before this one parked, so only this pass's own park is still out)
				if (Runner.PutBackParked(a_ctx, "shaders", p => p.IsFolder && Files.SamePath(p.From, owCache)) is { Count: > 0 } notBack) {
					throw new StepFailedException($"the shader cache that stood in the overwrite could not be put back: {string.Join(", ", notBack)}");
				}
				return false;
			}
			if (count < minFiles) {
				throw new StepFailedException($"the shader cache looks empty ({count} files)");
			}
			StepKit.ParkMod(a_ctx, "shaders", c.OutputMod);
			Files.MoveContents(owCache, Path.Combine(a_ctx.Mo2.ModDir(c.OutputMod), "ShaderCache"));
			Files.DeleteDir(owCache);
		}
		// stamped against the profile as it is put back, the state the next freshness check reads - never the compile's own switches
		// the cache is built and kept by now: a stamp that cannot be written only means it is built again next time
		try {
			Files.WriteAtomic(StampFile(a_ctx.Mo2, c), new JsonObject { ["fingerprint"] = Fingerprint(a_ctx.Mo2, c, a_ctx.Profile, a_otherCaches, a_b.Layers), ["built"] = DateTime.Now.ToString("O"), ["files"] = count, ["counts"] = StampCounts,
				["verified"] = verified, ["winners"] = true, ["settings"] = StampSettings, ["meta"] = StampMeta }.ToJsonString());
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			a_ctx.Log.Warn($"the {c.ShaderMod} cache is built, but its record could not be written ({e.Message}) - the next run builds it again");
		}
		a_ctx.Note($"the shader cache in {c.OutputMod}: {result}");
		return true;
	}
}
