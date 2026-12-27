// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
namespace ToolRunner;

// The program's entry in Mod Organizer's Tools menu, one small plugin file that opens its window on the profile Mod Organizer
// shows. Offered from Settings; Mod Organizer loads it the next time it starts. A copy points at the program that added it, so a program moved
// since reads as different and is offered again.
public static class Mo2MenuEntry
{
	const string Slot = "@PROGRAM@";
	static readonly string FileName = Brand.Compact.ToLowerInvariant() + ".py";

	static string Plugins(Mo2Instance a_mo2) => Path.Combine(Path.GetDirectoryName(a_mo2.Exe)!, "plugins");

	static string There(Mo2Instance a_mo2) => Path.Combine(Plugins(a_mo2), FileName);

	// the entry an older name of the program added: left beside the new one it would show the program twice in the Tools menu and answer the
	// companion's questions twice. Only a file that is this entry (it names its author and the tool class) counts
	public static IEnumerable<string> OldOnes(Mo2Instance a_mo2) =>
		Brand.OldCompact.Select(n => Path.Combine(Plugins(a_mo2), n.ToLowerInvariant() + ".py")).Where(File.Exists)
			.Where(f => Files.ReadSharedText(f) is var text && text.Contains("Author: izzydoingit", StringComparison.Ordinal) && text.Contains("mobase.IPluginTool", StringComparison.Ordinal));

	public static string Text(string a_program)
	{
		using var s = typeof(Mo2MenuEntry).Assembly.GetManifestResourceStream("MenuEntry") ?? throw new InvalidDataException("the menu entry is missing from the program");
		using var r = new StreamReader(s);
		return r.ReadToEnd().Replace(Slot, a_program, StringComparison.Ordinal);
	}

	// current = this program's entry as it writes it now, and none of an older name beside it
	public static bool IsCurrent(Mo2Instance a_mo2, string a_program) => File.Exists(There(a_mo2)) && File.ReadAllText(There(a_mo2)) == Text(a_program) && !OldOnes(a_mo2).Any();

	public static void Add(Mo2Instance a_mo2, string a_program)
	{
		Files.WriteAtomic(There(a_mo2), Text(a_program));
		foreach (var old in OldOnes(a_mo2).ToList()) {
			Files.TryDelete(old);
		}
	}

	// the entry under the program's name now: an older name's entry cannot answer this version (its data folder is another)
	public static bool Present(Mo2Instance a_mo2) => a_mo2.Vortex == null && File.Exists(There(a_mo2));
}

// A run closes and starts Mod Organizer about 13 times (about 6 minutes). With this option on it stays open: the order files are written
// while it is open and read back in by the plugin above before each tool. A file for each question and each answer, in the plugin's own data folder.
public static class Companion
{
	public static string Folder(Mo2Instance a_mo2) => Path.Combine(Path.GetDirectoryName(a_mo2.Exe)!, "plugins", "data", "ToolRunner");

	// true = answered; false = no answer within a_wait, and nothing is left behind. The question names the instance and profile: with several Mod Organizers
	// open only the run's own may answer, or its lists would be read back into the wrong one
	public static bool Ask(Mo2Instance a_mo2, string a_profile, string a_what, TimeSpan a_wait, CancellationToken a_ct) =>
		Answer(a_mo2, a_profile, a_what, a_wait, a_ct) != null;

