// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
using System.ComponentModel;
using System.Runtime.InteropServices;

namespace ToolRunner;

// Linux: the program, Mod Organizer and the tools run there under Wine, or under Proton, which is Valve's Wine for Steam. Most of
// Windows is there, some of it is missing or does nothing, and this says which side the program is on. Everything that is done
// another way on Linux asks Here, so each such place is found by looking for it.
public static partial class Wine
{
	[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
	delegate nint GetVersion();

	// Wine's version ("9.0"), null on Windows. Wine's own ntdll.dll exports it for exactly this question, Windows' has no such
	// name. (A Wine that is told to hide itself does not export it: it is then taken for Windows, as it asks to be)
	public static string? Version { get; } = Read();

	static string? Read()
	{
		if (!NativeLibrary.TryLoad("ntdll.dll", out var ntdll) || !NativeLibrary.TryGetExport(ntdll, "wine_get_version", out var at)) {
			return null;
		}
		return Marshal.PtrToStringUTF8(Marshal.GetDelegateForFunctionPointer<GetVersion>(at)()) ?? "";
	}

	// (the offline tests answer for it)
	public static bool Here { get; set; } = Version != null;

	const uint CREATE_NEW_CONSOLE = 0x10, CREATE_UNICODE_ENVIRONMENT = 0x400;
	const int STARTF_USESHOWWINDOW = 1;

	[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
	struct STARTUPINFO
	{
		public int cb;
		public string? lpReserved, lpDesktop, lpTitle;
		public int dwX, dwY, dwXSize, dwYSize, dwXCountChars, dwYCountChars, dwFillAttribute, dwFlags;
		public short wShowWindow, cbReserved2;
		public nint lpReserved2, hStdInput, hStdOutput, hStdError;
	}

	[StructLayout(LayoutKind.Sequential)]
	struct PROCESS_INFORMATION
	{
		public nint hProcess, hThread;
		public int dwProcessId, dwThreadId;
	}

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	static extern bool CreateProcessW(string? a_app, char[] a_cmd, nint a_pa, nint a_ta, bool a_inherit, uint a_flags, nint a_env,
		string a_cwd, ref STARTUPINFO a_si, out PROCESS_INFORMATION a_pi);

	[DllImport("kernel32.dll")]
	static extern bool CloseHandle(nint a_h);

	// A program started on its own. Windows' management service, which starts it there, cannot be told how to show a window under
	// Wine and refuses (0x80041002, measured). It is not needed either: what it is asked for on Windows is a process outside a job
	// that would limit it, and nothing here puts this program into one. None of this program's own files and pipes go along: a Mod
	// Organizer that holds the end of one keeps whoever reads this program's output waiting
	public static int Start(string a_commandLine, string a_cwd, int a_show)
	{
		var si = new STARTUPINFO { cb = Marshal.SizeOf<STARTUPINFO>(), dwFlags = STARTF_USESHOWWINDOW, wShowWindow = (short)a_show };
		// (CreateProcessW may write into the command line: a writable, zero-ended buffer)
		if (!CreateProcessW(null, (a_commandLine + "\0").ToCharArray(), 0, 0, false, CREATE_NEW_CONSOLE | CREATE_UNICODE_ENVIRONMENT, 0, a_cwd, ref si, out var pi)) {
			var code = Marshal.GetLastWin32Error();
			throw new InvalidOperationException($"{Mo2Control.NotStarted(a_commandLine)} (code {code}: {new Win32Exception(code).Message.Replace("%1", "it", StringComparison.Ordinal)})");
		}
		CloseHandle(pi.hThread);
		CloseHandle(pi.hProcess);
		return pi.dwProcessId;
	}

	[LibraryImport("ntdll.dll")]
	private static partial int NtQuerySystemInformation(int a_what, [Out] byte[] a_into, int a_room, out int a_length);

	static readonly Lock s_cpuGate = new();
	static Dictionary<int, TimeSpan> s_cpu = [];
	static long s_cpuAt = long.MinValue / 2;

	// The processor time a program has used (null: it is not there). Asked for another program's the way Windows is, Wine gives the
	// asker its OWN (its source says so: "user/kernel times only work for current process"; 9.0 to 11.23): every tool would look as
	// busy as this program is, one that works for an hour sit "idle" and one that hangs not. Its list of all processes has each
	// one's own, read from the Linux kernel. The list is good for a tenth of a second: a tool's whole tree is asked for one by one
	public static TimeSpan? CpuOf(int a_pid)
	{
		const int SystemProcessInformation = 5, TooSmall = unchecked((int)0xC0000004);
		const int UserTime = 40, KernelTime = 48, ProcessId = 80;
		lock (s_cpuGate) {
			if (Environment.TickCount64 - s_cpuAt > 100) {
				var list = new byte[256 * 1024];
				int status;
				while ((status = NtQuerySystemInformation(SystemProcessInformation, list, list.Length, out var length)) == TooSmall) {
					list = new byte[Math.Max(length + 64 * 1024, list.Length * 2)];
				}
				var times = new Dictionary<int, TimeSpan>();
				for (var at = 0; status >= 0; ) {
					times[(int)BitConverter.ToInt64(list, at + ProcessId)] = TimeSpan.FromTicks(BitConverter.ToInt64(list, at + UserTime) + BitConverter.ToInt64(list, at + KernelTime));
					var next = BitConverter.ToInt32(list, at);
					if (next == 0) {
						break;
					}
					at += next;
				}
				(s_cpu, s_cpuAt) = (times, Environment.TickCount64);
			}
			return s_cpu.TryGetValue(a_pid, out var used) ? used : null;
		}
	}

	static readonly Lock s_bytesGate = new();
	static readonly Dictionary<string, (long At, long Bytes)> s_bytes = new(StringComparer.Ordinal);

	// The bytes the programs of this name have read and written. Wine answers zero for every program; Linux keeps count of each of its
	// own processes. No number leads from one of Wine's to that, so it is told by its name, of which Linux keeps the first 15 bytes.
	// Good for a second: a tool's whole tree is asked for one by one
	public static long BytesOf(string a_image)
	{
		var name = System.Text.Encoding.UTF8.GetBytes(a_image) is var bytes && bytes.Length > 15 ? System.Text.Encoding.UTF8.GetString(bytes, 0, 15) : a_image;
		lock (s_bytesGate) {
			if (s_bytes.TryGetValue(name, out var had) && Environment.TickCount64 - had.At < 1000) {
				return had.Bytes;
			}
			var sum = 0L;
			try {
				foreach (var p in Directory.EnumerateDirectories(@"Z:\proc").Where(d => int.TryParse(System.IO.Path.GetFileName(d), out _))) {
					try {
						if (File.ReadAllText(p + @"\comm").TrimEnd() == name) {
							sum += File.ReadAllLines(p + @"\io").Where(l => l.StartsWith("rchar: ", StringComparison.Ordinal) || l.StartsWith("wchar: ", StringComparison.Ordinal))
								.Sum(l => long.TryParse(l[7..], out var n) ? n : 0);
						}
					} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
						// (it ended meanwhile, or is another user's)
					}
				}
			} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			}
			s_bytes[name] = (Environment.TickCount64, sum);
			return sum;
		}
	}

