// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace ToolRunner.App;

// One box, before a setup's first run and whenever wanted after: every tool of the setup that has a window of its own, each
// with a button that opens that window through
// Mod Organizer. The player sets the tool up there, saves and closes it, and its settings are kept with the setup and used
// for every run (ToolSettings.Learn - nothing of a tool's window is copied here). The box shows by itself before a setup's
// first run, and from "Tools" on the left of the window whenever a tool's settings are to be changed.
public static class ToolsDialog
{
	sealed class Row
	{
		public required string Step { get; init; }
		public required string Name { get; init; }
		public required TextBlock State { get; init; }
		public required Button Open { get; init; }
		public bool SetUp { get; set; }
		public bool CommandLineOnly { get; init; }
		public IReadOnlyList<string>? NotBuilt { get; set; }
		public string? AsksFor { get; init; }
	}

	// A tool whose earlier tools' outputs are not built yet cannot offer in its window what needs them (DynDOLOD's Grass LOD a
	// grass cache and TexGen's grass billboards): said on its row until it is set up again after a run has built them.
	// a_notBuilt: not built now; a_built: built now (both null: Mod Organizer could not be read, and nothing is said); a_learned:
	// what was not built when it was set up. "Built since" names only a tool still before it whose output is built now
	public static string Waits(IReadOnlyList<string>? a_notBuilt, IReadOnlyList<string>? a_built, ToolSettings.Learned? a_learned)
	{
		if (a_notBuilt == null) {
			return "";
		}
		if (a_notBuilt.Count > 0) {
			// (on a line of its own under the row's state)
			return "\n" + WindowWords.Format("Not built yet: {0}. Set it up again after a run has built them, so its window can use them.", string.Join(", ", a_notBuilt));
		}
		var since = a_learned?.NotBuilt.Where(n => a_built?.Contains(n, StringComparer.OrdinalIgnoreCase) == true).ToList() ?? [];
		return since.Count > 0 ? "\n" + WindowWords.Format("Built since it was set up: {0}. Set it up again so its window can use them.", string.Join(", ", since)) : "";
	}

	// what a tool's row says about it
	public static string StateOf(ToolSettings.Learned? a_learned, bool a_commandLineOnly = false) => a_learned == null
		? WindowWords.Word(a_commandLineOnly ? "not set up yet - runs with the step's command-line options only" : "not set up yet - runs with the settings the tool last saved")
		: WindowWords.F($"set up {Times.Stamp(a_learned.At.ToLocalTime(), false)} - every run uses those settings");

	// what it says once its window has closed. a_error: why its settings were not kept (null: they were)
	// a_commandLineOnly: a tool whose command line reads nothing of its window's file (FasterNGIO) - left as it is, a run gives it
	// the step's command-line options alone, never what its window last saved
	public static string AfterItsWindow(string a_name, ToolSettings.Learned? a_learned, string? a_error, bool a_commandLineOnly = false) =>
		a_learned != null ? WindowWords.F($"settings kept ({a_learned.Files.Count} settings file(s)) - every run uses them") :
		a_error != null && a_error.Contains(ToolSettings.SavedNothing, StringComparison.Ordinal)
			? a_commandLineOnly ? WindowWords.F($"{a_name} saved no settings: a run gives it the step's command-line options only")
				: WindowWords.F($"nothing to keep: {a_name} keeps no settings file, so every run starts it with what its window last had") :
		WindowWords.Format("not set up: {0}", a_error == null ? WindowWords.Word("its window gave no settings") : WindowWords.Reason(a_error));

	// what a tool's row says once its opening has ended, however it ended
	public static string Outcome(string a_name, ToolOpen.Result a_r, bool a_commandLineOnly = false) => a_r.How switch {
		ToolOpen.Ending.NotNow => WindowWords.F($"not opened: {WindowWords.Reason(a_r.Why ?? "")} - close it, then set {a_name} up"),
		ToolOpen.Ending.Stopped => a_r.Why is { } why ? WindowWords.Reason(why) : WindowWords.Word("stopped waiting"),
		_ => AfterItsWindow(a_name, a_r.Learned, a_r.Why, a_commandLineOnly),
	};

	public static string Capital(string a_text) => a_text.Length == 0 ? a_text : char.ToUpperInvariant(a_text[0]) + a_text[1..];

