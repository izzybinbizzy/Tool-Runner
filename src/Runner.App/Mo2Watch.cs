using System.Security.Cryptography;
using System.Windows.Threading;

namespace ToolRunner.App;

// Mod Organizer changed while the window is open: a mod ticked or moved in the shown setup's profile (its mod list, plugin list
// or load order), or a program added to its Executables list (its ini). Windows says when such a file is written; the window
// is told once the writes have settled (Mod Organizer writes several files one after another), on its own thread, and only when
// what those files say changed: Mod Organizer rewrites its ini at every close (its window's place, the profile shown), which is
// no change to the setup
public sealed class Mo2Watch : IDisposable
{
	static readonly string[] ProfileFiles = ["modlist.txt", "plugins.txt", "loadorder.txt"];
	// the writes Mod Organizer makes for one change come within this time: one notice for all of them
	public static readonly TimeSpan Settle = TimeSpan.FromSeconds(2);

	readonly List<FileSystemWatcher> _watchers = [];
	readonly DispatcherTimer _settle;
	readonly List<string> _files = [];
	readonly string _ini;
	// what each watched file said when last looked at (null: it could not be read then)
	Dictionary<string, string?> _seen = [];

	public Mo2Watch(string a_profileDir, string a_iniFile, Action a_changed)
	{
		_ini = a_iniFile;
		_settle = new DispatcherTimer { Interval = Settle };
		_settle.Tick += (_, _) => {
			_settle.Stop();
			var now = Look();
			var changed = now.Any(kv => kv.Value != null && (!_seen.TryGetValue(kv.Key, out var was) || was != kv.Value));
			_seen = now;
			if (changed) {
				a_changed();
			}
		};
		_files.AddRange(ProfileFiles.Select(f => Path.Combine(a_profileDir, f)));
		_files.Add(a_iniFile);
		Watch(a_profileDir, ProfileFiles);
		if (Path.GetDirectoryName(a_iniFile) is { } iniDir) {
			Watch(iniDir, [Path.GetFileName(a_iniFile)]);
		}
		_seen = Look();
	}

	// The program's own writes (a run, a put-back, a tool set up) are no news: what the files say now is taken as known
	public void Rebase()
	{
		_settle.Stop();
		_seen = Look();
	}

	Dictionary<string, string?> Look()
	{
		var outList = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
		foreach (var f in _files) {
			try {
				var bytes = File.Exists(f) ? Files.ReadShared(f) : [];
				outList[f] = string.Equals(f, _ini, StringComparison.OrdinalIgnoreCase) ? Executables(Files.DecodeText(bytes)) : Convert.ToHexString(SHA256.HashData(bytes));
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
			void Seen(object a_s, FileSystemEventArgs a_e) => _settle.Dispatcher.BeginInvoke(() => {
				// each write starts the wait again: the notice comes once Mod Organizer is done
				_settle.Stop();
				_settle.Start();
			});
			w.Changed += Seen;
			w.Created += Seen;
			w.Renamed += (s, e) => Seen(s, e);
			w.EnableRaisingEvents = true;
			_watchers.Add(w);
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) {
			// a folder that cannot be watched: the window's own looks (on coming to the front) still read the profile again
		}
	}

	public bool Watching => _watchers.Count > 0;

	public void Dispose()
	{
		_settle.Stop();
		foreach (var w in _watchers) {
			w.Dispose();
		}
		_watchers.Clear();
	}
}
