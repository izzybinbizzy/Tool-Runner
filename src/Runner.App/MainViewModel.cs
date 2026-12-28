// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Text.Json.Nodes;

namespace ToolRunner.App;

public sealed partial class StepRow : Observable
{
	public required string Key { get; init; }
	public required string Name { get; init; }
	// as the list writes it: a "+" never stands alone on a second line
	public string Shown => Name.Replace("+", WindowWords.Joiner + "+", StringComparison.Ordinal);
	public required string About { get; init; }
	public bool On { get; set { if (Set(ref field, value)) OnPropertyChanged(nameof(Status)); } }
	public StepState? State { get; set { if (Set(ref field, value)) { OnPropertyChanged(nameof(Glyph)); OnPropertyChanged(nameof(Status)); RowChanged(); } } }
	public string Usual { get; set { if (Set(ref field, value)) { OnPropertyChanged(nameof(Status)); RowChanged(); } } } = "";
	public string Elapsed { get; set { if (Set(ref field, value)) { OnPropertyChanged(nameof(Status)); RowChanged(); } } } = "";
	public bool IsCurrent { get; set => Set(ref field, value); }
	public string Note { get; set { if (Set(ref field, value)) OnPropertyChanged(nameof(Status)); } } = "";
	public int Number { get; set => Set(ref field, value); }
	// ticked, but left out of every run: the setup is set to a new game and this is a save step
	public bool LeftOut { get; set { if (Set(ref field, value)) OnPropertyChanged(nameof(Status)); } }
	// ticked and not run: the output its tool made before is used (the setup's "useOld", for a step that makes one)
	public bool UsesOld { get; set { if (Set(ref field, value)) OnPropertyChanged(nameof(Status)); } }
	// hidden by the player: left out of every run, listed only while "Show hidden steps" is ticked
	public bool Hidden { get; set { if (Set(ref field, value)) { OnPropertyChanged(nameof(Status)); OnPropertyChanged(nameof(Listed)); } } }
	public bool ShowHidden { get; set { if (Set(ref field, value)) OnPropertyChanged(nameof(Listed)); } }
	public bool Listed => !Hidden || ShowHidden;
	// what the step is missing to run on its own ("" = nothing): DevBench for the steps in the game
	public string Needs { get; set { if (Set(ref field, value)) OnPropertyChanged(nameof(Status)); } } = "";
	// its last run in one line: when, how it ended, and whether its output is still current ("" = it never ran)
	public string LastRun { get; set { if (Set(ref field, value)) OnPropertyChanged(nameof(Tip)); } } = "";
	public string LastKind { get; set { if (Set(ref field, value)) RowChanged(); } } = "";
	// the row's right side: how long the step took or usually takes, and one mark - how it stands in the run, else that its last
	// output is out of date or its last run failed (in words in the row's tip)
	public string Time => Elapsed != "" ? Elapsed : Usual;
	public string TimeKind => State == StepState.Running ? "accent" : "muted";
	public string Mark => Glyph != "" ? Glyph : LastKind switch { "warn" => Theme.Glyph("IssueNote"), "bad" => Theme.Glyph("Failed"), _ => "" };
	public string MarkKind => State switch {
		StepState.Running => "accent",
		StepState.Done => "good",
		StepState.Failed => "bad",
		StepState.Stopped => "warn",
		StepState.Skipped => "muted",
		_ => LastKind,
	};
	public string Tip => LastRun == "" ? About : About + "\n\n" + LastRun;
	public string MenuName => WindowWords.Format("Menu of {0}", Name);

	void RowChanged()
	{
		OnPropertyChanged(nameof(Time));
		OnPropertyChanged(nameof(TimeKind));
		OnPropertyChanged(nameof(Mark));
		OnPropertyChanged(nameof(MarkKind));
	}
	public bool Runs => On && !LeftOut && !UsesOld && !Hidden;
	// while a step is dragged over this row: the line that shows where it would land (above or below it)
	public bool DropAbove { get; set => Set(ref field, value); }
	public bool DropBelow { get; set => Set(ref field, value); }

	// the row in words for a screen reader (the glyph and its color say it to the eye)
	public string Status => A11y.StepStatus(On, LeftOut, State, Elapsed, Usual, Note, UsesOld, Needs, Hidden);
	// what a screen reader calls the row's tick
	public string TickName => WindowWords.Format("Run {0}", Name);

	public string Glyph => State switch {
		StepState.Running => Theme.Glyph("Running"),
		StepState.Done => Theme.Glyph("Done"),
		StepState.Failed => Theme.Glyph("Failed"),
		StepState.Stopped => Theme.Glyph("Stopped"),
		StepState.Skipped => Theme.Glyph("Skipped"),
		_ => "",
	};

	// a new theme: the glyph and the state's color are read again
	public void Repaint()
	{
		OnPropertyChanged(nameof(State));
		OnPropertyChanged(nameof(Glyph));
		OnPropertyChanged(nameof(LastKind));
		RowChanged();
	}
}

// a list row is read out by its words, never by its type's name or a file path (screen readers use the item's text)
public sealed record SetupItem(string Name, string File)
{
	public override string ToString() => Name;
}

public sealed record HistoryRow(string When, string Setup, string Took, string Verdict, bool Ok, string Folder)
{
	public string Kind => Ok ? "good" : "warn";

	public override string ToString() => $"{When}, {Setup}, {(Took == "-" ? "" : Took + ", ")}{Verdict}";
}

// Work the window carries itself (a put-back, an undo, a tool opened to learn its settings, old backups being removed). A run is
// the engine's and is stopped cleanly when the window closes; this would be cut off half way. While any is in hand the window
// says so and stays, and closes by itself afterwards when closing was asked for.
public sealed class WorkInHand
{
	readonly List<string> _now = [];

	// what is in hand, the newest first to be named ("" = nothing)
	public string Now => _now.Count == 0 ? "" : _now[^1];
	public event Action? Changed;
	// the last of it has ended
	public event Action? Freed;

	// in hand until what this returns is let go (once: a second letting-go changes nothing)
	public IDisposable Begin(string a_what)
	{
		_now.Add(a_what);
		Changed?.Invoke();
		return new Hand(() => {
			_now.Remove(a_what);
			Changed?.Invoke();
			if (_now.Count == 0) {
				Freed?.Invoke();
			}
		});
	}

	sealed class Hand(Action a_done) : IDisposable
	{
		bool _over;

		public void Dispose()
		{
			if (!_over) {
				_over = true;
				a_done();
			}
		}
	}
}

// The dashboard's state. The window reads the run's record off disk once a second; nothing here runs a tool.
public sealed partial class MainViewModel : Observable
{
	public ObservableCollection<SetupItem> Setups { get; } = [];
	public ObservableCollection<StepRow> Steps { get; } = [];
	public ObservableCollection<HistoryRow> History { get; } = [];
	public ObservableCollection<string> Issues { get; } = [];

	public SetupItem? SelectedSetup {
		get;
		set {
			var was = field?.File;
			if (!Set(ref field, value)) {
				return;
			}
			if (!string.Equals(was, value?.File, StringComparison.OrdinalIgnoreCase)) {
				// the run shown belongs to the setup left: the next look takes this one's last run (a run that goes stays shown)
				if (!IsRunning) {
					_run = null;
				}
				// (nor are the last check's findings and what was last said about it)
				if (was != null) {
					Issues.Clear();
					Say("");
				}
			}
			LoadSteps();
			WantsLook?.Invoke();
		}
	}
	public StepRow? SelectedStep { get; set { if (Set(ref field, value)) { ShowLastCard(); OnPropertyChanged(nameof(UseOldLabel)); OnPropertyChanged(nameof(HideLabel)); OnPropertyChanged(nameof(CanDelete)); MovesChanged(); } } }

	public string HideLabel => WindowWords.Word(SelectedStep?.Hidden == true ? "Sho_w this step again" : "_Hide this step");
	public bool CanDelete => !IsRunning && SelectedStep is { } r && Setup.CanDelete(r.Key);
	// the step list shows hidden steps (greyed) too; kept for the window, not the setup
	public bool ShowHiddenSteps {
		get;
		set {
			if (Set(ref field, value)) {
				UiState.Set("steps.showHidden", value ? 1 : 0);
				foreach (var s in Steps) {
					s.ShowHidden = value;
				}
				DropUnlistedSelection();
				MovesChanged();
			}
		}
	} = UiState.Number("steps.showHidden") == 1;

	// the window's file could not be read at the start and was read later: what it kept is taken (a tick of the player's made
	// since then is what the file holds by now - UiState keeps what was set over what it recovers)
	public void TakeRecovered() => ShowHiddenSteps = UiState.Number("steps.showHidden") == 1;
	public string ShowHiddenLabel => WindowWords.Format("Show h_idden steps ({0})", Steps.Count(s => s.Hidden));

	// a row the list no longer shows is not left selected: a key or a menu entry would act on a step nobody sees
	void DropUnlistedSelection()
	{
		if (SelectedStep is { Listed: false }) {
			SelectedStep = null;
		}
	}

	// Move up / Move down only when the selected step can go that way: a button that does nothing when pressed is greyed
	public bool CanMoveUp => !IsRunning && SelectedStep is { } r && ListedNextTo(r, -1) >= 0;
	public bool CanMoveDown => !IsRunning && SelectedStep is { } r && ListedNextTo(r, +1) >= 0;

	// the place of the nearest row the list shows above (-1) or below (+1) a row, so a move never lands unseen beside a hidden
	// step; -1: none that way
	public int ListedNextTo(StepRow a_row, int a_way)
	{
		var i = Steps.IndexOf(a_row);
		if (i < 0) {
			return -1;
		}
		for (i += a_way; i >= 0 && i < Steps.Count; i += a_way) {
			if (Steps[i].Listed) {
				return i;
			}
		}
		return -1;
	}

	void MovesChanged()
	{
		OnPropertyChanged(nameof(CanMoveUp));
		OnPropertyChanged(nameof(CanUseOld));
		OnPropertyChanged(nameof(CanMoveDown));
		OnPropertyChanged(nameof(CanDelete));
	}

	// the button under the steps and the right-click entry: what pressing it does for the selected step
	public bool CanUseOld => !IsRunning && SelectedStep != null;
	public string UseOldLabel => WindowWords.Word(SelectedStep?.UsesOld == true ? "Build it a_gain" : "Use o_ld output");
	public bool Mo2Open { get; set { if (Set(ref field, value)) Mo2Shown(); } }
	// its light: a run closes Mod Organizer, and needs Vortex open
	public bool Mo2Warns => Mo2Open != Vortex.Spoken;

	void Mo2Shown()
	{
		OnPropertyChanged(nameof(Mo2Text));
		OnPropertyChanged(nameof(Mo2Warns));
	}
	public bool GameRunning { get; set { if (Set(ref field, value)) OnPropertyChanged(nameof(GameText)); } }
	public string Mo2Text => WindowWords.Word(Mo2Open ? "Mod Organizer open" : "Mod Organizer closed");
	public string GameText => WindowWords.Word(GameRunning ? "Skyrim running" : "Skyrim not running");
	public bool IsRunning { get; set { if (Set(ref field, value)) { OnPropertyChanged(nameof(ShowProgress)); OnPropertyChanged(nameof(ProgressBusy)); OnPropertyChanged(nameof(CanStart)); OnPropertyChanged(nameof(CanRun)); OnPropertyChanged(nameof(LastCardText)); OnPropertyChanged(nameof(WindowTitle)); MovesChanged(); RingChanged(); } } }
	// START needs a setup that reads and no run going
	public bool CanStart => !IsRunning && Setup != null && Steps.Count > 0;
	// ... and a press of START would run something
	public bool CanRun => CanStart && Steps.Any(s => s.Runs);
	// no moving bar while the run waits for the player: nothing is working then
	public bool ShowProgress => IsRunning && Waiting == "";
	// the bar that moves by itself ("working, its share not known") only while it shows: a hidden one still animates, and keeps an
	// idle window drawing sixty times a second. Not while the window is minimized or in the tray (nobody sees it), and not at all
	// when Windows' own "show animations" switch is off
	public bool ProgressBusy => ShowProgress && !ProgressKnown && !WindowAway && Drawing.Motion;

	// the window is minimized or hidden (set by the window itself)
	public bool WindowAway { get; set { if (Set(ref field, value)) OnPropertyChanged(nameof(ProgressBusy)); } }
	// the main window itself is minimized or hidden (the compact view shows no plan)
	public bool MainAway { get; set { if (Set(ref field, value)) PlanSeenChanged(); } }

	// Windows' "show animations" switch changed (the window hears it)
	public void MotionChanged() => OnPropertyChanged(nameof(ProgressBusy));
	public string NowTitle { get; set { if (Set(ref field, value)) { OnPropertyChanged(nameof(WindowTitle)); OnPropertyChanged(nameof(HeadTitle)); } } } = WindowWords.Word("Ready");
	// the card's big line: what runs now, or how the last run ended ("Finished in 1 h 41 min")
	public string HeadTitle => Kept(Summary?.Title ?? NowTitle);
	// the blanks inside "1 h 27 min" and "3.6 GB", in the units of every shipped language: a line never breaks a time or a size in two
	// (Japanese and Chinese write on without a blank: a letter after their unit is the next word)
	public static string KeptWhole(string a_text) => Kept(a_text);
	static string Kept(string a_text) => UnitGap().Replace(TimeGap().Replace(a_text, "\u00A0"), WindowWords.Joiner.ToString());
	// (between the two letters of a Japanese or Chinese unit: a line may break after any of theirs)
	[System.Text.RegularExpressions.GeneratedRegex(@"(?<=\d\u00A0時)(?=間)|(?<=\d\u00A0小)(?=时)|(?<=\d\u00A0分)(?=钟)")]
	private static partial System.Text.RegularExpressions.Regex UnitGap();
	[System.Text.RegularExpressions.GeneratedRegex(@"(?<=\d) (?=(?:h|min|s|GB|MB|godz\.|sa|dk|sn|ч|мин|с|год|хв)(?![\p{L}\p{Nd}])|時間|分|秒|小时|分钟)|(?<=\d (?:h|min|s|GB|MB|godz\.|sa|dk|sn|ч|мин|с|год|хв|時間|分|秒|小时|分钟)) (?=\d)")]
	private static partial System.Text.RegularExpressions.Regex TimeGap();
	// the engine's own sentence under it: left out after a run that finished (the summary says it all), kept when it names what stopped a run
	public string VerdictLine => Summary != null && VerdictKind == "good" ? "" : Verdict;
	public string NowActivity { get; set => Set(ref field, value); } = "";
	public double Progress { get; set { if (Set(ref field, value)) OnPropertyChanged(nameof(WindowTitle)); } }
	public bool ProgressKnown { get; set { if (Set(ref field, value)) { OnPropertyChanged(nameof(ProgressBusy)); OnPropertyChanged(nameof(WindowTitle)); } } }
	// the title bar and the taskbar button say what runs (read out on Alt+Tab, seen with the window behind the game)
	public string WindowTitle => !IsRunning ? Brand.Name :
		Waiting != "" ? $"{WaitingTitle} - {Brand.Name}" :
		$"{NowTitle}{(ProgressKnown ? $" {Progress * 100:0}%" : "")}{(FinishAt == "" ? "" : ", " + FinishAt)} - {Brand.Name}";

	// What the run waits on the player for is either a guided part in the game (they do it, then press Done) or something
	// only they can end outside it - their own Mod Organizer left open - which the run notices by itself: no Done to press
	public bool WaitingInGame { get; set { if (Set(ref field, value)) { OnPropertyChanged(nameof(WaitingOutside)); OnPropertyChanged(nameof(WaitingTitle)); OnPropertyChanged(nameof(WindowTitle)); } } } = true;
	public bool WaitingOutside => !WaitingInGame;
	public string WaitingTitle => WindowWords.Word(WaitingInGame ? "To do in the game" : "The run waits");

	// a new theme: every color a converter picked is picked again from the new one
	public void Repaint()
	{
		OnPropertyChanged(nameof(MessageKind));
		OnPropertyChanged(nameof(VerdictKind));
		RingChanged();
		_ = LoadPlan();
		OnPropertyChanged(nameof(Mo2Open));
		OnPropertyChanged(nameof(Mo2Warns));
		OnPropertyChanged(nameof(GameRunning));
		OnPropertyChanged(nameof(CloseKind));
		Guide = [.. Guide];
		Plan = [.. Plan];
		// (their words too: the off-screen pictures draw the window again in another language without a restart)
		OnPropertyChanged(nameof(Mo2Text));
		OnPropertyChanged(nameof(GameText));
		foreach (var s in Steps) {
			s.Repaint();
		}
	}
	// the whole run's share done (steps finished + the running step's part), for the taskbar button
	public double RunProgress { get; set { if (Set(ref field, value)) RingChanged(); } }

