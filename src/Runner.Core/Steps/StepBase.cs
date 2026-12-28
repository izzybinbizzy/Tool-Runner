// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
using System.Diagnostics;
using System.Windows.Automation;

namespace ToolRunner.Steps;

public sealed record Issue(string Step, bool Blocking, string Text);

public interface IStep
{
	string Key { get; }
	void Run(RunContext a_ctx, StepSettings a_s);
	// what would stop this step, found before the run starts (the Check button and every Start)
	IEnumerable<Issue> Check(CheckContext a_c, StepSettings a_s);
}

public sealed class CheckContext
{
	public required Setup Setup { get; init; }
	public required Mo2Instance Mo2 { get; init; }
	public required Profile Profile { get; init; }
	public Dictionary<string, char> States { get; init; } = [];
}

public static class StepRegistry
{
	static IStep[] Own() => [
		new ShaderStep(), new CleanSaveStep(), new SynthesisStep(), new LandscapeFixerStep(), new PgPatcherStep(),
		new XLodGenStep(), new AcmosStep(), new GrassStep(), new TreeLodGenStep(), new TexGenStep(), new DynDolodStep(),
		new AnvilLodStep(), new EasyLodStep(), new PandoraStep(), new NemesisStep(), new PlaySaveStep(),
	];

	static readonly Dictionary<string, IStep> Steps = Own().ToDictionary(s => s.Key);

	public static IReadOnlyDictionary<string, IStep> All => Steps;

	public static IStep? For(string a_key) => a_key.StartsWith(AddOns.KeyPrefix, StringComparison.Ordinal) ? new AddOnStep(a_key) : Steps.GetValueOrDefault(a_key);

	// the offline tests put their own steps in (a step that writes files, fails or waits) to drive the whole run
	public static void Replace(IStep a_step) => Steps[a_step.Key] = a_step;

	// the program's own steps again, every stand-in gone: the tests call it before each test, so none meets another's
	public static void PutBackOwn()
	{
		Steps.Clear();
		foreach (var s in Own()) {
			Steps[s.Key] = s;
		}
	}
}

// The questions of a tool that a step has no answer for. One is there a moment before all of its words are, so it ends the step only
// once it says the same at a second look (one that says something else each time: at the fourth)
public sealed class OpenQuestions
{
	readonly HashSet<string> _seen = new(StringComparer.Ordinal);

	public bool Stands(string a_text) => !_seen.Add(a_text) || _seen.Count > 3;
}

// what the steps share
public static class StepKit
{
	// a tool whose program lives inside a mod switched off in this profile: Mod Organizer cannot start it from there (it hands the
	// start to a copy of itself, which ends with -1, and nothing runs - measured on Landscape Fixer), so that mod is switched on
	// for the tool's run and put back after. One that holds a plugin is never switched on by the run (it would change the load
	// order): the step stops and names it for the player. The list goes into the step's own switch, which is undone only after the
	// tool is closed (undone before, Mod Organizer's close waits on the tool still open)
	public static List<string> ToolMods(RunContext a_ctx, StepSettings a_s)
	{
		var title = a_s.Req("executable");
		if (ToolMod(a_ctx.Mo2, a_ctx.Profile, title) is not { } mod) {
			return [];
		}
		// a mod the setup itself names for this step is its own choice, plugin or not (some steps do not read that list, so the mod
		// is still returned here)
		if (!a_s.List("enable_during").Contains(mod, StringComparer.OrdinalIgnoreCase)) {
			NoPluginIn(a_ctx.Mo2, mod, title);
		}
		a_ctx.Log.Detail($"{title}'s program is inside the switched-off mod \"{mod}\" - switched on for its run, off again after");
		return [mod];
	}

	// the same as a switch of its own, for a step with no switch around its tool (held until the tool is closed)
	public static Toggle? ToolModOn(RunContext a_ctx, StepSettings a_s) =>
		ToolMods(a_ctx, a_s) is { Count: > 0 } mods ? new Toggle(a_ctx, mods, [], a_s.Req("executable") + "'s mod", a_ctx.Cancel) : null;

	// Which file a tool installed as a mod reads for a file beside its program: Mod Organizer shows the tool the overwrite's
	// first, then that of the highest ticked mod that holds one (the tool's own mod counts as ticked: it is on while the tool
	// runs). a_file: its place in the tool's own mod - handed back as it is when no mod holds it, or none stands over it
	public static string Shown(Mo2Instance a_mo2, Profile a_profile, string a_file)
	{
		if (!Files.IsUnder(a_file, a_mo2.ModsDir) || Path.GetRelativePath(a_mo2.ModsDir, a_file).Split(Path.DirectorySeparatorChar, 2) is not [var own, var inside]) {
			return a_file;
		}
		// (with Vortex also the one a start by hand left in Data, in no mod)
		var over = a_mo2.Kept(inside);
		if (File.Exists(over)) {
			return over;
		}
		var states = a_profile.States();
		return a_profile.ModOrder().Where(m => states.GetValueOrDefault(m) == '+' || m.Equals(own, StringComparison.OrdinalIgnoreCase))
			.Select(m => Path.Combine(a_mo2.ModDir(m), inside)).FirstOrDefault(File.Exists) ?? a_file;
	}

