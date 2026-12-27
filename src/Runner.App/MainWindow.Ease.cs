// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace ToolRunner.App;

// Ease of use: a step's settings from a double-click, its output mod's folder and its tool's page from a right-click, a
// setup copied or renamed from the setup list, the command box (Ctrl+K) and the compact view (Ctrl+J)
public partial class MainWindow
{
	// ---------------------------------------------------------------- a step's settings, its output, its tool's page
	void StepList_DoubleClick(object a_s, MouseButtonEventArgs a_e)
	{
		var from = a_e.OriginalSource as DependencyObject;
		if (Up<System.Windows.Controls.Primitives.ButtonBase>(from) != null || Up<ListBoxItem>(from)?.DataContext is not StepRow row) {
			return;
		}
		a_e.Handled = true;
		OpenStepSettings(row);
	}

	void StepSettings_Click(object a_s, RoutedEventArgs a_e)
	{
		if (RowOf(a_s) is { } row) {
			OpenStepSettings(row);
		}
	}

	// Settings opened (or brought forward) on its Steps page with this step's settings
	public void OpenStepSettings(StepRow a_row)
	{
		// Settings standing open on another setup with changes not saved stays as it is (it does not follow the setup picked):
		// that setup's step is not the one double-clicked
		if (_panels.ContainsKey("settings") && SettingsPanel.HasChanges && !SettingsPanel.IsFor(_vm.Setup)) {
			ShowPanel("settings");
			_vm.Say(WindowWords.F($"Settings shows another setup's changes, not saved yet - save them or undo them, then open {a_row.Name}'s settings again."), "warn");
			return;
		}
		ShowPanel("settings");
		if (_vm.Renaming) {
			_vm.Say(_vm.WhyNotWriting(WindowWords.Word("Not changed"))!, "warn");
		} else if (!SettingsPanel.ShowStep(a_row.Key)) {
			_vm.Say(WindowWords.F($"{a_row.Name}'s settings could not be shown: the step open in Settings has a value to fix first."), "warn");
		}
	}

	async void OpenOutput_Click(object a_s, RoutedEventArgs a_e)
	{
		if (RowOf(a_s) is not { } row || _vm.Setup is not { } setup) {
			return;
		}
		var mod = setup.Steps.FirstOrDefault(s => s.Key == row.Key) is { } entry ? new StepSettings(entry.Settings).OutputMod : null;
		if (string.IsNullOrWhiteSpace(mod)) {
			_vm.Say(WindowWords.F($"{row.Name} makes no output mod."), "warn");
			return;
		}
		try {
			var dir = await Task.Run(() => Mo2Instance.Load(setup.Mo2Exe, setup.Mo2Instance).ModDir(mod)).ConfigureAwait(true);
			if (!Directory.Exists(dir)) {
				_vm.Say(WindowWords.F($"{row.Name}'s output \"{mod}\" is not there yet - its first run makes it."), "warn");
				return;
			}
			if (MainViewModel.OpenFolder(dir) is { } why) {
				_vm.Say(WindowWords.Format("The folder did not open: {0}", WindowWords.Reason(why)), "warn");
			}
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or InvalidDataException) {
			_vm.Say(WindowWords.Format("Mod Organizer could not be read: {0}", WindowWords.Reason(e.Message)), "bad");
		}
	}

	void OpenToolPage_Click(object a_s, RoutedEventArgs a_e)
	{
		if (RowOf(a_s) is not { } row) {
			return;
		}
		if (SettingsPanel.HelpPage(row.Key) is not { } help) {
			_vm.Say(WindowWords.F($"No page is known for {row.Name}'s tool."), "warn");
			return;
		}
		if (MainViewModel.OpenPage(help.Url) is { } why) {
			_vm.Say(WindowWords.Format("The page did not open: {0}", WindowWords.Reason(why)), "bad");
		}
	}