	// ---- the ring and the line beside it: the whole run in one look. A run going: its share done and the time left; ended: what it
	// took, in its verdict's color; none: how long the steps switched on usually take
	bool Ended => !IsRunning && Clock != "";
	public double RingValue => IsRunning || Ended ? RunProgress : 0;
	public string RingKind => Ended ? VerdictKind : "";
	public string RingText => IsRunning ? (LeftShort != "" ? LeftShort : Clock) : Ended ? Clock : _estimate > TimeSpan.Zero ? Long(_estimate) : Steps.Count(s => s.Runs).ToString(InvariantCulture);
	public string RingUnder => IsRunning ? WindowWords.Word(LeftShort == "" ? "so far" : LeftAtLeast ? "left, at least" : "left") : Ended ? WindowWords.Word("in all") :
		_estimate > TimeSpan.Zero ? WindowWords.F($"for {Steps.Count(s => s.Runs)} step(s)") : WindowWords.Word("step(s)");
	public string RunLine => IsRunning ? string.Join(" \u00B7 ", new[] { StepOf, LeftShort == "" ? "" : WindowWords.Format("{0} so far", Clock), FinishAt }.Where(t => t != "").Select(Whole)) : "";
	// kept on one line: a time is never broken in two ("1 h / 49 min")
	static string Whole(string a_text) => a_text.Replace(' ', '\u00A0');
	string LeftShort { get; set { if (Set(ref field, value)) RingChanged(); } } = "";
	bool LeftAtLeast { get; set { if (Set(ref field, value)) RingChanged(); } }
	TimeSpan _estimate;

	void RingChanged()
	{
		OnPropertyChanged(nameof(RingValue));
		OnPropertyChanged(nameof(RingKind));
		OnPropertyChanged(nameof(RingText));
		OnPropertyChanged(nameof(RingUnder));
		OnPropertyChanged(nameof(RunLine));
	}

	// ---- the Plan tab: what the next run will do, worked out away from the window's thread and only while that tab shows
	public sealed record PlanCard(string Title, string Text, string Kind = "", string? More = null)
	{
		// (the cards are made after the window's words were put in: the button that opens a card's list says its words itself)
		public string MoreLabel { get; } = WindowWords.Word("Show the list");
	}
	public IReadOnlyList<PlanCard> Plan { get; private set => Set(ref field, value); } = [];
	// the Plan tab is the one picked (the window sets it); it is shown only while the window is seen too
	public bool PlanTabPicked { get; set { if (Set(ref field, value)) PlanSeenChanged(); } }
	public bool PlanShown => PlanTabPicked && !MainAway;
	bool _planWasShown;
	// what the plan shows can have changed while it was not shown (the room on a disk, a tick in Mod Organizer): worked out again
	// each time it comes into view
	void PlanSeenChanged()
	{
		var shown = PlanShown;
		if (shown && !_planWasShown) {
			_ = LoadPlan();
		}
		_planWasShown = shown;
	}
	int _planAsked;

	async Task LoadPlan()
	{
		var asked = ++_planAsked;
		if (Setup is not { } setup) {
			Plan = [];
			return;
		}
		if (App.Headless) {
			Plan = DemoPlan();
			return;
		}
		// a run goes by the plan it started with
		if (!PlanShown || IsRunning) {
			return;
		}
		// (a few ticks in a row are one look)
		await Task.Delay(250);
		// (another tab picked or a run begun meanwhile: it is asked for again when the tab shows or the run ends)
		if (asked != _planAsked || !PlanShown || IsRunning) {
			return;
		}
		var asItIs = setup.Clone();
		IReadOnlyList<PlanCard> cards;
		// with no step that runs (every one off or hidden) a start is refused before anything, its commands included: the plan
		// says only that
		if (asItIs.EnabledSteps.Count == 0) {
			Plan = NoPlan();
			return;
		}
		try {
			cards = await Task.Run(() => PlanOf(RunPreview.Build(asItIs, Mo2Instance.Load(asItIs.Mo2Exe, asItIs.Mo2Instance), [.. asItIs.EnabledSteps])));
		} catch (Exception e) {
			// (whatever stopped it is said: this work is watched by nobody else)
			cards = [new(WindowWords.Word("PLAN"), WindowWords.Format("What the next run will do could not be worked out: {0}", WindowWords.Reason(e.Message)), "warn")];
		}
		if (asked == _planAsked && !IsRunning) {
			Plan = cards;
		}
	}

	public static List<PlanCard> PlanOf(RunPreview a_p)
	{
		var cards = new List<PlanCard>();
		if (a_p.OffForTheRun.Count > 0) {
			cards.Add(new(WindowWords.Word("SWITCHED OFF FOR THE RUN"), WindowWords.F($"{a_p.OffForTheRun.Count} mod(s). A remade output is back on as soon as its tool is done, the rest when the run ends."),
				More: string.Join("\n", a_p.OffForTheRun.Select(o => o.Mod))));
		}
		cards.Add(new(WindowWords.Word("STARTS THE GAME"), a_p.StartsTheGame.Count > 0 ? string.Join(", ", a_p.StartsTheGame) : WindowWords.Word("Not in this run.")));
		if (a_p.Forecast is { } room) {
			var disks = room.Disks.Where(d => d.Needs > 0).ToList();
			var short_ = disks.Any(d => d.Free is { } free && free < d.Needs);
			cards.Add(new(WindowWords.Word("DISK"), disks.Count == 0 ? WindowWords.Word("Not known yet: nothing was built here before.") :
				string.Join("\n", disks.Select(d => Kept(d.Free is { } free ? WindowWords.F($"About {DiskForecast.Size(d.Needs)} needed on {d.Shown}, {DiskForecast.Size(free)} free.") : WindowWords.F($"About {DiskForecast.Size(d.Needs)} needed on {d.Shown}.")))),
				short_ ? "bad" : ""));
		}
		if (a_p.ClosesMo2) {
			cards.Add(new(WindowWords.Word("MOD ORGANIZER"), WindowWords.Word("It is open: the run closes it, and opens it again for each tool.")));
		}
		if (a_p.UsesOld.Count > 0) {
			cards.Add(new(WindowWords.Word("OLD OUTPUT USED"), string.Join(", ", a_p.UsesOld.Select(u => u.Name)), "warn"));
		}
		if (a_p.ReplacedForGood.Count > 0) {
			cards.Add(new(WindowWords.Word("KEPT OFF AFTER THE RUN"), string.Join(", ", a_p.ReplacedForGood.Concat(a_p.LeftOffWithThem.Select(m => m.Mod)))));
		}
		if (a_p.CommandsBefore.Count + a_p.CommandsAfter.Count > 0) {
			cards.Add(new(WindowWords.Word("COMMANDS"), WindowWords.F($"{a_p.CommandsBefore.Count + a_p.CommandsAfter.Count} command(s) of this setup run on this PC."), "warn",
				string.Join("\n", a_p.CommandsBefore.Concat(a_p.CommandsAfter))));
		}
		return cards;
	}

	List<PlanCard> NoPlan() => [new(WindowWords.Word("PLAN"), NothingRuns(), "warn")];

	// the off-screen pictures' plan, of the listed steps as a run's is. a_full: with all that a plan can say
	List<PlanCard> DemoPlan(bool a_full = false)
	{
		if (Steps.Count == 0) {
			return [];
		}
		var on = Steps.Where(s => s.On && !s.Hidden && !s.LeftOut && !s.UsesOld).Select(s => (s.Name, Game: s.Key is "shaders" or "cleansave" or "playsave")).ToList();
		if (on.Count == 0) {
			return NoPlan();
		}
		var p = new RunPreview { ClosesMo2 = a_full, Forecast = new() };
		p.OffForTheRun.AddRange(on.Where(s => !s.Game).Select(s => (s.Name + " Output", "")));
		p.StartsTheGame.AddRange(on.Where(s => s.Game).Select(s => s.Name));
		var disk = new DiskForecast.Disk { Key = "D:", Shown = "D:", Free = (a_full ? 12L : 212L) << 30 };
		disk.Parts.Add(new("", "", 60L << 30, true));
		p.Forecast.Disks.Add(disk);
		if (a_full) {
			p.UsesOld.Add(new("texgen", StepCatalog.Name("texgen"), "TexGen Output", true, true, null, true, null, [], [], null));
			p.ReplacedForGood.AddRange(["Old terrain LOD", "Old grass LOD"]);
			p.CommandsBefore.Add(@"""D:\Tools\before the run.cmd""");
			p.CommandsAfter.Add(@"""D:\Tools\after the run.cmd""");
		}
		return PlanOf(p);
	}

	public void DemoFullPlan() => Plan = DemoPlan(true);
	// what the taskbar draws: the share done, at least a visible piece while it waits, all of it when it is red
	public double TaskbarValue { get; set => Set(ref field, value); }
	public System.Windows.Shell.TaskbarItemProgressState TaskbarState { get; set => Set(ref field, value); }
	public string Clock { get; set { if (Set(ref field, value)) RingChanged(); } } = "";
	public string Left { get; set => Set(ref field, value); } = "";
	// when the run should be done, by the steps' usual times ("done about 21:40"; "" when not known): beside the clock, in the
	// title the taskbar button shows, and in the notification-area icon's tip
	public string FinishAt { get; set { if (Set(ref field, value)) { OnPropertyChanged(nameof(WindowTitle)); OnPropertyChanged(nameof(RunLine)); } } } = "";

	// the clock time in the player's own way of writing it (24 hours or AM / PM)
	public static string DoneAbout(DateTime a_at) => WindowWords.Format("done about {0}", a_at.ToString("t", System.Globalization.CultureInfo.CurrentCulture));
	public string Verdict { get; set { if (Set(ref field, value)) OnPropertyChanged(nameof(VerdictLine)); } } = "";
	public string VerdictKind { get; set { if (Set(ref field, value)) { OnPropertyChanged(nameof(VerdictLine)); RingChanged(); } } } = "";
	public string Waiting { get; set { if (Set(ref field, value)) { OnPropertyChanged(nameof(ShowProgress)); OnPropertyChanged(nameof(ProgressBusy)); OnPropertyChanged(nameof(WindowTitle)); } } } = "";
	public string Interrupted { get; set => Set(ref field, value); } = "";
	public string Message { get; set => Set(ref field, value); } = "";
	public string MessageKind { get; set => Set(ref field, value); } = "";
	public string EstimateText { get; set => Set(ref field, value); } = "";
	public bool StopAfterAsked { get; set => Set(ref field, value); }
	// the LOG box shows the detailed log (every line) when ticked, else the simple step-by-step one
	public bool DetailedLog { get; set { if (Set(ref field, value)) { TailLog(true); } } }
	// the step the setup's last run stopped at ("" = nothing to run again): the "Run again from ..." button
	public string RetryFrom { get; set { if (Set(ref field, value)) OnPropertyChanged(nameof(RetryText)); } } = "";
	public string RetryText => RetryFrom == "" ? "" : WindowWords.Format("Run _again from {0}", StepCatalog.Name(RetryFrom));
	// the step the last run stopped at, as its record says; offered only while the setup would run it (a step hidden, switched
	// off, set to its old output or left out for a new game since then is refused as a place to start from)
	string _retryAt = "";
	string RetryIfItRuns(string a_step) => a_step != "" && Setup?.EnabledSteps.Any(s => s.Key == a_step) == true ? a_step : "";
	// the picked step's last run and what it did, and the steps out of date (hidden while a run goes - the log
	// is what matters then)
	public string LastCardTitle { get; set => Set(ref field, value); } = "";
	public string LastCardText => IsRunning ? "" : _lastCard;
	string _lastCard = "";
	string _outOfDate = "";
	// it holds why the last runs could not be read
	bool _lastUnread;
	Dictionary<string, string> _lastDetail = [];
	int _lastLoad;

	// the run that ended, summed up under its verdict (null while a run goes, and before the first run of a setup)
	public RunSummary? Summary { get; private set { if (!ReferenceEquals(field, value)) { field = value; OnPropertyChanged(); OnPropertyChanged(nameof(SummaryRows)); OnPropertyChanged(nameof(HasSummary)); OnPropertyChanged(nameof(HeadTitle)); OnPropertyChanged(nameof(VerdictLine)); } } }
	public IReadOnlyList<RunSummary.Row> SummaryRows => Summary?.Rows.Select(r => r with { Text = Kept(r.Text) }).ToList() ?? [];
	public bool HasSummary => Summary != null;
	// the header drops what it can spare in a narrow window (set by the window as it is sized)
	public bool Roomy { get; set => Set(ref field, value); } = true;
	// the stage holds few letters a line (a small window, large text): no ring, and what the run did in one column
	public bool Tight { get; set => Set(ref field, value); }
	Journal? _summaryOf;
	// "step 6 of 13" beside the clock while a run goes
	public string StepOf { get; set { if (Set(ref field, value)) OnPropertyChanged(nameof(RunLine)); } } = "";

	// The first start, step by step (shown until a setup has run once): what to press next, and what each press does. A
	// new modder follows it without the readme; anyone else sees it once
	// Kind colors the mark (done / next / later); only the step that comes next shows its text, and stands out
	public sealed record GuideRow(string Mark, string Title, string Text, string Kind)
	{
		public bool Next => Kind == "";
		public string TitleKind => Next ? "" : "muted";

		// (read out by a screen reader as it stands on the screen: only the next step's text shows)
		public override string ToString() => Kind == "good" ? $"{Title}, {WindowWords.Word("done")}" : $"{Mark}. {Title}{(Next ? ". " + Text : "")}";
	}

	public IReadOnlyList<GuideRow> Guide { get; private set { field = value; OnPropertyChanged(); OnPropertyChanged(nameof(HasGuide)); } } = [];
	public bool HasGuide => Guide.Count > 0;
	bool _checkedClean, _dried, _everRan;

	public static List<GuideRow> FirstSteps(bool a_hasSetup, bool a_checked, bool a_dried)
	{
		var next = !a_hasSetup ? 0 : !a_checked ? 1 : !a_dried ? 2 : 3;
		(string Title, string Text)[] steps = [
			(WindowWords.Word("Make a setup"), WindowWords.Word("Press New setup and pick the mod manager and the profile to play. Its steps are found from the mod manager's list of tools, and Find the tools names any tool that is missing.")),
			(WindowWords.Word("Check it"), WindowWords.Word("Press Check (F5). Every tool and setting is looked at, and whatever would stop a run is named with what to do about it.")),
			(WindowWords.Word("Try a dry run"), WindowWords.Word("Press Dry run to see what a run would switch off, what it would build and the room it needs on disk. Nothing is started and nothing is changed.")),
			(WindowWords.Word("Start"), WindowWords.Word("Press START. Before a setup's first run it lists the tools, each to set up once (Tools, on the left, any time later). The rest needs nobody at the PC: the tools run in order, each output is switched on as it is built, and the profile is put back when the run ends - after a Stop or a failure too.")),
		];
		return steps.Select((s, i) => new GuideRow(i < next ? Theme.Glyph("Done") : (i + 1).ToString(InvariantCulture), s.Title, s.Text, i < next ? "good" : i == next ? "" : "muted")).ToList();
	}

	void ShowGuide()
	{
		IReadOnlyList<GuideRow> now = Setups.Count > 0 && (_everRan || IsRunning) ? [] : FirstSteps(Setup != null, _checkedClean, _dried);
		// a look every second or three: the card is laid out again only when a step of it changed
		if (!now.SequenceEqual(Guide)) {
			Guide = now;
		}
	}

	// the window's own work (WorkInHand): while any is in hand the window says so and stays open
	readonly WorkInHand _work = new();
	public string InHand => _work.Now;
	public event Action? Freed { add => _work.Freed += value; remove => _work.Freed -= value; }

	public IDisposable Working(string a_what) => _work.Begin(a_what);

	// the status bar's plain answer to "may I close this now?"
	public string CloseText { get; set => Set(ref field, value); } = WindowWords.Word("Safe to close");
	public string CloseKind { get; set => Set(ref field, value); } = "good";

	public static (string Kind, string Text) CloseState(bool a_running, bool a_starting, string a_inHand) =>
		a_inHand != "" ? ("bad", WindowWords.Format("Do not close yet: {0}", a_inHand)) :
		a_running ? ("warn", WindowWords.Word("Closing stops the run")) :
		a_starting ? ("warn", WindowWords.Word("Closing stops the run that is starting")) : ("good", WindowWords.Word("Safe to close"));

