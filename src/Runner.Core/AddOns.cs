// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using ToolRunner.Steps;

namespace ToolRunner;

// A modder adds their patcher with one file in their own mod, <mod>\Tool Runner\<anything>.json, saying what it is, how to
// start it, what it makes and where it goes in the order. No code of theirs is loaded into this program. The player sees exactly what it will start
// and says yes once; a file - or the program it starts - that changes later is asked about again (a setting turns the question off). What the tool writes lands in overwrite, and goes
// into the add-on's own output mod, never another mod.
public sealed record AddOn(string File, string ModDir, string Name, string Author, string Page, string Program, string Arguments, string Output, int Minutes,
	string? Makes, string? Before, string? After, string Hash)
{
	public string Key => AddOns.KeyPrefix + Name;
	public string ProgramPath => Path.GetFullPath(Path.Combine(ModDir, Program));

	// the program as it stands now, for the question: what is allowed is this very file (its size and day help a player tell)
	string ProgramSaid(Func<FormattableString, string> a_say)
	{
		try {
			var f = new FileInfo(ProgramPath);
			return f.Exists ? "  " + a_say($"({(f.Length / 1024.0).ToString("#,0", InvariantCulture)} KB, last changed {f.LastWriteTime.ToString("yyyy-MM-dd", InvariantCulture)})") : "";
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			return "";
		}
	}

	// what the question to the player says
	public string Says(Func<FormattableString, string> a_say) => a_say($"{Name}, by {Author}.") + "\n\n" + a_say($"It starts:  {ProgramPath}") + ProgramSaid(a_say) +
		(Arguments == "" ? "" : "\n" + a_say($"With:  {Arguments}")) + "\n\n" +
		a_say($"What it writes goes into the add-on's output mod, {Output}. It runs as any program does: this program cannot stop one that writes somewhere else, so allow only an add-on that is trusted.") +
		(Page == "" ? "" : "\n\n" + a_say($"Its page: {Page}"));
}

public static class AddOns
{
	public const string KeyPrefix = "addon:";
	// the folder inside a modder's own mod: named after the program, under any name it had (an add-on made for an older name still counts)
	public const string FolderInMod = Brand.Name;

	public static bool IsFolderInMod(string? a_folderName) => Brand.Is(a_folderName);
	public const string NoAskSetting = "addonsNoAsk";
	const int Schema = 1;
	const int DefaultMinutes = 60, MostMinutes = 600, LongestName = 60;
	static readonly string[] AllowedKeys = ["schema", "name", "author", "page", "program", "arguments", "output", "minutes", "makes", "before", "after"];
	static readonly string[] Needed = ["name", "author", "program", "output"];
	static readonly string[] TextKeys = ["name", "author", "page", "program", "arguments", "output", "makes", "before", "after"];

	static string? Text(JsonObject a_o, string a_key) => a_o[a_key] is JsonValue v && v.TryGetValue<string>(out var s) ? s.Trim() : null;

	// What the player allows is the add-on file AND the program it starts, all of its code: one fingerprint over both. Over the file alone, a
	// mod update (or anything else that writes in that mod) could put another program under an unchanged file, and it ran at the
	// next Start with no question. A program that is not there adds nothing (the file's own problems say so).
	static string Hash(byte[] a_bytes, string? a_program = null)
	{
		using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
		sha.AppendData(a_bytes);
		if (a_program != null && File.Exists(a_program)) {
			var block = new byte[1 << 16];
			void Add(string a_file)
			{
				using var fs = new FileStream(a_file, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 1 << 16, FileOptions.SequentialScan);
				int n;
				while ((n = fs.Read(block, 0, block.Length)) > 0) {
					sha.AppendData(block, 0, n);
				}
			}
			Add(a_program);
			var folder = Path.GetDirectoryName(a_program)!;
			foreach (var more in CodeBeside(a_program)) {
				sha.AppendData(System.Text.Encoding.UTF8.GetBytes("\n" + Path.GetRelativePath(folder, more).ToUpperInvariant() + "\n"));
				Add(more);
			}
		}
		return Convert.ToHexString(sha.GetHashAndReset());
	}

	// The other files with code in the program's folder. A .NET program's .exe is a small starter that is the same for every
	// version: what it does stands in the .dll beside it, and a mod update that changed only that would be started without a
	// question
	static List<string> CodeBeside(string a_program) =>
		[.. Files.Under(Path.GetDirectoryName(a_program)!).Select(f => f.FullName).Where(f => Code.Any(e => f.EndsWith(e, StringComparison.OrdinalIgnoreCase)) && !Files.SamePath(f, a_program))
			.OrderBy(f => f, StringComparer.OrdinalIgnoreCase)];

	static readonly string[] Code = [".dll", ".exe", ".pyd", ".py", ".jar", ".bat", ".cmd", ".ps1", ".vbs", ".js", ".runtimeconfig.json", ".deps.json"];

	// The program's files held open (each with code in it) from the look at their bytes until it runs. Between the two (Mod Organizer may take minutes
	// to be ready) a mod update, or anything else that writes in that mod, could put another program under the name the
	// player allowed. While it is held nothing can write over, rename or delete it; reading and starting it stay possible,
	// and once it runs Windows itself holds the file.
	public static IDisposable Hold(string a_program)
	{
		var held = new Held();
		try {
			held.Files.Add(new FileStream(a_program, FileMode.Open, FileAccess.Read, FileShare.Read));
			foreach (var more in CodeBeside(a_program)) {
				held.Files.Add(new FileStream(more, FileMode.Open, FileAccess.Read, FileShare.Read));
			}
			return held;
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			held.Dispose();
			throw new StepFailedException($"its program could not be opened ({e.Message}) - is {Path.GetFileName(a_program)} still in its mod, and does nothing else hold it open?");
		}
	}

	sealed class Held : IDisposable
	{
		public List<FileStream> Files { get; } = [];

		public void Dispose()
		{
			foreach (var f in Files) {
				f.Dispose();
			}
			Files.Clear();
		}
	}

	static bool RelativeInside(string a_path) =>
		!Path.IsPathRooted(a_path) && !a_path.Replace('\\', '/').Split('/').Contains("..");

	static bool GoodFolderName(string a_name) => Setup.PlainName(a_name);

	// what is wrong with an add-on file, in plain words for its author (none = it is right); a_modDir: also look for the program there
	public static List<string> Problems(string a_text, string? a_modDir = null)
	{
		JsonObject? o;
		try {
			o = JsonNode.Parse(a_text, null, JsonRead.ByHand) as JsonObject;
		} catch (JsonException e) {
			return ["it is not valid JSON: " + e.Message];
		}
		if (o == null) {
			return ["it must be one JSON object, in curly brackets"];
		}
		var p = new List<string>();
		p.AddRange(o.Select(kv => kv.Key).Where(k => !AllowedKeys.Contains(k, StringComparer.Ordinal)).Select(k => $"\"{k}\" is not a key an add-on file has - a typing mistake?"));
		if (o["schema"] is not JsonValue sv || !sv.TryGetValue<int>(out var schema) || schema != Schema) {
			p.Add($"\"schema\" must be {Schema}");
		}
		// (a number or a list where a text belongs would be left out without a word, and the tool started without its arguments)
		var noText = TextKeys.Where(k => o[k] != null && Text(o, k) == null).ToList();
		p.AddRange(noText.Select(k => $"\"{k}\" must be a text in quotes"));
		foreach (var need in Needed.Where(k => string.IsNullOrEmpty(Text(o, k)) && !noText.Contains(k))) {
			p.Add($"\"{need}\" is missing from the file");
		}
		// (what is shown before it is allowed is one line for each: a line break in the author's name would write lines of its own
		// above the ones that say what starts, and a letter that turns the text round makes one ending read as another)
		p.AddRange(TextKeys.Where(k => Text(o, k) is { } t && t.Any(Setup.Misleads)).Select(k => $"\"{k}\" holds a line break or a letter that does not show"));
		if (Text(o, "name") is { Length: > 0 } name && (name.Length > LongestName || !GoodFolderName(name))) {
			p.Add($"\"name\" must be at most {LongestName} letters and make a good folder name");
		}
		if (Text(o, "output") is { Length: > 0 } output && !GoodFolderName(output)) {
			p.Add("\"output\" must make a good folder name: it names the mod the tool's files go into");
		}
		if (Text(o, "program") is { Length: > 0 } program) {
			if (!RelativeInside(program) || !program.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) {
				p.Add("\"program\" must be an .exe inside the mod, written from the mod's folder (for example \"tools/MyPatcher.exe\")");
			} else if (a_modDir != null && !File.Exists(Path.Combine(a_modDir, program))) {
				p.Add($"\"program\" names {program}, which is not in the mod");
			}
		}
		if (Text(o, "makes") is { Length: > 0 } makes && !RelativeInside(makes)) {
			p.Add("\"makes\" must be a file the tool writes, from the game's Data folder (for example \"MyPatch.esp\")");
		}
		if (Text(o, "page") is { Length: > 0 } page && !page.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) {
			p.Add("\"page\" must be an https:// link");
		}
		if (o["minutes"] != null && (o["minutes"] is not JsonValue mv || !mv.TryGetValue<int>(out var minutes) || minutes < 1 || minutes > MostMinutes)) {
			p.Add($"\"minutes\" must be a number from 1 to {MostMinutes}: how long the tool may take");
		}
		foreach (var place in new[] { "before", "after" }) {
			if (Text(o, place) is { Length: > 0 } step && !StepCatalog.DefaultOrder.Contains(step, StringComparer.Ordinal)) {
				p.Add($"\"{place}\" names {step}, which is no step (they are: {string.Join(", ", StepCatalog.DefaultOrder)})");
			}
		}
		return p;
	}

	// null when the file has problems
	public static AddOn? Read(string a_file, string a_modDir) => Read(a_file, a_modDir, File.ReadAllBytes(a_file), null);

	// a_problems: what Problems said of these very bytes already (null: asked here)
	static AddOn? Read(string a_file, string a_modDir, byte[] a_bytes, List<string>? a_problems)
	{
		var bytes = a_bytes;
		var text = Files.DecodeText(bytes);
		if ((a_problems ?? Problems(text, a_modDir)).Count > 0) {
			return null;
		}
		var o = (JsonObject)JsonNode.Parse(text, null, JsonRead.ByHand)!;
		return new AddOn(a_file, a_modDir, Text(o, "name")!, Text(o, "author")!, Text(o, "page") ?? "", Text(o, "program")!, Text(o, "arguments") ?? "", Text(o, "output")!,
			o["minutes"]?.GetValue<int>() ?? DefaultMinutes, Text(o, "makes"), Text(o, "before"), Text(o, "after"),
			Hash(bytes, Path.GetFullPath(Path.Combine(a_modDir, Text(o, "program")!))));
	}

	public sealed record Found(string File, string Mod, AddOn? AddOn, IReadOnlyList<string> Problems);

	// every add-on file in the profile's ticked mods
	public static List<Found> Find(Mo2Instance a_mo2, Profile a_profile)
	{
		var found = new List<Found>();
		foreach (var mod in a_profile.States().Where(s => s.Value == '+').Select(s => s.Key)) {
			var modDir = a_mo2.ModDir(mod);
			foreach (var dir in Brand.AllNames.Select(n => Path.Combine(modDir, n)).Where(Directory.Exists)) {
				// one add-on folder that will not list (access refused, a disk error) is that folder's row: the rest are still found
				string[] files;
				try {
					files = Directory.GetFiles(dir, "*.json");
				} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
					found.Add(new Found(dir, mod, null, ["its add-on folder could not be read: " + e.Message]));
					continue;
				}
				foreach (var f in files) {
					try {
						// read and checked once: the add-on is made from the very bytes that were checked
						var bytes = Files.ReadShared(f);
						var problems = Problems(Files.DecodeText(bytes), modDir);
						found.Add(new Found(f, mod, problems.Count == 0 ? Read(f, modDir, bytes, problems) : null, problems));
					} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
						found.Add(new Found(f, mod, null, ["it could not be read: " + e.Message]));
					}
				}
			}
		}
		return found;
	}

	public static bool InSetup(Setup a_setup, AddOn a_addOn) => a_setup.Steps.Any(s => s.Key == a_addOn.Key);

	// in the setup, as its file stands now
	public static bool Allowed(Setup a_setup, AddOn a_addOn) => a_setup.Steps.Any(s => s.Key == a_addOn.Key && Setup.Str(s.Settings, "sha") == a_addOn.Hash);

	// the mod this add-on's output would land on when that is a mod of the player's: a run moves an output's old files aside and replaces them. Its own
	// output from before is no clash. Asked when the player allows it: a setup keeps the output's name from then on
	public static string? OutputTaken(Mo2Instance a_mo2, Setup a_setup, AddOn a_addOn)
	{
		// one in the setup already keeps the output it has there (AddToSetup), whatever its new file would name
		if (a_setup.StepSettings(a_addOn.Key) is { } had && (Setup.Str(had, "output_mod") ?? Setup.Str(had, "then_move_to_mod")) is { Length: > 0 }) {
			return null;
		}
		var name = SetupMaker.OutputName(Setup.Str(a_setup.Root, "outputPattern") ?? "{output} - {profile}", a_addOn.Output, a_setup.Profile);
		var dir = a_mo2.ModDir(name);
		try {
			return Directory.Exists(dir) && Directory.EnumerateFileSystemEntries(dir).Any(e => !Path.GetFileName(e).Equals("meta.ini", StringComparison.OrdinalIgnoreCase)) ? name : null;
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			// a folder of that name that will not list may hold the player's files: taken, as one that holds them is (the click that
			// asks never ends in an error box)
			return name;
		}
	}

	// the add-on as a step of the setup, where its file says it goes (before texgen, where the LOD tools start, when it says nothing);
	// allowed: its file's fingerprint is kept, and a file changed since is asked about again. Returns what the player must hear when its two places cannot both hold.
	// One already in the setup keeps its place, whether it is on or hidden, its output and everything set for it: only what was
	// allowed changes, and it is given no less time than its new file asks for
	public static string? AddToSetup(JsonObject a_root, AddOn a_addOn, string a_profile)
	{
		var steps = a_root["steps"] as JsonArray ?? [];
		var pattern = Setup.Str(a_root, "outputPattern") ?? "{output} - {profile}";
		if (steps.OfType<JsonObject>().FirstOrDefault(o => Setup.Str(o, "step") == a_addOn.Key) is { } there) {
			if (there["settings"] is not JsonObject had) {
				there["settings"] = had = [];
			}
			had["file"] = a_addOn.File;
			had["sha"] = a_addOn.Hash;
			// (the output it has there, under either of its names - the older then_move_to_mod too - is the one it keeps)
			if ((Setup.Str(had, "output_mod") ?? Setup.Str(had, "then_move_to_mod")) is not { Length: > 0 }) {
				had["output_mod"] = SetupMaker.OutputName(pattern, a_addOn.Output, a_profile);
			}
			if (Setup.Num(had, "deadline_min") is not { } minutes || minutes < a_addOn.Minutes) {
				had["deadline_min"] = a_addOn.Minutes;
			}
			return null;
		}
		int At(string? a_step) => a_step == null ? -1 : steps.Select((s, i) => (s, i)).FirstOrDefault(x => x.s is JsonObject o && Setup.Str(o, "step") == a_step, (null, -1)).Item2;
		var after = At(a_addOn.After);
		var before = At(a_addOn.Before ?? (a_addOn.After == null ? "texgen" : null));
		var last = At("playsave");
		var place = after >= 0 ? after + 1 : before >= 0 ? before : last >= 0 ? last : steps.Count;
		steps.Insert(place, new JsonObject {
			["step"] = a_addOn.Key, ["on"] = true,
			["settings"] = new JsonObject { ["file"] = a_addOn.File, ["sha"] = a_addOn.Hash, ["output_mod"] = SetupMaker.OutputName(pattern, a_addOn.Output, a_profile), ["deadline_min"] = a_addOn.Minutes },
		});
		a_root["steps"] = steps;
		return after >= 0 && before >= 0 && before <= after
			? $"{a_addOn.Name} asks to run after {StepCatalog.Name(a_addOn.After!)} and before {StepCatalog.Name(a_addOn.Before!)}, but this setup runs them the other way round. It runs right after {StepCatalog.Name(a_addOn.After!)}: check its place in the step list."
			: null;
	}
}

