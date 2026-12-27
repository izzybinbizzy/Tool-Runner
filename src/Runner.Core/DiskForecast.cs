// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
using System.Text.Json;
using System.Text.Json.Nodes;

namespace ToolRunner;

// How big each output was when its step last finished, kept beside the setup (as the tools' versions are). The forecast reads a
// number instead of walking a LOD output of a hundred thousand files before every start. Keyed by the mod's own folder, so two
// Mod Organizers with an output of the same name never share a size.
public static class OutputSizes
{
	static string StoreFile(Setup a_setup) => Path.Combine(Path.GetDirectoryName(a_setup.File) ?? "", "output sizes.json");

	public static Dictionary<string, long> Load(Setup a_setup)
	{
		try {
			return Read(a_setup, Files.ReadShared);
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			// a store that does not read is no store: the sizes are measured again
			return new(StringComparer.OrdinalIgnoreCase);
		}
	}

	static Dictionary<string, long> Read(Setup a_setup, Func<string, byte[]> a_read)
	{
		var known = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
		var f = StoreFile(a_setup);
		try {
			foreach (var (k, v) in File.Exists(f) ? JsonSerializer.Deserialize<Dictionary<string, long>>(a_read(f)) ?? [] : []) {
				known[k] = v;
			}
		} catch (JsonException) {
			// (a damaged one is made anew)
		}
		return known;
	}

	public static void Remember(Setup a_setup, string a_modDir, long a_bytes)
	{
		// (held by another program it is waited for, and then left as it is: written over unread, every other output's size was gone)
		var known = Read(a_setup, Files.ReadPatiently);
		known[Path.GetFullPath(a_modDir)] = a_bytes;
		Files.WriteAtomic(StoreFile(a_setup), JsonSerializer.Serialize(known, JsonWrite.Indented));
	}
}

// The room a run takes on each disk, worked out before it starts from what it is about to remake: every output is built anew
// while the old one is kept in the run's backup, so a run needs about one more copy of each output it makes - on the disk the
// tool writes to, and on the backup's disk when that is another one. The flat floor a setup carries ("minFreeGb") knew none of
// this: a run that would not fit failed an hour in, at the first tool that ran out of room.
//
// What is certain is told apart from what is only wanted. Needed: without that room a tool fails part way. Wanted: the run's own
// extras - packing the old outputs into one file at the end, the copy of the saves - each of which the run leaves out by itself
// when there is no room for it.
public sealed class DiskForecast
{
	public sealed record Part(string Step, string What, long Bytes, bool Needed);

	public sealed class Disk
	{
		public required string Key { get; init; }
		// the disk as a player names it ("D:\")
		public required string Shown { get; init; }
		// null: Windows would not say
		public long? Free { get; init; }
		public List<Part> Parts { get; } = [];
		// the outputs written to it whose size nobody knows yet
		public List<string> Unknown { get; } = [];
		public long Needs => Parts.Where(p => p.Needed).Sum(p => p.Bytes);
		public long Wants => Parts.Sum(p => p.Bytes);
	}

	public List<Disk> Disks { get; } = [];
	// outputs never built here: nothing to go by. They never stop a start; a disk they go to that has little room is told of
	public List<string> NotKnown { get; } = [];
	const long LittleRoom = 20L << 30;
	// what could not be measured, in words (a folder that would not list): never a reason to stop
	public List<string> NotMeasured { get; } = [];

	// what the forecast asks the PC (the offline tests answer for it)
	public sealed record Probes(Func<string, string> Volume, Func<string, long?> Free, Func<string, long> SizeOf);

	public static Probes Real { get; set; } = new(Files.VolumeKey, Files.FreeOn, Files.SizeOf);

	// a new build is taken as a tenth bigger than the last one: load orders grow more often than they shrink
	const int GrowthPercent = 10;

	// FillsOnly: the step only fills the folder (Scratch); the mod it ends in is another step's, left alone by this run
	sealed record Output(string Step, string Mod, string? Scratch, bool FillsOnly = false);

	// the mods a step builds, and the folder its tool writes into first when it has one. A step that only fills a folder another
	// step turns into a mod (terrain LOD, read by the road painter) counts through that other step.
	static List<Output> OutputsOf(Setup a_setup, IReadOnlyList<Setup.StepEntry> a_todo)
	{
		var builds = new List<Output>();
		foreach (var step in a_todo) {
			var s = new StepSettings(step.Settings);
			var scratch = s.Str("output_dir") ?? s.Str("reads");
			var mods = new List<string?> { s.OutputMod };
			mods.AddRange((step.Settings["caches"] as JsonArray)?.OfType<JsonObject>().Select(c => Setup.Str(c, "output_mod")) ?? []);
			var own = mods.OfType<string>().Where(Setup.PlainName).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
			if (own.Count == 0 && s.Str("output_dir") is { } filled) {
				// the step that reads this folder owns the mod it ends in; when that step runs too, it counts the pair once
				var reader = a_setup.Steps.FirstOrDefault(o => o.Key != step.Key && Setup.Str(o.Settings, "reads") is { } r && SamePlace(r, filled));
				if (reader != null && new StepSettings(reader.Settings).OutputMod is { } theirs && a_todo.All(t => t.Key != reader.Key)) {
					builds.Add(new Output(step.Key, theirs, filled, true));
				}
				continue;
			}
			builds.AddRange(own.Select((m, i) => new Output(step.Key, m, i == 0 ? scratch : null)));
		}
		return builds;
	}

