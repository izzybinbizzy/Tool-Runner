// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
namespace ToolRunner.App;

// The runs folder watched for the files the window follows - a run's record and a refused start - so a change wakes
// the window's look at once and its timer can be slow while nothing runs. Where Windows cannot watch (a network drive, a
// folder it may not read) there is no watcher and the timer alone looks. While one stands, the run records are read whole
// again only when it reports a change - or, since a watcher can lose one, when JournalCache.WholeEvery is over: nothing
// depends on an event for longer than that.
public sealed class RunsWatch : IDisposable
{
	public static readonly string[] Followed = ["journal.json", "last refusal.txt"];

	readonly FileSystemWatcher? _watcher;

	// a_changed is called on a pool thread, once per change Windows reports (the caller folds a burst into one look)
	public RunsWatch(string a_runsDir, Action a_changed)
	{
		_watcher = Over(a_runsDir, Followed, true, a_changed);
		if (_watcher != null) {
			_watcher.Deleted += (_, _) => a_changed();
		}
	}

	// These files of a folder watched, and of the folders in it (a_deep). Null: this folder cannot be. a_changed comes on a pool thread
	public static FileSystemWatcher? Over(string a_dir, IEnumerable<string> a_files, bool a_deep, Action a_changed)
	{
		FileSystemWatcher? w = null;
		try {
			Directory.CreateDirectory(a_dir);
			w = new FileSystemWatcher(a_dir) { IncludeSubdirectories = a_deep, NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size };
			foreach (var f in a_files) {
				w.Filters.Add(f);
			}
			w.Changed += (_, _) => a_changed();
			w.Created += (_, _) => a_changed();
			w.Renamed += (_, _) => a_changed();
			// more changes than its buffer held: what was lost is not known, so look
			w.Error += (_, _) => a_changed();
			w.EnableRaisingEvents = true;
			return w;
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or PlatformNotSupportedException) {
			w?.Dispose();
			return null;
		}
	}

	public bool Watching => _watcher != null;

	public void Dispose() => _watcher?.Dispose();
}