	// ---------------------------------------------------------------- a setup copied or renamed
	bool _copying;

	// the copy is made on a worker (a slow disk never holds the window), one at a time
	async void DuplicateSetup_Click(object a_s, RoutedEventArgs a_e)
	{
		if (_copying || _vm.SelectedSetup is not { } item) {
			return;
		}
		if (_vm.IsRunning) {
			_vm.Say("A run is going - try again when it has ended.", "bad");
			return;
		}
		if (_vm.MovingData) {
			_vm.Say(_vm.WhyNotWriting(WindowWords.Word("Not copied"))!, "bad");
			return;
		}
		// the name offered first is looked for on the disk too (a free "(copy n)"): on a worker, as every check of the name is
		_copying = true;
		string offered;
		try {
			offered = await Task.Run(() => SetupFiles.FreeCopyName(item.File));
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) {
			_vm.Say(WindowWords.Format("The copy could not be made: {0}", WindowWords.Reason(e.Message)), "bad");
			return;
		} finally {
			_copying = false;
		}
		var name = Ask.Input(this, "Copy this setup", WindowWords.F($"A new setup with the steps and settings of \"{item.Name}\", and the settings its tools learned. Nothing of \"{item.Name}\" changes. The copy's name:"),
			offered, "Make the copy", n => SetupFiles.BadName(AppPaths.Setups, n));
		if (name == null) {
			return;
		}
		// (a data move may have begun while the name was typed: the copy never runs beside it)
		if (_vm.MovingData) {
			_vm.Say(_vm.WhyNotWriting(WindowWords.Word("Not copied"))!, "bad");
			return;
		}
		_copying = true;
		_vm.CopyingSetup = true;
		// the window's own work: closing waits for it, so a copy is never cut off half made
		using var hold = _vm.Working(WindowWords.Word("a setup is being copied"));
		try {
			var from = item.File;
			var made = await Task.Run(() => SetupFiles.Duplicate(from, name)).ConfigureAwait(true);
			// (a copy starts what the setup it was made from starts: allowed there, it is allowed here)
			if (UiState.Text(MainViewModel.StartsAllowedKey(from)) is { Length: > 0 } allowed) {
				UiState.Set(MainViewModel.StartsAllowedKey(made), allowed);
			}
			_vm.LoadSetups(made);
			_vm.Say(WindowWords.F($"\"{name.Trim()}\" made: a copy of \"{item.Name}\". It has no runs yet."), "good");
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or InvalidDataException or System.Text.Json.JsonException) {
			_vm.Say(WindowWords.Format("The copy could not be made: {0}", WindowWords.Reason(e.Message)), "bad");
		} finally {
			_copying = false;
			_vm.CopyingSetup = false;
		}
	}

	bool _renaming;

