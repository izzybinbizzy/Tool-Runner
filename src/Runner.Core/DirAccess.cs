using ToolRunner.Steps;

namespace ToolRunner;

// DirAccess: a ticked mod's "Root" folder holds files that belong beside the game's own program, not in its Data folder (a
// script extender's loader, a preset's DLLs and settings). Mod Organizer only ever shows a mod's files under Data, so for the
// run's own game starts they are put into the game folder, and taken out again when the step ends. What the game or another
// program wrote into the game folder meanwhile goes into this profile's own mod, so nothing of a run stays in the game folder
// and each profile keeps what its own game made. Off unless the setup switches it on: it writes into the game folder.
public static class DirAccess
{
	public const string SettingName = "dirAccess";
	public const string FolderName = "Root";
	const string RecordFolder = "dir access";
	const string RecordName = "game folder before.txt";
	const string StoppedName = "run stopped.txt";
	const string PartEnd = ".dirAccess part";

	public static string ModName(string a_profile) => "DirAccess - " + a_profile;

	public static bool On(Setup a_setup) => Setup.Bool(a_setup.Root, SettingName) == true;

	// Every file the ticked mods' Root folders hold, by its place under the game folder -> the file that is put there:
	// overwrite's Root first, then the ticked mods by their place (the first in the profile's order wins, as GameStart.Winning
	// reads Data). A Root folder's own Data folder is passed by: the game's Data folder is never written.
	public static Dictionary<string, string> Placed(Profile a_profile)
	{
		var found = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		var states = a_profile.States();
		var roots = a_profile.ModOrder().Where(m => states.TryGetValue(m, out var f) && f == '+').Select(m => Path.Combine(a_profile.Mo2.ModDir(m), FolderName))
			.Prepend(Path.Combine(a_profile.Mo2.OverwriteDir, FolderName));
		foreach (var root in roots.Where(Directory.Exists)) {
			foreach (var file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)) {
				var rel = Path.GetRelativePath(root, file);
				if (InData(rel) || rel.EndsWith(PartEnd, StringComparison.OrdinalIgnoreCase)) {
					continue;
				}
				found.TryAdd(rel, file);
			}
		}
		return found;
	}

	static bool InData(string a_rel) => a_rel.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)[0].Equals("Data", StringComparison.OrdinalIgnoreCase);

	// The game folder as it stands, Data left out: every file and folder by its place under it (a folder ends with a separator).
	// a_skip: folders never looked at, nor listed - Mod Organizer's and this program's, where a player keeps them inside the game
	// folder (what they write during a step is no file the game made). A folder link is not looked into either: its files live
	// somewhere else
	public static SortedSet<string> Look(string a_game, IEnumerable<string>? a_skip = null)
	{
		var all = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
		if (!Directory.Exists(a_game)) {
			return all;
		}
		var skip = (a_skip ?? []).Where(s => !string.IsNullOrWhiteSpace(s)).Select(s => Path.GetFullPath(s).TrimEnd('\\')).ToHashSet(StringComparer.OrdinalIgnoreCase);
		var dirs = new Stack<string>([a_game]);
		while (dirs.TryPop(out var dir)) {
			foreach (var e in Directory.EnumerateFileSystemEntries(dir)) {
				var rel = Path.GetRelativePath(a_game, e);
				if (InData(rel)) {
					continue;
				}
				var attributes = File.GetAttributes(e);
				if (!attributes.HasFlag(FileAttributes.Directory)) {
					all.Add(rel);
				} else if (!attributes.HasFlag(FileAttributes.ReparsePoint) && !skip.Contains(Path.GetFullPath(e).TrimEnd('\\'))) {
					all.Add(rel + Path.DirectorySeparatorChar);
					dirs.Push(e);
				}
			}
		}
		return all;
	}

	// the folders a run itself writes into while a step goes, wherever the player keeps them
	static IEnumerable<string> RunsOwn(RunContext a_ctx)
	{
		var m = a_ctx.Mo2;
		IEnumerable<string?> all = [m.BaseDir, m.ModsDir, m.ProfilesDir, m.OverwriteDir, m.DownloadsDir, Path.GetDirectoryName(m.Exe), a_ctx.BackupFolder,
			a_ctx.Journal.Folder == "" ? null : Path.GetDirectoryName(Path.GetDirectoryName(Path.GetFullPath(a_ctx.Journal.Folder)))];
		return all.OfType<string>();
	}

	static string RecordPath(RunContext a_ctx) => Path.Combine(a_ctx.BackupFolder, RecordFolder, RecordName);

	static string StoppedPath(string a_backupFolder) => Path.Combine(a_backupFolder, RecordFolder, StoppedName);

	// Runner.Restore, before it writes anything: when the cut-off run last wrote its record, the time it stopped. Kept beside
	// the record the first time only, so a put-back that is tried again still knows it. Restore's sweep moves only what was made
	// in the game folder by then: a file that came later (the player's own, a game update) is not the run's
	public static void NoteRunStopped(string a_backupFolder, DateTime a_stoppedUtc)
	{
		var stopped = StoppedPath(a_backupFolder);
		if (File.Exists(Path.Combine(a_backupFolder, RecordFolder, RecordName)) && !File.Exists(stopped)) {
			Files.WriteAtomic(stopped, a_stoppedUtc.ToString("O", System.Globalization.CultureInfo.InvariantCulture));
		}
	}

	static bool SameBytes(string a_one, string a_two)
	{
		if (new FileInfo(a_one).Length != new FileInfo(a_two).Length) {
			return false;
		}
		using var s1 = new FileStream(a_one, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
		using var s2 = new FileStream(a_two, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
		var (b1, b2) = (new byte[81920], new byte[81920]);
		while (true) {
			var n = s1.Read(b1, 0, b1.Length);
			if (n == 0) {
				return true;
			}
			s2.ReadExactly(b2, 0, n);
			if (!b1.AsSpan(0, n).SequenceEqual(b2.AsSpan(0, n))) {
				return false;
			}
		}
	}

	// Called before each game start of a step (GameStart.Prepare). The game folder's own record first, then each file: one that
	// stands there already with the same bytes is left alone (it is not the run's to take out again); any other is kept by
	// StepKit.KeepFile (its old bytes in the backup, or "was not there"), on record BEFORE it is written, and copied in whole
	// (a part file, then moved over). Once per step: a second game start of the same step finds them in place.
	public static void Apply(RunContext a_ctx)
	{
		if (!On(a_ctx.Setup) || a_ctx.DirAccessBefore != null) {
			return;
		}
		var placed = Placed(a_ctx.Profile);
		if (placed.Count == 0) {
			return;
		}
		var game = a_ctx.Mo2.GameDir;
		var before = Look(game, RunsOwn(a_ctx));
		Files.WriteAtomic(RecordPath(a_ctx), string.Join("\r\n", before));
		a_ctx.DirAccessBefore = before;
		var n = 0;
		foreach (var (rel, src) in placed) {
			var dst = Path.Combine(game, rel);
			var part = dst + PartEnd;
			try {
				if (File.Exists(dst) && SameBytes(src, dst)) {
					continue;
				}
				StepKit.KeepFile(a_ctx, dst);
				a_ctx.DirAccessFiles.Add(dst);
				Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
				Files.Copy(src, part, true);
				Files.Move(part, dst, true);
				++n;
			} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
				try {
					Files.Delete(part);
				} catch (Exception e2) when (e2 is IOException or UnauthorizedAccessException) {
					a_ctx.Log.Detail($"DirAccess: {part} stays ({e2.Message})");
				}
				// what was put in before this file comes out again; a file of those that will not is said, and this one's cause is
				// the step's
				try {
					PutBack(a_ctx);
				} catch (Exception e2) when (e2 is StepFailedException or IOException or UnauthorizedAccessException) {
					a_ctx.Log.Error("DirAccess: " + e2.Message);
				}
				throw new StepFailedException($"{rel} could not be put into the game folder for this game start ({e.Message})");
			}
		}
		a_ctx.Log.Detail($"DirAccess: {n} file(s) of the ticked mods' Root folders put into the game folder for this step ({placed.Count - n} stood there already)");
	}

	// Called when the step ends, finished or not (Runner.RunStep beside QuietGame.PutBack, and in its failure path): the files
	// put in go back as they were (a file the game rewrote is kept in the backup by StepKit's put-back), then whatever came into
	// the game folder meanwhile goes into this profile's own mod. A file that will not go back stops the run.
	public static void PutBack(RunContext a_ctx)
	{
		if (a_ctx.DirAccessBefore is not { } before) {
			return;
		}
		var ours = a_ctx.DirAccessFiles.ToHashSet(StringComparer.OrdinalIgnoreCase);
		List<string> notBack;
		// The step's state goes whatever happens: left set by a sweep that threw, every later step's Apply would take it for its
		// own and put nothing in. A placed file not taken out stays on the run's record (StepKit), and the record on the drive
		// stays for Restore
		try {
			notBack = [.. a_ctx.DirAccessFiles.SelectMany(p => StepKit.PutFilesBack(a_ctx, p))];
			Sweep(a_ctx, before, ours);
		} finally {
			a_ctx.DirAccessFiles.Clear();
			a_ctx.DirAccessBefore = null;
		}
		if (notBack.Count > 0) {
			throw new StepFailedException($"{Path.GetFileName(notBack[0])} could not be taken out of the game folder again - close what holds it, then run again from this step");
		}
		Files.Delete(RecordPath(a_ctx));
	}

	// What stands in the game folder now and stood nowhere in the record (nor is one of the files put in): moved into the mod
	// "DirAccess - <profile>" under Root, where a later game start of this profile finds it again once that mod is switched on.
	// The mod's folder is made on the drive only: Mod Organizer lists it at its next start (its mod list is never written here,
	// mid-step, with Mod Organizer perhaps open). A file of that name in the mod already is kept in the backup first. Folders
	// made since the record go once they are empty. a_untilUtc (Restore): a file made in the game folder after the run stopped
	// is not the run's - it stays, and is named
	public static int Sweep(RunContext a_ctx, IReadOnlySet<string> a_before, IReadOnlySet<string> a_ours, DateTime? a_untilUtc = null)
	{
		var game = a_ctx.Mo2.GameDir;
		var now = Look(game, RunsOwn(a_ctx));
		var mod = ModName(a_ctx.Profile.Name);
		var modDir = a_ctx.Mo2.ModDir(mod);
		var into = Path.Combine(modDir, FolderName);
		var moved = 0;
		foreach (var rel in now.Where(r => !r.EndsWith(Path.DirectorySeparatorChar) && !a_before.Contains(r))) {
			var src = Path.Combine(game, rel);
			if (a_ours.Contains(src) || rel.EndsWith(PartEnd, StringComparison.OrdinalIgnoreCase)) {
				continue;
			}
			// (made: a copy or an unpacked file is made when it lands, whatever time its contents carry; a minute's room for a
			// record written a moment before the game's last write)
			if (a_untilUtc is { } until && File.GetCreationTimeUtc(src) > until + TimeSpan.FromMinutes(1)) {
				a_ctx.Log.Detail($"DirAccess: {rel} came into the game folder after the run stopped - left where it is");
				continue;
			}
			var dst = Path.Combine(into, rel);
			if (File.Exists(dst)) {
				var keep = Files.FreeFile(Path.Combine(a_ctx.BackupFolder, RecordFolder, "replaced in the mod", rel));
				Directory.CreateDirectory(Path.GetDirectoryName(keep)!);
				Files.Copy(dst, keep);
			}
			if (!File.Exists(Path.Combine(modDir, "meta.ini"))) {
				Directory.CreateDirectory(modDir);
				// (no "made by" mark: a mod so marked reads as a run's output, and this one holds the player's own files)
				Files.WriteAtomic(Path.Combine(modDir, "meta.ini"), $"[General]\r\nmodid=0\r\nversion=\r\ncomments=Files the game made in its own folder while profile {a_ctx.Profile.Name} ran\r\n");
			}
			Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
			Files.Move(src, dst, true);
			a_ctx.Log.Detail($"DirAccess: {rel} came into the game folder during the step - moved into {mod}");
			++moved;
		}
		// the folders made since the record, deepest first, each only while it is empty
		foreach (var rel in now.Where(r => r.EndsWith(Path.DirectorySeparatorChar) && !a_before.Contains(r)).OrderByDescending(r => r.Length)) {
			var dir = Path.Combine(game, rel);
			if (Directory.Exists(dir) && !Directory.EnumerateFileSystemEntries(dir).Any()) {
				Directory.Delete(dir);
			}
		}
		if (moved > 0 && !(a_ctx.Profile.States().TryGetValue(mod, out var on) && on == '+')) {
			a_ctx.Log.Warn($"{moved} file(s) the game made in its folder are kept in the mod {mod} - switch it on in Mod Organizer to have them at the next game start");
		}
		return moved;
	}

	// after a crash (Runner.Restore, after StepKit.PutFilesBack has taken the placed files out): the record on the drive says the
	// step still had files out, so the game folder is swept against it
	public static void Restore(RunContext a_ctx)
	{
		var record = RecordPath(a_ctx);
		if (!File.Exists(record)) {
			return;
		}
		var before = new SortedSet<string>(Files.ReadSharedText(record).Split("\r\n", StringSplitOptions.RemoveEmptyEntries), StringComparer.OrdinalIgnoreCase);
		// with no note of when the run stopped, the record's own time stands in: nothing made after the step began is moved then,
		// each such file is named and stays
		var stopped = StoppedPath(a_ctx.BackupFolder);
		DateTime until;
		if (!File.Exists(stopped) || !DateTime.TryParse(Files.ReadSharedText(stopped).Trim(), System.Globalization.CultureInfo.InvariantCulture,
			    System.Globalization.DateTimeStyles.RoundtripKind, out until)) {
			until = File.GetLastWriteTimeUtc(record);
		}
		Sweep(a_ctx, before, new HashSet<string>(StringComparer.OrdinalIgnoreCase), until.ToUniversalTime());
		Files.Delete(record);
		Files.Delete(stopped);
	}

	// StepKit.CheckExecutable: a program in the game folder that a ticked mod's Root folder puts there is there for the run
	public static bool Provides(Setup a_setup, Profile a_profile, string a_path)
	{
		var game = a_profile.Mo2.GameDir;
		try {
			return On(a_setup) && Files.IsUnder(a_path, game) && Placed(a_profile).ContainsKey(Path.GetRelativePath(game, a_path));
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			// a Root folder that does not list: the program is not counted as there, and the check says it is missing
			return false;
		}
	}

	// the check's note: ticked mods hold Root folders, and the setup does not put them into the game folder for its game starts
	public static Issue? Check(Setup a_setup, Profile a_profile)
	{
		if (On(a_setup)) {
			return null;
		}
		List<string> with;
		try {
			var states = a_profile.States();
			with = [.. a_profile.ModOrder().Where(m => states.TryGetValue(m, out var f) && f == '+' && Directory.Exists(Path.Combine(a_profile.Mo2.ModDir(m), FolderName)))];
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			return null;
		}
		return with.Count == 0 ? null : new Issue("", false, $"{with.Count} ticked mod(s) hold a Root folder ({string.Join(", ", with.Take(3))}{(with.Count > 3 ? ", ..." : "")}) - " +
			"the run's game starts do not have those files unless DirAccess is on (Settings > Advanced)");
	}
}
