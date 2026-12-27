// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
namespace ToolRunner;

// A run that has ended, summed up: how it ended and how long it took, which steps finished and which did not, what it built and
// how big, what it keeps off, what it noted on the way, and what to do next. The verdict is one line; this is the card under it
// in the window, the last lines of the simple log, and what the command line prints after a run.
public sealed class RunSummary
{
	public sealed record Row(string Label, string Text)
	{
		public string Text { get; init; } = Vortex.Own(Text);
		// (what a screen reader says of the row)
		public override string ToString() => Label == "" ? Text : $"{Label}: {Text}";
	}

	public string Title { get; private init; } = "";
	// good, warn or bad: how the window colors the title
	public string Kind { get; private init; } = "";
	public List<Row> Rows { get; } = [];

	public static string Span(TimeSpan a_t) => a_t.TotalMinutes < 1 ? Verdicts.UnderAMinute :
		Times.HoursAndMinutes(a_t);

	public static string Steps(int a_n) => a_n == 1 ? "1 step" : $"{a_n} steps";

	static string Names(IEnumerable<StepRecord> a_steps) => string.Join(", ", a_steps.Select(s => s.Name));

	// a_say, a_span: the window's own words for its sentences and times (none: English, as the log and the command line have them).
	// What a tool said of a failure stays as the log has it
	public static RunSummary Of(Journal a_j, Func<FormattableString, string>? a_say = null, Func<TimeSpan, string>? a_span = null)
	{
		var Say = a_say ?? (static t => t.ToString(System.Globalization.CultureInfo.CurrentCulture));
		var Long = a_span ?? Span;
		var took = Long(Times.Between(a_j.Started, a_j.LastKnown));
		var cutOff = a_j.State == RunState.Running || a_j.NeedsRestore || a_j.Undoing;
		var s = new RunSummary {
			Title = cutOff ? Say($"Did not finish") : a_j.State switch {
				RunState.Finished => Say($"Finished in {took}"),
				RunState.Stopped => Say($"Stopped after {took}"),
				RunState.Restored => a_j.Undone ? Say($"Undone") : Say($"Put back"),
				_ => Say($"Stopped by a problem after {took}"),
			},
			Kind = cutOff ? "bad" : a_j.State switch { RunState.Finished or RunState.Restored => "good", RunState.Stopped => "warn", _ => "bad" },
		};
		var done = a_j.Steps.Where(x => x.State == StepState.Done).ToList();
		var failed = a_j.Steps.Where(x => x.State == StepState.Failed).ToList();
		var stopped = a_j.Steps.Where(x => x.State == StepState.Stopped).ToList();
		var notReached = a_j.Steps.Where(x => x.State is StepState.Pending or StepState.Running or StepState.Skipped).ToList();
		var steps = Say($"{done.Count} of {a_j.Steps.Count} finished");
		if (failed.Count > 0) {
			steps += "; " + Say($"{Names(failed)} did not finish");
		}
		if (stopped.Count > 0) {
			steps += "; " + Say($"{Names(stopped)} was stopped");
		}
		if (notReached.Count > 0) {
			steps += "; " + Say($"not reached: {Names(notReached)}");
		}
		s.Rows.Add(new Row(Say($"Steps"), steps));
		foreach (var f in failed) {
			s.Rows.Add(new Row(Say($"Why"), $"{f.Name}: {Reasons.In(Say, f.Note)}"));
			if (Explain.For(f.Key, f.Note) is { } why) {
				s.Rows.Add(new Row(Say($"What to do"), Explain.Advice(why, a_say) + (why.Help == null ? "" : " " + Say($"Help: {why.Help}"))));
			}
		}
		var clean = a_j.SaveNotCleaned && a_j.Step("dyndolod")?.State == StepState.Done
			? Say($"A save played with the old DynDOLOD output needs DynDOLOD's clean save before it goes on (dyndolod.info/Help/Clean-Save). A new game needs none.") : null;
		var from = Retry.FromStep(a_j) is { } key ? a_j.Step(key)?.Name ?? StepCatalog.Name(key) : null;
		var next = cutOff ? (a_j.Undoing ? Say($"Undo this run again (History) to finish what the undo began.") : Say($"Press \"Put the profile back\": outputs may still be switched off.")) :
			a_j.State switch {
				RunState.Finished when a_j.Step("playsave")?.State == StepState.Done => Say($"Load the save \"{InGame.SaveReady}\" and play."),
				RunState.Finished when clean != null => clean,
				RunState.Finished => Say($"Nothing left to do: the profile is as it was, with the new outputs on."),
				RunState.Restored => a_j.Undone ? Say($"The outputs and lists are as they were before this run.") : Say($"The profile is as it was, with the outputs that finished on."),
				// (the player's own Stop: there is nothing to fix)
				RunState.Stopped when from != null && failed.Count == 0 => Say($"Press \"Run again from {from}\" to carry on: the steps that finished are not run again."),
				_ when from != null => Say($"Fix what stopped it, then press \"Run again from {from}\": the steps that finished are not run again."),
				_ => Say($"The profile is back as it was."),
			};
		s.Rows.Add(new Row(Say($"Next"), next));
		var sizes = a_j.Steps.Where(x => x.Output != null && x.OutputBytes != null).GroupBy(x => x.Output!, StringComparer.OrdinalIgnoreCase)
			.ToDictionary(g => g.Key, g => g.Last().OutputBytes!.Value, StringComparer.OrdinalIgnoreCase);
		if (a_j.Built.Count > 0 && !a_j.Undone) {
			var built = string.Join(", ", a_j.Built.Select(m => sizes.TryGetValue(m, out var b) ? $"{m} ({DiskForecast.Size(b)})" : m));
			s.Rows.Add(new Row(a_j.Built.Count == 1 ? Say($"New output") : Say($"New outputs"),
				// a run cut off before its profile was put back has built them, but nothing has switched them on yet
				a_j.Undoing ? Say($"{built} - built; the undo that was cut off sets them aside when it is finished") :
					cutOff ? Say($"{built} - built; switched on once the profile is put back") : Say($"{built} - on in Mod Organizer")));
		}
		// (only the ones whose old output the run did switch on: one a Stop cut off before that is as the profile had it)
		if (a_j.UsedOld.Any(u => u.Done) && !a_j.Undone) {
			s.Rows.Add(new Row(Say($"Not built again"), Say($"{string.Join(", ", a_j.UsedOld.Where(u => u.Done).Select(u => $"{u.Name} ({u.Mod})"))} - the old output is used, as this setup says")));
		}
		if (a_j.Retire.Count > 0 && !a_j.Undone) {
			s.Rows.Add(new Row(Say($"Kept off"), Say($"{string.Join(", ", a_j.Retire)} - replaced by what this run made")));
		}
		// (a step of seconds is not what took long: three times "less than a minute" tells nobody anything)
		var timed = done.Select(x => (x.Name, Took: x.Took ?? TimeSpan.Zero)).Where(x => x.Took.TotalMinutes >= 1).OrderByDescending(x => x.Took).Take(3).ToList();
		if (done.Count >= 4 && timed.Count > 0) {
			s.Rows.Add(new Row(Say($"Took longest"), string.Join(", ", timed.Select(x => $"{x.Name} {Long(x.Took)}"))));
		}
		if (clean != null && next != clean && !a_j.Undone) {
			s.Rows.Add(new Row(Say($"Note"), clean));
		}
		foreach (var n in a_j.Notes.Take(5)) {
			s.Rows.Add(new Row(Say($"Note"), Reasons.In(Say, n)));
		}
		if (a_j.Notes.Count > 5) {
			s.Rows.Add(new Row(Say($"Note"), Say($"{a_j.Notes.Count - 5} more in the run's log")));
		}
		if (a_j.Parked.Any(p => p.Replaced && !p.PutBack) && !a_j.Undone && a_j.BackupDir != "") {
			s.Rows.Add(new Row(Say($"Old outputs"), Say($"kept in this run's backup, {a_j.BackupDir} (History > Undo this run brings them back)")));
		}
		return s;
	}

