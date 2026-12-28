// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
using System.Text.RegularExpressions;

namespace ToolRunner;

// Clean removal: everything the program keeps of its own goes to the Recycle Bin - its data folder (setups,
// run records, learned tool settings, themes, the change history) and the run backups it made in each setup's backup folder.
// The output mods the tools made stay in Mod Organizer: they are part of the player's load order, and Mod Organizer removes them.
// With Vortex its extension there and the lists beside it go too - or stay with the setups, whose tools are listed in them.
// Refused while a run goes, and while a run still needs its profile put back.
public static class DataRemoval
{
	public sealed record Plan(List<string> Remove, List<string> Kept, string? Refused, string DataDir = "");

	public const string RunGoing = "a run is going - wait for it to end";
	public const string RunUnfinished = "a run did not finish - put the profile back first, or its switched-off outputs stay off";
	// why removal may not go ahead now (null = it may): a run going or not put back, or a record that does not read. One read
	// of each record answers all of it and gives a_runs, so no record counts as finished in one look and unreadable in the next
	static string? Busy(string a_dataDir, out List<Journal> a_runs)
	{
		a_runs = [];
		(string Folder, Exception Why)? bad;
		try {
			(a_runs, bad) = Journal.AllOrUnreadable(Runner.RunsDir(a_dataDir));
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			return Reasons.Of(Reasons.RemoveRecords, e.Message);
		}
		var all = a_runs;
		return all.Any(j => j.Live && j.OwnerAlive) ? RunGoing :
			all.Any(j => j.Unfinished) ? RunUnfinished :
			bad is { } b ? Reasons.Of(Reasons.RemoveRecord, Path.GetFileName(b.Folder), b.Why.Message) : null;
	}

