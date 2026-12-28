// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
using System.Text.Json;
using System.Text.Json.Nodes;

namespace ToolRunner;

// A setup copied or renamed from the window's setup list. A copy is a new setup beside the first with the
// tools' settings it had learned; nothing of the first one changes. A rename takes everything of the setup along: every run
// record that names its file (History, the last runs, the usual times, "Run again from", Undo all find a setup by its file) and
// the settings learned from its tools' own windows.
public static class SetupFiles
{
	// What is wrong with a name a setup's file would take, in words; null = it can be used. a_self: the setup being renamed (its
	// own name in other letters is no clash)
	public static string? BadName(string a_setups, string a_name, string? a_self = null)
	{
		var n = a_name.Trim();
		if (n.Length == 0) {
			return Reasons.NameEmpty;
		}
		if (n.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || n.EndsWith('.')) {
			return Reasons.NameLetters;
		}
		if (Setup.IsDeviceName(n)) {
			return Reasons.Of(Reasons.NameWindows, n);
		}
		var file = Path.Combine(a_setups, n + ".json");
		if (Setup.IsStore(file)) {
			return Reasons.NameOurs;
		}
		if (File.Exists(file) && (a_self == null || !Files.SamePath(file, a_self))) {
			return Reasons.Of(Reasons.NameTaken, n);
		}
		return null;
	}

	// a name for a copy that no setup has yet: "<name> (copy)", then "(copy 2)" ...
	public static string FreeCopyName(string a_file)
	{
		var dir = Path.GetDirectoryName(a_file) ?? "";
		var stem = Path.GetFileNameWithoutExtension(a_file);
		for (var i = 1; ; ++i) {
			var n = i == 1 ? $"{stem} (copy)" : $"{stem} (copy {i})";
			// (nor one whose learned settings still stand: a setup deleted by hand, a copy that was cut off)
			if (BadName(dir, n) == null && !Directory.Exists(LearnedDir(Path.Combine(dir, n + ".json")))) {
				return n;
			}
		}
	}

	static string Folder(string a_file) => Path.GetDirectoryName(a_file) ?? throw new ArgumentException("no folder: " + a_file);

	static string LearnedDir(string a_file) => ToolSettings.SetupConfigs(a_file);