	// a tool mod that holds a plugin, or cannot be read, is never switched on by the program (a folder that cannot be listed is no
	// proof that it holds none)
	public static void NoPluginIn(Mo2Instance a_mo2, string a_mod, string a_tool)
	{
		bool holds;
		try {
			holds = Directory.EnumerateFiles(a_mo2.ModDir(a_mod)).Any(f => Plugins.IsPlugin(Path.GetFileName(f)));
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			throw new StepFailedException($"{a_tool}'s program is inside the mod \"{a_mod}\", which is switched off in this profile and could not be read ({e.Message}) - tick that mod");
		}
		if (holds) {
			throw new StepFailedException($"{a_tool}'s program is inside the mod \"{a_mod}\", which is switched off in this profile - Mod Organizer cannot " +
				"start a program from a switched-off mod; tick that mod (it holds a plugin, so the program does not switch it on)");
		}
	}

	// the switched-off mod a tool's program lives in (null: its program is outside the mods folder, or its mod is on)
	public static string? ToolMod(Mo2Instance a_mo2, Profile a_profile, string a_title)
	{
		if (a_mo2.Executable(a_title)?.Binary is not { Length: > 0 } bin) {
			return null;
		}
		var mods = Path.GetFullPath(a_mo2.ModsDir);
		var full = Path.GetFullPath(bin);
		if (!Files.IsUnder(full, mods)) {
			return null;
		}
		var mod = Path.GetRelativePath(mods, full).Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)[0];
		return a_profile.States().TryGetValue(mod, out var state) && state == '-' ? mod : null;
	}

	// a name nothing in this backup has yet: what is in a run's backup is never written over, not by a second park of the
	// same mod, not by a put-back that is tried again
	public static string FreeFolder(string a_dir)
	{
		var dst = a_dir;
		for (var i = 2; Directory.Exists(dst) || File.Exists(dst); ++i) {
			dst = $"{a_dir} {i}";
		}
		return dst;
	}

	// a generated-output mod's files moved into the run's backup (the folder and its meta.ini stay), recorded so a step that
	// does not finish gets them back
	public static int ParkMod(RunContext a_ctx, string a_step, string a_mod)
	{
		var d = a_ctx.Mo2.ModDir(a_mod);
		if (!Directory.Exists(d)) {
			Directory.CreateDirectory(d);
			return 0;
		}
		var dst = FreeFolder(Path.Combine(a_ctx.BackupFolder, "outputs", a_mod));
		Directory.CreateDirectory(dst);
		// recorded BEFORE the first move: a move that fails half way still has its record, so the put-back finds what moved
		var park = new ParkRecord { Step = a_step, Mod = a_mod, From = d, To = dst, Parking = true, Seq = a_ctx.Journal.NextSeq() };
		a_ctx.Journal.Parked.Add(park);
		a_ctx.Journal.Save();
		var n = 0;
		foreach (var e in Directory.EnumerateFileSystemEntries(d).ToList()) {
			var name = Path.GetFileName(e);
			if (name.Equals("meta.ini", StringComparison.OrdinalIgnoreCase)) {
				continue;
			}
			if (Directory.Exists(e)) {
				Files.MoveDirectory(e, Path.Combine(dst, name));
			} else {
				Files.Move(e, Path.Combine(dst, name));
			}
			++n;
		}
		// all of it is in the backup: from here what appears in the mod is the tool's own
		park.Parking = false;
		a_ctx.Journal.Save();
		a_ctx.Log.Detail($"old {a_mod} moved to the backup ({n} item(s))");
		return n;
	}

	// a file a step is about to change (its settings, a preset, a flag): its old bytes into the run's backup and the record saved
	// FIRST, so a crash after the change is put back by Restore
	public static void KeepFile(RunContext a_ctx, string a_path)
	{
		if (a_ctx.Journal.Kept.Any(k => !k.Done && string.Equals(k.Path, a_path, StringComparison.OrdinalIgnoreCase))) {
			return;
		}
		string? backup = null;
		// its number in the run's record names its copy too: it is given once and never again. Named by how many files were kept so
		// far, a record taken out again (Forget) would give the next file of that name the copy of another - and write over it
		var seq = a_ctx.Journal.NextSeq();
		if (File.Exists(a_path)) {
			var dir = Path.Combine(a_ctx.BackupFolder, "files");
			Directory.CreateDirectory(dir);
			backup = Files.FreeFile(Path.Combine(dir, $"{seq} {Path.GetFileName(a_path)}"));
			Files.Copy(a_path, backup);
		}
		a_ctx.Journal.Kept.Add(new KeptFile { Path = a_path, Backup = backup, Seq = seq, ReadOnly = backup != null && File.GetAttributes(a_path).HasFlag(FileAttributes.ReadOnly) });
		// The final save runs after the run's record says finished: from this file on there is something to put back
		// again, and the record says so in the same write as the file's own entry - BEFORE the file is changed. Said only
		// after the change, a crash in between left a changed file that nothing offered to put back.
		if (a_ctx.Journal.InGameAfter) {
			a_ctx.Journal.NeedsRestore = true;
		}
		a_ctx.Journal.Save();
	}

	// Is the kept copy there? False only when Windows says the file is not there. A copy that cannot be looked at right now (no
	// access, a share that does not answer) throws: File.Exists says "no" for both, and a file written off on that answer was
	// never put back, not even once its backup could be read again
	static bool BackupThere(string a_backup)
	{
		try {
			using var s = new FileStream(a_backup, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
			return true;
		} catch (FileNotFoundException) {
			return false;
		} catch (DirectoryNotFoundException) {
			return false;
		}
	}

	// What stands at a kept file's place before the put-back writes over it or takes it out, when it is not the old copy: a file
	// the player put there after a crash and before Restore is theirs, and is kept in the run's backup first. A copy that cannot
	// be made throws, so the file stays as it is and the put-back stays owed
	static void KeepWhatStands(RunContext a_ctx, KeptFile a_k, byte[]? a_old)
	{
		if (!File.Exists(a_k.Path)) {
			return;
		}
		var now = Files.ReadPatiently(a_k.Path);
		if (a_old != null && now.AsSpan().SequenceEqual(a_old)) {
			return;
		}
		var copy = Files.FreeFile(Path.Combine(a_ctx.BackupFolder, "files", "stood there before the put-back", $"{a_k.Seq} {Path.GetFileName(a_k.Path)}"));
		Files.WriteAtomic(copy, now);
		a_ctx.Log.Detail($"{Path.GetFileName(a_k.Path)}: the file that stood there is kept in {copy}");
	}

	// A kept file as it was before the run: what it held, its time (a file in overwrite with a new time reads as the step's own)
	// and its read-only mark. The mark is off for the moment a write swaps the file in, and a tool may take it off: read off what
	// stands there now, a run cut off in that moment would give the player back a file that is no longer locked
	public static void AsKept(KeptFile a_k, byte[] a_old)
	{
		// One that still stands as it was is not written again. A file that could not be changed because a program holds it can not
		// be written now either: a step that would have gone on without the change failed on "could not be put back"
		if (!File.Exists(a_k.Path) || !Files.ReadPatiently(a_k.Path).AsSpan().SequenceEqual(a_old)) {
			Files.WriteAtomic(a_k.Path, a_old);
		}
		var time = File.GetLastWriteTimeUtc(a_k.Backup!);
		if (File.GetLastWriteTimeUtc(a_k.Path) != time) {
			File.SetLastWriteTimeUtc(a_k.Path, time);
		}
		if (a_k.ReadOnly) {
			File.SetAttributes(a_k.Path, File.GetAttributes(a_k.Path) | FileAttributes.ReadOnly);
		}
	}

	// the kept files back as they were (one, or every one still out when a_path is null); returns those it could not put back
	public static List<string> PutFilesBack(RunContext a_ctx, string? a_path = null)
	{
		var failed = new List<string>();
		foreach (var k in a_ctx.Journal.Kept.Where(k => !k.Done && (a_path == null || string.Equals(k.Path, a_path, StringComparison.OrdinalIgnoreCase)))) {
			try {
				if (k.Backup == null) {
					if (File.Exists(k.Path)) {
						KeepWhatStands(a_ctx, k, null);
						Files.Delete(k.Path);
					}
					ClearEmptyAbove(k.Path, a_ctx.Mo2.OverwriteDir);
				} else if (!BackupThere(k.Backup)) {
					// On a drive that is not there its old copy may come back with the drive: not put back, and asked again (as an
					// old output is). In a backup that is there it was cleared away: nothing can bring it back, and counting it as
					// "could not be put back" would keep every later put-back from ever finishing
					if (Path.GetPathRoot(Path.GetFullPath(k.Backup)) is { Length: > 0 } drive && !Directory.Exists(drive)) {
						throw new IOException($"the backup's drive {drive} is not there");
					}
					k.Done = true;
					a_ctx.Log.Warn($"{k.Path} is left as it is: its old copy is no longer in the backup ({k.Backup})");
					continue;
				} else {
					var old = Files.ReadPatiently(k.Backup);
					KeepWhatStands(a_ctx, k, old);
					AsKept(k, old);
				}
				k.Done = true;
				a_ctx.Log.Detail($"{Path.GetFileName(k.Path)} put back as it was");
			} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
				failed.Add(k.Path);
				a_ctx.Log.Error($"{k.Path} could NOT be put back ({e.Message}) - its old copy: {k.Backup ?? "(it did not exist)"}");
			}
		}
		// the files are back: a record the disk will not take right now is never what stops the put-back that follows
		a_ctx.Journal.TrySave();
		return failed;
	}

	// The folders a file written for a step stood in, inside a_root, where nothing else is in them: left in Mod Organizer's
	// overwrite, empty as they are, they have it say there is something in there
	static void ClearEmptyAbove(string a_file, string a_root)
	{
		try {
			for (var d = Path.GetDirectoryName(Path.GetFullPath(a_file)); d != null && Files.IsUnder(d, a_root) && !Files.SamePath(d, a_root); d = Path.GetDirectoryName(d)) {
				if (!Directory.Exists(d)) {
					continue;
				}
				if (Files.IsLink(d) || Directory.EnumerateFileSystemEntries(d).Any()) {
					return;
				}
				Directory.Delete(d);
			}
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			// (an empty folder in use only takes a name)
		}
	}

	// A file a tool may rewrite IN PLACE inside its output mod (Mod Organizer lets a program write over a file that already stands
	// there, so nothing new lands in overwrite): its old bytes are kept before the tool starts. A step that fails or is stopped
	// gets them back; a step that finished calls Settled, and an undo then puts exactly that file back. Without it nothing of
	// the old output was kept anywhere: an undo left the mod without its plugin, and a tool stopped half way left its
	// half-written plugin as the only copy.
	public static void KeepInPlace(RunContext a_ctx, string a_mod, params string?[] a_files)
	{
		// a file that is not there yet is kept as "was not there": a tool that writes it straight into a mod holding other
		// things leaves a record all the same, so a failed step takes its half-written file out and an undo takes only that
		// file - never the whole mod set aside as if the run had made all of it
		foreach (var f in a_files.OfType<string>().Select(f => Path.Combine(a_ctx.Mo2.ModDir(a_mod), f))) {
			KeepFile(a_ctx, f);
		}
	}

	// a file that was kept and then never changed after all (it could not be written): nothing of it is put back
	public static void Forget(RunContext a_ctx, string a_path)
	{
		if (a_ctx.Journal.Kept.RemoveAll(k => !k.Done && string.Equals(k.Path, a_path, StringComparison.OrdinalIgnoreCase)) > 0) {
			a_ctx.Journal.Save();
		}
	}

	// Files kept only while a step changed them in place: the change is complete, so they are never put back - with the output mod
	// on record as built in the SAME write. In two writes, a crash between them would leave a file replaced in place that no record
	// calls this run's
	public static void Settled(RunContext a_ctx, string a_builtMod, IReadOnlyCollection<string> a_paths)
	{
		if (!a_ctx.Journal.Built.Contains(a_builtMod, StringComparer.OrdinalIgnoreCase)) {
			a_ctx.Journal.Built.Add(a_builtMod);
		}
		foreach (var k in a_ctx.Journal.Kept.Where(k => !k.Done && a_paths.Contains(k.Path, StringComparer.OrdinalIgnoreCase))) {
			k.Done = true;
			k.Settled = true;
		}
		// the mod's old output, parked for this step, is replaced in the same write (as Finished does): left open, a failure after
		// this point would put the old output back into a mod still on record as built, and an undo then take that old output out
		foreach (var p in a_ctx.Journal.Parked.Where(p => string.Equals(p.Mod, a_builtMod, StringComparison.OrdinalIgnoreCase) && !p.Replaced && !p.PutBack)) {
			p.Replaced = true;
		}
		a_ctx.Journal.Save();
	}

	// an output mod made mid-run (the shader caches' mods): its line is recorded at once, so a Restore after a crash keeps it
	public static void EnsureOutput(RunContext a_ctx, string a_mod)
	{
		a_ctx.Profile.EnsureMod(a_mod, a_ctx.Log);
		if (!a_ctx.Journal.Added.Contains(a_mod, StringComparer.OrdinalIgnoreCase)) {
			a_ctx.Journal.Added.Add(a_mod);
			a_ctx.Journal.Save();
		}
	}

	// a tool's output folder may not be one of MO2's own folders or the game's (a mod there would be moved into the backup)
	public static IEnumerable<Issue> CheckOutputDir(CheckContext a_c, string a_step, string? a_dir, string a_label = "its output folder")
	{
		if (string.IsNullOrWhiteSpace(a_dir)) {
			yield break;
		}
		foreach (var (root, what) in new[] { (a_c.Mo2.ModsDir, "Mod Organizer's mods folder"), (a_c.Mo2.OverwriteDir, "Mod Organizer's overwrite folder"),
			         (a_c.Mo2.ProfilesDir, "Mod Organizer's profiles folder"), (a_c.Mo2.GameDir, "the game's folder"),
			         // (a run empties this folder into its backup: one that is, holds or lies in that backup would be moved into itself)
			         (a_c.Setup.BackupDir, "this setup's backup folder") }) {
			if (!string.IsNullOrEmpty(root) && (Files.IsUnder(a_dir, root) || Files.IsUnder(root, a_dir))) {
				yield return new Issue(a_step, true, $"{a_label} {a_dir} is in (or holds) {what} - use a separate empty folder");
			}
		}
		if ((KeptFolder(a_dir) ?? (ProgramIn(a_c.Mo2, a_dir) is { } program ? $"the folder the program {program} is in" : null)) is { } kept) {
			yield return new Issue(a_step, true, $"{a_label} {a_dir} is (or holds) {kept} - a run empties this folder into its backup: use a separate empty folder");
		}
	}

	// A program that lies in there - one of Mod Organizer's list, or any near the top. The folder a tool is in, picked for what it
	// makes, would go into the backup with the tool itself
	static string? ProgramIn(Mo2Instance a_mo2, string a_dir)
	{
		if (a_mo2.Executables.Select(e => e.Binary).FirstOrDefault(b => Path.IsPathFullyQualified(b) && Files.IsUnder(b, a_dir)) is { } listed) {
			return Path.GetFileName(listed);
		}
		try {
			return Directory.Exists(a_dir)
				? Directory.EnumerateFiles(a_dir, "*.exe", new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 2, IgnoreInaccessible = true }).Select(Path.GetFileName).FirstOrDefault() : null;
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			return null;
		}
	}

	// A folder a run empties into its backup is a folder of the tool's own: never a whole drive, nor a folder Windows or the
	// player keeps other things in (the documents, the desktop, the programs) - nor one that holds such a folder. A folder
	// inside one of those is fine. Returns what the folder is, in words, or null
	public static string? KeptFolder(string a_dir)
	{
		var full = Path.GetFullPath(a_dir);
		if (Path.GetPathRoot(full) is { Length: > 0 } root && Files.SamePath(root, full)) {
			return "a drive as a whole";
		}
		var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
		(string Dir, string What)[] kept = [
			(home, "the user folder"), (Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "the Desktop folder"),
			(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "the Documents folder"), (home == "" ? "" : Path.Combine(home, "Downloads"), "the Downloads folder"),
			(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "the Pictures folder"), (Environment.GetFolderPath(Environment.SpecialFolder.MyMusic), "the Music folder"),
			(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "the Videos folder"), (Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Windows' folder"),
			(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "the Program Files folder"), (Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "the Program Files folder"),
			(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Windows' program data folder"),
			(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "the app-data folder"), (Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "the app-data folder"),
		];
		return kept.FirstOrDefault(k => k.Dir != "" && Files.IsUnder(k.Dir, full)).What;
	}

	// What the game has written of a folder this step builds anew, in Mod Organizer's overwrite or (with Vortex) in Data itself, to the backup
	// until the step is done; false: nothing was there
	public static bool ParkWritten(RunContext a_ctx, string a_folder, string a_label, string a_step)
	{
		if (a_ctx.Mo2.Vortex?.TakeIn(a_folder) is > 0 and var n) {
			a_ctx.Log.Detail($"{n} file(s) of the game's {a_folder} folder are in no mod of Vortex: they go to the backup, the folder is built anew");
		}
		var there = Path.Combine(a_ctx.Mo2.OverwriteDir, a_folder);
		if (!Directory.Exists(there) || !Directory.EnumerateFileSystemEntries(there).Any()) {
			return false;
		}
		ParkDir(a_ctx, there, a_label, a_step);
		return true;
	}

	// A tool's own output folder emptied (so the tool writes into an empty one); its old content to the backup.
	// a_comesBackFor: the step whose failure brings the old content back. For a folder the PLAYER uses - the shader cache and the
	// grass cache in Mod Organizer's overwrite - a step that fails or is stopped puts it back like a mod's old output: left in the
	// backup, every shader is compiled again at the next start, and the old cache goes for good when the backups are pruned. A
	// tool's own scratch folder needs no way back and passes none.
	public static void ParkDir(RunContext a_ctx, string a_path, string a_label, string? a_comesBackFor = null)
	{
		if (Directory.Exists(a_path) && Directory.EnumerateFileSystemEntries(a_path).Any()) {
			var dst = FreeFolder(Path.Combine(a_ctx.BackupFolder, "outputs", a_label));
			Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
			// on record BEFORE the move, as ParkMod, so what a move that fails half way took comes back; until Moved, an undo takes what
			// stands here for what that move left, never for the run's output. One that comes back stays "not replaced" until its
			// step has finished (the run marks its step's records then)
			var park = new ParkRecord { Step = a_comesBackFor ?? "", Mod = a_label, From = a_path, To = dst, Replaced = a_comesBackFor == null, IsFolder = true, Seq = a_ctx.Journal.NextSeq() };
			a_ctx.Journal.Parked.Add(park);
			a_ctx.Journal.Save();
			try {
				// a folder that is a link to another place (kept on a bigger disk through a junction) keeps its place: only what
				// it holds goes to the backup, and the tool writes where the player put the folder
				if (Files.IsLink(a_path)) {
					Files.MoveContents(a_path, dst);
				} else {
					Files.MoveDirectory(a_path, dst);
				}
			} catch (Exception e) when ((e is IOException or UnauthorizedAccessException) && !Directory.Exists(dst)) {
				// nothing moved (a move on one drive is all or nothing): nothing to come back
				a_ctx.Journal.Parked.Remove(park);
				a_ctx.Journal.Save();
				throw;
			}
			park.Moved = true;
			a_ctx.Journal.Save();
			a_ctx.Log.Detail($"old {a_label} moved to the backup");
		}
		Directory.CreateDirectory(a_path);
	}

	// the tool's fresh output becomes the mod's content
	public static int IntoMod(RunContext a_ctx, string a_step, string a_src, string a_mod, int a_minFiles = 1)
	{
		var n = Files.CountFiles(a_src);
		if (n < a_minFiles) {
			throw new StepFailedException($"{StepCatalog.Name(a_step)} made {n} file(s) - too few for {a_mod}");
		}
		ParkMod(a_ctx, a_step, a_mod);
		Files.MoveContents(a_src, a_ctx.Mo2.ModDir(a_mod));
		a_ctx.Log.Detail($"{a_mod} now holds the {n} file(s) it made");
		return n;
	}

	// A tool whose work is done (its own "done" line was read, its output is whole) is waited for to close by itself. One that is
	// slow to close, or sits idle while it lets go, is then closed by the step's own CloseTool: it never turns a finished step into
	// a failed one. A Stop still ends the wait.
	public static void LetClose(RunContext a_ctx, string a_step, Process a_proc, TimeSpan a_wait, string a_tool)
	{
		try {
			Waits.Exit(a_ctx, a_step, a_proc, a_wait);
		} catch (StepFailedException e) {
			a_ctx.Log.Warn($"{a_tool} had finished but did not close by itself ({e.Message}) - it is closed now");
		}
	}

	// The name a tool's process runs under: the setup's own word for it, else the program its entry in Mod Organizer names, where
	// that is this tool under one of its names (DynDOLOD's 32-bit program, Pandora's without the plus, one renamed with its
	// version), else its usual one - an entry can also name a script or a launcher that starts the tool
	public static string Image(Mo2Instance a_mo2, StepSettings a_s, string a_tool, string a_usual) => a_s.Str("image") ??
		(a_mo2.Executable(a_s.Str("executable") ?? "")?.Binary is { Length: > 0 } binary && Path.GetFileName(binary) is var name &&
		 name.StartsWith(a_tool, StringComparison.OrdinalIgnoreCase) && name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? name : a_usual);

	// a tool left open keeps MO2 locked: its windows asked to close, then the process tree ended (by PID)
	public static void CloseTool(RunContext a_ctx, string? a_image)
	{
		CloseTool(a_ctx.Control, a_image, a_ctx.Log);
		a_ctx.Control.ToolEnded();
	}

	// the processes of this image that this run started, and the children of them (a packed program runs its window in a child
	// - also one whose launcher has ended since: StartedSet.Sweep keeps it on record)
	public static List<int> StartedRunning(Mo2Control a_control, string a_image)
	{
		// only what is still the very process the run started: hours into a run the list holds many ended ones, and Windows hands
		// their numbers out again - to a program of the player's, which must never be closed as "the run's"
		a_control.Started.Sweep();
		var live = a_control.Started.Live();
		var mine = new HashSet<int>(a_control.Started.Owned());
		foreach (var root in live) {
			foreach (var c in Procs.Tree(root)) {
				mine.Add(c);
			}
		}
		var procs = Procs.ByImage(a_image);
		var ours = procs.Select(p => p.Id).Where(mine.Contains).ToList();
		procs.ForEach(p => p.Dispose());
		return ours;
	}

	public static void CloseTool(Mo2Control a_control, string? a_image, RunLog a_log)
	{
		if (string.IsNullOrEmpty(a_image)) {
			return;
		}
		List<int> Ours() => StartedRunning(a_control, a_image);
		var left = Ours();
		if (left.Count == 0) {
			return;
		}
		foreach (var h in Native.TopWindowsOf(left)) {
			Native.PostMessage(h, Native.WM_CLOSE, 0, 0);
		}
		var sw = AwakeClock.Begin();
		while (Ours().Count > 0 && sw.Elapsed < TimeSpan.FromSeconds(8)) {
			Thread.Sleep(500);
		}
		// each by its number AND the start time on the run's record: one whose number changed hands since is no longer ours. The
		// candidates are read first: a child that look puts on record is in the start times read after it
		// (Windows can refuse an end for a moment: asked again, and one that stays is said - Mod Organizer does not close over it)
		for (var tries = 0; tries < 3; ++tries) {
			var candidates = Ours();
			if (candidates.Count == 0) {
				break;
			}
			if (tries > 0) {
				Thread.Sleep(1000);
			}
			var at = a_control.Started.OwnedAt();
			foreach (var pid in candidates) {
				if (at.TryGetValue(pid, out var started)) {
					EndTool(pid, started);
				}
			}
		}
		if (Ours() is { Count: > 0 } stays) {
			a_log.Warn($"{a_image} could not be closed (process {string.Join(", ", stays)}) - close it by hand: Mod Organizer stays open as long as it runs");
			return;
		}
		a_log.Detail($"{a_image} closed");
	}

	// how a tool that closed too early ended, when its end code says more than "0" (a crash, an error of its own); "" else
	public static string EndedWith(Process a_proc)
	{
		try {
			return a_proc.HasExited && a_proc.ExitCode is not 0 and var code ? $" (it ended with the code {Procs.CodeWords(code)})" : "";
		} catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) {
			return "";
		}
	}

	// the last thing a tool wrote into its log since a_sinceUtc, for a message that has to say why; "" when it wrote nothing
	public static string LastLine(string a_log, DateTime a_sinceUtc)
	{
		try {
			if (a_log == "" || !File.Exists(a_log) || File.GetLastWriteTimeUtc(a_log) < a_sinceUtc) {
				return "";
			}
			var last = Files.ReadSharedText(a_log).TrimEnd().Split('\n')[^1].Trim();
			return last == "" ? "" : " - its log ends with: " + (last.Length > 300 ? last[..300] + " ..." : last);
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			return "";
		}
	}

	// the offline tests only: how a tool that did not close is ended
	public static Func<int, DateTime, bool> EndTool { get; set; } = Procs.KillTree;

	public static Func<IReadOnlyCollection<int>> PidsOf(string a_image) => () => Procs.Pids(a_image);

	// the Executables entry exists and points at a file that exists
	public static IEnumerable<Issue> CheckExecutable(CheckContext a_c, string a_step, string? a_title, string? a_args = null)
	{
		if (string.IsNullOrEmpty(a_title)) {
			yield return new Issue(a_step, true, "no Mod Organizer executable is set for this step");
			yield break;
		}
		var e = a_c.Mo2.Executable(a_title);
		if (e == null) {
			yield return new Issue(a_step, true, $"Mod Organizer has no executable called \"{a_title}\" (Executables list)");
		} else if (!File.Exists(e.Binary)) {
			// (a tool moved since, and added again beside its old entry: which one to pick for the step)
			var other = a_c.Mo2.Executables.FirstOrDefault(o => string.Equals(Path.GetFileName(o.Binary), Path.GetFileName(e.Binary), StringComparison.OrdinalIgnoreCase) && File.Exists(o.Binary));
			yield return new Issue(a_step, true, $"Mod Organizer's executable \"{a_title}\" points at {e.Binary}, which does not exist" +
				(other == null ? "" : $" - its list has \"{other.Title}\" too, whose program is there: enter that name for this step (Settings > Steps > MO2 Executables entry)"));
		} else if (SystemChecks.KeptFromStarting(e.Binary)) {
			yield return new Issue(a_step, true, SystemChecks.AdminOnly(e.Binary));
		} else if (HelperFails(a_c.Mo2, e.Binary, e.WorkingDirectory, a_args ?? e.Arguments) is { } why) {
			yield return new Issue(a_step, true, why);
		}
	}

	// Mod Organizer starts a program that is inside a mod, or whose working folder is, through a second copy of itself, told
	// where the game's Data folder shows it ("launch", its source from 2.4.0 to today). That copy gives up on any word of its
	// command line with a letter past U+00FF, for the player as for a run: the tool never starts, and the copy stays - a Mod
	// Organizer that is not closed, so that not even the profile could be put back. And it reads the program's arguments with its
	// own list of options first. Null: it is not used, or can read it all
	public static string? HelperFails(Mo2Instance a_mo2, string a_program, string? a_cwd, string? a_args)
	{
		if (a_mo2.Vortex != null) {
			// (there is no such helper: a program is started as it stands on the disk)
			return null;
		}
		static bool Odd(string a_text) => a_text.Any(c => c > '\u00FF');
		string? Inside(string? a_path) => string.IsNullOrWhiteSpace(a_path) || !Files.IsUnder(a_path, a_mo2.ModsDir) ? null :
			Path.GetRelativePath(a_mo2.ModsDir, a_path).Split(Path.DirectorySeparatorChar, 2) is [_, var inside] ? inside : "";
		var (program, cwd) = (Inside(a_program), Inside(a_cwd));
		if (program == null && cwd == null) {
			return null;
		}
		var name = Path.GetFileName(a_program);
		string Says(string a_what, string a_todo) => $"Mod Organizer cannot start {name} from inside a mod: {a_what} has letters its helper for that does not read (it is the same by hand) - {a_todo}";
		const string Move = "unpack the tool into a separate folder outside Mod Organizer's mods, and point its entry in Mod Organizer there";
		if (Odd(a_mo2.GameDir)) {
			return Says($"the game's folder ({a_mo2.GameDir})", Move);
		}
		if (new[] { program ?? a_program, cwd ?? a_cwd ?? "" }.FirstOrDefault(Odd) is { } path) {
			return Says($"the folder it is in ({path})", "give that folder a name in plain letters, or " + Move);
		}
		// (what begins with a dash is an option, and is handed on as it is)
		var word = System.Text.RegularExpressions.Regex.Matches(a_args ?? "", @"(?:[^\s""]|""[^""]*"")+").Select(m => m.Value.Trim('"')).FirstOrDefault(w => !w.StartsWith('-') && Odd(w));
		return word != null ? Says($"what it is started with ({word})", Move) :
			Mo2Words.HelperGivesUpOver(a_args ?? "") is not { } over ? null :
			$"Mod Organizer cannot start {name} from inside a mod: its helper for that reads what the program is started with as options for itself, and gives up over \"{over}\" (it is the same by hand) - {Move}";
	}

	// The mods a step is to switch on or off while it runs that are not in the profile: the run passes over them (a name typed wrong, a mod
	// renamed since). A mod the setup's runs make is none of them: it may not be built yet
	public static IEnumerable<Issue> CheckModsExist(CheckContext a_c, string a_step, StepSettings a_s)
	{
		var own = LastRuns.OwnMods(a_c.Setup);
		return a_s.List("enable_during").Concat(a_s.List("disable_during")).Distinct(StringComparer.OrdinalIgnoreCase)
			.Where(m => !a_c.States.ContainsKey(m) && !own.Contains(m))
			.Select(m => new Issue(a_step, false, $"\"{m}\" is not in this profile's mod list (skipped)"));
	}

	// How long something in a tool's window is waited for. One that says nothing at all is not laid out yet, or its tool gets nothing of a
	// busy PC: that takes minutes, and it is no window without its button. The usual time is for one that speaks, and a moment from when it
	// first does
	public sealed class Patience(Func<string> a_says, TimeSpan a_usual)
	{
		static readonly TimeSpan s_silent = TimeSpan.FromMinutes(10), s_moment = TimeSpan.FromSeconds(10);
		readonly AwakeClock _since = AwakeClock.Begin();
		AwakeClock? _speaks;

		public bool Over()
		{
			if (_since.Elapsed <= a_usual) {
				return false;
			}
			if (_speaks == null && a_says() == "") {
				return _since.Elapsed > s_silent;
			}
			_speaks ??= AwakeClock.Begin();
			return _speaks.Elapsed > s_moment;
		}
	}

	// what a window says, for the wait above: one that is gone has said all it will
	public static Func<string> Says(AutomationElement a_window) => () => Uia.Closed(a_window) ? "gone" : Uia.TextOf(a_window);

	// A button that belongs to a window that is there. On a busy PC the tool answers no question for a while, and that reads as "no such
	// button": it is looked for as long as a tool may take to lay its window out, never once
	public static AutomationElement? WaitButton(RunContext a_ctx, AutomationElement a_window, params string[] a_names)
	{
		for (var wait = new Patience(Says(a_window), TimeSpan.FromSeconds(30));; a_ctx.Pause(TimeSpan.FromMilliseconds(500))) {
			Uia.Up(a_window);
			if (Uia.Button(a_window, a_names) is { } b) {
				return b;
			}
			if (wait.Over()) {
				return null;
			}
		}
	}

	public static AutomationElement WaitWindow(RunContext a_ctx, string a_image, Func<string, bool> a_title, TimeSpan a_timeout, string a_what) =>
		Uia.WaitWindow(PidsOf(a_image), a_title, a_timeout, a_ctx.Cancel) ?? throw new StepFailedException($"{a_what} did not appear within {a_timeout.TotalMinutes:0} minutes");
}
