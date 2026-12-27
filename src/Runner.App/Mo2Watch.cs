// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
using System.Security.Cryptography;
using System.Windows.Threading;

namespace ToolRunner.App;

// Mod Organizer changed while the window is open: a mod ticked or moved in the shown setup's profile (its mod list, plugin list
// or load order), or a program added to its Executables list (its ini). Windows says when such a file is written; the window
// is told once the writes have settled (Mod Organizer writes several files one after another), on its own thread, and only when
// what those files say changed: Mod Organizer rewrites its ini at every close (its window's place, the profile shown), which is
// no change to the setup. The files are read off the window's thread: a drive that stalls never holds the window
public sealed class Mo2Watch : IDisposable
{
	static readonly string[] ProfileFiles = ["modlist.txt", "plugins.txt", "loadorder.txt"];
	// the writes Mod Organizer makes for one change come within this time: one notice for all of them
	public static readonly TimeSpan Settle = TimeSpan.FromSeconds(2);
	// a file still held when it is read (Mod Organizer still writing it) is read again this many times, a Settle apart
	const int MaxRetries = 10;

	readonly List<FileSystemWatcher> _watchers = [];
	readonly DispatcherTimer _settle;
	readonly List<string> _files = [];
	readonly string _ini;
	readonly string _profileDir;
	readonly Action _changed;
	// what each watched file said when last read (a file that could not be read keeps what it said before)
	readonly Dictionary<string, string?> _seen = new(StringComparer.OrdinalIgnoreCase);
	// each read is numbered: one that a later read, or the end of the watch, overtook is dropped when it comes back
	int _gen;
	bool _disposed;
	// the first read is in: before it there is nothing to compare with
	bool _based;
	// a change settled while the first read was still out: read (and told) once that read is in
	bool _tellAfterBase;
	int _retries;

	public Mo2Watch(string a_profileDir, string a_iniFile, Action a_changed)
	{
		_ini = a_iniFile;
		_profileDir = a_profileDir;
		_changed = a_changed;
		_settle = new DispatcherTimer { Interval = Settle };
		_settle.Tick += (_, _) => {
			_settle.Stop();
			// a change that settled before the first read is in: it is read once that first read has set what is known, so the
			// two are compared (a read started now would overtake the first and be taken as the known state, unseen)
			if (!_based) {
				_tellAfterBase = true;
				return;
			}
			_ = Read(true);
		};
		_files.AddRange(ProfileFiles.Select(f => Path.Combine(a_profileDir, f)));
		_files.Add(a_iniFile);
		Watch(a_profileDir, ProfileFiles);
		if (Path.GetDirectoryName(a_iniFile) is { } iniDir) {
			Watch(iniDir, [Path.GetFileName(a_iniFile)]);
		}
		_ = Read(false);
	}

	// this watch looks at these files already: what it has seen, and a change still settling, stay with it
	public bool Watches(string a_profileDir, string a_iniFile) =>
		Files.SamePath(_profileDir, a_profileDir) && Files.SamePath(_ini, a_iniFile);

	// The program's own writes (a run, a put-back, a tool set up) are no news: what the files say now is taken as known
	// (a caller asks Settling first: a change of the player's still settling or being read is otherwise taken in unseen)
	public void Rebase()
	{
		_settle.Stop();
		_retries = 0;
		_tellAfterBase = false;
		_ = Read(false);
	}

	// a read that tells is out (until the read that is newest comes back)
	bool _tellOut;

	// every watched file read on a worker; back on the window's thread the result is taken in, and the window told when a_tell
	// and what a file says changed
	async Task Read(bool a_tell)
	{
		var gen = ++_gen;
		_tellOut |= a_tell;
		var files = _files.ToList();
		var now = await Task.Run(() => Look(files, _ini));
		if (gen != _gen || _disposed) {
			return;
		}
		_tellOut = false;
		var changed = a_tell && _based && now.Any(kv => kv.Value != null && (!_seen.TryGetValue(kv.Key, out var was) || was != kv.Value));
		foreach (var (file, said) in now) {
			if (said != null || !_seen.ContainsKey(file)) {
				_seen[file] = said;
			}
		}
		_based = true;
		// one that could not be read is read again in a moment: no later write may come to start the wait again
		if (now.Values.Any(v => v == null)) {
			if (++_retries <= MaxRetries) {
				_settle.Start();
			}
		} else {
			_retries = 0;
		}
		if (changed) {
			_changed();
		}
		if (_tellAfterBase) {
			_tellAfterBase = false;
			_ = Read(true);
		}
	}

	// a change was seen and is not taken in yet: still settling, waiting for the first read, or being read
	public bool Settling => _settle.IsEnabled || _tellAfterBase || _tellOut;

	static Dictionary<string, string?> Look(List<string> a_files, string a_ini)
	{
		var outList = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
		foreach (var f in a_files) {
			try {
				var bytes = File.Exists(f) ? Files.ReadShared(f) : [];
				outList[f] = string.Equals(f, a_ini, StringComparison.OrdinalIgnoreCase) ? Executables(Files.DecodeText(bytes)) : Convert.ToHexString(SHA256.HashData(bytes));
			} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
				outList[f] = null;
			}
		}
		return outList;
	}

	// the part of Mod Organizer's ini that is its Executables list
	public static string Executables(string a_ini)
	{
		var lines = a_ini.Replace("\r", "").Split('\n');
		var at = Array.FindIndex(lines, l => l.Trim().Equals("[customExecutables]", StringComparison.OrdinalIgnoreCase));
		return at < 0 ? "" : string.Join("\n", lines.Skip(at + 1).TakeWhile(l => !l.TrimStart().StartsWith('[')));
	}

	void Watch(string a_dir, string[] a_files)
	{
		if (!Directory.Exists(a_dir)) {
			return;
		}
		try {
			var w = new FileSystemWatcher(a_dir) { NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size, IncludeSubdirectories = false };
			foreach (var f in a_files) {
				w.Filters.Add(f);
			}
			void Seen(object? a_s, EventArgs a_e) => _settle.Dispatcher.BeginInvoke(() => {
				// (a notice already on its way when the watch ended starts nothing)
				if (_disposed) {
					return;
				}
				// each write starts the wait again: the notice comes once Mod Organizer is done
				_retries = 0;
				_settle.Stop();
				_settle.Start();
			});
			w.Changed += Seen;
			w.Created += Seen;
			w.Renamed += (s, e) => Seen(s, e);
			// Windows dropped notices (too many at once): the files are read as after a write, so none is missed
			w.Error += (s, e) => Seen(s, e);
			w.EnableRaisingEvents = true;
			_watchers.Add(w);
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) {
			// a folder that cannot be watched: the window's own looks (on coming to the front) still read the profile again
		}
	}

	public bool Watching => _watchers.Count > 0;

	public void Dispose()
	{
		_disposed = true;
		++_gen;
		_settle.Stop();
		foreach (var w in _watchers) {
			w.Dispose();
		}
		_watchers.Clear();
	}
}
