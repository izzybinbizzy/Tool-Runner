// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
using System.IO.Enumeration;
using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.Win32.SafeHandles;

namespace ToolRunner;

// Vortex as the mod manager of a setup. Vortex has no virtual folder and keeps its lists in a database of its own, so Tool
// Runner's extension inside Vortex (AddOn\vortex) writes what Vortex holds into "state.json" whenever it changes, and answers
// questions (a mod or plugin switched, a deploy, a tool or an output mod added) through files beside it.
// From that this program keeps a folder that reads like a Mod Organizer instance: an ini, a mod list and a plugin list for the
// active profile, an overwrite folder. The steps, the run record and the put-back work on that folder as on any other; what a run
// switches there goes to Vortex, with a deploy, before each tool and game start (Push), and what the player switched in Vortex
// comes back in (Pull). The order of the plugins stays Vortex's own: it sorts them after a deploy.
public sealed partial class Vortex
{
	public const string Program = "Vortex.exe";

	// (Type: the kind of mod Vortex takes it for, "" for one whose files go into Data; Nexus: "<game>/<number>" of one downloaded there)
	public sealed record Installed(string Id, string Folder, string Name, bool On, string? Type = null, bool Made = false, string? Nexus = null);
	public sealed record Tool(string Name, string Path, string Args);
	public sealed record State(string Game, string GameDir, string Profile, string Staging, string Downloads, int Downloading, string PluginsTxt, List<Installed> Mods, List<Tool> Tools, int Speaks = 0, string ProfileId = "");

	// which questions the extension answers; its own number for them stands in what it writes (AddOn\vortex\index.js, SPEAKS)
	public const int Speaks = 4;

	// how each mod and plugin stood in Vortex when the folder was last level with it
	sealed record Level(Dictionary<string, bool> Mods, Dictionary<string, bool> Plugins);

	static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

	readonly string _data;

	Vortex(string a_data) => _data = a_data;

	// the output mods of the setup in use, in the order of its steps
	public IReadOnlyList<string> Outputs { get; set; } = [];

	public static bool Is(string a_exe) => Path.GetFileName(a_exe).Equals(Program, StringComparison.OrdinalIgnoreCase);