	// the lock every save of a setup holds, in every copy of the program: never written into a data folder that is being moved, or has moved away
	static IDisposable HoldWrites(string a_setups)
	{
		var held = DataFolder.HoldWrites();
		if (Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(a_setups)) is { } data && DataFolder.WhyNotWritable(data) is { } why) {
			held.Dispose();
			throw new IOException(why);
		}
		return held;
	}

	// A copy of the setup under a_name, beside it, with the settings its tools had learned; returns the new file. Never writes
	// over a file that is there (a name taken a moment ago is refused)
	public static string Duplicate(string a_file, string a_name)
	{
		var dir = Folder(a_file);
		using var writes = HoldWrites(dir);
		if (BadName(dir, a_name) is { } why) {
			throw new ArgumentException(why);
		}
		var to = Path.Combine(dir, a_name.Trim() + ".json");
		var learned = LearnedDir(a_file);
		var learnedTo = LearnedDir(to);
		// learned settings left under that name by a setup that is gone would be the copy's (they are found by the setup's file
		// name alone), whether or not the first setup has learned any
		if (Directory.Exists(learnedTo)) {
			throw new ArgumentException(Reasons.Of(Reasons.LearnedThere, a_name.Trim(), learnedTo));
		}
		// The copy is a setup from its last step on: its learned settings are copied whole under a name of this copy's own and take
		// their place in one rename, then the setup's file takes its own. The file first, a copy cut off part way (the PC switched
		// off) would stand in the list with no learned settings or a part of them, and run its tools with that
		var configs = Folder(learnedTo);
		var staging = Path.Combine(configs, $"{Staging}{Guid.NewGuid():N}");
		var file = Path.Combine(dir, $".{Path.GetFileName(to)}.{Guid.NewGuid():N}.copying");
		var placed = false;
		try {
			foreach (var left in Directory.Exists(configs) ? Directory.GetDirectories(configs, "*").Where(d => Path.GetFileName(d).StartsWith(Staging, StringComparison.Ordinal)).ToList() : []) {
				Files.DeleteDir(left);
			}
			foreach (var left in Directory.GetFiles(dir, "*.copying").Where(f => File.GetLastWriteTimeUtc(f) < DateTime.UtcNow.AddHours(-1))) {
				Files.TryDelete(left);
			}
			File.Copy(a_file, file, false);
			NameInside(file, a_file, a_name.Trim());
			if (Directory.Exists(learned)) {
				CopyTree(learned, staging);
				Files.MoveDirectory(staging, learnedTo);
				placed = true;
			}
			File.Move(file, to, false);
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) {
			// a copy that did not come out whole is not left as a setup of its own - nor the learned settings already copied (that
			// folder was not there before this copy: refused above)
			Files.TryDelete(file);
			try {
				foreach (var d in new[] { staging, placed ? learnedTo : null }.OfType<string>().Where(Directory.Exists)) {
					Files.DeleteDir(d);
				}
			} catch (Exception e2) when (e2 is IOException or UnauthorizedAccessException) {
				throw new IOException(Reasons.Of(Reasons.CopyStuck, e.Message, learnedTo), e);
			}
			throw;
		}
		return to;
	}

	// the folder a copy's learned settings are gathered in, before they take their place
	const string Staging = ".copying in ";

	// A setup file that carries a name of its own ("name") and called itself after its file keeps doing so under the new name;
	// true when that name was changed
	static bool NameInside(string a_file, string a_was, string a_name)
	{
		// (a "name" that is no text is left as it is: it was never the file's name)
		// (read and written as the setup itself is: a file with a comment or a last comma in it is a setup too)
		if (Setup.RootOf(Files.ReadSharedText(a_file)) is not { } root || root["name"] is not JsonValue v || !v.TryGetValue<string>(out var inside) ||
		    !string.Equals(inside, Path.GetFileNameWithoutExtension(a_was), StringComparison.OrdinalIgnoreCase)) {
			return false;
		}
		root["name"] = a_name;
		Files.WriteAtomic(a_file, Setup.TextOf(root));
		return true;
	}

	// a setup's file moved to another name, also to the same name in other letters. (Wine finds the file under the new name already,
	// as it looks for names in any letters, and leaves it as it was: there it goes by way of another name)
	static void MoveFile(string a_from, string a_to)
	{
		if (Wine.Here && Files.SamePath(a_from, a_to)) {
			var between = a_from + ".renaming";
			File.Move(a_from, between);
			a_from = between;
		}
		File.Move(a_from, a_to);
	}

	// a folder moved to another name, also to the same name in other letters (Windows moves a folder onto itself only by way of
	// another name)
	static void MoveFolder(string a_from, string a_to)
	{
		if (Files.SamePath(a_from, a_to)) {
			var between = a_from + " (renaming)";
			Directory.Move(a_from, between);
			a_from = between;
		}
		Directory.Move(a_from, a_to);
	}

	internal static void CopyTree(string a_from, string a_to)
	{
		Directory.CreateDirectory(a_to);
		foreach (var f in Directory.GetFiles(a_from)) {
			Files.Copy(f, Path.Combine(a_to, Path.GetFileName(f)));
		}
		foreach (var d in Directory.GetDirectories(a_from)) {
			CopyTree(d, Path.Combine(a_to, Path.GetFileName(d)));
		}
	}

	public sealed record Renamed(string File, int Records, List<string> NotRepointed);

	// A rename under way, on record from before its first move until its last: From and To are the setup's file
	sealed record UnderWay(string From, string To);

	// the copies each save of a setup keeps, beside the runs in the program's data
	static string CopiesDir(string a_runsDir) => Path.Combine(Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(a_runsDir))) ?? a_runsDir, "Setup backups");

	static string NoteOf(string a_runsDir) => Path.Combine(a_runsDir, "rename under way.json");

	// A rename that was cut off (the PC switched off, the program ended) is finished: the setup's file had its new name already,
	// and its learned settings, its own name inside or its run records had not. Left so, its tools would run without the settings
	// they were set up with, and its runs stand under no setup. Asked at every start; nothing to do is one look at one file. Never
	// while a run or another rename holds the run lock
	public static void FinishRename(string a_runsDir)
	{
		var note = NoteOf(a_runsDir);
		if (!File.Exists(note)) {
			return;
		}
		using var held = Runner.HoldIfFree();
		if (held != null) {
			FinishUnderLock(a_runsDir);
		}
	}

	static void FinishUnderLock(string a_runsDir)
	{
		var note = NoteOf(a_runsDir);
		UnderWay? was;
		try {
			was = JsonSerializer.Deserialize<UnderWay>(Files.ReadShared(note));
		} catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException) {
			return;
		} catch (JsonException) {
			was = null;
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			return;
		}
		try {
			// (begun and not yet moved, or a setup made since under the old name: there is nothing that is surely this rename's)
			if (was is { From.Length: > 0, To.Length: > 0 } && File.Exists(was.To) && (Files.SamePath(was.From, was.To) || !File.Exists(was.From))) {
				var (from, to) = (LearnedDir(was.From), LearnedDir(was.To));
				foreach (var d in new[] { from + " (renaming)", from }.Where(d => Directory.Exists(d) && !Files.SamePath(d, to) && !Directory.Exists(to))) {
					Files.MoveDirectory(d, to);
				}
				NameInside(was.To, was.From, Path.GetFileNameWithoutExtension(was.To));
				Setup.RenameCopies(was.From, was.To, CopiesDir(a_runsDir));
				var all = true;
				foreach (var d in Directory.GetDirectories(a_runsDir)) {
					try {
						var j = Journal.Load(d);
						if (Files.SamePath(j.SetupFile, was.From) && !string.Equals(j.SetupFile, was.To, StringComparison.Ordinal)) {
							j.SetupFile = was.To;
							all &= j.TrySave();
						}
					} catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or InvalidDataException) {
						// (no run's folder, or a record that does not read: it names what it names)
					}
				}
				if (!all) {
					return;
				}
			}
			Files.Delete(note);
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) {
			// what is held now is finished at the next start: the note stays
		}
	}

	// The setup renamed to a_name, everything of it along. a_runsDir: the program's runs folder. Refused (nothing changed) while a
	// run goes or one did not finish - a put-back still to be made reads the setup by the file its record names - and while
	// another program of ours holds the run lock. A record that could not be written is named in the answer (its run then
	// shows under no setup in History; nothing of the profile depends on it)
	public static Renamed Rename(string a_file, string a_name, string a_runsDir)
	{
		var dir = Folder(a_file);
		if (BadName(dir, a_name, a_file) is { } why) {
			throw new ArgumentException(why);
		}
		using var held = Runner.HoldSoon(Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(a_runsDir)))!) ?? throw new InvalidOperationException(Reasons.RenameInRun);
		using var writes = HoldWrites(dir);
		FinishUnderLock(a_runsDir);
		var runs = new List<Journal>();
		if (Directory.Exists(a_runsDir)) {
			foreach (var d in Directory.GetDirectories(a_runsDir)) {
				try {
					// a folder without a record is no run; a folder that cannot be looked into is not taken for one without
					// (File.Exists says false for both)
					if (!Directory.EnumerateFiles(d, "journal.json", SearchOption.TopDirectoryOnly).Any()) {
						continue;
					}
					runs.Add(Journal.Load(d));
				} catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or InvalidDataException) {
					// A record that does not read may be an unfinished run's, whose put-back reads the setup by the file it names:
					// nothing moves until it reads
					throw new InvalidOperationException(Reasons.Of(Reasons.RenameUnsure, d, e.Message), e);
				}
			}
		}
		if (runs.FirstOrDefault(j => j.Unfinished) is { } open) {
			throw new InvalidOperationException(Reasons.Of(Reasons.RenameUnfinished, open.Started.ToString("MMM d HH:mm", InvariantCulture)));
		}
		var to = Path.Combine(dir, a_name.Trim() + ".json");
		var learned = LearnedDir(a_file);
		var learnedTo = LearnedDir(to);
		// (also when this setup has learned none: under the new name those leftovers would be taken for its own)
		if (!Files.SamePath(learned, learnedTo) && Directory.Exists(learnedTo)) {
			throw new InvalidOperationException(Reasons.Of(Reasons.LearnedThere, a_name.Trim(), learnedTo));
		}
		// (a note that cannot be written stops nothing: it costs a cut-off rename its finish alone)
		var note = NoteOf(a_runsDir);
		try {
			Files.WriteAtomic(note, JsonSerializer.SerializeToUtf8Bytes(new UnderWay(Path.GetFullPath(a_file), Path.GetFullPath(to))));
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
		}
		using var noted = new Noted(a_runsDir);
		MoveFile(a_file, to);
		// its learned settings go with it and its own name inside follows, or the file and the folder go back to their old names:
		// the setup never stands half renamed
		// where its learned settings stood when the rename began: looked up once (a second lookup could move an older set elsewhere
		// meanwhile, and the move and the way back would then name different folders)
		var origin = learned;
		var folderMoved = false;
		var nameChanged = false;
		try {
			if (Directory.Exists(learned) && !string.Equals(learned, learnedTo, StringComparison.Ordinal)) {
				// the same name in other letters: Windows moves a folder onto itself only by way of another name
				if (Files.SamePath(learned, learnedTo)) {
					var between = learned + " (renaming)";
					Directory.Move(learned, between);
					learned = between;
				}
				Directory.Move(learned, learnedTo);
				folderMoved = true;
			}
			nameChanged = NameInside(to, a_file, a_name.Trim());
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException) {
			Exception? stuck = null;
			try {
				// (a folder half way through a change of letters goes back to its old name too)
				if (folderMoved && Directory.Exists(learnedTo) && !Directory.Exists(origin)) {
					MoveFolder(learnedTo, origin);
				} else if (!string.Equals(learned, origin, StringComparison.Ordinal) && Directory.Exists(learned) && !Directory.Exists(origin)) {
					Directory.Move(learned, origin);
				}
				MoveFile(to, a_file);
			} catch (Exception b) when (b is IOException or UnauthorizedAccessException) {
				stuck = b;
			}
			if (stuck == null) {
				throw new IOException(Reasons.Of(Reasons.RenameNotWhole, e.Message), e);
			}
			// The way back failed too: the setup stands under its new name. Its learned settings go with it and the run records
			// follow below, so the three are never left apart; what cannot follow is named with where each one is
			// (wherever the folder stands now: under its old name, or half way through a change of letters under its " (renaming)" one)
			var standing = new[] { origin, learned }.FirstOrDefault(d => Directory.Exists(d) && !Files.SamePath(d, learnedTo));
			try {
				if (standing != null && !Directory.Exists(learnedTo)) {
					Directory.Move(standing, learnedTo);
					// (on record as moved: a later way back for the run records takes it back with the setup)
					folderMoved = true;
				}
			} catch (Exception e3) when (e3 is IOException or UnauthorizedAccessException) {
				var records = runs.Where(j => Files.SamePath(j.SetupFile, a_file)).Select(j => Path.GetFileName(j.Folder)).ToList();
				throw new IOException($"it could not be renamed whole ({e.Message}), and could not take its old name back ({stuck.Message}): the setup is now \"{to}\" and its " +
					$"learned settings are still in \"{standing}\" - move that folder to \"{learnedTo}\"" +
					(records.Count == 0 ? "" : $"; these run records still name \"{a_file}\": {string.Join(", ", records)}"), e);
			}
		}
		// Every run record that names the setup follows it. One that cannot be written stops the rename: every record names the
		// old file again and the setup goes back to its old name, so no run loses its setup in History. Where that cannot be
		// done whole, the rename stands instead, every record is written with the new name once more, and each one that still
		// does not name it - read back off the disk, not taken from memory - is named in the answer
		var matching = runs.Where(j => Files.SamePath(j.SetupFile, a_file)).ToList();
		Journal? failed = null;
		foreach (var j in matching) {
			j.SetupFile = to;
			if (!j.TrySave()) {
				failed = j;
				break;
			}
		}
		if (failed == null) {
			Setup.RenameCopies(a_file, to, CopiesDir(a_runsDir));
			noted.Whole = true;
			return new Renamed(to, matching.Count, []);
		}
		var back = true;
		foreach (var j in matching) {
			j.SetupFile = a_file;
			// (a record never written with the new name needs nothing; one whose write failed may hold either: read back)
			if (!j.TrySave() && !Names(j.Folder, a_file)) {
				back = false;
			}
		}
		// the setup and its learned settings, where they ended up, when they could not be put together again (null: together)
		string? apart = null;
		if (back) {
			var wentBack = false;
			try {
				if (nameChanged) {
					NameInside(to, to, Path.GetFileNameWithoutExtension(a_file));
				}
				if (folderMoved && Directory.Exists(learnedTo) && !Directory.Exists(origin)) {
					MoveFolder(learnedTo, origin);
				}
				MoveFile(to, a_file);
				wentBack = true;
			} catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) {
				// the setup could not go back: the rename stands, its learned settings and its own name with it, and the records
				// follow it below
				try {
					if (folderMoved && Directory.Exists(origin) && !Directory.Exists(learnedTo)) {
						MoveFolder(origin, learnedTo);
					}
					if (nameChanged) {
						NameInside(to, a_file, a_name.Trim());
					}
				} catch (Exception e2) when (e2 is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException) {
					// never a rename said to have worked: the setup and its learned settings are named where they are
					var setupNow = File.Exists(to) ? to : a_file;
					var learnedNow = Directory.Exists(learnedTo) ? learnedTo : origin;
					apart = $"the setup is at \"{setupNow}\" and its learned settings are in \"{learnedNow}\" ({e2.Message}) - close what holds them, then rename the setup again";
				}
			}
			if (wentBack) {
				throw new IOException($"the run record in \"{failed.Folder}\" could not be written (is it open in another program?) - the setup keeps its old name; close what holds it, then rename again");
			}
		}
		var notRepointed = new List<string>();
		foreach (var j in matching) {
			j.SetupFile = to;
			if (!j.TrySave() && !Names(j.Folder, to)) {
				notRepointed.Add(j.Folder);
			}
		}
		if (apart != null) {
			throw new IOException("the rename could not be finished, nor taken back whole: " + apart +
				(notRepointed.Count == 0 ? "" : $"; the run records in {string.Join(", ", notRepointed.Select(f => "\"" + Path.GetFileName(f) + "\""))} still name its old file"));
		}
		return new Renamed(to, matching.Count - notRepointed.Count, notRepointed);
	}

	// The note goes with the rename's end. One that ended with something left behind (a run record another program held) is
	// finished as a cut-off one is: tried here once more, and at the next start while anything is still held
	sealed class Noted(string a_runsDir) : IDisposable
	{
		public bool Whole { get; set; }

		public void Dispose()
		{
			if (Whole) {
				Files.TryDelete(NoteOf(a_runsDir));
			} else {
				FinishUnderLock(a_runsDir);
			}
		}
	}

	// the run record on disk in a_folder names a_setup (false: it names another, or does not read)
	static bool Names(string a_folder, string a_setup)
	{
		try {
			return Files.SamePath(Journal.Load(a_folder).SetupFile, a_setup);
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or InvalidDataException) {
			return false;
		}
	}
}