	void ShowClose() => (CloseKind, CloseText) = CloseState(IsRunning, Starting, InHand);

	public Cmd DryRunCommand => field ??= new(() => _ = StartWith(null, null, null, true));
	public Cmd StartCommand => field ??= new(Start);
	public Cmd StopAfterCommand => field ??= new(StopAfter);
	public Cmd StopNowCommand => field ??= new(StopNow);
	public Cmd ContinueCommand => field ??= new(Continue);
	public Cmd RestoreCommand => field ??= new(() => _ = RunRestore());
	public Cmd CheckCommand => field ??= new(() => _ = RunCheck());
	public Cmd RetryCommand => field ??= new(() => _ = RunRetry());

	Task RunRestore() => Restore();
	Task RunCheck() => Check();

	public Setup? Setup { get; private set { field = value; if (value != null) { WindowWords.Speak(value.Mo2Exe); Mo2Shown(); } ++_setupEdits; OnPropertyChanged(nameof(CanStart)); OnPropertyChanged(nameof(CanRun)); OnPropertyChanged(nameof(NewGame)); } }
	// Counts every change to the setup shown: another one picked or read again, and each change saved into it (a step
	// switched, moved, set to use its old output, its settings). What a check found for the setup as it was before the
	// change is not shown as the findings of the setup as it is now
	int _setupEdits;
	public event Action<string, string>? Alert;
	// something was just set going from here: the window looks at once and then at its lively pace
	public event Action? WantsLook;
	// new log text (and true when the box must be emptied first: another run's log)
	public event Action<string, bool>? LogChanged;

	Journal? _run;
	RunState? _lastState;
	bool _wasGoing;

	// The run ended, for the notice: it was going at the last look and is over now, its last chores too - only then is its verdict
	// written. A run whose engine died (still "running" on record) is told by the interrupted-run band, not here
	public static bool RunEnded(bool a_wasGoing, bool a_going, RunState a_state) => a_wasGoing && !a_going && a_state != RunState.Running;
	string _lastWaiting = "";
	readonly LogTail _logTail = new();
	Dictionary<string, TimeSpan> _usual = [];

	// the usual step times of the run shown, worked out again for each new run (a run of the same setup brings the times its
	// earlier runs learned), from the records the look already read off the window's thread
	string? _runUsualFor;
	Dictionary<string, TimeSpan> _runUsual = [];

	Dictionary<string, TimeSpan> RunUsual(Journal a_run, List<Journal> a_runs)
	{
		var key = a_run.SetupFile + "\n" + a_run.Id;
		if (!string.Equals(_runUsualFor, key, StringComparison.OrdinalIgnoreCase)) {
			_runUsualFor = key;
			_runUsual = Engine.UsualTimes(a_run.SetupFile, a_runs);
		}
		return _runUsual;
	}

	public MainViewModel()
	{
		_work.Changed += ShowClose;
		// a step moved, or the list made again for another setup: the selected step's place changed
		Steps.CollectionChanged += (_, _) => MovesChanged();
		SetupFiles.FinishRename(AppPaths.Runs);
		LoadSetups();
		Poll();
	}

	public void LoadSetups(string? a_select = null)
	{
		var keep = a_select ?? SelectedSetup?.File;
		// A Setups folder that cannot be made or listed (its disk gone, no permission) shows as no setups, with why: the window
		// still opens and says it - at the first start this runs before there is a window to say anything
		string[] files;
		string? why = null;
		try {
			Directory.CreateDirectory(AppPaths.Setups);
			files = Directory.GetFiles(AppPaths.Setups, "*.json");
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			files = [];
			why = WindowWords.Format("The setups could not be listed: {0}", WindowWords.Reason(e.Message));
		}
		Setups.Clear();
		foreach (var f in files.Where(f => !ToolRunner.Setup.IsStore(f)).Order(StringComparer.OrdinalIgnoreCase)) {
			Setups.Add(new SetupItem(Path.GetFileNameWithoutExtension(f), f));
		}
		SelectedSetup = Setups.FirstOrDefault(s => string.Equals(s.File, keep, StringComparison.OrdinalIgnoreCase)) ?? Setups.FirstOrDefault();
		// (last: a setup that is no longer the one picked takes what was said with it)
		if (why != null) {
			Say(why, "bad");
		}
	}


	// the setup of this Mod Organizer and profile, selected; false when there is none
	public async Task<bool> SelectFor(string a_mo2Exe, string a_base, string a_profile)
	{
		var all = Setups.ToList();
		if (await Task.Run(() => FindFor(all, a_mo2Exe, a_base, a_profile)) is not { } found) {
			return false;
		}
		// (the list may have been read again meanwhile, and a run that began keeps its setup shown)
		if (!IsRunning && Setups.FirstOrDefault(s => Files.SamePath(s.File, found.File)) is { } item) {
			SelectedSetup = item;
		}
		return true;
	}

