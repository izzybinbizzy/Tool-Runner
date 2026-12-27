// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
using System.Runtime.InteropServices;
using Microsoft.Win32;
using ToolRunner.Steps;

namespace ToolRunner;

// The PC-level pre-checks: things outside the setup that break a run part way. Each check is a plain function of what it
// read, so the offline tests feed it made-up readings; the probes that read this PC are properties a test can replace.
public static partial class SystemChecks
{
	// a_rebuilt: the output mods this run builds again
	public static List<Issue> Run(Mo2Instance a_mo2, Profile a_profile, IEnumerable<(string What, string Dir)> a_folders, IReadOnlyCollection<string>? a_rebuilt = null)
	{
		var folders = a_folders.ToList();
		var outList = new List<Issue>();
		// a check that cannot read what it needs is told and the others still run - it never ends the pre-check
		void Guard(string a_what, Func<IEnumerable<Issue>> a_check)
		{
			try {
				outList.AddRange(a_check());
			} catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException or System.ComponentModel.Win32Exception or
			                            ArgumentException or NotSupportedException or InvalidOperationException or DllNotFoundException or EntryPointNotFoundException) {
				outList.Add(new Issue("", false, $"could not check {a_what}: {e.Message}"));
			}
		}
		var self = SelfAdmin();
		if (a_mo2.Vortex == null) {
			Guard("how Mod Organizer runs", () => self ? Admin(true, false, false) : Admin(false, Mo2Unreadable(a_mo2), false));
			Guard("whether Mod Organizer is set to run as administrator", () => self ? [] : Admin(false, false, AdminFlagged(a_mo2.Exe)));
			Guard("for another Mod Organizer", () => OtherMo2(Mo2Paths(), a_mo2.Exe));
			Guard("whether Mod Organizer has questions to ask first", () => FirstQuestions(a_mo2, Mo2Version(a_mo2.Exe), Mo2HidesReminder(), Mo2Paths()));
		} else if (self) {
			Guard("how this program runs", () => Admin(true, false, false));
		}
		// (where each plugin lies takes a look into every mod's folder: once for both)
		Dictionary<string, string>? paths = null;
		Guard("the plugin limit", () => PluginLimit(CountPlugins(a_profile, paths ??= a_profile.PluginPaths())));
		Guard("the plugins' files", () => DamagedPlugins(a_profile, a_rebuilt ?? [], paths ??= a_profile.PluginPaths()));
		Guard("the output plugins' places", () => PluginPlaces.Check(a_profile.ActivePlugins()));
		Guard("whether Windows waits to restart", () => Power(RestartPending(), null));
		Guard("the battery level", () => Power(false, Battery()));
		Guard("whether Steam is updating the game", () => SteamUpdate(a_mo2.GameDir, SteamRunning()));
		Guard("the folders' path lengths", () => LongPaths(folders.Select(f => f.Dir)));
		Guard("the PC's memory", () => Memory(MemoryProbe()));
		var notes = new List<Issue>();
		Guard("for folders that cause trouble", () => TroubleFolders(ReadTrouble(folders, notes)).ToList());
		outList.AddRange(notes);
		return outList;
	}

	// ---- Mod Organizer's own first questions: at an instance's first start (its game's wiki, the categories), and at the first start
	// of 2.5 or newer on an older instance (the categories again). They hold it before it takes any request, and each is the
	// player's to answer: known from its ini before a run, not five minutes into one (its source, 2.5.2: MainWindow::showEvent)
	public static Func<string, Version?> Mo2Version { get; set; } = a_exe => {
		var v = System.Diagnostics.FileVersionInfo.GetVersionInfo(a_exe);
		return v.FileMajorPart == 0 ? null : new Version(v.FileMajorPart, v.FileMinorPart, v.FileBuildPart);
	};

	// "Don't show this again" of the second one
	public static Func<bool> Mo2HidesReminder { get; set; } = () =>
		Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Mod Organizer Team\Mod Organizer", "HideCategoryReminder", null) is string s && s.Equals("true", StringComparison.OrdinalIgnoreCase);

	public static IEnumerable<Issue> FirstQuestions(Mo2Instance a_mo2, Version? a_exe, bool a_hidden, IReadOnlyList<string> a_open)
	{
		// (one that is open may have asked already: what it was told is in its ini once it closes)
		if (a_open.Any(p => Files.SamePlace(p, a_mo2.Exe))) {
			yield break;
		}
		if (a_mo2.NeverOpened) {
			yield return new Issue("", true, "Mod Organizer has not been opened with this instance yet and asks its first questions when it is - open it once, answer them, close it");
		} else if (a_exe >= new Version(2, 5) && !a_hidden && (!Version.TryParse(a_mo2.LastOpenedWith, out var last) || last < new Version(2, 5))) {
			yield return new Issue("", true, "Mod Organizer has not been opened with this instance since its update to 2.5 or newer and asks about the categories when it is - open it once, answer that, close it");
		}
	}

	// ---- the PC's memory: the LOD tools are the usual "out of memory" (dyndolod.info/FAQ), so a
	// PC low on memory is told before an hour of work, never stopped - the tools may still manage
	[StructLayout(LayoutKind.Sequential)]
	struct MemoryStatus
	{
		public uint Length, Load;
		public ulong TotalPhys, AvailPhys, TotalPageFile, AvailPageFile, TotalVirtual, AvailVirtual, AvailExtendedVirtual;
	}

	[LibraryImport("kernel32.dll", SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static partial bool GlobalMemoryStatusEx(ref MemoryStatus a_status);

	// (total, free) physical memory in GB, or null when Windows does not say
	public static Func<(double Total, double Free)?> MemoryProbe { get; set; } = () => {
		var m = new MemoryStatus { Length = (uint)Marshal.SizeOf<MemoryStatus>() };
		return GlobalMemoryStatusEx(ref m) ? (m.TotalPhys / 1073741824.0, m.AvailPhys / 1073741824.0) : null;
	};

	// Steam changing the game under a run. Steam's own record of the game (appmanifest_489830.acf in the steamapps
	// folder above "common") says what it is doing - when the record is of this very folder; another copy in the same library, GOG or a
	// modlist's own copy has nothing to read. Only a state of real work with Steam running refuses a run: a queued or paused update
	// (a player staying on a version on purpose) or Steam closed in the middle of one only warns
	const long SteamUpdateWaiting = 0x2 | 0x200 | 0x400;
	const long SteamPaused = 0x200;
	const long SteamWorking = 0x100 | 0x800 | 0x1000 | 0x10000 | 0x20000 | 0x40000 | 0x80000 | 0x100000 | 0x200000 | 0x400000 | 0x800000;

	// (Linux: its own Steam is asked for; the steam.exe Proton puts up is there whether Steam is or not)
	public static Func<bool> SteamRunning { get; set; } = () => (Wine.Here ? Wine.SteamUp() : null) ?? Procs.Running("steam.exe");

	public static IEnumerable<Issue> SteamUpdate(string a_gameDir, bool a_steamRunning)
	{
		var folder = Path.TrimEndingDirectorySeparator(a_gameDir);
		var common = Path.GetDirectoryName(folder);
		var steamapps = common == null ? null : Path.GetDirectoryName(common);
		if (steamapps == null || !string.Equals(Path.GetFileName(common), "common", StringComparison.OrdinalIgnoreCase)) {
			yield break;
		}
		var manifest = Path.Combine(steamapps, "appmanifest_489830.acf");
		if (!File.Exists(manifest)) {
			yield break;
		}
		var text = Files.ReadSharedText(manifest);
		var dir = System.Text.RegularExpressions.Regex.Match(text, "\"installdir\"\\s+\"([^\"]+)\"");
		if (dir.Success && !dir.Groups[1].Value.Equals(Path.GetFileName(folder), StringComparison.OrdinalIgnoreCase)) {
			yield break;
		}
		var m = System.Text.RegularExpressions.Regex.Match(text, "\"StateFlags\"\\s+\"(\\d+)\"");
		if (!m.Success || !long.TryParse(m.Groups[1].Value, out var flags)) {
			yield break;
		}
		if (a_steamRunning && (flags & SteamPaused) == 0 && (flags & SteamWorking) != 0) {
			yield return new Issue("", true, "Steam is updating or checking Skyrim right now - wait until it has finished (a new game version stops SKSE and its plugins until they are updated), then start again");
		} else if (!a_steamRunning && (flags & SteamPaused) == 0 && (flags & SteamWorking) != 0) {
			yield return new Issue("", false, "Steam was closed in the middle of updating or checking Skyrim, so its folder may be half written - start Steam and let it finish first");
		} else if ((flags & (SteamUpdateWaiting | SteamWorking)) != 0) {
			yield return new Issue("", false, "Steam has an update waiting for Skyrim - it may start during the run, and a new game version stops SKSE and its plugins until they are updated. " +
				"Let it finish first, or hold it back in Steam's settings for the game");
		}
	}

	public static IEnumerable<Issue> Memory((double Total, double Free)? a_mem)
	{
		if (a_mem is not { } m) {
			yield break;
		}
		if (m.Total < 8) {
			yield return new Issue("", false, $"this PC has {m.Total:0.#} GB of memory - DynDOLOD and TexGen can run out on a large load order (their FAQ: use their x64 version, " +
				"let Windows manage the page file, close other programs)");
		} else if (m.Free < 3) {
			yield return new Issue("", false, $"only {m.Free:0.#} GB of memory is free right now - close what is not needed before a run (the LOD tools are the usual ones to run out)");
		}
	}

	// ---- administrator on one side only
	// (under Wine every program counts as one, and it means nothing there)
	public static Func<bool> SelfAdmin { get; set; } = () => !Wine.Here && Environment.IsPrivilegedProcess;

	// a Mod Organizer that runs but whose program path this process cannot read (started as administrator, or by another user):
	// the runner can neither tell it from its own nor close it, so it stops the run like one of its own run as administrator
	public static Func<Mo2Instance, bool> Mo2Unreadable { get; set; } = a_mo2 => new Mo2Control(a_mo2, "", RunLog.Null).StaysUnreadable().Count > 0;

	public const string UnreadableText = "a Mod Organizer runs that this program cannot read";

	// Windows' "Run this program as an administrator" box, for this user or every user (it changes nothing under Wine)
	public static Func<string, bool> AdminFlagged { get; set; } = a_exe => {
		if (Wine.Here) {
			return false;
		}
		const string key = @"Software\Microsoft\Windows NT\CurrentVersion\AppCompatFlags\Layers";
		foreach (var root in new[] { Registry.CurrentUser, Registry.LocalMachine }) {
			using var k = root.OpenSubKey(key);
			if (k?.GetValue(Path.GetFullPath(a_exe)) is string v && v.Split(' ').Contains("RUNASADMIN", StringComparer.OrdinalIgnoreCase)) {
				return true;
			}
		}
		return false;
	};

	// a tool with that box ticked: Windows starts it only from a program that runs as administrator itself
	public static bool KeptFromStarting(string a_exe) => !SelfAdmin() && AdminFlagged(a_exe);

	public static string AdminOnly(string a_exe) => $"{Path.GetFileName(a_exe)} is set to always run as administrator (its Properties > Compatibility tab) and Tool Runner is not - " +
		"Windows does not start it from here; untick that box, or start Tool Runner as administrator too";

	public static IEnumerable<Issue> Admin(bool a_self, bool a_mo2Unreadable, bool a_mo2Flagged)
	{
		if (a_self) {
			yield return new Issue("", false, "Tool Runner was started as administrator - Mod Organizer, every tool and the game it starts run as administrator too; " +
				"if that is not intended, close Tool Runner and start it normally");
			yield break;
		}
		if (a_mo2Unreadable) {
			yield return new Issue("", true, UnreadableText + " (started as administrator, or by another Windows user) - Windows will not let Tool Runner close it " +
				"or press its windows; close that Mod Organizer (or start both the same way), then start again");
		}
		if (a_mo2Flagged) {
			yield return new Issue("", true, "Mod Organizer is set to always run as administrator (its Properties > Compatibility tab) and Tool Runner is not - " +
				"Windows would ask for permission at every start and Tool Runner could not press its windows; untick that box, or start Tool Runner as administrator too");
		}
	}

	// ---- a second Mod Organizer install open
	public static Func<List<string>> Mo2Paths { get; set; } = () => {
		var outList = new List<string>();
		foreach (var p in Procs.ByImage("ModOrganizer.exe")) {
			if (Procs.ExePath(p) is { } exe) {
				outList.Add(exe);
			}
			p.Dispose();
		}
		return outList;
	};

	public static IEnumerable<Issue> OtherMo2(IEnumerable<string> a_running, string a_ours)
	{
		var ours = Path.GetFullPath(a_ours);
		var others = a_running.Select(Path.GetFullPath).Where(e => !Files.SamePlace(e, ours))
			.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
		if (others.Count > 0) {
			// a second ModOrganizer.exe hands its request to the copy already open, so a tool could start in the wrong install
			yield return new Issue("", true, "another Mod Organizer is open (" + string.Join(", ", others) + ") - close it first: Mod Organizer hands a start to " +
				"the copy already open, so a tool could run in the wrong setup");
		}
	}

	// ---- the plugin limit, counted the way the game counts
	public const int FullLimit = 254, LightLimit = 4096;

	// the game loads these without a line in plugins.txt
	static readonly string[] Implicit = ["Skyrim.esm", "Update.esm", "Dawnguard.esm", "HearthFires.esm", "Dragonborn.esm"];

	// Unreadable: plugins whose header could not be read - neither kind can be said for them
	public sealed record PluginCount(int Full, int Light, int Unreadable = 0);

	public static PluginCount CountPlugins(Profile a_profile, Dictionary<string, string>? a_paths = null)
	{
		var paths = a_paths ?? a_profile.PluginPaths();
		var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		names.UnionWith(Implicit.Where(paths.ContainsKey));
		// Creation Club content: every plugin Skyrim.ccc names that is there loads as well
		var ccc = Path.Combine(a_profile.Mo2.GameDir, "Skyrim.ccc");
		if (File.Exists(ccc)) {
			names.UnionWith(Files.DecodeText(Files.ReadShared(ccc)).Split('\n').Select(l => l.Trim()).Where(l => l != "" && paths.ContainsKey(l)));
		}
		names.UnionWith(a_profile.ActivePlugins());
		int full = 0, light = 0, unreadable = 0;
		foreach (var n in names) {
			// a ticked plugin no mod provides is not loaded
			if (!paths.TryGetValue(n, out var p)) {
				continue;
			}
			switch (Plugins.LightOrNot(p)) {
			case true:
				++light;
				break;
			case false:
				++full;
				break;
			default:
				++unreadable;
				break;
			}
		}
		return new PluginCount(full, light, unreadable);
	}

	public static IEnumerable<Issue> PluginLimit(PluginCount a_c)
	{
		if (a_c.Full > FullLimit) {
			yield return new Issue("", true, $"{a_c.Full} full plugins are switched on - the game loads at most {FullLimit}; switch some off, or ESL-flag the ones that allow it");
		} else if (a_c.Full > FullLimit - 5) {
			yield return new Issue("", false, $"{a_c.Full} full plugins are switched on, close to the game's {FullLimit} - the outputs of this run add plugins too");
		}
		if (a_c.Light > LightLimit) {
			yield return new Issue("", true, $"{a_c.Light} light plugins (.esl or ESL-flagged) are switched on - the game loads at most {LightLimit}");
		} else if (a_c.Light > LightLimit - 10) {
			yield return new Issue("", false, $"{a_c.Light} light plugins (.esl or ESL-flagged) are switched on, close to the game's {LightLimit} - the outputs of this run may add more");
		}
		if (a_c.Unreadable > 0) {
			var over = a_c.Full + a_c.Unreadable > FullLimit || a_c.Light + a_c.Unreadable > LightLimit;
			yield return new Issue("", false, $"{a_c.Unreadable} switched-on plugin(s) could not be read (in use by another program, or no access), so the plugin limit " +
				"was counted without them" + (over ? " - with them the game could be over its limit" : ""));
		}
	}

	// ---- switched-on plugins whose file is not whole: told, never a reason to stop (one that names its masters wrong stops a run on its own,
	// where what goes off with an output is worked out). An output this run builds again is not looked at
	public static IEnumerable<Issue> DamagedPlugins(Profile a_profile, IReadOnlyCollection<string> a_rebuilt, Dictionary<string, string>? a_paths = null)
	{
		var paths = a_paths ?? a_profile.PluginPaths();
		var anew = a_rebuilt.Select(a_profile.Mo2.ModDir).ToList();
		var bad = a_profile.ActivePlugins().Distinct(StringComparer.OrdinalIgnoreCase).Where(paths.ContainsKey).Select(p => paths[p])
			.Select(p => (Path: p, Why: Plugins.Damage(p))).Where(p => p.Why != null && !anew.Any(d => Files.IsUnder(p.Path, d))).ToList();
		if (bad.Count > 0) {
			// (the mod a file is in, by its folder's name; one of the game's Data folder has "Data" there)
			yield return new Issue("", false, $"{bad.Count} switched-on plugin(s) are damaged, as a power cut or a download that broke off leaves a file: " +
				string.Join("; ", bad.Take(5).Select(b => $"{b.Why} (in \"{Path.GetFileName(Path.GetDirectoryName(b.Path))}\")")) + (bad.Count > 5 ? "; ..." : "") +
				" - the game or a tool can stop on them: install those mods again");
		}
	}

	// ---- a restart Windows waits for, the battery (sleep is held off for the whole run: Native.KeepAwake)
	public static Func<bool> RestartPending { get; set; } = () => {
		using var a = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending");
		using var b = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired");
		return a != null || b != null;
	};

	public sealed record BatteryState(bool OnBattery, int Percent);

	[StructLayout(LayoutKind.Sequential)]
	struct SYSTEM_POWER_STATUS
	{
		public byte ACLineStatus, BatteryFlag, BatteryLifePercent, SystemStatusFlag;
		public int BatteryLifeTime, BatteryFullLifeTime;
	}

	[LibraryImport("kernel32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static partial bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS a_status);

	// null = plugged in, no battery, or Windows could not say
	public static Func<BatteryState?> Battery { get; set; } = () =>
		GetSystemPowerStatus(out var s) && s.ACLineStatus == 0 && (s.BatteryFlag & 128) == 0 ? new BatteryState(true, s.BatteryLifePercent) : null;

	public static IEnumerable<Issue> Power(bool a_restart, BatteryState? a_battery)
	{
		if (a_restart) {
			yield return new Issue("", false, "Windows is waiting to restart for an update - restart first, or Windows may restart in the middle of the run");
		}
		if (a_battery is { OnBattery: true } b) {
			var pct = b.Percent <= 100 ? $" ({b.Percent} %)" : "";
			yield return new Issue("", false, $"the PC runs on its battery{pct} - plug it in: a run takes hours and the tools work the processor hard");
		}
	}

	// ---- folders that cause trouble (warnings only): Program Files, a cloud-synced folder, a network drive, and
	// Windows' controlled folder access. Every folder the run reads or writes is looked at; one cause is told once.
	public static Func<string> Documents { get; set; } = () => Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);

	public static Func<List<string>> ProgramFolders { get; set; } = GuardedFolders;

	// (Linux: nothing guards the folder of that name)
	public static List<string> GuardedFolders() => Wine.Here ? [] :
		new[] { Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86 }.Select(Environment.GetFolderPath).Where(d => d != "").Distinct().ToList();

	// the folders cloud apps keep in step with the internet: OneDrive's own variables, Dropbox's folder as its info.json names it,
	// the usual Google Drive / iCloud folders, and a local drive Google Drive puts up as a letter of its own. Each source on its
	// own: one that cannot be read leaves only itself out.
	public static Func<List<string>> CloudFolders { get; set; } = () => {
		var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
		var outList = new List<string?> { Environment.GetEnvironmentVariable("OneDrive"), Environment.GetEnvironmentVariable("OneDriveConsumer"),
			Environment.GetEnvironmentVariable("OneDriveCommercial"), Path.Combine(home, "Dropbox"), Path.Combine(home, "Google Drive"), Path.Combine(home, "iCloudDrive") };
		foreach (var info in new[] { Environment.SpecialFolder.ApplicationData, Environment.SpecialFolder.LocalApplicationData }
			         .Select(f => Path.Combine(Environment.GetFolderPath(f), "Dropbox", "info.json"))) {
			try {
				if (!File.Exists(info)) {
					continue;
				}
				using var doc = System.Text.Json.JsonDocument.Parse(Files.ReadShared(info));
				if (doc.RootElement.ValueKind != System.Text.Json.JsonValueKind.Object) {
					continue;
				}
				foreach (var acct in doc.RootElement.EnumerateObject()) {
					if (acct.Value.ValueKind == System.Text.Json.JsonValueKind.Object && acct.Value.TryGetProperty("path", out var path) &&
					    path.ValueKind == System.Text.Json.JsonValueKind.String) {
						outList.Add(path.GetString());
					}
				}
			} catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Text.Json.JsonException) {
			}
		}
		try {
			// only local disks: asking a mapped network drive whose server is gone waits for its time-out
			foreach (var d in DriveInfo.GetDrives().Where(d => d.DriveType is DriveType.Fixed or DriveType.Removable)) {
				try {
					if (d.IsReady && d.VolumeLabel.Equals("Google Drive", StringComparison.OrdinalIgnoreCase)) {
						outList.Add(d.RootDirectory.FullName);
					}
				} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
				}
			}
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
		}
		return Roots(outList.OfType<string>());
	};

	// whole paths, each once, a folder inside another left out
	public static List<string> Roots(IEnumerable<string> a_dirs)
	{
		var full = new List<string>();
		foreach (var d in a_dirs.Where(d => d.Trim() != "")) {
			try {
				full.Add(Path.GetFullPath(d).TrimEnd('\\'));
			} catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException) {
			}
		}
		full = full.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
		return full.Where(d => !full.Any(o => !o.Equals(d, StringComparison.OrdinalIgnoreCase) && Files.IsUnder(d, o))).ToList();
	}

	// set by a policy of the PC's owner, that wins; else as Windows Security has it
	public static Func<bool> ControlledFolderAccess { get; set; } = () => {
		const string tail = @"Windows Defender\Windows Defender Exploit Guard\Controlled Folder Access";
		var policy = Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\" + tail, "EnableControlledFolderAccess", null);
		var value = policy ?? Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\" + tail, "EnableControlledFolderAccess", 0);
		return value is int v && v == 1;
	};

	// a share (\\server\..., \\?\UNC\..., \\.\UNC\...) or a mapped network drive; \\?\D:\... and \\.\D:\... are the local disk, and so
	// is a volume named by its id (\\?\Volume{...}\)
	public static Func<string, bool> IsNetwork { get; set; } = IsNetworkPath;

	public static Func<IReadOnlyList<string>, List<string>> LinuxFileSystems { get; set; } = Wine.FileSystems;

	public static bool IsNetworkPath(string a_dir)
	{
		if (a_dir.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase) || a_dir.StartsWith(@"\\.\UNC\", StringComparison.OrdinalIgnoreCase)) {
			return true;
		}
		if (a_dir.StartsWith(@"\\?\Volume{", StringComparison.OrdinalIgnoreCase) || a_dir.StartsWith(@"\\.\Volume{", StringComparison.OrdinalIgnoreCase)) {
			return false;
		}
		var dir = a_dir.StartsWith(@"\\?\", StringComparison.Ordinal) || a_dir.StartsWith(@"\\.\", StringComparison.Ordinal) ? a_dir[4..] : a_dir;
		if (dir.StartsWith(@"\\", StringComparison.Ordinal)) {
			return true;
		}
		var root = Path.GetPathRoot(Path.GetFullPath(dir));
		return root != null && root.Length <= 3 && new DriveInfo(root).DriveType == DriveType.Network;
	}

	public sealed record TroubleInput(List<(string What, string Dir)> Places, string Documents, List<string> ProgramFolders, List<string> CloudFolders,
		bool ControlledAccess, Func<string, bool> IsNetwork);

	// every probe read up front, each on its own: one that cannot read leaves its part out (said in a_notes), never the whole check
	public static TroubleInput ReadTrouble(IEnumerable<(string What, string Dir)> a_places, List<Issue> a_notes)
	{
		T Safe<T>(string a_what, Func<T> a_probe, T a_none)
		{
			try {
				return a_probe();
			} catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException or System.ComponentModel.Win32Exception or
			                            ArgumentException or NotSupportedException or InvalidOperationException) {
				a_notes.Add(new Issue("", false, $"could not check {a_what}: {e.Message}"));
				return a_none;
			}
		}
		var places = new List<(string What, string Dir)>();
		foreach (var (what, dir) in a_places.Where(p => p.Dir != "")) {
			if (Safe($"{what} ({dir})", () => Path.GetFullPath(dir), "") is { Length: > 0 } full) {
				places.Add((what, full));
			}
		}
		var net = places.Where(p => Safe($"whether {p.Dir} is on a network drive", () => IsNetwork(p.Dir), false)).Select(p => p.Dir).ToHashSet(StringComparer.OrdinalIgnoreCase);
		if (Wine.Here) {
			net.UnionWith(Safe("which folders are on a network drive", () => LinuxFileSystems([.. places.Select(p => p.Dir)]).Select((fs, i) => (Fs: fs, places[i].Dir)).Where(f => Wine.IsNetworkFs(f.Fs))
				.Select(f => f.Dir).ToList(), []));
		}
		return new TroubleInput(places, Safe("where Documents is", Documents, ""), Safe("where Program Files is", ProgramFolders, []),
			Safe("the cloud folders", CloudFolders, []), Safe("Windows' controlled folder access", ControlledFolderAccess, false), net.Contains);
	}

	public static IEnumerable<Issue> TroubleFolders(TroubleInput a_in)
	{
		static bool Under(string a_dir, string a_root) => a_dir != "" && a_root != "" && Files.IsUnder(a_dir, a_root);
		// the places under one cause, each folder named once (two names for one folder: the first), a place inside another named
		// place left out (the mods inside the instance)
		static string Named(List<(string What, string Dir)> a_hits)
		{
			var top = a_hits.Where(h => !a_hits.Any(o => !Files.SamePath(o.Dir, h.Dir) && Files.IsUnder(h.Dir, o.Dir)))
				.GroupBy(h => h.Dir.TrimEnd('\\'), StringComparer.OrdinalIgnoreCase).Select(g => g.First()).ToList();
			return string.Join("; ", top.Select(h => $"{h.What} ({h.Dir})"));
		}
		foreach (var pf in a_in.ProgramFolders) {
			var hits = a_in.Places.Where(p => Under(p.Dir, pf)).ToList();
			if (hits.Count > 0) {
				yield return new Issue("", false, $"in {pf}, a folder Windows guards: {Named(hits)} - a tool's writes there can be refused or " +
					"quietly sent elsewhere; the tools' authors advise a separate folder, like C:\\Games");
			}
		}
		foreach (var cloud in a_in.CloudFolders) {
			var hits = a_in.Places.Where(p => Under(p.Dir, cloud)).ToList();
			if (hits.Count > 0) {
				yield return new Issue("", false, $"in {cloud}, a folder a cloud app keeps in step with the internet: {Named(hits)} - it locks and uploads " +
					"files while the tools write thousands of them; move it out, or pause the syncing for the run");
			}
		}
		var net = a_in.Places.Where(p => !a_in.CloudFolders.Any(c => Under(p.Dir, c)) && a_in.IsNetwork(p.Dir)).ToList();
		if (net.Count > 0) {
			yield return new Issue("", false, $"on a network drive: {Named(net)} - the tools read and write thousands of files there, slowly and with " +
				"locks the network can hold; a local drive is safer");
		}
		if (a_in.CloudFolders.FirstOrDefault(c => Under(a_in.Documents, c)) is { } docs) {
			yield return new Issue("", false, $"the Documents folder is kept in step by a cloud app ({docs}) - the game's saves and settings are there, " +
				"and a save the cloud app holds or brings back from another PC can break the in-game steps; pause the syncing for the run");
		}
		if (a_in.ControlledAccess) {
			yield return new Issue("", false, "Windows' controlled folder access is on - it refuses unknown programs' writes to Documents (the game's saves " +
				"and settings); allow the game, Mod Organizer and the tools in Windows Security, or the saves may not be written");
		}
	}

	// ---- long paths
	// the tools write folders of their own inside these (LOD meshes, textures, grass cache) that run tens of letters deep, and most
	// of them keep Windows' 260-letter limit whatever Windows' own long-path setting says (that setting reaches only programs
	// built for it)
	public const int LongFolder = 200;

	public static IEnumerable<Issue> LongPaths(IEnumerable<string> a_folders)
	{
		foreach (var d in a_folders.Where(d => d != "").Select(Path.GetFullPath).Distinct(StringComparer.OrdinalIgnoreCase)) {
			if (d.Length > LongFolder) {
				yield return new Issue("", false, $"a folder's path is {d.Length} letters long ({d}) - a tool writing deep inside it can pass Windows' " +
					"260-letter limit and fail; move it to a shorter path");
			}
		}
	}
}
