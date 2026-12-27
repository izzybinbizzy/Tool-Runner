// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
using ToolRunner.Steps;

namespace ToolRunner;

// Every tool's last run and what it did, and each step's output shown current or not ("12 mods added since DynDOLOD
// ran"). For every step of a setup: its last run (when, how it ended, how
// long, its own lines of that run's log) and its last FINISHED run - a step that finished keeps its output even when a later
// step stopped the run - and the changes made in Mod Organizer outside the runner, in the setup's profile, since it last
// finished: Mo2Changes' kept rows, plus what changed since its last look. The setup's own mods are left out (its runs tick
// them), and so are the mods its MO2 CHANGES setting leaves out. A step with changes since it finished is out of date.
public static class LastRuns
{
	// CutOff: at work when its run was cut off (a crash, the PC switched off), whatever its record still says.
	// Output: the mod that run built into (null = a run from before it was recorded, or a step with no output mod)
	public sealed record Ran(DateTime RunStarted, string RunFolder, string Name, StepState State, DateTime Started, DateTime? Ended, string Note, string? Output = null, bool CutOff = false)
	{
		// what it took (StepRecord.Took); null: by its two times
		public TimeSpan? Took { get; init; }
	}

	// ChangedSince null = not known: Mod Organizer was not watched yet when the step finished, the kept history no longer reaches
	// back that far, or its mod list was being rewritten as it was read. OutputNow: the mod the setup names for its output today
	public sealed record Section(string Key, Ran? Latest, Ran? LastDone, IReadOnlyList<(string Mod, string What)>? ChangedSince, string? OutputNow = null)
	{
		// the mod its last finished run built into, when the setup names another one now (its output is not where the setup looks)
		public string? BuiltElsewhere => LastDone?.Output is { } was && OutputNow is { } now && !was.Equals(now, StringComparison.OrdinalIgnoreCase) ? was : null;
		// the tools whose output it reads (StepCatalog.MustPrecede) that a later run built again: what it made is from what they made before
		public IReadOnlyList<string> BuiltAgainBefore { get; init; } = [];
		// the mod it last built into is not there any more
		public bool OutputGone { get; init; }
		public bool OutOfDate => LastDone != null && (BuiltElsewhere != null || OutputGone || BuiltAgainBefore.Count > 0 || ChangedSince is { Count: > 0 });
		public bool Current => LastDone != null && !OutOfDate && ChangedSince != null;
	}

	// each step's latest run and latest finished run, from the setup's runs (any order); a step the run never reached has no
	// start (Skipped) and is no run of it
	public static Dictionary<string, (Ran? Latest, Ran? LastDone)> Of(IEnumerable<Journal> a_runs, string a_setupFile)
	{
		var found = new Dictionary<string, (Ran? Latest, Ran? LastDone)>(StringComparer.Ordinal);
		foreach (var j in a_runs.Where(j => !j.Undone && string.Equals(j.SetupFile, a_setupFile, StringComparison.OrdinalIgnoreCase)).OrderByDescending(j => j.Place)) {
			foreach (var s in j.Steps.Where(s => s.Started != null && s.State is not (StepState.Pending or StepState.Skipped))) {
				var ran = new Ran(j.Started, j.Folder, s.Name, s.State, s.Started!.Value, s.Ended, s.Note, s.Output, j.Gone(s)) { Took = s.Took };
				found.TryGetValue(s.Key, out var had);
				found[s.Key] = (had.Latest ?? ran, had.LastDone ?? (s.State == StepState.Done && s.Ended != null ? ran : null));
			}
		}
		return found;
	}

	// The clean save an earlier run made still stands for a run that goes on without one ("Run again from DynDOLOD"): no DynDOLOD was finished after it, that
	// the save could have been played with since
	public static bool SaveIsClean(IEnumerable<Journal> a_runs, string a_setupFile)
	{
		var last = Of(a_runs, a_setupFile);
		return last.GetValueOrDefault("cleansave").LastDone is { } clean && !(last.GetValueOrDefault("dyndolod").LastDone is { } built && built.Ended > clean.Ended);
	}

	// the mods a setup's own runs switch: every step's output and the mods it replaces, the LOD outputs, each shader cache
	public static HashSet<string> OwnMods(Setup a_setup)
	{
		var own = new HashSet<string>(a_setup.LodOutputs, StringComparer.OrdinalIgnoreCase);
		foreach (var s in a_setup.Steps.Select(e => new StepSettings(e.Settings))) {
			if (s.OutputMod is { } om) {
				own.Add(om);
			}
			own.UnionWith(s.Replaces);
		}
		if (a_setup.StepSettings("shaders") is { } sh) {
			foreach (var c in ShaderStep.Caches(new StepSettings(sh))) {
				own.Add(c.OutputMod);
				if (c.SettingsMod is { } sm) {
					own.Add(sm);
				}
			}
		}
		return own;
	}

