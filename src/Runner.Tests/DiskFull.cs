// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
using System.Diagnostics;
using System.IO;
using ToolRunner;

namespace ToolRunner.Tests;

// The disk runs full in the middle of a run: "-full <run|undo|settings|backups|unplug> <folder> <KB to leave at first> <at last> <step>", the folder on a small disk of its
// own that may be filled to the brim. A run is made with a little more room left each time, so each ends somewhere else; then the
// room is back, the profile is put back where the run asks for it, and the lists and every output have to be whole. (Not one of the offline
// tests: they cannot fill the disk they run on)
public static partial class Program
{
	static bool OnASmallDisk(string a_folder, bool a_all = true)
	{
		if (a_all) {
			Environment.SetEnvironmentVariable("TMP", a_folder);
			Environment.SetEnvironmentVariable("TEMP", a_folder);
		}
		if (new DriveInfo(a_folder).TotalSize is > 1L << 28 && Files.FreeOn(a_folder) > 1L << 28) {
			Console.WriteLine($"{a_folder} is on no small disk");
			return false;
		}
		Runner.LockScope = " full " + Environment.ProcessId;
		Preflight.GameCheck = () => [];
		Mo2Control.GameProbe = () => [];
		SystemChecks.Mo2Version = _ => new Version(2, 5, 2);
		// (the forecast would refuse such a run before it begins: here the room goes while it is on its way)
		InGame.FreeBytes = _ => 1L << 50;
		DiskForecast.Real = DiskForecast.Real with { Free = _ => 1L << 50 };
		return true;
	}

	// an undo that meets the full disk, and is pressed again once there is room
	static int UndoOnAFullDisk(string a_folder, int a_from, int a_to, int a_step)
	{
		if (!OnASmallDisk(a_folder)) {
			return 3;
		}
		var (wrong, said) = (0, new SortedDictionary<string, int>(StringComparer.Ordinal));
		var filler = Path.Combine(Path.GetTempPath(), "filler.bin");
		for (var room = a_from; room <= a_to; room += a_step) {
			var f = CutOffSetup();
			try {
				s_cutOld = CutOffFiles(f);
				var order = CutOffOrder(f);
				Equal(RunState.Finished, Apart(f, "run").Outcome.State, "a run to undo");
				Fill(filler, room);
				var (first, printed) = Apart(f, "undo");
				File.Delete(filler);
				Equal("", printed, "the undo comes to its own end");
				said[first.State + ": " + first.Verdict.Split(':')[0]] = said.GetValueOrDefault(first.State + ": " + first.Verdict.Split(':')[0]) + 1;
				if (first.State != RunState.Restored) {
					Check(first.Verdict.Contains("disk is full", StringComparison.Ordinal) || first.Verdict.Contains("disk full", StringComparison.Ordinal), "it says so: " + first.Verdict);
					var (again, _) = Apart(f, "undo");
					Check(again.State == RunState.Restored || again.Verdict.Contains("undone already", StringComparison.Ordinal), "pressed again: " + again.Verdict);
				}
				CutOffWhole(f, order, $"undone with {room} KB", true);
			} catch (InvalidOperationException e) {
				++wrong;
				Console.WriteLine($"  WRONG at {room} KB: {e.Message}");
			} finally {
				File.Delete(filler);
				f.Dispose();
			}
		}
		return Told(said, wrong);
	}