// One add-on's step: its program through Mod Organizer, ended by itself, what it wrote moved into its output mod
public sealed class AddOnStep(string a_key) : IStep
{
	public string Key => a_key;

	static string ModDirOf(string a_file) => Path.GetDirectoryName(Path.GetDirectoryName(a_file)!)!;

	public IEnumerable<Issue> Check(CheckContext a_c, StepSettings a_s)
	{
		var file = a_s.Str("file") ?? "";
		if (!File.Exists(file)) {
			yield return new Issue(Key, true, "its add-on file is gone: " + file);
			yield break;
		}
		var modDir = ModDirOf(file);
		var problems = AddOns.Problems(Files.ReadSharedText(file), modDir);
		foreach (var p in problems) {
			yield return new Issue(Key, true, "its add-on file: " + p);
		}
		if (problems.Count > 0) {
			yield break;
		}
		var addOn = AddOns.Read(file, modDir)!;
		if (addOn.Hash != a_s.Str("sha") && Setup.Bool(a_c.Setup.Root, AddOns.NoAskSetting) != true) {
			yield return new Issue(Key, true, "its add-on file or the program it starts changed since it was allowed: look at it again in Settings > Tools > ADD-ONS");
		}
		if (a_c.States.TryGetValue(Path.GetFileName(modDir), out var state) && state != '+') {
			yield return new Issue(Key, true, $"the mod that holds it, {Path.GetFileName(modDir)}, is switched off in this profile");
		}
		if (StepKit.HelperFails(a_c.Mo2, addOn.ProgramPath, Path.GetDirectoryName(addOn.ProgramPath), addOn.Arguments) is { } helper) {
			yield return new Issue(Key, true, helper);
		}
		if (a_s.OutputMod == null) {
			yield return new Issue(Key, true, "no output mod is set");
		}
	}

