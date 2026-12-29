// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace ToolRunner.App;

// Where the program keeps its setups and runs: beside the exe when that folder can be written (portable, like the tools it
// runs), else in the user's local app data.
public static class AppPaths
{
	public static string Exe => Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, Brand.Name + ".exe");

	// what another program (an AI app) is to start for this one: on Linux the starter beside it, by the name Linux knows it by
	public static string StartedBy => StarterIn(AppContext.BaseDirectory);

	// the script that starts the program under Wine, in the download for Linux
	public const string LinuxStarter = "tool-runner.sh";

	public static string StarterIn(string a_folder) =>
		Wine.Here && Path.Combine(a_folder, LinuxStarter) is var starter && File.Exists(starter) && Wine.UnixPath(starter) is { } unix ? unix : Exe;

	static readonly (string Data, string? Held) s_found = Find();

	public static string Data => s_found.Data;

	// why this start may not use its data folder (null: it may). Asked before anything else: every other look needs that folder
	public static string? Held => s_found.Held;

	// (a reason, never an exception out of this class's own start: that one would come wherever the runtime first touches it)
	static (string, string?) Find()
	{
		try {
			var data = Resolve();
			// (its records and setups pointed at where it stands now, before anything reads them)
			DataFolder.Settle(data);
			return (data, null);
		} catch (DataHeldException e) {
			return ("", e.Message);
		}
	}

	public static string Setups => Path.Combine(Data, "Setups");
	public static string Runs => Runner.RunsDir(Data);

	// Windows' own app-data folder for the program's data: where the player can keep it (Settings > Program), so a new version
	// unzipped into any other folder finds the run history, the setups and the learned settings
	public static string AppDataFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), Brand.Name);

	public static bool InAppData => Files.SamePath(Data, AppDataFolder);

	// the player chose the app-data folder for every copy (Settings > Program)
	public static bool AppDataChosen => DataFolder.Chosen(AppDataFolder);

	// the folder beside the program is where the player's setups are
	static bool HoldsSetups(string a_data)
	{
		try {
			var setups = Path.Combine(a_data, "Setups");
			return Directory.Exists(setups) && Directory.EnumerateFiles(setups, "*.json").Any();
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			return false;
		}
	}

	static string Resolve()
	{
		try {
			// a data folder beside the program whose data moved (Settings > Program > Keep data through updates): the place it moved to,
			// whatever is left of the old one removed
			foreach (var name in Brand.AllNames) {
				var old = Path.Combine(AppContext.BaseDirectory, name + " Data");
				if (DataFolder.MovedTo(old) is { } moved) {
					DataFolder.FinishMove(old, moved);
					Directory.CreateDirectory(moved);
					return moved;
				}
			}
			// no data folder beside the program, and the player chose the app-data folder for every copy: that one
			if (!DataFolder.StandsIn(AppContext.BaseDirectory, " Data") && DataFolder.Chosen(AppDataFolder)) {
				var kept = DataFolder.Adopt(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "");
				Directory.CreateDirectory(kept);
				return kept;
			}
			if (Files.IsUnder(AppContext.BaseDirectory, Path.GetTempPath())) {
				throw new UnauthorizedAccessException("a temporary folder");
			}
			// one made under the program's old name is taken over (DataFolder.Adopt)
			var beside = DataFolder.Adopt(AppContext.BaseDirectory, " Data");
			Directory.CreateDirectory(beside);
			var probe = Path.Combine(beside, ".write test");
			try {
				File.WriteAllText(probe, "");
			} catch (Exception e) when ((e is IOException or UnauthorizedAccessException) && HoldsSetups(beside)) {
				// the player's setups are in this folder: a file another program holds for a moment (a scanner) must not send
				// this start to an empty folder elsewhere - tried again before the folder is given up
				Files.Retry(() => File.WriteAllText(probe, ""));
			}
			// (the write proved the folder; its removal never decides where the data is)
			Files.TryDelete(probe);
			return beside;
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			var local = DataFolder.Adopt(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "");
			Directory.CreateDirectory(local);
			return local;
		}
	}
}

// The window never runs a tool itself: it starts the engine as its own process ("run"), so closing the window never ends a
// run, and it follows the run through its record on disk.
public static class Engine
{
	public static (bool Ok, string Text) StartRun(string a_setupFile, string? a_only, string? a_from, string? a_until)
	{
		var args = new List<string> { "run", "--setup", a_setupFile };
		if (a_only != null) args.AddRange(["--only", a_only]);
		if (a_from != null) args.AddRange(["--from", a_from]);
		if (a_until != null) args.AddRange(["--until", a_until]);
		return StartEngine(args);
	}