	public List<string> Lines() => [Title, .. Rows.Select(r => $"  {r.Label}: {r.Text}")];

	// the same lines with the color each gets in the log: the run's own outcome colors its title and why it ended; what to do
	// about it, and every note, is worth a look
	public List<(string Text, Level Level)> Marked()
	{
		var outcome = Kind switch { "bad" => Level.Error, "warn" => Level.Warn, _ => Level.Info };
		var lines = new List<(string, Level)> { (Title, outcome) };
		foreach (var r in Rows) {
			var level = r.Label == "Why" ? outcome : (r.Label is "What to do" or "Next" && outcome != Level.Info) || r.Label == "Note" ? Level.Warn : Level.Info;
			lines.Add(($"  {r.Label}: {r.Text}", level));
		}
		return lines;
	}
}

// What is going right now, for a script or another program (the command line's "status"): read off the run records -
// nothing is asked of a running run, and nothing is written.
public static class RunStatus
{
	// State: "running" (a step works), "waiting" (the run waits for the player), "finishing" (the profile is back, the last chores
	// go), "interrupted" (a run was cut off and its profile is not back) or "idle"
	public sealed record Snapshot(string State, Journal? Run, StepRecord? Step, string Waiting, Journal? Interrupted, Journal? Last)
	{
		// closing the window while this holds stops nothing and leaves nothing half done
		public bool SafeToClose => Run == null;
	}

