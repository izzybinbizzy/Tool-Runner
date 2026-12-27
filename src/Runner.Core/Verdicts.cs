// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
using System.Text.RegularExpressions;

namespace ToolRunner;

// How a run, a put-back or an undo ended, in one line. The run's record and the log keep it in English, always made from one of
// these forms; the window finds the form again by its words (Reasons.cs has the why) and says it in its own language. What a tool
// or Windows said of a failure stays as it was said
public static class Verdicts
{
	const string AsItWas = " - the profile is back as it was, with this run's finished outputs on", OnceFree = " - press \"Put the profile back\" once the files are free";

	public const string One = "finished: 1 step in {0}", Many = "finished: {0} steps in {1}", UnderAMinute = "less than a minute",
		AtStart = "stopped at the start" + AsItWas, AtStartWhy = "stopped at the start: {0}" + AsItWas,
		At = "stopped at {0}" + AsItWas, AtWhy = "stopped at {0}: {1}" + AsItWas,
		After = "stopped after {0}" + AsItWas, AfterWhy = "stopped after {0}: {1}" + AsItWas,
		Early = "stopped before anything was changed: {0}", NoLog = "stopped before anything was changed: the run's log could not be opened ({0})", StopPressed = "Stop was pressed",
		StartExcept = "stopped at the start ({0}) - the profile is back except {1}" + OnceFree, BackExcept = "the profile is back except {0}" + OnceFree,
		NoFinalSave = "every tool finished; the final save was not made: {0}",
		NotBack = "the profile could NOT be put back ({0}) - press \"Put the profile back\" once Mod Organizer can close",
		PutBack = "put back after an interrupted run - the profile is as it was, with the outputs that finished on",
		PutBackExcept = "put back except {0} - press \"Put the profile back\" again once the files are free",
		UndoHalf = "the undo stopped half way ({0}) - undo this run again once that is free",
		Undone = "undone - the outputs and the mod and plugin lists are as they were before this run (mods ticked, unticked or installed since stay as they are; this run's outputs are in its backup, under \"undone\")";

	// why a put-back or an undo that was asked for did not happen
	public const string StillGoing = "that run is still going", OtherGoing = "a run or another put-back is going - try again when it is done", AnyGoing = "a run or a put-back is going - try again when it is done",
		StartOwed = "Windows has not answered a start of Mod Organizer that run asked it for at {0} - it could still come up, so the profile is not written now; put it back after {1}",
		SetupUnread = "the setup does not read: {0}", NotPutBack = "could not put the profile back: {0}", NothingUndone = "nothing was undone: {0}",
		UndoneAlready = "this run was undone already", UndoUnfinished = "this run did not finish - put the profile back first", UndoNothing = "this run built nothing to undo",
		UndoNotLast = "only the last run can be undone - a later run of \"{0}\" changed the same profile or outputs",
		UndoNoLists = "this run's copy of the mod and plugin lists is gone", UndoNoBackup = "this run's backup is gone",
		UndoLeft = "the run could not be undone whole: {0} - nothing was changed",
		UndoLeftHalf = "the run could not be undone whole: {0} - it stopped half way, and nothing new starts until it is undone again: what moved is on record, its files are in the run's backup";

	// what may stand behind one of those: {0} is the verdict so far
	public const string CarryOn = "{0}; carry on from {1}", LostFolders = "{0} - what stood in {1} before the run was no longer in the backup",
		LostOne = "{0} - except {1}: the old output was no longer in the backup, so it is switched off",
		LostMany = "{0} - except {1}: the old output was no longer in the backup, so they are switched off", Damaged = "{0}. But {1}",
		Owed = "{0}. This setup's command(s) before the run had run, and the one(s) after it had not when the run was cut off: {1} - to be run by hand where they give back what the first took";

	public static readonly IReadOnlyList<string> Tails = [Owed, Damaged, CarryOn, LostFolders, LostOne, LostMany];