	// Where Vortex keeps its data unless it was started with --user-data: in the folder of this Windows user or, once it is set to be
	// shared by all of them, the one in ProgramData (its Application.ts, multiUserPath). The one whose database it wrote last
	public static string DefaultData => InUse([Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Vortex"),
		Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "vortex")]);

	public static string InUse(IReadOnlyList<string> a_folders) => a_folders.MaxBy(f => {
		var db = Path.Combine(f, "state.v2");
		try {
			return Directory.Exists(db) ? Files.NewestWrite(db) : DateTime.MinValue;
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			return DateTime.MinValue;
		}
	})!;

	// the folder the extension and this program share, and this program's own instance folder in it
	public string Folder => Path.Combine(_data, "tool runner");
	public string Overwrite => Path.Combine(Folder, "overwrite");
	string Profiles => Path.Combine(Folder, "profiles");
	// (in the profile's own folder: Vortex keeps each profile's switches apart)
	string LevelFile(State a_s) => Path.Combine(Dir(a_s), "level.json");
	string ChangedFile => Path.Combine(Folder, "changed before the run.json");
	string Ini => Path.Combine(Folder, "ModOrganizer.ini");
	string BeforeFile => Path.Combine(Folder, "data before the start.json");

	// what is not true of Vortex with its name alone put in (the window's own sentences: WindowWords.OnVortex)
	static readonly (string Mo2, string Said)[] Sentences = [
		("Mod Organizer has no executable called", "Vortex's dashboard has no tool called"),
		("\" (Executables list)", "\""),
		("no Mod Organizer executable is set for this step", "no tool of Vortex's dashboard is set for this step"),
		("Mod Organizer's executable \"", "Vortex's tool \""),
		("in Mod Organizer (the gears button > Executables)", "on Vortex's dashboard"),
		("Mod Organizer's Executables entries", "the tools on Vortex's dashboard"),
		("Mod Organizer's program and its instance folder", "Vortex's program and its data folder"),
		("Press F5 in Mod Organizer so it lists that mod again (or put the mod back in its mods folder)", "Restart Vortex so it lists that mod again (or install the mod again)"),
		("Open Mod Organizer and let it find the game again (it asks at its start when the folder is gone), close it, then", "Open Vortex and let it find the game again on its Games page, then"),
		("Mod Organizer cannot start cleanly beside it", "a second one cannot start cleanly beside it"),
		// (a run that stopped there does not go on by itself)
		("\"Don't offer these again\" there (Mod Organizer closes once that window has)", "\"Don't offer these again\" there"),
		("Mod Organizer closes once that window has", "the run goes on once that window has closed"),
		("MO2 Executables entry", "Tool on Vortex's dashboard"),
		("(place it lower in Mod Organizer's left pane)", "(with a rule in Vortex: it loads after that one)"),
		("so that Mod Organizer can close", "so that the run can go on"),
		("once Mod Organizer can close", "once Vortex is open again"),
		("administrator - Mod Organizer, every tool", "administrator - every tool"),
		("building its patchers outside Mod Organizer first", "building its patchers first"),
		("wants a build inside Mod Organizer", "wants a build"),
		("the one LOWER in Mod Organizer's left pane (higher priority) wins wherever their files overlap, so the two can mix or hide the new output. Untick it",
			"the new output wins wherever their files overlap unless a rule in Vortex says otherwise, and what only the other one holds stays in the game, so the two can mix. Switch it off"),
		("In Mod Organizer, open the overwrite folder (the last row of the mod list) and create a mod from it, or delete the behaviour files in it", "Open that folder and move the behaviour files out of it, or delete them"),
		("in Mod Organizer, move them out of overwrite into a separate mod (or delete them)", "move them out of that folder (or delete them)"),
		("Mod Organizer's overwrite folder", "Tool Runner's overwrite folder (tool runner\\overwrite in Vortex's data folder)"),
		// (at a run's end all else in it has gone back into Data: GiveBack)
		("Mod Organizer's overwrite holds", "Tool Runner's overwrite folder (tool runner\\overwrite in Vortex's data folder) holds"),
		(" file(s) after the run (", " file(s) that differ from the ones in the game's Data folder - later runs use them, the game started from Vortex does not ("),
	];

	// a message of this program about the mod manager, for a player whose mod manager is Vortex
	// (a folder or file of that name in a path stays as it is)
	public static string Words(string a_text) => Named(!a_text.Contains("Mod Organizer", StringComparison.Ordinal) ? a_text :
		Sentences.Aggregate(a_text, (t, s) => t.Replace(s.Mo2, s.Said, StringComparison.Ordinal)));

	// one that says something else on Vortex, not the same with its name put in: its translations are not true of Vortex either
	public static bool SaysElse(string a_text) => a_text.Contains("Mod Organizer's Executables", StringComparison.Ordinal) || Sentences.Any(s => a_text.Contains(s.Mo2, StringComparison.Ordinal));

	// ... and back, for what is looked up by the words it was written in
	public static string AsWritten(string a_text) => Sentences.Aggregate(a_text, (t, s) => t.Replace(s.Said, s.Mo2, StringComparison.Ordinal)).Replace("Vortex", "Mod Organizer", StringComparison.Ordinal);

	static string Named(string a_text) => a_text.Contains("ModOrganizer.exe", StringComparison.Ordinal) || a_text.Contains("Mod Organizer", StringComparison.Ordinal) || a_text.Contains("MO2", StringComparison.Ordinal)
		? InText().Replace(a_text, m => m.Value != "ModOrganizer.exe" ? "Vortex" : a_text.Contains(Program, StringComparison.Ordinal) ? m.Value : Program)
			.Replace("Vortex's Executables list", "Vortex's dashboard", StringComparison.Ordinal) : a_text;

	// (Latin letters alone make it part of a longer name: a Chinese or Korean one can follow it with no blank between)
	[System.Text.RegularExpressions.GeneratedRegex(@"(?<![\\/A-Za-z0-9_])(Mod Organizer(?: 2(?![\\A-Za-z0-9_.]))?|MO2|ModOrganizer\.exe)(?![\\/A-Za-z0-9_]|\.[A-Za-z0-9_]| 2\\)")]
	private static partial System.Text.RegularExpressions.Regex InText();

	// the setup in use is Vortex's: this program's own texts, its explanations and its messages speak of Vortex
	public static bool Spoken { get; set; }
	public static string Own(string a_text) => Spoken ? Words(a_text) : a_text;

	// Vortex runs (the offline tests answer for it)
	public static Func<bool> OpenProbe { get; set; } = () => {
		var all = Procs.ByImage(Program);
		all.ForEach(p => p.Dispose());
		return all.Count > 0;
	};

	// what stops a run or is worth a note, for this manager alone
	public IEnumerable<Steps.Issue> Check(string a_profile, IReadOnlyList<string> a_steps)
	{
		var s = Read();
		var (old, open, its) = (Outdated(s), OpenProbe(), FolderOf(s).Equals(a_profile, StringComparison.OrdinalIgnoreCase));
		if (old != null) {
			yield return new("", true, old);
		}
		if (!open) {
			yield return new("", true, "Vortex is not open - open it on Skyrim Special Edition: a run switches mods and deploys through it");
		}
		if (!its) {
			yield return new("", true, $"Vortex has the profile \"{Shown(s, a_profile)}\" active, and this setup is made for \"{a_profile}\" - switch to it in Vortex");
		}
		// (what it wrote stays there when the extension is switched off in Vortex: only an answer tells that it runs)
		if (old == null && open && its && Silent(s) is { } silent) {
			yield return new("", true, silent);
		}
		if (Method(s) is "move_activator" or "symlink_activator_elevate") {
			yield return new("", true, "Vortex deploys by moving files or asks Windows at each deploy - set its deployment method to Hardlink Deployment (Vortex, Settings, Mods; it needs the mod staging folder on the drive of the game) and deploy once");
		}
		// (behind a link of the player's: what is written there is not found again. Files of the game's own are taken in by the step: TakeIn)
		foreach (var (step, name) in Watched.Where(w => a_steps.Contains(w.Step) && Theirs(DataOf(s), w.Name))) {
			yield return new(step, true, $"the game's Data folder holds a loose {name} folder that is in no mod of Vortex - move it into a mod or delete it, the new one is built in its place");
		}
		if (!PluginsWritten(s)) {
			yield return new("", true, "Vortex has not written its plugin list yet - wait until it has finished loading, then try again");
		}
		if (s.Downloading > 0) {
			yield return new("", true, $"Vortex is downloading ({s.Downloading} file(s)) - wait for it");
		}
	}

	// the extension Vortex runs is not this program's (null: it is)
	string? Outdated(State a_s) => !Extension.IsCurrent(_data) ? "Tool Runner's extension in Vortex is missing or from another version - add it again (New setup, Add to Vortex), then restart Vortex" :
		a_s.Speaks != Speaks ? "Vortex still runs Tool Runner's extension as it was before - restart Vortex" : null;

	// why the extension gives no answer (null: it does)
	string? Silent(State a_s)
	{
		try {
			Asked(a_s, "check", "ok", AnswerWait, CancellationToken.None);
			return null;
		} catch (StepFailedException e) {
			return e.Message;
		}
	}

	// what a_exe's instance folder holds once it is one: Mod Organizer's ini, or what the extension wrote
	public static string MarkOf(string a_exe) => Is(a_exe) ? Path.Combine("tool runner", "state.json") : "ModOrganizer.ini";

	// The lists of one profile go into that profile alone: Vortex switches mods in its active one. (A put-back and an undo are not checked
	// as a run is: an extension that knows other questions is told here, before anything is changed)
	State ReadOf(string a_profile)
	{
		var s = Read();
		if (s.Speaks != Speaks) {
			throw new StepFailedException(Outdated(s)!);
		}
		return FolderOf(s).Equals(a_profile, StringComparison.OrdinalIgnoreCase) ? s :
			throw new StepFailedException($"Vortex has the profile \"{Shown(s, a_profile)}\" active, and this run works in \"{a_profile}\" - switch to it in Vortex");
	}

	// the active profile by its name, or by its folder where another one of that name is asked for
	string Shown(State a_s, string a_asked) => a_s.Profile.Equals(a_asked, StringComparison.OrdinalIgnoreCase) ? FolderOf(a_s) : a_s.Profile;

	// The folder a profile has here. Two names can make one folder ("A/B" and "A:B", two profiles of one name), so each folder holds the id of
	// its profile, and stays its own when that one gets another name. One without an id is of an earlier build: the first whose name fits has it
	string FolderOf(State a_s)
	{
		var name = ProfileFolder(a_s.Profile);
		if (a_s.ProfileId == "") {
			return name;
		}
		if (Directory.Exists(Profiles) && Directory.GetDirectories(Profiles).FirstOrDefault(d => OwnerOf(d) == a_s.ProfileId) is { } known) {
			return Path.GetFileName(known);
		}
		// (that build named two of one name so)
		var apart = ProfileFolder($"{a_s.Profile} ({a_s.ProfileId})");
		return OwnerOf(Path.Combine(Profiles, name)) != "" || Directory.Exists(Path.Combine(Profiles, apart)) ? apart : name;
	}

	static string OwnerFile(string a_folder) => Path.Combine(a_folder, "vortex profile.txt");

	// ("" for a folder that names none, one whose file a power cut left empty or full of zeros included)
	static string OwnerOf(string a_folder) => File.Exists(OwnerFile(a_folder)) ? Files.ReadSharedText(OwnerFile(a_folder)).Trim('\0', '\r', '\n', ' ') : "";

	// a profile's name as a folder can be called
	public static string ProfileFolder(string a_name)
	{
		var bad = Path.GetInvalidFileNameChars();
		var name = string.Concat(a_name.Select(c => bad.Contains(c) ? '-' : c)).Trim().TrimEnd('.');
		return name == "" ? "Default" : Setup.IsDeviceName(name) ? "-" + name : name;
	}

	public State Read()
	{
		var file = Path.Combine(Folder, "state.json");
		if (!File.Exists(file)) {
			throw new FileNotFoundException(Extension.Present(_data)
				? "Vortex has not written its mod list for Tool Runner yet - open Vortex on Skyrim Special Edition once (restart it when it was open while the extension was added)"
				: "Tool Runner's extension is not in Vortex yet - add it (New setup, Add to Vortex), then restart Vortex");
		}
		State? s;
		try {
			s = JsonSerializer.Deserialize<State>(Files.ReadShared(file), Json);
		} catch (JsonException e) {
			throw new InvalidDataException("what Vortex wrote for Tool Runner does not read (" + e.Message + ") - restart Vortex", e);
		}
		if (s == null || string.IsNullOrEmpty(s.GameDir) || string.IsNullOrEmpty(s.Staging) || string.IsNullOrEmpty(s.Profile)) {
			throw new InvalidDataException("Vortex manages no Skyrim Special Edition right now - open it and pick the game and a profile");
		}
		return s;
	}

	// the instance behind a Vortex.exe: its ini and the active profile's lists written as Vortex holds them now, the ini's path given back
	public static (Vortex Vortex, string Ini) Open(string? a_data)
	{
		var v = new Vortex(string.IsNullOrWhiteSpace(a_data) ? DefaultData : a_data);
		var s = v.Read();
		v.WriteIni(s);
		// what is switched under a run is the run's own to bring level: a look from another window never writes its lists
		using var free = Runner.HoldIfFree();
		if (free != null || !File.Exists(Path.Combine(v.Dir(s), "modlist.txt"))) {
			v.Pull(s);
		}
		return (v, v.Ini);
	}

	// A tool installed as a mod stands twice: in its mod, where its settings are looked for, and in Data, where Vortex deployed it. It is
	// listed by its mod and started from Data, as Mod Organizer shows it to itself: some tools find the game's folder, their settings and
	// their output by the place they were started from (Nemesis, Pandora)
	static string OfItsMod(State a_s, string a_file) => Files.IsUnder(a_file, DataOf(a_s)) ? Deployed(a_s).GetValueOrDefault(Path.GetRelativePath(DataOf(a_s), a_file), a_file) : a_file;

	public string Started(string a_file)
	{
		var s = Read();
		if (!Files.IsUnder(a_file, s.Staging) || Path.GetRelativePath(s.Staging, a_file).Split('\\', 2) is not [_, var rel]) {
			return a_file;
		}
		var there = Path.Combine(DataOf(s), rel);
		return File.Exists(there) && Deployed(s).TryGetValue(rel, out var own) && Files.SamePath(own, a_file) ? there : a_file;
	}

	void WriteIni(State a_s)
	{
		static string P(string a_path) => a_path.Replace('\\', '/');
		var was = File.Exists(Ini) ? Files.ReadSharedText(Ini) : "";
		var at = was.IndexOf("[customExecutables]", StringComparison.Ordinal);
		var text = $"[General]\r\ngameName=Skyrim Special Edition\r\ngamePath={P(a_s.GameDir)}\r\nselected_profile={FolderOf(a_s)}\r\n\r\n" +
			$"[Settings]\r\nmod_directory={P(a_s.Staging)}\r\nprofiles_directory={P(Profiles)}\r\noverwrite_directory={P(Overwrite)}\r\ndownload_directory={P(a_s.Downloads)}\r\n\r\n" +
			(at >= 0 ? was[at..] : "[customExecutables]\r\nsize=0\r\n");
		// Vortex's own tools and the game's starter, each once by its program and its name. (Of two with one name the first is the one
		// a step names: taken in turn, each would take the place of the other at every look)
		var listed = Mo2Instance.ReadQtIni(text).GetValueOrDefault("customExecutables") ?? [];
		var have = listed.Where(kv => kv.Key.EndsWith(@"\binary", StringComparison.Ordinal)).Select(kv => kv.Value).ToList();
		var titles = listed.Where(kv => kv.Key.EndsWith(@"\title", StringComparison.Ordinal)).DistinctBy(kv => kv.Value, StringComparer.OrdinalIgnoreCase)
			.ToDictionary(kv => kv.Value, kv => kv.Key[..^@"\title".Length], StringComparer.OrdinalIgnoreCase);
		foreach (var t in a_s.Tools.Select(t => t with { Path = OfItsMod(a_s, t.Path) }).Prepend(new Tool("SKSE", Path.Combine(a_s.GameDir, "skse64_loader.exe"), ""))
			         .Where(t => File.Exists(t.Path)).DistinctBy(t => t.Name, StringComparer.OrdinalIgnoreCase)) {
			var its = titles.GetValueOrDefault(t.Name);
			if (have.Any(h => Files.SamePath(h, t.Path)) && !(its != null && listed.TryGetValue(its + @"\binary", out var at1) && Files.SamePath(at1, t.Path))) {
				continue;
			}
			// (a tool moved to a new folder, or given another command line, keeps its name on Vortex's dashboard, and its entry here follows)
			text = its != null ? ToolFinder.WithStart(text, its, t.Path, t.Args) : ToolFinder.WithExecutable(text, t.Name, t.Path, t.Args);
			titles.TryAdd(t.Name, "");
			have.Add(t.Path);
		}
		if (text != was) {
			Directory.CreateDirectory(Folder);
			Files.WriteAtomic(Ini, text);
		}
	}

	// ---- the lists, level with Vortex

	Level ReadLevel(State a_s)
	{
		static Dictionary<string, bool> Any(Dictionary<string, bool>? a_d) => new(a_d ?? [], StringComparer.OrdinalIgnoreCase);
		try {
			var l = File.Exists(LevelFile(a_s)) ? JsonSerializer.Deserialize<Level>(Files.ReadShared(LevelFile(a_s)), Json) : null;
			return new(Any(l?.Mods), Any(l?.Plugins));
		} catch (JsonException) {
			return new(Any(null), Any(null));
		}
	}

	// One list brought level: a line Vortex changed since both were level is taken from Vortex, one a run changed stays; a mod new
	// in Vortex is added, one gone from Vortex goes, one the run made stays. One that Vortex got since (an output just added, a plugin just deployed) comes
	// switched off there, and that is nobody's choice: a run's tick on it was not sent yet. (With no level at all nothing tells, and Vortex is right)
	static List<(string Name, bool On)> Merge(List<(string Name, bool On)> a_mine, List<(string Name, bool On)> a_vortex, Dictionary<string, bool> a_level)
	{
		bool Now(bool a_here, bool a_there, string a_name) => a_level.TryGetValue(a_name, out var was) ? (was == a_there ? a_here : a_there) : a_there || (a_here && a_level.Count > 0);
		var there = a_vortex.ToDictionary(v => v.Name, v => v.On, StringComparer.OrdinalIgnoreCase);
		var mine = a_mine.Select(m => m.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
		return [.. a_vortex.Where(v => !mine.Contains(v.Name)),
			.. a_mine.Where(m => there.ContainsKey(m.Name) || !a_level.ContainsKey(m.Name))
				.Select(m => there.TryGetValue(m.Name, out var on) ? (m.Name, Now(m.On, on, m.Name)) : m)];
	}

	// (each name once: another program can have written one twice)
	static List<(string Name, bool On)> Lines(string a_file, char a_on) => !File.Exists(a_file) ? [] :
		[.. Files.ReadSharedText(a_file).Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0 && l[0] != '#' && (a_on == '*' || l[0] is '+' or '-'))
			.Select(l => a_on == '*' ? (Name: l.TrimStart('*').Trim(), On: l[0] == '*') : (Name: l[1..], On: l[0] == a_on)).DistinctBy(l => l.Name, StringComparer.OrdinalIgnoreCase)];

	// Vortex writes its plugin list a few seconds after it knows the game, and the file it writes always has a line of Vortex's at its top:
	// one that is missing or empty is not written yet, and says nothing about the plugins
	static bool PluginsWritten(State a_s) => new FileInfo(a_s.PluginsTxt) is { Exists: true, Length: > 0 };

	static List<(string Name, bool On)> InVortex(State a_s) => [.. a_s.Mods.Where(m => m.Folder != "").DistinctBy(m => m.Folder, StringComparer.OrdinalIgnoreCase).Select(m => (m.Folder, m.On))];

	string Dir(State a_s) => Path.Combine(Profiles, FolderOf(a_s));

	// the output mods Tool Runner made and took away again, their folder with them, which Vortex still holds
	static IEnumerable<Installed> TakenOut(State a_s) => a_s.Mods.Where(m => m.Made && m.Folder != "" && !Directory.Exists(Path.Combine(a_s.Staging, m.Folder)));

	// a_final: the lists here are about to go to Vortex, so a line one of them has lost since both were level was taken out for good
	void Pull(State a_s, bool a_final = false)
	{
		var dir = Dir(a_s);
		Directory.CreateDirectory(dir);
		if (a_s.ProfileId != "" && OwnerOf(dir) == "") {
			Files.WriteAtomic(OwnerFile(dir), a_s.ProfileId);
		}
		var level = ReadLevel(a_s);
		var (modlist, plugins) = (Path.Combine(dir, "modlist.txt"), Path.Combine(dir, "plugins.txt"));
		var (mods, real) = (InVortex(a_s), PluginsWritten(a_s) ? Lines(a_s.PluginsTxt, '*') : null);
		// (the mod Vortex deploys last wins, and stands first in this list; one it does not hold yet stands before them all)
		// (an output the run took away again - its folder and its line - stays out though Vortex still holds it: Push takes it out there)
		var listed = Lines(modlist, '+').Select(m => m.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
		var takenOut = TakenOut(a_s).Select(m => m.Folder).Concat(level.Mods.Keys.Where(_ => a_final)).Where(m => !listed.Contains(m)).ToHashSet(StringComparer.OrdinalIgnoreCase);
		var last = mods.Select((m, i) => (m.Name, i)).ToDictionary(m => m.Name, m => m.i, StringComparer.OrdinalIgnoreCase);
		var nowMods = Merge(Lines(modlist, '+'), [.. mods.Where(m => !takenOut.Contains(m.Name))], level.Mods).OrderByDescending(m => last.GetValueOrDefault(m.Name, int.MaxValue));
		// (an empty list gets a line too: a file with nothing in it is what a power cut leaves)
		static string Text(IEnumerable<string> a_lines) => string.Concat(a_lines.DefaultIfEmpty("# none in Vortex").Select(l => l + "\r\n"));
		Put(modlist, Text(nowMods.Select(m => (m.On ? '+' : '-') + m.Name)), Files.Utf8);
		if (real == null) {
			SaveLevel(a_s, mods, level.Plugins.Select(p => (p.Key, p.Value)));
			return;
		}
		// the plugins stand in Vortex's order, with the ticks a run set and Vortex does not hold yet
		var ticks = Lines(plugins, '*');
		var known = ticks.Select(p => p.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
		var merged = Merge(ticks, [.. real.Where(p => !a_final || known.Contains(p.Name) || !level.Plugins.ContainsKey(p.Name))], level.Plugins);
		var order = real.Select(r => r.Name).ToList();
		var inOrder = merged.OrderBy(p => order.FindIndex(o => o.Equals(p.Name, StringComparison.OrdinalIgnoreCase)) is >= 0 and var i ? i : int.MaxValue).ToList();
		Put(plugins, Text(inOrder.Select(p => (p.On ? "*" : "") + p.Name)), Files.AnsiEncoding);
		Put(Path.Combine(dir, "loadorder.txt"), Text(inOrder.Select(p => p.Name)), Files.Utf8);
		SaveLevel(a_s, mods, real);
	}

	static void Put(string a_file, string a_text, System.Text.Encoding a_how)
	{
		var bytes = Files.EncodeText(a_text, a_how);
		if (!File.Exists(a_file) || !Files.ReadShared(a_file).AsSpan().SequenceEqual(bytes)) {
			Files.WriteAtomic(a_file, bytes);
		}
	}

	void SaveLevel(State a_s, IEnumerable<(string Name, bool On)> a_mods, IEnumerable<(string Name, bool On)> a_plugins)
	{
		static Dictionary<string, bool> D(IEnumerable<(string Name, bool On)> a_l) => a_l.DistinctBy(x => x.Name, StringComparer.OrdinalIgnoreCase).ToDictionary(x => x.Name, x => x.On);
		Files.WriteAtomic(LevelFile(a_s), JsonSerializer.Serialize(new Level(D(a_mods), D(a_plugins))));
	}

	// what the player switched in Vortex since both were level, into the lists here
	public void Pull(string a_profile)
	{
		var s = ReadOf(a_profile);
		Pull(s);
		if (!Directory.Exists(DataOf(s))) {
			return;
		}
		if (!File.Exists(ChangedFile)) {
			Files.WriteAtomic(ChangedFile, JsonSerializer.Serialize(Unlevel(s).Select(f => f.Rel).ToList()));
		}
	}

	// ---- Vortex asks the player about each deployed file whose copy in the mod or in Data changed outside it

	static List<(string Rel, string Own, string InData, bool OwnThere, bool DataThere)> Unlevel(State a_s, List<(string Rel, string Own, DateTime? At)>? a_record = null)
	{
		var data = DataOf(a_s);
		var deployed = ByPlace(a_record ?? Record(a_s));
		// (nearly every file is level: told by the folders' lists, and only what they do not settle is opened)
		var lists = new System.Collections.Concurrent.ConcurrentDictionary<string, Lazy<Dictionary<string, (uint Disk, long Number)>>>(StringComparer.OrdinalIgnoreCase);
		(uint Disk, long Number) Of(string a_file) => lists.GetOrAdd(Path.GetDirectoryName(a_file)!, d => new(() => Files.Numbers(d))).Value.GetValueOrDefault(Path.GetFileName(a_file));
		return [.. deployed.AsParallel().Select(d => (Rel: d.Key, Own: d.Value, InData: Path.Combine(data, d.Key)))
			.Where(d => Of(d.Own) is var own && (own.Number == 0 || own != Of(d.InData)))
			.Select(d => (d.Rel, d.Own, d.InData, OwnThere: File.Exists(d.Own), DataThere: File.Exists(d.InData)))
			.Where(d => d.OwnThere != d.DataThere || (d.OwnThere && !SameFile(d.Own, d.InData)))];
	}

	// what the run changed is brought level here, by the mod's own copy; what was so before the run stays Vortex's question
	void Settle(State a_s, RunLog a_log, CancellationToken a_ct)
	{
		if (!File.Exists(ChangedFile)) {
			return;
		}
		// (a deploy of the player's writes its record last: read before that, a mod just switched off still has its files in it, and each would be
		// linked into Data again, where no record names it)
		Asked(a_s, "rest", "ok", DeployWait, a_ct);
		var before = (JsonSerializer.Deserialize<List<string>>(Files.ReadShared(ChangedFile)) ?? []).ToHashSet(StringComparer.OrdinalIgnoreCase);
		var record = Record(a_s);
		var changed = Unlevel(a_s, record).Where(f => !before.Contains(f.Rel)).ToList();
		if (changed.Count == 0) {
			return;
		}
		var (times, deploy) = (Times(record), DeployedAt(a_s));
		foreach (var f in changed) {
			var replaced = f.DataThere && Replaced(f.InData, times.GetValueOrDefault(f.Rel), deploy);
			if (replaced && NotOfTheStep(new FileInfo(f.InData), true)) {
				// (put there once the run was cut off: Vortex's question too)
				continue;
			}
			// (another file than the one deployed may be the player's own, and stands nowhere else)
			if (replaced) {
				var kept = Files.FreeFile(Path.Combine(Folder, "set aside", f.Rel));
				Directory.CreateDirectory(Path.GetDirectoryName(kept)!);
				Files.Move(f.InData, kept);
				a_log.Warn($"{f.Rel} was changed in the game's Data folder since Vortex's last deploy - the mod's file is back in its place, the changed one is kept: {kept}");
			} else if (f.DataThere) {
				TakeOut(f.InData);
			}
			if (f.OwnThere) {
				Directory.CreateDirectory(Path.GetDirectoryName(f.InData)!);
				PutLink(f.InData, f.Own);
			}
		}
	}

	// a file of Data is no longer the one Vortex deployed: Vortex's own test, its time against the recorded one (a link's time is
	// its own and tells nothing). Without a recorded time, one written after the deploy
	static bool Replaced(string a_file, DateTime? a_recorded, DateTime a_deploy)
	{
		var f = new FileInfo(a_file);
		if (f.Attributes.HasFlag(FileAttributes.ReparsePoint)) {
			return false;
		}
		return a_recorded is { } at ? (f.LastWriteTimeUtc - at).Duration() >= TimeSpan.FromSeconds(1) : f.LastWriteTimeUtc > a_deploy;
	}

	static Dictionary<string, DateTime?> Times(List<(string Rel, string Own, DateTime? At)> a_record)
	{
		var times = new Dictionary<string, DateTime?>(StringComparer.OrdinalIgnoreCase);
		foreach (var (rel, _, at) in a_record) {
			times[rel] = at;
		}
		return times;
	}

	static DateTime DeployedAt(State a_s) => File.GetLastWriteTimeUtc(Path.Combine(DataOf(a_s), "vortex.deployment.json"));

	static void TakeOut(string a_file)
	{
		if (File.Exists(a_file)) {
			Files.Delete(a_file);
		}
	}

	static void PutLink(string a_new, string a_own)
	{
		if (!CreateHardLink(Long(a_new), Long(a_own), 0)) {
			Files.Copy(a_own, a_new, true);
		}
	}

	// (Windows' own calls take a path of 260 characters and more only in this form)
	static string Long(string a_path) => a_path.StartsWith(@"\\", StringComparison.Ordinal) ? a_path : @"\\?\" + Path.GetFullPath(a_path);

	// the run's end: the next one looks at the files anew, and an answer nobody waited for any more goes
	public void Ended()
	{
		Files.TryDelete(ChangedFile);
		foreach (var late in Directory.GetFiles(Folder, "done *.txt").Concat(Directory.GetFiles(Folder, "wait *.txt"))) {
			Files.TryDelete(late);
		}
	}

	// the lists here into Vortex, its files deployed into the game folder; true once Vortex holds every switch
	public void Push(string a_profile, RunLog a_log, CancellationToken a_ct)
	{
		var s = ReadOf(a_profile);
		// (Vortex stays open: what the player switched there since both were level is no difference to be sent)
		Pull(s, true);
		var dir = Dir(s);
		var ids = s.Mods.Where(m => m.Folder != "").DistinctBy(m => m.Folder, StringComparer.OrdinalIgnoreCase).ToDictionary(m => m.Folder, m => (m.Id, m.On), StringComparer.OrdinalIgnoreCase);
		var wanted = Lines(Path.Combine(dir, "modlist.txt"), '+');
		foreach (var m in wanted.Where(m => !ids.ContainsKey(m.Name) && Directory.Exists(Path.Combine(s.Staging, m.Name)))) {
			ids[m.Name] = (Asked(s, "add " + m.Name, "added ", AnswerWait, a_ct), false);
			a_log.Detail($"Vortex: the output mod {m.Name} added");
		}
		// (one Vortex had when both were level and the list has lost - an undo took its line out - is off)
		var gone = ReadLevel(s).Mods.Keys.Where(n => ids.ContainsKey(n) && !wanted.Any(w => w.Name.Equals(n, StringComparison.OrdinalIgnoreCase))).Select(n => (Name: n, On: false)).ToList();
		var switched = 0;
		foreach (var (name, on) in wanted.Concat(gone).Where(m => ids.TryGetValue(m.Name, out var v) && v.On != m.On)) {
			Asked(s, $"mod {(on ? 1 : 0)} {ids[name].Id}", "ok", AnswerWait, a_ct);
			++switched;
		}
		SayWhoWins(s, wanted.Where(m => m.On && ids.ContainsKey(m.Name)).ToDictionary(m => m.Name, m => ids[m.Name].Id, StringComparer.OrdinalIgnoreCase), a_log, a_ct);
		Settle(s, a_log, a_ct);
		// always deployed: an output a tool wrote into its mod reaches the game folder only this way
		var sw = AwakeClock.Begin();
		if (Asked(s, "deploy", "deployed", DeployWait, a_ct) is { Length: > 0 } missed) {
			a_log.Warn($"Vortex deployed {missed} - its notice says why; until it can place them, the game folder lacks them or holds an older copy");
		}
		a_log.Detail($"Vortex: {switched} mod(s) switched, deployed in {sw.Elapsed.TotalSeconds:0} s");
		// an output mod the undo took away again: out of Vortex's list too, now that its files are out of the game folder
		foreach (var name in TakenOut(s).Select(m => m.Folder).Where(n => ids.ContainsKey(n) && !wanted.Any(w => w.Name.Equals(n, StringComparison.OrdinalIgnoreCase)))) {
			var said = Asked(s, "drop " + ids[name].Id, "", AnswerWait, a_ct);
			a_log.Detail(said == "ok" ? $"Vortex: {name} taken out of its list" : $"Vortex: {name} stays in its list, switched off ({said})");
			if (said == "ok") {
				ids.Remove(name);
			}
		}
		OrderPlugins(s, a_ct);
		var ticks = Lines(Path.Combine(dir, "plugins.txt"), '*');
		var real = Lines(s.PluginsTxt, '*').ToDictionary(p => p.Name, p => p.On, StringComparer.OrdinalIgnoreCase);
		var off = ticks.Where(p => (real.TryGetValue(p.Name, out var on) && on) != p.On && File.Exists(Path.Combine(s.GameDir, "Data", p.Name))).ToList();
		foreach (var p in off) {
			Asked(s, $"plugin {(p.On ? 1 : 0)} {p.Name}", "ok", AnswerWait, a_ct);
		}
		// Vortex writes its plugin list a moment later
		var now = real;
		for (var w = AwakeClock.Begin(); off.Count > 0 && w.Elapsed < PluginsWait;) {
			now = Lines(s.PluginsTxt, '*').ToDictionary(p => p.Name, p => p.On, StringComparer.OrdinalIgnoreCase);
			off.RemoveAll(p => (now.TryGetValue(p.Name, out var on) && on) == p.On);
			if (off.Count > 0 && a_ct.WaitHandle.WaitOne(500)) {
				a_ct.ThrowIfCancellationRequested();
			}
		}
		if (off.Count > 0) {
			throw new StepFailedException($"Vortex did not switch {off.Count} plugin(s) ({string.Join(", ", off.Take(3).Select(p => p.Name))}) - open its Plugins page, then run again from this step");
		}
		SaveLevel(s, wanted.Where(m => ids.ContainsKey(m.Name)), now.Select(p => (p.Key, p.Value)));
	}

	// ---- who wins: Vortex has no order of mods. Of two that share a file a rule says which one's is deployed; without one the winner is
	// left to chance, and Vortex refuses to start the game (its "Unresolved Conflict")

	// a folder's files and folders by name, down to the last: what an output holds
	sealed class Tree
	{
		public HashSet<string> Files { get; } = new(StringComparer.OrdinalIgnoreCase);
		public Dictionary<string, Tree> Dirs { get; } = new(StringComparer.OrdinalIgnoreCase);

		public static Tree Of(DirectoryInfo a_dir)
		{
			var tree = new Tree();
			foreach (var e in a_dir.EnumerateFileSystemInfos()) {
				if (e is DirectoryInfo d) {
					tree.Dirs[e.Name] = Of(d);
				} else if (!e.Name.Equals("meta.ini", StringComparison.OrdinalIgnoreCase)) {
					// (that one Vortex never deploys)
					tree.Files.Add(e.Name);
				}
			}
			return tree;
		}

		// a_dir holds one of these files at the same place (only folders both have are read)
		public bool Shares(DirectoryInfo a_dir)
		{
			var deeper = new List<(Tree Tree, DirectoryInfo Dir)>();
			foreach (var e in a_dir.EnumerateFileSystemInfos()) {
				if (e is not DirectoryInfo d) {
					if (Files.Contains(e.Name)) {
						return true;
					}
				} else if (Dirs.TryGetValue(e.Name, out var mine)) {
					deeper.Add((mine, d));
				}
			}
			return deeper.Any(x => x.Tree.Shares(x.Dir));
		}
	}

	sealed record Wins(string Mod, List<string> Over);

	// Each output that is on wins over every mod it shares a file with, but for the outputs of later steps, which were built from it.
	// Worked out from what is there each time: another build has other files, an undo brings the old ones back
	void SayWhoWins(State a_s, Dictionary<string, string> a_on, RunLog a_log, CancellationToken a_ct)
	{
		var elsewhere = a_s.Mods.Where(m => m.Folder != "" && !string.IsNullOrEmpty(m.Type)).Select(m => m.Folder).ToHashSet(StringComparer.OrdinalIgnoreCase);
		var there = a_on.Keys.Where(m => !elsewhere.Contains(m) && Directory.Exists(Path.Combine(a_s.Staging, m))).ToList();
		var outs = Outputs.Where(o => there.Contains(o, StringComparer.OrdinalIgnoreCase)).ToList();
		var wins = new List<Wins>();
		for (var i = 0; i < outs.Count; ++i) {
			var tree = Tree.Of(new DirectoryInfo(Path.Combine(a_s.Staging, outs[i])));
			var notOver = outs.Skip(i).ToHashSet(StringComparer.OrdinalIgnoreCase);
			try {
				wins.Add(new(a_on[outs[i]], [.. there.Where(m => !notOver.Contains(m)).AsParallel().AsOrdered()
					.Where(m => tree.Shares(new DirectoryInfo(Path.Combine(a_s.Staging, m)))).Select(m => a_on[m])]));
			} catch (AggregateException e) {
				// (a mod's folder that cannot be read is said as that: whoever asked knows such a fault, and not the wrapping it comes in)
				System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(e.Flatten().InnerExceptions[0]);
			}
		}
		if (wins.Count > 0) {
			Asked(a_s, "rules " + JsonSerializer.Serialize(wins, Json), "ok", AnswerWait, a_ct);
			a_log.Detail($"Vortex: {wins.Count} output(s) win over {wins.Sum(w => w.Over.Count)} mod(s) with the same files");
		}
	}

	sealed record Order(string Plugin, string After);

	string OrderFile => Path.Combine(Folder, "plugin rules.json");

	// Vortex sorts the plugins by LOOT's list, which puts most outputs where their authors want them. Of two it has no word on (PGPatcher's
	// and Synthesis's) either may come first; the later step's was built with the earlier one's loaded, so it loads after it. A rule is
	// made only where the sorting has them the other way round. (A master never loads after a plugin that is none)
	void OrderPlugins(State a_s, CancellationToken a_ct)
	{
		List<Order> had;
		try {
			had = File.Exists(OrderFile) ? JsonSerializer.Deserialize<List<Order>>(Files.ReadShared(OrderFile), Json) ?? [] : [];
		} catch (JsonException) {
			had = [];
		}
		var place = Lines(a_s.PluginsTxt, '*').Select((p, i) => (p.Name, i)).ToDictionary(p => p.Name, p => p.i, StringComparer.OrdinalIgnoreCase);
		var ours = Outputs.SelectMany((o, i) => Plugins.InMod(Path.Combine(a_s.Staging, o)).Select(p => (Name: p, Step: i, File: Path.Combine(a_s.Staging, o, p))))
			.DistinctBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ToList();
		bool There(string a_name) => ours.Any(p => p.Name.Equals(a_name, StringComparison.OrdinalIgnoreCase));
		var want = had.Where(h => There(h.Plugin) && There(h.After)).ToList();
		var known = ours.Where(p => place.ContainsKey(p.Name)).ToList();
		foreach (var late in known) {
			foreach (var early in known.Where(e => e.Step < late.Step && place[e.Name] > place[late.Name] && Plugins.IsMaster(e.File) == Plugins.IsMaster(late.File))) {
				want.Add(new(late.Name, early.Name));
			}
		}
		if (want.Count != had.Count || want.Count > want.Intersect(had).Count()) {
			Asked(a_s, "order " + JsonSerializer.Serialize(want.Distinct(), Json), "ok", DeployWait, a_ct);
		}
	}

	// ---- questions to the extension

	public static TimeSpan AnswerWait { get; set; } = TimeSpan.FromSeconds(30);
	// a deploy writes every ticked mod's files into the game folder, and Vortex may ask the player something first
	public static TimeSpan DeployWait { get; set; } = TimeSpan.FromMinutes(15);
	public static TimeSpan PluginsWait { get; set; } = TimeSpan.FromSeconds(30);

	// told what Vortex asks the player while the run waits for it ("" = nothing any more)
	public Action<string>? WaitsForPlayer { get; set; }

	// how long Vortex may be gone from the list of programs before a wait for it ends (its update starts it anew)
	public static TimeSpan ClosedWait { get; set; } = TimeSpan.FromSeconds(10);

	// how long a question of Vortex's own counts as open with no new sign of it (a sign comes every two seconds)
	public static TimeSpan SignWait { get; set; } = TimeSpan.FromSeconds(30);

	// the answer without a_begins in front; any other answer, or none in time, ends the step with its words. The time counts from Vortex's
	// last sign: a big deploy may take as long as it needs while it moves on, and a question of Vortex's own is told to the player. a_s: the
	// state the question was worked out from - with another profile active by now the extension does nothing
	string Asked(State a_s, string a_what, string a_begins, TimeSpan a_wait, CancellationToken a_ct)
	{
		// (a list of rules is thousands of mods long, and no player reads it: its name says what was asked)
		var told = a_what.IndexOf(" [{", StringComparison.Ordinal) is > 0 and var list ? a_what[..list] : a_what;
		var id = Guid.NewGuid().ToString("N")[..12];
		var (ask, done, waits) = (Path.Combine(Folder, $"ask {id}.txt"), Path.Combine(Folder, $"done {id}.txt"), Path.Combine(Folder, $"wait {id}.txt"));
		var (at, asks, written) = ("", "", DateTime.MinValue);
		var open = AwakeClock.Begin();
		var look = AwakeClock.Begin();
		var lives = AwakeClock.Begin();
		Files.WriteAtomic(ask, $"in {a_s.ProfileId}\n{a_what}");
		try {
			for (var sw = AwakeClock.Begin(); sw.Elapsed < a_wait;) {
				if (File.Exists(done)) {
					var said = Files.ReadSharedText(done).Trim();
					Files.TryDelete(done);
					return said.StartsWith(a_begins, StringComparison.Ordinal) ? said[a_begins.Length..].Trim() :
						throw new StepFailedException($"Vortex refused \"{told}\": {said}");
				}
				if (look.Elapsed > TimeSpan.FromSeconds(1)) {
					look.Restart();
					var (now, stamp) = Sign(waits);
					if (now != "" && stamp != written) {
						written = stamp;
						lives.Restart();
						if (now != at) {
							at = now;
							sw.Restart();
							var said = now.StartsWith("asks ", StringComparison.Ordinal) ? now[5..] : "";
							if (said != asks) {
								asks = said;
								WaitsForPlayer?.Invoke(said == "" ? "" : $"Vortex asks something (\"{said}\") - answer it there, the run goes on after it");
							}
						}
					}
					if (asks != "" && lives.Elapsed > SignWait) {
						// (Vortex was started anew: the question is gone with the one that asked it, and what is open there now is no answer to it)
						(at, asks) = ("", "");
						WaitsForPlayer?.Invoke("");
					}
					if (asks != "") {
						// (nothing else goes on in Vortex until it is answered, a put-back neither)
						sw.Restart();
					}
					if (OpenProbe()) {
						open.Restart();
					} else if (open.Elapsed > ClosedWait) {
						throw new StepFailedException($"Vortex was closed while the run waited for it (\"{told}\") - open it on Skyrim Special Edition, then run again from this step");
					}
				}
				if (a_ct.WaitHandle.WaitOne(200)) {
					a_ct.ThrowIfCancellationRequested();
				}
			}
		} finally {
			Files.TryDelete(ask);
			Files.TryDelete(waits);
			if (asks != "") {
				WaitsForPlayer?.Invoke("");
			}
		}
		throw new StepFailedException($"Vortex gave no answer for {(a_wait.TotalMinutes >= 1 ? $"{a_wait.TotalMinutes:0} minutes" : $"{a_wait.TotalSeconds:0} seconds")} (\"{told}\") - " +
			(asks != "" ? $"it asks something (\"{asks}\"): answer it there" : "is it open, with Tool Runner's extension on?"));
	}

	// what the extension says it is at, and when it said so: written anew every two seconds, the same words too
	static (string Text, DateTime At) Sign(string a_file)
	{
		try {
			return File.Exists(a_file) ? (Files.ReadSharedText(a_file).Trim(), File.GetLastWriteTimeUtc(a_file)) : ("", default);
		} catch (IOException) {
			// (written this moment)
			return ("", default);
		}
	}

	// ---- what a tool writes into the game's Data folder

	// how Data stood before the start, on the disk too: after a crash the put-back collects by it
	sealed record DataBefore(Dictionary<string, long[]> Files, List<string> Dirs, List<string> Given);

	Dictionary<string, (long Length, DateTime At)>? _before;
	HashSet<string> _dirsBefore = [];
	// what stood in the overwrite and was put into Data for this start: it goes back there after it
	readonly HashSet<string> _given = new(StringComparer.OrdinalIgnoreCase);

	// folders a step watches in the overwrite while the game writes them (by its step): joined to Data for the start
	static readonly (string Step, string Name)[] Watched = [("shaders", "ShaderCache"), ("grass", "Grass")];

	// the empty file Vortex keeps in a folder it made
	const string Placeholder = "__folder_managed_by_vortex";

	// Vortex's own files in Data: its records, that mark, and a file of the game's or the player's it set aside for a mod's and puts back
	// when that mod goes. One of them can come while a tool runs, when the player deploys meanwhile
	static bool IsVortexs(string a_name) => a_name.StartsWith("vortex.deployment", StringComparison.OrdinalIgnoreCase) || a_name.Equals(Placeholder, StringComparison.OrdinalIgnoreCase) ||
		a_name.EndsWith(".vortex_backup", StringComparison.OrdinalIgnoreCase);

	// Set for a put-back. Into: where the files of a tool that was cut off go - in the overwrite they would end up as loose files in Data. From,
	// Until: when the step began and when the run was last alive. Any program writes into Data, so what is older or later is not known to be the
	// tool's and stays where it stands (Mod Organizer's overwrite has the same bounds: Runner.MoveNewOverwrite)
	public sealed record CutOffStep(string Into, DateTime From, DateTime Until);
	public CutOffStep? CutOff { get; set; }

	// the files of Data the last put-back left where they stand for that
	public IReadOnlyList<string> LeftThere { get; private set; } = [];

	// (a file that stood there before counts by when it was changed alone: a copy put in its place can carry an old date)
	bool NotOfTheStep(FileInfo a_file, bool a_known) => CutOff is { } c && (a_file.LastWriteTimeUtc > c.Until || a_file.CreationTimeUtc > c.Until ||
		(!a_known && a_file.LastWriteTimeUtc < c.From && a_file.CreationTimeUtc < c.From));

	// the deployed files the last tool wrote into where they stand: Data and the mod hold one file, so the mod's own is changed
	public IReadOnlyList<string> WrittenInto { get; private set; } = [];

	static bool Holds(string a_dir) => Directory.Exists(a_dir) && Files.Under(a_dir).Any(f => !f.Name.Equals(Placeholder, StringComparison.OrdinalIgnoreCase));

	static string DataOf(State a_s) => Path.Combine(a_s.GameDir, "Data");

	// what a tool or the game left in the overwrite and no output took goes back where it was written. a_over: for a start, in place
	// of a deployed file too (as Mod Organizer's overwrite wins)
	public void GiveBack(bool a_over = false)
	{
		var s = Read();
		var data = DataOf(s);
		Unjoin(data);
		if (a_over) {
			// (before a folder is made for what is given: that one goes again with it)
			_dirsBefore = FoldersUnder(data).ToHashSet(StringComparer.OrdinalIgnoreCase);
		}
		if (Directory.Exists(Overwrite)) {
			// (a watched folder stays here for a start: it is joined to Data whole)
			var stay = !a_over ? [] : Watched.Where(w => !Holds(Path.Combine(data, w.Name))).Select(w => Path.Combine(Overwrite, w.Name)).ToList();
			var give = Files.Under(Overwrite).Where(f => !stay.Any(d => Files.IsUnder(f.FullName, d))).ToList();
			if (a_over && give.Count > 0) {
				// (only a mod's own copy is given way to: a file no mod holds, or one changed since its deploy, stands nowhere else)
				var deployed = Deployed(s);
				give.RemoveAll(f => Path.GetRelativePath(Overwrite, f.FullName) is var rel && Path.Combine(data, rel) is var there && File.Exists(there) &&
					!(deployed.TryGetValue(rel, out var own) && File.Exists(own) && SameFile(own, there)));
				_given.UnionWith(give.Select(f => Path.GetRelativePath(Overwrite, f.FullName)));
				if (give.Count > 0) {
					_before = Stand(data);
					SaveBefore();
				}
			}
			foreach (var f in give) {
				var to = Path.Combine(data, Path.GetRelativePath(Overwrite, f.FullName));
				if (a_over || !File.Exists(to)) {
					Directory.CreateDirectory(Path.GetDirectoryName(to)!);
					// (never written into the file that stands there: it is the mod's own copy too)
					TakeOut(to);
					Files.Move(f.FullName, to);
				}
			}
		}
	}

	// (a link of the player's to another folder is named and not gone into, as Files.Under does: one to a folder above itself would never end)
	static FileSystemEnumerable<string> FoldersUnder(string a_dir) => new(a_dir, (ref FileSystemEntry a_e) => a_e.ToFullPath(), new() { RecurseSubdirectories = true, AttributesToSkip = 0, IgnoreInaccessible = false }) {
		ShouldIncludePredicate = (ref FileSystemEntry a_e) => a_e.IsDirectory,
		ShouldRecursePredicate = (ref FileSystemEntry a_e) => (a_e.Attributes & FileAttributes.ReparsePoint) == 0,
	};

	static Dictionary<string, (long Length, DateTime At)> Stand(string a_data) =>
		Files.Under(a_data).ToDictionary(f => Path.GetRelativePath(a_data, f.FullName), f => (f.Length, f.LastWriteTimeUtc), StringComparer.OrdinalIgnoreCase);

	// a file of Data as a program finds it there: the mod's own copy where Vortex deployed one that is still the same, else the file in
	// Data - a tool the player started by hand leaves its files there, in no mod (null: there is none)
	public string? Seen(string a_rel)
	{
		var s = Read();
		var there = Path.Combine(DataOf(s), a_rel);
		return !File.Exists(there) ? null : Deployed(s).TryGetValue(a_rel, out var own) && File.Exists(own) && SameFile(own, there) ? own : there;
	}

	// the files of Data's a_folders (and the plugins a_files) that no mod holds, each with its path in Data
	public List<(string File, string Rel)> Loose(IEnumerable<string> a_folders, params string[] a_files)
	{
		var s = Read();
		var (data, deployed) = (DataOf(s), Deployed(s));
		return [.. a_folders.Select(f => Path.Combine(data, f)).Where(Directory.Exists).SelectMany(Files.Under).Select(f => f.FullName)
			.Concat(a_files.Select(f => Path.Combine(data, f)).Where(File.Exists))
			.Select(f => (f, Path.GetRelativePath(data, f))).Where(f => !IsVortexs(Path.GetFileName(f.f)) && !deployed.ContainsKey(f.Item2))];
	}

	// The files of a folder of Data that are in no mod (the game wrote them as it was played), into the overwrite: a step that builds the
	// folder anew keeps them with the run, as it does with Mod Organizer's. Left in Data, they would stand beside the new build and be read
	// with it. How many there were
	public int TakeIn(string a_folder)
	{
		var data = DataOf(Read());
		if (!Directory.Exists(Path.Combine(data, a_folder)) || Files.IsLink(Path.Combine(data, a_folder))) {
			return 0;
		}
		var loose = Loose([a_folder]);
		foreach (var (file, rel) in loose) {
			var to = Path.Combine(Overwrite, rel);
			Directory.CreateDirectory(Path.GetDirectoryName(to)!);
			Files.Move(file, to, true);
		}
		return loose.Count;
	}

	// a mod's page on Nexus (null: it came from elsewhere, or nothing can be told now)
	public string? NexusPage(string a_mod)
	{
		try {
			return Read().Mods.Find(m => m.Folder.Equals(a_mod, StringComparison.OrdinalIgnoreCase))?.Nexus?.Split('/') is [var game, var id] ? LodGuide.PageOf(game, id) : null;
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException) {
			return null;
		}
	}

	// the plugin list the game reads, which Vortex keeps
	public string PluginsTxt => Read().PluginsTxt;

	// What the start at work has written into a folder of Data so far, before it is collected. A folder that is joined to the overwrite
	// has none: its files stand there at once
	public IEnumerable<FileInfo> Written(string a_folder)
	{
		var data = DataOf(Read());
		var dir = Path.Combine(data, a_folder);
		return _before is not { } before || Joined(data, a_folder) || !Directory.Exists(dir) ? [] :
			Files.Under(dir).Where(f => !IsVortexs(f.Name) && !(before.TryGetValue(Path.GetRelativePath(data, f.FullName), out var was) && was == (f.Length, f.LastWriteTimeUtc)));
	}

	// before a tool or the game starts: Data as it stands
	public void Look()
	{
		GiveBack(true);
		var data = DataOf(Read());
		Directory.CreateDirectory(Overwrite);
		_before = Stand(data);
		SaveBefore();
		foreach (var name in Watched.Select(w => w.Name)) {
			var there = Path.Combine(data, name);
			if (Directory.Exists(there)) {
				if (Files.IsLink(there) || Holds(there)) {
					continue;
				}
				Directory.Delete(there, true);
			}
			Directory.CreateDirectory(Path.Combine(Overwrite, name));
			if (!Files.Junction(there, Path.Combine(Overwrite, name))) {
				// (its files are collected after the start all the same; the empty folder goes)
				Unjoin(data);
			}
		}
	}

	// after it: each file it made goes into the overwrite folder, as Mod Organizer keeps it. A deployed file it wrote into where
	// it stands changed the mod's own copy (they are one file), as under Mod Organizer; one it replaced goes into the overwrite too,
	// and the mod's own file is put back in its place
	public int Collect()
	{
		// (a look after no tool at all finds nothing: what the last tool wrote into was told then)
		WrittenInto = [];
		LeftThere = [];
		// (known from the disk alone: the start it was for was cut off, and what is new in Data is half a tool's work)
		var alone = _before == null;
		var aside = alone ? CutOff?.Into : null;
		if (alone) {
			LoadBefore();
		}
		if (_before is not { } before) {
			return 0;
		}
		var s = Read();
		var data = DataOf(s);
		Unjoin(data);
		var record = Record(s);
		var (deployed, times, deploy) = (ByPlace(record), Times(record), DeployedAt(s));
		var moved = 0;
		var (into, left) = (new List<string>(), new List<string>());
		var from = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		foreach (var f in Files.Under(data).ToList()) {
			var rel = Path.GetRelativePath(data, f.FullName);
			var known = before.TryGetValue(rel, out var was);
			var same = known && was == (f.Length, f.LastWriteTimeUtc);
			if (IsVortexs(f.Name) || (same && !_given.Contains(rel))) {
				continue;
			}
			if (deployed.TryGetValue(rel, out var own)) {
				if (!File.Exists(own) || SameFile(own, f.FullName)) {
					// (one that stands as Vortex recorded it was deployed anew meanwhile, by the player)
					if (known && !same && Replaced(f.FullName, times.GetValueOrDefault(rel), deploy)) {
						into.Add(rel);
					}
					continue;
				}
			} else if (known && !_given.Contains(rel)) {
				// a file of the game's or the player's that no mod holds: written where it stands under either manager
				continue;
			}
			// A deploy of the player's that is not over: Vortex writes its record after the last link. What a program makes has one name on the
			// disk, a deployed file two at least - more where the player gave the mod's file further names. (A copy that stands for a link that
			// could not be made has one as well, and is in the list of before as it stands)
			if (!same && Names(f.FullName) > 1) {
				continue;
			}
			// (with no put-back asked for, a mod's file replaced since a start nobody saw the end of can be the player's work: Vortex's question)
			if (!same && (aside != null ? NotOfTheStep(f, known) : alone && own != null)) {
				left.Add(rel);
				continue;
			}
			var to = aside == null || _given.Contains(rel) ? Path.Combine(Overwrite, rel) : Files.FreeFile(Path.Combine(aside, rel));
			Directory.CreateDirectory(Path.GetDirectoryName(to)!);
			Files.Move(f.FullName, to, true);
			if (own != null) {
				PutLink(f.FullName, own);
			}
			from.Add(Path.GetDirectoryName(f.FullName)!);
			++moved;
		}
		(WrittenInto, LeftThere) = (into, left);
		_before = null;
		_given.Clear();
		// the folders it made go with their files, deepest first and only while empty
		foreach (var d in from.SelectMany(d => Up(d, data)).Distinct(StringComparer.OrdinalIgnoreCase).Where(d => !_dirsBefore.Contains(d)).OrderByDescending(d => d.Length)) {
			if (Directory.Exists(d) && !Directory.EnumerateFileSystemEntries(d).Any()) {
				Directory.Delete(d);
			}
		}
		Files.TryDelete(BeforeFile);
		return moved;
	}

	void SaveBefore() => Files.WriteAtomic(BeforeFile, JsonSerializer.SerializeToUtf8Bytes(new DataBefore(
		(_before ?? []).ToDictionary(f => f.Key, f => new[] { f.Value.Length, f.Value.At.Ticks }), [.. _dirsBefore], [.. _given])));

	void LoadBefore()
	{
		try {
			if (!File.Exists(BeforeFile) || JsonSerializer.Deserialize<DataBefore>(Files.ReadShared(BeforeFile)) is not { } was) {
				return;
			}
			_before = was.Files.ToDictionary(f => f.Key, f => (f.Value[0], new DateTime(f.Value[1], DateTimeKind.Utc)), StringComparer.OrdinalIgnoreCase);
			_dirsBefore = was.Dirs.ToHashSet(StringComparer.OrdinalIgnoreCase);
			_given.UnionWith(was.Given);
		} catch (JsonException) {
			// (cut off as it was written: the start it was for never came)
		}
	}

	static IEnumerable<string> Up(string a_dir, string a_root)
	{
		for (var d = a_dir; d != null && d.Length > a_root.Length; d = Path.GetDirectoryName(d)) {
			yield return d;
		}
	}

	// Vortex's own record of its last deploy (null: none was made)
	static JsonDocument? Manifest(State a_s) => Manifest(Path.Combine(DataOf(a_s), "vortex.deployment.json"));

	static JsonDocument? Manifest(string a_file)
	{
		var f = a_file;
		try {
			return File.Exists(f) ? JsonDocument.Parse(Files.ReadShared(f)) : null;
		} catch (JsonException e) {
			throw new InvalidDataException("what Vortex wrote for Tool Runner does not read (its record of the last deploy: " + e.Message + ") - deploy once in Vortex, it offers its backup of it", e);
		}
	}

	static string? Method(State a_s)
	{
		using var doc = Manifest(a_s);
		return doc != null && doc.RootElement.TryGetProperty("deploymentMethod", out var how) ? how.GetString() : null;
	}

	// each file of Data that Vortex deployed, with the mod's copy it came from
	static Dictionary<string, string> Deployed(State a_s) => ByPlace(Record(a_s));

	static Dictionary<string, string> ByPlace(List<(string Rel, string Own, DateTime? At)> a_record)
	{
		var found = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		foreach (var (rel, own, _) in a_record) {
			found[rel] = own;
		}
		return found;
	}

	// ... and when that file was written, in milliseconds since 1970 as Vortex keeps it
	static List<(string Rel, string Own, DateTime? At)> Record(State a_s)
	{
		var found = new List<(string Rel, string Own, DateTime? At)>();
		// (a mod whose files belong beside the game's program - SKSE, ENB - has a record of its own there, its files under Data included)
		foreach (var other in Directory.Exists(a_s.GameDir) ? Directory.GetFiles(a_s.GameDir).Where(n => Path.GetFileName(n) is var name &&
			         name.StartsWith("vortex.deployment.", StringComparison.OrdinalIgnoreCase) && name.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) : []) {
			found.AddRange(Record(a_s, Manifest(other)).Where(r => r.Rel.StartsWith(@"Data\", StringComparison.OrdinalIgnoreCase)).Select(r => r with { Rel = r.Rel[5..] }));
		}
		found.AddRange(Record(a_s, Manifest(a_s)));
		return found;
	}

	static List<(string Rel, string Own, DateTime? At)> Record(State a_s, JsonDocument? a_doc)
	{
		var found = new List<(string Rel, string Own, DateTime? At)>();
		using var doc = a_doc;
		if (doc == null) {
			return found;
		}
		if (doc.RootElement.TryGetProperty("files", out var files) && files.ValueKind == JsonValueKind.Array) {
			foreach (var f in files.EnumerateArray()) {
				if (f.TryGetProperty("relPath", out var rel) && f.TryGetProperty("source", out var source) && rel.GetString() is { Length: > 0 } r && source.GetString() is { Length: > 0 } m) {
					r = r.Replace('/', '\\');
					var under = f.TryGetProperty("target", out var target) ? target.GetString() ?? "" : "";
					var at = f.TryGetProperty("time", out var time) && time.ValueKind == JsonValueKind.Number && time.TryGetDouble(out var ms) && ms is > 0 and < 253402300799000 ?
						DateTime.UnixEpoch.AddMilliseconds(ms) : (DateTime?)null;
					// (what a run brings level it deletes and moves: a name that leads out of the game's folder or the staging folder is none of Vortex's)
					if (Inside(Path.Combine(under, r)) && Inside(Path.Combine(m, r))) {
						found.Add((Path.Combine(under, r), Path.Combine(a_s.Staging, m, r), at));
					}
				}
			}
		}
		return found;
	}

	static bool Inside(string a_rel) => !Path.IsPathRooted(a_rel) && !(a_rel.Contains("..", StringComparison.Ordinal) && a_rel.Split('\\', '/').Contains(".."));

	// the copy of a file the game reads: the mod Vortex deployed it from (null: no mod's)
	public string? Winning(string a_rel) => Deployed(Read()).GetValueOrDefault(a_rel);

	void Unjoin(string a_data)
	{
		foreach (var name in Watched.Select(w => w.Name)) {
			var (join, own) = (Path.Combine(a_data, name), Path.Combine(Overwrite, name));
			if (Joined(a_data, name)) {
				// (the join alone: what it points at stays)
				Directory.Delete(join);
			}
			if (Directory.Exists(own) && !Files.Under(own).Any()) {
				Directory.Delete(own, true);
			}
		}
	}

	// Data's folder of that name is the run's own link into the overwrite (one the player made is never touched)
	bool Joined(string a_data, string a_name) => Path.Combine(a_data, a_name) is var link && Directory.Exists(link) && Files.IsLink(link) &&
		new DirectoryInfo(link).LinkTarget is { } to && Files.SamePath(to, Path.Combine(Overwrite, a_name));

	// ... and the one they did make there
	bool Theirs(string a_data, string a_name) => Path.Combine(a_data, a_name) is var link && Directory.Exists(link) && Files.IsLink(link) && !Joined(a_data, a_name);

	[LibraryImport("kernel32.dll", EntryPoint = "CreateHardLinkW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static partial bool CreateHardLink(string a_new, string a_there, nint a_none);

	[LibraryImport("kernel32.dll", SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static partial bool GetFileInformationByHandle(SafeFileHandle a_file, [Out] uint[] a_out);

	// under how many names a file stands on its disk (1 where the disk does not tell)
	static uint Names(string a_file)
	{
		// (BY_HANDLE_FILE_INFORMATION: 13 numbers, the names' count is the eleventh)
		var info = new uint[13];
		var told = false;
		Files.Retry(() => {
			using var h = File.OpenHandle(a_file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
			told = GetFileInformationByHandle(h, info);
		});
		return told ? info[10] : 1;
	}

	// one file under two names (a hard link, or a link that leads to it); by size and time where the disk numbers no files
	static bool SameFile(string a_a, string a_b)
	{
		if (Files.Id(a_a) is { } one && Files.Id(a_b) is { } other) {
			return one == other;
		}
		var (x, y) = (new FileInfo(a_a), new FileInfo(a_b));
		return x.Exists && y.Exists && (x.Length, x.LastWriteTimeUtc) == (y.Length, y.LastWriteTimeUtc);
	}

	// ---- the extension itself, in Vortex's plugins folder

	public static class Extension
	{
		static string There(string a_data) => Path.Combine(a_data, "plugins", "tool-runner");

		static string Text(string a_name)
		{
			using var s = typeof(Vortex).Assembly.GetManifestResourceStream(a_name) ?? throw new InvalidDataException("the Vortex extension is missing from the program");
			using var r = new StreamReader(s);
			return r.ReadToEnd();
		}

		static readonly (string File, string Resource)[] Parts = [("index.js", "VortexIndex"), ("info.json", "VortexInfo")];

		public static bool Present(string a_data) => Parts.All(p => File.Exists(Path.Combine(There(a_data), p.File)));

		public static bool IsCurrent(string a_data) => Present(a_data) && Parts.All(p => Files.ReadSharedText(Path.Combine(There(a_data), p.File)) == Text(p.Resource));

		// written whole; Vortex loads it at its next start. a_program: what its button there opens
		public static void Add(string a_data, string? a_program)
		{
			if (!Directory.Exists(a_data)) {
				throw new DirectoryNotFoundException($"Vortex has no data folder at {a_data} - start Vortex once, or pick the folder it was started with (--user-data)");
			}
			Directory.CreateDirectory(There(a_data));
			foreach (var (file, resource) in Parts) {
				Files.WriteAtomic(Path.Combine(There(a_data), file), Text(resource));
			}
			var folder = Path.Combine(a_data, "tool runner");
			Directory.CreateDirectory(folder);
			Files.WriteAtomic(Path.Combine(folder, "program.txt"), a_program ?? "");
		}

		// the folders of its data that can hold files of the player's
		static readonly string[] s_playersToo = ["overwrite", "set aside"];

		// What of this program's stands in a data folder of Vortex's and can go with the program's own data. What holds files of the player's stays
		// (a_kept): the ones no output took, and the edited ones set aside. An extension whose button opens another program is that one's
		public static List<string> ToRemove(string a_data, List<string> a_kept)
		{
			var folder = Path.Combine(a_data, "tool runner");
			var named = Path.Combine(folder, "program.txt");
			var opens = File.Exists(named) ? Files.ReadSharedText(named).Trim() : "";
			if (opens != "" && File.Exists(opens) && !(Environment.ProcessPath is { } own && Files.SamePath(opens, own))) {
				return [];
			}
			var found = new List<string>();
			if (Directory.Exists(There(a_data))) {
				found.Add(There(a_data));
			}
			if (Directory.Exists(folder)) {
				var stay = s_playersToo.Select(n => Path.Combine(folder, n)).Where(Holds).ToList();
				a_kept.AddRange(stay);
				found.AddRange(stay.Count == 0 ? [folder] : Directory.EnumerateFileSystemEntries(folder).Where(e => !stay.Contains(e, StringComparer.OrdinalIgnoreCase)));
			}
			return found;
		}
	}
}