	// the changes made outside the runner in a_profile after a_since: the kept rows naming the profile (oldest first), then the
	// ones not kept yet (a_pending, all newer than the last look); a_skip says which mods do not count. Null = not known: no
	// pending read, Mod Organizer watched only since after a_since (a_watchedSince), or the kept rows cut short after a_since
	public static List<(string Mod, string What)>? ChangesSince(IEnumerable<Mo2Changes.Change> a_rows, IReadOnlyList<(string Mod, string What)>? a_pending,
		string a_profile, DateTime a_since, DateTime? a_watchedSince, Func<string, bool> a_skip)
	{
		var rows = a_rows as IReadOnlyList<Mo2Changes.Change> ?? a_rows.ToList();
		// (each compared as the instant it was: two local times side by side go wrong in the hour a daylight change repeats)
		var since = a_since.ToUniversalTime();
		if (a_pending == null || a_watchedSince is not { } watched || watched.ToUniversalTime() > since ||
		    (rows.Count >= Mo2Changes.KeepRows && rows[0].When.ToUniversalTime() > since)) {
			return null;
		}
		var all = rows.Where(r => r.Who == Mo2Changes.Outside && r.When.ToUniversalTime() > since && r.Profiles.Contains(a_profile, StringComparer.OrdinalIgnoreCase) &&
		                          r.What is not ("profile added" or "profile removed"))
			.Select(r => (r.Mod, r.What)).Concat(a_pending).Where(c => !a_skip(c.Mod)).ToList();
		// a mod ticked and unticked again (or installed and removed again) is back as the step found it
		var undone = all.GroupBy(c => c.Mod, StringComparer.OrdinalIgnoreCase).Where(g => Cancels(g.Select(c => c.What.Split(' ')[0]).ToList()))
			.Select(g => g.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
		return all.Where(c => !undone.Contains(c.Mod)).ToList();
	}

	// a_kinds in the order they happened. Removed and installed again is a new copy of the mod (its files may differ), so it
	// counts; installed and removed again is gone as it came
	static bool Cancels(List<string> a_kinds)
	{
		if (!a_kinds.All(k => k is "ticked" or "unticked" or "added" or "removed") || a_kinds.Count(k => k == "ticked") != a_kinds.Count(k => k == "unticked")) {
			return false;
		}
		var installs = a_kinds.Where(k => k is "added" or "removed").ToList();
		return installs.Count % 2 == 0 && installs.Select((k, i) => k == (i % 2 == 0 ? "added" : "removed")).All(b => b);
	}

	// the step's own lines of its run's log: from its "=== <name> ===" line to its "done in" / FAILED / STOPPED line (the time
	// and the detail lines left out), at most a_max of them, the last ones when there are more
	public static List<string> LogLines(IEnumerable<string> a_log, string a_name, int a_max = 10)
	{
		var lines = new List<string>();
		var inside = false;
		foreach (var raw in a_log) {
			var line = raw.TrimEnd('\r');
			// "HH:mm:ss  " then two more spaces for a detail line (an empty line is the time alone)
			var text = line.Length >= 10 && line[2] == ':' && line[5] == ':' ? line[10..] : line;
			if (!inside) {
				inside = text == $"=== {a_name} ===";
				continue;
			}
			// (a run that was cut off in this step: what follows is the put-back's, or the undo's, not the tool's)
			if (text.StartsWith("RESTORE: ", StringComparison.Ordinal) || text.StartsWith("UNDO: ", StringComparison.Ordinal)) {
				break;
			}
			if (text.StartsWith("  ", StringComparison.Ordinal) || text.Trim() == "") {
				continue;
			}
			var end = text.StartsWith($"=== {a_name} done in ", StringComparison.Ordinal) || text.Contains($"{a_name} FAILED: ", StringComparison.Ordinal) ||
			          text.Contains($"{a_name} STOPPED: ", StringComparison.Ordinal);
			if (end || !text.StartsWith("=== ", StringComparison.Ordinal)) {
				lines.Add(text);
			}
			if (end || text.StartsWith("=== ", StringComparison.Ordinal)) {
				break;
			}
		}
		return lines.Count > a_max ? lines[^a_max..] : lines;
	}

	// every step of the setup, read off the disk: its runs, Mod Organizer's kept changes and the profile now (read only)
	public static List<Section> Build(Setup a_setup, Mo2Instance a_mo2, IEnumerable<Journal> a_runs, string a_dataDir)
	{
		var runs = a_runs.ToList();
		var of = Of(runs, a_setup.File);
		var own = OwnMods(a_setup);
		var hide = a_setup.ChangesHideMods;
		bool Skip(string a_mod) => own.Contains(a_mod) || hide.Any(h => a_mod.StartsWith(h, StringComparison.OrdinalIgnoreCase));
		// while a run goes, or one stopped before its last look, what changed since that look is partly the run's own switching:
		// not known until it ends or is put back
		var (rows, pending, watched) = runs.Any(j => j.Unfinished)
			? (Mo2Changes.Read(Mo2Changes.Dir(a_dataDir, a_mo2)), null, null)
			: Mo2Changes.Snapshot(a_mo2, a_dataDir, a_setup.Profile);
		return a_setup.Steps.Select(s => {
			of.TryGetValue(s.Key, out var r);
			var since = r.LastDone?.Ended is { } e ? ChangesSince(rows, pending, a_setup.Profile, e, watched, Skip) : null;
			var now = new StepSettings(s.Settings).OutputMod;
			// (in one run they stand in the setup's own order, which may be the player's: only another run builds one "again")
			var again = r.LastDone is { Ended: { } made } last ? StepCatalog.MustPrecede.Where(p => p.After == s.Key && !OldOutput.NoOutput.Contains(p.Before) && !OldOutput.NoOutput.Contains(p.After) && of.GetValueOrDefault(p.Before).LastDone is { Ended: { } later } b &&
				!Files.SamePath(b.RunFolder, last.RunFolder) && later.ToUniversalTime() > made.ToUniversalTime()).Select(p => StepCatalog.Name(p.Before)).Distinct().ToList() : [];
			return new Section(s.Key, r.Latest, r.LastDone, since, now) { BuiltAgainBefore = again, OutputGone = r.LastDone != null && now != null && OldOutput.BuildsIntoMod(s) && !Directory.Exists(a_mo2.ModDir(now)) };
		}).ToList();
	}

	// a day and a time as the log writes it; in the window (its own words given) in the window's language
	public static string When(DateTime a_t, bool a_window) => Times.Stamp(a_t, true, a_window ? null : InvariantCulture);

	static string Took(Ran a_r, Func<TimeSpan, string>? a_span) => a_r.Ended is { } e ? (a_span ?? Minutes)(a_r.Took ?? Times.Between(a_r.Started, e)) : "";

	static string Minutes(TimeSpan a_t) => a_t.TotalMinutes < 1 ? $"{Math.Max(1, a_t.TotalSeconds):0} s" : Times.HoursAndMinutes(a_t);

	// "5 added, 3 ticked, 1 moved" off the change texts
	public static string Counted(IEnumerable<(string Mod, string What)> a_changes, Func<FormattableString, string>? a_say = null)
	{
		var Say = a_say ?? Reasons.English;
		return string.Join(", ", a_changes.GroupBy(c => c.What.Split(' ')[0]).OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal)
			.Select(g => g.Key switch {
				"added" => Say($"{g.Count()} added"),
				"removed" => Say($"{g.Count()} removed"),
				"ticked" => Say($"{g.Count()} ticked"),
				"unticked" => Say($"{g.Count()} unticked"),
				"moved" => Say($"{g.Count()} moved"),
				"updated" => Say($"{g.Count()} updated"),
				_ => $"{g.Count()} {g.Key}",
			}));
	}