	public static readonly IReadOnlyList<string> Forms = [One, Many, AtStart, AtStartWhy, AtWhy, At, AfterWhy, After, NoLog, Early, StopPressed, StartExcept, BackExcept, NoFinalSave, NotBack,
		PutBack, PutBackExcept, UndoHalf, Undone, StillGoing, OtherGoing, AnyGoing, StartOwed, SetupUnread, NotPutBack, NothingUndone, UndoneAlready, UndoUnfinished, UndoNothing, UndoNotLast,
		UndoNoLists, UndoNoBackup, UndoLeft, UndoLeftHalf];

	public static string Finished(int a_steps, TimeSpan a_took) => a_steps == 1 ? Reasons.Of(One, RunSummary.Span(a_took)) : Reasons.Of(Many, a_steps, RunSummary.Span(a_took));

	// a_at: the step that failed or was stopped; a_after: the last one that finished, when it ended between two; neither: at the start
	public static string Stopped(string? a_at, string? a_after, string? a_why) => (a_at, a_after, string.IsNullOrEmpty(a_why) ? null : a_why) switch {
		({ } at, _, { } why) => Reasons.Of(AtWhy, at, why),
		({ } at, _, null) => Reasons.Of(At, at),
		(null, { } after, { } why) => Reasons.Of(AfterWhy, after, why),
		(null, { } after, null) => Reasons.Of(After, after),
		(null, null, { } why) => Reasons.Of(AtStartWhy, why),
		_ => AtStart,
	};

	// a_verdict as a_say has it, a time in it as a_span writes one; one made from no form stays whole as it is
	public static string In(Func<FormattableString, string> a_say, Func<TimeSpan, string> a_span, string a_verdict) => Said(a_say, a_span, a_verdict) ?? a_verdict;

	static string? Said(Func<FormattableString, string> a_say, Func<TimeSpan, string> a_span, string a_verdict)
	{
		string Say(string a_form, params object[] a_values) => a_say(System.Runtime.CompilerServices.FormattableStringFactory.Create(a_form, a_values));
		foreach (var tail in Tails) {
			if (TextForm.Of(a_verdict, [tail]) is { } t && Said(a_say, a_span, t.Values[0]) is { } head) {
				return Say(tail, head, tail == Damaged ? Reasons.In(a_say, t.Values[1]) : t.Values[1]);
			}
		}
		// (what a finished run says of its last save stands behind it, as it was found)
		if (a_verdict.StartsWith("finished: ", StringComparison.Ordinal) && a_verdict.IndexOf(" - ", StringComparison.Ordinal) is > 0 and var at && Said(a_say, a_span, a_verdict[..at]) is { } first) {
			return first + a_verdict[at..];
		}
		return TextForm.Of(a_verdict, Forms) is not { } f ? null : f.Form switch {
			One => Say(One, Time(f.Values[0], a_span)),
			Many => Say(Many, f.Values[0], Time(f.Values[1], a_span)),
			Early when f.Values[0] == StopPressed => Say(Early, Say(StopPressed)),
			// (what stands behind these can be one of the program's own reasons: said in the same language)
			Early or AtStartWhy or SetupUnread or NotPutBack or NothingUndone or UndoLeft or UndoLeftHalf => Say(f.Form, Reasons.In(a_say, f.Values[0])),
			_ => Say(f.Form, [.. f.Values.Select(v => Reasons.In(a_say, v))]),
		};
	}

	// "1 h 05 min", "45 min" or "less than a minute" as a_span writes that time; anything else as it stands
	static string Time(string a_text, Func<TimeSpan, string> a_span) =>
		a_text == UnderAMinute ? a_span(TimeSpan.FromSeconds(30)) :
		Regex.Match(a_text, @"^(?:(\d+) h )?(\d+) min$") is { Success: true } m && int.TryParse(m.Groups[2].Value, InvariantCulture, out var minutes) &&
		(int.TryParse(m.Groups[1].Value, InvariantCulture, out var hours) || !m.Groups[1].Success) ? a_span(new TimeSpan(hours, minutes, 0)) : a_text;
}
