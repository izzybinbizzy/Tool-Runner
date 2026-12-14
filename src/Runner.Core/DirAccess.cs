using ToolRunner.Steps;

namespace ToolRunner;

// DirAccess: a ticked mod's "Root" folder holds files that belong beside the game's own program, not in its Data folder (a
// script extender's loader, a preset's DLLs and settings). Mod Organizer only ever shows a mod's files under Data, so for the
// run's own game starts they are put into the game folder, and taken out again when the step ends. What the game or another
// program wrote into the game folder meanwhile goes into this profile's own mod, so no new file of a run stays in the game
// folder and each profile keeps what its own game made. A file of the game folder that was there before and that something
// changed meanwhile stays as it was left, and is named. Off unless the setup switches it on: it writes into the game folder.
public static class DirAccess
{
	public const string SettingName = "dirAccess";
	public const string FolderName = "Root";
	const string RecordFolder = "dir access";
	const string RecordName = "game folder before.txt";
	const string PartEnd = ".dirAccess part";

	// While a step's Root files are out, the run marks its record's time every Beat: after a crash that time says when the run
	// stopped, whatever wrote the run's other records last. Restore moves only what was made in the game folder by then, with
	// one more beat of room for what the game wrote between the last mark and the stop
	public static TimeSpan Beat { get; set; } = TimeSpan.FromSeconds(10);

	public static string ModName(string a_profile) => "DirAccess - " + a_profile;

	public static bool On(Setup a_setup) => Setup.Bool(a_setup.Root, SettingName) == true;

	// Every file the ticked mods' Root folders hold, by its place under the game folder -> the file that is put there:
	// overwrite's Root first, then the ticked mods by their place (the first in the profile's order wins, as GameStart.Winning
	// reads Data). A Root folder's own Data folder is passed by: the game's Data folder is never written. Nor is anything put into
	// Mod Organizer's or this program's folders kept inside the game folder (a_skip): a Root file there would stand in for the
	// profile's own lists while the step runs. A folder link inside a Root folder is not gone into (Files.Under),
	// nor is a Root folder that is one itself. (A mod's own folder may be a link: that is how Mod Organizer has the mod)
	public static Dictionary<string, string> Placed(Profile a_profile, IEnumerable<string>? a_skip = null)
	{
		var found = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		var game = a_profile.Mo2.GameDir;
		var skip = Inside(game, a_skip ?? []);
		var roots = a_profile.TickedInOrder().Select(m => Path.Combine(a_profile.Mo2.ModDir(m), FolderName))
			.Prepend(Path.Combine(a_profile.Mo2.OverwriteDir, FolderName));
		foreach (var root in roots.Where(r => Directory.Exists(r) && !Files.IsLink(r))) {
			foreach (var file in Files.Under(root)) {
				var rel = Path.GetRelativePath(root, file.FullName);
				if (InData(rel) || rel.EndsWith(PartEnd, StringComparison.OrdinalIgnoreCase) || skip.Any(s => Files.IsUnder(Path.Combine(game, rel), s))) {
					continue;
				}
				found.TryAdd(rel, file.FullName);
			}
		}
		return found;
	}