	// a setup saved on a disk with no room: the one from before stays whole, and the save says why it was none
	static int SettingsOnAFullDisk(string a_folder, int a_from, int a_to, int a_step)
	{
		if (!OnASmallDisk(a_folder)) {
			return 3;
		}
		var (wrong, said) = (0, new SortedDictionary<string, int>(StringComparer.Ordinal));
		var filler = Path.Combine(Path.GetTempPath(), "filler.bin");
		for (var room = a_from; room <= a_to; room += a_step) {
			using var f = CutOffSetup();
			var was = File.ReadAllText(f.SetupFile);
			var now = was.Replace("\"name\": \"Test\"", "\"name\": \"Test\", \"padding\": \"" + new string('x', 9000) + "\"", StringComparison.Ordinal);
			Fill(filler, room);
			string? why;
			try {
				why = ToolRunner.App.MainViewModel.WriteSetup(f.Data, f.SetupFile, now, Path.Combine(f.Data, "Setup backups"));
			} catch (Exception e) {
				why = "THREW " + e.GetType().Name;
				++wrong;
				Console.WriteLine($"  WRONG at {room} KB: {e}");
			}
			File.Delete(filler);
			var stands = File.ReadAllText(f.SetupFile);
			if (stands != (why == null ? now : was)) {
				++wrong;
				Console.WriteLine($"  WRONG at {room} KB: said \"{why ?? "saved"}\", and the file has {stands.Length} letters ({was.Length} before, {now.Length} asked for)");
			}
			foreach (var copy in Directory.Exists(Path.Combine(f.Data, "Setup backups")) ? Directory.GetFiles(Path.Combine(f.Data, "Setup backups"), "*", SearchOption.AllDirectories) : []) {
				if (File.ReadAllText(copy) != was) {
					++wrong;
					Console.WriteLine($"  WRONG at {room} KB: a copy that is not whole: {Path.GetFileName(copy)}, {new FileInfo(copy).Length} bytes");
				}
			}
			var words = why == null ? "saved" : System.Text.RegularExpressions.Regex.Replace(why, "'[^']*'", "'...'");
			said[words] = said.GetValueOrDefault(words) + 1;
		}
		return Told(said, wrong);
	}

	// the backups on a disk of their own that runs full: the old outputs cannot be put away there, and nothing of them is lost
	static int BackupsOnAFullDisk(string a_folder, int a_from, int a_to, int a_step)
	{
		if (!OnASmallDisk(a_folder, false)) {
			return 3;
		}
		var (wrong, said) = (0, new SortedDictionary<string, int>(StringComparer.Ordinal));
		var filler = Path.Combine(a_folder, "filler.bin");
		for (var room = a_from; room <= a_to; room += a_step) {
			var f = CutOffSetup();
			var backups = Path.Combine(a_folder, "Backups");
			try {
				var s = Setup.Load(f.SetupFile);
				s.Root["backups"] = backups;
				s.Save();
				s_cutOld = CutOffFiles(f);
				var order = CutOffOrder(f);
				if (s_cutNew.Count == 0) {
					Equal(RunState.Finished, Apart(f, "run").Outcome.State, "with room enough");
					s_cutNew = CutOffFiles(f);
					Equal(RunState.Restored, Apart(f, "undo").Outcome.State, "undone");
				}
				Fill(filler, room);
				var (r, printed) = Apart(f, "run");
				File.Delete(filler);
				Equal("", printed, "the run comes to its own end");
				var words = r.State + ": " + r.Verdict.Split(':')[0];
				if (Journal.All(Runner.RunsDir(f.Data)).FirstOrDefault(j => j.Unfinished) != null) {
					words += "; put back: " + Apart(f, "restore").Outcome.State;
				}
				said[words] = said.GetValueOrDefault(words) + 1;
				var last = Journal.All(Runner.RunsDir(f.Data)).First();
				var stands = CutOffFiles(f);
				foreach (var (file, print) in s_cutOld.Where(x => stands.GetValueOrDefault(x.Key) != x.Value && !stands.ContainsKey(x.Key.Replace("old", "new", StringComparison.Ordinal)))) {
					var at = Path.Combine(f.Mods, file);
					Console.WriteLine($"  {room} KB: {file}: {(File.Exists(at) ? $"{new FileInfo(at).Length} bytes: {Convert.ToHexString(File.ReadAllBytes(at)[..Math.Min(8, (int)new FileInfo(at).Length)])}" : "gone")}; in the backup: {string.Join(", ", Directory.GetFiles(backups, Path.GetFileName(file), SearchOption.AllDirectories).Select(b => $"{Path.GetRelativePath(backups, b)} {new FileInfo(b).Length} bytes"))}");
				}
				CutOffWhole(f, order, $"{room} KB for backups", false, last.State == RunState.Finished ? null : [.. last.Steps.Where(x => x.State == StepState.Done).Select(x => CutOffMods[x.Key])]);
			} catch (InvalidOperationException e) {
				++wrong;
				Console.WriteLine($"  WRONG at {room} KB: {e.Message}");
			} finally {
				File.Delete(filler);
				if (Directory.Exists(backups)) {
					Files.DeleteDir(backups);
				}
				f.Dispose();
			}
		}
		return Told(said, wrong);
	}