	public void Run(RunContext a_ctx, StepSettings a_s)
	{
		var file = a_s.Req("file");
		// read once for where its program is, that program then held (AddOns.Hold), and the add-on read AGAIN under the hold:
		// the bytes that are compared with what the player allowed are the bytes that start
		var first = AddOns.Read(file, ModDirOf(file)) ?? throw new StepFailedException("its add-on file has problems - Settings > Tools > ADD-ONS names them");
		using var held = AddOns.Hold(first.ProgramPath);
		var addOn = AddOns.Read(file, ModDirOf(file)) ?? throw new StepFailedException("its add-on file has problems - Settings > Tools > ADD-ONS names them");
		if (!Files.SamePath(addOn.ProgramPath, first.ProgramPath)) {
			throw new StepFailedException("its add-on file changed while it was being read - run again from this step");
		}
		// the file as it stands now is what starts: changed since the pre-check, it is not what the player allowed
		if (addOn.Hash != a_s.Str("sha") && Setup.Bool(a_ctx.Setup.Root, AddOns.NoAskSetting) != true) {
			throw new StepFailedException("its add-on file or the program it starts changed since it was allowed: look at it again in Settings > Tools > ADD-ONS");
		}
		var output = a_s.OutputMod ?? throw new StepFailedException("no output mod is set");
		var image = Path.GetFileName(addOn.ProgramPath);
		var before = Runner.OverwriteFiles(a_ctx);
		StepKit.EnsureOutput(a_ctx, output);
		// a tool told to write into its output mod rewrites its file where it stands
		StepKit.KeepInPlace(a_ctx, output, addOn.Makes);
		if (RunOnce(a_ctx, a_s, addOn, image, held) is var code && code != "0") {
			throw new StepFailedException($"{addOn.Name} ended with the code {code}");
		}
		Collect(a_ctx, Key, output, addOn.Makes, before);
		a_ctx.SetAfter(output);
	}

