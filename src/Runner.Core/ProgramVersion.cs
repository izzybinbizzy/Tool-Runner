// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
using System.Text.Json;

namespace ToolRunner;

// The program's own versions: what is new is shown once at the first start of another version, read off the changelog beside
// the program. Nothing is asked of the network: a new version is the player's to find and download.
public static class ProgramVersion
{
	// the same version, however each is written ("v1.1", "1.1.0.0")
	// - and never for a value with no version number in it ("unknown", "")
	// The program's own versions are compared number by number with trailing zeros dropped - never with the tools' rules, which
	// read a short version as the end of a long one ("0.1.1.0" against "1.1" would be the same)
	public static bool SameVersion(string a_a, string a_b) => Numbers(a_a) is { Count: > 0 } a && a.SequenceEqual(Numbers(a_b));

	// Is a_newest a later version of this program than a_yours? Number by number, a number that is not there counting as 0 (the
	// tools' rule would not do here either: on 1.1.2 it takes a new 1.2 for the same version written short). A value with no number
	// in it is never newer, and nothing is newer than it
	public static bool IsNewer(string a_yours, string a_newest)
	{
		var yours = Numbers(a_yours);
		var newest = Numbers(a_newest);
		if (yours.Count == 0 || newest.Count == 0) {
			return false;
		}
		for (var i = 0; i < Math.Max(yours.Count, newest.Count); ++i) {
			var have = i < yours.Count ? yours[i] : 0;
			var latest = i < newest.Count ? newest[i] : 0;
			if (have != latest) {
				return latest > have;
			}
		}
		return false;
	}

	static List<int> Numbers(string a_v)
	{
		var parts = System.Text.RegularExpressions.Regex.Matches(a_v, @"\d+").Select(m => int.TryParse(m.Value, out var n) ? n : -1).ToList();
		while (parts.Count > 1 && parts[^1] == 0) {
			parts.RemoveAt(parts.Count - 1);
		}
		return parts;
	}

	// ---- what an earlier version left in the data folder
	// Earlier versions looked for a newer version of the program on the web and could put one in place: their notes are
	// "new version.json" and the Updates folder (a download, its part file, and the record of the files an install set aside
	// beside the program as "... (old)"). They are removed once, at a start: the set-aside files first - only those the record
	// names, ending " (old)", in a folder that holds this program or in its Fonts folder - then the record, the download and
	// the notes. Under the run lock, so a run or a put-back is never disturbed; with the lock taken elsewhere, or a file that will
	// not go yet, what is left stays for the next start.
	const string OldNotes = "new version.json";
	const string OldUpdates = "Updates";
	const string OldRecord = "installed.json";
	const string ProgramFile = Brand.Name + ".exe";

	sealed record Installed(List<string>? Old, string? Zip);

	public static void ForgetOldUpdates(string a_dataDir, string a_fontsFolder)
	{
		var notes = Path.Combine(a_dataDir, OldNotes);
		var updates = Path.Combine(a_dataDir, OldUpdates);
		if (!File.Exists(notes) && !Directory.Exists(updates)) {
			return;
		}
		using var hold = Runner.HoldIfFree();
		if (hold == null) {
			return;
		}
		bool OfProgram(string a_dir) => File.Exists(Path.Combine(a_dir, ProgramFile)) ||
			(Path.GetFileName(a_dir).Equals(a_fontsFolder, StringComparison.OrdinalIgnoreCase) && Path.GetDirectoryName(a_dir) is { Length: > 0 } up && File.Exists(Path.Combine(up, ProgramFile)));
		var allGone = true;
		var record = Path.Combine(updates, OldRecord);
		try {
			if (File.Exists(record) && JsonSerializer.Deserialize<Installed>(Files.ReadShared(record)) is { } was) {
				foreach (var f in (was.Old ?? []).Where(f => f != null && Path.GetFileNameWithoutExtension(f).EndsWith(" (old)", StringComparison.Ordinal) &&
					         Path.GetDirectoryName(f) is { Length: > 0 } dir && OfProgram(dir))) {
					TryDelete(f);
					allGone &= !File.Exists(f);
				}
			}
		} catch (JsonException) {
			// a record that does not read as one names nothing: the folder still goes
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			// a record that could not be read just now (another program holds it) may still name files: it stays, with its
			// folder, and the next start tries again
			allGone = false;
		}
		// a set-aside file that would not go keeps its record, so the next start tries it again
		if (allGone && Directory.Exists(updates)) {
			try {
				Directory.Delete(updates, true);
			} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			}
		}
		TryDelete(notes);
	}

	static void TryDelete(string a_file)
	{
		try {
			File.Delete(a_file);
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
		}
	}

	// ---- what is new, shown once at the first start of another version
	// the setup keys a version reads differently than the one before it, each with the version that changed it
	public static readonly IReadOnlyList<(string Since, string Text)> SetupChanges = [
		("1.0", "A setup's \"crdwCache\" is now \"directoryCache\" (changed / always / never). An older \"crdwCache\": \"refresh\" still counts as \"always\"."),
	];

	// the lines to show a player whose last start was version a_before (never "" - a first start shows nothing): this
	// version's own lines of the changelog, then every setup key read differently since a_before
	public static List<string> WhatsNew(string a_changelog, string a_before, string a_now)
	{
		var lines = new List<string>();
		var inside = false;
		string? group = null;
		foreach (var raw in a_changelog.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n')) {
			var line = raw.TrimEnd();
			// a version's heading starts with its number ("1.1", "1.1 (not released yet)"); its lines follow until the next heading
			var heading = line.Length > 0 && char.IsDigit(line[0]);
			if (heading) {
				var named = line.Split(' ', '(')[0];
				inside = SameVersion(named, a_now);
				group = null;
				continue;
			}
			// the rule of dashes under a version's heading is layout, not news
			if (!inside || line.Trim() == "" || line.Trim().All(c => c == '-')) {
				continue;
			}
			// NEW / CHANGED / FIXED start a group, shown only once a line of it follows (an empty group shows nothing)
			if (IsGroup(line)) {
				group = line;
				continue;
			}
			if (group != null) {
				// a blank line before each group but the first keeps the groups apart in the box
				if (lines.Count > 0) {
					lines.Add("");
				}
				lines.Add(group);
				group = null;
			}
			lines.Add(line);
		}
		var keys = SetupChanges.Where(c => IsNewer(a_before, c.Since)).Select(c => c.Text).ToList();
		if (keys.Count > 0) {
			lines.Add("");
			lines.Add("Read differently in the setups from this version on:");
			lines.AddRange(keys.Select(k => "- " + k));
		}
		return lines;
	}

	// a group heading of the changelog: NEW, CHANGED or FIXED alone on its line
	static bool IsGroup(string a_line) => a_line.Trim() is "NEW" or "CHANGED" or "FIXED";

	// the same off the changelog file beside the program; null when it cannot be read (then the version is not marked as seen,
	// and the next start tries again)
	public static List<string>? ReadWhatsNew(string a_changelog, string a_before, string a_now)
	{
		try {
			return WhatsNew(Files.ReadSharedText(a_changelog), a_before, a_now);
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			return null;
		}
	}
}