	// the setup of a Mod Organizer's profile among these (null: none). It reads every setup file and their Mod Organizers: off the
	// window's thread where the window waits on it
	public static SetupItem? FindFor(IEnumerable<SetupItem> a_setups, string a_mo2Exe, string a_base, string a_profile)
	{
		foreach (var item in a_setups) {
			try {
				var s = ToolRunner.Setup.Load(item.File);
				if (string.Equals(s.Profile, a_profile, StringComparison.OrdinalIgnoreCase) && Files.SamePath(s.Mo2Exe, a_mo2Exe) &&
				    Files.SamePath(Mo2Instance.Load(s.Mo2Exe, s.Mo2Instance).BaseDir, a_base)) {
					return item;
				}
			} catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or InvalidDataException or System.Text.Json.JsonException) {
				// a setup that does not read is no match
			}
		}
		return null;
	}

	// the setup the window shows was read (again, or another one): what stands open for one setup can follow
	public event Action? SetupShown;

	public void LoadSteps()
	{
		ReadSteps();
		_ = LoadProfiles();
		SetupShown?.Invoke();
	}

	// what ReadSteps reads off the drive: the setup file (or why it does not read) and the run records
	sealed record StepsRead(Setup? Setup, Exception? Error, List<Journal> Runs);

	static StepsRead ReadOff(string a_file)
	{
		var runs = Engine.Runs();
		try {
			return new StepsRead(Setup.Load(a_file), null, runs);
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidDataException) {
			return new StepsRead(null, e, runs);
		}
	}

	// The steps read again with the drive read off the window's thread (a change seen in Mod Organizer, its Refresh): shown only
	// if that setup is still the one selected and nothing began meanwhile - false when they were not. A setup picked by the
	// player is read at once (LoadSteps): what picks it reads the setup straight after
	// A change the player saved meanwhile (or a save still on its way) makes the read older than the setup shown: shown, it would
	// take that change back out, and the next save would write the old setup over it. Such a read is thrown away and the setup
	// read again once the save is in
	public async Task<bool> LoadStepsOffThread()
	{
		if (SelectedSetup is not { } item) {
			LoadSteps();
			return true;
		}
		while (true) {
			while (Saving) {
				await PendingSetupSave.ContinueWith(_ => { }, TaskScheduler.Default);
			}
			if (!ReferenceEquals(SelectedSetup, item) || Busy) {
				return false;
			}
			var edits = _setupEdits;
			var read = await Task.Run(() => ReadOff(item.File));
			if (!ReferenceEquals(SelectedSetup, item) || Busy) {
				return false;
			}
			if (Saving || edits != _setupEdits) {
				continue;
			}
			ReadSteps(read);
			_ = LoadProfiles();
			SetupShown?.Invoke();
			return true;
		}
	}

	// The header's profile list: the profiles of the shown setup's Mod Organizer, its own profile picked. Picking another shows
	// that profile's setup (the window asks to make one when there is none). Read off the window's thread
	public ObservableCollection<string> Profiles { get; } = [];
	public string? ShownProfile { get; set => Set(ref field, value); }
	// the list is being filled or put back by the program, not picked by the player
	public bool FillingProfiles { get; private set; }

	async Task LoadProfiles()
	{
		var setup = Setup;
		// the list holds this setup's own profile alone until its Mod Organizer is read: the last setup's profiles never stand in
		// it meanwhile, where a pick would be taken against this setup's Mod Organizer
		FillingProfiles = true;
		try {
			Profiles.Clear();
			if (setup is { Profile.Length: > 0 }) {
				Profiles.Add(setup.Profile);
			}
			ShownProfile = setup is { Profile.Length: > 0 } ? setup.Profile : null;
		} finally {
			FillingProfiles = false;
		}
		List<string> list = [];
		if (setup != null && setup.Mo2Exe != "") {
			try {
				list = await Task.Run(() => Mo2Instance.Load(setup.Mo2Exe, setup.Mo2Instance).Profiles().ToList());
			} catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or InvalidDataException) {
				// Mod Organizer does not read: the list holds the setup's own profile only
			}
		}
		// another setup shown meanwhile: its own look fills the list
		if (!ReferenceEquals(Setup, setup)) {
			return;
		}
		if (setup is { Profile.Length: > 0 } && !list.Contains(setup.Profile, StringComparer.OrdinalIgnoreCase)) {
			list.Add(setup.Profile);
		}
		FillingProfiles = true;
		try {
			Profiles.Clear();
			foreach (var p in list) {
				Profiles.Add(p);
			}
			ShownProfile = list.FirstOrDefault(p => string.Equals(p, setup?.Profile, StringComparison.OrdinalIgnoreCase));
		} finally {
			FillingProfiles = false;
		}
	}

	// the list back on the shown setup's own profile (another one was picked and not taken)
	public void ShowSetupProfile()
	{
		FillingProfiles = true;
		try {
			ShownProfile = Profiles.FirstOrDefault(p => string.Equals(p, Setup?.Profile, StringComparison.OrdinalIgnoreCase));
		} finally {
			FillingProfiles = false;
		}
	}

	// why the picked setup's file does not read (null: it does, or none is picked)
	public string? SetupFault { get; private set; }
	public bool SetupDamaged { get; private set; }

	void ReadSteps(StepsRead? a_read = null)
	{
		SetupFault = null;
		Steps.Clear();
		Setup = null;
		_lastDetail = [];
		_outOfDate = "";
		_checkedClean = _dried = false;
		ShowLastCard();
		if (SelectedSetup == null) {
			Estimate();
			ShowGuide();
			return;
		}
		var read = a_read ?? ReadOff(SelectedSetup.File);
		SetupFault = read.Setup == null ? read.Error?.Message ?? "" : null;
		// (a file another program holds is not damaged: there is nothing to bring back, only to try again)
		SetupDamaged = read.Error is System.Text.Json.JsonException or InvalidDataException;
		if (read.Setup == null) {
			// (nothing of the setup shown before stays: its time, its count, its runs, its plan or a plan of it still on the way)
			Estimate();
			LoadHistory(read.Runs);
			_everRan = History.Count > 0;
			ShowGuide();
			Say(WindowWords.Format(SetupDamaged ? "This setup does not read: {0} - open Settings to bring back an earlier copy of it" : "This setup does not read: {0}", WindowWords.Reason(read.Error?.Message ?? "")), "bad");
			return;
		}
		Setup = read.Setup;
		_usual = Engine.UsualTimes(SelectedSetup.File, read.Runs);
		var n = 0;
		foreach (var s in Setup.Steps) {
			var info = StepCatalog.Info(s.Key);
			Steps.Add(new StepRow { Key = s.Key, Name = info.Name, About = WindowWords.Word(info.About), On = s.On, Number = ++n,
				Usual = _usual.TryGetValue(s.Key, out var t) ? Short(t) : "" });
		}
		MarkLeftOut();
		Estimate();
		LoadHistory(read.Runs);
		_everRan = History.Count > 0;
		ShowGuide();
		_ = LoadLastRuns();
		_ = LookForDevBench();
	}

	// The clean save and the final save are carried out by DevBench in the game; without it ticked in the profile each one is done
	// by hand, guided step by step. Their rows say so (the profile's mods are read off the window's thread)
	public static readonly IReadOnlyList<string> DevBenchSteps = ["cleansave", "playsave"];
	public const string NoDevBench = "DevBench is not enabled in this profile: this step is guided by hand.";

	async Task LookForDevBench()
	{
		if (Setup is not { } setup) {
			return;
		}
		bool on;
		try {
			on = await Task.Run(() => DevBench.InProfile(new Profile(Mo2Instance.Load(setup.Mo2Exe, setup.Mo2Instance), setup.Profile, () => false)));
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException) {
			return;
		}
		// another setup shown meanwhile: its own look answers for it
		if (!ReferenceEquals(Setup, setup)) {
			return;
		}
		foreach (var row in Steps.Where(r => DevBenchSteps.Contains(r.Key))) {
			row.Needs = on ? "" : WindowWords.Word(NoDevBench);
		}
	}

	// each step's last run, worked out off the window's thread (old run logs and the profile's mod list are read); a newer load
	// or another setup picked meanwhile wins
	public async Task LoadLastRuns()
	{
		if (Setup is not { } setup) {
			return;
		}
		var load = ++_lastLoad;
		_lastLoaded = DateTime.UtcNow;
		List<(LastRuns.Section Section, string Line, string Text)> got;
		try {
			got = await Task.Run(() => {
				var logs = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
				return LastRuns.Build(setup, Mo2Instance.Load(setup.Mo2Exe, setup.Mo2Instance), Engine.Runs(), AppPaths.Data)
					.Select(s => (s, LastRuns.Line(s, WindowWords.F, Took), string.Join("\n", LastRuns.Detail(s, setup.Profile, LastRuns.LogOf(s, logs), WindowWords.F, Took)))).ToList();
			});
		} catch (Exception e) {
			// a setup whose Mod Organizer does not read (Check says more): the card says so, never an empty "never run"
			if (load == _lastLoad && ReferenceEquals(setup, Setup)) {
				_outOfDate = WindowWords.Format("The last runs could not be worked out: {0}", WindowWords.Reason(e.Message));
				_lastUnread = true;
				ShowLastCard();
			}
			return;
		}
		if (load != _lastLoad || !ReferenceEquals(setup, Setup)) {
			return;
		}
		// a setup that lists a step twice shares one section between both rows (never a duplicate-key throw)
		_lastDetail = got.GroupBy(g => g.Section.Key).ToDictionary(g => g.Key, g => g.First().Text);
		foreach (var row in Steps) {
			var (s, line, _) = got.FirstOrDefault(g => g.Section.Key == row.Key);
			row.LastRun = s?.Latest == null ? "" : line;
			row.LastKind = s == null ? "" : s.OutOfDate ? "warn" : s.Latest?.State is StepState.Failed or StepState.Stopped ? "bad" : s.Current ? "good" : "muted";
		}
		// (gone, or made before an earlier tool built again: nothing the player changed in Mod Organizer, and said as what it is)
		static bool ByTheTools(LastRuns.Section a_s) => a_s.BuiltElsewhere == null && (a_s.OutputGone || a_s.BuiltAgainBefore.Count > 0);
		var stale = got.Where(g => g.Section.OutOfDate && !ByTheTools(g.Section) && Steps.Any(r => r.Key == g.Section.Key && r.Runs)).Select(g => StepCatalog.Name(g.Section.Key)).ToList();
		_lastUnread = false;
		_outOfDate = stale.Count == 0 ? "" :
			WindowWords.F($"Changed in Mod Organizer since they last finished: {string.Join(", ", stale)}. Run them again to bring their output up to date (right-click a step to run only it, or START for every step).");
		var byTools = got.Where(g => ByTheTools(g.Section) && Steps.Any(r => r.Key == g.Section.Key && r.Runs)).Select(g => StepCatalog.Name(g.Section.Key)).ToList();
		if (byTools.Count > 0) {
			_outOfDate += (_outOfDate == "" ? "" : "\n\n") +
				WindowWords.F($"An earlier tool was built again since, or their output is gone: {string.Join(", ", byTools)}. Run them again to bring their output up to date (right-click a step to run only it, or START for every step).");
		}
		// a step that uses its old output is not run again by a START: that it is out of date is said on its own
		var oldStale = got.Where(g => g.Section.OutOfDate && !ByTheTools(g.Section) && Steps.Any(r => r.Key == g.Section.Key && r.UsesOld)).Select(g => StepCatalog.Name(g.Section.Key)).ToList();
		if (oldStale.Count > 0) {
			_outOfDate += (_outOfDate == "" ? "" : "\n\n") +
				WindowWords.F($"Set to use their old output, and the mods changed in Mod Organizer since it was made: {string.Join(", ", oldStale)}. START's preview says what that means for each; \"Build it again\" under the steps has a step built anew.");
		}
		ShowLastCard();
	}

	DateTime _lastLoaded = DateTime.MinValue;

	// the window came back into focus (a mod may have been ticked in Mod Organizer meanwhile): at most every 10 s
	public Task LoadLastRunsIfStale() => DateTime.UtcNow - _lastLoaded < TimeSpan.FromSeconds(10) ? Task.CompletedTask : LoadLastRuns();

	void ShowLastCard()
	{
		var text = SelectedStep is { } r && _lastDetail.TryGetValue(r.Key, out var d) ? d : "";
		// a card that holds only why the last runs could not be read says LAST RUNS, never OUT OF DATE over an error
		LastCardTitle = text != "" ? WindowWords.Format("LAST RUN - {0}", SelectedStep!.Name.ToUpperInvariant()) :
			_outOfDate != "" && _lastUnread ? WindowWords.Word("LAST RUNS") : _outOfDate != "" ? WindowWords.Word("OUT OF DATE") : "";
		_lastCard = _outOfDate == "" ? text : text == "" ? _outOfDate : text + "\n\n" + _outOfDate;
		OnPropertyChanged(nameof(LastCardText));
	}

	// a new game (the dashboard's tick beside START, kept in the setup): no save of the player's to keep clean, so the clean
	// save and the final save are left out of every run while it is on
	public bool NewGame { get => Setup?.NewGame ?? false; set => _ = SetNewGame(value); }

	async Task SetNewGame(bool a_on)
	{
		using var editing = Editing();
		if (Setup is not { } setup || a_on == setup.NewGame) {
			return;
		}
		if (await NotNow(WindowWords.Word("Not changed")) is { } why) {
			Say(why, "bad");
		} else if (ReferenceEquals(Setup, setup) && a_on != setup.NewGame) {
			setup.Root["newGame"] = a_on;
			if (!await SaveSetup()) {
				setup.Root["newGame"] = !a_on;
			}
			if (ReferenceEquals(Setup, setup)) {
				MarkLeftOut();
				Estimate();
				// the last check's findings were for the other set of steps
				Issues.Clear();
				ShowReady();
			}
		}
		OnPropertyChanged(nameof(NewGame));
	}

	// why the setup shown is not changed at this moment, in words (null: it may be) - a run uses it, or the change before this one
	// is still on its way into the setup's file
	// The run records are read off the window's thread: on a slow runs folder that read would hold up the click. Whatever comes
	// after the wait is judged then (a save begun meanwhile included); the caller checks that its setup and row are still the ones
	// shown (a_not: what is then said not to have happened, "Not changed" in the window's language)
	async Task<string?> NotNow(string a_not) => await InUseNow(a_not) ?? NotYetSaved(a_not);

	// why the setup shown is not changed while a run may be using it: one does, or the run records could not be read (null: none does)
	public async Task<string?> InUseNow(string a_not)
	{
		try {
			return await RunUsesSetup() ? InUseText(a_not) : null;
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			return RecordsUnread(a_not, e);
		}
	}

	static string RecordsUnread(string a_not, Exception a_e) => $"{a_not}: {WindowWords.Reason(Reasons.Of(Reasons.RecordsUnread, a_e.Message))}";

	public static string InUseText(string a_not) => WindowWords.Format("{0}: a run is using this setup right now.", a_not);

	// A run uses the setup shown, its run records read off the window's thread. A start asked for and not yet in its run record
	// counts too: the engine reads the setup in that gap
	public async Task<bool> RunUsesSetup()
	{
		if (Setup is not { } setup) {
			return false;
		}
		if (IsRunning || StartAsked != null) {
			return true;
		}
		var file = setup.File;
		var used = await Task.Run(() => Engine.Active() is { } j && string.Equals(j.SetupFile, file, StringComparison.OrdinalIgnoreCase));
		return used || IsRunning || StartAsked != null;
	}

	// each row's standing in the setup beyond its tick: left out for a new game, or not run because its old output is used
	void MarkLeftOut()
	{
		var entries = Setup?.Steps ?? [];
		foreach (var s in Steps) {
			// (its own entry, also in a file that lists a step twice)
			var entry = entries.Where(x => x.Key == s.Key).ElementAtOrDefault(Steps.TakeWhile(x => x != s).Count(x => x.Key == s.Key));
			s.LeftOut = Setup?.LeftOutForNewGame(s.Key) == true;
			s.UsesOld = entry != null && Setup!.UsesOld(entry);
			s.Hidden = entry?.Hidden == true;
			s.ShowHidden = ShowHiddenSteps;
		}
		// (what the last run's record offers to start from is offered as long as the setup runs that step)
		if (_retryAt != "") {
			RetryFrom = RetryIfItRuns(_retryAt);
		}
		OnPropertyChanged(nameof(NewGame));
		OnPropertyChanged(nameof(UseOldLabel));
		OnPropertyChanged(nameof(HideLabel));
		OnPropertyChanged(nameof(ShowHiddenLabel));
		DropUnlistedSelection();
		MovesChanged();
	}

	// What using a step's old output means right now, read off the disk away from the window's thread: the step as it stands
	// (null with why when it has none to use) - worked out as if the step were already set so, since the tools that still run
	// are part of the answer
	public async Task<(OldOutput.Look? Look, string? WhyNot)> OldOutputOf(StepRow a_row)
	{
		if (Setup is not { } setup || setup.Steps.FirstOrDefault(s => s.Key == a_row.Key) is not { } entry) {
			return (null, WindowWords.Word("Make or pick a setup first."));
		}
		if (OldOutput.WhyNot(entry.Key, new StepSettings(entry.Settings), WindowWords.F) is { } no) {
			return (null, no);
		}
		var with = setup.Clone();
		foreach (var o in (with.Root["steps"] as JsonArray)?.OfType<JsonObject>().Where(o => Setup.Str(o, "step") == a_row.Key) ?? []) {
			o["on"] = true;
			o[OldOutput.Key] = true;
		}
		var look = await Task.Run(() => {
			var mo2 = Mo2Instance.Load(with.Mo2Exe, with.Mo2Instance);
			var control = new Mo2Control(mo2, with.Profile, RunLog.Null);
			var states = new Profile(mo2, with.Profile, () => control.Running).States();
			// every step that uses its old output is looked at, as the check before a run does, and this step's answer taken:
			// looked at alone, a master that an earlier old output brings was called gone here and found there by the check
			return OldOutput.LookAt(with, mo2, states, with.EnabledSteps, DryRun.LastOf(with, mo2, AppPaths.Data), with.KeptSteps).FirstOrDefault(l => l.Step == a_row.Key);
		});
		return look == null ? (null, WindowWords.F($"{a_row.Name} has no old output to use.")) : (look, null);
	}

	// the box's text: what happens, then every line of what it means for this tool
	public string OldOutputText(OldOutput.Look a_look) =>
		WindowWords.F($"{a_look.Name} will not run. The output it made before (\"{a_look.Mod}\") stays in the game, and the tools after it build on it.") + "\n\n" +
		string.Join("\n\n", OldOutput.Warning(a_look, Setup?.Profile ?? "", WindowWords.F)) +
		"\n\n" + WindowWords.Word("This can be taken back any time: select the step and press \"Build it again\".");

	// a step set to use its old output, or back to being built (saved at once; the row shows it once it is saved)
	public async Task SetUseOld(StepRow a_row, bool a_use)
	{
		using var editing = Editing();
		if (Setup is not { } setup || setup.Root["steps"] is not JsonArray arr) {
			return;
		}
		// the row of a setup that is no longer the one shown (another was picked while its box was worked out): a step of
		// the same name in the setup shown now is never switched in its place
		if (!Steps.Contains(a_row)) {
			Say("Not changed: another setup was picked meanwhile - select the step again.", "warn");
			return;
		}
		if (await NotNow(WindowWords.Word("Not changed")) is { } why) {
			Say(why, "bad");
			return;
		}
		if (!ReferenceEquals(Setup, setup) || !Steps.Contains(a_row)) {
			Say("Not changed: another setup was picked meanwhile - select the step again.", "warn");
			return;
		}
		var steps = arr.OfType<JsonObject>().Where(o => Setup.Str(o, "step") == a_row.Key).ToList();
		var before = steps.Select(o => o[OldOutput.Key]?.DeepClone()).ToList();
		foreach (var o in steps) {
			if (a_use) {
				o[OldOutput.Key] = true;
			} else {
				o.Remove(OldOutput.Key);
			}
		}
		if (!await SaveSetup()) {
			for (var i = 0; i < steps.Count; ++i) {
				if (before[i] != null) {
					steps[i][OldOutput.Key] = before[i];
				} else {
					steps[i].Remove(OldOutput.Key);
				}
			}
			// (a plan worked out from the change while it stood in memory is not shown: it is asked for again)
			_ = LoadPlan();
			return;
		}
		// (another setup picked while this one was being written: its file is saved, and nothing shown is its)
		if (!ReferenceEquals(Setup, setup) || !Steps.Contains(a_row)) {
			return;
		}
		MarkLeftOut();
		Estimate();
		// the last check's findings were for the other set of steps
		Issues.Clear();
		ShowReady();
		Say(a_use ? WindowWords.F($"{a_row.Name} is not run from now on: its old output is used. START's preview says what that means each time.") : WindowWords.F($"{a_row.Name} is built again in the next run."), a_use ? "warn" : "good");
		_ = LoadLastRuns();
	}

	// a step hidden from the list (it runs no more) or shown again; saved at once, put back as it was when the save fails
	public async Task SetHidden(StepRow a_row, bool a_hidden)
	{
		using var editing = Editing();
		if (Setup is not { } setup || setup.Root["steps"] is not JsonArray arr) {
			return;
		}
		if (!Steps.Contains(a_row)) {
			Say("Not changed: another setup was picked meanwhile - select the step again.", "warn");
			return;
		}
		if (await NotNow(WindowWords.Word("Not changed")) is { } why) {
			Say(why, "bad");
			return;
		}
		if (!ReferenceEquals(Setup, setup) || !Steps.Contains(a_row)) {
			Say("Not changed: another setup was picked meanwhile - select the step again.", "warn");
			return;
		}
		var mine = arr.OfType<JsonObject>().Where(o => Setup.Str(o, "step") == a_row.Key).ToList();
		var before = mine.Select(o => o[Setup.HiddenKey]?.DeepClone()).ToList();
		foreach (var o in mine) {
			if (a_hidden) {
				o[Setup.HiddenKey] = true;
			} else {
				o.Remove(Setup.HiddenKey);
			}
		}
		if (!await SaveSetup()) {
			for (var i = 0; i < mine.Count; ++i) {
				if (before[i] != null) {
					mine[i][Setup.HiddenKey] = before[i];
				} else {
					mine[i].Remove(Setup.HiddenKey);
				}
			}
			_ = LoadPlan();
			return;
		}
		if (!ReferenceEquals(Setup, setup) || !Steps.Contains(a_row)) {
			return;
		}
		MarkLeftOut();
		Estimate();
		Issues.Clear();
		ShowReady();
		Say(a_hidden ? WindowWords.F($"{a_row.Name} is hidden and left out of every run. Right-click the step list and tick \"Show hidden steps\" to see it again.")
			: WindowWords.F($"{a_row.Name} is shown again and runs when it is ticked."), "good");
	}

	// a step taken out of the setup: only its line in the setup goes - its output mod, its tool and the tool's settings stay
	public async Task Delete(StepRow a_row)
	{
		using var editing = Editing();
		if (Setup is not { } setup || setup.Root["steps"] is not JsonArray arr) {
			return;
		}
		if (!Setup.CanDelete(a_row.Key)) {
			Say("Steps that come with Tool Runner can be hidden, not deleted.", "bad");
			return;
		}
		if (!Steps.Contains(a_row)) {
			Say("Not changed: another setup was picked meanwhile - select the step again.", "warn");
			return;
		}
		if (await NotNow(WindowWords.Word("Not changed")) is { } why) {
			Say(why, "bad");
			return;
		}
		if (!ReferenceEquals(Setup, setup) || !Steps.Contains(a_row)) {
			Say("Not changed: another setup was picked meanwhile - select the step again.", "warn");
			return;
		}
		var taken = arr.Select((n, i) => (n, i)).Where(p => p.n is JsonObject o && Setup.Str(o, "step") == a_row.Key).ToList();
		foreach (var (_, i) in taken.OrderByDescending(p => p.i)) {
			arr.RemoveAt(i);
		}
		if (!await SaveSetup()) {
			foreach (var (n, i) in taken.OrderBy(p => p.i)) {
				arr.Insert(i, n);
			}
			_ = LoadPlan();
			return;
		}
		if (ReferenceEquals(Setup, setup)) {
			var shown = SelectedSetup;
			// (read again off the window's thread; a run begun meanwhile keeps the steps as they are, without the one that went)
			if (!await LoadStepsOffThread() && ReferenceEquals(Setup, setup)) {
				Steps.Remove(a_row);
				Renumber();
				Estimate();
			}
			// a finding of the check about the step that went no longer stands (SetHidden clears them the same way); the setup
			// read again is a new object of the same file
			if (StillShown(setup.File, Setup?.File)) {
				Issues.Clear();
			}
			// (another setup picked meanwhile: the words would be read as that one's)
			if (ReferenceEquals(SelectedSetup, shown)) {
				Say(WindowWords.F($"{a_row.Name} was deleted from this setup."), "good");
			}
		}
	}

	void Estimate()
	{
		var total = Steps.Where(s => s.Runs).Select(s => _usual.TryGetValue(s.Key, out var t) ? t : TimeSpan.Zero).Aggregate(TimeSpan.Zero, (a, b) => a + b);
		var unknown = Steps.Count(s => s.Runs && !_usual.ContainsKey(s.Key));
		EstimateText = total == TimeSpan.Zero ? "" : WindowWords.Format("about {0}", Whole(Long(total))) + (unknown > 0 ? WindowWords.Format(" + {0} step(s) never timed", unknown) : "");
		_estimate = total;
		RingChanged();
		OnPropertyChanged(nameof(CanStart));
		OnPropertyChanged(nameof(CanRun));
		if (!IsRunning && !Ended && Summary == null) {
			NowActivity = ReadyLine();
		}
		_ = LoadPlan();
	}

	// nothing would run: a step that is switched on but hidden is shown again from the list's menu first
	string NothingRuns() => WindowWords.Word(WhyNothingRuns([.. Steps.Where(s => s.On).Select(s => (s.Hidden, s.LeftOut, s.UsesOld))]));

	// what keeps the switched-on steps from running, by the first thing the player can change (the steps, all of them switched on)
	public static string WhyNothingRuns(IReadOnlyList<(bool Hidden, bool LeftOut, bool UsesOld)> a_on) =>
		a_on.Any(s => s.Hidden) ? "Nothing would run now: the steps that are switched on are hidden. Pick Show hidden steps in the list's menu, pick the step, then Show this step again." :
		a_on.Any(s => s.UsesOld) ? "Nothing would run now: the steps that are switched on use their old output. Pick one, then Build it again in the list's menu, or switch another step on." :
		a_on.Any(s => s.LeftOut) ? "Nothing would run now: the steps that are switched on are left out for a new game. Untick New game, or switch another step on in the list." :
		"Nothing would run now. Switch a step on in the list.";

	// what a press of START does now, under "Ready"
	string ReadyLine()
	{
		var on = Steps.Count(s => s.Runs);
		var about = EstimateText == "" ? "" : WindowWords.Format(", {0}", EstimateText);
		return SelectedSetup == null ? WindowWords.Word("Make a setup first (New setup).") :
			Setup == null ? "" :
			on == 0 ? NothingRuns() :
			WindowWords.F($"Press START to run the {on} step(s) that will run{about}. Press Check (F5) first to see that every tool is found.");
	}

	// A time for the eye. It is rounded to whole minutes before the hour is split off (59.6 minutes is an hour, never "60m"),
	// and one that came out below nothing - the PC's clock was set back meanwhile - shows as none
	public static string Short(TimeSpan a_t)
	{
		if (a_t.TotalSeconds < 59.5) {
			return WindowWords.F($"{Math.Max(0, a_t.TotalSeconds):0}s");
		}
		var minutes = Times.WholeMinutes(a_t);
		return minutes < 60 ? WindowWords.F($"{minutes}m") : WindowWords.F($"{minutes / 60}h {minutes % 60:00}m");
	}

	public static string Long(TimeSpan a_t)
	{
		var minutes = Math.Max(1, Times.WholeMinutes(a_t));
		return minutes < 60 ? WindowWords.F($"{minutes} min") : WindowWords.F($"{minutes / 60} h {minutes % 60:00} min");
	}

	// what a run took, measured and not guessed: under a minute as the verdict beside it says it, never "1 min"
	public static string Took(TimeSpan a_t) => a_t.TotalMinutes < 1 ? WindowWords.F($"{"<1"} min") : Long(a_t);

	// how a run ended, in the window's language: the record holds it in English
	public static string Ending(string a_verdict) => WindowWords.Engine(a_verdict, v => Verdicts.In(WindowWords.F, Took, v));

	void LoadHistory(List<Journal>? a_runs = null)
	{
		History.Clear();
		foreach (var j in (a_runs ?? Engine.Runs()).Where(j => SelectedSetup == null || string.Equals(j.SetupFile, SelectedSetup.File, StringComparison.OrdinalIgnoreCase)).Take(100)) {
			var took = j.Ended is { } e ? Short(Times.Between(j.Started, e)) : j.OwnerAlive ? WindowWords.Word("going") : "-";
			History.Add(new HistoryRow(Times.Stamp(j.Started, true), j.SetupName, took,
				j.Verdict == "" ? (j.Unfinished ? WindowWords.Word(j.OwnerAlive ? "running" : "did not finish") : "") : Ending(j.Verdict), j.State is RunState.Finished or RunState.Restored, j.Folder));
		}
	}

	void ShowReady()
	{
		IsRunning = false;
		Summary = null;
		_summaryOf = null;
		StepOf = "";
		// (an ended run's clock would read as this one's)
		// (nor anything else of the run shown before: with another setup picked, one that has never run would stand under the
		// verdict and the log of the last one's)
		Verdict = Clock = Left = LeftShort = FinishAt = "";
		RunProgress = 0;
		TailLog();
		TaskbarState = System.Windows.Shell.TaskbarItemProgressState.None;
		NowTitle = WindowWords.Word("Ready");
		NowActivity = ReadyLine();
	}

	public static string CutOff(DateTime a_started, string a_setup) =>
		WindowWords.F($"The run of {Times.Stamp(a_started, true)} ({a_setup}) did not finish - the profile may still have outputs switched off.");

	public void Say(string a_text, string a_kind = "")
	{
		// the kind first: a screen reader hears the message as soon as it changes, and its urgency comes from the kind
		MessageKind = a_kind;
		// (a text of the program's is put into the window's language here, whoever says it; one already in it stays)
		Message = WindowWords.Reason(a_text);
		Said?.Invoke();
	}

	// something was said - the same words again too, which change nothing in Message
	public event Action? Said;

	// ---------------------------------------------------------------- the live view
	bool _polling, _pollAgain;

	// the mod managers, then the game's images: one look at the process list answers both
	static readonly string[] Watched = ["ModOrganizer.exe", Vortex.Program, .. Mo2Control.GameImages];

	static (bool Mo2, bool Game) Seen()
	{
		var up = Procs.Running(Watched);
		return (up[Vortex.Spoken ? 1 : 0], up.AsSpan(2).Contains(true));
	}

	// what shows is made up (the off-screen pictures) or the window is closed: a look still on its way changes nothing
	public bool Still { get; set; }

	// the window's look: the process list and the run records are read off the window's thread, one look at a time. A look
	// asked for while one is out (a record changed meanwhile) runs right after it, so the newest state is never left unread
	public async Task PollAsync()
	{
		if (_polling) {
			_pollAgain = true;
			return;
		}
		_polling = true;
		try {
			do {
				_pollAgain = false;
				var (seen, runs) = await Task.Run(() => (Seen(), Engine.Runs()));
				if (Still) {
					return;
				}
				Poll(seen.Mo2, seen.Game, runs);
			} while (_pollAgain);
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception or InvalidOperationException) {
			// a file or process that changed mid-read: the next look reads it again
		} finally {
			_polling = false;
		}
	}

	public void Poll()
	{
		var runs = Engine.Runs();
		var (mo2, game) = Seen();
		Poll(mo2, game, runs);
	}

	// something is going that the window shows second by second (a run and its clock, a start being checked); while nothing is,
	// the window looks seldom
	public bool Busy => IsRunning || Starting;

	void Poll(bool a_mo2, bool a_game, List<Journal> a_runs)
	{
		Mo2Open = a_mo2;
		GameRunning = a_game;
		var runs = a_runs;
		FollowStart(runs);
		var active = Engine.Active(runs);
		// the run going, else the one just watched, else this setup's last run (its log and verdict stay on screen)
		_run = active ?? (_run is { } r && Directory.Exists(r.Folder) ? Fresh(runs, r) : Engine.Latest(SelectedSetup?.File, runs));
		var interrupted = Engine.Interrupted(runs);
		Interrupted = interrupted == null ? "" : CutOff(interrupted.Started, interrupted.SetupName);
		_everRan = SelectedSetup != null && Engine.Latest(SelectedSetup.File, runs) != null;
		if (_run == null) {
			_retryAt = "";
			RetryFrom = "";
			ShowReady();
			ShowGuide();
			ShowClose();
			return;
		}
		IsRunning = _run.Live && _run.OwnerAlive;
		// said of a run that has ended since: how it ended stands above
		if (!IsRunning && Message != "" && (Message == StartedSaid || Message == StopAfterSaid || Message == StopNowSaid)) {
			Say("");
		}
		_retryAt = !IsRunning && SelectedSetup != null && string.Equals(_run.SetupFile, SelectedSetup.File, StringComparison.OrdinalIgnoreCase) &&
		           Retry.FromStep(_run) is { } from ? from : "";
		RetryFrom = RetryIfItRuns(_retryAt);
		StopAfterAsked = _run.StopAfterStep;
		var cur = IsRunning ? _run.Steps.FirstOrDefault(s => s.State == StepState.Running) : null;
		NowTitle = IsRunning ? (cur?.Name ?? WindowWords.Word(Between(_run))) : _run.State switch {
			RunState.Finished => WindowWords.Word("Finished"),
			RunState.Stopped => WindowWords.Word("Stopped"),
			RunState.Restored => WindowWords.Word("Put back"),
			RunState.Running => WindowWords.Word("Did not finish"),
			_ => WindowWords.Word("Stopped by a problem"),
		};
		// between and after the steps the run itself says what it is at (a setup's command, packing the old outputs); and what it
		// waits on the player for - their own Mod Organizer to close - whatever step is going
		var outside = IsRunning && _run.Doing.StartsWith(Runner.WaitingPrefix, StringComparison.Ordinal);
		var act = outside ? _run.Doing : cur?.Activity ?? (IsRunning ? _run.Doing : "");
		WaitingInGame = !outside;
		Waiting = act.StartsWith(Runner.WaitingPrefix, StringComparison.Ordinal) ? WindowWords.Asked(act[Runner.WaitingPrefix.Length..]) : "";
		// a box the run does not answer itself is said beside what the step does (the run's watch names it)
		var box = IsRunning && _run.Box != "" ? WindowWords.Format("ON SCREEN: {0}", WindowWords.Boxes(_run.Box)) : "";
		var does = WindowWords.Engine(act, a => Doings.In(WindowWords.F, a));
		NowActivity = Waiting != "" ? "" : box == "" ? does : does == "" ? box : does + " - " + box;
		ProgressKnown = cur?.Progress != null;
		Progress = cur?.Progress ?? 0;
		var steps = _run.Steps.Count;
		RunProgress = steps == 0 ? 0 : Math.Clamp((_run.Steps.Count(s => s.State is StepState.Done or StepState.Skipped) + (cur?.Progress ?? 0)) / steps, 0, 1);
		if (_lastState == RunState.Running && IsRunning == false && _run.State != RunState.Finished) {
			_redSinceWatched = true;
		}
		TaskbarState = TaskbarFor(IsRunning, Waiting != "", _redSinceWatched || (_run.Unfinished && !_run.OwnerAlive));
		TaskbarValue = TaskbarState switch {
			System.Windows.Shell.TaskbarItemProgressState.Error => 1,
			System.Windows.Shell.TaskbarItemProgressState.Paused => Math.Max(RunProgress, 0.1),
			_ => RunProgress,
		};
		var elapsed = Times.Between(_run.Started, IsRunning ? _run.Ended ?? DateTime.Now : _run.LastKnown);
		Clock = Took(elapsed);
		// the running setup's own usual times, whichever setup is picked in the list
		var usual = RunUsual(_run, runs);
		var ahead = _run.Steps.Where(s => s.State is StepState.Pending or StepState.Running).ToList();
		var leftT = ahead.Select(s => usual.TryGetValue(s.Key, out var t) ? (s.State == StepState.Running && s.Started != null ? Max(TimeSpan.Zero, t - Times.Between(s.Started.Value, DateTime.Now)) : t) : TimeSpan.Zero)
			.Aggregate(TimeSpan.Zero, (a, b) => a + b);
		// a step still to come that never ran before has no usual time: what is left is then at least that much, and no
		// finish time is promised
		var partial = ahead.Any(s => !usual.ContainsKey(s.Key));
		Left = IsRunning && leftT > TimeSpan.Zero ? WindowWords.Format(partial ? "at least {0} left" : "about {0} left", Long(leftT)) : "";
		LeftShort = Left == "" ? "" : Long(leftT);
		LeftAtLeast = partial;
		FinishAt = IsRunning && leftT > TimeSpan.Zero && !partial ? DoneAbout(DateTime.Now + leftT) : "";
		StepOf = IsRunning && cur != null ? WindowWords.F($"step {_run.Steps.IndexOf(cur) + 1} of {steps}") : "";
		// a run that ended is summed up once (its record is the same object until its file changes)
		if (IsRunning || _run.Live) {
			Summary = null;
			_summaryOf = null;
		} else if (!ReferenceEquals(_summaryOf, _run)) {
			_summaryOf = _run;
			Summary = RunSummary.Of(_run, WindowWords.F, Took);
		}
		ShowGuide();
		ShowClose();
		Verdict = IsRunning ? "" : Ending(_run.Verdict);
		VerdictKind = _run.State switch {
			RunState.Finished or RunState.Restored => "good",
			RunState.Stopped => "warn",
			RunState.Failed => "bad",
			_ => "",
		};
		if (SelectedSetup != null && string.Equals(_run.SetupFile, SelectedSetup.File, StringComparison.OrdinalIgnoreCase)) {
			foreach (var row in Steps) {
				// (nothing an undone run did stands any more: a tick beside a last run that was stopped would say two things at
				// once)
				var rec = _run.Undone ? null : _run.Step(row.Key);
				// at work when the run was cut off: nothing works at it any more, and nobody knows for how long something did
				var gone = rec != null && _run.Gone(rec);
				row.State = gone ? StepState.Stopped : rec?.State;
				row.IsCurrent = !gone && rec?.State == StepState.Running;
				row.Note = gone ? WindowWords.Word("did not finish") : WindowWords.Reason(rec?.Note ?? "");
				row.Elapsed = !gone && rec?.Started is { } st ? Short(rec.Took ?? Times.Between(st, DateTime.Now)) : "";
			}
		}
		TailLog();
		// alerts once per change: the run ended, or it waits for the player
		if (RunEnded(_wasGoing, IsRunning, _run.State)) {
			Alert?.Invoke(NowTitle, Ending(_run.Verdict));
			LoadHistory();
			_ = LoadLastRuns();
			// (worked out for no run while one went: the next run's plan is asked for again)
			_ = LoadPlan();
		}
		if (Waiting != "" && Waiting != _lastWaiting) {
			Alert?.Invoke(WaitingTitle, Waiting);
			_remindedAt = DateTime.Now;
		} else if (Waiting != "" && ReminderDue(ReminderMinutes(_run), _remindedAt, DateTime.Now)) {
			// the same step still waits - said again, every so many minutes as the setup asks
			Alert?.Invoke(WindowWords.Word(WaitingInGame ? "Still to do in the game" : "The run still waits"), Waiting);
			_remindedAt = DateTime.Now;
		}
		_lastWaiting = Waiting;
		_lastState = _run.State;
		_wasGoing = IsRunning;
	}

	static TimeSpan Max(TimeSpan a, TimeSpan b) => a > b ? a : b;

	// set when a run this window watched ended other than finished; cleared by the next start
	bool _redSinceWatched;

	// a run going: its share done; waiting for the player: paused (yellow); a run that needs the player's look: red; else none
	public static System.Windows.Shell.TaskbarItemProgressState TaskbarFor(bool a_running, bool a_waiting, bool a_needsLook) =>
		a_running ? (a_waiting ? System.Windows.Shell.TaskbarItemProgressState.Paused : System.Windows.Shell.TaskbarItemProgressState.Normal) :
		a_needsLook ? System.Windows.Shell.TaskbarItemProgressState.Error : System.Windows.Shell.TaskbarItemProgressState.None;
	DateTime _remindedAt;
	(string Run, Setup Setup)? _runsSetup;

	// the setup a run goes by, never the one picked in the window meanwhile (read once per run: it is not changed while one uses it)
	Setup? SetupOf(Journal a_run)
	{
		if (_runsSetup is not { } r || !string.Equals(r.Run, a_run.Folder, StringComparison.OrdinalIgnoreCase)) {
			try {
				_runsSetup = r = (a_run.Folder, Setup.Load(a_run.SetupFile));
			} catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or System.Text.Json.JsonException) {
				// (held this moment: the next look reads it)
				return null;
			}
		}
		return r.Setup;
	}

	// how often it reminds, and how it alerts
	double ReminderMinutes(Journal a_run) => SetupOf(a_run) is { } its ? Setup.Num(its.Root, "guidedReminderMin") ?? 0 : 0;
	public Setup? AlertSetup => (_run is { } r ? SetupOf(r) : null) ?? Setup;

	// a reminder is due once every a_everyMin minutes (0 or less = never)
	// (compared as minutes: a number of a setup file past every span of time is never due, and never an error)
	public static bool ReminderDue(double a_everyMin, DateTime a_last, DateTime a_now) => a_everyMin > 0 && (a_now - a_last).TotalMinutes >= a_everyMin;

	// the watched run's newest record (the cache re-reads it only when its file changed)
	static Journal Fresh(List<Journal> a_runs, Journal a_j) =>
		a_runs.FirstOrDefault(j => string.Equals(j.Folder, a_j.Folder, StringComparison.OrdinalIgnoreCase)) ?? a_j;

	// a run folder's log to show: the simple one unless the detailed one is asked for, or the run is older than the simple log
	public static string LogFile(string a_folder, bool a_detailed)
	{
		var simple = Path.Combine(a_folder, RunLog.SimpleName);
		// a run from before the simple log (its steps.txt empty, or made only by a later restore) shows its detailed log
		return !a_detailed && File.Exists(simple) && new FileInfo(simple).Length > 0 ? simple : Path.Combine(a_folder, "log.txt");
	}

	// The log is read on a worker - a slow disk never holds the window - one read at a time, its text handed over on the window's
	// thread. A look while a read is still going is left to the next one; a switch between the simple and the detailed log
	// (a_restart) waits for that read and then reads the other log from its start. LogRead: the newest read, so what needs its
	// text (First problem) can wait for it
	Task _tailing = Task.CompletedTask;
	public Task LogRead => _tailing;

	void TailLog(bool a_restart = false)
	{
		if (!a_restart && !_tailing.IsCompleted) {
			return;
		}
		_tailing = TailLogAfter(_tailing, _run == null ? null : LogFile(_run.Folder, DetailedLog), a_restart);
	}

	async Task TailLogAfter(Task a_before, string? a_file, bool a_restart)
	{
		await a_before;
		var (text, reset) = await Task.Run(() => {
			if (a_restart) {
				_logTail.Restart();
			}
			return _logTail.Read(a_file);
		});
		if (reset) {
			LogChanged?.Invoke("", true);
		}
		if (text != null) {
			LogChanged?.Invoke(text, false);
		}
	}

	// ---------------------------------------------------------------- actions
	void Start() => _ = StartWith(null, null, null);

	// what the run will do, shown before anything changes (the setup's "previewBeforeRun", on unless switched
	// off); the window answers it (true = start). Title, text, and the button that starts - null when the start would be refused:
	// the box then only tells
	public Func<string, string, string?, bool>? ConfirmRun { get; set; }
	bool _previewing;

	// Before a setup's first run the player is shown its tools, each to set up by hand in its own
	// window. The window answers it (true = go on to the run, false = not now).
	public Func<Setup, IReadOnlyList<ToolSettings.ToSet>, bool>? OfferTools { get; set; }

	// "went on from that box" is kept per setup, with the window's own state
	public static string ToolsOfferedKey(string a_setupFile) => "tools.offered." + Path.GetFileNameWithoutExtension(a_setupFile).ToLowerInvariant();

	// What a setup starts on this PC by itself (Mod Organizer, its own commands, each program a step names) is shown once
	// before its first run from this window, and again only when one of them has changed outside it. A setup file put into
	// the Setups folder by hand - from a guide, from another player - started all of that at its first START with nothing
	// asked; one that is imported has it taken out. The window answers the box (true = go on). What the window itself made,
	// imported, or saved over a setup that was allowed is the player's own, and is not asked about
	public Func<string, IReadOnlyList<string>, bool>? ConfirmStarts { get; set; }

	// what was allowed is kept per setup, by the mark of what it starts
	public static string StartsAllowedKey(string a_setupFile) => "starts.allowed." + Path.GetFileNameWithoutExtension(a_setupFile).ToLowerInvariant();

	// nothing to ask about: the setup starts nothing, or what it starts is what was allowed
	public static bool StartsKnown(Setup a_setup) => a_setup.Starts().Count == 0 || UiState.Text(StartsAllowedKey(a_setup.File)) == a_setup.StartsMark();

	public static void AllowStarts(Setup a_setup) => UiState.Set(StartsAllowedKey(a_setup.File), a_setup.StartsMark());

	// True: go on. Asked before anything of the setup is started from the window: a run, or a tool opened for its settings (the
	// Tools box opens it through the setup's Mod Organizer)
	public bool StartsFirst(Setup a_setup)
	{
		if (ConfirmStarts == null || StartsKnown(a_setup)) {
			return true;
		}
		if (!ConfirmStarts(a_setup.Name, a_setup.Starts())) {
			Say("Not started - nothing was changed.", "");
			return false;
		}
		AllowStarts(a_setup);
		return true;
	}

	// True: go on with the start. Shown once, for a setup that has never run and has a tool to set up; what does not read here
	// is the start's own first finding. a_cannot: what stops the start, asked again once the box has closed (a tool may have
	// been open for minutes). a_stillPicked: a single run's setup is still the one picked in the window - asked once the
	// tools are read, before the box opens: another setup picked meanwhile never gets this one's box. a_unchanged: no change
	// was saved into the setup while its tools were read (a step switched on then is not in the list read, and the box would
	// be skipped or show too few tools) - asked before anything is decided from that list; the offer stays open for the next START
	async Task<bool> ToolsFirst(string a_file, Func<Setup> a_read, Func<string?> a_cannot, Func<bool>? a_stillPicked = null, Func<bool>? a_unchanged = null)
	{
		var key = ToolsOfferedKey(a_file);
		if (OfferTools == null || UiState.Flag(key)) {
			return true;
		}
		Setup setup;
		List<ToolSettings.ToSet> tools;
		bool ran;
		try {
			(setup, tools, ran) = await Task.Run(() => {
				var s = a_read();
				return (s, ToolSettings.ToSetUp(s), Engine.Latest(a_file) != null);
			});
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidDataException) {
			return true;
		}
		if (a_unchanged != null && !a_unchanged()) {
			Say("Not started: the setup changed meanwhile - press Start again.", "warn");
			return false;
		}
		if (!ToolSettings.OfferFirst(ran, false, tools.Count)) {
			return true;
		}
		if (a_stillPicked != null && !a_stillPicked()) {
			Say("Not started: another setup was picked meanwhile - press Start again.", "warn");
			return false;
		}
		if (!OfferTools(setup, tools)) {
			Say("Not started. The tools can be set up any time: Tools, on the left of the window.", "");
			return false;
		}
		UiState.Set(key, true);
		if (a_cannot() is { } now) {
			Say(now, "bad");
			return false;
		}
		return true;
	}

	string? CannotStart() =>
		SelectedSetup == null || Setup == null ? WindowWords.Word("Make or pick a setup first.") : CannotStartAny();

	// what stops any start. A change to a setup that is still on its way into its file stops one
	// too: the run reads the file, and started in that moment it would run with the steps as they stood before the change
	string? CannotStartAny()
	{
		try {
			return Engine.Active() != null ? WindowWords.Word("A run is going already.") :
				Engine.Interrupted() != null ? WindowWords.Word("The last run did not finish - put the profile back first (the button at the top).") :
				NotYetSaved(WindowWords.Word("Not started"));
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			// (left to itself it ended the press of START with nothing said)
			return RecordsUnread(WindowWords.Word("Not started"), e);
		}
	}

	string? NotYetSaved(string a_not) =>
		MovingData ? WindowWords.Format("{0}: the program's data is being moved - try again when that is done.", a_not) :
		Renaming ? WindowWords.Format("{0}: the setup is being renamed - try again in a moment.", a_not) :
		Saving ? WindowWords.Format("{0}: the change before this one is still being saved - try again in a moment.", a_not) : null;

	static readonly string[] OrderFiles = ["modlist.txt", "plugins.txt"];

	// the profile's mod list and plugin list as they are on disk (unreadable = a stamp of its own, so it never matches)
	static string ProfileStamp(string a_dir)
	{
		try {
			return string.Join("|", OrderFiles.Select(f => Path.Combine(a_dir, f))
				.Select(f => File.Exists(f) ? Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Files.ReadShared(f))) : "-"));
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			return "unreadable " + Guid.NewGuid();
		}
	}

	// a_dryOnly: the Dry run button - the same answer START gets, asked for on its own (also while a run goes: it then says so)
	public async Task StartWith(string? a_only, string? a_from, string? a_until, bool a_dryOnly = false)
	{
		if (_previewing) {
			return;
		}
		// (a dry run reads the setup's file as well: one made while a change is on its way into that file left the change out)
		if ((a_dryOnly ? (SelectedSetup == null || Setup == null ? WindowWords.Word("Make or pick a setup first.") : NotYetSaved(WindowWords.Word("Not looked at"))) : CannotStart()) is { } why) {
			Say(why, "bad");
			return;
		}
		if (!a_dryOnly) {
			var mine = Setup!;
			var picked = SelectedSetup!.File;
			_previewing = true;
			try {
				// (its tools are read from a copy made here: the worker never walks the shown setup's own step list, which a
				// step dragged meanwhile rewrites under it)
				var asItIs = mine.Clone();
				// (before the tools box, which opens a tool through the setup's Mod Organizer; the file itself is asked
				// about below, where it is read for the preview)
				if (!StartsFirst(asItIs)) {
					return;
				}
				var edits = _setupEdits;
				if (!await ToolsFirst(mine.File, () => asItIs, CannotStart, () => string.Equals(SelectedSetup?.File, picked, StringComparison.OrdinalIgnoreCase), () => _setupEdits == edits)) {
					return;
				}
			} finally {
				_previewing = false;
			}
			if (!string.Equals(SelectedSetup?.File, picked, StringComparison.OrdinalIgnoreCase)) {
				Say("Not started: another setup was picked meanwhile - press Start again.", "warn");
				return;
			}
		}
		// (the tools box waited on the player: the setup may have stopped reading meanwhile, and is then no longer shown)
		if (Setup is not { } shownNow || SelectedSetup is not { } pickedNow) {
			Say("Not started: the setup is no longer shown - pick it and press Start again.", "warn");
			return;
		}
		if ((a_dryOnly || Setup.Bool(shownNow.Root, "previewBeforeRun") != false) && ConfirmRun != null) {
			_previewing = true;
			Say(a_dryOnly ? "Dry run: going through everything a start would meet ..." : "Working out what the run will do ...", "");
			var file = pickedNow.File;
			byte[] shown;
			Setup setup;
			try {
				// the preview is built from the file's bytes as read now - the very bytes compared before the start (the
				// window's own copy can be older than the file)
				shown = Files.ReadShared(file);
				setup = Setup.Parse(shown, file);
			} catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidDataException) {
				_previewing = false;
				Say(WindowWords.Format("This setup does not read: {0}", WindowWords.Reason(e.Message)), "bad");
				return;
			}
			// (asked on the very bytes the preview is made from, which are the bytes the start is held to below)
			if (!a_dryOnly && !StartsFirst(setup)) {
				_previewing = false;
				return;
			}
			var usual = _usual;
			DryRunReport report;
			string? profileDir = null;
			string profileBefore = "";
			try {
				report = await Task.Run(() => {
					// the profile's lists are stamped before the dry run reads them; a Mod Organizer that does not load is the dry
					// run's own first finding
					try {
						profileDir = Mo2Instance.Load(setup.Mo2Exe, setup.Mo2Instance).ProfileDir(setup.Profile);
						profileBefore = ProfileStamp(profileDir);
					} catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or InvalidDataException) {
						profileDir = null;
					}
					return DryRun.Make(new RunRequest(file, AppPaths.Data, a_only, a_from, a_until));
				});
			} catch (Exception e) {
				Say(WindowWords.Format("What the next run will do could not be worked out: {0}", WindowWords.Reason(e.Message)), "bad");
				return;
			} finally {
				_previewing = false;
			}
			if (a_dryOnly) {
				_dried = true;
				ShowGuide();
			}
			var text = string.Join("\n", report.Lines(k => usual.TryGetValue(k, out var t) ? t : null, WindowWords.F, Took));
			var title = a_dryOnly ? "Dry run - nothing is started" : report.Starts ? "What this run will do" : "This run would be refused";
			if (!ConfirmRun(title, text, report.Starts ? "Start the run" : null)) {
				var refusals = WithTodo(string.Join("; ", report.Refusals.Select(r => r.Text)));
				Say(report.Starts ? WindowWords.Word("Not started - nothing was changed.") : a_dryOnly ? WindowWords.Format("Dry run: a start now would be refused - {0}", refusals) : WindowWords.Format("Not started: {0}", refusals), report.Starts ? "" : "bad");
				return;
			}
			// a mod ticked or a download installed in Mod Organizer while the box was open changes what goes off - looked at
			// first, so the checks below run after the last wait and nothing can change between them and the start
			if (profileDir != null && await Task.Run(() => ProfileStamp(profileDir)) != profileBefore) {
				Say("Not started: the profile changed in Mod Organizer while the preview was open - press Start again to see the new one.", "warn");
				return;
			}
			// the window waited on the player: look again, and start only the setup that was previewed
			if (CannotStart() is { } now) {
				Say(now, "bad");
				return;
			}
			if (!string.Equals(SelectedSetup?.File, file, StringComparison.OrdinalIgnoreCase)) {
				Say("Not started: another setup was picked meanwhile - press Start again.", "warn");
				return;
			}
			// a step switched while the box was open changes what runs: the player sees a new preview first
			bool same;
			try {
				same = Files.ReadShared(file).AsSpan().SequenceEqual(shown);
			} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
				same = false;
			}
			if (!same) {
				Say("Not started: the setup changed meanwhile - press Start again.", "warn");
				return;
			}
			// the very file previewed, never whatever is selected by now
			StartNow(file, a_only, a_from, a_until);
			return;
		}
		if (a_dryOnly) {
			return;
		}
		// no preview: what the setup starts is asked about all the same, on its file as it stands now
		try {
			if (!StartsFirst(Setup.Parse(Files.ReadShared(pickedNow.File), pickedNow.File))) {
				return;
			}
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidDataException) {
			Say(WindowWords.Format("This setup does not read: {0}", WindowWords.Reason(e.Message)), "bad");
			return;
		}
		if (!string.Equals(SelectedSetup?.File, pickedNow.File, StringComparison.OrdinalIgnoreCase)) {
			Say("Not started: another setup was picked meanwhile - press Start again.", "warn");
			return;
		}
		// (no preview: looked at again here - the tools box may have waited on the player or on the disk, and a change to
		// the setup begun meanwhile is still on its way into the file the run reads)
		if (CannotStart() is { } notNow) {
			Say(notNow, "bad");
			return;
		}
		StartNow(SelectedSetup!.File, a_only, a_from, a_until);
	}

	void StartNow(string a_file, string? a_only, string? a_from, string? a_until)
	{
		// (an answer to the start before this one, pressed again within seconds, is not this one's)
		Files.TryDelete(Engine.RefusalFile);
		var (ok, text) = Engine.StartRun(a_file, a_only, a_from, a_until);
		if (!ok) {
			Say(WindowWords.Format("Not started: {0}", text), "bad");
			return;
		}
		_redSinceWatched = false;
		// the engine checks everything first and may refuse: the next looks read its run record or its refusal
		Say("Starting - checking every tool and setting ...", "");
		StartAsked = DateTime.Now;
		_startPid = int.TryParse(text, System.Globalization.NumberStyles.Integer, InvariantCulture, out var pid) ? pid : null;
		_run = null;
		WantsLook?.Invoke();
	}

	// raises Starting on every change: the Tools box and the close button follow it
	DateTime? StartAsked { get; set { field = value; OnPropertyChanged(nameof(Starting)); } }
	// the engine that start began, while it checks (a big profile, or a Mod Organizer it waits for, can take minutes)
	int? _startPid;

	// a start was asked and the engine has neither made its run record nor refused yet (it checks every tool first)
	public bool Starting => StartAsked != null;

	// the engine started at a_asked still runs (by its number and its start time: a number Windows gave out again is not it)
	static bool EngineAlive(int? a_pid, DateTime a_asked)
	{
		// (one handle, its start time read through it - null when it has ended or is not there; asked once a second while a start
		// is checked)
		return a_pid is { } pid && Procs.StartTime(pid) is { } began && began >= a_asked.ToUniversalTime().AddSeconds(-5);
	}

	// what is said of the run going, and gone with it
	static string StartedSaid => WindowWords.Word("Started.");
	static string StopAfterSaid => WindowWords.Word("It will stop when this step is done, and put the profile back.");
	static string StopNowSaid => WindowWords.Word("Stopping now: the tool is closed and the profile put back.");

	// What a run is at while no step of it works: on its way to the next one - or, with a step stopped or failed or none left to
	// do, on its way out (the profile is put back, the last chores done).
	public static string Between(Journal a_run) =>
		a_run.FinishingUp || a_run.StopAfterStep || a_run.Steps.Any(s => s.State is StepState.Stopped or StepState.Failed) || (a_run.Steps.Count > 0 && a_run.Steps.All(s => s.State != StepState.Pending))
			? "Finishing up" : "Getting ready";

	// after Start: the run's own record appears (it started), or the engine's refusal (shown with its reason), or nothing
	void FollowStart(List<Journal> a_runs)
	{
		if (StartAsked is not { } asked) {
			return;
		}
		if (a_runs.FirstOrDefault(j => j.Started >= asked.AddSeconds(-5)) is { } fresh) {
			Say(fresh.Unfinished ? StartedSaid : Ending(fresh.Verdict), fresh.State is RunState.Failed ? "bad" : "good");
			StartAsked = null;
		} else if (Engine.LastRefusal(asked) is { } why) {
			// the engine's own words begin "not started: " already
			Say(WindowWords.Format("Not started: {0}", WithTodo(why.StartsWith("not started: ", StringComparison.Ordinal) ? why["not started: ".Length..] : why)), "bad");
			StartAsked = null;
		} else if (DateTime.Now - asked is var since && since > TimeSpan.FromSeconds(20) && (!EngineAlive(_startPid, asked) || since > TimeSpan.FromMinutes(15))) {
			// (its record or its refusal is written before it ends, and read here within a quarter of a minute: neither will come)
			Say(NoReason(Files.FreeOn(AppPaths.Runs), AppPaths.Runs), "bad");
			StartAsked = null;
		}
	}

	// a start that ended with no word: on a full disk it could write none
	public static string NoReason(long? a_free, string a_runs) => a_free < 5 * 1024 * 1024
		? WindowWords.Format("The run did not start - nothing was changed. The disk of the program's data ({0}) is full: free some room on it, then start again.", Path.GetPathRoot(Path.GetFullPath(a_runs)))
		: WindowWords.Word("The run did not start and gave no reason - nothing was changed. Press Check (F5) to see what is wrong.");

	// a refusal with what to do about it, when the catalog knows
	static string WithTodo(string a_why) => Explain.For("", a_why) is { } a ? $"{WindowWords.Refusal(a_why)}. {Explain.ToDo(a, WindowWords.F)}" : WindowWords.Refusal(a_why);

	// the last run again, from the step it stopped at, to where it ended: the very steps previewed are the ones started
	Task RunRetry()
	{
		if (_run == null || Retry.Request(_run, AppPaths.Data) is not { } req) {
			return Task.CompletedTask;
		}
		return StartWith(null, req.From, req.Until);
	}

	void StopAfter()
	{
		if (Engine.Active() is { } j) {
			if (Send(j, "stop after")) {
				Say(StopAfterSaid, "warn");
			}
		} else {
			Say("No run is going.", "");
		}
	}

	void StopNow()
	{
		if (Engine.Active() is { } j) {
			if (Send(j, "stop")) {
				Say(StopNowSaid, "warn");
			}
		} else {
			Say("No run is going.", "");
		}
	}

	void Continue()
	{
		if (Engine.Active() is { } j) {
			if (Send(j, "continue")) {
				Waiting = "";
			}
		} else {
			Say("No run is waiting.", "");
		}
	}

	// the run reads its commands from a file in its folder; one that could not be written there is said, to press again
	bool Send(Journal a_run, string a_command)
	{
		if (TrySend(a_run.Folder, a_command) is { } why) {
			Say(WindowWords.Format("The run did not get that: {0} - press it again.", WindowWords.Reason(why)), "bad");
			return false;
		}
		return true;
	}

	// null when the command is in the run's folder, else why not
	public static string? TrySend(string a_runFolder, string a_command)
	{
		try {
			Commands.Send(a_runFolder, a_command);
			return null;
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			return e.Message;
		}
	}

	// a web page in the player's browser; null when it opened, else why not
	public static string? OpenPage(string a_url)
	{
		try {
			Process.Start(new ProcessStartInfo(a_url) { UseShellExecute = true })?.Dispose();
			return null;
		} catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) {
			return e.Message;
		}
	}

	public bool Restoring { get; private set => Set(ref field, value); }

	async Task Restore()
	{
		Journal? j;
		try {
			j = Engine.Interrupted();
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			Say(RecordsUnread(WindowWords.Word("Not changed"), e), "bad");
			return;
		}
		if (j == null || Restoring) {
			return;
		}
		// a start of Mod Organizer Windows never answered: nothing on the PC can tell whether it will still come, so the player
		// says whether it has settled before anything is written
		var settled = false;
		if (Runner.AsksAboutALateStart(j) && j.UnansweredStartAt is { } late) {
			var when = late.ToLocalTime().ToString("HH:mm", System.Globalization.CultureInfo.CurrentCulture);
			if (ConfirmRun == null || !ConfirmRun("Has Mod Organizer come up?",
				WindowWords.F($"Windows did not answer a start of Mod Organizer that the interrupted run asked for at {when}, so Mod Organizer could still come up. If it is open, it is closed before anything is written. Put the profile back now?"),
				"Put it back now")) {
				Say("Not put back - nothing was changed.", "");
				return;
			}
			settled = true;
		}
		Restoring = true;
		Say("Putting the profile back ...", "warn");
		using var hand = Working(WindowWords.Word("the profile is being put back"));
		// its own copy: the records the window reads are shared with the next look
		try {
			var r = await Task.Run(() => Runner.Restore(Journal.Load(j.Folder), settled));
			Say(Ending(r.Verdict), r.State == RunState.Restored ? "good" : "bad");
		} catch (Exception e) {
			Say(WindowWords.Format("Could not finish putting it back: {0} - press the button again once the file is free.", WindowWords.Reason(e.Message)), "bad");
		} finally {
			Restoring = false;
		}
		// (off the window's thread, as every other look: it reads Windows' process list and the run records)
		await PollAsync();
		LoadHistory();
	}

	// the setup's last run undone, from History (its own copy of the record, as Restore)
	public async Task Undo(string a_folder)
	{
		if (Restoring) {
			return;
		}
		Restoring = true;
		Say("Undoing the run ...", "warn");
		using var hand = Working(WindowWords.Word("the run is being undone"));
		try {
			var r = await Task.Run(() => Runner.Undo(Journal.Load(a_folder))).ConfigureAwait(true);
			Say(Ending(r.Verdict), r.State == RunState.Restored ? "good" : "bad");
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException or InvalidDataException or System.Text.Json.JsonException) {
			Say(WindowWords.Format("The run could not be undone: {0}", WindowWords.Reason(e.Message)), "bad");
		} finally {
			Restoring = false;
		}
		// (off the window's thread, as every other look: it reads Windows' process list and the run records)
		await PollAsync();
		LoadHistory();
		_ = LoadLastRuns();
	}

	bool _checking;

	async Task Check()
	{
		if (_checking || Setup == null) {
			return;
		}
		_checking = true;
		Issues.Clear();
		Say("Checking every tool and setting ...", "");
		// the setup as it stands at this moment, for the check's own thread, and the count of its changes: the setup shown can
		// be changed while the check reads (a step set to use its old output during a check of that very tool)
		var setup = Setup.Clone();
		var edits = _setupEdits;
		try {
			var found = await Task.Run(() => Preflight.Whole(setup));
			// another setup was picked while this one was being checked, or this one was changed: the findings are for a setup that
			// is no longer the one shown, and "checked" is not true of it either
			if (edits != _setupEdits || !StillShown(setup.File, Setup?.File)) {
				return;
			}
			ShowFound(found);
		} catch (Exception e) {
			Say(WindowWords.Format("The check could not finish: {0}", WindowWords.Reason(e.Message)), "bad");
		} finally {
			_checking = false;
		}
	}

	void ShowFound(IReadOnlyCollection<ToolRunner.Steps.Issue> a_found)
	{
		foreach (var i in a_found) {
			var todo = i.Blocking && Explain.For(i.Step, i.Text) is { } a ? "\n      " + Explain.ToDo(a, WindowWords.F) : "";
			Issues.Add($"{(i.Blocking ? Theme.Glyph("IssueBlocks") : Theme.Glyph("IssueNote"))}  {(i.Step == "" ? "" : StepCatalog.Name(i.Step) + ": ")}{WindowWords.Reason(i.Text)}{todo}");
		}
		var blocks = a_found.Count(i => i.Blocking);
		_checkedClean = blocks == 0;
		ShowGuide();
		Say(blocks > 0 ? WindowWords.F($"{blocks} thing(s) would stop the run.") : a_found.Count > 0 ? WindowWords.Word("Ready - with notes.") : WindowWords.Word("Ready - everything checks out."), blocks > 0 ? "bad" : "good");
	}

	// the page's pictures: what a check of the made-up setup found
	public void DemoCheck(params ToolRunner.Steps.Issue[] a_found)
	{
		Issues.Clear();
		ShowFound(a_found);
	}

	// Is the setup something was asked or edited for still the one the window shows? (by its file: the same setup read
	// again is the same setup)
	public static bool StillShown(string a_askedFor, string? a_shownNow) => string.Equals(a_askedFor, a_shownNow, StringComparison.OrdinalIgnoreCase);

	// a step switched on / off for the setup (saved at once)
	public async Task SetOn(StepRow a_row, bool a_on)
	{
		using var editing = Editing();
		if (Setup is not { } setup || setup.Root["steps"] is not JsonArray arr) {
			return;
		}
		// a hidden step listed by "Show hidden steps" is out of every run: its switch is not the way to change that
		if (a_row.Hidden) {
			a_row.On = !a_on;
			Say(WindowWords.F($"{a_row.Name} is hidden: show it again first (right-click it)."), "warn");
			return;
		}
		if (await NotNow(WindowWords.Word("Not changed")) is { } why) {
			a_row.On = !a_on;
			Say(why, "bad");
			return;
		}
		// (another setup picked meanwhile: its rows are other rows, and nothing of this click lands in it)
		if (!ReferenceEquals(Setup, setup) || !Steps.Contains(a_row)) {
			return;
		}
		var mine = arr.OfType<JsonObject>().Where(o => Setup.Str(o, "step") == a_row.Key).ToList();
		var before = mine.Select(o => o["on"]?.DeepClone()).ToList();
		foreach (var o in mine) {
			o["on"] = a_on;
		}
		if (!await SaveSetup()) {
			// the file holds the step as it was: so does the setup shown again, and its row
			for (var i = 0; i < mine.Count; ++i) {
				if (before[i] != null) {
					mine[i]["on"] = before[i];
				} else {
					mine[i].Remove("on");
				}
			}
			if (Steps.Contains(a_row)) {
				a_row.On = !a_on;
			}
			// (a plan worked out while the save was on its way holds the switch that was not kept)
			_ = LoadPlan();
			return;
		}
		if (!ReferenceEquals(Setup, setup)) {
			return;
		}
		// (a step that is off uses nothing: its "uses its old output" line goes with the tick and comes back with it)
		MarkLeftOut();
		Estimate();
		// the last check's findings were for the other set of steps
		Issues.Clear();
	}

	// the order the setup would have with a step at another place (a_to: its place in the list afterwards); the warnings it would break
	// (empty = fine)
	public List<string> WarningsIfMovedTo(StepRow a_row, int a_to)
	{
		// each row keeps its own tick: a step listed twice is two rows, and the moved one is this very row (a hidden one runs
		// not, so it breaks no order rule; it keeps its place)
		var rows = Steps.Select(s => (s.Key, On: s.On && !s.Hidden)).ToList();
		var i = Steps.IndexOf(a_row);
		if (i < 0 || a_to < 0 || a_to >= rows.Count || a_to == i) {
			return [];
		}
		var before = StepCatalog.OrderBreaks(rows.Where(r => r.On).Select(r => r.Key).ToList()).ToHashSet();
		var moved = rows[i];
		rows.RemoveAt(i);
		rows.Insert(a_to, moved);
		var on = rows.Where(r => r.On).Select(r => r.Key).ToList();
		// (the steps keep their names; the rule's reason is said in the window's language)
		return [.. StepCatalog.OrderBreaks(on).Where(b => !before.Contains(b))
			.Select(b => WindowWords.Format(StepCatalog.RunsAfter, StepCatalog.Name(b.Before), StepCatalog.Name(b.After), WindowWords.Word(b.Why)))];
	}

	void Renumber()
	{
		var n = 0;
		foreach (var s in Steps) {
			s.Number = ++n;
		}
	}

	public Task Move(StepRow a_row, int a_delta) => MoveTo(a_row, Steps.IndexOf(a_row) + a_delta);

	public async Task MoveTo(StepRow a_row, int a_to)
	{
		using var editing = Editing();
		if (Setup is not { } setup || setup.Root["steps"] is not JsonArray arr) {
			return;
		}
		if (await NotNow(WindowWords.Word("Not moved")) is { } why) {
			Say(why, "bad");
			return;
		}
		if (!ReferenceEquals(Setup, setup)) {
			return;
		}
		var i = Steps.IndexOf(a_row);
		var j = a_to;
		if (i < 0 || j < 0 || j >= Steps.Count || j == i) {
			return;
		}
		// the file's own places of the rows, in the list's order (the list shows exactly the entries that name a step; one that
		// names none keeps its place, and a step listed twice moves the very entry its row shows)
		var items = arr.ToList();
		var shown = Enumerable.Range(0, items.Count).Where(x => items[x] is JsonObject o && Setup.Str(o, "step") != null).ToList();
		if (shown.Count != Steps.Count) {
			return;
		}
		// the step entries in their new order, written back into the very places step entries stood in
		var entries = shown.Select(x => items[x]).ToList();
		var entry = entries[i];
		entries.RemoveAt(i);
		entries.Insert(j, entry);
		for (var k = 0; k < shown.Count; ++k) {
			items[shown[k]] = entries[k];
		}
		// the setup's own order as it stood, to go back to when the new one cannot be saved
		var asItWas = arr.ToList();
		arr.Clear();
		foreach (var it in items) {
			arr.Add(it);
		}
		if (!await SaveSetup()) {
			// The file holds the old order, and a run reads the file: the setup shown goes back to it and the list stays
			// as it is drawn - never a list in one order over a file in another
			arr.Clear();
			foreach (var it in asItWas) {
				arr.Add(it);
			}
			_ = LoadPlan();
			return;
		}
		// the rows move once the new order is in the file (another setup picked meanwhile shows its own rows: nothing moves)
		if (!ReferenceEquals(Setup, setup) || Steps.IndexOf(a_row) != i || j >= Steps.Count) {
			return;
		}
		Steps.Move(i, j);
		Renumber();
		SelectedStep = a_row;
		// (nor do the last check's findings about the order stand)
		Issues.Clear();
		// (the plan names the steps in their order)
		_ = LoadPlan();
	}

	// a change to the setup shown is on its way into its file (the next change waits for it: NotNow)
	public bool Saving { get; private set; }

	// the setup shown is being renamed: its file moves, and no change or save may land in the old one meanwhile - held
	// from before the last save is waited for until the renamed setup is shown
	public bool Renaming { get; set; }

	// the program's data folder is being moved (Settings > Keep data through updates): no setup is written or started meanwhile,
	// so nothing lands in the folder being copied
	public bool MovingData { get; set; }

	// a setup is being copied: the data move waits for it, as for a setup's own save
	public bool CopyingSetup { get; set; }

	// a shared copy of a setup is being written into the data folder: the data move waits for it too
	public bool SharingSetup { get; set; }

	// why a setup may not be written or started at this moment (null: it may)
	public string? WhyNotWriting(string a_not) => NotYetSaved(a_not);

	// The write of a setup that is under way (finished when none is). A window that closes waits for it, and so does the
	// program's end: a change the window took is in the file before the program is gone
	public static Task PendingSetupSave { get; private set; } = Task.CompletedTask;

	// The step edits under way, each from its first look (NotNow) to its save: a window that closes waits for them as for the
	// save, so a click whose check was still on its way is in the file before the program ends
	static int _editsOpen;
	static TaskCompletionSource _editsDone = NoEdits();
	public static Task PendingEdits => _editsDone.Task;

	static TaskCompletionSource NoEdits()
	{
		var t = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		t.SetResult();
		return t;
	}

	static EditMark Editing()
	{
		if (_editsOpen++ == 0) {
			_editsDone = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		}
		return new EditMark();
	}

	sealed class EditMark : IDisposable
	{
		public void Dispose()
		{
			if (--_editsOpen == 0) {
				_editsDone.TrySetResult();
			}
		}
	}

	// A setup's text written to its file, with the data's write lock held: a move of the data folder by this or another copy
	// of the program finishes first, and a write after it - into a folder that moved, or is gone - is refused, never made in
	// the old place. Null when written; else why not
	// a_changed: whether the file was changed outside meanwhile, looked at with the lock held - of two windows saving at once
	// the second finds the first one's change
	public static string? WriteSetup(string a_data, string a_file, string a_text, string a_copies, Func<bool>? a_changed = null)
	{
		using var writes = DataFolder.HoldWrites();
		return DataFolder.WhyNotWritable(a_data) ?? (a_changed?.Invoke() == true ? Setup.ChangedOutsideText : Setup.WriteKeepingACopy(a_file, a_text, a_copies));
	}

	// The setup shown, written to its file - away from the window's own thread, where the copy into "Setup backups", the
	// tidying of older copies and the write itself held up every click on a slow disk. Its text is made here (memory
	// only); one save at a time, and while one is on its way the setup is not changed again, so what is shown and what is
	// being written never part ways. Says how it went; true when the file holds the setup
	// a save's answer when a run turned out to be using the setup: nothing was written
	public const string InUse = "\u0000in use";

	// Written only when no run is known to use the setup. Run records that cannot be read say nothing of that: a refused save like
	// any other, so the caller takes its change back out of the setup shown
	public static string? WriteUnlessInUse(Func<Journal?> a_active, string a_data, string a_file, string a_text, string a_copies, Func<bool>? a_changed = null)
	{
		try {
			if (a_active() is { } j && string.Equals(j.SetupFile, a_file, StringComparison.OrdinalIgnoreCase)) {
				return InUse;
			}
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			return Reasons.Of(Reasons.RecordsUnread, e.Message);
		}
		return WriteSetup(a_data, a_file, a_text, a_copies, a_changed);
	}

	public async Task<bool> SaveSetup()
	{
		if (Setup is not { } setup) {
			return false;
		}
		if (NotYetSaved(WindowWords.Word("Not saved")) is { } notNow) {
			Say(notNow, "bad");
			return false;
		}
		// The text is taken and the save marked as under way at once, before anything is waited for: a change made meanwhile is
		// refused (NotYetSaved) instead of riding along in this write. The look at the run records and the write are one task
		// on a worker, known as the save under way before either begins: the program's end waits for all of it
		var (file, text) = (setup.File, setup.Text());
		var data = AppPaths.Data;
		var copies = Path.Combine(data, "Setup backups");
		Saving = true;
		// what a check that is under way finds is for the setup as it was before this change
		++_setupEdits;
		string? why;
		try {
			// (with the data's write lock: a move of the data folder by this or another copy of the program finishes first, and a
			// save after it would land in a folder that is no longer the data's)
			var save = Task.Run(() => WriteUnlessInUse(() => Engine.Active(), data, file, text, copies, setup.ChangedOutside));
			PendingSetupSave = save;
			why = await save;
		} finally {
			Saving = false;
		}
		if (why == InUse) {
			Say(InUseText(WindowWords.Word("Not saved")), "bad");
			++_setupEdits;
			return false;
		}
		Say(why == null ? WindowWords.Word("Saved.") : WindowWords.Format("Not saved: {0}", WindowWords.Reason(why)), why == null ? "good" : "bad");
		if (why != null) {
			// The caller takes the change back out of the setup shown. A check that began while the change stood in memory
			// read a setup that is now neither shown nor saved: its findings are not this setup's either
			++_setupEdits;
			if (why == Setup.ChangedOutsideText) {
				_ = ReadAgain(file);
			}
		} else {
			setup.OnFile = text;
		}
		if (why == null && !ReferenceEquals(Setup, setup) && StillShown(file, Setup?.File)) {
			// This setup was picked away and picked again while it was being written: what is shown was read from the file as
			// it stood before the write. Read again, with what was saved - shown stale, the next change would have written
			// the old values back over this one
			LoadSteps();
		}
		return why == null;
	}

	// the setup read from its file as it is now, once whoever asked for the save has taken its change back out
	async Task ReadAgain(string a_file)
	{
		await Task.Yield();
		if (!Saving && StillShown(a_file, Setup?.File)) {
			LoadSteps();
		}
	}

	// each step's usual minutes - the made-up run of the pictures only
	internal static readonly Dictionary<string, double> DemoMinutes = new() {
		["shaders"] = 28, ["cleansave"] = 7.5, ["synthesis"] = 1.3, ["landscapefixer"] = 9, ["pgpatcher"] = 4,
		["xlodgen"] = 17.5, ["acmos"] = 1.5, ["grass"] = 0.8, ["treelodgen"] = 2.3, ["texgen"] = 5.5, ["dyndolod"] = 24, ["anvillod"] = 24, ["easylod"] = 8,
		["pandora"] = 0.5, ["nemesis"] = 1.5, ["playsave"] = 7,
	};

	// when the made-up run began, and how long each of its steps took (a cache that is current is looked at and left as it is: seconds)
	internal static readonly DateTime DemoStart = new(2026, 10, 27, 21, 2, 10);
	internal static TimeSpan DemoTook(string a_step) => a_step == "shaders" ? TimeSpan.FromSeconds(8) : TimeSpan.FromMinutes(a_step == "xlodgen" ? 17.2 : DemoMinutes.GetValueOrDefault(a_step, 5));
	internal static readonly string[] DemoTools = ["landscapefixer", "pgpatcher", "xlodgen", "texgen", "dyndolod"];
	internal const string DemoCurrent = "    the Community Shaders cache is current (nothing it depends on changed) - not rebuilt";

	// a made-up run for the off-screen pictures (--snapshot, --page): a guided in-game step, or a run in progress that a_frame
	// moves on a minute at a time (xLODGen working; from frame 6 it is done and ACMOS works)
	public void Demo(bool a_waiting, int a_frame = 0) =>
		DemoAt(a_waiting ? "cleansave" : a_frame >= 6 ? "acmos" : "xlodgen", a_waiting ? 1.2 : a_frame >= 6 ? 0.3 + (a_frame - 6) * 0.5 : 9 + a_frame, a_waiting);

	// what that run says a step is at (game steps and a cache that is current say nothing of their own here)
	static string DemoDoing(StepRow a_s) => a_s.Key switch {
		"synthesis" => WindowWords.Word(Doings.SynthesisRuns), "xlodgen" => WindowWords.Word(Doings.Terrain), "acmos" => WindowWords.Word(Doings.Roads),
		"grass" => WindowWords.Word(Doings.GrassByTool), "treelodgen" => WindowWords.Word(Doings.Trees), "pgpatcher" => WindowWords.Format(Doings.Patches, a_s.Name),
		"texgen" or "dyndolod" => WindowWords.Format(Doings.Generates, a_s.Name), "pandora" => WindowWords.Format(Doings.Behaviours, a_s.Name),
		"landscapefixer" => WindowWords.Format(Doings.Works, a_s.Name), _ => "" };

	// that run with this step at work, so many minutes into it (null: half way)
	public void DemoAt(string a_step, double? a_minutes = null, bool a_waiting = false)
	{
		IsRunning = true;
		Message = "";
		ClearLastRuns();
		// a setup without that step shows nothing running (never another step under its text)
		var cur = Steps.ToList().FindIndex(s => s.Key == a_step);
		double Usual(StepRow a_s) => DemoMinutes.GetValueOrDefault(a_s.Key, 5);
		var log = new List<string>();
		void Line(double a_min, string a_text) => log.Add($"{DemoStart.AddMinutes(a_min).ToString("HH:mm:ss", InvariantCulture)}  {a_text}");
		Line(0, $"Tool Runner - {SelectedSetup?.Name} (profile {Setup?.Profile}), {Steps.Count(s => s.On)} steps");
		Line(0.1, "every output switched off - each back on once its tool rebuilt it");
		double spent = 0.2, now = 0, left = 0;
		for (var i = 0; i < Steps.Count; i++) {
			var s = Steps[i];
			s.Usual = Short(TimeSpan.FromMinutes(Usual(s)));
			s.Note = "";
			s.Elapsed = "";
			s.IsCurrent = i == cur;
			if (i < cur) {
				var took = DemoTook(s.Key);
				s.State = StepState.Done;
				s.Elapsed = Short(took);
				Line(spent, $"=== {s.Name} ===");
				if (s.Key == "shaders") {
					Line(spent, DemoCurrent);
				} else if (s.Key == "cleansave") {
					// a warning as the log shows one (the pictures show its color)
					Line(spent + 2.1, RunLog.MarkOf(Level.Warn) + "the followers could not be read before the teleport: DevBench did not answer in time");
				}
				spent += took.TotalMinutes;
				Line(spent, $"=== {s.Name} done in {Times.Took(took)} ===");
			} else if (i == cur) {
				now = a_minutes ?? DemoTook(s.Key).TotalMinutes / 2;
				s.State = StepState.Running;
				s.Elapsed = Short(TimeSpan.FromMinutes(now));
				Line(spent, $"=== {(a_waiting ? "the clean save, first half: to QASmoke with the profile as it is" : s.Name)} ===");
				if (s.Key == "shaders") {
					Line(spent, DemoCurrent);
				} else if (s.Key == "xlodgen") {
					Line(spent + 0.2, "    running xLODGenx64 through Mod Organizer");
					Line(spent + 0.8, "    the worldspace list: 17 worldspace(s) offered");
					Line(spent + 0.9, "    worldspaces: 17 of 17 ticked");
				}
				left += Math.Max(0, DemoTook(s.Key).TotalMinutes - now);
				spent += now;
			} else {
				s.State = StepState.Pending;
				left += s.On ? DemoTook(s.Key).TotalMinutes : 0;
			}
		}
		NowTitle = cur >= 0 ? Steps[cur].Name : WindowWords.Word("Getting ready");
		Waiting = a_waiting ? WindowWords.Asked(Asks.Lines(Asks.LoadNewest, Asks.Settle, Asks.DynDolodOff, Asks.NotePlace, Asks.Of(Asks.GoToCell, "QASmoke"), Asks.SaveThere, Asks.QuitAndDone)) : "";
		NowActivity = a_waiting || cur < 0 ? "" : DemoDoing(Steps[cur]);
		ProgressKnown = !a_waiting && cur >= 0;
		Progress = Math.Min(0.97, now / DemoTook(a_step).TotalMinutes);
		Clock = Took(TimeSpan.FromMinutes(spent));
		// (in the window's words, as a run says them: the pictures in another language show what a player sees)
		Left = WindowWords.Format("about {0} left", Long(TimeSpan.FromMinutes(left)));
		LeftShort = Long(TimeSpan.FromMinutes(left));
		LeftAtLeast = false;
		RunProgress = cur < 0 ? 0 : (cur + Progress) / Steps.Count;
		FinishAt = DoneAbout(DemoStart.AddMinutes(spent + left));
		Verdict = "";
		// (those four are started beside Mod Organizer, or not at all)
		Mo2Open = a_step is not ("shaders" or "acmos" or "grass" or "treelodgen");
		GameRunning = a_step is "cleansave" or "playsave";
		Summary = null;
		RetryFrom = "";
		WaitingInGame = true;
		StepOf = cur >= 0 ? WindowWords.F($"step {cur + 1} of {Steps.Count}") : "";
		Guide = [];
		ShowClose();
		LogChanged?.Invoke(string.Join("\n", log) + "\n", true);
	}

	// the off-screen pictures: the made-up run waits on the player's own Mod Organizer (no Done to press: it goes on by itself)
	public void DemoWaitsOutside()
	{
		Demo(false);
		WaitingInGame = false;
		Waiting = WindowWords.Asked(Asks.CloseTheirs);
		NowActivity = "";
	}

	// the off-screen pictures: the made-up run ended - finished, or stopped by a problem at DynDOLOD - with its summary. a_from: the
	// run after that one, begun again from this step
	public void DemoEnded(bool a_failed, string? a_from = null)
	{
		Demo(false, 9);
		var start = a_from == null ? DemoStart : DemoStart.AddMinutes(75);
		var at = start.AddMinutes(0.2);
		var j = new Journal { SetupName = SelectedSetup?.Name ?? "", Started = start, State = a_failed ? RunState.Failed : RunState.Finished,
			BackupDir = $@"D:\Backups\{start.ToString("yyyy-MM-dd HH-mm-ss", InvariantCulture)} {SelectedSetup?.Name}" };
		var ran = Steps.Where(s => s.On).SkipWhile(s => a_from != null && s.Key != a_from).ToList();
		var log = new List<string>();
		void Line(DateTime a_at, string a_text) => log.Add($"{a_at.ToString("HH:mm:ss", InvariantCulture)}  {a_text}");
		Line(start, $"Tool Runner - {SelectedSetup?.Name} (profile {Setup?.Profile}), {(a_from == null ? "" : $"from {StepCatalog.Name(a_from)}: ")}{ran.Count} steps");
		if (a_from == null) {
			Line(start.AddMinutes(0.1), "every output switched off - each back on once its tool rebuilt it");
		}
		foreach (var s in Steps.Except(ran)) {
			(s.State, s.IsCurrent, s.Elapsed) = (null, false, "");
		}
		foreach (var s in ran) {
			var failedHere = a_failed && s.Key == "dyndolod";
			var after = a_failed && j.Steps.Any(r => r.State == StepState.Failed);
			var took = DemoTook(s.Key) * (failedHere ? 0.4 : 1);
			if (!after) {
				Line(at, $"=== {s.Name} ===");
				if (s.Key == "shaders") {
					Line(at, DemoCurrent);
				}
				Line(at + took, failedHere ? RunLog.MarkOf(Level.Error) + "DynDOLOD reported an error: Out of memory" : $"=== {s.Name} done in {Times.Took(took)} ===");
			}
			var output = s.Key is "shaders" or "cleansave" or "playsave" ? null : s.Name + " Output";
			j.Steps.Add(new StepRecord { Key = s.Key, Name = s.Name, State = after ? StepState.Skipped : failedHere ? StepState.Failed : StepState.Done, Started = after ? null : at,
				Ended = after ? null : at + took, Output = output, OutputBytes = after || failedHere || output == null ? null : (long)(DemoMinutes.GetValueOrDefault(s.Key, 5) * 0.9 * (1L << 30)),
				Note = failedHere ? "DynDOLOD reported an error: Out of memory" : "" });
			if (!after && !failedHere && output != null) {
				j.Built.Add(output);
				j.Parked.Add(new ParkRecord { Step = s.Key, Mod = output, Replaced = true });
			}
			if (!after) {
				at += took;
			}
			s.IsCurrent = false;
			s.State = j.Steps[^1].State;
			s.Elapsed = after ? "" : Short(took);
			s.Note = WindowWords.Reason(j.Steps[^1].Note);
		}
		j.Ended = at;
		j.Verdict = a_failed ? Verdicts.Stopped("DynDOLOD", null, "DynDOLOD reported an error: Out of memory")
			: Verdicts.Finished(j.Steps.Count, at - start);
		IsRunning = false;
		NowTitle = WindowWords.Word(a_failed ? "Stopped by a problem" : "Finished");
		NowActivity = "";
		Waiting = "";
		StepOf = "";
		Clock = Took(at - start);
		Left = LeftShort = FinishAt = "";
		RunProgress = a_failed ? j.Steps.Count(s => s.State == StepState.Done) / (double)j.Steps.Count : 1;
		Verdict = Ending(j.Verdict);
		VerdictKind = a_failed ? "bad" : "good";
		RetryFrom = a_failed ? "dyndolod" : "";
		Summary = RunSummary.Of(j, WindowWords.F, Took);
		Mo2Open = GameRunning = false;
		Guide = [];
		ShowClose();
		// written as the run's own log writes it: each line after its time, with its mark
		foreach (var l in RunSummary.Of(j).Marked()) {
			Line(at, RunLog.MarkOf(l.Level) + l.Text);
		}
		LogChanged?.Invoke(string.Join("\n", log) + "\n", true);
	}

	// the off-screen pictures: the window as a first start shows it (no setup made yet)
	public void DemoFirstStart()
	{
		DemoReady();
		Steps.Clear();
		EstimateText = "";
		_estimate = TimeSpan.Zero;
		Plan = [];
		RingChanged();
		OnPropertyChanged(nameof(CanStart));
		OnPropertyChanged(nameof(CanRun));
		Summary = null;
		RetryFrom = "";
		NowActivity = WindowWords.Word("Make a setup first (New setup).");
		Guide = FirstSteps(false, false, false);
	}

	// the page's pictures (--page): the dashboard with real-looking usual times, nothing running
	public void DemoReady()
	{
		_usual = Steps.ToDictionary(s => s.Key, s => TimeSpan.FromMinutes(DemoMinutes.GetValueOrDefault(s.Key, 5)));
		ClearLastRuns();
		RetryFrom = "";
		foreach (var s in Steps) {
			s.Usual = Short(_usual[s.Key]);
			s.IsCurrent = false;
			s.State = null;
			s.Elapsed = "";
			s.Note = "";
		}
		Estimate();
		ShowReady();
		Waiting = "";
		Clock = Left = LeftShort = FinishAt = Verdict = "";
		Progress = 0;
		Mo2Open = false;
		GameRunning = false;
		Message = "";
		Plan = DemoPlan();
		ShowGuide();
		ShowClose();
		LogChanged?.Invoke("", true);
	}

	// the off-screen pictures changed a row's "uses its old output" by hand: the button's words, the estimate and the plan follow
	public void DemoRefreshOld()
	{
		OnPropertyChanged(nameof(UseOldLabel));
		Plan = DemoPlan();
		Estimate();
		ShowReady();
	}

	// the made-up runs of the pictures carry no last runs (a load still going is dropped)
	void ClearLastRuns()
	{
		++_lastLoad;
		_lastDetail = [];
		_outOfDate = "";
		foreach (var s in Steps) {
			s.LastRun = "";
			s.LastKind = "";
		}
		ShowLastCard();
	}

	// the page's pictures (--page): past runs of a made-up setup; their logs are written by the caller into each Folder
	public void DemoHistory(IEnumerable<HistoryRow> a_rows)
	{
		History.Clear();
		foreach (var r in a_rows) {
			History.Add(r);
		}
	}

	// a folder shown in Explorer; why not, when it is not there or Windows did not open it (null: it opened)
	public static string? OpenFolder(string a_dir)
	{
		if (!Directory.Exists(a_dir)) {
			return Reasons.Of(Reasons.NotThereYet, a_dir);
		}
		try {
			if (Wine.Here) {
				PlayersOwn(a_dir);
			} else {
				Explorer("\"" + a_dir + "\"");
			}
			return null;
		} catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) {
			return e.Message;
		}
	}

	// a file shown in its folder, picked; null = shown, else why not
	public static string? ShowFile(string a_file)
	{
		try {
			if (Wine.Here) {
				PlayersOwn(Path.GetDirectoryName(a_file)!);
			} else {
				Explorer($"/select,\"{a_file}\"");
			}
			return null;
		} catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) {
			return e.Message;
		}
	}

	// On Linux: the player's own file manager, by way of Wine's helper for that. Wine's "explorer" is a bare window that knows none of
	// their folders. (It can open a folder, not pick a file in it)
	static void PlayersOwn(string a_dir) =>
		Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "winebrowser.exe")) { UseShellExecute = false, ArgumentList = { new Uri(a_dir).AbsoluteUri } })?.Dispose();

	// (Windows' own, by its whole path: named alone, another program of that name could be found first)
	static void Explorer(string a_args) =>
		Process.Start(new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), a_args) { UseShellExecute = true })?.Dispose();
}