	// where the command file and what the program printed are written (the offline tests give a folder of their own)
	public static string WorkDir { get; set; } = Path.Combine(Brand.WorkRoot, "add-on");

	// The program run once, inside a small command file that writes down its end code: a patcher may be done before it is seen, and
	// what it wrote says nothing of how it ended. -> that code. What it printed is kept with the run.
	// (a path or an argument the command file cannot carry starts straight, and is judged by its own process)
	string RunOnce(RunContext a_ctx, StepSettings a_s, AddOn a_addOn, string a_image, IDisposable a_held)
	{
		var deadline = a_s.Deadline(a_addOn.Minutes);
		// (no space and no quote in the command file's path, as for FasterNGIO: Mod Organizer passes it through cmd /c)
		if (WorkDir.IndexOfAny([' ', '"', '&', '^']) >= 0 || GrassStep.WrapperRefuses(a_addOn.ProgramPath, a_addOn.Arguments) != null) {
			try {
				using var straight = a_ctx.Control.RunProgram(a_addOn.ProgramPath, a_image, a_addOn.Arguments == "" ? null : a_addOn.Arguments, a_ctx.Cancel) ??
					throw new StepFailedException($"{a_addOn.Name} was done too soon to be watched, and its end code could not be read: its program's path or arguments hold a character a command line would read as a command");
				a_held.Dispose();
				a_ctx.Activity(Key, Reasons.Of(Doings.Works, a_addOn.Name));
				Waits.Tool(a_ctx, Key, straight, deadline, () => straight.HasExited ? Waits.Poll.Done : Waits.Poll.Wait);
				return straight.ExitCode.ToString(InvariantCulture);
			} finally {
				StepKit.CloseTool(a_ctx, a_image);
			}
		}
		Directory.CreateDirectory(WorkDir);
		// (what a start that was cut off left goes; the names are this start's own, so nothing an earlier one wrote is ever read as its answer)
		foreach (var left in Directory.GetFiles(WorkDir)) {
			Files.TryDelete(left);
		}
		var id = Guid.NewGuid().ToString("N")[..12];
		var (cmd, said, ended) = (Path.Combine(WorkDir, $"run-{id}.cmd"), Path.Combine(WorkDir, $"output-{id}.txt"), Path.Combine(WorkDir, $"ended-{id}.txt"));
		// (its line is whole once the line end is there)
		string? Code() => File.Exists(ended) && Files.ReadSharedText(ended) is var line && line.EndsWith('\n') ? line.Trim() : null;
		try {
			Files.WriteAtomic(cmd, GrassStep.WrapperText(a_addOn.ProgramPath, a_addOn.Arguments.Replace("%", "%%", StringComparison.Ordinal), said, Path.GetDirectoryName(a_addOn.ProgramPath), ended), new System.Text.UTF8Encoding(false));
			var start = Quiet.For(cmd, a_ctx.Mo2);
			using var proc = a_ctx.Control.RunProgram(start.Program, a_image, start.Args, a_ctx.Cancel, () => Code() != null, a_addOn.ProgramPath);
			a_ctx.Activity(Key, Reasons.Of(Doings.Works, a_addOn.Name));
			if (proc != null) {
				// it runs: Windows holds its file from here
				a_held.Dispose();
				Waits.Tool(a_ctx, Key, proc, deadline, () => Code() != null ? Waits.Poll.Done : Waits.Poll.Wait);
			}
			// done before it was seen, or not seen yet: the end code's file says when it has ended
			var clock = AwakeClock.Begin();
			for (var sw = AwakeClock.Begin(); Code() == null; a_ctx.Pause(TimeSpan.FromMilliseconds(500))) {
				a_ctx.Cancel.ThrowIfCancellationRequested();
				if (sw.Elapsed > deadline) {
					throw new StepFailedException($"{a_addOn.Name} passed its {deadline.TotalMinutes:0} minute limit");
				}
				if (!File.Exists(said) && sw.Elapsed > TimeSpan.FromSeconds(30)) {
					throw new StepFailedException($"{a_addOn.Name} did not start: its command file never ran, so its end code could not be read - look at Mod Organizer for a box it shows, then run again from this step");
				}
			}
			// a program of the add-on's that its first one started goes on after it: the work is over when the last has ended
			while (Code() == "0" && StillWorking(a_ctx, a_addOn) is { } more) {
				using var now = more;
				Waits.Tool(a_ctx, Key, now, deadline, () => now.HasExited ? Waits.Poll.Done : Waits.Poll.Wait, a_clock: clock);
				if (now.ExitCode != 0) {
					return Procs.CodeWords(now.ExitCode);
				}
			}
			return Code()!;
		} finally {
			// (the command file first: one Mod Organizer starts after a Stop, or that has not come to its program yet, starts nothing)
			Files.TryDelete(cmd);
			// (closed before its output is taken: a tool ended by a Stop has its last words in it)
			StepKit.CloseTool(a_ctx, a_image);
			StepKit.CloseTool(a_ctx, "cmd.exe");
			KeepOutput(a_ctx, said, a_addOn.Name);
			Files.TryDelete(said);
			Files.TryDelete(ended);
		}
	}