	static (bool Ok, string Text) StartEngine(List<string> args)
	{
		var psi = new ProcessStartInfo(AppPaths.Exe) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = AppPaths.Data };
		foreach (var a in args) {
			psi.ArgumentList.Add(a);
		}
		try {
			using var p = Process.Start(psi);
			return p == null ? (false, "Windows did not start the run") : (true, p.Id.ToString(InvariantCulture));
		} catch (System.ComponentModel.Win32Exception e) {
			return (false, e.Message);
		}
	}

	static readonly JournalCache Cache = new(AppPaths.Runs);

	// a start the engine refused writes its reason here (no run record exists for it)
	public static string RefusalFile => Path.Combine(AppPaths.Runs, "last refusal.txt");

	public static string? LastRefusal(DateTime a_since) =>
		Files.Or(null, () => File.Exists(RefusalFile) && File.GetLastWriteTimeUtc(RefusalFile) >= a_since.ToUniversalTime().AddSeconds(-5) ? Files.ReadSharedText(RefusalFile).Trim() : null);

	// One start's own answer, by the number of the process that was started (an AI assistant's start, Mcp): what a run or retry
	// that was refused before it made a record printed, with its exit code. The shared refusal file is written only by some
	// refusals (retry's own are not), and a start that ended with neither would read as "started and ended already"
	static string StartResultFile(int a_pid) => Path.Combine(AppPaths.Runs, $"start {a_pid}.txt");

	public static void WriteStartResult(int a_exit, string a_why)
	{
		try {
			Directory.CreateDirectory(AppPaths.Runs);
			Files.WriteAtomic(StartResultFile(Environment.ProcessId), $"{a_exit}\n{a_why}");
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			// (the refusal was printed, and the shared refusal file may still say it; the asker then reads "ended already")
		}
		// old answers go after this one is written: a day old, no start is still waiting on it; one that cannot go now goes next time
		try {
			foreach (var old in Directory.EnumerateFiles(AppPaths.Runs, "start *.txt").Where(f => File.GetLastWriteTimeUtc(f) < DateTime.UtcNow.AddDays(-1)).ToList()) {
				try {
					File.Delete(old);
				} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
				}
			}
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
		}
	}

	// that start's answer, written since a_since (a number Windows gave to an earlier process never answers for this one)
	public static (int Exit, string Why)? StartResult(int a_pid, DateTime a_since)
	{
		var file = StartResultFile(a_pid);
		try {
			if (!File.Exists(file) || File.GetLastWriteTimeUtc(file) < a_since.ToUniversalTime().AddSeconds(-5)) {
				return null;
			}
			var text = Files.ReadSharedText(file);
			var cut = text.IndexOf('\n');
			return cut > 0 && int.TryParse(text[..cut], InvariantCulture, out var exit) ? (exit, text[(cut + 1)..].Trim()) : null;
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			return null;
		}
	}

	// every run record, newest first (read again only where a record changed)
	public static List<Journal> Runs() => Cache.Read();

	// The window watches the runs folder (RunsWatch) and says so here: what was read stands until the watcher names a
	// change, this process writes a record, a run folder comes or goes, or a quarter of a minute is over (JournalCache)
	public static void RunsWatched(bool a_on) => Cache.Watched = a_on;

	public static void RunsChanged() => Cache.Touch();

	// the run that is going: also one that has finished and is at its last chores (its game for the final save, the setup's
	// after-run commands, packing the old outputs) - Stop and the close guard reach it until its engine has ended
	public static Journal? Active(List<Journal>? a_runs = null) => (a_runs ?? Runs()).FirstOrDefault(j => j.Live && j.OwnerAlive);

	public static Journal? Interrupted(List<Journal>? a_runs = null) => (a_runs ?? Runs()).FirstOrDefault(j => j.Unfinished && !j.OwnerAlive);

	public static Journal? Latest(string? a_setupFile, List<Journal>? a_runs = null) =>
		(a_runs ?? Runs()).FirstOrDefault(j => a_setupFile == null || string.Equals(j.SetupFile, a_setupFile, StringComparison.OrdinalIgnoreCase));

	// each step's usual time: the median of its finished runs (for the time-left estimate)
	public static Dictionary<string, TimeSpan> UsualTimes(string a_setupFile, List<Journal>? a_runs = null)
	{
		var all = new Dictionary<string, List<double>>();
		foreach (var j in (a_runs ?? Runs()).Where(j => string.Equals(j.SetupFile, a_setupFile, StringComparison.OrdinalIgnoreCase)).Take(30)) {
			foreach (var s in j.Steps.Where(s => s.State == StepState.Done && s.Started != null && s.Ended != null)) {
				(all.TryGetValue(s.Key, out var l) ? l : all[s.Key] = []).Add(s.Took!.Value.TotalSeconds);
			}
		}
		return all.ToDictionary(p => p.Key, p => TimeSpan.FromSeconds(p.Value.Order().ElementAt(p.Value.Count / 2)));
	}
}