	// the first few of the changes, each mod with what happened to it
	public static string Examples(IEnumerable<(string Mod, string What)> a_changes, Func<FormattableString, string>? a_say = null) =>
		string.Join("; ", a_changes.Take(3).Select(x => $"{x.Mod}: {Reasons.In(a_say ?? Reasons.English, x.What)}"));

	static string Ended(Ran a_r, Func<FormattableString, string> Say) => a_r.CutOff ? Say($"cut off") : a_r.State switch {
		StepState.Done => Say($"finished"),
		StepState.Failed => Say($"failed"),
		StepState.Stopped => Say($"stopped"),
		StepState.Running => Say($"running"),
		_ => Say($"did not run"),
	};

	// the step row's one line. a_say, a_span (here and in Detail): the window's own words for its sentences and times (RunSummary.Of)
	public static string Line(Section a_s, Func<FormattableString, string>? a_say = null, Func<TimeSpan, string>? a_span = null)
	{
		var Say = a_say ?? Reasons.English;
		if (a_s.Latest is not { } l) {
			return Say($"never run");
		}
		var here = a_say != null;
		var head = Took(l, a_span) is { Length: > 0 } t && l is { State: StepState.Done, CutOff: false } ? Say($"last run {When(l.Started, here)}: finished in {t}") :
			Say($"last run {When(l.Started, here)}: {Ended(l, Say)}");
		if (a_s.LastDone is not { } d) {
			return head + " - " + Say($"it has not finished yet");
		}
		return head + (d == l ? "" : "; " + Say($"last finished {When(d.Started, here)}")) + " - " + (
			a_s.BuiltElsewhere is { } was ? Say($"it built into {was} then; the setup now names {a_s.OutputNow}") :
			a_s.OutputGone ? Say($"its output {a_s.OutputNow} is not there any more") :
			a_s.BuiltAgainBefore.Count > 0 ? Say($"built again since: {string.Join(", ", a_s.BuiltAgainBefore)}") :
			a_s.ChangedSince switch {
				null => Say($"changes since: not known"),
				{ Count: 0 } => Say($"current"),
				{ Count: var n } => Say($"changes in Mod Organizer since: {n}"),
			});
	}

