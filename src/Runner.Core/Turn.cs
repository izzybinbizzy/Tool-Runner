// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
namespace ToolRunner;

// A turn at what one program may do at a time, by a name every copy of this program knows it by. Let go by the thread that took it
public sealed class Turn : IDisposable
{
	readonly Mutex _m;

	Turn(Mutex a_m) => _m = a_m;

	// null: another has it, and had it for all of a_wait
	public static Turn? Take(string a_name, TimeSpan a_wait)
	{
		var m = new Mutex(false, a_name);
		bool got;
		try {
			got = m.WaitOne(a_wait);
		} catch (AbandonedMutexException) {
			// a copy that was stopped while it had it: the turn is this one's
			got = true;
		}
		if (got) {
			return new(m);
		}
		m.Dispose();
		return null;
	}

	public void Dispose()
	{
		_m.ReleaseMutex();
		_m.Dispose();
	}
}
