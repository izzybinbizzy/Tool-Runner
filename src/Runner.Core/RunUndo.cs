using System.IO.Compression;

namespace ToolRunner;

// Undo the last run, and its backups kept small. Once a run has ended with nothing left to put back, the old
// outputs in its backup are packed into one zip - the folder goes only after the zip is read back. Runner.Undo unpacks them when
// the player asks for the run to be undone.
public static class RunUndo
{
	public const string OutputsFolder = "outputs";
	public const string OutputsZip = "outputs.zip";

	// what is in a run's backup as files (name relative to the folder -> size), the empty folders left out
	static Dictionary<string, long> Sizes(string a_dir) =>
		Files.Under(a_dir)
			.ToDictionary(f => Path.GetRelativePath(a_dir, f.FullName).Replace('\\', '/'), f => f.Length, StringComparer.OrdinalIgnoreCase);

	static long Mb(long a_bytes) => a_bytes / 1048576;

	// Whether a file is worth packing, by its first block. What is packed already (an archive, many textures) came out of the fastest level
	// 5.5 % bigger than it went in, and twenty times slower than laid in as it is (measured, .NET 10)
	static bool Shrinks(ReadOnlySpan<byte> a_start)
	{
		using var packed = new MemoryStream();
		using (var z = new DeflateStream(packed, CompressionLevel.Fastest, true)) {
			z.Write(a_start);
		}
		return packed.Length < a_start.Length;
	}

