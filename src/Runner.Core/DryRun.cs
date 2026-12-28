// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
namespace ToolRunner;

// What a start would do, without starting: every refusal a run would meet (the same gate a run goes through, Runner.CheckStart),
// each with what to do about it, the check's notes, and what the run would then change. Nothing is written anywhere and nothing
// is started - not Mod Organizer, not a tool, not the setup's own commands. The Check button says whether the tools are found
// and the preview says what a run switches; this is both in one answer to "what happens if I press START now?".
public sealed class DryRunReport
{
	public required string SetupFile { get; init; }
	public string SetupName { get; init; } = "";
	public List<(string Step, string Text)> Refusals { get; } = [];
	public List<(string Step, string Text)> Notes { get; } = [];
	// null when the run is refused before its steps and Mod Organizer are known
	public RunPreview? Preview { get; init; }
	public bool Starts => Refusals.Count == 0;

	static string Said((string Step, string Text) a_r, Func<FormattableString, string> a_say) => (a_r.Step == "" ? "" : StepCatalog.Name(a_r.Step) + ": ") + Reasons.In(a_say, a_r.Text);

	// in plain words, for the window's box and the command line; a_usual gives a step's usual time when there is one. a_say, a_span: the
	// window's own words (RunSummary.Of)
	public List<string> Lines(Func<string, TimeSpan?> a_usual, Func<FormattableString, string>? a_say = null, Func<TimeSpan, string>? a_span = null)
	{
		var Say = a_say ?? Reasons.English;
		var l = new List<string>();
		if (Starts) {
			l.Add(Say($"A start now would go ahead."));
		} else {
			l.Add(Refusals.Count == 1 ? Say($"A start now would be REFUSED:") : Say($"A start now would be REFUSED, for {Refusals.Count} reasons:"));
			foreach (var r in Refusals) {
				var lines = Explain.Lines(r.Step, r.Text, a_say, Said(r, Say));
				l.Add("  - " + lines[0]);
				l.AddRange(lines.Skip(1).Select(x => "    " + x));
			}
		}
		if (Notes.Count > 0) {
			l.Add("");
			l.Add(Say($"The check's notes (a run goes on with these):"));
			l.AddRange(Notes.Select(n => "  - " + Said(n, Say)));
		}
		if (Preview != null) {
			l.Add("");
			l.AddRange(Preview.Lines(a_usual, a_say, a_span));
		} else {
			l.Add("");
			l.Add(Say($"Nothing has been changed."));
		}
		return l;
	}
}

public static class DryRun
{
	public static DryRunReport Make(RunRequest a_req)
	{
		// A setup that is not there or does not read is the request's own fault: said as that whatever else goes on, in the very
		// words the start's own check uses (Runner.SetupUnread) - from this failure, never from a second read that may go through
		try {
			Setup.Load(a_req.SetupFile);
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidDataException) {
			var unread = new DryRunReport { SetupFile = a_req.SetupFile };
			unread.Refusals.Add(("", Runner.SetupUnread(e)));
			return unread;
		}
		// The run lock as a start would take it: looked at and let go at once - a dry run changes nothing, so it needs no lock for
		// its own sake, and a start made while it checks must not be refused because of it. While another run goes, that is the
		// one answer - the rest of the check would only describe that run's own Mod Organizer and tools
		using (var hold = Runner.HoldSoon(a_req.DataDir)) {
			if (hold == null) {
				var busy = new DryRunReport { SetupFile = a_req.SetupFile };
				busy.Refusals.Add(("", "another run is going - wait for it, or stop it in the window"));
				return busy;
			}
		}
		var gate = Runner.CheckStart(a_req, a_keep: false);
		RunPreview? preview = null;
		var notes = new List<(string, string)>();
		if (gate is { Setup: { } setup, Mo2: { } mo2, Todo.Count: > 0 }) {
			try {
				preview = RunPreview.Build(setup, mo2, gate.Todo, LastOf(setup, mo2, a_req.DataDir));
			} catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException or InvalidOperationException) {
				notes.Add(("", "what the run would change could not be worked out: " + e.Message));
			}
		}
		var report = new DryRunReport { SetupFile = a_req.SetupFile, SetupName = gate.Setup?.Name ?? "", Preview = preview };
		report.Refusals.AddRange(gate.Refusals);
		report.Notes.AddRange(gate.Check.Where(i => !i.Blocking).Select(i => (i.Step, i.Text)));
		report.Notes.AddRange(notes);
		return report;
	}

	// each step's last runs, read only when the setup uses an old output (the preview then says when it was made and what
	// changed since); null when there is nothing to date, or the records do not read - the preview stands without it
	public static IReadOnlyList<LastRuns.Section>? LastOf(Setup a_setup, Mo2Instance a_mo2, string a_dataDir)
	{
		if (a_setup.KeptSteps.Count == 0) {
			return null;
		}
		try {
			return LastRuns.Build(a_setup, a_mo2, Journal.All(Runner.RunsDir(a_dataDir)), a_dataDir);
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException or InvalidOperationException or System.Text.Json.JsonException) {
			return null;
		}
	}
}
