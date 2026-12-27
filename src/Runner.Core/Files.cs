// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
using System.Buffers.Binary;
using System.Globalization;
using System.IO.Enumeration;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace ToolRunner;

// Every write the runner makes to a file it does not own goes through here: written beside the target, flushed to disk,
// then swapped in, so a crash or a power cut leaves either the old file or the new one - never half of one.
//
// And every change - a write, a move, a copy, a delete - is tried again for a couple of seconds before it counts as failed:
// an antivirus reading what was just written, the search indexer, a backup agent or an editor's preview holds a file for a
// moment and it is free again a blink later. One such moment on the run record must never fail a two-hour run.
public static partial class Files
{
	// the waits between tries, in ms: seven tries over about two seconds
	static readonly int[] Again = [30, 60, 120, 250, 500, 1000];

	// held by another program right now (a sharing or lock violation), or refused the way Windows refuses a file that is being
	// read or deleted by someone else. A file that is not there, a full disk and a bad path are never tried again
	static bool Held(Exception a_e, bool a_folder) => a_e is UnauthorizedAccessException ||
		(a_e is IOException io && ((io.HResult & 0xFFFF) is 32 or 33 || (a_folder && (io.HResult & 0xFFFF) == 5)));

	// a_folder: a folder's rename, which Windows refuses with "access denied" (as an IOException) while a file in it is open
	public static void Retry(Action a_change, bool a_folder = false)
	{
		for (var i = 0; ; ++i) {
			try {
				a_change();
				return;
			} catch (Exception e) when (i < Again.Length && Held(e, a_folder)) {
				Thread.Sleep(Again[i]);
			}
		}
	}

	static int s_writes;