	// The old outputs into one zip. A zip that does not read back whole, or any failure, keeps the folder and says so - packing only
	// saves room, it never loses a backup or fails a run. It can take minutes (a terrain LOD and a DynDOLOD output are tens of
	// gigabytes), so it says what it is doing through a_doing and a Stop ends it at once, between two blocks of one file: the
	// folder is then whole as it was and the half-made zip is gone (the Stop is thrown on to the caller).
	public static void Pack(string a_backup, RunLog a_log, Action<string>? a_doing = null, CancellationToken a_ct = default)
	{
		var dir = Path.Combine(a_backup, OutputsFolder);
		var zip = Path.Combine(a_backup, OutputsZip);
		var part = zip + ".part";
		Dictionary<string, long> want;
		try {
			if (!Directory.Exists(dir) || !Files.Under(dir).Any()) {
				return;
			}
			// a link to another folder among them cannot go into a zip as the link it is: the folder stays as it is
			if (Files.LinksUnder(dir).Count > 0) {
				a_log.Detail("the old outputs stay unpacked in this run's backup: a link to another folder is among them");
				return;
			}
			Files.Delete(part);
			want = Sizes(dir);
			var bytes = want.Values.Sum();
			// The zip stands beside the folder until it has been read back: without that much room it is not begun (and a sixteenth more: a
			// file that shrinks at its start and nowhere after comes out that much bigger)
			var room = bytes + bytes / 16;
			if (InGame.FreeBytes(a_backup) < room) {
				a_log.Warn($"the old outputs stay unpacked in this run's backup: packing them needs {Mb(room)} MB free on that drive for a moment");
				return;
			}
			a_log.Detail($"packing the old outputs in this run's backup: {want.Count} file(s), {Mb(bytes)} MB");
			a_doing?.Invoke("packing the old outputs into one file");
			var said = System.Diagnostics.Stopwatch.StartNew();
			long done = 0;
			var block = new byte[1 << 20];
			using (var into = new FileStream(part, FileMode.CreateNew, FileAccess.Write, FileShare.None))
			using (var z = new ZipArchive(into, ZipArchiveMode.Create)) {
				// a folder that holds nothing is part of what an output was
				foreach (var d in new DirectoryInfo(dir).EnumerateDirectories("*", SearchOption.AllDirectories).Where(d => !d.EnumerateFileSystemInfos().Any())) {
					z.CreateEntry(Path.GetRelativePath(dir, d.FullName).Replace('\\', '/') + "/");
				}
				foreach (var name in want.Keys) {
					a_ct.ThrowIfCancellationRequested();
					var file = Path.Combine(dir, name);
					using var from = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read, block.Length, FileOptions.SequentialScan);
					var n = from.ReadAtLeast(block, block.Length, false);
					var entry = z.CreateEntry(name, Shrinks(block.AsSpan(0, n)) ? CompressionLevel.Fastest : CompressionLevel.NoCompression);
					// a time a zip cannot hold (before 1980) is kept as its first one, as .NET's own packing does
					var written = File.GetLastWriteTime(file);
					entry.LastWriteTime = written.Year is < 1980 or > 2107 ? new DateTime(1980, 1, 1, 0, 0, 0) : written;
					// a zip keeps a time to two seconds: the exact one rides in the entry's comment, so an undo brings the file back
					// with the time it had (a compare after an undo read two mods as a second or two newer)
					entry.Comment = File.GetLastWriteTimeUtc(file).Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture);
					// (and so do the marks Windows keeps with a file: one the player had locked came back open to any tool)
					entry.ExternalAttributes = (int)(File.GetAttributes(file) & Marks);
					using var to = entry.Open();
					for (; n > 0; n = from.Read(block, 0, block.Length)) {
						a_ct.ThrowIfCancellationRequested();
						to.Write(block, 0, n);
						done += n;
						if (a_doing != null && said.Elapsed > TimeSpan.FromSeconds(2)) {
							said.Restart();
							a_doing($"packing the old outputs into one file: {(bytes == 0 ? 100 : done * 100 / bytes)} %");
						}
					}
				}
			}
			a_ct.ThrowIfCancellationRequested();
			using (var z = ZipFile.OpenRead(part)) {
				var files = z.Entries.Where(e => !e.FullName.EndsWith('/')).ToList();
				if (files.Count != want.Count || files.Any(e => !want.TryGetValue(e.FullName, out var n) || n != e.Length)) {
					throw new InvalidDataException($"the zip holds {files.Count} of {want.Count} files");
				}
				// every file read back out of the zip and held against the one it was packed from, before that one is erased: a
				// list that matches says nothing of the bytes
				done = 0;
				var other = new byte[block.Length];
				foreach (var e in files) {
					a_ct.ThrowIfCancellationRequested();
					using var packed = e.Open();
					using var from = new FileStream(Path.Combine(dir, e.FullName), FileMode.Open, FileAccess.Read, FileShare.Read, block.Length, FileOptions.SequentialScan);
					while (true) {
						a_ct.ThrowIfCancellationRequested();
						var n = packed.ReadAtLeast(block, block.Length, false);
						var m = from.ReadAtLeast(other, other.Length, false);
						if (n != m || !block.AsSpan(0, n).SequenceEqual(other.AsSpan(0, m))) {
							throw new InvalidDataException($"{e.FullName} did not read back out of the zip as it was packed");
						}
						if (n == 0) {
							break;
						}
						done += n;
						if (a_doing != null && said.Elapsed > TimeSpan.FromSeconds(2)) {
							said.Restart();
							a_doing($"checking the packed old outputs: {(bytes == 0 ? 100 : done * 100 / bytes)} %");
						}
					}
				}
			}
			Files.Move(part, zip, true);
		} catch (OperationCanceledException) {
			Files.TryDelete(part);
			throw;
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or NotSupportedException or ArgumentException) {
			a_log.Warn("the old outputs stay unpacked in this run's backup: " + e.Message);
			try {
				Files.Delete(part);
			} catch (Exception e2) when (e2 is IOException or UnauthorizedAccessException) {
				// a part left behind goes with the run's backup
			}
			return;
		}
		// the zip is the whole copy from here on: a folder that will not go only takes room, and Unpack writes over what is left of it
		try {
			foreach (var f in Files.Under(dir).Where(f => f.IsReadOnly)) {
				f.IsReadOnly = false;
			}
			Files.DeleteDir(dir);
			a_log.Detail($"the old outputs in this run's backup packed: {want.Count} file(s), {Mb(want.Values.Sum())} MB into {Mb(new FileInfo(zip).Length)} MB");
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			a_log.Warn("the old outputs are packed in this run's backup, but part of their folder could not be removed: " + e.Message);
		}
	}

	const FileAttributes Marks = FileAttributes.ReadOnly | FileAttributes.Hidden;

	// the zip back into its folder, for an undo; nothing outside that folder is ever written
	public static void Unpack(string a_backup)
	{
		var zip = Path.Combine(a_backup, OutputsZip);
		if (!File.Exists(zip)) {
			return;
		}
		var into = Path.Combine(a_backup, OutputsFolder);
		// (one cut off part way left files there already, some of them marked: they are written over)
		if (Directory.Exists(into)) {
			foreach (var f in Files.Under(into).Where(f => (f.Attributes & Marks) != 0)) {
				f.Attributes &= ~Marks;
			}
		}
		Files.Retry(() => ZipFile.ExtractToDirectory(zip, into, true));
		// each file's exact time, where its entry carries one (a zip packed before it carries none: its two-second time stays)
		using (var z = ZipFile.OpenRead(zip)) {
			var root = Path.GetFullPath(into).TrimEnd('\\') + "\\";
			foreach (var e in z.Entries.Where(e => !e.FullName.EndsWith('/'))) {
				var file = Path.GetFullPath(Path.Combine(into, e.FullName));
				if (!file.StartsWith(root, StringComparison.OrdinalIgnoreCase) || !File.Exists(file)) {
					continue;
				}
				if (long.TryParse(e.Comment, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var ticks) &&
				    ticks >= DateTime.MinValue.Ticks && ticks <= DateTime.MaxValue.Ticks) {
					File.SetLastWriteTimeUtc(file, new DateTime(ticks, DateTimeKind.Utc));
				}
				if (((FileAttributes)e.ExternalAttributes & Marks) is var marks && marks != 0) {
					File.SetAttributes(file, File.GetAttributes(file) | marks);
				}
			}
		}
		Files.Delete(zip);
	}

	// what stands at a_from (its meta.ini stays) moved into a folder of its own under a_aside: what is set aside is never written over,
	// not by a second output of the same mod, not by a second press
	public static void SetAside(string a_from, string a_aside, string a_name)
	{
		static bool Meta(string a_n) => a_n.Equals("meta.ini", StringComparison.OrdinalIgnoreCase);
		if (!Directory.Exists(a_from) || !Directory.EnumerateFileSystemEntries(a_from).Any(e => !Meta(Path.GetFileName(e)))) {
			return;
		}
		var dst = Path.Combine(a_aside, a_name);
		for (var i = 2; Directory.Exists(dst); ++i) {
			dst = Path.Combine(a_aside, $"{a_name} {i}");
		}
		Files.MoveContents(a_from, dst, Meta);
	}

	// Of the files a run changed in place, the state each one had BEFORE the run: its first record. Two steps that wrote the
	// same file leave two records, and the second one's "before" is the first step's output - put back in order, an undo ended
	// on that, not on what the player had.
	// A file first kept AFTER a step had replaced its whole mod (a_parked) is left out: the copy that step parked holds what
	// stood there before the run - the file, or no file - and comes back whole; the record only says what the replacement
	// held, and laid over the mod that came back it took the player's file away again.
	public static List<KeptFile> FirstStates(IEnumerable<KeptFile> a_settled, IEnumerable<ParkRecord>? a_parked = null)
	{
		var parks = (a_parked ?? []).Where(p => p.Replaced && p.Seq > 0 && p.From != "").ToList();
		return a_settled.GroupBy(k => k.Path, StringComparer.OrdinalIgnoreCase).Select(g => g.First())
			.Where(k => !(k.Seq > 0 && parks.Any(p => p.Seq < k.Seq && Files.IsUnder(k.Path, p.From)))).ToList();
	}

	// did this run leave anything an undo would take back? (one that built nothing and put everything back did not)
	public static bool LeftSomething(Journal a_j) => a_j.OrderChanged || a_j.Built.Count > 0 || a_j.Retire.Count > 0 || a_j.Parked.Any(p => p.Replaced && !p.PutBack) ||
		a_j.UsedOld.Any(u => u.Done && u.WasOff);

	// a later run still standing that changed what undoing a_j would put back: the same setup's, one that moved the same output or tool
	// folder, or another's on the same profile or with an output of a_j's - undoing a_j would lay its old lists and outputs over that run
	static bool InTheWay(Journal a_later, Journal a_j, HashSet<string> a_folders)
	{
		if (a_later.Undone || !a_later.IsAfter(a_j) || (!a_later.Unfinished && !LeftSomething(a_later))) {
			return false;
		}
		static bool Same(string? a_a, string? a_b) => string.Equals(a_a, a_b, StringComparison.OrdinalIgnoreCase);
		static bool SamePlace(string? a_a, string? a_b) => string.IsNullOrEmpty(a_a) || string.IsNullOrEmpty(a_b) ? string.IsNullOrEmpty(a_a) && string.IsNullOrEmpty(a_b) : Files.SamePath(a_a, a_b);
		// a portable instance may be left unset in one setup and named in another: it is the folder beside its Mod Organizer
		static string? Instance(Journal a_r) => string.IsNullOrEmpty(a_r.Mo2Instance) ? Path.GetDirectoryName(a_r.Mo2Exe) : a_r.Mo2Instance;
		return Same(a_later.SetupFile, a_j.SetupFile) || a_folders.Overlaps(FoldersMoved(a_later)) ||
			(SamePlace(Instance(a_later), Instance(a_j)) &&
			 (Same(a_later.Profile, a_j.Profile) || a_later.Built.Intersect(a_j.Built, StringComparer.OrdinalIgnoreCase).Any()));
	}

	// the mods and tool folders a run emptied and still holds the old content of
	static HashSet<string> FoldersMoved(Journal a_r) =>
		a_r.Parked.Where(p => p.Replaced && !p.PutBack && (!p.IsFolder || p.Moved) && p.From != "")
			.Select(p => Path.GetFullPath(p.From).TrimEnd('\\')).ToHashSet(StringComparer.OrdinalIgnoreCase);

	// why this run cannot be undone now (null = it can): only the last run on its profile and outputs still standing, ended, with its backup there
	public static string? WhyNot(Journal a_j, IEnumerable<Journal> a_runs)
	{
		if (a_j.Undone) {
			return "this run was undone already";
		}
		// one begun is ended whatever else has changed: only that frees the profile again
		if (a_j.Undoing) {
			return null;
		}
		if (a_j.Unfinished || ((a_j.InGameAfter || a_j.FinishingUp) && a_j.OwnerAlive)) {
			return "this run did not finish - put the profile back first";
		}
		if (!LeftSomething(a_j)) {
			return "this run built nothing to undo";
		}
		var folders = FoldersMoved(a_j);
		if (a_runs.FirstOrDefault(j => InTheWay(j, a_j, folders)) is { } later) {
			return $"only the last run can be undone - a later run of \"{later.SetupName}\" changed the same profile or outputs";
		}
		if (!Directory.Exists(a_j.SnapshotDir) || !Directory.EnumerateFiles(a_j.SnapshotDir).Any()) {
			return "this run's copy of the mod and plugin lists is gone";
		}
		if (!File.Exists(Path.Combine(a_j.BackupDir, OutputsZip)) && a_j.Parked.Any(p => p.Replaced && !p.PutBack && (!p.IsFolder || p.Moved) && !Directory.Exists(p.To))) {
			return "this run's backup is gone";
		}
		return null;
	}
}