	// what the plugin wrote as its answer (null: none within a_wait). A plugin from before an ask was known answers it "ok"
	// a_id: the question's own number, where the asker keeps it (a new one otherwise)
	public static string? Answer(Mo2Instance a_mo2, string a_profile, string a_what, TimeSpan a_wait, CancellationToken a_ct, string? a_id = null)
	{
		var folder = Folder(a_mo2);
		var id = a_id ?? Guid.NewGuid().ToString("N");
		var ask = Path.Combine(folder, $"ask {id}.txt");
		var done = Path.Combine(folder, $"done {id}.txt");
		ClearOld(folder);
		Files.WriteAtomic(ask, $"{a_what}\n{a_mo2.BaseDir}\n{a_profile}");
		try {
			var sw = System.Diagnostics.Stopwatch.StartNew();
			while (sw.Elapsed < a_wait) {
				if (File.Exists(done)) {
					try {
						return File.ReadAllText(done).Trim();
					} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
						// (written by a rename: there and whole, or not there yet)
					}
				}
				a_ct.WaitHandle.WaitOne(100);
				if (a_ct.IsCancellationRequested) {
					// A Stop: the question is taken back. One the plugin took already (it removes the question before it acts) is
					// being acted on: its answer is waited for a moment longer, so what it changes is known and on record, and a
					// mod it switches is put back
					if (Withdraw(ask)) {
						a_ct.ThrowIfCancellationRequested();
					}
					return Late(done) ?? throw new UnansweredException($"Mod Organizer's companion took \"{a_what}\" and gave no answer before the Stop");
				}
			}
			return null;
		} finally {
			Files.TryDelete(ask);
			Files.TryDelete(done);
		}
	}

	// The copy of Mod Organizer's ticks the plugin made for one "refresh keep" (null: there is none - every tick was found on
	// disk after it, or the plugin never took the question)
	public static string? KeptCopy(Mo2Instance a_mo2, string a_id)
	{
		try {
			return Directory.EnumerateFiles(Folder(a_mo2), "kept *.json").FirstOrDefault(f =>
				Path.GetFileNameWithoutExtension(f) is var n && (n.EndsWith(" " + a_id, StringComparison.Ordinal) || n.EndsWith($" {a_id} back", StringComparison.Ordinal)));
		} catch (DirectoryNotFoundException) {
			return null;
		}
	}

	// answers nobody came for (their run was cut off, or had given up waiting): no question is that old, so they are nobody's
	static readonly TimeSpan Forgotten = TimeSpan.FromMinutes(15);

	static void ClearOld(string a_folder)
	{
		try {
			foreach (var f in Directory.Exists(a_folder) ? Directory.GetFiles(a_folder, "done *.txt") : []) {
				if (DateTime.UtcNow - File.GetLastWriteTimeUtc(f) > Forgotten) {
					Files.TryDelete(f);
				}
			}
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
		}
	}

	// how long a question the plugin took is waited for after a Stop (it answers within its next look, about a second)
	static readonly TimeSpan LateAnswer = TimeSpan.FromSeconds(5);

	// The plugin took a question and did not answer before the Stop: what it did is unknown
	public sealed class UnansweredException(string a_message) : OperationCanceledException(a_message);

	// the question taken back before the plugin took it (true); false when the plugin had it already. Moved, not deleted: a move
	// of a file the plugin removed throws, so the two can never both take it. A file the plugin is reading this moment is held a
	// moment
	static bool Withdraw(string a_ask)
	{
		for (var tries = 0; tries < 20; ++tries) {
			try {
				File.Move(a_ask, a_ask + ".gone", true);
				Files.TryDelete(a_ask + ".gone");
				return true;
			} catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException) {
				return false;
			} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
				// (Windows says "access denied" of one the plugin has just deleted while a virus scanner still holds it: let through,
				// a Stop read as if the plugin had never taken the question, and a mod it switched stayed on with nobody told)
				Thread.Sleep(50);
			}
		}
		// held all along: the plugin has it
		return false;
	}

	static string? Late(string a_done)
	{
		var sw = System.Diagnostics.Stopwatch.StartNew();
		while (sw.Elapsed < LateAnswer) {
			if (File.Exists(a_done)) {
				try {
					return File.ReadAllText(a_done).Trim();
				} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
					// (written by a rename: there and whole, or not there yet)
				}
			}
			Thread.Sleep(100);
		}
		return null;
	}

	// A mod switched on or off INSIDE the open Mod Organizer, by Mod Organizer itself (its mod list's setActive): nothing is
	// written into the profile's files under it and nothing has to be read back in, so a change the player makes in it at the
	// same time is never written over. True only when the plugin says the mod now stands that way; a plugin from before this
	// ask answers "ok", which is no. a_wasOn: the plugin says the mod already stood on in Mod Organizer's list before the switch
	// (a tick that list holds before its delayed writer puts it in the profile's file)
	public static bool Switch(Mo2Instance a_mo2, string a_profile, string a_mod, bool a_on, TimeSpan a_wait, CancellationToken a_ct, out bool a_wasOn)
	{
		var now = $"set {(a_on ? 1 : 0)}";
		var answer = Answer(a_mo2, a_profile, $"{now} {a_mod}", a_wait, a_ct);
		a_wasOn = answer == now + " was 1";
		return answer == now || answer is not null && answer.StartsWith(now + " was ", StringComparison.Ordinal);
	}
}