	// what the program printed, kept in the run's folder (a copy that cannot be made never fails the step: the log says so)
	public static void KeepOutput(RunContext a_ctx, string a_said, string a_name)
	{
		try {
			if (File.Exists(a_said)) {
				Files.Copy(a_said, Path.Combine(a_ctx.Journal.Folder, a_name + BugReport.ToolOutput), true);
			}
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			a_ctx.Log.Detail($"what {a_name} printed could not be kept with the run: {e.Message}");
		}
	}

	// A program out of the add-on's own mod that this run's start of it left running (a launcher that hands over and ends), held;
	// null: none. Anything else a tool opens - the player's browser on a page, an editor on a log - is not waited for
	static Process? StillWorking(RunContext a_ctx, AddOn a_addOn)
	{
		a_ctx.Control.Started.Sweep();
		foreach (var pid in a_ctx.Control.Started.Owned()) {
			Process? p = null;
			try {
				p = Process.GetProcessById(pid);
				_ = p.SafeHandle;
				if (!p.HasExited && Procs.ExePath(p) is { } exe && Files.IsUnder(exe, a_addOn.ModDir)) {
					a_ctx.Log.Detail($"{Path.GetFileName(exe)} (process {pid}), which it started, is still working");
					return p;
				}
			} catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) {
				// (it has ended meanwhile, or is not to be looked into)
			}
			p?.Dispose();
		}
		return null;
	}

	// the files in overwrite that are new or changed since a_before (overwrite\Root is Root Builder's, whatever ran)
	static List<string> Fresh(RunContext a_ctx, IReadOnlyDictionary<string, DateTime> a_before)
	{
		var root = Path.Combine(a_ctx.Mo2.OverwriteDir, "Root");
		return Runner.OverwriteFiles(a_ctx).Where(n => (!a_before.TryGetValue(n.Key, out var t) || t != n.Value) && !Files.IsUnder(n.Key, root)).Select(n => n.Key).ToList();
	}

	// what the tool wrote into overwrite, each file at its own place in the output mod; a tool that wrote nothing, or not the file it promised, failed.
	// Returns whether the output mod now holds what the tool made
	public static bool Collect(RunContext a_ctx, string a_step, string a_mod, string? a_makes, IReadOnlyDictionary<string, DateTime> a_before, bool a_nothingIsFine = false)
	{
		var ow = a_ctx.Mo2.OverwriteDir;
		var fresh = Fresh(a_ctx, a_before);
		if (fresh.Count == 0) {
			// a tool told to write into the output mod itself: Mod Organizer's virtual folder passes that through
			if (a_makes != null && a_ctx.Journal.Step(a_step)?.Started is { } since && Path.Combine(a_ctx.Mo2.ModDir(a_mod), a_makes) is var inMod && File.Exists(inMod) && File.GetLastWriteTimeUtc(inMod) >= since.ToUniversalTime()) {
				a_ctx.Log.Detail($"{StepCatalog.Name(a_step)} wrote {a_makes} straight into {a_mod}");
				// its old bytes (kept before the tool started) are what an undo puts back
				StepKit.Settled(a_ctx, a_mod, [inMod]);
				return true;
			}
			if (a_nothingIsFine) {
				var said = $"{StepCatalog.Name(a_step)} wrote nothing through Mod Organizer, so what it made is where it was told to go. {a_mod} stays as it was.";
				a_ctx.Log.Warn(said);
				a_ctx.Log.Simple("Note: " + said, Level.Warn);
				return false;
			}
			throw new StepFailedException($"{StepCatalog.Name(a_step)} wrote nothing");
		}
		if (a_makes != null && !fresh.Any(f => Files.SamePath(Path.GetRelativePath(ow, f), a_makes) || string.Equals(Path.GetRelativePath(ow, f).Replace('\\', '/'), a_makes.Replace('\\', '/'), StringComparison.OrdinalIgnoreCase))) {
			throw new StepFailedException($"{StepCatalog.Name(a_step)} did not write {a_makes}, which its add-on file promises");
		}
		StepKit.ParkMod(a_ctx, a_step, a_mod);
		foreach (var f in fresh) {
			var dst = Path.Combine(a_ctx.Mo2.ModDir(a_mod), Path.GetRelativePath(ow, f));
			Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
			Files.Move(f, dst, true);
		}
		a_ctx.Log.Detail($"{fresh.Count} file(s) moved from overwrite into {a_mod}");
		// the whole old mod is in the backup now: a file kept on its own before the tool started is covered by that
		if (a_makes != null) {
			StepKit.Settled(a_ctx, a_mod, [Path.Combine(a_ctx.Mo2.ModDir(a_mod), a_makes)]);
		}
		return true;
	}
}