// a console for the command line when started from one (the exe is a window program)
public static partial class ConsoleAttach
{
	[LibraryImport("kernel32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static partial bool AttachConsole(int a_pid);

	[LibraryImport("kernel32.dll")]
	private static partial nint GetStdHandle(int a_which);

	[LibraryImport("kernel32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static partial bool SetStdHandle(int a_which, nint a_handle);

	[LibraryImport("kernel32.dll")]
	private static partial uint GetFileType(nint a_handle);

	const int Input = -10, Output = -11, Error = -12;
	const uint Disk = 1, Pipe = 3;

	public static void ToParent()
	{
		// The console joined puts itself in the place of all three: what the caller had sent to a file or a pipe ("... status >
		// answer.txt" in a command prompt) then stayed empty. Each of those is remembered and put back after
		var kept = new[] { Input, Output, Error }.Select(w => (Which: w, Handle: GetStdHandle(w))).Where(h => GetFileType(h.Handle) is Disk or Pipe).ToList();
		// the console owns these writers for the rest of the program's life (a command ends the process right after)
#pragma warning disable CA2000
		if (AttachConsole(-1)) {
			foreach (var (which, handle) in kept) {
				SetStdHandle(which, handle);
			}
			// A console shows bytes in its own code page, which holds few letters: UTF-8 written there comes out as wrong letters,
			// and the code page itself has no Cyrillic or Chinese. Text for a console goes as UTF-16 - .NET then hands it to
			// Windows' wide-character console call, every letter the font has shown and the console's code page left as the player
			// set it. A file or a pipe - a script - gets UTF-8 without a byte-order mark, as before
			if (!Console.IsOutputRedirected || !Console.IsErrorRedirected) {
				Console.OutputEncoding = System.Text.Encoding.Unicode;
			}
			static ReaderGone To(Stream a_stream, bool a_file) =>
				new(new StreamWriter(a_stream, a_file ? new System.Text.UTF8Encoding(false) : new System.Text.UnicodeEncoding(false, false)) { AutoFlush = true });
			Console.SetOut(To(Console.OpenStandardOutput(), Console.IsOutputRedirected));
			Console.SetError(Console.IsOutputRedirected || Console.IsErrorRedirected ? To(Console.OpenStandardError(), Console.IsErrorRedirected) : Console.Out);
		} else {
			// (started with no console to join - a script, a scheduled task: what it reads from the error stream stays apart from
			// what it reads from the output)
			// (in UTF-8 here too: left alone, a letter the PC's code page does not hold goes out as "?")
			var utf8 = new System.Text.UTF8Encoding(false);
			Console.SetOut(new ReaderGone(Console.IsOutputRedirected ? new StreamWriter(Console.OpenStandardOutput(), utf8) { AutoFlush = true } : Console.Out));
			Console.SetError(new ReaderGone(Console.IsErrorRedirected ? new StreamWriter(Console.OpenStandardError(), utf8) { AutoFlush = true } : Console.Error));
		}
#pragma warning restore CA2000
	}

	// what a window's own start has to say (the pictures; an error with no window of the player's): it never joined that console before
	public static void Say(string a_text)
	{
		ToParent();
		Console.Error.WriteLine(a_text);
	}

	// What is printed goes to whoever reads it, and a write fails once that reader is gone (a pipe closed early:
	// "... | select -first 1"). Left to fail, it would make a finished run end with exit 1, and end the program on an error of its
	// own from the place that says what went wrong. Nobody is reading any more: what is written from then on is dropped
	public sealed class ReaderGone(TextWriter a_to) : TextWriter(InvariantCulture)
	{
		bool _gone;

		public override System.Text.Encoding Encoding => a_to.Encoding;

		// (each write hands its value on with a static call: no closure is made per write - a character at a time, for the
		// writes TextWriter breaks into characters)
		public override void Write(char a_value) => Try(static (w, v) => w.Write(v), a_value);

		public override void Write(char[] a_buffer, int a_index, int a_count) => Try(static (w, v) => w.Write(v.Buffer, v.Index, v.Count), (Buffer: a_buffer, Index: a_index, Count: a_count));

		public override void Write(string? a_value) => Try(static (w, v) => w.Write(v), a_value);

		public override void WriteLine(string? a_value) => Try(static (w, v) => w.WriteLine(v), a_value);

		public override void Flush() => Try(static (w, _) => w.Flush(), 0);

		void Try<T>(Action<TextWriter, T> a_write, T a_value)
		{
			if (_gone) {
				return;
			}
			try {
				a_write(a_to, a_value);
			} catch (Exception e) when (e is IOException or ObjectDisposedException or UnauthorizedAccessException) {
				_gone = true;
			}
		}

		protected override void Dispose(bool a_disposing)
		{
			if (a_disposing) {
				a_to.Dispose();
			}
			base.Dispose(a_disposing);
		}
	}
}
