// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace ToolRunner.App;

// The program started while its window is open already (its icon again, Mod Organizer's Tools menu again): that window comes up, on the profile
// asked for, and this start ends. For one program file and its data folder: a newer version unzipped elsewhere is another program. Whatever goes
// wrong with it - the first window hangs, closes this moment, runs as administrator - ends in a window of its own, as before
public static partial class OneWindow
{
	// how long the open window may take to come up before this start opens one of its own
	static readonly TimeSpan Answer = TimeSpan.FromSeconds(5);

	static Mutex? s_first;
	static NamedPipeServerStream? s_pipe;

	public static string Name() => "Tool Runner window " + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes((AppPaths.Exe + "|" + AppPaths.Data).ToUpperInvariant())))[..24];

	static NamedPipeServerStream Pipe() => new(Name(), PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);

	[LibraryImport("user32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static partial bool AllowSetForegroundWindow(int a_pid);

	[LibraryImport("user32.dll")]
	private static partial nint GetLastActivePopup(nint a_window);

	[LibraryImport("user32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static partial bool SetForegroundWindow(nint a_window);

	// the box or panel of a_window that was in front of it last comes up with it
	public static void Popup(System.Windows.Window a_window)
	{
		var own = new System.Windows.Interop.WindowInteropHelper(a_window).Handle;
		if (GetLastActivePopup(own) is var last && last != 0 && last != own) {
			SetForegroundWindow(last);
		}
	}

	// true: an open window took it over, and this start has nothing left to do
	public static bool TakenOver(string[] a_args)
	{
		if (Asked(a_args)) {
			return true;
		}
		if (s_pipe == null) {
			// (a window that hears nobody is not the first: with its name held from here on, each start after the first one has
			// closed would wait for an answer that no window is there to give)
			s_first?.Dispose();
			s_first = null;
		}
		return false;
	}

	static bool Asked(string[] a_args)
	{
		try {
			s_first = new Mutex(true, @"Local\" + Name(), out var first);
			if (first) {
				// (there before the window is: a second start this very moment waits on it)
				s_pipe = Pipe();
				return false;
			}
			using var pipe = new NamedPipeClientStream(".", Name(), PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
			using var late = new CancellationTokenSource(Answer);
			return Task.Run(async () => {
				await pipe.ConnectAsync(late.Token);
				// (Windows lets only the program the player just started hand the front to another)
				AllowSetForegroundWindow(-1);
				await pipe.WriteAsync(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(a_args) + "\n"), late.Token);
				var said = new byte[1];
				return await pipe.ReadAsync(said, late.Token) == 1;
			}).GetAwaiter().GetResult();
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException or OperationCanceledException or TimeoutException or AbandonedMutexException or WaitHandleCannotBeOpenedException or InvalidOperationException) {
			return false;
		}
	}

	// the window is up: every later start is told to a_again (on the window's thread), which says whether it came up
	public static void Listen(Func<string[], Task<bool>> a_again)
	{
		if (s_pipe is not { } pipe) {
			return;
		}
		_ = Task.Run(async () => {
			while (true) {
				try {
					await pipe.WaitForConnectionAsync();
					using var late = new CancellationTokenSource(Answer);
					var line = new List<byte>();
					var one = new byte[1];
					while (line.Count < 32_768 && await pipe.ReadAsync(one, late.Token) == 1 && one[0] != '\n') {
						line.Add(one[0]);
					}
					if (JsonSerializer.Deserialize<string?[]>(line.ToArray()) is { } args && await a_again([.. args.OfType<string>()])) {
						await pipe.WriteAsync(one, late.Token);
						// (read before the end of this pipe is closed on it - by a start that is still there to read it: that wait has no
						// end of its own, and the way out below breaks it off)
						await pipe.FlushAsync(late.Token);
						await Task.Run(pipe.WaitForPipeDrain, CancellationToken.None).WaitAsync(late.Token);
					}
				} catch (Exception e) when (e is not OutOfMemoryException) {
					// (that start opens a window of its own. Whatever it was: the next one is heard all the same)
				}
				try {
					pipe.Disconnect();
				} catch (Exception e) when (e is IOException or InvalidOperationException or ObjectDisposedException) {
					// (a pipe that is no longer one is made again)
					try {
						await pipe.DisposeAsync();
						pipe = Pipe();
					} catch (Exception e2) when (e2 is IOException or UnauthorizedAccessException) {
						return;
					}
				}
			}
		});
	}
}