	public static Plan Make(string a_dataDir, bool a_keepSetups)
	{
		var remove = new List<string>();
		var kept = new List<string>();
		var refused = Busy(a_dataDir, out var runs);
		var vortex = runs.Where(j => Vortex.Is(j.Mo2Exe)).Select(j => j.Mo2Instance).ToList();
		var setups = Path.Combine(a_dataDir, "Setups");
		// each setup's own run backups, by the run-folder name the runner gives them; nothing else in that folder is touched. A setup
		// that cannot be read, or a folder that cannot be listed, refuses the removal: its backups would be left behind unseen
		try {
			if (Directory.Exists(setups)) {
				// (the program's own files beside the setups are no setups: a damaged one names no backups)
				foreach (var f in Directory.GetFiles(setups, "*.json").Where(f => !Setup.IsStore(f))) {
					Setup s;
					try {
						s = Setup.Load(f);
					} catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or System.Text.Json.JsonException) {
						refused ??= Reasons.Of(Reasons.RemoveSetup, Path.GetFileName(f), e.Message);
						continue;
					}
					remove.AddRange(BackupsOf(s.BackupDir, s.Name, ref refused));
					if (Vortex.Is(s.Mo2Exe)) {
						vortex.Add(s.Mo2Instance);
					}
				}
			}
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			refused ??= Reasons.Of(Reasons.RemoveSetups, e.Message);
		}
		// a setup deleted since still has its run records, and each names its own backup folder - taken only when that folder is
		// named the way the runner names a run backup, so a record that points anywhere else removes nothing
		remove.AddRange(runs.Select(RunBackup).OfType<string>());
		// its work folder in ProgramData (FasterNGIO's wrapper), under the new and the old name
		// (one another user of this PC has there is theirs)
		foreach (var work in WorkRoots.Where(w => Directory.Exists(w) && !Files.IsSomeoneElses(w))) {
			remove.Add(work);
		}
		if (!a_keepSetups) {
			var there = vortex.Select(v => string.IsNullOrWhiteSpace(v) ? Vortex.DefaultData : v).Distinct(StringComparer.OrdinalIgnoreCase)
				.SelectMany(v => Vortex.Extension.ToRemove(v, kept)).ToList();
			if (there.Count > 0 && Vortex.OpenProbe()) {
				refused ??= Reasons.RemoveVortexOpen;
			}
			remove.AddRange(there);
		}
		if (Directory.Exists(a_dataDir)) {
			if (a_keepSetups && Directory.Exists(setups)) {
				// the settings kept from each setup's tools stay with the setups
				var configs = ToolSettings.ConfigsDir(setups);
				kept.Add(setups);
				if (Directory.Exists(configs)) {
					kept.Add(configs);
				}
				remove.AddRange(Directory.EnumerateFileSystemEntries(a_dataDir).Where(e => !Files.SamePath(e, setups) && !Files.SamePath(e, configs)));
			} else {
				remove.Add(a_dataDir);
			}
		}
		// one spelling per folder (a setup's own listing and a run record may write the same one differently)
		return new Plan(remove.Select(p => Path.TrimEndingDirectorySeparator(Path.GetFullPath(p))).Distinct(StringComparer.OrdinalIgnoreCase).ToList(),
			kept, refused, a_dataDir);
	}

	// the offline tests point this elsewhere (the real ProgramData folders are never touched by a test)
	public static IEnumerable<string> WorkRoots { get; set; } = [Brand.WorkRoot, .. Brand.OldWorkRoots];

	public static List<string> BackupsOf(string a_backupDir, string a_setupName)
	{
		string? ignored = null;
		return BackupsOf(a_backupDir, a_setupName, ref ignored);
	}

	// the backup folder a run record names, when it is one: null for a record that points anywhere else
	public static string? RunBackup(Journal a_j)
	{
		if (string.IsNullOrWhiteSpace(a_j.BackupDir) || string.IsNullOrWhiteSpace(a_j.SetupName)) {
			return null;
		}
		// named like a run backup AND holding the copy of the run's profile every run backup starts with
		var dir = Path.TrimEndingDirectorySeparator(Path.GetFullPath(a_j.BackupDir));
		return RunBackupName(a_j.SetupName).IsMatch(Path.GetFileName(dir)) && !string.IsNullOrWhiteSpace(a_j.Profile) &&
		       Directory.Exists(Path.Combine(dir, "profile " + a_j.Profile)) ? dir : null;
	}

	static Regex RunBackupName(string a_setupName) => new(@"^\d{4}-\d\d-\d\d \d\d-\d\d-\d\d " + Regex.Escape(a_setupName) + "$");

	// a backup folder that cannot be listed sets a_problem (the removal is then refused, never silently incomplete)
	static List<string> BackupsOf(string a_backupDir, string a_setupName, ref string? a_problem)
	{
		if (a_backupDir == "" || !Directory.Exists(a_backupDir)) {
			return [];
		}
		var own = RunBackupName(a_setupName);
		try {
			return Directory.GetDirectories(a_backupDir).Where(d => own.IsMatch(Path.GetFileName(d))).ToList();
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			a_problem ??= Reasons.Of(Reasons.RemoveBackups, a_backupDir, e.Message);
			return [];
		}
	}

	// a path on a network or cloud-mapped drive: Windows deletes it for good there instead of putting it in the Recycle Bin
	public static Func<string, bool> OnNetwork { get; set; } = a_path => {
		var full = Path.GetFullPath(a_path);
		if (full.StartsWith(@"\\", StringComparison.Ordinal)) {
			return true;
		}
		try {
			return new DriveInfo(Path.GetPathRoot(full)!).DriveType is DriveType.Network or DriveType.NoRootDirectory or DriveType.Unknown;
		} catch (Exception e) when (e is ArgumentException or IOException) {
			return true;
		}
	};

	[System.Runtime.InteropServices.DllImport("kernel32.dll", EntryPoint = "GetVolumeNameForVolumeMountPointW", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)]
	[return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
	static extern bool GetVolumeNameForVolumeMountPoint(string a_root, [System.Runtime.InteropServices.Out] char[] a_name, uint a_length);

	[System.Runtime.InteropServices.DllImport("kernel32.dll", EntryPoint = "GetVolumePathNameW", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)]
	[return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
	static extern bool GetVolumePathName(string a_path, [System.Runtime.InteropServices.Out] char[] a_root, uint a_length);

	// How much the Recycle Bin of a path's drive takes at most, in bytes; 0 = that drive keeps no bin (a stick, a card, a bin
	// switched off). Windows keeps the limit per drive (measured on a PC with two 900 GB drives: about 46 and 50 GB), and what is
	// bigger than it is not recycled: asked without its own questions, as here, Windows deletes it for good. A drive Windows
	// holds no limit for yet is judged by Windows' own starting rule (a tenth of the first 40 GB and a twentieth of the rest).
	// The offline tests answer for it.
	public static Func<string, long> BinRoom { get; set; } = a_path => {
		if (Wine.Here) {
			// (Linux's trash has no size of its own; what a disk cannot take is said by Wine.Trash)
			return long.MaxValue;
		}
		var full = Path.GetFullPath(a_path);
		// The volume the path really stands on: a folder another disk is mounted in has that disk's bin and that disk's limit,
		// never those of the drive letter in front. A volume with no drive letter of its own is judged by what Windows keeps
		// for it; with nothing kept it counts as having no bin (what would go there is then left in place and named)
		var mount = new char[520];
		// (a lookup Windows refuses names no volume: judged by the drive letter in front, it could be the wrong disk's bin - no bin, then)
		if (!GetVolumePathName(full, mount, (uint)mount.Length)) {
			return 0;
		}
		var root = new string(mount).TrimEnd('\0');
		DriveInfo? drive = null;
		if (root.Length <= 3) {
			try {
				drive = new DriveInfo(root);
				if (drive.DriveType == DriveType.Removable) {
					return 0;
				}
			} catch (Exception e) when (e is ArgumentException or IOException) {
				return 0;
			}
		}
		var name = new char[64];
		if (GetVolumeNameForVolumeMountPoint(root, name, (uint)name.Length) && new string(name).TrimEnd('\0') is var volume &&
		    Regex.Match(volume, @"\{[0-9a-fA-F-]+\}") is { Success: true } id) {
			using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\BitBucket\Volume\" + id.Value);
			if (key?.GetValue("NukeOnDelete") is int nuke && nuke != 0) {
				return 0;
			}
			if (key?.GetValue("MaxCapacity") is int mb && mb > 0) {
				return mb * 1048576L;
			}
		}
		if (drive == null) {
			return 0;
		}
		const long FortyGb = 40L << 30;
		try {
			var size = drive.TotalSize;
			return Math.Min(size, FortyGb) / 10 + Math.Max(0, size - FortyGb) / 20;
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			return 0;
		}
	};

	static long SizeOf(string a_path) => Directory.Exists(a_path) ? Files.SizeOf(a_path) : File.Exists(a_path) ? new FileInfo(a_path).Length : 0;

	// every entry of the plan to the Recycle Bin; returns what could not go, each with why (a_recycle is for the offline tests)
	public static List<string> Carry(Plan a_plan, Func<string, string?>? a_recycle = null)
	{
		if (a_plan.Refused != null) {
			throw new InvalidOperationException(a_plan.Refused);
		}
		// the run lock through the whole removal, and the check made again under it: a run started from the command line while the
		// list was on screen is never left without its record and backups
		using var hold = a_plan.DataDir == "" ? null : Runner.HoldSoon(a_plan.DataDir) ?? throw new InvalidOperationException(Reasons.RemoveStarted);
		if (a_plan.DataDir != "" && Busy(a_plan.DataDir, out _) is { } now) {
			throw new InvalidOperationException(now);
		}
		var recycle = a_recycle ?? Recycle;
		var failed = new List<string>();
		foreach (var p in a_plan.Remove.Where(p => File.Exists(p) || Directory.Exists(p))) {
			if (OnNetwork(p)) {
				failed.Add(Reasons.Of(Reasons.KeptNetwork, p));
				continue;
			}
			// "to the Recycle Bin, never erased" holds only for what fits the bin: what does not is left where it is, and named
			try {
				var (size, room) = (SizeOf(p), BinRoom(p));
				// (a drive with no bin takes nothing, an empty file or folder included)
				if (room == 0 || size > room) {
					failed.Add(room == 0 ? Reasons.Of(Reasons.KeptNoBin, p) : Reasons.Of(Reasons.KeptTooBig, p, $"{size / 1048576:#,0}", $"{room / 1048576:#,0}"));
					continue;
				}
			} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
				failed.Add(Reasons.Of(Reasons.KeptUnmeasured, p, e.Message));
				continue;
			}
			if (recycle(p) is { } why) {
				failed.Add($"{p}: {why}");
			}
		}
		return failed;
	}

	// to the Recycle Bin (never erased) through Windows' own file operation, as Microsoft.VisualBasic's FileSystem calls it - never
	// a hand-rolled SHFileOperationW; null = gone, else why not
	static string? Recycle(string a_path)
	{
		if (Wine.Here) {
			return Wine.Trash(a_path) ?? (File.Exists(a_path) || Directory.Exists(a_path) ? Reasons.Still : null);
		}
		try {
			var full = Path.GetFullPath(a_path);
			if (Directory.Exists(full)) {
				Microsoft.VisualBasic.FileIO.FileSystem.DeleteDirectory(full, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
			} else if (File.Exists(full)) {
				Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(full, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
			}
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException or OperationCanceledException or System.Security.SecurityException) {
			return e.Message;
		}
		return File.Exists(a_path) || Directory.Exists(a_path) ? Reasons.Still : null;
	}
}