	public static Snapshot Take(string a_dataDir, string? a_setupFile = null)
	{
		var runs = Journal.All(Runner.RunsDir(a_dataDir)).ToList();
		var run = runs.FirstOrDefault(j => j.Live && j.OwnerAlive);
		var interrupted = runs.FirstOrDefault(j => j.Unfinished && !j.OwnerAlive);
		var last = runs.FirstOrDefault(j => !ReferenceEquals(j, run) && (a_setupFile == null || string.Equals(j.SetupFile, a_setupFile, StringComparison.OrdinalIgnoreCase)));
		var step = run?.Steps.FirstOrDefault(s => s.State == StepState.Running);
		var asked = new[] { run?.Doing ?? "", step?.Activity ?? "" }.FirstOrDefault(t => t.StartsWith(Runner.WaitingPrefix, StringComparison.Ordinal));
		var waiting = asked == null ? "" : asked[Runner.WaitingPrefix.Length..];
		var state = run == null ? (interrupted != null ? "interrupted" : "idle") : waiting != "" ? "waiting" : run.FinishingUp || run.InGameAfter ? "finishing" : "running";
		return new Snapshot(state, run, step, waiting, interrupted, last);
	}

	// in a few plain lines, for a person at a command window
	public static List<string> Lines(Snapshot a_s)
	{
		var l = new List<string>();
		if (a_s.Run is { } r) {
			var n = r.Steps.Count(x => x.State is StepState.Done or StepState.Skipped);
			l.Add($"{a_s.State}: {r.SetupName}, started {r.Started.ToString("MMM d HH:mm", InvariantCulture)} ({RunSummary.Span(Times.Between(r.Started, DateTime.Now))} ago), {n} of {RunSummary.Steps(r.Steps.Count)} done");
			if (a_s.Step is { } step) {
				l.Add($"  now: {step.Name}{(step.Progress is { } p ? $" {p * 100:0} %" : "")}{(a_s.Waiting == "" && step.Activity != "" ? " - " + step.Activity : "")}");
			} else if (r.Doing != "" && a_s.Waiting == "") {
				l.Add("  now: " + r.Doing);
			}
			if (a_s.Waiting != "") {
				l.Add("  waits: " + a_s.Waiting.Replace('\n', ' '));
			}
			if (r.StopAfterStep) {
				l.Add("  asked to stop after this step");
			}
		} else if (a_s.Interrupted is { } cut) {
			l.Add($"interrupted: the run of {cut.Started.ToString("MMM d HH:mm", InvariantCulture)} ({cut.SetupName}) did not finish - put the profile back (restore)");
		} else {
			l.Add("idle: no run is going");
		}
		if (a_s.Run == null && a_s.Last is { } last) {
			l.Add($"  last run: {last.SetupName}, {last.Started.ToString("MMM d HH:mm", InvariantCulture)} - {(last.Verdict == "" ? last.State.ToString().ToLowerInvariant() : last.Verdict)}");
		}
		l.Add(a_s.SafeToClose ? "  safe to close" : "  closing the window stops the run (the profile is put back first)");
		return l;
	}
}