	public static void WriteAtomic(string a_path, ReadOnlySpan<byte> a_bytes)
	{
		var dir = Path.GetDirectoryName(Path.GetFullPath(a_path)) ?? throw new ArgumentException("no folder: " + a_path);
		Directory.CreateDirectory(dir);
		// its own temp file for every write: two threads writing the same file at once would otherwise share one, and the bytes
		// of one be swapped in under the other's name
		var tmp = Path.Combine(dir, $".{Path.GetFileName(a_path)}.{Environment.ProcessId}.{Interlocked.Increment(ref s_writes)}.tmp");
		// a failed write (a full disk) leaves no temp file behind in the player's folder either
		try {
			using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough)) {
				fs.Write(a_bytes);
				fs.Flush(true);
			}
			// never on the word of the write alone: .NET takes one that stored less than it was given for a whole one, and a drive
			// that ran full can answer so (not Windows' own disks; a network drive, Wine). A run's record cut at 4096 bytes was
			// swapped in for the whole one, and nothing could be put back from it
			if (new FileInfo(tmp).Length is var stored && stored != a_bytes.Length) {
				throw new IOException(Reasons.Of(Reasons.NotWhole, Path.GetFileName(a_path), stored, a_bytes.Length));
			}
			Swap(tmp, a_path);
		} catch {
			TryDelete(tmp);
			throw;
		}
	}

	// A read-only file is still the player's file to keep read-only (a SkyrimPrefs.ini locked against the launcher): Windows
	// refuses to replace it, so the mark comes off for the swap and goes back on the new file
	static void Swap(string a_tmp, string a_path)
	{
		var readOnly = File.Exists(a_path) && File.GetAttributes(a_path).HasFlag(FileAttributes.ReadOnly);
		if (readOnly) {
			File.SetAttributes(a_path, File.GetAttributes(a_path) & ~FileAttributes.ReadOnly);
		}
		try {
			Naming(a_path, a_tmp, () => Retry(() => File.Move(a_tmp, a_path, true)));
		} finally {
			if (readOnly && File.Exists(a_path)) {
				File.SetAttributes(a_path, File.GetAttributes(a_path) | FileAttributes.ReadOnly);
			}
		}
	}

	public static void WriteAtomic(string a_path, string a_text, Encoding? a_encoding = null) =>
		WriteAtomic(a_path, (a_encoding ?? Utf8).GetBytes(a_text));

	// read a file another program may hold open for writing (logs, MO2's files)
	public static byte[] ReadShared(string a_path)
	{
		using var fs = new FileStream(a_path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
		// its length now; a file that grows meanwhile is read to where it stood
		var buf = new byte[fs.Length];
		var got = 0;
		while (got < buf.Length) {
			var n = fs.Read(buf, got, buf.Length - got);
			if (n == 0) {
				break;
			}
			got += n;
		}
		return got == buf.Length ? buf : buf[..got];
	}

	// ... one a run stands on (the setup, the mod and plugin lists, the run's record, what it keeps of the player's files): another
	// program that has it to itself for a moment is waited for, as for a write. (Not for a tool's log: the look at that comes again anyway)
	public static byte[] ReadPatiently(string a_path)
	{
		for (var i = 0; ; ++i) {
			try {
				return ReadShared(a_path);
			} catch (IOException e) when (i < Again.Length && (e.HResult & 0xFFFF) is 32 or 33) {
				Thread.Sleep(Again[i]);
			}
		}
	}

	// What a power cut or a full disk left of a text file: as long as it was and holding zeros, whole or from some point on, or nothing at
	// all. Null: it is not damaged that way. (UTF-16 has zeros of its own, and its mark says so)
	public static string? Damage(byte[] a_bytes) =>
		a_bytes.Length == 0 ? Reasons.Empty :
		a_bytes is [0xFF, 0xFE, ..] or [0xFE, 0xFF, ..] || !a_bytes.AsSpan().Contains((byte)0) ? null :
		a_bytes.AsSpan().ContainsAnyExcept((byte)0) ? Reasons.SomeZeros : Reasons.Zeros;

	public static string ReadSharedText(string a_path) => DecodeText(ReadShared(a_path));

	// The end of a text file another program is writing: its last a_most bytes, from the first whole line in them. For a look
	// that needs a log's last lines every few seconds - a shader log grows to megabytes, and reading all of it at each look, beside
	// a game that uses every core, was most of what the look cost. A file in UTF-16 (its mark is at its start) is read whole.
	public static string ReadSharedTailText(string a_path, int a_most)
	{
		using var fs = new FileStream(a_path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
		var mark = new byte[2];
		var utf16 = fs.Length >= 2 && fs.ReadAtLeast(mark, 2, false) == 2 && ((mark[0] == 0xFF && mark[1] == 0xFE) || (mark[0] == 0xFE && mark[1] == 0xFF));
		if (fs.Length <= a_most || utf16) {
			fs.Position = 0;
			var all = new byte[fs.Length];
			return DecodeText(all[..fs.ReadAtLeast(all, all.Length, false)]);
		}
		fs.Seek(-a_most, SeekOrigin.End);
		var tail = new byte[a_most];
		var got = fs.ReadAtLeast(tail, a_most, false);
		var line = Array.IndexOf(tail, (byte)'\n', 0, got);
		var from = line < 0 ? 0 : line + 1;
		// (no line's end in the tail - one very long line: the rest of a letter cut in two at the tail's start is left out, or
		// the whole tail would no longer read as UTF-8)
		while (line < 0 && from < got && from < 3 && (tail[from] & 0xC0) == 0x80) {
			++from;
		}
		return DecodeText(tail[from..got]);
	}

	static readonly UTF8Encoding StrictUtf8 = new(false, true);

	// UTF-8 as a file is written in it: with no mark, and with one
	public static readonly UTF8Encoding Utf8 = new(false);
	static readonly UTF8Encoding Utf8Marked = new(true);

	// the PC's own code page (what the game and most tools write a file in when they do not say): 1252 in the west, 1251 for
	// Cyrillic, 932 for Japanese ...
	static readonly Lazy<Encoding> Ansi = new(() => {
		Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
		return Encoding.GetEncoding(0);
	});

	public static Encoding AnsiEncoding => Ansi.Value;

	// the bytes begin with a mark that says how they are written (UTF-8 or UTF-16)
	public static bool HasMark(byte[] a_bytes) =>
		(a_bytes.Length >= 3 && a_bytes[0] == 0xEF && a_bytes[1] == 0xBB && a_bytes[2] == 0xBF) ||
		(a_bytes.Length >= 2 && ((a_bytes[0] == 0xFF && a_bytes[1] == 0xFE) || (a_bytes[0] == 0xFE && a_bytes[1] == 0xFF)));

	public static string DecodeText(byte[] a_bytes) => DecodeText(a_bytes, out _);

	// UTF-16 or UTF-8 by its mark; without one UTF-8 when the bytes are valid UTF-8, else the PC's own code page - the game's INIs
	// and most tools' files are written in it, and a path with an accent in one is no path that exists when it is read as UTF-8.
	// a_encoding is what to write the text back with, mark included, so a file changed and put back keeps its bytes' meaning
	public static string DecodeText(byte[] a_bytes, out Encoding a_encoding)
	{
		if (a_bytes.Length >= 2 && a_bytes[0] == 0xFF && a_bytes[1] == 0xFE) {
			a_encoding = Encoding.Unicode;
			return Encoding.Unicode.GetString(a_bytes, 2, a_bytes.Length - 2);
		}
		if (a_bytes.Length >= 2 && a_bytes[0] == 0xFE && a_bytes[1] == 0xFF) {
			a_encoding = Encoding.BigEndianUnicode;
			return Encoding.BigEndianUnicode.GetString(a_bytes, 2, a_bytes.Length - 2);
		}
		if (a_bytes.Length >= 3 && a_bytes[0] == 0xEF && a_bytes[1] == 0xBB && a_bytes[2] == 0xBF) {
			a_encoding = Utf8Marked;
			return Encoding.UTF8.GetString(a_bytes, 3, a_bytes.Length - 3);
		}
		try {
			a_encoding = Utf8;
			return StrictUtf8.GetString(a_bytes);
		} catch (DecoderFallbackException) {
			a_encoding = Ansi.Value;
			return a_encoding.GetString(a_bytes);
		}
	}

	// a name inside a file, with no mark in front: UTF-8 when its bytes are that, else the PC's own code page
	public static string DecodeName(ReadOnlySpan<byte> a_bytes)
	{
		try {
			return StrictUtf8.GetString(a_bytes);
		} catch (DecoderFallbackException) {
			return Ansi.Value.GetString(a_bytes);
		}
	}

	// the first a_count bytes as text when they are valid UTF-8 (a_text is "" when they are not)
	public static bool TryStrictUtf8(byte[] a_bytes, int a_count, out string a_text)
	{
		try {
			a_text = StrictUtf8.GetString(a_bytes, 0, a_count);
			return true;
		} catch (DecoderFallbackException) {
			a_text = "";
			return false;
		}
	}

	// a text's bytes for a file, with the mark its encoding writes (UTF-16 and UTF-8-with-mark files keep theirs)
	public static byte[] EncodeText(string a_text, Encoding a_encoding) => [.. a_encoding.GetPreamble(), .. a_encoding.GetBytes(a_text)];

	public static void Move(string a_src, string a_dst, bool a_overwrite = false) => Naming(a_src, a_dst, () => Retry(() => Over(a_dst, a_overwrite, () => {
		if (IsFileLink(a_src) && (a_overwrite || !File.Exists(a_dst))) {
			LinkMoved(a_src, a_dst);
		} else if (!MovedInPlace(a_src, a_dst, a_overwrite)) {
			CopiedOver(a_src, a_dst, a_overwrite);
		}
	})));

	// .NET's error of a refused rename names no file, and "close what holds it" helped nobody: a_file is put to it
	static void Naming(string a_file, string a_other, Action a_change)
	{
		bool Named(Exception a_e) => a_e.Message.Contains(Path.GetFileName(a_file), StringComparison.OrdinalIgnoreCase) || a_e.Message.Contains(Path.GetFileName(a_other), StringComparison.OrdinalIgnoreCase);
		try {
			a_change();
		} catch (IOException e) when (e.GetType() == typeof(IOException) && !Named(e)) {
			throw new IOException($"{e.Message} ({a_file})", e.HResult);
		} catch (UnauthorizedAccessException e) when (!Named(e)) {
			throw new UnauthorizedAccessException($"{e.Message} ({a_file})", e);
		}
	}

	// What a file is called on another drive for as long as it is not whole there. By itself Windows writes it under its own name
	// from the first byte: a move cut off in the middle (a crash, a power cut, a full disk) leaves the stump of a file in the run's
	// backup and the whole one where it was, and a put-back would then lay the stump over the whole one
	public const string Moving = ".tool runner is moving it";

	[LibraryImport("kernel32.dll", EntryPoint = "MoveFileExW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static partial bool MoveFileEx(string a_from, string a_to, uint a_flags);

	// a move that is a rename; false when the other place is on another drive (also one mounted in a folder)
	static bool MovedInPlace(string a_src, string a_dst, bool a_overwrite)
	{
		const uint MOVEFILE_REPLACE_EXISTING = 1;
		if (MoveFileEx(AnyLength(a_src), AnyLength(a_dst), a_overwrite ? MOVEFILE_REPLACE_EXISTING : 0)) {
			return true;
		}
		if (Marshal.GetLastPInvokeError() == NotSameDevice) {
			return false;
		}
		// (refused for another reason: .NET's own move says which)
		File.Move(a_src, a_dst, a_overwrite);
		return true;
	}

	// a path as Windows takes one of any length
	static string AnyLength(string a_path) => Path.GetFullPath(a_path) is var full && full.Length < 248 || full.StartsWith(@"\\?\", StringComparison.Ordinal) ? full :
		full.StartsWith(@"\\", StringComparison.Ordinal) ? @"\\?\UNC\" + full[2..] : @"\\?\" + full;

	// A new copy written through to the disk itself, before what it was made from is deleted: until Windows gets round to it, only
	// memory holds it, and a power cut would leave neither. One that cannot be written through is whole all the same
	public static void OnDisk(string a_file)
	{
		try {
			var marks = File.GetAttributes(a_file);
			var locked = marks.HasFlag(FileAttributes.ReadOnly);
			if (locked) {
				File.SetAttributes(a_file, marks & ~FileAttributes.ReadOnly);
			}
			try {
				using var f = new FileStream(a_file, FileMode.Open, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete, 1);
				f.Flush(true);
			} finally {
				if (locked) {
					File.SetAttributes(a_file, marks);
				}
			}
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
		}
	}

	// a move to another drive: whole there under its own name, or not there at all, and the one here deleted only then
	static void CopiedOver(string a_src, string a_dst, bool a_overwrite)
	{
		var part = a_dst + Moving;
		var there = File.Exists(a_dst);
		try {
			if (!a_overwrite && there) {
				throw new IOException($"{a_dst} is there already");
			}
			TryDelete(part);
			CopyWhole(a_src, part, true);
			OnDisk(part);
			File.Move(part, a_dst, a_overwrite);
		} catch {
			TryDelete(part);
			throw;
		}
		try {
			Delete(a_src);
		} catch {
			// Held here by another program: not in both places, or the next look could take either for the file. Where it took the place of
			// one that is gone now, it stays: a put-back must not leave the mod without it
			if (!there) {
				TryDelete(a_dst);
			}
			throw;
		}
	}

	// ---- links under Wine
	// Wine takes a link for what it points at, whatever is asked (Wine 9 to 11.23): a folder deleted with a link in it takes the
	// folder behind the link with it, a deleted link the file behind it, and a moved one moves that away. Linux players keep big
	// outputs on other disks that way. So whatever could meet a link is done there by Linux itself, which never goes through one

	// a file that is a link to another (told under Wine alone, which shows it as a plain one: the file it opens is another)
	static bool IsFileLink(string a_file)
	{
		if (!Wine.Here || Path.GetDirectoryName(Path.GetFullPath(a_file)) is not { } dir || FinalPath(a_file) is not { } there || FinalPath(dir) is not { } folder) {
			return false;
		}
		return !there.Equals(Path.Combine(folder, Path.GetFileName(a_file)), StringComparison.OrdinalIgnoreCase);
	}

	// a link put at another place, still pointing where it did (a link can be written as seen from where it stands)
	static void LinkMoved(string a_link, string a_to)
	{
		Wine.Sh("to=$(readlink -f -- \"$1\") && ln -sfT -- \"$to\" \"$2\" && rm -- \"$1\"", a_link, a_to);
	}

	public static void Copy(string a_src, string a_dst, bool a_overwrite = false) => Retry(() => Over(a_dst, a_overwrite, () => {
		CopyWhole(a_src, a_dst, a_overwrite);
		OnDisk(a_dst);
	}));

	// a copy that is whole or not there: what a full disk leaves of one is taken away again
	static void CopyWhole(string a_src, string a_dst, bool a_overwrite)
	{
		var there = File.Exists(a_dst);
		try {
			// (asked before the copy: a log that is still written to may have grown by its end)
			var want = new FileInfo(a_src).Length;
			File.Copy(a_src, a_dst, a_overwrite);
			if (new FileInfo(a_dst).Length is var got && got < want && new FileInfo(a_src).Length >= want) {
				throw new IOException(Reasons.Of(Reasons.NotWhole, Path.GetFileName(a_src), got, want));
			}
			// (Wine's copy goes without the read-only mark)
			if (Wine.Here && File.GetAttributes(a_src) is var marks && marks.HasFlag(FileAttributes.ReadOnly)) {
				File.SetAttributes(a_dst, marks);
			}
		} catch (IOException) when (!there) {
			TryDelete(a_dst);
			throw;
		}
	}


	// All a folder holds copied into another, for a tool to work on: each file with its time, and open to be written over whatever
	// mark the one it is a copy of has (a link in it is passed over: what it points at is not the folder's)
	public static void CopyTree(string a_from, string a_to, CancellationToken a_ct)
	{
		Directory.CreateDirectory(a_to);
		foreach (var e in new DirectoryInfo(a_from).EnumerateFileSystemInfos()) {
			a_ct.ThrowIfCancellationRequested();
			if (e.Attributes.HasFlag(FileAttributes.ReparsePoint)) {
				continue;
			}
			if (e is DirectoryInfo) {
				CopyTree(e.FullName, Path.Combine(a_to, e.Name), a_ct);
			} else {
				var to = Path.Combine(a_to, e.Name);
				Retry(() => CopyWhole(e.FullName, to, false));
				if (e.Attributes.HasFlag(FileAttributes.ReadOnly)) {
					File.SetAttributes(to, e.Attributes & ~FileAttributes.ReadOnly);
				}
			}
		}
	}

	// a file marked read-only that is to be replaced is ours to replace: Windows refuses until the mark is off
	static void Over(string a_dst, bool a_overwrite, Action a_put)
	{
		try {
			a_put();
		} catch (UnauthorizedAccessException) when (a_overwrite && File.Exists(a_dst) && File.GetAttributes(a_dst).HasFlag(FileAttributes.ReadOnly)) {
			File.SetAttributes(a_dst, FileAttributes.Normal);
			a_put();
		}
	}
	// a file that is not there is deleted already; one marked read-only is ours to delete all the same
	public static void Delete(string a_path) => Retry(() => {
		if (IsFileLink(a_path)) {
			Wine.Sh("rm -f -- \"$1\"", a_path);
			return;
		}
		try {
			File.Delete(a_path);
		} catch (UnauthorizedAccessException) when (File.Exists(a_path) && File.GetAttributes(a_path).HasFlag(FileAttributes.ReadOnly)) {
			File.SetAttributes(a_path, FileAttributes.Normal);
			File.Delete(a_path);
		}
	});

	public static void TryDelete(string a_path)
	{
		try {
			Delete(a_path);
		} catch (IOException) {
		} catch (UnauthorizedAccessException) {
		}
	}

	// a folder and everything in it; read-only files and folders inside (a tool's output often has them) do not stop it. A
	// folder Windows refuses to remove comes as an IOException with no number of Windows' own in it (.NET's
	// RemoveDirectoryInternal), a file as an UnauthorizedAccessException: both are looked at
	public static void DeleteDir(string a_dir) => Retry(() => {
		if (!Directory.Exists(a_dir)) {
			return;
		}
		if (Wine.Here) {
			// Linux takes the links out alone, where Wine would empty what they point at. The rest goes Windows' way below: Linux deletes
			// a file another program still holds without a word, and a tool that is still at work would not be noticed
			Wine.Sh("if [ -L \"$1\" ]; then rm -f -- \"$1\"; else find \"$1\" -type l -delete; fi", a_dir);
			if (!Directory.Exists(a_dir)) {
				return;
			}
		}
		// a folder that is itself a link goes as the link: what it points at is never touched
		if (IsLink(a_dir)) {
			Directory.Delete(a_dir);
			return;
		}
		try {
			// a link inside goes first, as the link alone: Windows' own delete of the whole tree asks a junction to come off as
			// a volume, and some PCs refuse that ("The parameter is incorrect")
			foreach (var link in LinksUnder(a_dir)) {
				Directory.Delete(link);
			}
			Directory.Delete(a_dir, true);
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			// (nothing in it is marked read-only: the refusal stands as it was, and Retry says whether it is tried again)
			if (!MarksOff(a_dir)) {
				throw;
			}
			Directory.Delete(a_dir, true);
		}
	});

	// the read-only mark taken off a folder and everything in it (never through a link); false when nothing carried one
	static bool MarksOff(string a_dir)
	{
		var marked = new FileSystemEnumerable<string>(a_dir, (ref FileSystemEntry a_e) => a_e.ToFullPath(), Whole) {
			ShouldIncludePredicate = (ref FileSystemEntry a_e) => (a_e.Attributes & FileAttributes.ReadOnly) != 0 && (a_e.Attributes & FileAttributes.ReparsePoint) == 0,
			ShouldRecursePredicate = (ref FileSystemEntry a_e) => (a_e.Attributes & FileAttributes.ReparsePoint) == 0,
		}.Append(a_dir).Where(p => File.GetAttributes(p).HasFlag(FileAttributes.ReadOnly)).ToList();
		foreach (var p in marked) {
			File.SetAttributes(p, File.GetAttributes(p) & ~FileAttributes.ReadOnly);
		}
		return marked.Count > 0;
	}

	static readonly EnumerationOptions Whole = new() { RecurseSubdirectories = true, AttributesToSkip = 0, IgnoreInaccessible = false };

	// Every file under a folder. A folder inside that is a link to another folder (a junction, a symbolic link) is not gone
	// into: what it points at stands somewhere else and is no part of this folder, and a link to a folder above itself would
	// never end. A folder that cannot be read stops the walk, as it stops Windows' own
	public static IEnumerable<FileInfo> Under(string a_dir) => Under<FileInfo>(a_dir, (ref FileSystemEntry a_e) => (FileInfo)a_e.ToFileSystemInfo());

	// ... each as what the caller asks of it, taken off the walk's own entry: a count, a size or a time needs no object and
	// no path made for every file
	static FileSystemEnumerable<T> Under<T>(string a_dir, FileSystemEnumerable<T>.FindTransform a_as) => new(a_dir, a_as, Whole) {
		ShouldIncludePredicate = (ref FileSystemEntry a_e) => !a_e.IsDirectory,
		ShouldRecursePredicate = (ref FileSystemEntry a_e) => (a_e.Attributes & FileAttributes.ReparsePoint) == 0,
	};

	// the links to other folders under a folder: the ones Under does not go into
	public static List<string> LinksUnder(string a_dir) =>
		[.. new FileSystemEnumerable<string>(a_dir, (ref FileSystemEntry a_e) => a_e.ToFullPath(), Whole) {
			ShouldIncludePredicate = (ref FileSystemEntry a_e) => a_e.IsDirectory && (a_e.Attributes & FileAttributes.ReparsePoint) != 0,
			ShouldRecursePredicate = (ref FileSystemEntry a_e) => (a_e.Attributes & FileAttributes.ReparsePoint) == 0,
		}];

	// a folder and the folders in it that hold nothing, removed; a link to another folder stays, and what it points at with it
	public static void DeleteEmptyDirs(string a_dir)
	{
		if (IsLink(a_dir)) {
			return;
		}
		foreach (var sub in Directory.GetDirectories(a_dir)) {
			DeleteEmptyDirs(sub);
		}
		if (!Directory.EnumerateFileSystemEntries(a_dir).Any()) {
			DeleteDir(a_dir);
		}
	}

	// (A cache step counts its cache at every look, every few seconds for as long as it runs: a grass cache is tens of
	// thousands of files, a shader cache thousands. Counted through Under, each look made an object and a path for every one
	// of them, only to throw them away)
	public static int CountFiles(string a_dir)
	{
		if (!Directory.Exists(a_dir)) {
			return 0;
		}
		var n = 0;
		foreach (var _ in Under<byte>(a_dir, (ref FileSystemEntry a_e) => 0)) {
			++n;
		}
		return n;
	}

	// Where the game keeps its own kinds of files: a mod's meshes and textures are most of a big modlist's hundreds of thousands
	// of files, and no program is ever in there
	static readonly HashSet<string> s_gameFolders = new(StringComparer.OrdinalIgnoreCase) {
		"meshes", "textures", "sound", "music", "scripts", "source", "seq", "interface", "strings", "video", "lodsettings", "grass", "shadersfx", "facegen", "materials", "dialogueviews",
	};

	// The files of these names under a folder, down to so many folders deep, the game's own folders passed over. a_list: the
	// folder is a list of mods (or of programs), whose own names say nothing: one called "Textures" is looked into
	public static IEnumerable<string> Named(string a_dir, IEnumerable<string> a_names, int a_deep, bool a_list)
	{
		var names = new HashSet<string>(a_names, StringComparer.OrdinalIgnoreCase).GetAlternateLookup<ReadOnlySpan<char>>();
		var folders = s_gameFolders.GetAlternateLookup<ReadOnlySpan<char>>();
		return new System.IO.Enumeration.FileSystemEnumerable<string>(a_dir, (ref e) => e.ToFullPath(),
			new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = a_deep, IgnoreInaccessible = true }) {
			ShouldIncludePredicate = (ref e) => !e.IsDirectory && names.Contains(e.FileName),
			ShouldRecursePredicate = (ref e) => a_list && e.Directory.Length == e.RootDirectory.Length || !folders.Contains(e.FileName),
		};
	}

	// What a write of this program's left half done beside its file when the power or the process went in the middle of it
	// (WriteAtomic's own name for it: ".<file>.<process>.<count>.tmp"). Never one this process wrote, which it may be at now: told
	// by its number and its time, as Windows gives a number out again once its process has ended
	public static void DropHalfWritten(string a_dir)
	{
		if (!Directory.Exists(a_dir)) {
			return;
		}
		foreach (var f in Directory.EnumerateFiles(a_dir).ToList()) {
			if (HalfWritten().Match(Path.GetFileName(f)) is { Success: true } m &&
			    (m.Groups[1].Value != Environment.ProcessId.ToString(CultureInfo.InvariantCulture) || File.GetLastWriteTimeUtc(f) < s_began)) {
				TryDelete(f);
			}
		}
	}

	// (every write of this process comes after this: it is set before the first of them)
	static readonly DateTime s_began = DateTime.UtcNow.AddSeconds(-1);

	[GeneratedRegex(@"^\..+\.(\d+)\.\d+\.tmp$")]
	private static partial Regex HalfWritten();

	public static long SizeOf(string a_dir)
	{
		if (!Directory.Exists(a_dir)) {
			return 0;
		}
		long sum = 0;
		foreach (var length in Under<long>(a_dir, (ref FileSystemEntry a_e) => a_e.Length)) {
			sum += length;
		}
		return sum;
	}

	// when a file under a folder was last written (never: DateTime.MinValue). Mod Organizer's own record of a mod is no file of a
	// tool's: rewritten while a tool runs, it would read as that tool's output
	public static DateTime NewestWrite(string a_dir)
	{
		if (!Directory.Exists(a_dir)) {
			return DateTime.MinValue;
		}
		var newest = DateTime.MinValue;
		foreach (var written in Under<DateTime>(a_dir, (ref FileSystemEntry a_e) => a_e.FileName.Equals("meta.ini", StringComparison.OrdinalIgnoreCase) ? DateTime.MinValue : a_e.LastWriteTimeUtc.UtcDateTime)) {
			if (written > newest) {
				newest = written;
			}
		}
		return newest;
	}

	// a file name nothing has yet at that place: "log.txt", then "log (2).txt", "log (3).txt"
	public static string FreeFile(string a_path)
	{
		var free = a_path;
		for (var i = 2; File.Exists(free) || Directory.Exists(free); ++i) {
			free = Path.Combine(Path.GetDirectoryName(a_path) ?? "", $"{Path.GetFileNameWithoutExtension(a_path)} ({i}){Path.GetExtension(a_path)}");
		}
		return free;
	}

	// everything inside a_src moved into a_dst (a rename where Windows can; across drives a copy, then a delete). No count is
	// returned: counting meant walking the whole target after every move, three walks around one terrain LOD output
	public static void MoveContents(string a_src, string a_dst, Func<string, bool>? a_skip = null)
	{
		// (each folder moved into itself would be deleted after)
		if (SamePath(a_src, a_dst)) {
			return;
		}
		Directory.CreateDirectory(a_dst);
		foreach (var entry in Directory.EnumerateFileSystemEntries(a_src)) {
			var name = Path.GetFileName(entry);
			if (a_skip?.Invoke(name) == true) {
				continue;
			}
			if (name.EndsWith(Moving, StringComparison.Ordinal)) {
				// (what a cut-off move to here left half done: the whole file is still where it came from)
				Delete(entry);
				continue;
			}
			var target = Path.Combine(a_dst, name);
			if (Directory.Exists(entry)) {
				if (IsLink(entry)) {
					MoveLink(entry, target);
				} else if (Directory.Exists(target)) {
					MoveContents(entry, target);
					DeleteDir(entry);
				} else {
					MoveDirectory(entry, target);
				}
			} else {
				Move(entry, target, true);
			}
		}
	}

	// this user's own number on this PC (the last part of the security id Windows knows the user by)
	public static string UserNumber
	{
		get {
			using var me = System.Security.Principal.WindowsIdentity.GetCurrent();
			return me.User?.Value.Split('-')[^1] ?? "0";
		}
	}

	// a folder that is there and belongs to another user of this PC - neither to this one nor to Windows or its administrators.
	// One whose owner Windows will not say is taken for another's
	public static bool IsSomeoneElses(string a_dir)
	{
		if (!Directory.Exists(a_dir)) {
			return false;
		}
		try {
			using var me = System.Security.Principal.WindowsIdentity.GetCurrent();
			return new DirectoryInfo(a_dir).GetAccessControl(System.Security.AccessControl.AccessControlSections.Owner).GetOwner(typeof(System.Security.Principal.SecurityIdentifier)) is not
				System.Security.Principal.SecurityIdentifier owner || !(owner == me.User || owner.IsWellKnown(System.Security.Principal.WellKnownSidType.BuiltinAdministratorsSid) ||
				owner.IsWellKnown(System.Security.Principal.WellKnownSidType.LocalSystemSid));
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException or System.Security.SecurityException) {
			return true;
		}
	}

	[LibraryImport("kernel32.dll", EntryPoint = "GetShortPathNameW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
	private static partial uint GetShortPathName(string a_long, [Out] char[] a_short, uint a_room);

	// the short name Windows keeps beside a long path ("C:\Users\SOMEON~1"); null when it keeps none, or the path is not there
	public static string? ShortPath(string a_path)
	{
		var room = new char[1024];
		var n = GetShortPathName(a_path, room, (uint)room.Length);
		return n > 0 && n < room.Length && new string(room, 0, (int)n) is var s && !s.Equals(a_path, StringComparison.OrdinalIgnoreCase) ? s : null;
	}

	// A program's path as a command file can hold it. Windows' command processor is told to read the file as UTF-8; Wine's reads it
	// in the old code page whatever it is told, and finds no program behind a letter that one lacks. The short names of the
	// folders are plain there. (The program's own name stays where it is plain: it is known by it once it runs)
	public static string ForCommandFile(string a_exe) =>
		!Wine.Here || a_exe.All(char.IsAscii) ? a_exe :
		Path.GetFileName(a_exe).All(char.IsAscii) && Path.GetDirectoryName(a_exe) is { } dir && ShortPath(dir) is { } plain ? Path.Combine(plain, Path.GetFileName(a_exe)) :
		ShortPath(a_exe) ?? a_exe;

	// a folder that is a link to another folder (a junction, a symbolic link)
	public static bool IsLink(string a_dir) => new DirectoryInfo(a_dir).Attributes.HasFlag(FileAttributes.ReparsePoint);

	// A link found inside what is moved goes as the link it is - never by emptying the folder it points at, which is somewhere
	// else and not part of the move. A rename moves a link; where a rename cannot (another disk, a folder already there) the move
	// stops and says so
	static void MoveLink(string a_link, string a_target)
	{
		if (Directory.Exists(a_target) || File.Exists(a_target)) {
			throw new IOException($"{a_link} is a link to another folder and {a_target} is there already - not moved; move or remove the link by hand");
		}
		if (Wine.Here) {
			LinkMoved(a_link, a_target);
			return;
		}
		try {
			Retry(() => Directory.Move(a_link, a_target), true);
		} catch (IOException e) when ((e.HResult & 0xFFFF) == NotSameDevice) {
			throw new IOException($"{a_link} is a link to another folder and cannot go to another disk - move or remove the link by hand", e);
		}
	}

	// A folder moved whole: a rename when both ends are on one volume, else a copy and a delete. Which volume a path is on
	// cannot be read off its text - a mod folder kept on another disk through a junction, a mounted volume - so Windows is asked;
	// where it will not say, the rename is tried and what it refuses as "another device" is copied
	public static void MoveDirectory(string a_src, string a_dst)
	{
		var parent = Path.GetDirectoryName(Path.GetFullPath(a_dst)) ?? throw new ArgumentException("no folder: " + a_dst);
		Directory.CreateDirectory(parent);
		// a folder that is itself a link goes as the link it is, like one found inside a folder that is moved
		if (IsLink(a_src)) {
			MoveLink(a_src, a_dst);
			return;
		}
		// .NET refuses a rename between two paths whose roots read differently before Windows is even asked (one volume reached
		// under two names: a junction on another drive, SUBST) - copied, like another volume
		var oneRoot = string.Equals(Path.GetPathRoot(Path.GetFullPath(a_src)), Path.GetPathRoot(parent), StringComparison.OrdinalIgnoreCase);
		if (oneRoot && SameVolume(a_src, parent) != false) {
			try {
				// Windows refuses to rename a folder with "access denied" while a file in it is open somewhere: tried again too
				Retry(() => Directory.Move(a_src, a_dst), true);
				return;
			} catch (IOException e) when ((e.HResult & 0xFFFF) == NotSameDevice && Directory.Exists(a_src) && !Directory.Exists(a_dst)) {
			}
		}
		if (Wine.Here && !Directory.Exists(a_dst)) {
			// (to another disk, the links in it as they are)
			Wine.Sh("mv -- \"$1\" \"$2\"", a_src, a_dst);
			return;
		}
		MoveContents(a_src, a_dst);
		DeleteDir(a_src);
	}

	const int NotSameDevice = 17;

	// Windows' own layout: its three times are pairs of 32-bit numbers, so nothing here is padded to 8 bytes
	[StructLayout(LayoutKind.Sequential, Pack = 4)]
	struct ByHandleFileInformation
	{
		public uint Attributes;
		public long Created, Accessed, Written;
		public uint VolumeSerial, SizeHigh, SizeLow, Links, IndexHigh, IndexLow;
	}

	[LibraryImport("kernel32.dll", EntryPoint = "CreateFileW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
	private static partial nint CreateFile(string a_path, uint a_access, uint a_share, nint a_security, uint a_how, uint a_flags, nint a_template);

	[LibraryImport("kernel32.dll", SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static partial bool GetFileInformationByHandle(nint a_handle, out ByHandleFileInformation a_info);

	[LibraryImport("kernel32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static partial bool CloseHandle(nint a_handle);

	[LibraryImport("kernel32.dll", SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static partial bool GetFileInformationByHandleEx(nint a_handle, int a_class, byte[] a_out, int a_size);

	// The file behind a name, by its disk and its number there (a link is followed): two names with one answer are one file. No right to
	// read it is asked for, so one another program holds for itself answers too. Null: it is not there, or its disk numbers no files
	public static (uint Disk, long Number)? Id(string a_file)
	{
		const uint ShareAll = 7, OpenExisting = 3, BackupSemantics = 0x02000000;
		var h = CreateFile(AnyLength(a_file), 0, ShareAll, 0, OpenExisting, BackupSemantics, 0);
		if (h == -1) {
			return null;
		}
		try {
			return GetFileInformationByHandle(h, out var info) && ((long)info.IndexHigh << 32 | info.IndexLow) is not 0 and var number ? (info.VolumeSerial, number) : null;
		} finally {
			CloseHandle(h);
		}
	}

	// Which file stands behind each name of a folder: its disk and its number there, both 0 where the file system tells none. Two names
	// with one number are one file (a hard link). From the folder's own list: no file is opened, which costs seconds for a hundred
	// thousand of them where opening each costs minutes. Empty: there is no such folder
	public static Dictionary<string, (uint Disk, long Number)> Numbers(string a_dir)
	{
		const uint ReadData = 1, ShareAll = 7, OpenExisting = 3, BackupSemantics = 0x02000000;
		const int FileIdBothDirectoryInfo = 10, Number = 96, Name = 104, NameLength = 60;
		var found = new Dictionary<string, (uint, long)>(StringComparer.OrdinalIgnoreCase);
		var h = CreateFile(AnyLength(a_dir), ReadData, ShareAll, 0, OpenExisting, BackupSemantics, 0);
		if (h == -1) {
			return found;
		}
		try {
			var disk = GetFileInformationByHandle(h, out var folder) ? folder.VolumeSerial : 0;
			var list = new byte[64 * 1024];
			while (GetFileInformationByHandleEx(h, FileIdBothDirectoryInfo, list, list.Length)) {
				for (var at = 0; ;) {
					var e = list.AsSpan(at);
					found[System.Text.Encoding.Unicode.GetString(e.Slice(Name, BinaryPrimitives.ReadInt32LittleEndian(e[NameLength..])))] = (disk, BinaryPrimitives.ReadInt64LittleEndian(e[Number..]));
					var next = BinaryPrimitives.ReadInt32LittleEndian(e);
					if (next == 0) {
						break;
					}
					at += next;
				}
			}
		} finally {
			CloseHandle(h);
		}
		return found;
	}

	[LibraryImport("kernel32.dll", SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static partial bool DeviceIoControl(nint a_handle, uint a_code, byte[] a_in, int a_inSize, nint a_out, int a_outSize, out int a_returned, nint a_overlapped);

	// A junction a_link that leads to the folder a_to, by Windows' own call: a command line would read a "%NAME%" in either path as a
	// variable. False, with nothing left behind, when Windows makes none or none that can be gone through (a folder on a network drive)
	public static bool Junction(string a_link, string a_to)
	{
		var to = Path.GetFullPath(a_to);
		var (named, shown) = (System.Text.Encoding.Unicode.GetBytes(@"\??\" + to), System.Text.Encoding.Unicode.GetBytes(to));
		// a mount point's data: its tag, the length of what follows the first 8 bytes, the two names' places and lengths, the names (each ends in a 0)
		const int Head = 16;
		var data = new byte[Head + named.Length + 2 + shown.Length + 2];
		BinaryPrimitives.WriteUInt32LittleEndian(data, 0xA0000003u);
		BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(4), (ushort)(data.Length - 8));
		BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(10), (ushort)named.Length);
		BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(12), (ushort)(named.Length + 2));
		BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(14), (ushort)shown.Length);
		named.CopyTo(data, Head);
		shown.CopyTo(data, Head + named.Length + 2);
		var made = !Directory.Exists(a_link);
		Directory.CreateDirectory(a_link);
		const uint GenericWrite = 0x40000000, ShareAll = 7, OpenExisting = 3, BackupSemantics = 0x02000000, OpenReparsePoint = 0x00200000, SetReparsePoint = 0x000900A4;
		var h = CreateFile(Path.GetFullPath(a_link), GenericWrite, ShareAll, 0, OpenExisting, BackupSemantics | OpenReparsePoint, 0);
		var joined = false;
		if (h != -1) {
			try {
				joined = DeviceIoControl(h, SetReparsePoint, data, data.Length, 0, 0, out _, 0);
			} finally {
				CloseHandle(h);
			}
		}
		if (joined) {
			try {
				_ = Directory.EnumerateFileSystemEntries(a_link).Any();
				return true;
			} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
				// (made, but it leads nowhere Windows goes)
			}
		}
		if (joined || made) {
			// (the link or the empty folder alone)
			Directory.Delete(a_link);
		}
		return false;
	}

	[DllImport("kernel32.dll", EntryPoint = "GetFinalPathNameByHandleW", CharSet = CharSet.Unicode, SetLastError = true)]
	static extern uint GetFinalPathNameByHandle(nint a_handle, [Out] char[] a_path, uint a_length, uint a_flags);

	// Where a folder that is there really is, as Windows itself names it: a junction, a link, a SUBST drive letter or a mapped
	// network drive followed to the folder behind it (a network folder as \\server\share\...). Null when Windows will not say
	public static string? FinalPath(string a_dir)
	{
		const uint ReadAttributes = 0x80, ShareAll = 7, OpenExisting = 3, BackupSemantics = 0x02000000;
		var h = CreateFile(Path.GetFullPath(a_dir), ReadAttributes, ShareAll, 0, OpenExisting, BackupSemantics, 0);
		if (h == -1) {
			return null;
		}
		try {
			var name = new char[1024];
			var n = GetFinalPathNameByHandle(h, name, (uint)name.Length, 0);
			// (too small: Windows says how much it needs, and it is asked once more with that)
			if (n >= name.Length) {
				name = new char[n + 1];
				n = GetFinalPathNameByHandle(h, name, (uint)name.Length, 0);
			}
			if (n == 0 || n >= name.Length) {
				return null;
			}
			return PlainFinalName(new string(name, 0, (int)n));
		} finally {
			CloseHandle(h);
		}
	}

	// Windows' final name of a folder as a plain path: "\\?\C:\x" is C:\x, a share's "\\?\UNC\server\share\x" is
	// \\server\share\x
	public static string PlainFinalName(string a_name) =>
		a_name.StartsWith(@"\\?\UNC\", StringComparison.Ordinal) ? @"\\" + a_name[8..] : a_name.StartsWith(@"\\?\", StringComparison.Ordinal) ? a_name[4..] : a_name;

	// the volume a folder is really on (a junction is followed to where it leads); null when Windows will not say
	static uint? VolumeOf(string a_dir)
	{
		const uint ReadAttributes = 0x80, ShareAll = 7, OpenExisting = 3, BackupSemantics = 0x02000000;
		var h = CreateFile(Path.GetFullPath(a_dir), ReadAttributes, ShareAll, 0, OpenExisting, BackupSemantics, 0);
		if (h == -1) {
			return null;
		}
		try {
			return GetFileInformationByHandle(h, out var info) ? info.VolumeSerial : null;
		} finally {
			CloseHandle(h);
		}
	}

	// null = not known
	public static bool? SameVolume(string a_dirA, string a_dirB) => VolumeOf(a_dirA) is { } a && VolumeOf(a_dirB) is { } b ? a == b : null;

	// the nearest folder at or above a_path that is there (a backup folder a run has yet to make is asked about through its parent)
	static string? Standing(string a_path)
	{
		// (a setting left empty names no place at all)
		if (string.IsNullOrWhiteSpace(a_path)) {
			return null;
		}
		for (var d = Path.GetFullPath(a_path); !string.IsNullOrEmpty(d); d = Path.GetDirectoryName(d)) {
			if (Directory.Exists(d)) {
				return d;
			}
		}
		return null;
	}

	// One name per disk a path really stands on, for adding up what a run needs on each: the volume Windows names for it (a mods
	// folder kept on another disk through a junction counts on that disk), else the path's own root
	public static string VolumeKey(string a_path)
	{
		var root = Path.GetPathRoot(Path.GetFullPath(a_path)) ?? "";
		return Standing(a_path) is { } d && VolumeOf(d) is { } serial ? serial.ToString("X8", InvariantCulture) : root.ToUpperInvariant();
	}

	[LibraryImport("kernel32.dll", EntryPoint = "GetDiskFreeSpaceExW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static partial bool GetDiskFreeSpaceEx(string a_dir, out ulong a_freeToCaller, out ulong a_total, out ulong a_free);

	// the room this user may still write on the disk a path stands on (a junction followed, a quota counted); null when Windows
	// will not say (a drive that is not there, a share that does not answer)
	public static long? FreeOn(string a_path) =>
		Standing(a_path) is { } d && GetDiskFreeSpaceEx(d, out var free, out _, out _) ? (long)Math.Min(free, long.MaxValue) : null;

	// A text file the program only ever adds to (its crash notes, a log appended to at each use) is kept to a size: once it would
	// pass a_most bytes, what it holds moves to "<name> (older)<ext>" beside it - the one before that goes - and the file starts
	// again. The two together never hold more than twice a_most, and the newest lines are always in the file itself. A file another
	// program holds right now is left to grow a little longer: the next call rolls it
	public static void RollIfOver(string a_path, long a_most, long a_adding = 0)
	{
		try {
			var f = new FileInfo(a_path);
			if (f.Exists && f.Length + a_adding > a_most) {
				Move(a_path, Path.Combine(f.DirectoryName ?? "", Path.GetFileNameWithoutExtension(a_path) + " (older)" + f.Extension), true);
			}
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
		}
	}

	public static void AppendCapped(string a_path, string a_text, long a_most)
	{
		RollIfOver(a_path, a_most, a_text.Length);
		File.AppendAllText(a_path, a_text);
	}

	// (an empty text names no place: it is under nothing and the same as nothing - a setting left empty reaches both)
	public static bool IsUnder(string a_path, string a_root)
	{
		if (string.IsNullOrWhiteSpace(a_path) || string.IsNullOrWhiteSpace(a_root)) {
			return false;
		}
		var p = Path.GetFullPath(a_path).TrimEnd('\\') + "\\";
		var r = Path.GetFullPath(a_root).TrimEnd('\\') + "\\";
		return p.StartsWith(r, StringComparison.OrdinalIgnoreCase);
	}

	// The same file or folder, however each path leads to it (a junction, a link, a SUBST drive letter). Windows names a running
	// program by the path it was started with: a Mod Organizer opened from its real folder would be "another" one to a setup that
	// reaches it through a link
	public static bool SamePlace(string a_a, string a_b) =>
		SamePath(a_a, a_b) || FinalPath(a_a) is { } a && FinalPath(a_b) is { } b && SamePath(a, b);

	public static bool SamePath(string a_a, string a_b) =>
		!string.IsNullOrWhiteSpace(a_a) && !string.IsNullOrWhiteSpace(a_b) &&
		string.Equals(Path.GetFullPath(a_a).TrimEnd('\\'), Path.GetFullPath(a_b).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
}

// A text file another program keeps adding to (a log), read whole as it grows: the first look reads all of it, each later one
// only what was added since - a log of megabytes is not read and decoded again every few seconds for the lines at its start.
// Whole lines are kept; a line still being written is given with the rest and read again at the next look, so a letter cut in
// two by the look is never kept. A file that was replaced (another path, shorter, other first bytes) is read from its start again.
// How the file is written (UTF-8, or the PC's own code page) is told by its whole lines alone, and told again when a later
// line does not fit: a look that ends inside a letter settles nothing.
public sealed class GrowingText
{
	const int HeadSize = 64;
	const int Utf8 = 65001;

	string? _path;
	// the whole lines read so far, and where the next one starts in the file
	string _lines = "";
	long _pos;
	byte[] _head = [];
	Encoding _how = new UTF8Encoding(false);

	// False: the lines read so far are not kept, and Read gives only what the look added (Added). For a reader that takes
	// what it needs from each addition: kept whole, a log of megabytes was made anew as one text at every look that found
	// a new line
	public bool KeepAll { get; init; } = true;

	// what the last Read found new: the whole lines that were not there at the look before - every whole line, when the
	// file was read from its start (Restarted)
	public string Added { get; private set; } = "";

	// the line still being written at the last Read (it has no end yet, and is read again at the next look)
	public string Unfinished { get; private set; } = "";

	// the last Read began the file from its start: its first look, a file that was replaced, or one that turned out to be
	// written another way than its first lines said
	public bool Restarted { get; private set; }

	public string Read(string a_path)
	{
		using var fs = new FileStream(a_path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
		// its length read once: the file may shrink while it is looked at, and a second reading must never undercut the first
		var length = fs.Length;
		var head = new byte[(int)Math.Min(HeadSize, length)];
		var headGot = fs.ReadAtLeast(head, head.Length, false);
		var same = Math.Min(headGot, _head.Length);
		// (two bytes a letter: a line's end found byte by byte would cut a letter in two - such a file is read whole each time)
		var whole = Wide(_how) || _pos == 0 || !string.Equals(a_path, _path, StringComparison.OrdinalIgnoreCase) || length < _pos || same < _head.Length ||
			!head.AsSpan(0, same).SequenceEqual(_head.AsSpan(0, same));
		if (!whole) {
			fs.Position = _pos;
			var added = new byte[length - _pos];
			var read = fs.ReadAtLeast(added, added.Length, false);
			var end = LineEnd(added, read);
			// New lines that are no UTF-8, in a file whose lines so far (plain letters only) had passed for it: the file is in
			// the PC's own code page, and is read from its start again as that
			string? lines = null;
			if (_how.CodePage != Utf8 || Files.TryStrictUtf8(added, end, out lines)) {
				(Added, Unfinished, Restarted) = (lines ?? _how.GetString(added, 0, end), end == read ? "" : _how.GetString(added, end, read - end), false);
				_pos += end;
				// (a file that was shorter than the head kept of it has grown past it: the head is filled up, so a replaced file is told)
				if (_head.Length < HeadSize) {
					_head = head[..headGot];
				}
				if (!KeepAll) {
					return Added;
				}
				_lines += Added;
				return Unfinished == "" ? _lines : _lines + Unfinished;
			}
		}
		fs.Position = 0;
		var all = new byte[fs.Length];
		var got = fs.ReadAtLeast(all, all.Length, false);
		// (two bytes a letter, told by its mark: a line's end found byte by byte would cut a letter in two)
		var cut = Files.HasMark(all) && all[0] != 0xEF ? 0 : LineEnd(all, got);
		_path = a_path;
		_head = all[..Math.Min(HeadSize, got)];
		_pos = cut;
		Restarted = true;
		if (cut == 0) {
			// no whole line yet, or two bytes a letter: nothing is kept, and the next look reads all of it again
			_lines = "";
			var text = Files.DecodeText(all[..got], out _how);
			(Added, Unfinished) = Wide(_how) ? (text, "") : ("", text);
			// (a reader that takes only what each look added gets only that: the unfinished line comes with the look that ends it)
			return KeepAll ? text : Added;
		}
		// each part decoded once: the whole lines, which alone tell how the file is written, then what follows them
		var wholeLines = Files.DecodeText(all[..cut], out _how);
		(Added, Unfinished) = (wholeLines, cut == got ? "" : _how.GetString(all, cut, got - cut));
		if (!KeepAll) {
			_lines = "";
			return Added;
		}
		_lines = wholeLines;
		return Unfinished == "" ? _lines : _lines + Unfinished;
	}

	static bool Wide(Encoding a_how) => a_how.CodePage is 1200 or 1201;

	// where the last whole line ends (0: there is none)
	static int LineEnd(byte[] a_bytes, int a_count) => a_count == 0 ? 0 : Array.LastIndexOf(a_bytes, (byte)'\n', a_count - 1) + 1;
}