	async void RenameSetup_Click(object a_s, RoutedEventArgs a_e)
	{
		if (_renaming || _vm.SelectedSetup is not { } item) {
			return;
		}
		if (StillGoing() || _vm.IsRunning) {
			_vm.Say("A run is going - try again when it has ended.", "bad");
			return;
		}
		if (_vm.MovingData) {
			_vm.Say(_vm.WhyNotWriting(WindowWords.Word("Not renamed"))!, "bad");
			return;
		}
		// Settings stands open on the setup's old file: its Save would write there - it closes first, asked about what is typed
		if (!LeaveSettings()) {
			return;
		}
		if (_panels.TryGetValue("settings", out var open)) {
			open.Close();
		}
		var name = Ask.Input(this, "Rename this setup", WindowWords.F($"The new name of \"{item.Name}\". Its runs and their history, and the settings its tools learned, go with it."),
			item.Name, "Rename", n => SetupFiles.BadName(AppPaths.Setups, n, item.File));
		if (name == null || name.Trim() == item.Name) {
			return;
		}
		_renaming = true;
		// the window's own work: closing waits for it, so a rename is never cut off between its files
		using var hold = _vm.Working(WindowWords.Word("a setup is being renamed"));
		// from here no change or save of the setup starts (Renaming), until the renamed one is shown
		_vm.Renaming = true;
		try {
			// a change to the setup that is still on its way into the old file lands there first - every one, also one that
			// began while this waited
			while (!MainViewModel.PendingSetupSave.IsCompleted || _vm.Saving) {
				await MainViewModel.PendingSetupSave.ConfigureAwait(true);
				await Task.Yield();
			}
			var done = await Task.Run(() => SetupFiles.Rename(item.File, name, AppPaths.Runs)).ConfigureAwait(true);
			var was = MainViewModel.ToolsOfferedKey(item.File);
			if (UiState.Flag(was)) {
				UiState.Set(MainViewModel.ToolsOfferedKey(done.File), true);
				UiState.Set(was, false);
			}
			// (what was allowed for it goes along with its name)
			if (UiState.Text(MainViewModel.StartsAllowedKey(item.File)) is { Length: > 0 } allowed) {
				UiState.Set(MainViewModel.StartsAllowedKey(done.File), allowed);
				UiState.Set(MainViewModel.StartsAllowedKey(item.File), "");
			}
			_vm.LoadSetups(done.File);
			_vm.Say(WindowWords.F($"Renamed to \"{name.Trim()}\".") + (done.NotRepointed.Count == 0 ? "" :
				" " + WindowWords.F($"{done.NotRepointed.Count} run record(s) could not be written and show under no setup in History.")), done.NotRepointed.Count == 0 ? "good" : "warn");
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException or InvalidDataException or System.Text.Json.JsonException) {
			_vm.LoadSetups(File.Exists(item.File) ? item.File : null);
			_vm.Say(WindowWords.Format("The setup was not renamed: {0}", WindowWords.Reason(e.Message)), "bad");
		} finally {
			_vm.Renaming = false;
			_renaming = false;
			// Settings opened while the rename goes shows only a notice: now it shows the setup as it is named
			if (_panels.ContainsKey("settings")) {
				ShowPanel("settings", true, true);
			}
		}
	}

	// ---------------------------------------------------------------- the command box (Ctrl+K)
	public List<CommandBox.Item> CommandList()
	{
		var items = new List<CommandBox.Item> {
			new(WindowWords.Word("Start"), () => _vm.StartCommand.Execute(null)),
			new(WindowWords.Word("Check"), () => _vm.CheckCommand.Execute(null)),
			new(WindowWords.Word("Dry run"), () => _vm.DryRunCommand.Execute(null)),
		};
		if (_vm.IsRunning) {
			items.Add(new(WindowWords.Word("Stop now"), () => _vm.StopNowCommand.Execute(null)));
			items.Add(new(WindowWords.Word("Stop after this step"), () => _vm.StopAfterCommand.Execute(null)));
		}
		items.AddRange([
			new(WindowWords.Word("History"), () => ShowPanel("history")),
			new(WindowWords.Word("Settings"), () => ShowPanel("settings")),
			new(WindowWords.Word("Themes"), () => ShowPanel("themes")),
			new(WindowWords.Word("Tools - set up each tool"), () => Tools_Click(this, new RoutedEventArgs())),
			new(WindowWords.Word("New setup"), () => NewSetup_Click(this, new RoutedEventArgs())),
			new(WindowWords.Word("Copy this setup"), () => DuplicateSetup_Click(this, new RoutedEventArgs())),
			new(WindowWords.Word("Rename this setup"), () => RenameSetup_Click(this, new RoutedEventArgs())),
			new(WindowWords.Word(_logWindow == null ? "Log in a separate window" : "Log back in the main window"), () => LogPop_Click(this, new RoutedEventArgs())),
			new(WindowWords.Word("Compact view"), () => ShowCompact()),
		]);
		// (another setup is shown only while no run goes: the list does not offer what would do nothing)
		if (!_vm.IsRunning) {
			foreach (var s in _vm.Setups.Where(s => !ReferenceEquals(s, _vm.SelectedSetup))) {
				items.Add(new(WindowWords.Format("Show setup: {0}", s.Name), () => {
					if (!_vm.IsRunning) {
						_vm.SelectedSetup = s;
					}
				}));
			}
		}
		foreach (var r in _vm.Steps) {
			items.Add(new(WindowWords.Format("Settings of {0}", r.Name), () => OpenStepSettings(r)));
		}
		foreach (var r in _vm.Steps) {
			items.Add(new(WindowWords.Format("Run only {0}", r.Name), () => StartFor(r, "only")));
		}
		return items;
	}