	// of a_folders, the ones inside the game folder: a Wabbajack list keeps the game inside Mod Organizer's own folder, and that
	// folder holds the game, it is not kept out of it
	static List<string> Inside(string a_game, IEnumerable<string> a_folders)
	{
		var game = Path.GetFullPath(a_game).TrimEnd('\\');
		return [.. a_folders.Where(s => !string.IsNullOrWhiteSpace(s)).Select(s => Path.GetFullPath(s).TrimEnd('\\'))
			.Where(s => Files.IsUnder(s, game) && !s.Equals(game, StringComparison.OrdinalIgnoreCase))];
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
			// (each entry's attributes come with the listing itself: no second call to Windows per file)
			foreach (var e in new DirectoryInfo(dir).EnumerateFileSystemInfos()) {
				var rel = Path.GetRelativePath(a_game, e.FullName);
				if (InData(rel)) {
					continue;
				}
				var attributes = e.Attributes;
				if (!attributes.HasFlag(FileAttributes.Directory)) {
					all.Add(rel);
				} else if (!attributes.HasFlag(FileAttributes.ReparsePoint) && !skip.Contains(Path.GetFullPath(e.FullName).TrimEnd('\\'))) {
					all.Add(rel + Path.DirectorySeparatorChar);
					dirs.Push(e.FullName);
				}
			}
		}
		return all;
	}

	// the folders a run itself writes into while a step goes, wherever the player keeps them: Mod Organizer's, and this
	// program's (where it is installed, its run records and backups)
	static IEnumerable<string> RunsOwn(RunContext a_ctx)
	{
		var m = a_ctx.Mo2;
		IEnumerable<string?> all = [m.BaseDir, m.ModsDir, m.ProfilesDir, m.OverwriteDir, m.DownloadsDir, Path.GetDirectoryName(m.Exe), AppContext.BaseDirectory,
			a_ctx.BackupFolder, a_ctx.Journal.Folder == "" ? null : Path.GetDirectoryName(Path.GetDirectoryName(Path.GetFullPath(a_ctx.Journal.Folder)))];
		return all.OfType<string>();
	}

	static string RecordPath(RunContext a_ctx) => Path.Combine(a_ctx.BackupFolder, RecordFolder, RecordName);

	// a step's sweep that has not run to its end (a file it could not move, a run cut off): its record still stands, for the
	// next step's put-back, the run's end or Restore
	public static bool Pending(RunContext a_ctx) => File.Exists(RecordPath(a_ctx));

	// how a run's verdict names a sweep still owed
	public const string LeftWords = "the new files in the game folder";

	static void StopBeat(RunContext a_ctx)
	{
		if (a_ctx.DirAccessBeat is { } beat) {
			// (a mark being made this moment is waited for: it must not land after the step's end is marked)
			using var done = new ManualResetEvent(false);
			if (beat.Dispose(done)) {
				done.WaitOne();
			}
			a_ctx.DirAccessBeat = null;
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
		if (a_ctx.Mo2.RootBuilderOn) {
			throw new StepFailedException(RootBuilderRefusal);
		}
		var placed = Placed(a_ctx.Profile, RunsOwn(a_ctx));
		if (placed.Count == 0) {
			return;
		}
		var game = a_ctx.Mo2.GameDir;
		var record = RecordPath(a_ctx);
		// The final save's game starts after the run's record says finished: from here on a sweep may be owed, and the record
		// says so BEFORE the game can make a file (KeepFile says it only for a file it keeps, and every Root file may stand
		// there already)
		if (a_ctx.Journal.InGameAfter && !a_ctx.Journal.NeedsRestore) {
			a_ctx.Journal.NeedsRestore = true;
			a_ctx.Journal.Save();
		}
		var before = Look(game, RunsOwn(a_ctx));
		if (File.Exists(record)) {
			// an earlier step's sweep stopped on a file it could not move: what that step's game made by the record's last mark stays
			// out of this record, so it goes with this step's at this step's end. What came into the game folder after that mark
			// (between the steps: the player's own) is not the run's and counts as there before
			var earlier = ReadRecord(record);
			// (a beat that a game which would not close kept going ends here: its last mark is the end of what was owed)
			StopBeat(a_ctx);
			var until = File.GetLastWriteTimeUtc(record) + Beat;
			before.RemoveWhere(r => !earlier.Contains(r) && File.GetCreationTimeUtc(Path.Combine(game, r.TrimEnd(Path.DirectorySeparatorChar))) <= until);
		}
		Files.WriteAtomic(record, string.Join("\r\n", before));
		a_ctx.DirAccessBefore = before;
		Stamp(a_ctx, game, before);
		a_ctx.DirAccessBeat = new Timer(_ => {
			try {
				File.SetLastWriteTimeUtc(record, DateTime.UtcNow);
			} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
				// a mark missed is made at the next beat
			}
		}, null, Beat, Beat);
		var n = 0;
		foreach (var (rel, src) in placed) {
			var dst = Path.Combine(game, rel);
			var part = dst + PartEnd;
			// a folder link on the way would put the file (and its backup's restore) outside the game folder
			if (Files.ThroughLink(game, rel)) {
				a_ctx.Log.Warn($"DirAccess: {rel} is not put into the game folder - a folder on its way there is a folder link");
				continue;
			}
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
		// A game that has not let go yet (its close is waited for 30 s) can still write into its folder: the sweep is not finished
		// for it. The beat goes on marking the record while it runs, the record stays, and the sweep owed is made at the next game
		// step, the run's end or by Put the profile back (Restore), up to the last mark
		if (!GameGone(a_ctx)) {
			a_ctx.Log.Warn("DirAccess: the step's game has not closed yet - what it makes in the game folder is collected once it has (at the run's end, or by \"Put the profile back\")");
			List<string> held;
			var mine = a_ctx.DirAccessFiles.ToHashSet(StringComparer.OrdinalIgnoreCase);
			try {
				held = [.. a_ctx.DirAccessFiles.SelectMany(p => StepKit.PutFilesBack(a_ctx, p))];
			} finally {
				// what changed among the game folder's own files is named now: nothing later reads this step's stamps (the sweep
				// owed reads only the record of what stood there), so a note left for later was never made
				NameChangedQuietly(a_ctx, mine);
				a_ctx.DirAccessFiles.Clear();
				a_ctx.DirAccessStamps.Clear();
				a_ctx.DirAccessBefore = null;
			}
			if (held.Count > 0) {
				throw new StepFailedException($"{Path.GetFileName(held[0])} could not be taken out of the game folder again - close what holds it, then run again from this step");
			}
			return;
		}
		StopBeat(a_ctx);
		// the step's game is closed: its end is the record's last mark, so a sweep owed from here (a file it cannot move now) still
		// takes everything the step's game made, whenever the beat last marked it, and nothing that comes later. The mark is set
		// one beat back: whoever reads it allows one beat after it (a crash comes between two marks), and this end is exact
		var end = DateTime.UtcNow;
		try {
			File.SetLastWriteTimeUtc(RecordPath(a_ctx), end - Beat);
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			a_ctx.Log.Warn("DirAccess: the step's end could not be marked on its record (" + e.Message + "): a file the game made after the last mark stays in the game folder if it cannot be moved now");
		}
		var ours = a_ctx.DirAccessFiles.ToHashSet(StringComparer.OrdinalIgnoreCase);
		List<string> notBack;
		// The step's state goes whatever happens: left set by a sweep that threw, every later step's Apply would take it for its
		// own and put nothing in. A placed file not taken out stays on the run's record (StepKit), and the record on the drive
		// stays for Restore
		try {
			notBack = [.. a_ctx.DirAccessFiles.SelectMany(p => StepKit.PutFilesBack(a_ctx, p))];
			try {
				Sweep(a_ctx, before, ours, end);
			} finally {
				// (named whether the sweep ended or stopped on a file it could not move; a failure to name them never takes the
				// sweep's own error's place)
				NameChangedQuietly(a_ctx, ours);
			}
		} finally {
			a_ctx.DirAccessFiles.Clear();
			a_ctx.DirAccessStamps.Clear();
			a_ctx.DirAccessBefore = null;
		}
		if (notBack.Count > 0) {
			throw new StepFailedException($"{Path.GetFileName(notBack[0])} could not be taken out of the game folder again - close what holds it, then run again from this step");
		}
		Files.Delete(RecordPath(a_ctx));
	}

	static void Stamp(RunContext a_ctx, string a_game, IEnumerable<string> a_before)
	{
		a_ctx.DirAccessStamps.Clear();
		foreach (var rel in a_before.Where(r => !r.EndsWith(Path.DirectorySeparatorChar))) {
			var f = new FileInfo(Path.Combine(a_game, rel));
			if (f.Exists) {
				a_ctx.DirAccessStamps[rel] = (f.Length, f.LastWriteTimeUtc);
			}
		}
	}

	static void NameChangedQuietly(RunContext a_ctx, HashSet<string> a_ours)
	{
		try {
			NameChanged(a_ctx, a_ours);
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			a_ctx.Log.Warn("DirAccess: the files changed in the game folder could not be looked at (" + e.Message + ")");
		}
	}

	// a file that stood in the game folder before the step, is none of the files put in, and has another size or time now (or is
	// gone): nothing holds what it was, so it is not put back - it is named in the log and in the run's notes
	static void NameChanged(RunContext a_ctx, HashSet<string> a_ours)
	{
		var changed = new List<string>();
		foreach (var (rel, was) in a_ctx.DirAccessStamps) {
			var f = new FileInfo(Path.Combine(a_ctx.Mo2.GameDir, rel));
			if (!a_ours.Contains(f.FullName) && (!f.Exists || f.Length != was.Bytes || f.LastWriteTimeUtc != was.At)) {
				changed.Add(rel);
			}
		}
		if (changed.Count > 0) {
			// (in the log every one of them: the run's summary shows only its first notes)
			a_ctx.Log.Warn($"DirAccess: changed in the game folder while the game ran, and left as changed: {string.Join(", ", changed)}");
			a_ctx.Note($"changed in the game folder while the game ran, and left as changed: {string.Join(", ", changed.Take(5))}{(changed.Count > 5 ? $" and {changed.Count - 5} more" : "")}");
		}
	}

	// What stands in the game folder now and stood nowhere in the record (nor is one of the files put in): moved into the mod
	// "DirAccess - <profile>" under Root, where a later game start of this profile finds it again once that mod is switched on.
	// The mod's folder is made on the drive only: Mod Organizer lists it at its next start (its mod list is never written here,
	// mid-step, with Mod Organizer perhaps open). A file of that name in the mod already is kept in the backup first. Folders
	// made since the record go once they are empty. a_untilUtc: the step's end, or the last mark of a run that stopped - a file
	// made in the game folder after it is not the run's: it stays, and is named
	public static int Sweep(RunContext a_ctx, IReadOnlySet<string> a_before, IReadOnlySet<string> a_ours, DateTime a_untilUtc)
	{
		var game = a_ctx.Mo2.GameDir;
		var now = Look(game, RunsOwn(a_ctx));
		var mod = ModName(a_ctx.Profile.Name);
		var modDir = a_ctx.Mo2.ModDir(mod);
		var into = Path.Combine(modDir, FolderName);
		var moved = 0;
		// a placed file that would not come out is still the run's to put back, never moved
		var toPutBack = a_ctx.Journal.Kept.Where(k => !k.Done && k.Path != "").Select(k => Path.GetFullPath(k.Path)).ToHashSet(StringComparer.OrdinalIgnoreCase);
		foreach (var rel in now.Where(r => !r.EndsWith(Path.DirectorySeparatorChar) && !a_before.Contains(r))) {
			var src = Path.Combine(game, rel);
			if (a_ours.Contains(src) || toPutBack.Contains(Path.GetFullPath(src)) || rel.EndsWith(PartEnd, StringComparison.OrdinalIgnoreCase)) {
				continue;
			}
			// (made: a copy or an unpacked file is made when it lands, whatever time its contents carry)
			if (File.GetCreationTimeUtc(src) > a_untilUtc) {
				a_ctx.Log.Detail($"DirAccess: {rel} came into the game folder after the step's game had ended - left where it is");
				continue;
			}
			var dst = Path.Combine(into, rel);
			// a folder link on the way in the mod would move the file outside it: the sweep stays owed until the link is gone
			// (looked at from the mods folder on: the mod's own folder may be the link. The mods folder itself may be one, to another
			// disk: that is where the player keeps every mod, so the file lands in this mod all the same)
			if (Files.ThroughLink(a_ctx.Mo2.ModsDir, Path.Combine(mod, FolderName, rel))) {
				throw new IOException($"{rel} cannot be moved into {mod}: a folder on its way there is a folder link");
			}
			if (File.Exists(dst)) {
				var keep = Files.FreeFile(Path.Combine(a_ctx.BackupFolder, RecordFolder, "replaced in the mod", rel));
				Directory.CreateDirectory(Path.GetDirectoryName(keep)!);
				Files.Copy(dst, keep);
			}
			if (!File.Exists(Path.Combine(modDir, "meta.ini"))) {
				Directory.CreateDirectory(modDir);
				// (no "made by" mark: a mod so marked reads as a run's output, and this one holds the player's own files)
				Files.WriteAtomic(Path.Combine(modDir, "meta.ini"), $"[General]\r\nmodid=0\r\nversion=\r\ncomments=Files the game made in the game folder while profile {a_ctx.Profile.Name} ran\r\n");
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

	static SortedSet<string> ReadRecord(string a_record) =>
		new(Files.ReadSharedText(a_record).Split("\r\n", StringSplitOptions.RemoveEmptyEntries), StringComparer.OrdinalIgnoreCase);

	// the step's game has ended, or ends within half a minute (true when none of this run's is there)
	static bool GameGone(RunContext a_ctx)
	{
		using var g = InGame.Game(a_ctx);
		if (g == null) {
			return true;
		}
		try {
			return g.WaitForExit(TimeSpan.FromSeconds(30));
		} catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) {
			return true;
		}
	}

	// a sweep still owed (Pending): after a crash (Runner.Restore, after StepKit.PutFilesBack has taken the placed files out), or
	// at the run's end after a step's sweep stopped on a held file. The game folder is swept against the record, and only what
	// was made there by the record's last mark (Beat) is moved: a file that came later (the player's own, a game update) is
	// not the run's. Only the run marks the record, so a put-back that is tried again keeps the same time
	public static void Restore(RunContext a_ctx)
	{
		var record = RecordPath(a_ctx);
		if (!File.Exists(record)) {
			return;
		}
		StopBeat(a_ctx);
		var until = File.GetLastWriteTimeUtc(record) + Beat;
		Sweep(a_ctx, ReadRecord(record), new HashSet<string>(StringComparer.OrdinalIgnoreCase), until);
		Files.Delete(record);
	}

	// Root Builder copies the Root folders into the game folder itself: beside it DirAccess would put the same files in and sweep
	// Root Builder's copies into its own mod, so a setup with DirAccess on is refused in a Mod Organizer where Root Builder is on
	public const string RootBuilderRefusal = "Root Builder is on in this Mod Organizer and puts the Root folders into the game folder itself - DirAccess is not used beside it";

	// the check's note: ticked mods hold Root folders, and the setup does not put them into the game folder for its game starts;
	// with DirAccess on, Root Builder beside it stops the start
	public static Issue? Check(Setup a_setup, Profile a_profile)
	{
		if (On(a_setup)) {
			return a_profile.Mo2.RootBuilderOn ? new Issue("", true, RootBuilderRefusal) : null;
		}
		List<string> with;
		try {
			with = [.. a_profile.TickedInOrder().Where(m => Directory.Exists(Path.Combine(a_profile.Mo2.ModDir(m), FolderName)))];
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			return null;
		}
		return with.Count == 0 ? null : new Issue("", false, $"{with.Count} ticked mod(s) hold a Root folder ({string.Join(", ", with.Take(3))}{(with.Count > 3 ? ", ..." : "")}) - " +
			"the run's game starts do not have those files unless DirAccess is on (Settings > Advanced)");
	}
}