	// a drive that goes away in the middle of a run - with the backups on it, or with Mod Organizer's mods - and is there again later. Under
	// Wine alone, whose drives are links. (a_from .. a_to: thousandths of a whole run)
	static int DriveUnplugged(string a_folder, int a_from, int a_to, int a_step)
	{
		if (!OnWine() || !OnASmallDisk(a_folder, false)) {
			return 3;
		}
		var (wrong, said) = (0, new SortedDictionary<string, int>(StringComparer.Ordinal));
		var whole = TimeSpan.Zero;
		void Plug(bool a_in)
		{
			Wine.Sh(a_in ? $"ln -sfn -- \"$1\" \"$WINEPREFIX/dosdevices/x:\"" : "rm -f -- \"$WINEPREFIX/dosdevices/x:\"", a_folder);
			for (var i = 0; i < 200 && Directory.Exists(@"X:\") != a_in; ++i) {
				Thread.Sleep(20);
			}
			Check(Directory.Exists(@"X:\") == a_in, a_in ? "(the drive is there)" : "(the drive is gone)");
		}
		for (var part = a_from; part <= a_to; part += a_step) {
			Plug(true);
			var f = CutOffSetup();
			try {
				var s = Setup.Load(f.SetupFile);
				s.Root["backups"] = @"X:\Backups";
				s.Save();
				s_cutOld = CutOffFiles(f);
				var order = CutOffOrder(f);
				if (whole == TimeSpan.Zero) {
					(whole, _) = CutOff(f, "run", TimeSpan.FromMinutes(3));
					s_cutNew = CutOffFiles(f);
					Equal(RunState.Restored, Apart(f, "undo").Outcome.State, "undone");
				}
				var run = Task.Run(() => Apart(f, "run"));
				var begins = Path.Combine(f.Root, "run begins");
				File.Delete(begins);
				for (var i = 0; i < 6000 && !File.Exists(begins); ++i) {
					Thread.Sleep(5);
				}
				Thread.Sleep(whole * (part / 1000.0));
				Plug(false);
				var (r, printed) = run.Result;
				Equal("", printed, "the run comes to its own end");
				var words = r.State + ": " + r.Verdict.Split(':')[0];
				if (Journal.All(Runner.RunsDir(f.Data)).FirstOrDefault(j => j.Unfinished) != null) {
					// pressed while the drive is still away, and once it is back
					var (away, _) = Apart(f, "restore");
					words += "; put back without the drive: " + away.State;
					Plug(true);
					var (back, _) = Apart(f, "restore");
					words += "; with it: " + back.State;
					Check(back.State == RunState.Restored || away.State == RunState.Restored, back.Verdict);
				}
				said[words] = said.GetValueOrDefault(words) + 1;
				var last = Journal.All(Runner.RunsDir(f.Data)).FirstOrDefault();
				CutOffWhole(f, order, $"unplugged at {part} of 1000", false, last == null ? [] : last.State == RunState.Finished ? null : [.. last.Steps.Where(x => x.State == StepState.Done).Select(x => CutOffMods[x.Key]).Concat(last.Parked.Where(p => p.Replaced).Select(p => p.Mod))]);
			} catch (InvalidOperationException e) {
				++wrong;
				Console.WriteLine($"  WRONG at {part}: {e.Message}");
			} finally {
				Plug(true);
				if (Directory.Exists(@"X:\Backups")) {
					Files.DeleteDir(@"X:\Backups");
				}
				f.Dispose();
			}
		}
		Plug(false);
		return Told(said, wrong);
	}

	// What an antivirus program, a cloud drive's sync and an indexer do to every file that was just written: open it for a moment, with
	// nobody else let in. "-chaos <times> <the longest hold, in thousandths>": runs, undos and put-backs while four of them are at it
	static int Chaos(int a_times, int a_longest)
	{
		var (wrong, said) = (0, new SortedDictionary<string, int>(StringComparer.Ordinal));
		Runner.LockScope = " chaos " + Environment.ProcessId;
		using (var f = CutOffSetup()) {
			s_cutOld = CutOffFiles(f);
			Equal(RunState.Finished, Apart(f, "run").Outcome.State, "undisturbed");
			s_cutNew = CutOffFiles(f);
		}
		for (var n = 0; n < a_times; ++n) {
			var f = CutOffSetup();
			var order = CutOffOrder(f);
			using var over = new CancellationTokenSource();
			long held = 0;
			var grabs = Enumerable.Range(0, 4).Select(k => Task.Run(() => {
				var any = new Random(n * 10 + k);
				while (!over.IsCancellationRequested) {
					try {
						string[] where = [f.ProfileDir, f.Mods, f.Data, f.Backups];
						var files = where.Where(Directory.Exists).SelectMany(d => Directory.EnumerateFiles(d, "*", SearchOption.AllDirectories)).ToList();
						// (what was written last is looked at first, as those programs do)
						var file = files.OrderByDescending(x => File.GetLastWriteTimeUtc(x)).Skip(any.Next(Math.Min(files.Count, 12))).First();
						using var hold = new FileStream(file, FileMode.Open, FileAccess.Read, any.Next(3) == 0 ? FileShare.Read : FileShare.None);
						Interlocked.Increment(ref held);
						Thread.Sleep(any.Next(1, a_longest));
					} catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException) {
					}
				}
			})).ToArray();
			try {
				var (r, printed) = Apart(f, "run");
				var words = r.State + (r.State == RunState.Finished ? "" : ": " + System.Text.RegularExpressions.Regex.Replace(r.Verdict, "'[^']*'|[A-Z]:.*", "...") is var v && v.Length > 150 ? v[..150] : r.State + ": " + r.Verdict.Split(':')[0]);
				Equal("", printed, "the run comes to its own end");
				var last = Journal.All(Runner.RunsDir(f.Data)).FirstOrDefault();
				if (last?.Unfinished == true) {
					var (back, _) = Apart(f, "restore");
					words += "; put back meanwhile: " + back.State;
				} else if (last?.State == RunState.Finished && n % 2 == 0) {
					var (back, _) = Apart(f, "undo");
					words += "; undone meanwhile: " + back.State;
				}
				over.Cancel();
				Task.WaitAll(grabs);
				if ((last = Journal.All(Runner.RunsDir(f.Data)).FirstOrDefault())?.Unfinished == true || last is { Undoing: true }) {
					var (back, _) = Apart(f, last.Undoing ? "undo" : "restore");
					words += "; then: " + back.State;
					Check(back.State == RunState.Restored, "put right once it is quiet: " + back.Verdict);
				}
				last = Journal.All(Runner.RunsDir(f.Data)).FirstOrDefault();
				CutOffWhole(f, order, "chaos " + n, last?.Undone == true, last == null ? [] : last.State == RunState.Finished ? null : [.. last.Steps.Where(x => x.State == StepState.Done).Select(x => CutOffMods[x.Key]).Concat(last.Parked.Where(p => p.Replaced).Select(p => p.Mod))]);
				said[words] = said.GetValueOrDefault(words) + 1;
			} catch (InvalidOperationException e) {
				++wrong;
				Console.WriteLine($"  WRONG at {n}: {e.Message}");
			} finally {
				over.Cancel();
				Task.WaitAll(grabs);
				f.Dispose();
			}
			said["(files held)"] = said.GetValueOrDefault("(files held)") + (int)held;
		}
		return Told(said, wrong);
	}

	// What one version leaves, taken up by the other: "-upgrade <an earlier version's Runner.Tests.exe>". A run begun by one and ended on its way is put
	// back by the other, a finished one is undone by it, and each reads the other's records
	static int Upgrade(string a_old)
	{
		var (wrong, said) = (0, new SortedDictionary<string, int>(StringComparer.Ordinal));
		Environment.SetEnvironmentVariable("ToolRunnerLockScope", null);
		(int Exit, string Out) By(FakeMo2 a_f, string a_exe, string a_what, int a_endAfter = 0)
		{
			using var p = Process.Start(new ProcessStartInfo(a_exe) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, ArgumentList = { CutOffWord, a_what, a_f.SetupFile, a_f.Data } })!;
			var (o, e) = (p.StandardOutput.ReadToEndAsync(), p.StandardError.ReadToEndAsync());
			if (a_endAfter > 0 && !p.WaitForExit(a_endAfter)) {
				Procs.KillWhole(p);
			}
			p.WaitForExit();
			return (p.ExitCode, o.Result + e.Result);
		}
		var now = Path.Combine(AppContext.BaseDirectory, Path.GetFileNameWithoutExtension(typeof(Program).Assembly.Location) + ".exe");
		using (var f = CutOffSetup()) {
			s_cutOld = CutOffFiles(f);
			Equal(0, By(f, now, "run").Exit, "a run");
			s_cutNew = CutOffFiles(f);
		}
		if (Path.GetFileNameWithoutExtension(a_old) == Brand.Name) {
			// the released program itself: what a run of this one left is put back, or undone, by it (a player who goes back a version)
			for (var n = 0; n < 7; ++n) {
				using var f = CutOffSetup();
				var order = CutOffOrder(f);
				By(f, now, "run", n == 0 ? 0 : 400 + n * 150);
				if (Journal.All(Runner.RunsDir(f.Data)).FirstOrDefault() is not { } made) {
					continue;
				}
				// (in a temporary folder it would keep its data elsewhere)
				var at = Path.Combine(Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory))!, "Tool Runner released " + Guid.NewGuid().ToString("N")[..8]);
				static void Copy(string a_from, string a_to)
				{
					foreach (var file in Directory.GetFiles(a_from, "*", SearchOption.AllDirectories)) {
						var there = Path.Combine(a_to, Path.GetRelativePath(a_from, file));
						Directory.CreateDirectory(Path.GetDirectoryName(there)!);
						File.Copy(file, there);
					}
				}
				Copy(Path.GetDirectoryName(a_old)!, at);
				var data = Path.Combine(at, Brand.Name + " Data");
				if (Directory.Exists(data)) {
					Directory.Delete(data, true);
				}
				var stood = f.Data;
				Copy(stood, data);
				Directory.Delete(stood, true);
				// (its records say where it stood: a released program from before "Keep data through updates" does not look for that)
				Check(DataFolder.Repoint(data, stood), "the records point at where the data stands");
				var what = made.Unfinished ? "restore" : "undo";
				using var p = Process.Start(new ProcessStartInfo(Path.Combine(at, Path.GetFileName(a_old)), [what, "--setup", Path.Combine(data, "Setups", Path.GetFileName(f.SetupFile))]) {
					UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, StandardOutputEncoding = System.Text.Encoding.UTF8 })!;
				var words = p.StandardOutput.ReadToEnd().Trim();
				p.WaitForExit();
				said[$"made here, {what} by the released one: {p.ExitCode}"] = said.GetValueOrDefault($"made here, {what} by the released one: {p.ExitCode}") + 1;
				try {
					Check(p.ExitCode == 0, words);
					CutOffWhole(f, order, $"released, {n}", what == "undo");
					Check(Journal.All(Runner.RunsDir(data)).ToList() is { Count: > 0 } all && all.All(x => !x.Unfinished), "nothing left open");
				} catch (InvalidOperationException e) {
					++wrong;
					Console.WriteLine($"  WRONG, {what} by the released one, {n}: {e.Message}\n{words}");
				}
				Console.WriteLine($"       {words.Split('\n')[^1].Trim()}");
				Directory.Delete(at, true);
			}
			return Told(said, wrong);
		}
		foreach (var (from, to, way) in new[] { (a_old, now, "old to new"), (now, a_old, "new to old") }) {
			for (var n = 0; n < 9; ++n) {
				using var f = CutOffSetup();
				var order = CutOffOrder(f);
				try {
					var end = n == 0 ? 0 : 400 + n * 150;
					var (exit, text) = By(f, from, "run", end);
					var j = Journal.All(Runner.RunsDir(f.Data)).FirstOrDefault();
					var next = j == null ? "run" : j.Unfinished ? "restore" : "undo";
					var (did, words) = By(f, to, next);
					said[$"{way}: {(j == null ? "ended before it began" : j.Unfinished ? "ended on its way" : "finished")}, then {next}: {did}"] = said.GetValueOrDefault($"{way}: {(j == null ? "ended before it began" : j.Unfinished ? "ended on its way" : "finished")}, then {next}: {did}") + 1;
					Check(did == 0, words);
					CutOffWhole(f, order, $"{way}, {n}", next == "undo");
					Check(Journal.All(Runner.RunsDir(f.Data)).All(x => !x.Unfinished), "nothing left open");
				} catch (InvalidOperationException e) {
					++wrong;
					Console.WriteLine($"  WRONG, {way}, {n}: {(e.Message.Length > 900 ? e.Message[..900] : e.Message)}");
				}
			}
		}
		return Told(said, wrong);
	}

	// Two windows, a script and an AI app at once: "-race <rounds> <programs>" starts that many programs in one moment, each a run, an undo or
	// a put-back of the same setup, some of them ended on their way. One at a time may touch the profile, every other says so,
	// and whatever came of it the lists and the outputs are whole
	static int Race(int a_rounds, int a_programs)
	{
		var (wrong, said) = (0, new SortedDictionary<string, int>(StringComparer.Ordinal));
		Runner.LockScope = " race " + Environment.ProcessId;
		Environment.SetEnvironmentVariable("ToolRunnerLockScope", Runner.LockScope);
		using var f = CutOffSetup();
		s_cutOld = CutOffFiles(f);
		var order = CutOffOrder(f);
		Equal(RunState.Finished, Apart(f, "run").Outcome.State, "alone");
		s_cutNew = CutOffFiles(f);
		var any = new Random(4);
		for (var n = 0; n < a_rounds; ++n) {
			var ended = 0;
			try {
				var going = Enumerable.Range(0, a_programs).Select(k => (What: any.Next(5) switch { 0 or 1 or 2 => "run", 3 => "undo", _ => "restore" }, End: any.Next(6) == 0 ? any.Next(50, 900) : 0)).ToList();
				var answers = going.Select(g => Task.Run(() => {
					if (g.End == 0) {
						var (r, printed) = Apart(f, g.What);
						return (g.What, r, printed);
					}
					Interlocked.Increment(ref ended);
					using var p = CutOffStart(f, g.What);
					if (!p.WaitForExit(g.End)) {
						Procs.KillWhole(p);
						p.WaitForExit();
					}
					return (g.What, new RunOutcome(RunState.Running, "(ended)", null), "");
				})).ToArray();
				foreach (var (what, r, printed) in answers.Select(t => t.Result).ToList()) {
					Equal("", printed, what + " comes to its own end");
					var words = $"{what}: {r.State}: " + System.Text.RegularExpressions.Regex.Replace(r.Verdict.Split(" - ")[0], @"the run of .*? \(", "the run of ... (");
					said[words.Length > 130 ? words[..130] : words] = said.GetValueOrDefault(words.Length > 130 ? words[..130] : words) + 1;
				}
				// what an ended one left is put right once, by whichever is asked
				var last = Journal.All(Runner.RunsDir(f.Data)).First();
				if (last.Unfinished || last.Undoing) {
					var (back, _) = Apart(f, last.Undoing ? "undo" : "restore");
					Check(back.State == RunState.Restored, "put right: " + back.Verdict);
				}
				// (every run that finished stays: its outputs are on, and the lists as they were)
				CutOffWhole(f, order, $"round {n}");
				Check(Journal.All(Runner.RunsDir(f.Data)).All(j => !j.Unfinished && !j.Undoing), "no run is left open");
			} catch (Exception e) when (e is InvalidOperationException or AggregateException) {
				++wrong;
				Console.WriteLine($"  WRONG in round {n}: {(e.Message.Length > 300 ? e.Message[..300] : e.Message)}");
			}
		}
		return Told(said, wrong);
	}

	static int Told(SortedDictionary<string, int> a_said, int a_wrong)
	{
		foreach (var (words, times) in a_said) {
			Console.WriteLine($"{times,5} x {words}");
		}
		Console.WriteLine($"{a_wrong} wrong");
		return a_wrong == 0 ? 0 : 1;
	}

	static int DiskFull(string a_folder, int a_from, int a_to, int a_step)
	{
		if (!OnASmallDisk(a_folder)) {
			return 3;
		}
		var (wrong, said) = (0, new SortedDictionary<string, int>(StringComparer.Ordinal));
		var filler = Path.Combine(Path.GetTempPath(), "filler.bin");
		using (var f = CutOffSetup()) {
			s_cutOld = CutOffFiles(f);
			CutOffSteps();
			var whole = Runner.Run(new RunRequest(f.SetupFile, f.Data));
			Check(whole.State == RunState.Finished, "with room enough it finishes: " + whole.Verdict);
			s_cutNew = CutOffFiles(f);
		}
		for (var room = a_from; room <= a_to; room += a_step) {
			var f = CutOffSetup();
			var order = CutOffOrder(f);
			var what = "";
			try {
				Fill(filler, room);
				// (a program of its own, as the window starts it: it has ended by the time anything is put back)
				var (r, printed) = Apart(f, "run");
				File.Delete(filler);
				if (printed != "") {
					++wrong;
					Console.WriteLine($"  WRONG at {room} KB: the run did not come to its own end: {printed}");
				}
				what = r.Verdict.Split(':')[0] + (r.Verdict.Contains("disk is full", StringComparison.Ordinal) || r.Verdict.Contains("disk full", StringComparison.Ordinal) ? " (the disk is full)" : "");
				if (r.State != RunState.Finished && !r.Verdict.Contains("disk is full", StringComparison.Ordinal) && !r.Verdict.Contains("disk full", StringComparison.Ordinal)) {
					++wrong;
					Console.WriteLine($"  WRONG at {room} KB: not a word of the disk: {r.Verdict}");
				}
				var tries = 0;
				while (Journal.All(Runner.RunsDir(f.Data)).FirstOrDefault(j => j.Unfinished) is { } open && ++tries < 4) {
					var (back, _) = Apart(f, "restore");
					what += $"; put back: {back.State}";
					if (back.State != RunState.Restored) {
						Console.WriteLine($"  at {room} KB the run said: {r.Verdict}\n     and the put-back: {back.State}: {back.Verdict}");
					}
				}
				var last = Journal.All(Runner.RunsDir(f.Data)).FirstOrDefault();
				Check(last?.Unfinished != true, "the put-back works once there is room");
				CutOffWhole(f, order, $"{room} KB", false, last == null ? [] : r.State == RunState.Finished ? null : [.. last.Steps.Where(s => s.State == StepState.Done).Select(s => CutOffMods[s.Key])]);
				// and the next run goes through
				var next = Runner.Run(new RunRequest(f.SetupFile, f.Data));
				Check(next.State == RunState.Finished, "the next run finishes: " + next.Verdict);
				Check(!Directory.EnumerateFiles(f.Data, "*.tmp", SearchOption.AllDirectories).Any(), "no half-written file left: " + string.Join(", ", Directory.EnumerateFiles(f.Data, "*.tmp", SearchOption.AllDirectories).Take(3)));
			} catch (InvalidOperationException e) {
				++wrong;
				Console.WriteLine($"  WRONG at {room} KB ({what}): {e.Message}");
			} finally {
				File.Delete(filler);
				f.Dispose();
			}
			said[what] = said.GetValueOrDefault(what) + 1;
		}
		return Told(said, wrong);
	}

	// a run (a put-back, an undo) in a program of its own: how it ended by its own word; else all it printed
	static (RunOutcome Outcome, string Printed) Apart(FakeMo2 a_f, string a_what)
	{
		var exe = Path.Combine(AppContext.BaseDirectory, Path.GetFileNameWithoutExtension(typeof(Program).Assembly.Location) + ".exe");
		using var p = Process.Start(new ProcessStartInfo(exe) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, ArgumentList = { CutOffWord, a_what, a_f.SetupFile, a_f.Data } })!;
		var errors = p.StandardError.ReadToEndAsync();
		var text = p.StandardOutput.ReadToEnd() + errors.Result;
		p.WaitForExit();
		return text.ReplaceLineEndings("\n").Split('\n').LastOrDefault(l => l.Contains('|', StringComparison.Ordinal) && Enum.TryParse<RunState>(l.Split('|')[0], out _)) is { } last
			? (new RunOutcome(Enum.Parse<RunState>(last.Split('|')[0]), last[(last.IndexOf('|', StringComparison.Ordinal) + 1)..], null), "") : (new RunOutcome(RunState.Failed, "", null), text);
	}

	// the disk filled until only so much is left on it: that much is set aside first, and given back once the rest is full
	static void Fill(string a_file, int a_leaveKb)
	{
		var aside = a_file + ".aside";
		File.WriteAllBytes(aside, new byte[a_leaveKb * 1024]);
		try {
			using var to = new FileStream(a_file, FileMode.Create, FileAccess.Write, FileShare.None, 1);
			var block = new byte[4096];
			for (long written = 0; written < 1L << 28; written += block.Length) {
				to.Write(block);
				if (RandomAccess.GetLength(to.SafeFileHandle) < written + block.Length) {
					break;
				}
			}
		} catch (IOException) {
		}
		File.Delete(aside);
	}
}