	// What is added when the mod a tool's window was started from could not be switched off again afterwards ("" when it
	// could, or there was none): the tool's settings may be kept all the same, and the mod is still ticked in the player's
	// profile - said where they look, never only in a log nobody is shown
	public static string StillOn(string? a_mod) => a_mod == null ? ""
		: WindowWords.F($" The mod \"{a_mod}\", switched on to open it, could not be switched off again: untick it in Mod Organizer (the next run, or the next tool set up here, switches it off too).");

	// true: go on (shown before a first run: the run starts); false: not now
	public static bool Run(MainWindow a_owner, MainViewModel a_vm, Setup a_setup, IReadOnlyList<ToolSettings.ToSet> a_tools, bool a_beforeFirstRun)
	{
		var w = Make(a_owner, a_vm, a_setup, a_tools, a_beforeFirstRun, out var went);
		w.ShowDialog();
		return went();
	}

	// the box itself (the off-screen pictures draw it without waiting on it)
	public static Window Make(MainWindow a_owner, MainViewModel a_vm, Setup a_setup, IReadOnlyList<ToolSettings.ToSet> a_tools, bool a_beforeFirstRun, out Func<bool> a_went)
	{
		var go = false;
		a_went = () => go;
		var room = Screens.WorkArea(a_owner);
		var w = new Window {
			Owner = a_owner, Title = "Set up the tools", Width = UiState.Fit(UiState.Number("tools.width"), 720, 480, room.Width),
			Height = UiState.Fit(UiState.Number("tools.height"), 560, 360, room.Height), MinWidth = UiState.Least(480, room.Width), MinHeight = UiState.Least(360, room.Height),
			WindowStartupLocation = WindowStartupLocation.CenterOwner, Background = Brushes2.Get("Panel"), Foreground = Brushes2.Get("Text"), ResizeMode = ResizeMode.CanResize,
			ShowInTaskbar = false, FontFamily = (System.Windows.Media.FontFamily)a_owner.FindResource("UiFont"), FontSize = (double)a_owner.FindResource("SizeBody"),
		};
		w.Closed += (_, _) => {
			if (w.WindowState == WindowState.Normal) {
				UiState.Set("tools.width", w.ActualWidth);
				UiState.Set("tools.height", w.ActualHeight);
			}
		};
		var dock = new DockPanel { Margin = new Thickness(22) };
		var top = new StackPanel();
		DockPanel.SetDock(top, Dock.Top);
		dock.Children.Add(top);
		top.Children.Add(new TextBlock { Text = "SET UP THE TOOLS", Style = (Style)a_owner.FindResource("H1"), Margin = new Thickness(0, 0, 0, 6), FontSize = (double)a_owner.FindResource("SizeHeading1") });
		top.Children.Add(new TextBlock {
			Text = (a_beforeFirstRun ? WindowWords.F($"\"{a_setup.Name}\" has not run yet. ") : "") + WindowWords.Word(
			       "Every tool has settings - which worlds it builds, presets, options. Open a tool here, set it up the way every run should use it, then save " +
			       "and close it: the settings are kept with this setup and used for every run. A tool left as it is runs with the settings it last saved. ") +
				WindowWords.Word("While a tool is open, the outputs of the tools before it are switched on, as in a run. ") +
				// FasterNGIO's command line reads nothing of its window's file: left as it is, it gets the step's options alone
				(a_tools.Any(t => t.CommandLineOnly && t.Learned == null) ? WindowWords.Word("FasterNGIO left as it is gets the step's command-line options only. ") : "") +
				// Pandora writes the patches ticked in its window only when a build of it has finished (its LaunchElementViewModel)
				(a_tools.Any(t => t.Step == "pandora") ? WindowWords.Word("Pandora keeps the ticked patches only once a Launch in it has finished. ") : "") + WindowWords.Word(a_beforeFirstRun ? "Tools, on the left of the window, opens this again any time." : "To change a tool's settings later, set it up again here."),
			Style = (Style)a_owner.FindResource("MutedText"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 14),
		});

		var bottom = new StackPanel();
		DockPanel.SetDock(bottom, Dock.Bottom);
		dock.Children.Add(bottom);
		var status = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0), Foreground = Brushes2.Get("Text") };
		bottom.Children.Add(status);
		// the folder a tool's window asks for, with a button that copies it: shown while that window is open
		var asks = new DockPanel { Margin = new Thickness(0, 10, 0, 0), Visibility = Visibility.Collapsed };
		var copyAsked = new Button { Content = "Copy the folder", Style = (Style)a_owner.FindResource("Ghost"), Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
		var asked = new TextBlock { TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Foreground = Brushes2.Get("Text") };
		DockPanel.SetDock(copyAsked, Dock.Right);
		asks.Children.Add(copyAsked);
		asks.Children.Add(asked);
		bottom.Children.Add(asks);
		var folderAsked = "";
		copyAsked.Click += (_, _) => {
			try {
				Clipboard.SetText(folderAsked);
			} catch (System.Runtime.InteropServices.ExternalException) {
				a_vm.Say("The clipboard is in use by another program - try again.", "warn");
			}
		};

		var rows = new List<Row>();
		var list = new StackPanel();
		foreach (var tool in a_tools) {
			var name = new TextBlock { Text = tool.Name, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
			var state = new TextBlock { Text = StateOf(tool.Learned, tool.CommandLineOnly) + Waits(tool.NotBuilt, tool.Built, tool.Learned), Style = (Style)a_owner.FindResource("MutedText"), TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center,
				Margin = new Thickness(12, 0, 12, 0) };
			var open = new Button { Content = WindowWords.Word(tool.Learned == null ? "Set it up" : "Set up again"), Style = (Style)a_owner.FindResource("Ghost"), VerticalAlignment = VerticalAlignment.Center,
				ToolTip = WindowWords.F($"Opens {tool.Name} through Mod Organizer (an open Mod Organizer stays open when it can)") };
			System.Windows.Automation.AutomationProperties.SetName(open, $"{open.Content}: {tool.Name}");
			var grid = new Grid { Margin = new Thickness(0, 4, 0, 4) };
			grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(200) });
			grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
			grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
			Grid.SetColumn(state, 1);
			Grid.SetColumn(open, 2);
			grid.Children.Add(name);
			grid.Children.Add(state);
			grid.Children.Add(open);
			list.Children.Add(grid);
			rows.Add(new Row { Step = tool.Step, Name = tool.Name, State = state, Open = open, SetUp = tool.Learned != null, CommandLineOnly = tool.CommandLineOnly, NotBuilt = tool.NotBuilt, AsksFor = tool.AsksFor });
		}
		if (rows.Count == 0) {
			list.Children.Add(new TextBlock { Text = "None of this setup's switched-on steps has a tool to set up.", TextWrapping = TextWrapping.Wrap });
		}

		var turn = new Button { Content = "Set up each in _turn", Style = (Style)a_owner.FindResource("Ghost"), Margin = new Thickness(0, 0, 10, 0),
			ToolTip = "Opens each tool that is not set up yet, one after the other: the next opens when the one before is closed" };
		var start = new Button { Content = a_beforeFirstRun ? "_Continue to the run" : "Close", Style = (Style)a_owner.FindResource("Primary"), Margin = new Thickness(0, 0, 10, 0), IsDefault = true,
			IsCancel = !a_beforeFirstRun };
		var notNow = new Button { Content = "Not now", Style = (Style)a_owner.FindResource("Ghost"), Margin = new Thickness(0, 0, 10, 0), IsCancel = true };

		// stops the wait for a tool (before its window is up, at once; after, on the player's word)
		var stop = new Button { Content = "_Stop waiting", Style = (Style)a_owner.FindResource("Ghost"), Margin = new Thickness(0, 0, 10, 0), Visibility = Visibility.Collapsed,
			ToolTip = "Gives up waiting for the tool: one not open yet is not opened; one already open stays open, but nothing it saves is kept" };

		// one tool's own window is open (or being opened), or a walk through several is under way
		var toolOpen = false;
		var walking = false;
		var stopWalk = false;
		// the opening under way, and whether the box is to close once it has stopped
		ToolOpen? opening = null;
		var openingName = WindowWords.Word("the tool");
		var closeAfter = false;
		// while a run goes its tools are the run's: they are set up when it is done
		bool InUse() => a_vm.IsRunning || a_vm.Starting;
		// Check, Dry run and Refresh (after a first run only): what they do starts once the box has really closed - a close the
		// player called off (a tool still open) starts nothing
		var after = new List<Button>();
		Action? afterClose = null;
		void Buttons()
		{
			var free = !toolOpen && !InUse();
			foreach (var r in rows) {
				r.Open.IsEnabled = free && !walking;
			}
			foreach (var b in after) {
				b.IsEnabled = free && !walking;
			}
			turn.IsEnabled = rows.Count > 0 && !InUse() && (walking ? !stopWalk : !toolOpen);
			start.IsEnabled = !toolOpen && !walking;
			notNow.IsEnabled = !toolOpen && !walking;
			stop.Visibility = toolOpen ? Visibility.Visible : Visibility.Collapsed;
			stop.IsEnabled = toolOpen && opening is { Stopping: false };
		}

		// the player gives up the wait: before the tool's window is up it simply stops; once it is up, only when they say so
		bool StopWaiting(string a_name)
		{
			if (opening is not { Stopping: false } o) {
				return opening != null;
			}
			if (!o.StopIfNotOpen() && !Ask.Show(w, WindowWords.F($"Stop waiting for {a_name}?"), WindowWords.F($"{a_name} is open. Its settings are kept once they are saved there and it is closed.") + "\n\n" +
				    WindowWords.F($"Once the waiting is stopped, {a_name} stays open, but nothing it saves is kept with this setup."), "Stop waiting", "Keep waiting")) {
				return false;
			}
			o.Stop();
			status.Text = o.Opened ? WindowWords.F($"Stopped waiting for {a_name}.") : WindowWords.F($"Stopping - {a_name} is not opened ...");
			A11y.Say(w, status.Text);
			Buttons();
			return true;
		}

		async Task SetUp(Row a_r)
		{
			toolOpen = true;
			using var o = new ToolOpen();
			opening = o;
			openingName = a_r.Name;
			Buttons();
			a_r.State.Text = WindowWords.F($"opening {a_r.Name} ...");
			status.Text = "";
			ToolOpen.Result result;
			// the main window stays until the tool is closed and its mod is switched off again (WorkInHand)
			using (a_owner.Working(WindowWords.F($"{a_r.Name} is open to set it up"))) {
				result = await o.Go(a_setup, a_r.Step,
					why => Ask.Show(w, WindowWords.F($"{a_r.Name} cannot open yet"), $"{Capital(WindowWords.Reason(why))}.\n\n" +
					                    WindowWords.F($"{a_r.Name} opens through Mod Organizer, and Mod Organizer is closed first - never while that is open. Close it and set the tool up again, or wait here: {a_r.Name} opens by itself once it has ended, and the waiting can be stopped at any time."),
					                    "Wait for it", "Not now"),
					line => w.Dispatcher.BeginInvoke(() => {
						// (a line that arrives after the opening ended never covers how it ended)
						if (opening == o) {
							a_r.State.Text = o.Opened ? WindowWords.F($"{a_r.Name} is open - set it up, save and close it ...") : line;
							if (o.Opened && !a_r.SetUp && a_r.AsksFor is { } folder && asks.Visibility != Visibility.Visible) {
								folderAsked = folder;
								asked.Text = WindowWords.F($"{a_r.Name} asks for an output location. This folder fits: {folder}");
								asks.Visibility = Visibility.Visible;
								A11y.Say(w, asked.Text);
							}
							Buttons();
						}
					}));
			}
			opening = null;
			asks.Visibility = Visibility.Collapsed;
			// (a FasterNGIO set up before keeps its learned settings when this window saved nothing: only one never set up gets the
			// step's options alone)
			// what the tool's window could not see is said as learning found it now, not as the box found it when it opened
			if (result.Learned is { } now) {
				a_r.NotBuilt = now.NotBuilt;
			}
			a_r.State.Text = Outcome(a_r.Name, result, a_r.CommandLineOnly && !a_r.SetUp) + StillOn(o.StillOn) + (result.Learned != null ? Waits(a_r.NotBuilt, null, null) : "");
			var learned = result.Learned;
			if (learned != null) {
				a_r.SetUp = true;
				a_r.Open.Content = WindowWords.Word("Set up again");
				System.Windows.Automation.AutomationProperties.SetName(a_r.Open, $"{a_r.Open.Content}: {a_r.Name}");
			}
			A11y.Say(w, $"{a_r.Name}: {a_r.State.Text}");
			toolOpen = false;
			if (result.How is ToolOpen.Ending.NotNow or ToolOpen.Ending.Stopped) {
				// a walk through the tools stops with the one the player did not wait for
				stopWalk = true;
			}
			Buttons();
			if (closeAfter) {
				walking = false;
				w.Close();
			}
		}

		stop.Click += (_, _) => StopWaiting(openingName);

		foreach (var r in rows) {
			r.Open.Click += async (_, _) => await SetUp(r);
		}
		turn.Click += async (_, _) => {
			if (walking) {
				stopWalk = true;
				turn.Content = WindowWords.Word("Stops after this one ...");
				Buttons();
				return;
			}
			var todo = rows.Where(r => !r.SetUp).ToList();
			if (todo.Count == 0) {
				status.Text = WindowWords.Word("Every tool is set up already. To change one, press Set up again beside it.");
				return;
			}
			walking = true;
			stopWalk = false;
			turn.Content = WindowWords.Word("Stop _after this one");
			foreach (var r in todo) {
				if (stopWalk) {
					break;
				}
				await SetUp(r);
			}
			walking = false;
			turn.Content = WindowWords.Word("Set up each in _turn");
			status.Text = WindowWords.Word(stopWalk ? "Stopped. The tools left are as they were." : "That was the last one.");
			A11y.Say(w, status.Text);
			Buttons();
		};
		start.Click += (_, _) => {
			go = a_beforeFirstRun;
			w.Close();
		};
		notNow.Click += (_, _) => w.Close();
		// Always closes: a wait for a tool not yet open is stopped and the box goes as soon as it has; a tool already open is asked
		// about first (its settings are kept only once it has closed), and on the player's word the box stops waiting and goes
		w.Closing += (_, e) => {
			if (!toolOpen) {
				return;
			}
			e.Cancel = true;
			afterClose = null;
			if (StopWaiting(openingName)) {
				stopWalk = true;
				closeAfter = true;
			}
		};

		var bar = new WrapPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 14, 0, 0) };
		bar.Children.Add(start);
		if (a_beforeFirstRun) {
			bar.Children.Add(notNow);
		}
		bar.Children.Add(turn);
		bar.Children.Add(stop);
		// Check, Dry run and Refresh: what is done with the tools once they are set up (not offered before a first run, which
		// checks by itself). Each closes the box; what it finds shows in the main window
		if (!a_beforeFirstRun) {
			var check = new Button { Content = "_Check", Style = (Style)a_owner.FindResource("Ghost"), Margin = new Thickness(0, 0, 10, 0),
				ToolTip = "Checks every tool and setting before a run (F5)" };
			var dry = new Button { Content = "Dr_y run", Style = (Style)a_owner.FindResource("Ghost"), Margin = new Thickness(0, 0, 10, 0),
				ToolTip = "Goes through everything a start would do. Nothing is started and nothing is changed (Ctrl+D)" };
			var refresh = new Button { Content = "_Refresh", Style = (Style)a_owner.FindResource("Ghost"), Margin = new Thickness(0, 0, 10, 0),
				ToolTip = "Reads Mod Organizer again: its profile, its mods and its list of programs" };
			void CloseThen(Action a_then)
			{
				afterClose = a_then;
				w.Close();
			}
			check.Click += (_, _) => CloseThen(() => a_vm.CheckCommand.Execute(null));
			dry.Click += (_, _) => CloseThen(() => a_vm.DryRunCommand.Execute(null));
			refresh.Click += (_, _) => CloseThen(async () => {
				await a_owner.RefreshFromMo2(false);
				// the box again, with the tools as Mod Organizer lists them now
				_ = a_owner.Dispatcher.BeginInvoke(a_owner.OpenTools);
			});
			after.AddRange([check, dry, refresh]);
			foreach (var b in after) {
				bar.Children.Add(b);
			}
			w.Closed += (_, _) => {
				var then = afterClose;
				afterClose = null;
				then?.Invoke();
			};
			// a run that starts or ends while the box is open greys or frees them
			void RunChanged(object? a_s, System.ComponentModel.PropertyChangedEventArgs a_e)
			{
				if (a_e.PropertyName is nameof(MainViewModel.IsRunning) or nameof(MainViewModel.Starting)) {
					Buttons();
				}
			}
			a_vm.PropertyChanged += RunChanged;
			w.Closed += (_, _) => a_vm.PropertyChanged -= RunChanged;
		}
		bottom.Children.Add(bar);
		if (InUse()) {
			status.Text = WindowWords.Word("A run is going: set its tools up when the run is done.");
		}
		Buttons();
		// (the scrolling region is what a screen reader meets as a pane of its own: it carries the name)
		var tools = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false, Content = list };
		System.Windows.Automation.AutomationProperties.SetName(tools, "The setup's tools");
		// a touchpad sends a notch in many small turns: they are added up, and the list moves once they make one
		var turned = 0;
		tools.PreviewMouseWheel += (_, e) => {
			if (tools.ScrollableHeight <= 0) {
				return;
			}
			e.Handled = true;
			turned = Notches(turned, e.Delta, out var notches);
			for (; notches != 0; notches -= Math.Sign(notches)) {
				WheelToRow(tools, list, notches);
			}
		};
		dock.Children.Add(tools);
		A11y.TabOrder(dock, top, tools, bottom);
		// (the work area of the monitor the box opened on, once it stands there: never the primary monitor's)
		w.Loaded += (_, _) => GrowToFit(w, tools, Screens.WorkArea(w));
		w.Content = new Border { Background = Brushes2.Get("Panel"), Child = dock };
		w.Loaded += (_, _) => A11y.Say(w, WindowWords.Word("Set up the tools") + ". " + (rows.Count == 0 ? WindowWords.Word("None of this setup's switched-on steps has a tool to set up.")
			: WindowWords.F($"{rows.Count} tool(s), {rows.Count(r => !r.SetUp)} not set up yet.")), true);
		return w;
	}

	// a_turned and one more turn of the wheel: the whole notches they make, and what is left over (a turn the other way starts anew)
	public static int Notches(int a_turned, int a_delta, out int a_notches)
	{
		var all = Math.Sign(a_turned) == -Math.Sign(a_delta) ? a_delta : a_turned + a_delta;
		a_notches = all / System.Windows.Input.Mouse.MouseWheelDeltaForOneLine;
		return all % System.Windows.Input.Mouse.MouseWheelDeltaForOneLine;
	}

	// The box opens tall enough to show every tool when the screen has room, so the list needs no scrolling; a box the screen
	// cannot fit keeps its height, and the list scrolls
	static void GrowToFit(Window a_box, ScrollViewer a_list, Rect a_room)
	{
		var over = a_list.ExtentHeight - a_list.ViewportHeight;
		if (over <= 0.5) {
			return;
		}
		a_box.Height = Math.Min(a_room.Height, a_box.ActualHeight + over);
		a_box.Top = Math.Max(a_room.Top, Math.Min(a_box.Top, a_room.Bottom - a_box.Height));
	}

	sealed class Glider
	{
		public required DispatcherTimer Timer { get; init; }
		public double To { get; set; }
	}

	// One wheel notch takes the list to the next row's top (or the one before), never leaving a row cut in half at the top, and
	// glides there unless Windows' animations are off. False: nothing to scroll, the wheel goes on as usual
	static bool WheelToRow(ScrollViewer a_view, Panel a_rows, int a_delta)
	{
		if (a_view.ScrollableHeight <= 0 || a_delta == 0) {
			return false;
		}
		var tops = a_rows.Children.OfType<FrameworkElement>().Where(r => r.IsVisible).Select(r => r.TranslatePoint(new Point(0, 0), a_rows).Y - r.Margin.Top).ToList();
		var from = a_view.Tag is Glider g ? g.To : a_view.VerticalOffset;
		var to = a_delta < 0 ? tops.Where(y => y > from + 1).DefaultIfEmpty(a_view.ScrollableHeight).Min() : tops.Where(y => y < from - 1).DefaultIfEmpty(0).Max();
		Glide(a_view, Math.Clamp(to, 0, a_view.ScrollableHeight));
		return true;
	}

	static void Glide(ScrollViewer a_view, double a_to)
	{
		if (a_view.Tag is Glider running) {
			running.Timer.Stop();
			a_view.Tag = null;
		}
		if (!SystemParameters.ClientAreaAnimation) {
			a_view.ScrollToVerticalOffset(a_to);
			// (taken at once: a wheel turned two notches asks for the second row from where the first one left the list)
			a_view.UpdateLayout();
			return;
		}
		var start = a_view.VerticalOffset;
		var watch = System.Diagnostics.Stopwatch.StartNew();
		var glider = new Glider { Timer = new DispatcherTimer(DispatcherPriority.Render, a_view.Dispatcher) { Interval = TimeSpan.FromMilliseconds(10) }, To = a_to };
		glider.Timer.Tick += (_, _) => {
			var t = Math.Min(1.0, watch.Elapsed.TotalMilliseconds / GlideMs);
			a_view.ScrollToVerticalOffset(start + (a_to - start) * (1 - Math.Pow(1 - t, 3)));
			if (t >= 1.0) {
				glider.Timer.Stop();
				if (ReferenceEquals(a_view.Tag, glider)) {
					a_view.Tag = null;
				}
			}
		};
		a_view.Tag = glider;
		glider.Timer.Start();
	}

	const double GlideMs = 140;
}
