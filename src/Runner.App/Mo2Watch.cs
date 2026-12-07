using System.Windows.Threading;

namespace ToolRunner.App;

// Mod Organizer changed while the window is open: a mod ticked or moved in the shown setup's profile (its mod list, plugin list
// or load order), or a program added to its Executables list (its ini). Windows says when such a file is written; the window
// is told once the writes have settled (Mod Organizer writes several files one after another), on its own thread
public sealed class Mo2Watch : IDisposable
{
	static readonly string[] ProfileFiles = ["modlist.txt", "plugins.txt", "loadorder.txt"];
	// the writes Mod Organizer makes for one change come within this time: one notice for all of them
	public static readonly TimeSpan Settle = TimeSpan.FromSeconds(2);

	readonly List<FileSystemWatcher> _watchers = [];
	readonly DispatcherTimer _settle;

	public Mo2Watch(string a_profileDir, string a_iniFile, Action a_changed)
	{
		_settle = new DispatcherTimer { Interval = Settle };
		_settle.Tick += (_, _) => {
			_settle.Stop();
			a_changed();
		};
		Watch(a_profileDir, ProfileFiles);
		if (Path.GetDirectoryName(a_iniFile) is { } iniDir) {
			Watch(iniDir, [Path.GetFileName(a_iniFile)]);
		}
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