	void FindSetting(string a_q)
	{
		ShowPanel("settings");
		SettingsPanel.Find(a_q);
	}

	public void ShowCommands() => CommandBox.Run(this, CommandList(), FindSetting);

	// the off-screen pictures: the box with a few letters typed
	public Window DemoCommandBox(string a_typed)
	{
		var w = CommandBox.Make(this, CommandList(), _ => { }, out var type);
		type(a_typed);
		return w;
	}

	// ---------------------------------------------------------------- the compact view (Ctrl+J)
	// A small window of its own for a second screen: the step, the clock and the time left, the progress bar, Stop. It is no
	// panel of the main window (an owned window goes away when its owner is minimized - this one is for exactly that), and it
	// closes with the main window
	Window? _compact;

	void Compact_Click(object a_s, RoutedEventArgs a_e) => ShowCompact();

	public Window ShowCompact()
	{
		if (_compact is { } open) {
			Front(open);
			return open;
		}
		var w = new Window {
			Title = "Tool Runner - compact", Width = UiState.Fit(UiState.Number("compact.width"), 380, 300, Screens.WorkArea(this).Width),
			SizeToContent = SizeToContent.Height, MinWidth = 300, MinHeight = 160,
			WindowStartupLocation = WindowStartupLocation.CenterScreen, ResizeMode = ResizeMode.CanResize, DataContext = _vm, Icon = Icon,
			FontFamily = (System.Windows.Media.FontFamily)FindResource("UiFont"), FontSize = (double)FindResource("SizeBody"),
		};
		w.SetResourceReference(BackgroundProperty, "Panel");
		w.SetResourceReference(ForegroundProperty, "Text");
		var title = new TextBlock { FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
		title.SetBinding(TextBlock.TextProperty, nameof(MainViewModel.HeadTitle));
		title.SetResourceReference(TextBlock.ForegroundProperty, "AccentLight");
		// (it wraps: in a small window the step count would go off its right edge)
		var clock = new TextBlock { Margin = new Thickness(0, 4, 0, 0), TextWrapping = TextWrapping.Wrap };
		clock.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
		clock.SetBinding(TextBlock.TextProperty, new System.Windows.Data.MultiBinding {
			Converter = new JoinNonEmpty(), Bindings = {
				new System.Windows.Data.Binding(nameof(MainViewModel.Clock)), new System.Windows.Data.Binding(nameof(MainViewModel.Left)),
				new System.Windows.Data.Binding(nameof(MainViewModel.FinishAt)), new System.Windows.Data.Binding(nameof(MainViewModel.StepOf)) } });
		// (a run that ended has its time in the title: a bare "1 min" under "Undone" says nothing)
		clock.SetBinding(VisibilityProperty, new System.Windows.Data.Binding(nameof(MainViewModel.IsRunning)) { Converter = new BooleanToVisibilityConverter() });
		var bar = new ProgressBar { Height = 8, Maximum = 1, Margin = new Thickness(0, 10, 0, 10) };
		bar.SetBinding(System.Windows.Controls.Primitives.RangeBase.ValueProperty, nameof(MainViewModel.Progress));
		bar.SetBinding(ProgressBar.IsIndeterminateProperty, nameof(MainViewModel.ProgressBusy));
		bar.SetResourceReference(ForegroundProperty, "AccentBar");
		bar.SetResourceReference(BackgroundProperty, "HoverFill");
		// (no run, or one that waits: no bar, as in the main window)
		bar.SetBinding(VisibilityProperty, new System.Windows.Data.Binding(nameof(MainViewModel.ShowProgress)) { Converter = new BooleanToVisibilityConverter() });
		System.Windows.Automation.AutomationProperties.SetName(bar, "Run progress");
		// Stop is there only while a run goes: greyed out with no run, it reads as a button that does nothing
		var stop = new Button { Content = "Stop _now", Style = (Style)FindResource("Danger"), HorizontalAlignment = HorizontalAlignment.Left, Command = _vm.StopNowCommand,
			ToolTip = "Closes the tool at once and puts the profile back", Margin = new Thickness(0, 0, 8, 0) };
		stop.SetBinding(IsEnabledProperty, nameof(MainViewModel.IsRunning));
		stop.SetBinding(VisibilityProperty, new System.Windows.Data.Binding(nameof(MainViewModel.IsRunning)) { Converter = new BooleanToVisibilityConverter() });
		var main = new Button { Content = "Main window", Style = (Style)FindResource("Ghost"), ToolTip = "Closes the compact view and brings the main window back" };
		main.Click += (_, _) => {
			w.Close();
			Front(this);
		};
		var buttons = new ButtonRow(new Thickness(0));
		buttons.Children.Add(stop);
		buttons.Children.Add(main);
		// (made lower by hand, the window gives up its words before its buttons)
		var words = new StackPanel();
		foreach (var c in new UIElement[] { title, clock, bar }) {
			words.Children.Add(c);
		}
		var body = new DockPanel { Margin = new Thickness(16, 12, 16, 12) };
		DockPanel.SetDock(buttons, Dock.Bottom);
		body.Children.Add(buttons);
		body.Children.Add(words);
		var ground = new Border { Child = body };
		ground.SetResourceReference(Border.BackgroundProperty, "Panel");
		w.Content = ground;
		w.PreviewKeyDown += OnKeys;
		void MainGone(object? a_sender, EventArgs a_args) => w.Close();
		Closed += MainGone;
		w.IsVisibleChanged += (_, _) => SeenOrNot();
		w.Closed += (_, _) => {
			Closed -= MainGone;
			_compact = null;
			// the compact view closed by any route while the main window waits minimized: the main window comes back as it stood
			// (never while the main window itself is closing)
			if (!_closingAll && IsVisible && WindowState == WindowState.Minimized) {
				WindowState = _wasMaximized ? WindowState.Maximized : WindowState.Normal;
				Front(this);
			}
			SeenOrNot();
			if (!App.Headless && w.WindowState == WindowState.Normal) {
				UiState.Set("compact.width", w.ActualWidth);
			}
		};
		_compact = w;
		if (!App.Headless) {
			w.Show();
			// the main window goes down to the taskbar while the compact view stands in for it; its Main window button (or
			// closing the compact view) brings it back
			WindowState = WindowState.Minimized;
		}
		return w;
	}
}

// the compact view's second line: its parts that hold something, joined
public sealed class JoinNonEmpty : System.Windows.Data.IMultiValueConverter
{
	public object Convert(object?[] a_values, Type a_type, object? a_parameter, System.Globalization.CultureInfo a_culture) =>
		// (each part stays on one line: "9:21 PM" and "step 6 of 13" never break in two)
		string.Join("  ·  ", a_values.OfType<string>().Where(v => v != "").Select(v => v.Replace(' ', '\u00A0')));

	public object[] ConvertBack(object? a_value, Type[] a_types, object? a_parameter, System.Globalization.CultureInfo a_culture) => throw new NotSupportedException();
}