	static bool SamePlace(string a_a, string a_b)
	{
		try {
			return Files.SamePath(a_a, a_b);
		} catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException) {
			return false;
		}
	}

	// is there anything of an output (its meta.ini is Mod Organizer's)? One that cannot be listed counts as there
	static bool Stands(string a_dir)
	{
		try {
			return Directory.Exists(a_dir) && Directory.EnumerateFileSystemEntries(a_dir).Any(e => !Path.GetFileName(e).Equals("meta.ini", StringComparison.OrdinalIgnoreCase));
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			return true;
		}
	}

	public static DiskForecast Build(Setup a_setup, Mo2Instance a_mo2, IReadOnlyList<Setup.StepEntry> a_todo, Probes? a_probes = null)
	{
		var probes = a_probes ?? Real;
		var f = new DiskForecast();
		var disks = new Dictionary<string, Disk>(StringComparer.OrdinalIgnoreCase);
		Disk On(string a_place)
		{
			var key = probes.Volume(a_place);
			if (!disks.TryGetValue(key, out var d)) {
				disks[key] = d = new Disk { Key = key, Shown = Path.GetPathRoot(Path.GetFullPath(a_place)) ?? a_place, Free = probes.Free(a_place) };
				f.Disks.Add(d);
			}
			return d;
		}
		void Add(string a_place, Part a_part) => On(a_place).Parts.Add(a_part);
		var known = OutputSizes.Load(a_setup);
		var backup = a_setup.BackupDir;
		long oldOutputs = 0;
		// a mod two steps both name (terrain LOD: the tool that makes it and the one that paints it) is one output
		foreach (var b in OutputsOf(a_setup, a_todo).DistinctBy(o => o.Mod, StringComparer.OrdinalIgnoreCase)) {
			var dir = a_mo2.ModDir(b.Mod);
			long size;
			// (a size of nothing was kept for a step that left its output elsewhere: no size at all)
			var measured = known.TryGetValue(Path.GetFullPath(dir), out var was) && was > 0;
			try {
				size = measured ? was : probes.SizeOf(dir);
			} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
				f.NotMeasured.Add($"{b.Mod} could not be measured ({e.Message})");
				continue;
			}
			// its meta.ini alone is no output (one a run has built and measured is one, however small: a patch of a few records)
			if (!measured && size < 4096) {
				f.NotKnown.Add(b.Mod);
				foreach (var d in new[] { dir, b.Scratch }.OfType<string>().Select(On).Distinct()) {
					d.Unknown.Add(b.Mod);
				}
				continue;
			}
			var grown = size + size * GrowthPercent / 100;
			var name = StepCatalog.Name(b.Step);
			// most runs find the shader caches current and build none: their room is told, and never refuses a start
			var surely = b.Step != "shaders" || a_setup.ShaderRebuild == ShaderRebuild.Always;
			if (b is { FillsOnly: true, Scratch: { } fills }) {
				Add(fills, new Part(b.Step, Reasons.Of(Reasons.Fills, name, b.Mod), grown, surely));
				continue;
			}
			var apart = backup != "" && probes.Volume(backup) != probes.Volume(dir);
			// (the size is the last build's: an output emptied or deleted since, often to make this very room, leaves nothing to keep)
			var kept = measured && !Stands(dir) ? 0 : size;
			oldOutputs += kept;
			void Keep(Output a_of)
			{
				if (kept > 0) {
					Add(backup, new Part(a_of.Step, Reasons.Of(Reasons.OldKept, a_of.Mod), kept, surely));
				}
			}
			if (b.Scratch is { } scratch) {
				Add(scratch, new Part(b.Step, Reasons.Of(Reasons.NewWritten, b.Mod, name), grown, surely));
				if (apart) {
					Keep(b);
				} else if (probes.Volume(scratch) != probes.Volume(dir)) {
					Add(dir, new Part(b.Step, Reasons.Of(Reasons.NewMovedIn, b.Mod), grown, surely));
				}
			} else if (apart) {
				Keep(b);
				// whether the old one has left before the new one is written depends on the tool: wanted, never what stops a start
				Add(dir, new Part(b.Step, Reasons.Of(Reasons.NewBeforeMove, b.Mod), grown, false));
			} else {
				Add(dir, new Part(b.Step, Reasons.Of(Reasons.NewBeside, b.Mod), grown, surely));
			}
		}
		if (backup != "" && oldOutputs > 0 && Setup.Bool(a_setup.Root, "zipBackups") != false) {
			Add(backup, new Part("", Reasons.Packing, oldOutputs, false));
		}
		if (backup != "" && Setup.Bool(a_setup.Root, "copySaves") != false && a_todo.Any(s => Setup.SaveSteps.Contains(s.Key))) {
			try {
				var saves = InGame.SavesDir(new Profile(a_mo2, a_setup.Profile, () => false));
				var bytes = !Directory.Exists(saves) ? 0 : new DirectoryInfo(saves).EnumerateFiles()
					.Where(x => x.Extension.Equals(".ess", StringComparison.OrdinalIgnoreCase) || x.Extension.Equals(".skse", StringComparison.OrdinalIgnoreCase)).Sum(x => x.Length);
				if (bytes > 0) {
					Add(backup, new Part("", Reasons.SavesCopied, bytes, false));
				}
			} catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException) {
				f.NotMeasured.Add($"the saves could not be measured ({e.Message})");
			}
		}
		return f;
	}

	public static string Size(long a_bytes) =>
		a_bytes >= 1L << 30 ? $"{a_bytes / (double)(1L << 30):0.0} GB" : $"{Math.Max(1, a_bytes / (1L << 20)):0} MB";

	static string Biggest(IEnumerable<Part> a_parts, Func<FormattableString, string>? a_say = null) =>
		string.Join("; ", a_parts.OrderByDescending(p => p.Bytes).Take(3).Select(p => $"{Reasons.In(a_say ?? Reasons.English, p.What)} ({Size(p.Bytes)})"));

	// A disk that will not hold what the run needs stops the start (a_stops false: the setup asks to be told only); one that holds
	// the run but not its extras, or only just holds it, is told
	public IEnumerable<Steps.Issue> Issues(bool a_stops = true)
	{
		foreach (var d in Disks) {
			if (d.Free is not { } free) {
				continue;
			}
			var needed = d.Parts.Where(p => p.Needed).ToList();
			if (free < d.Needs) {
				yield return new Steps.Issue("", a_stops, $"not enough room on {d.Shown} for this run: it needs about {Size(d.Needs)} there and {Size(free)} is free - {Biggest(needed)}");
			} else if (free < d.Wants) {
				yield return new Steps.Issue("", false, $"{d.Shown} has room for the run itself ({Size(d.Needs)} of {Size(free)} free) but not for all of what it does besides, " +
					$"which it then leaves out: {Biggest(d.Parts.Where(p => !p.Needed))}");
			} else if (d.Needs > 0 && free < d.Needs + d.Needs / 4) {
				yield return new Steps.Issue("", false, $"{d.Shown} will be nearly full during this run: it needs about {Size(d.Needs)} of the {Size(free)} that is free");
			} else if (d.Unknown.Count > 0 && free - d.Needs < LittleRoom) {
				yield return new Steps.Issue("", false, $"{Size(free - d.Needs)} is left on {d.Shown} for what was never built here, so how much room that takes is not known ({string.Join(", ", d.Unknown)}) - LOD can take many gigabytes");
			}
		}
		foreach (var n in NotMeasured) {
			yield return new Steps.Issue("", false, "the room this run needs is not fully known: " + n);
		}
	}

	// in plain words, for the preview and the dry run ("" lines apart: the caller lays them out). a_say: the window's own words (RunSummary.Of)
	public List<string> Lines(Func<FormattableString, string>? a_say = null)
	{
		var Say = a_say ?? Reasons.English;
		var l = new List<string>();
		foreach (var d in Disks.Where(d => d.Wants > 0)) {
			l.Add("  - " + (d.Free is { } free ? Say($"{d.Shown} about {Size(d.Needs)} of {Size(free)} free") : Say($"{d.Shown} about {Size(d.Needs)}")) +
				(d.Needs > 0 ? ": " + Biggest(d.Parts.Where(p => p.Needed), Say) : ""));
			foreach (var p in d.Parts.Where(p => !p.Needed)) {
				l.Add("      " + Say($"and up to {Size(p.Bytes)} more for {Reasons.In(Say, p.What)} (left out by itself when there is no room)"));
			}
		}
		if (l.Count > 0) {
			l.Insert(0, Say($"Room on disk this run takes while it goes (from each output's size when it was last built):"));
		}
		if (NotKnown.Count > 0) {
			var them = string.Join(", ", NotKnown);
			l.Add(l.Count == 0 ? Say($"Room on disk: not known yet for {them} (never built here) - leave some free room.") : "  - " + Say($"not known yet for {them} (never built here) - leave some free room."));
		}
		return l;
	}
}
