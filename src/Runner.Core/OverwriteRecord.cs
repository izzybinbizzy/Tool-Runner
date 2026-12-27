// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
using System.Text.Json;

namespace ToolRunner;

// What Mod Organizer's overwrite held when the step in hand began, kept beside the run's record while that step works. A step that
// fails or is stopped has what it left in overwrite moved to the run's backup, where it cannot win over the output that is put
// back. A run cut off in the middle (a crash, a power cut) leaves it there: "Put the profile back" would switch the old outputs on
// again under a tool's half-written files, with nothing said. With this it can tell the step's files from the player's.
// The file's own time says when the run was last alive (Beat): what was written to overwrite after that is not known to be the
// step's - the tool may have gone on by itself, and the player may have played since - so it is named and left alone.
public sealed class OverwriteRecord
{
	public const string FileName = "overwrite before the step.json";

	public string Step { get; set; } = "";
	public DateTime Began { get; set; }
	// by their path inside overwrite
	public Dictionary<string, DateTime> Files { get; set; } = [];

	static string At(string a_runFolder) => Path.Combine(a_runFolder, FileName);

	// never what fails a step: without it a put-back after a crash says nothing about overwrite, as before
	public static void Write(string a_runFolder, string a_step, DateTime a_beganUtc, string a_overwrite, IReadOnlyDictionary<string, DateTime> a_files)
	{
		var r = new OverwriteRecord { Step = a_step, Began = a_beganUtc, Files = a_files.ToDictionary(f => Path.GetRelativePath(a_overwrite, f.Key), f => f.Value) };
		try {
			ToolRunner.Files.WriteAtomic(At(a_runFolder), JsonSerializer.SerializeToUtf8Bytes(r));
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			Remove(a_runFolder);
		}
	}

	// the run is alive at this moment (its watch says so every few seconds)
	public static void Beat(string a_runFolder)
	{
		try {
			File.SetLastWriteTimeUtc(At(a_runFolder), DateTime.UtcNow);
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			// (no step in hand, or its record is being written this moment)
		}
	}

	// the step has ended, and what it left is dealt with
	public static void Remove(string a_runFolder) => ToolRunner.Files.TryDelete(At(a_runFolder));

	// how long after the run's last sign of life a tool it had asked Mod Organizer for may still begin
	static readonly TimeSpan LateStart = TimeSpan.FromSeconds(15);

	// Was the cut-off step's own tool still at work when the put-back closed Mod Organizer? a_met: the programs seen under Mod
	// Organizer then and those the put-back ended first, with when each began. One that began while the step was in hand is its tool, gone on alone after the run
	// died - and once it is over, all that is new in overwrite is known to be its work, whenever it was written. Nothing is known when
	// one has not ended (it may still write), or when another program was begun there later: that one is the player's
	public static bool ToolSeen((OverwriteRecord Record, DateTime LastAlive) a_was, IReadOnlyDictionary<int, DateTime> a_met, Func<int, DateTime?> a_startOf)
	{
		var its = a_met.Where(p => p.Value >= a_was.Record.Began.ToUniversalTime().AddSeconds(-1) && p.Value <= a_was.LastAlive + LateStart).ToList();
		return its.Count > 0 && its.TrueForAll(p => a_startOf(p.Key) != p.Value) && a_met.Values.All(at => at <= a_was.LastAlive + LateStart);
	}

	// null: no step was in hand, or its record does not read. LastAlive: when the run was last seen alive
	public static (OverwriteRecord Record, DateTime LastAlive)? Read(string a_runFolder)
	{
		try {
			var file = At(a_runFolder);
			return File.Exists(file) && JsonSerializer.Deserialize<OverwriteRecord>(ToolRunner.Files.ReadShared(file)) is { Files: not null } r ? (r, File.GetLastWriteTimeUtc(file)) : null;
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) {
			return null;
		}
	}
}
