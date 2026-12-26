using System.Collections.Concurrent;
using System.Diagnostics;

namespace ToolRunner;

// Looks for a program that is about to be started, many times a second and on a thread of its own: a small patcher is over in some
// hundredths of a second, and whoever asked for it has slower things to look at in between (what Mod Organizer shows, whose a
// process is). Each new one is held open from the look that found it: its number is nobody else's from then on, and its exit code
// can be read after it has ended
public sealed class Glimpses : IDisposable
{
	// Held: null when it was gone again already, or is not this user's to hold
	public sealed record Seen(int Pid, int Parent, string Image, Process? Held);

	// (close together while the program is due, then wider: Mod Organizer can take minutes over a request)
	static readonly TimeSpan Often = TimeSpan.FromMilliseconds(10), Later = TimeSpan.FromMilliseconds(30), Due = TimeSpan.FromSeconds(30);

	readonly ConcurrentQueue<Seen> _seen = new();
	readonly HashSet<int> _known;
	readonly string _image;
	readonly ManualResetEventSlim _over = new();
	readonly Thread _eye;
	readonly Stopwatch _since = Stopwatch.StartNew();
	volatile IReadOnlySet<int> _parents = new HashSet<int>();

	// a_image: the program's file; a_parents: what one of these starts is told too, whatever its name (from before the request on:
	// a copy of Mod Organizer that gives up is over within the moment it takes to look whom the request went to). What runs
	// already is nothing new
	public Glimpses(string a_image, IEnumerable<int> a_parents)
	{
		_image = a_image;
		_parents = a_parents.ToHashSet();
		_known = [.. Procs.OfOrUnder(_image, _parents).Select(p => p.Pid)];
		_eye = new Thread(Look) { IsBackground = true, Name = "glimpses", Priority = ThreadPriority.AboveNormal };
		_eye.Start();
	}

	public void Under(IEnumerable<int> a_parents) => _parents = a_parents.ToHashSet();

	// the program is due from now on (it was only just asked for)
	public void DueNow() => _since.Restart();

	// the next one found, in the order they came; whoever takes it closes its hold
	public bool Next([System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out Seen? a_seen) => _seen.TryDequeue(out a_seen);

	void Look()
	{
		using var fine = new Native.FineClock();
		do {
			foreach (var (id, parent, image) in Procs.OfOrUnder(_image, _parents)) {
				if (_known.Add(id)) {
					_seen.Enqueue(new(id, parent, image, Hold(id)));
				}
			}
		} while (!_over.Wait(_since.Elapsed < Due ? Often : Later));
	}

	// (a test's own: one that is gone before it can be held cannot be made to come at will)
	public static Func<int, Process?> Hold { get; set; } = HoldOpen;

	static Process? HoldOpen(int a_pid)
	{
		Process? p = null;
		try {
			p = Process.GetProcessById(a_pid);
			_ = p.SafeHandle;
			return p;
		} catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) {
			p?.Dispose();
			return null;
		}
	}

	public void Dispose()
	{
		_over.Set();
		_eye.Join();
		while (Next(out var left)) {
			left.Held?.Dispose();
		}
		_over.Dispose();
	}
}
