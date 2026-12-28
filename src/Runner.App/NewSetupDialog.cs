// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace ToolRunner.App;

// A new setup: Mod Organizer's program, its profile, a name - the steps are found from MO2's Executables list.
public static class NewSetupDialog
{
	// a_imported: what an import said (what it took out of the file); null when the setup was made here
	// a_for: the Mod Organizer, instance and profile picked already (the main window's profile list, for a profile with no setup yet)
	public static string? Run(Window a_owner, out IReadOnlyList<string>? a_imported, (string Exe, string? Instance, string Profile)? a_for = null)
	{
		string? file = null;
		IReadOnlyList<string>? said = null;
		Build(a_owner, (a_file, a_said) => (file, said) = (a_file, a_said), a_for).ShowDialog();
		a_imported = said;
		return file;
	}

	// the box itself (the off-screen pictures draw it without waiting on it). a_made: called when it closes with a setup made
	// or imported - the setup's file, and what an import said
	public static Window Build(Window a_owner, Action<string, IReadOnlyList<string>?> a_made, (string Exe, string? Instance, string Profile)? a_for = null)
	{
		string? made = null;
		List<string>? imported = null;
		// its sizes held to the screen (a least size above the screen's would win over the size it is given)
		var room = Screens.WorkArea(a_owner);
		var w = new Window {
			Owner = a_owner, Title = "New setup", Width = Math.Min(640, room.Width), SizeToContent = SizeToContent.Height, WindowStartupLocation = WindowStartupLocation.CenterOwner,
			Background = Brushes2.Get("Panel"), Foreground = Brushes2.Get("Text"), ResizeMode = ResizeMode.CanResize, MinWidth = UiState.Least(480, room.Width),
			MinHeight = UiState.Least(320, room.Height), ShowInTaskbar = false,
			FontFamily = (System.Windows.Media.FontFamily)a_owner.FindResource("UiFont"), FontSize = (double)a_owner.FindResource("SizeBody"),
		};
		var stack = new StackPanel { Margin = new Thickness(22, 22, 22, 0) };
		stack.Children.Add(new TextBlock { Text = "NEW SETUP", Style = (Style)a_owner.FindResource("H1"), Margin = new Thickness(0, 0, 0, 6), FontSize = (double)a_owner.FindResource("SizeHeading1") });
		stack.Children.Add(new TextBlock { Text = "One setup = one Mod Organizer profile. The steps are found from MO2's Executables list; any of them can be switched off afterwards.",
			Style = (Style)a_owner.FindResource("MutedText"), Margin = new Thickness(0, 0, 0, 14) });

		var exe = new TextBox().Live(Control.FontFamilyProperty, "PlainFont");
		var browse = new Button { Content = "Browse ...", Style = (Style)a_owner.FindResource("Ghost"), Margin = new Thickness(8, 0, 0, 0) };
		// a portable install keeps its instance beside the program; a normal install keeps one or more in %LOCALAPPDATA%\ModOrganizer
		// each greyed while it has nothing to pick (no Mod Organizer chosen yet, or one with no instance or profile)
		var instance = new ComboBox { DisplayMemberPath = "Key", IsEnabled = false };
		var profile = new ComboBox { IsEnabled = false };
		var name = new TextBox().Live(Control.FontFamilyProperty, "PlainFont");
		var pattern = new TextBox { Text = "{output} - {profile}" }.Live(Control.FontFamilyProperty, "PlainFont");
		var note = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) };

		// the mod manager picked is Vortex: a text the code puts here is said of that one
		bool OfVortex() => WindowWords.OfVortex(w);

		// the program's path as typed or pasted (the quotes of Explorer's "Copy as path" taken off)
		string Typed() => SettingsPanel.TypedPath(exe.Text);

		void Row(string a_label, FrameworkElement a_edit, FrameworkElement? a_extra = null)
		{
			var label = new TextBlock { Text = a_label, Foreground = Brushes2.Get("Accent"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 4) };
			stack.Children.Add(label);
			var d = new DockPanel();
			if (a_extra != null) {
				DockPanel.SetDock(a_extra, Dock.Right);
				d.Children.Add(a_extra);
				A11y.TabOrder(d, a_edit, a_extra);
			}
			d.Children.Add(a_edit);
			// (a screen reader says the box by the words over it, and they change with the mod manager picked)
			a_edit.SetBinding(System.Windows.Automation.AutomationProperties.NameProperty, new System.Windows.Data.Binding(nameof(TextBlock.Text)) { Source = label });
			stack.Children.Add(d);
		}
		Row(WindowWords.Word("The mod manager's program (ModOrganizer.exe or Vortex.exe)"), exe, browse);
		Row(WindowWords.Word("MO2 instance"), instance);
		Row(WindowWords.Word("Profile"), profile);
		Row(WindowWords.Word("Setup name"), name);
		Row(WindowWords.Word("Output mod names ({output} and {profile} are filled in)"), pattern);
		stack.Children.Add(note);

		// the program the instances below were read for
		string? loaded = null;
		// Vortex is asked through a small extension of this program's, put into Vortex's plugins folder on this press alone
		var addVortex = new Button { Content = "Add to Vortex", Style = (Style)a_owner.FindResource("Ghost"), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 10, 0, 0),
			Visibility = Visibility.Collapsed, ToolTip = "Puts Tool Runner's extension into Vortex, so a run can read, switch and deploy the mods there" };
		addVortex.Click += (_, _) => {
			try {
				Vortex.Extension.Add(InstanceDir() ?? Vortex.DefaultData, Environment.ProcessPath);
				note.Text = WindowWords.Word("Added. Restart Vortex on Skyrim Special Edition, then pick its program here again.");
				note.Foreground = Brushes2.Get("Muted");
				loaded = null;
			} catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException) {
				note.Text = WindowWords.Reason(e.Message);
				note.Foreground = Brushes2.Get("Bad");
			}
		};
		stack.Children.Add(addVortex);

		// a step exists only for a tool Mod Organizer's list holds, so this comes before the setup is made
		var findTools = new Button { Content = "Find the tools ...", Style = (Style)a_owner.FindResource("Ghost"), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 10, 0, 0),
			ToolTip = "Says which tools Mod Organizer's list holds, which are on this PC but not listed, and where to get the rest" };
		var toolRows = new StackPanel();
		stack.Children.Add(findTools);
		var toolsFound = new ScrollViewer { Content = toolRows, MaxHeight = 240, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(0, 6, 0, 0) };
		System.Windows.Automation.AutomationProperties.SetName(toolsFound, WindowWords.Word("The tools found"));
		stack.Children.Add(toolsFound);

		// what was found belongs to the Mod Organizer it was found in: its Add button must not write to one the player has left
		void ForgetTools()
		{
			if (toolRows.Children.Count > 0) {
				toolRows.Children.Clear();
				note.Text = "";
			}
		}
		exe.TextChanged += (_, _) => ForgetTools();
		instance.SelectionChanged += (_, _) => ForgetTools();

		// the instances this program can open: beside it (portable), and the global ones (filled again only for another program,
		// so a picked instance and profile survive a click in and out of the box)
		// (the list being filled is no pick: whoever fills it reads the profiles itself, once)
		var listing = false;
		void FillInstances()
		{
			listing = true;
			loaded = Typed();
			var list = new List<KeyValuePair<string, string?>>();
			var vortex = Vortex.Is(loaded);
			addVortex.Visibility = vortex ? Visibility.Visible : Visibility.Collapsed;
			// the box's own words name the mod manager picked
			WindowWords.SpeakIn(w, loaded);
			var dir = !vortex && File.Exists(loaded) ? Path.GetDirectoryName(Path.GetFullPath(loaded)) : null;
			if (dir != null && File.Exists(Path.Combine(dir, "ModOrganizer.ini"))) {
				list.Add(new(WindowWords.Word("Portable (beside Mod Organizer)"), null));
			}
			list.AddRange(vortex ? [new("Vortex", null)] : Mo2Instance.GlobalInstances().Select(d => new KeyValuePair<string, string?>(Path.GetFileName(d), d)));
			instance.ItemsSource = list;
			instance.SelectedIndex = list.Count > 0 ? 0 : -1;
			instance.IsEnabled = list.Count > 0;
			listing = false;
		}

		string? InstanceDir() => instance.SelectedItem is KeyValuePair<string, string?> kv ? kv.Value : null;

		// Mod Organizer's ini and its profiles read off the window's thread (a slow or sleeping drive never holds the box at each
		// change); only the newest ask's answer is shown. a_said: the note to show once it is read, in place of what was found.
		// Returns whether this ask's profiles are the ones shown
		var fills = 0;
		// the newest read still on its way (an import waits for it: the profile it picks is the one that read shows). One that a
		// newer ask replaces is over for whoever waits for it at once, however slow its drive: nothing of it is shown any more
		var filling = Task.CompletedTask;
		TaskCompletionSource? reading = null;
		// the profile the box was opened for, picked once its read is in (an import waits for that too)
		var picking = Task.CompletedTask;
		async Task<bool> Fill(string? a_said = null)
		{
			var asked = ++fills;
			var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			var replaced = reading;
			reading = done;
			filling = done.Task;
			replaced?.TrySetResult();
			try {
				var read = FillNow(asked, a_said);
				await Task.WhenAny(read, done.Task);
				return asked == fills && await read;
			} finally {
				done.TrySetResult();
			}
		}
		async Task<bool> FillNow(int asked, string? a_said)
		{
			profile.ItemsSource = null;
			profile.IsEnabled = false;
			note.Text = "";
			var (exeText, inst) = (Typed(), InstanceDir());
			try {
				var (mo2, list) = await Task.Run(() => {
					var read = Mo2Instance.Load(exeText, inst);
					return (read, read.Profiles().ToList());
				});
				if (asked != fills) {
					return false;
				}
				profile.ItemsSource = list;
				profile.IsEnabled = list.Count > 0;
				profile.SelectedItem = list.Contains(mo2.SelectedProfile) ? mo2.SelectedProfile : list.FirstOrDefault();
				note.Text = a_said ?? WindowWords.F($"Found {list.Count} profile(s), {mo2.Executables.Count} executable(s); game: {mo2.GameDir}");
				note.Foreground = Brushes2.Get("Muted");
				return true;
			} catch (Exception e) when (e is IOException or ArgumentException or UnauthorizedAccessException or InvalidDataException) {
				if (asked == fills) {
					note.Text = WindowWords.Reason(e.Message);
					note.Foreground = Brushes2.Get("Bad");
				}
				return false;
			}
		}
		exe.LostFocus += (_, _) => {
			// (an empty field left - on the way to Browse, say - has nothing to be read, and the note goes on saying what to do)
			if (Typed() == loaded || Typed() == "") {
				return;
			}
			FillInstances();
			_ = Fill();
		};
		instance.SelectionChanged += (_, _) => {
			if (!listing) {
				_ = Fill();
			}
		};
		browse.Click += (_, _) => {
			var d = new OpenFileDialog { Filter = "Mod Organizer, Vortex|ModOrganizer.exe;Vortex.exe", Title = WindowWords.Word("The mod manager's program (ModOrganizer.exe or Vortex.exe)"), InitialDirectory = Pickers.Start() };
			if (d.ShowDialog(w) == true) {
				exe.Text = d.FileName;
				FillInstances();
				_ = Fill();
			}
		};
		// (a name this box put there itself follows the profile, also one of another Mod Organizer picked before; a typed one stays)
		string? ownName = null;
		profile.SelectionChanged += (_, _) => {
			if (profile.SelectedItem is string p && (name.Text == "" || name.Text == ownName || profile.ItemsSource is IEnumerable<string> all && all.Contains(name.Text))) {
				name.Text = ownName = p;
			}
		};
		if (a_for is { } given && File.Exists(given.Exe)) {
			// asked for one profile: that Mod Organizer, its instance and the profile are picked
			exe.Text = given.Exe;
			FillInstances();
			var matched = false;
			if (instance.ItemsSource is List<KeyValuePair<string, string?>> instances) {
				var at = instances.FindIndex(i => i.Value == null ? given.Instance == null : given.Instance != null && Files.SamePath(i.Value, given.Instance));
				// an instance kept outside the folder Mod Organizer lists its global instances in is in no list found here: it is
				// added, so the profile is read from the instance the setup names and never from another of the same profile name
				if (at < 0 && given.Instance != null && Directory.Exists(given.Instance)) {
					instances.Add(new(Path.GetFileName(Path.TrimEndingDirectorySeparator(given.Instance)), given.Instance));
					instance.ItemsSource = null;
					instance.ItemsSource = instances;
					instance.IsEnabled = true;
					at = instances.Count - 1;
				}
				if (at >= 0) {
					instance.SelectedIndex = at;
					matched = true;
				}
			}
			// (the profile is picked only in the instance the setup names, once its profiles are read and still the ones shown: one
			// of the same name in another is another profile)
			// (a name typed while the profiles were read is the player's and stays)
			async Task PickGiven()
			{
				var named = name.Text;
				if (await Fill() && matched && profile.ItemsSource is List<string> profiles && profiles.Contains(given.Profile)) {
					profile.SelectedItem = given.Profile;
					if (name.Text == named) {
						name.Text = given.Profile;
					}
				}
			}
			picking = PickGiven();
		} else if (!App.Headless) {
			// first guess: a Mod Organizer or a Vortex that runs now, else their usual install folders, the one Mod Organizer's installer offers first (every process object read is let go here).
			// Never for the off-screen pictures: they show the box as it opens where no Mod Organizer was found, on any PC
			static List<string> Running(string a_image) => [.. Procs.ByImage(a_image).Select(p => { using (p) { return Procs.ExePath(p); } }).OfType<string>()];
			var programs = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
			foreach (var guess in (List<string>)[.. Running("ModOrganizer.exe"), .. Running(Vortex.Program), Path.Combine(Path.GetPathRoot(Environment.SystemDirectory)!, "Modding", "MO2", "ModOrganizer.exe"),
				         Path.Combine(programs, "Mod Organizer 2", "ModOrganizer.exe"), Path.Combine(programs, "Mod Organizer", "ModOrganizer.exe"), Path.Combine(programs, "Vortex", Vortex.Program), Path.Combine(programs, "Black Tree Gaming Ltd", "Vortex", Vortex.Program)]) {
				if (File.Exists(guess)) {
					exe.Text = guess;
					FillInstances();
					_ = Fill();
					break;
				}
			}
		}
		if (exe.Text == "") {
			note.Text = WindowWords.Word("No mod manager was found. Press Browse and pick ModOrganizer.exe or Vortex.exe.");
			note.Foreground = Brushes2.Get("Muted");
		}

		var create = new Button { Content = "_Make the setup", Style = (Style)a_owner.FindResource("Primary"), Margin = new Thickness(0, 0, 10, 0), IsDefault = true };
		var cancel = new Button { Content = "Cancel", Style = (Style)a_owner.FindResource("Ghost"), IsCancel = true };
		// a setup another player shared: brought in under its own name, with everything taken out that would start something here
		var import = new Button { Content = "Import a setup file ...", Style = (Style)a_owner.FindResource("Ghost"), Margin = new Thickness(10, 0, 0, 0),
			ToolTip = "Imports a setup file another player shared, for the Mod Organizer and profile picked above. Everything in it that would start a program on this PC is taken out: what a step still needs is set in Settings afterwards." };
		// while a setup is being made (or found tools added to Mod Organizer's list) the box stays open: closed then, the setup would be
		// written all the same and never shown
		var making = false;
		w.Closing += (_, e) => e.Cancel = making;

		findTools.Click += async (_, _) => {
			findTools.IsEnabled = false;
			toolRows.Children.Clear();
			note.Text = WindowWords.Word("Looking through the mods and the folders beside Mod Organizer ...", OfVortex());
			note.Foreground = Brushes2.Get("Muted");
			try {
				var (exeText, inst) = (Typed(), InstanceDir());
				var rows = await Task.Run(() => ToolFinder.Find(Mo2Instance.Load(exeText, inst)));
				if (Typed() != exeText || InstanceDir() != inst) {
					note.Text = "";
					return;
				}
				// (what was found and is not in the list yet stands first, under the button that adds it: below a dozen tools that
				// are not on this PC both would be out of sight)
				foreach (var r in rows.OrderBy(r => r.State switch { ToolFinder.Found.NotListed => 0, ToolFinder.Found.Listed => 1, _ => 2 })) {
					var line = new DockPanel { Margin = new Thickness(0, 2, 0, 2) };
					if (r.State == ToolFinder.Found.Missing) {
						var page = new Button { Content = "Mod Page", Style = (Style)a_owner.FindResource("Ghost"), Margin = new Thickness(8, 0, 0, 0), ToolTip = r.Tool.Page };
						page.Click += (_, _) => {
							try {
								System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(r.Tool.Page) { UseShellExecute = true })?.Dispose();
							} catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) {
								note.Text = WindowWords.F($"{r.Tool.Name}'s page did not open ({WindowWords.Reason(e.Message)}): {r.Tool.Page}");
								note.Foreground = Brushes2.Get("Bad");
							}
						};
						DockPanel.SetDock(page, Dock.Right);
						line.Children.Add(page);
					}
					line.Children.Add(new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = Brushes2.Get(r.State == ToolFinder.Found.Missing ? "Muted" : "Text"), Text = r.State switch {
						ToolFinder.Found.Listed => WindowWords.F($"{r.Tool.Name}: in Mod Organizer's list", OfVortex()),
						ToolFinder.Found.NotListed => WindowWords.F($"{r.Tool.Name}: found, not in the list yet - {r.Binary}"),
						_ => WindowWords.F($"{r.Tool.Name}: not found - {WindowWords.Word(r.Tool.Where)}"),
					} });
					toolRows.Children.Add(line);
				}
				// (built after the window loaded: into its language like the rest of it)
				WindowWords.Tree(toolRows);
				var missing = rows.Count(r => r.State == ToolFinder.Found.Missing);
				note.Text = missing == 0 ? WindowWords.Word("Every tool was found.") : WindowWords.F($"{missing} tool(s) not found. A run only needs the ones in use: a step is made for each tool the list holds. One that is in another folder of this PC: add it in Mod Organizer (the gears button > Executables), then press Find the tools again.", OfVortex());
				var found = rows.Count(r => r.State == ToolFinder.Found.NotListed);
				if (found > 0) {
					var add = new Button { Content = WindowWords.F($"Add the {found} found tool(s) to Mod Organizer's list", OfVortex()), Style = (Style)a_owner.FindResource("Ghost"), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 6, 0, 0) };
					add.Click += async (_, _) => {
						if (making) {
							return;
						}
						// (Make and Import wait for the write: a setup made meanwhile would read Mod Organizer's list without the tools)
						add.IsEnabled = create.IsEnabled = import.IsEnabled = false;
						making = true;
						try {
							// (Mod Organizer's ini read and written off the window's thread)
							var added = await Task.Run(() => ToolFinder.AddFound(Mo2Instance.Load(exeText, inst), rows));
							// the list is read again only while the box still shows the Mod Organizer the tools went into
							if (w.IsVisible && Typed() == exeText && InstanceDir() == inst) {
								_ = Fill(WindowWords.F($"Added to Mod Organizer's list: {string.Join(", ", added)}.", OfVortex()));
							}
						} catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or InvalidDataException or Mo2BusyException) {
							add.IsEnabled = true;
							note.Text = WindowWords.Format("Not added: {0}", WindowWords.Reason(e.Message));
							note.Foreground = Brushes2.Get("Bad");
						} finally {
							making = false;
							create.IsEnabled = import.IsEnabled = true;
						}
					};
					toolRows.Children.Insert(0, add);
				}
			} catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or InvalidDataException) {
				note.Text = WindowWords.Reason(e.Message);
				note.Foreground = Brushes2.Get("Bad");
			} finally {
				findTools.IsEnabled = true;
			}
		};

		create.Click += async (_, _) => {
			// (Enter in the program's field presses this button and leaves the field nowhere: the instance and profile shown are still the
			// ones of the program before. This one's are read and shown first, and the next press makes the setup)
			if (Typed() != "" && Typed() != loaded) {
				FillInstances();
				await Fill();
				return;
			}
			if (Typed() == "" || profile.SelectedItem is not string p || name.Text.Trim() == "") {
				note.Text = WindowWords.Word("Pick Mod Organizer, a profile and a name.", OfVortex());
				note.Foreground = Brushes2.Get("Bad");
				return;
			}
			// (the name is a folder's name too - a run's records and backups: one no run would take is said here, not at the first run)
			if (!Setup.PlainName(Safe(name.Text.Trim()))) {
				note.Text = WindowWords.F($"\"{name.Text.Trim()}\" cannot be a setup's name: Windows takes no folder of that name. Give it another one.");
				note.Foreground = Brushes2.Get("Bad");
				return;
			}
			var file = Path.Combine(AppPaths.Setups, Safe(name.Text.Trim()) + ".json");
			// (the program keeps files of its own beside the setups: a setup under one of their names is never listed, and would be
			// written over when a step next finishes)
			if (Setup.IsStore(file)) {
				note.Text = WindowWords.Format("\"{0}\" is the name of one of Tool Runner's files. Give the setup another name.", name.Text.Trim());
				note.Foreground = Brushes2.Get("Bad");
				return;
			}
			// (a run started elsewhere while this box stood open reads the setup of that name)
			if (File.Exists(file) && Engine.Active() is { } going && string.Equals(going.SetupFile, file, StringComparison.OrdinalIgnoreCase)) {
				note.Text = WindowWords.Word("A run is using the setup of that name right now. Give this one another name, or wait for the run to end.");
				note.Foreground = Brushes2.Get("Bad");
				return;
			}
			var replacing = File.Exists(file);
			if (replacing && !Ask.Show(w, "Replace that setup?", WindowWords.F($"A setup called {name.Text.Trim()} exists. Replace it? Its steps are made anew. The settings kept from the tools stay, and a copy of the old setup is kept."), "Replace", "Keep it")) {
				return;
			}
			// (each tool's output mod is named by this pattern: without {output} every tool is given one and the same mod, and each
			// run's later tools move the earlier ones' new outputs into the backup)
			if (pattern.Text.Trim() != "" && !pattern.Text.Contains("{output}", StringComparison.OrdinalIgnoreCase)) {
				note.Text = WindowWords.Word("The output mod names need {output} in them: without it every tool would write into the same mod.");
				note.Foreground = Brushes2.Get("Bad");
				return;
			}
			// it looks through every mod (thousands on a big list): off the window's thread, the window says so
			var (exeText, inst, setupName, pat) = (Typed(), InstanceDir(), Safe(name.Text.Trim()), pattern.Text.Trim() == "" ? "{output} - {profile}" : pattern.Text.Trim());
			create.IsEnabled = false;
			cancel.IsEnabled = false;
			import.IsEnabled = false;
			making = true;
			note.Text = WindowWords.Word("Looking through the mods for the tools ...");
			note.Foreground = Brushes2.Get("Muted");
			try {
				var (s, unlisted) = await Task.Run(() => (SetupMaker.Make(exeText, inst, p, setupName, AppPaths.Data, pat), ToolFinder.Unlisted(Mo2Instance.Load(exeText, inst))));
				if (WithoutTools(s, unlisted) is { } lacks && !Ask.Show(w, lacks.Title, lacks.Text, WindowWords.Word("Make it all the same"), WindowWords.Word("Go back"))) {
					note.Text = "";
					return;
				}
				// the setup it replaces goes to the setups' earlier copies first, as with every save
				var text = s.Text();
				if (await Task.Run(() => {
					// The data's write lock, which every save of a setup holds (here and in another copy of the program): a setup of
					// this name made meanwhile is seen, and never replaced without the question above. A setup that is replaced is
					// written with the run lock held too: a run begun since the checks above never has its setup changed under it
					// (the run lock first: it may wait for a run's last chores, and no save waits with it)
					using var hold = replacing ? Runner.HoldSoon(AppPaths.Data) : null;
					if (replacing && hold == null) {
						return WindowWords.Word("a run has started - the setup was not replaced; do it again once the run has ended");
					}
					using var writes = DataFolder.HoldWrites();
					if (!replacing && File.Exists(file)) {
						return WindowWords.Word("a setup of that name was made meanwhile - nothing was replaced; make it again to be asked first");
					}
					return DataFolder.WhyNotWritable(AppPaths.Data) ?? Setup.WriteKeepingACopy(file, text, Path.Combine(AppPaths.Data, "Setup backups"));
				}) is { } notWritten) {
					throw new IOException(notWritten);
				}
				made = file;
			} catch (Exception e) {
				note.Text = WindowWords.Format("Not made: {0}", WindowWords.Reason(e.Message));
				note.Foreground = Brushes2.Get("Bad");
			} finally {
				making = false;
				create.IsEnabled = true;
				cancel.IsEnabled = true;
				import.IsEnabled = true;
			}
			if (made != null) {
				w.Close();
			}
		};
		import.Click += async (_, _) => {
			var d = new OpenFileDialog { Filter = SettingsPanel.FilterOf("Setup files", "*.json"), Title = WindowWords.Word("A setup file to import"), InitialDirectory = Pickers.Start() };
			if (d.ShowDialog(w) != true) {
				return;
			}
			var from = d.FileName;
			// the box holds from here: no Cancel or close while the import waits, so nothing is brought in for a box that is gone
			create.IsEnabled = false;
			cancel.IsEnabled = false;
			import.IsEnabled = false;
			making = true;
			try {
				// the newest read of Mod Organizer's profiles still on its way ends first, and the pick of the profile the box was
				// opened for (both looked at again after the wait: another Mod Organizer may have been picked meanwhile)
				while (!filling.IsCompleted || !picking.IsCompleted) {
					await Task.WhenAll(filling, picking);
				}
				// the Mod Organizer and profile picked in this box, when they are: the setup is made for them
				var (exeText, inst, forProfile) = (Typed(), InstanceDir(), profile.SelectedItem as string);
				// (its own name; one that is taken gets a number after it - nothing of the player's is ever written over)
				var got = await Task.Run(() => {
					SetupShare.ForProfile? mine = null;
					if (forProfile != null) {
						try {
							var mo2 = Mo2Instance.Load(exeText, inst);
							mine = new(Path.GetFullPath(exeText), inst ?? Path.GetDirectoryName(mo2.IniPath)!, forProfile);
						} catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or InvalidDataException) {
							// (no Mod Organizer that reads is picked: the setup is brought in without one, and Settings takes it)
						}
					}
					return SetupShare.BringIn(from, null, AppPaths.Setups, true, AppPaths.Data, mine);
				});
				if (got.File == null) {
					note.Text = WindowWords.Format("Not imported: {0}", string.Join(" ", got.Lines.Select(WindowWords.Share)));
					note.Foreground = Brushes2.Get("Bad");
				} else {
					made = got.File;
					imported = got.Lines;
				}
			} catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or InvalidDataException or System.Text.Json.JsonException) {
				note.Text = WindowWords.Format("Not imported: {0}", WindowWords.Reason(e.Message));
				note.Foreground = Brushes2.Get("Bad");
			} finally {
				making = false;
				create.IsEnabled = true;
				cancel.IsEnabled = true;
				import.IsEnabled = true;
			}
			if (made != null) {
				w.Close();
			}
		};
		var bar = new ButtonRow(new Thickness(22, 18, 22, 22));
		bar.Children.Add(create);
		bar.Children.Add(cancel);
		bar.Children.Add(import);
		// (its buttons stay in sight below what scrolls)
		var whole = new DockPanel();
		DockPanel.SetDock(bar, Dock.Bottom);
		whole.Children.Add(bar);
		// the box can be sized; its content scrolls when it is made smaller than it needs (named for a screen reader, which
		// meets the scrolling region as a pane of its own)
		var fields = new ScrollViewer { Content = stack, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
		System.Windows.Automation.AutomationProperties.SetName(fields, "New setup fields");
		whole.Children.Add(fields);
		w.Content = new Border { Background = Brushes2.Get("Panel"), Child = whole };
		// the keyboard on its first field, as the box opens (left alone, it stands on the bare window: a keyboard player has to Tab
		// before anything can be typed)
		w.Loaded += (_, _) => {
			// (never for the off-screen pictures: a keyboard focus asks Windows for its own focus, which activates the window)
			if (!App.Headless) {
				exe.Focus();
			}
		};
		w.Closed += (_, _) => {
			if (made != null) {
				a_made(made, imported);
			}
		};
		return w;
	}

	// What is asked before a setup is made that lacks tools (null: nothing to ask). A setup gets its steps as it is made and no other later, so a tool that is on
	// the PC and not in Mod Organizer's list would never be run, and nothing would say so
	public static (string Title, string Text)? WithoutTools(Setup a_made, IReadOnlyList<string> a_unlisted) =>
		a_unlisted.Count > 0 ? (WindowWords.Word("Tools that are not in the list"),
			WindowWords.F($"On this PC, but not in Mod Organizer's list: {string.Join(", ", a_unlisted)}. A setup has a step only for a tool in that list. Go back and press Find the tools to add them.", Vortex.Is(a_made.Mo2Exe))) :
		a_made.Steps.All(s => Setup.SaveSteps.Contains(s.Key)) ? (WindowWords.Word("No tool in the list"),
			WindowWords.Word("Mod Organizer's list holds none of the tools, so this setup would have nothing to run. Go back and press Find the tools: it says where to get each one.", Vortex.Is(a_made.Mo2Exe))) : null;

	static string Safe(string a_name) => string.Concat(a_name.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '-' : c));
}