	[UnmanagedFunctionPointer(CallingConvention.Cdecl, CharSet = CharSet.Unicode)]
	delegate nint UnixFileName(string a_path);

	// what Linux calls a file or folder of this path (null: there is no such place). A name that ends in a link is the link's own
	public static string? UnixPath(string a_path)
	{
		if (!NativeLibrary.TryLoad("kernel32.dll", out var kernel) || !NativeLibrary.TryGetExport(kernel, "wine_get_unix_file_name", out var at)) {
			return null;
		}
		return Marshal.PtrToStringUTF8(Marshal.GetDelegateForFunctionPointer<UnixFileName>(at)(System.IO.Path.GetFullPath(a_path)));
	}

	// A short piece of work done by Linux itself, waited for; one that fails is told with its own words. a_paths: "$1", "$2" ... in it,
	// by their Windows names. (Through its shell, which every Linux has at this place; where the shell finds its tools is its own to
	// know.) Wine lets a Linux program go the moment it has started it: nothing of it can be waited for, and it hands on no
	// exit code. So the shell writes how it went into a file, whole under another name first, and that file is waited for
	// (what it wrote is handed back)
	public static string Sh(string a_script, params string[] a_paths)
	{
		var said = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "tool runner sh " + Guid.NewGuid().ToString("N"));
		File.WriteAllText(said, "");
		try {
			var psi = new System.Diagnostics.ProcessStartInfo(System.IO.Path.Combine(Environment.SystemDirectory, "start.exe")) {
				UseShellExecute = false, CreateNoWindow = true,
				ArgumentList = { "/unix", "/bin/sh", "-c", "into=$1; shift; echo $$ >\"$into.by\"; { " + a_script + "; } >\"$into.part\" 2>&1; echo \"ended $?\" >>\"$into.part\"; mv -f -- \"$into.part\" \"$into\"", "sh" },
			};
			foreach (var path in a_paths.Prepend(said)) {
				psi.ArgumentList.Add(UnixPath(path) ?? throw new IOException("Linux knows no such place: " + path));
			}
			using (var p = System.Diagnostics.Process.Start(psi) ?? throw new IOException("Linux's shell did not start")) {
				p.WaitForExit();
			}
			// (work without an end in sight is a big folder that goes to another disk. A shell that never came writes nothing at all, and one
			// that Linux ended in the middle - its memory was full - is gone from its list without an answer)
			var sw = System.Diagnostics.Stopwatch.StartNew();
			var looked = TimeSpan.Zero;
			string answer;
			while ((answer = Answer(said)) == "") {
				if (sw.Elapsed > TimeSpan.FromSeconds(30) && !File.Exists(said + ".part")) {
					throw new IOException("Linux's shell gave no answer");
				}
				if (sw.Elapsed - looked > TimeSpan.FromSeconds(1)) {
					looked = sw.Elapsed;
					if (Answer(said + ".by") is { Length: > 0 } by && Directory.Exists(@"Z:\proc") && Over(by) && (answer = Answer(said)) == "") {
						throw new IOException("Linux ended the shell before its work was done");
					}
					if (answer != "") {
						break;
					}
				}
				Thread.Sleep(20);
			}
			if (!answer.EndsWith("ended 0", StringComparison.Ordinal)) {
				throw new IOException("Linux could not do it: " + answer);
			}
			return answer[..^"ended 0".Length].Trim();
		} finally {
			foreach (var left in new[] { said, said + ".part", said + ".by" }) {
				File.Delete(left);
			}
		}
	}

	// that process of Linux's is no more: gone from its list, or still there by its number alone, waiting to be cleared away (state Z)
	static bool Over(string a_pid)
	{
		try {
			return !Directory.Exists(@"Z:\proc\" + a_pid) || File.ReadAllText(@"Z:\proc\" + a_pid + @"\stat").Contains(") Z ", StringComparison.Ordinal);
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			return !Directory.Exists(@"Z:\proc\" + a_pid);
		}
	}

	// Is Linux's own Steam open? Under Proton a program called steam.exe stands in for it inside, there whether Steam is or not, and a game
	// that asks for Steam then ends with a box of its own. Steam keeps its number in a file of its folder (null: no such file is found);
	// a program that has ended and waits to be cleared away has its name still, but no file it runs from.
	// a_home: another home folder than the player's (the offline tests)
	public static bool? SteamUp(string? a_home = null)
	{
		// (inside a Flatpak app the programs of its other starts, Steam among them, are out of sight: not known)
		const string look = "h=${1:-$HOME}; said=unknown; [ -e /.flatpak-info ] || for f in \"$h/.steam/steam.pid\" \"$h/.var/app/com.valvesoftware.Steam/.steam/steam.pid\" " +
			"\"$h/snap/steam/common/.steam/steam.pid\"; do if [ -f \"$f\" ] && [ $said != up ]; then said=down; " +
			"p=/proc/$(cat \"$f\"); if [ \"$(cat \"$p/comm\" 2>/dev/null)\" = steam ] && readlink \"$p/exe\" >/dev/null 2>&1; then said=up; fi; fi; done; echo $said";
		try {
			return Sh(look, a_home == null ? [] : [a_home]) switch { "up" => true, "down" => false, _ => null };
		} catch (IOException) {
			return null;
		}
	}

	// Proton's own steam.exe, in the system's folder
	public static bool IsStandIn(System.Diagnostics.Process a_p) => Procs.ExePath(a_p) is { } exe && Files.IsUnder(exe, Environment.SystemDirectory);

	static bool StandInUp()
	{
		var all = Procs.ByImage("steam.exe");
		try {
			return all.Any(IsStandIn);
		} finally {
			all.ForEach(p => p.Dispose());
		}
	}

	// A game of Steam's asks the Steam beside it, and under Proton that is Proton's steam.exe, which passes the questions on to Linux's own.
	// Proton starts it with a program it "runs"; a command that answers in the terminal, or to an AI assistant, is started without. Started
	// here then, with a program that is over at once: it stays until nothing else of the prefix runs. True: it was started
	public static bool StandInForSteam(CancellationToken a_ct)
	{
		var steam = Path.Combine(Environment.SystemDirectory, "steam.exe");
		if (!Here || string.IsNullOrEmpty(Environment.GetEnvironmentVariable("STEAM_COMPAT_DATA_PATH")) || StandInUp() || !File.Exists(steam)) {
			return false;
		}
		// (it stays only for a game, and knows one by its number at Steam. Everything Steam or the starter script starts has it; a script of
		// the player's own may name the prefix alone)
		if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("SteamGameId"))) {
			Environment.SetEnvironmentVariable("SteamGameId", "489830");
		}
		// (that program would get a console of its own on the screen)
		const string hide = "PROTON_HIDE_PROCESS_WINDOW";
		var was = Environment.GetEnvironmentVariable(hide);
		Environment.SetEnvironmentVariable(hide, "1");
		try {
			Start($"\"{steam}\" \"{Path.Combine(Environment.SystemDirectory, "cmd.exe")}\" /c exit", Environment.SystemDirectory, 0);
		} finally {
			Environment.SetEnvironmentVariable(hide, was);
		}
		for (var sw = AwakeClock.Begin(); !StandInUp(); a_ct.WaitHandle.WaitOne(200)) {
			a_ct.ThrowIfCancellationRequested();
			if (sw.Elapsed > Mo2Control.SteamWait) {
				throw new StepFailedException($"Steam did not start within {Mo2Control.SteamWait.TotalMinutes:0} minutes - start it, then start the run again");
			}
		}
		return true;
	}

	// the player's home folder by its Linux name, and where that really is when it is a link (none: not told)
	public static IReadOnlyList<string> Homes()
	{
		try {
			return [.. Sh("echo \"$HOME\"; readlink -f -- \"$HOME\"").Split('\n').Select(h => h.Trim().TrimEnd('/')).Where(h => h.StartsWith('/') && h.Length > 1).Distinct(StringComparer.Ordinal)];
		} catch (IOException) {
			return [];
		}
	}

	// which Linux this is, for a bug report: its name, its kernel, and the Wine or Proton the program runs under
	public static string About()
	{
		var by = Environment.GetEnvironmentVariable("STEAM_COMPAT_DATA_PATH") is { Length: > 0 } ? "Proton's Wine " : "Wine ";
		try {
			return Sh("sed -n 's/^PRETTY_NAME=//p' /run/host/etc/os-release /etc/os-release 2>/dev/null | head -n 1 | tr -d '\"'; uname -r; [ -e /.flatpak-info ] && echo 'inside a Flatpak app'; true").Replace("\n", ", ", StringComparison.Ordinal) +
				", " + by + Version;
		} catch (IOException) {
			return by + Version;
		}
	}

	// ---- the trash

	// A file or folder into Linux's trash, where the player's file manager shows it and can put it back (the desktops' common rules for it:
	// the trash of the home folder, or on another disk that disk's own). Null: it is there; else why not, and it stands where it
	// stood. Never by way of Wine's Recycle Bin: what that cannot take, asked without its own questions, Wine deletes for good
	// (its source, shlfileop.c, says so - and so it does with everything on another disk than the home folder)
	public static string? Trash(string a_path)
	{
		const string put = "p=$1; top=$(stat -c %m -- \"$p\"); home=${XDG_DATA_HOME:-$HOME/.local/share}; mkdir -p \"$home\"; " +
			"if [ \"$(stat -c %d -- \"$(dirname -- \"$p\")\")\" = \"$(stat -c %d -- \"$home\")\" ]; then t=$home/Trash; w=$p; else t=$top/.Trash-$(id -u); w=${p#\"$top\"}; w=${w#/}; fi; " +
			"(umask 077; mkdir -p \"$t/files\" \"$t/info\") || { echo \"this disk has no trash, and none can be made on it\"; false; } && { " +
			"b=$(basename -- \"$p\"); n=$b; i=2; while ! (set -C; : >\"$t/info/$n.trashinfo\") 2>/dev/null || [ -e \"$t/files/$n\" ]; do n=\"$b $i\"; i=$((i + 1)); [ $i -lt 10000 ] || break; done; " +
			"e=$(printf %s \"$w\" | od -An -v -tx1 | tr -d ' \\n' | sed 's/../%&/g; s/%2f/\\//g'); " +
			"printf '[Trash Info]\\nPath=%s\\nDeletionDate=%s\\n' \"$e\" \"$(date +%Y-%m-%dT%H:%M:%S)\" >\"$t/info/$n.trashinfo\" && " +
			"if mv -T -- \"$p\" \"$t/files/$n\"; then true; else rm -f -- \"$t/info/$n.trashinfo\"; false; fi; }";
		try {
			Sh(put, a_path);
			return null;
		} catch (IOException e) {
			return e.Message;
		}
	}

	// ---- a notification

	// Linux's own: Wine's icon for one opens a small window of its own on a desktop without a place for it, and shows nothing at all where
	// Proton has put it away. False: this Linux has nothing here to show it with. a_icon: a picture for it. a_with: another
	// program than Linux's own (the offline tests)
	public static bool Notify(string a_title, string a_text, string? a_icon = null, string? a_with = null)
	{
		// (the words go by way of a file: nothing in them is read by the shell. The desktop reads marks in the text, so they are written out)
		static string Marks(string a) => a.Replace("&", "&amp;", StringComparison.Ordinal).Replace("<", "&lt;", StringComparison.Ordinal).Replace(">", "&gt;", StringComparison.Ordinal);
		var words = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "tool runner says " + Guid.NewGuid().ToString("N"));
		var none = System.IO.Path.GetTempPath();
		try {
			File.WriteAllText(words, a_title.ReplaceLineEndings(" ") + "\n" + Marks(a_text.ReplaceLineEndings("\n")));
			Sh("title=$(head -n 1 \"$1\"); text=$(tail -n +2 \"$1\"); icon=; [ -f \"$2\" ] && icon=$2; if [ -f \"$3\" ]; then by=$3; else by=$(command -v notify-send); fi; " +
				"if [ -n \"$by\" ]; then \"$by\" -a 'Tool Runner' -i \"$icon\" -- \"$title\" \"$text\"; elif command -v gdbus >/dev/null 2>&1; then " +
				"gdbus call --session --dest org.freedesktop.Notifications --object-path /org/freedesktop/Notifications --method org.freedesktop.Notifications.Notify " +
				"'Tool Runner' 0 \"$icon\" \"$title\" \"$text\" '[]' '{}' 15000; else false; fi", words, a_icon != null && File.Exists(a_icon) ? a_icon : none, a_with ?? none);
			return true;
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			return false;
		} finally {
			try {
				File.Delete(words);
			} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			}
		}
	}

	// ---- the PC kept awake

	// the file the starter's own keeper watches (tool-runner.sh, awake_on), by its Linux name
	public const string AwakeFile = "TOOL_RUNNER_AWAKE";

	static readonly DateTime s_longAgo = new(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc);
	static readonly Lock s_awakeGate = new();
	static Timer? s_awake;
	static (string File, bool Ours) s_awakeAt;

	// Wine takes a program's wish to keep the PC awake and does nothing with it (its source: "stub, harmless"), and a Linux that
	// goes to sleep by itself does so in the middle of a run. Linux's own service is asked instead: it holds sleep off for as long
	// as a small program runs, and that one runs while a file is freshened here every half minute. Started by tool-runner.sh, the
	// file and its keeper are there already; else the keeper is started from here. Null: held off (or let go); else why not, in
	// words.
	// a_with: another program that holds sleep off than Linux's own (the offline tests)
	public static string? KeepAwake(bool a_on, string? a_with = null)
	{
		lock (s_awakeGate) {
			if (s_awake != null) {
				s_awake.Dispose();
				s_awake = null;
				try {
					if (s_awakeAt.Ours) {
						File.Delete(s_awakeAt.File);
					} else if (File.Exists(s_awakeAt.File)) {
						File.SetLastWriteTimeUtc(s_awakeAt.File, s_longAgo);
					}
				} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
					// (it grows old by itself, and sleep is let go of within three minutes)
				}
			}
			if (!a_on) {
				return null;
			}
			try {
				var kept = Environment.GetEnvironmentVariable(AwakeFile) is { Length: > 0 } unix ? "Z:" + unix.Replace('/', '\\') : null;
				if (kept != null && File.Exists(kept)) {
					File.SetLastWriteTimeUtc(kept, DateTime.UtcNow);
					s_awakeAt = (kept, false);
				} else {
					var own = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "tool runner awake " + Guid.NewGuid().ToString("N"));
					File.WriteAllText(own, "");
					s_awakeAt = (own, true);
					const string hold = "fresh='[ -n \"$(find \"$0\" -mmin -3 2>/dev/null)\" ]'; if by=${2:-$(command -v systemd-inhibit || command -v elogind-inhibit)}; [ -n \"$by\" ]; then " +
						"(trap '' HUP; exec \"$by\" --what=idle:sleep --who='Tool Runner' --why='A run is going' --mode=block sh -c \"while $fresh; do sleep 2; done\" \"$1\") </dev/null >/dev/null 2>&1 & " +
						"p=$!; sleep 0.5; if kill -0 $p 2>/dev/null; then echo held; else echo refused; fi; else echo none; fi";
					var said = Sh(hold, a_with == null ? [own] : [own, a_with]);
					if (said != "held") {
						File.Delete(own);
						return said == "none" ? "this Linux has no systemd-inhibit or elogind-inhibit" : "this Linux refused it";
					}
				}
			} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
				return e.Message;
			}
			var file = s_awakeAt.File;
			s_awake = new Timer(_ => {
				try {
					File.SetLastWriteTimeUtc(file, DateTime.UtcNow);
				} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
				}
			}, null, TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(30));
			return null;
		}
	}

	// The file system each of these folders stands on, by Linux's own names ("ext4", "btrfs", "nfs4", "fuse.sshfs"); "" where it was not told
	public static List<string> FileSystems(IReadOnlyList<string> a_folders)
	{
		var there = a_folders.Where(Directory.Exists).ToList();
		var said = there.Count == 0 ? [] : Sh("for p in \"$@\"; do t=$(df --output=fstype -- \"$p\" 2>/dev/null | tail -n 1); echo \"${t:-unknown}\"; done", [.. there]).Split('\n');
		return [.. a_folders.Select(f => there.IndexOf(f) is >= 0 and var at && at < said.Length && said[at].Trim() is { Length: > 0 } fs && fs != "unknown" ? fs : "")];
	}

	// ... one that is on another computer or a cloud service. (To Wine every drive is a local one)
	public static bool IsNetworkFs(string a_name) => s_onNetwork.Any(n => a_name.StartsWith(n, StringComparison.OrdinalIgnoreCase));

	static readonly string[] s_onNetwork = ["nfs", "cifs", "smb", "9p", "ceph", "afs", "davfs", "glusterfs", "fuse.sshfs", "fuse.rclone", "fuse.gvfsd", "fuse.glusterfs", "fuse.davfs", "fuse.smbnetfs", "fuse.google"];

	// Where a folder really is on this Linux, as a path on the drive that shows all of it: links followed, and drive letters too, which
	// are links to folders there. Null: it could not be told
	public static string? RealPath(string a_path)
	{
		try {
			return Sh("readlink -f -- \"$1\"", a_path) is { Length: > 0 } real ? "Z:" + real.Replace('/', '\\') : null;
		} catch (IOException) {
			return null;
		}
	}

	// ---- questions without an end

	// how long a question may take, and one asked soon after another that was given up
	public static TimeSpan AnswerWait { get; set; } = TimeSpan.FromSeconds(20);
	static readonly TimeSpan s_again = TimeSpan.FromSeconds(2), s_remembered = TimeSpan.FromMinutes(1);
	static long s_givenUp;

	sealed class Asker
	{
		readonly object _gate = new();
		Action? _what;

		public Asker() => new Thread(() => {
			t_asks = true;
			while (true) {
				Action what;
				lock (_gate) {
					while (_what == null) {
						Monitor.Wait(_gate);
					}
					what = _what;
				}
				what();
				lock (_gate) {
					_what = null;
					Monitor.PulseAll(_gate);
				}
			}
		}) { IsBackground = true, Name = "asks a window" }.Start();

		public bool Run(Action a_what, TimeSpan a_wait)
		{
			var sw = System.Diagnostics.Stopwatch.StartNew();
			lock (_gate) {
				_what = a_what;
				Monitor.PulseAll(_gate);
				while (_what != null) {
					if (a_wait - sw.Elapsed is var left && (left <= TimeSpan.Zero || !Monitor.Wait(_gate, left)) && _what != null) {
						return false;
					}
				}
				return true;
			}
		}
	}

	[ThreadStatic]
	static bool t_asks;
	static readonly System.Collections.Concurrent.ConcurrentBag<Asker> s_askers = [];

	// UI Automation can wait for another program's answer for good (Wine's: seen with a program busy with its own window while it is asked;
	// Windows' own: a press on a button just gone), and nothing ends such a call from outside. It is made on a thread of its own, which is left behind when no answer comes: the look
	// ends like any other that was not answered in time, and a Stop is heard
	// a_wait: a limit of its own for one question
	public static T InTime<T>(Func<T> a_ask, TimeSpan? a_wait = null)
	{
		if (t_asks) {
			return a_ask();
		}
		var (got, wrong) = (default(T), default(System.Runtime.ExceptionServices.ExceptionDispatchInfo));
		var asker = s_askers.TryTake(out var idle) ? idle : new Asker();
		var last = Interlocked.Read(ref s_givenUp);
		if (!asker.Run(() => {
				try {
					got = a_ask();
				} catch (Exception e) {
					wrong = System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(e);
				}
			}, a_wait ?? (last != 0 && Environment.TickCount64 - last < s_remembered.TotalMilliseconds ? s_again : AnswerWait))) {
			if (a_wait == null) {
				Interlocked.Exchange(ref s_givenUp, Environment.TickCount64);
			}
			throw new TimeoutException("the window gave no answer");
		}
		s_askers.Add(asker);
		wrong?.Throw();
		return got!;
	}

	static string Answer(string a_file)
	{
		try {
			return File.ReadAllText(a_file).Trim();
		} catch (IOException) {
			// (in the moment it is put in place)
			return "";
		}
	}

	// Windows' fonts by the names the window, its themes and WPF itself ask for, each with what a Linux has in its place, the best
	// first. "Arial" is WPF's last resort for a letter no other font has: with none of that name it ends the program on the spot
	static readonly (string For, string[] Take)[] s_fonts = [
		("Arial", ["Liberation Sans", "Arimo", "Noto Sans", "DejaVu Sans", "FreeSans", "Open Sans", "Ubuntu", "Cantarell", "Tahoma"]),
		("Segoe UI", ["Noto Sans", "Open Sans", "Inter", "Ubuntu", "Cantarell", "Liberation Sans", "Arimo", "DejaVu Sans", "FreeSans", "Tahoma"]),
		("Segoe UI Symbol", ["Noto Sans Symbols2", "Noto Sans Symbols 2", "Symbola", "DejaVu Sans", "FreeSans"]),
		("Consolas", ["DejaVu Sans Mono", "Noto Sans Mono", "Liberation Mono", "Cousine", "Ubuntu Mono", "FreeMono"]),
		("Microsoft YaHei UI", ["Noto Sans CJK SC", "Noto Sans SC", "Source Han Sans SC", "WenQuanYi Micro Hei", "WenQuanYi Zen Hei", "Droid Sans Fallback"]),
		("Microsoft JhengHei UI", ["Noto Sans CJK TC", "Noto Sans TC", "Source Han Sans TC", "Noto Sans CJK SC", "WenQuanYi Micro Hei", "Droid Sans Fallback"]),
		("Meiryo UI", ["Noto Sans CJK JP", "Noto Sans JP", "Source Han Sans JP", "IPAexGothic", "IPAPGothic", "VL PGothic", "TakaoPGothic"]),
		("Malgun Gothic", ["Noto Sans CJK KR", "Noto Sans KR", "Source Han Sans KR", "NanumGothic", "UnDotum", "Baekmuk Gulim"]),
	];

	// Which of them have to be given with these fonts there and these given already: none that is there, and none the player (or
	// winetricks) has given - one of this program's own whose font has gone since is given anew. a_own: the program's own font, for
	// a Linux with none
	public static List<(string For, string Take)> FontsToGive(IReadOnlySet<string> a_there, IReadOnlyDictionary<string, string> a_given, string a_own)
	{
		var give = new List<(string, string)>();
		foreach (var (name, takes) in s_fonts) {
			if (a_there.Contains(name) || (a_given.TryGetValue(name, out var was) && (a_there.Contains(was) || (was != a_own && !takes.Contains(was, StringComparer.OrdinalIgnoreCase))))) {
				continue;
			}
			if ((takes.FirstOrDefault(a_there.Contains) ?? (name is "Arial" or "Segoe UI" ? a_own : "")) is { Length: > 0 } take) {
				give.Add((name, take));
			}
		}
		return give;
	}

	// A prefix just made has none of Windows' fonts, and the window would end in its first second. Wine has a setting that says
	// which font stands in for one that is missing, for every program in the prefix (the tools whose windows are WPF's too): the
	// names above are given there, never one that is there or was given already. a_own: a font of the program's, for a Linux with
	// none
	public static void GiveFonts(string a_own)
	{
		if (!Here) {
			return;
		}
		const string fonts = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Fonts", standIns = @"Software\Wine\Fonts\Replacements";
		try {
			using var given = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(standIns);
			var there = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			using (var listed = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(fonts)) {
				foreach (var name in listed?.GetValueNames() ?? []) {
					// ("Noto Sans Regular (TrueType)": its family's name alone; one whose file is gone is no font)
					if (listed!.GetValue(name) is string file && (!file.Contains('\\') || File.Exists(file))) {
						there.Add(System.Text.RegularExpressions.Regex.Replace(name, @"( Regular| Book)?( \([^)]*\))?$", ""));
					}
				}
			}
			var own = Path.GetFileNameWithoutExtension(a_own);
			var give = FontsToGive(there, given.GetValueNames().ToDictionary(n => n, n => given.GetValue(n) as string ?? "", StringComparer.OrdinalIgnoreCase), File.Exists(a_own) ? own : "");
			if (give.Any(f => f.Take == own)) {
				using var list = Microsoft.Win32.Registry.LocalMachine.CreateSubKey(fonts);
				list.SetValue(own + " (TrueType)", a_own);
			}
			foreach (var (missing, take) in give) {
				given.SetValue(missing, take);
			}
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException) {
			// (the window then has what the prefix has)
		}
	}
}