	// the LAST RUN card's lines (a_log: the log lines of the latest run's step, LogLines)
	public static List<string> Detail(Section a_s, string a_profile, IReadOnlyList<string> a_log, Func<FormattableString, string>? a_say = null, Func<TimeSpan, string>? a_span = null)
	{
		var Say = a_say ?? Reasons.English;
		if (a_s.Latest is not { } l) {
			return [Say($"It has not run yet in this setup.")];
		}
		var here = a_say != null;
		var lines = new List<string> {
			l.State switch {
				StepState.Done => Say($"Last run: {When(l.Started, here)}, finished in {Took(l, a_span)}."),
				StepState.Running when !l.CutOff => Say($"Running now, since {When(l.Started, here)}."),
				_ => (Took(l, a_span) is { Length: > 0 } t ? Say($"Last run: {When(l.Started, here)}, {Ended(l, Say)} after {t}") : Say($"Last run: {When(l.Started, here)}, {Ended(l, Say)}")) +
					(l.Note == "" ? "." : ": " + l.Note),
			},
		};
		if (a_s.LastDone is not { } d) {
			lines.Add(Say($"It has not finished in this setup yet, so it has no output yet to be current."));
		} else {
			if (d != l) {
				lines.Add(Say($"Last finished: {When(d.Started, here)} ({Took(d, a_span)}) - its output is from then."));
			}
			lines.Add(a_s.BuiltElsewhere is { } was
				? Say($"Out of date: it last built into {was}, and the setup now names {a_s.OutputNow} for its output. Run it again to build there.")
				: a_s.OutputGone ? Say($"Out of date: its output {a_s.OutputNow} is not in Mod Organizer's mods folder any more. Run it again to build it.")
				: a_s.BuiltAgainBefore.Count > 0 ? Say($"Out of date: it reads what other tools make, and these were built again since it finished: {string.Join(", ", a_s.BuiltAgainBefore)}. Run it again to bring its output up to date.")
				: a_s.ChangedSince switch {
				null => Say($"Whether its output is current is not known: Mod Organizer's changes are watched from the first run on - not yet when it finished, the kept history no longer reaches back that far, or its mod list could not be read just now."),
				{ Count: 0 } => Say($"Current: no mod was installed, updated, removed, ticked, unticked or moved in the profile {a_profile} since it finished."),
				{ } c => Say($"Out of date: changes in the profile {a_profile} since it finished: {Counted(c, Say)}, e.g. {Examples(c, Say)}. Run it again to bring its output up to date."),
			});
		}
		if (a_log.Count > 0) {
			lines.Add(Say($"What it did:"));
			// (the log's own frame of a step's end is for finding it in the log)
			lines.AddRange(a_log.Select(x => "  " + (x.StartsWith("=== ", StringComparison.Ordinal) && x.EndsWith(" ===", StringComparison.Ordinal) ? x[4..^4] : x)));
		}
		return lines;
	}

	// the log lines of a section's latest run (read off its run folder; none when the log is gone); a_read keeps each run's log
	// once, for the steps that share that run
	public static List<string> LogOf(Section a_s, Dictionary<string, string[]>? a_read = null)
	{
		if (a_s.Latest is not { } l) {
			return [];
		}
		if (a_read?.TryGetValue(l.RunFolder, out var known) != true) {
			var file = Path.Combine(l.RunFolder, "log.txt");
			try {
				// a run still going holds its log open for writing
				known = File.Exists(file) ? Files.ReadSharedText(file).Split('\n') : [];
			} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
				known = [];
			}
			a_read?.TryAdd(l.RunFolder, known);
		}
		return LogLines(known!, l.Name);
	}
}
