// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;

namespace ToolRunner.App;

// The settings window: the setup's own settings and each step's, in plain names; edited on a copy, checked, saved with a
// backup (MainViewModel.SaveSetup) - never a hand-edited file.
public static class SettingsPanel
{
	static readonly Dictionary<string, string> Labels = new(StringComparer.Ordinal) {
		["executable"] = "MO2 Executables entry",
		["image"] = "Program file name",
		["output_mod"] = "Output mod",
		["then_move_to_mod"] = "Output mod",
		["output_dir"] = "Tool output folder",
		["into_mod"] = "Move the output into its mod after (off: it stays in the output folder)",
		["deadline_min"] = "Give up after (minutes)",
		["enable_during"] = "Mods switched ON while it runs (one per line)",
		["disable_during"] = "Mods switched OFF while it runs (one per line)",
		["replaces"] = "Mods it replaces - kept off after (one per line)",
		["worldspaces"] = "Worldspaces (all, or one per line)",
		["args"] = "Extra arguments",
		["settings"] = "PGPatcher settings set (a file beside the setup)",
		["pglite_check"] = "Stop when PGLite's tick and PGLite Mode disagree",
		["launch_executable"] = "Game launcher (MO2 Executables entry)",
		["interior_cell"] = "Cell the clean save is made in (QASmoke)",
		["dyndolod_wait_s"] = "Wait after DynDOLOD goes off (seconds)",
		["dyndolod_off"] = "Switch DynDOLOD off in game first",
		["save"] = "Save to start from (empty = the newest)",
		["start_min"] = "Game start limit (minutes)",
		["wait_s"] = "Wait after a save loads (seconds)",
		["by"] = "How (fasterngio or game)",
		["fasterngio_exe"] = "FasterNGIO's program",
		["fasterngio_args"] = "FasterNGIO's arguments",
		["exe"] = "Program",
		["dyndolod"] = "DynDOLOD's folder",
		["preset"] = "DynDOLOD preset file",
		["no_terrain_underside"] = "Never make a terrain underside",
		["reads"] = "The terrain LOD folder it paints",
		["min_files"] = "Fewest files that counts as a result",
		["hidden"] = "Hidden (the tool runs where it never shows on the screen)",
		["caches"] = "Shader caches (each: its shader mod, its cache mod)",
		["settle_s"] = "Wait before closing (seconds)",
		["quiet_min"] = "Done when quiet for (minutes), when the game's processor use cannot be read",
		["idle_s"] = "Done when the game has gone quiet for (seconds)",
		["build_for_off"] = "Also build the cache of a shader mod that is switched off",
		["on_crash"] = "When the game crashes while compiling: ask, restart or stop",
		["crash_wait_min"] = "Wait for an answer after a crash, then start the game again (minutes)",
		["max_restarts"] = "Restarts allowed",
		["build_min"] = "Patcher build limit (minutes)",
		["extra_args"] = "Extra arguments (one per line)",
		["stall_min"] = "Give up when nothing moves for (minutes)",
		["compile_watch_s"] = "Watch for a shader compile before a save is loaded (seconds)",
		["compile_max_min"] = "Longest shader compile waited for before a save is loaded (minutes)",
		["sanity_min"] = "Stop when the shader mod shows no sign of running for (minutes)",
		["first_start_min"] = "A first game start that ends sooner counts as a fault (minutes)",
		["max_idle_restarts"] = "Restarts in a row allowed that add no grass file",
		["max_offers"] = "Times Faster Archives may close the game for its offer",
		["offer_wait_min"] = "Wait for a choice in Faster Archives' window (minutes)",
		["start_buttons"] = "Words on the tool's start button (one per line)",
		["skse_dll"] = "AnvilLOD's --skse-dll value",
		["settings_dirs"] = "More folders the tool keeps settings in (one per line)",
		["live_settings"] = "PGPatcher's settings file",
		["pgpatcher_mod"] = "The mod PGPatcher is installed in",
		["exe_path"] = "Synthesis's program file",
		["roads"] = "Road set (the name ACMOS gives it)",
		["stuck_min"] = "Start the game again when no grass file is added for (minutes)",
	};

	// every label the step editor can show for a known setting (a shipped language must hold each)
	public static IReadOnlyCollection<string> StepLabels => [.. Labels.Values.Append(AnvilPresetLabel).Append(UndersidePresetLabel).Append(ArriveLabel).Append(NoCleanSaveLabel).Distinct(StringComparer.Ordinal)];

	// an edit not saved yet (the window asks before Settings closes over it)
	public static bool HasChanges { get; private set; }

	static void Changed()
	{
		HasChanges = true;
		s_showChanged?.Invoke();
	}

	// the drawing on screen: Save and Undo changes come on with the first change
	static Action? s_showChanged;

	// Every setting the drawing on screen shows: where it is kept, the value it held when drawn, its name, and whether it is typed
	// into a box - so the box before a save names exactly what the save writes over
	static readonly List<(JsonObject Obj, string Key, string? Before, string Label, bool Typed)> s_shown = [];
	// the typed settings the player typed into since the drawing: a save writes a typed value the way it keeps one (a whole
	// number as one, a path without its quotes, a list without empty lines), so one never typed into is no change of theirs
	static readonly HashSet<string> s_typedIn = new(StringComparer.Ordinal);

	// the setting's name as the box before a save says it
	static string Shown(JsonObject a_obj, string a_key, JsonNode? a_wouldWrite, string a_label, string? a_step, bool a_typed = false)
	{
		var label = a_step == null ? WindowWords.Word(a_label) : WindowWords.Word(StepCatalog.Name(a_step)) + ": " + WindowWords.Word(a_label);
		s_shown.Add((a_obj, a_key, a_wouldWrite?.ToJsonString(), label, a_typed));
		return label;
	}

	// a typed setting the player typed into
	static void TypedIn(string a_label)
	{
		s_typedIn.Add(a_label);
		Changed();
	}

	// the names of the settings whose value differs from what it was when Settings was drawn (each named once)
	static List<string> ChangedNames() =>
		[.. s_shown.Where(s => (!s.Typed || s_typedIn.Contains(s.Label)) && s.Obj[s.Key]?.ToJsonString() != s.Before).Select(s => s.Label).Distinct(StringComparer.Ordinal)];

	// The setup's file the settings shown were opened for (null: none). The window stays open while another setup is picked
	// in the main window: what it shows is then another setup's than the one picked.
	static string? s_openedFor;

	public static bool IsFor(Setup? a_setup) => string.Equals(s_openedFor, a_setup?.File, StringComparison.OrdinalIgnoreCase);

	// Why settings opened for one setup are not saved while another is picked (null: they were opened for the picked one). Saved
	// all the same, they would be written over the picked setup's own.
	public static string? NotThisSetup(string a_openedFor, string a_openedName, Setup? a_picked) =>
		MainViewModel.StillShown(a_openedFor, a_picked?.File) ? null
			: a_picked == null ? WindowWords.Format("Not saved: these are the settings of \"{0}\", and no setup is picked in the main window now. Pick \"{0}\" again to save them (what was typed stays here).", a_openedName)
			: WindowWords.Format("Not saved: these are the settings of \"{0}\", and \"{1}\" is picked in the main window now. Pick \"{0}\" again to save them (what was typed stays here), or press Undo changes to see the picked setup's.", a_openedName, a_picked.Name);

	const string StepsOwn = "set by the step";

	// every game start of a step: how often Faster Archives may close the game for its offer, and how long its window may wait
	static readonly (string Key, JsonValueKind Kind, string Default)[] OfferOfFasterArchives = [("max_offers", JsonValueKind.Number, "3"), ("offer_wait_min", JsonValueKind.Number, "30")];

	// a game start that loads a save: the start's limit and the watch for a shader compile before the load is sent
	static readonly (string Key, JsonValueKind Kind, string Default)[] BeforeASaveLoads = [("start_min", JsonValueKind.Number, "8"), ("compile_watch_s", JsonValueKind.Number, "300"), ("compile_max_min", JsonValueKind.Number, "90")];

	static readonly (string Key, JsonValueKind Kind, string Default)[] ModsWhileItRuns = [("enable_during", JsonValueKind.Array, "none"), ("disable_during", JsonValueKind.Array, "none")];

	// settings a step reads that its file may not list yet (shown empty, with the default the step uses): each one a step
	// reads and a new setup does not write stands here, so none can be reached only by editing the setup's file by hand
	static readonly Dictionary<string, (string Key, JsonValueKind Kind, string Default)[]> Known = new(StringComparer.Ordinal) {
		["shaders"] = [("build_for_off", JsonValueKind.False, "off"), ("on_crash", JsonValueKind.String, "ask"), ("crash_wait_min", JsonValueKind.Number, "30"),
			("idle_s", JsonValueKind.Number, "45"), ("quiet_min", JsonValueKind.Number, "5"), ("min_files", JsonValueKind.Number, "50"), ("max_restarts", JsonValueKind.Number, "3"),
			("sanity_min", JsonValueKind.Number, "3"), ("settle_s", JsonValueKind.Number, "30"), .. ModsWhileItRuns, .. OfferOfFasterArchives],
		["cleansave"] = [("settle_s", JsonValueKind.Number, "10"), .. BeforeASaveLoads, .. OfferOfFasterArchives],
		["playsave"] = [("save", JsonValueKind.String, "none"), ("wait_s", JsonValueKind.Number, "60"), ("dyndolod_wait_s", JsonValueKind.Number, "30"), ("settle_s", JsonValueKind.Number, "10"), .. BeforeASaveLoads, .. OfferOfFasterArchives],
		["grass"] = [("stall_min", JsonValueKind.Number, "10"), ("min_files", JsonValueKind.Number, "100"), ("fasterngio_args", JsonValueKind.String, "the window's choices, else --world all"),
			("first_start_min", JsonValueKind.Number, "5"), ("stuck_min", JsonValueKind.Number, "20"), ("max_restarts", JsonValueKind.Number, "15"), ("max_idle_restarts", JsonValueKind.Number, "3"),
			.. ModsWhileItRuns, .. OfferOfFasterArchives],
		["pgpatcher"] = [("pglite_check", JsonValueKind.False, "off"), ("settings", JsonValueKind.String, "none"), ("live_settings", JsonValueKind.String, StepsOwn), ("pgpatcher_mod", JsonValueKind.String, StepsOwn),
			("args", JsonValueKind.String, "--autostart"), .. ModsWhileItRuns],
		["xlodgen"] = [("min_files", JsonValueKind.Number, "100"), (ToolRunner.Steps.XLodGenStep.IntoModSetting, JsonValueKind.True, "on"), ("args", JsonValueKind.String, StepsOwn), .. ModsWhileItRuns],
		["acmos"] = [("hidden", JsonValueKind.True, "on"), ("min_files", JsonValueKind.Number, "100"), ("roads", JsonValueKind.String, StepsOwn), ("exe", JsonValueKind.String, StepsOwn)],
		["treelodgen"] = [("preset", JsonValueKind.String, "none"), ("extra_args", JsonValueKind.Array, "none"), .. ModsWhileItRuns],
		["texgen"] = [("min_files", JsonValueKind.Number, "1"), ("start_buttons", JsonValueKind.Array, StepsOwn), ("args", JsonValueKind.String, StepsOwn), .. ModsWhileItRuns],
		["dyndolod"] = [("no_terrain_underside", JsonValueKind.False, "off"), ("preset", JsonValueKind.String, "none"), ("min_files", JsonValueKind.Number, "1"),
			("start_buttons", JsonValueKind.Array, StepsOwn), ("args", JsonValueKind.String, StepsOwn), .. ModsWhileItRuns],
		["anvillod"] = [("preset", JsonValueKind.String, "high"), ("skse_dll", JsonValueKind.String, "auto"), ("min_files", JsonValueKind.Number, "50"), ("extra_args", JsonValueKind.Array, "none"), .. ModsWhileItRuns],
		["easylod"] = [("min_files", JsonValueKind.Number, "50"), ("extra_args", JsonValueKind.Array, "none"), .. ModsWhileItRuns],
		["landscapefixer"] = [("min_files", JsonValueKind.Number, "3"), ("args", JsonValueKind.String, "none"), .. ModsWhileItRuns],
		["pandora"] = [("args", JsonValueKind.String, "--auto_run --auto_close"), .. ModsWhileItRuns],
		["nemesis"] = [.. ModsWhileItRuns],
		["synthesis"] = [("build_min", JsonValueKind.Number, "15"), ("exe_path", JsonValueKind.String, StepsOwn), .. ModsWhileItRuns],
	};

	// What a step's page offers beyond what its file lists: the step's own (Known), then what every step with a tool, an
	// output or a time limit of its own reads. The two save steps have no time limit of the whole step (their waits are
	// their own settings), so none is offered there
	static IEnumerable<(string Key, JsonValueKind Kind, string Default)> Offered(string a_step, JsonObject a_settings)
	{
		foreach (var k in Known.GetValueOrDefault(a_step, [])) {
			yield return k;
		}
		if (a_settings.ContainsKey("executable")) {
			yield return ("image", JsonValueKind.String, StepsOwn);
			yield return ("settings_dirs", JsonValueKind.Array, "none");
		}
		if (a_settings.ContainsKey("output_mod") || a_settings.ContainsKey("then_move_to_mod")) {
			yield return ("replaces", JsonValueKind.Array, "none");
		}
		if (!Setup.SaveSteps.Contains(a_step)) {
			yield return ("deadline_min", JsonValueKind.Number, StepsOwn);
		}
	}

	// every setting a_step's page can offer when the step's file does not hold it
	public static IReadOnlyCollection<string> OfferedKeys(string a_step) =>
		[.. Offered(a_step, new JsonObject { ["executable"] = "", ["output_mod"] = "" }).Select(k => k.Key)];

	// the label a_step's page shows for a setting
	public static string LabelOf(string a_key, string a_step) => Label(a_key, a_step);

	// the mods a LOD step builds from and the LOD tool's own help, each a page to open (the runner never guesses their values)
	static void LodBlock(MainWindow a_w, Setup a_setup, string a_step, Panel a_host)
	{
		a_host.Children.Add(new TextBlock { Text = WindowWords.Word("LOD can come out too bright, too dark or missing when its settings do not match the mods it is built from. The Mod Page of each of those mods (and the LOD tool's help) says what it needs - Tool Runner never guesses another author's values."),
			Style = (Style)a_w.FindResource("MutedText"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 6) });
		static Button Link(MainWindow a_win, string a_text, string a_url)
		{
			var b = new Button { Content = a_text, Style = (Style)a_win.FindResource("Ghost"), Margin = new Thickness(10, 0, 0, 0), ToolTip = a_url };
			b.Click += (_, _) => Opened(a_win, a_url);
			return b;
		}
		var docs = new WrapPanel { Margin = new Thickness(-10, 0, 0, 6) };
		a_host.Children.Add(docs);
		var note = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6) }.Live(TextBlock.ForegroundProperty, "Warn");
		a_host.Children.Add(note);
		// the setup's own pages (a Community Shaders setup has one more) - read off the profile, so not on the window's thread
		_ = Task.Run(() => {
			try {
				var mo2 = Mo2Instance.Load(a_setup.Mo2Exe, a_setup.Mo2Instance);
				return (LodGuide.DocsFor(a_setup, mo2, a_step), LodGuide.SetupNote(a_setup, mo2, a_step));
			} catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException) {
				return (LodGuide.Docs.GetValueOrDefault(a_step, []).ToList(), (string?)null);
			}
		}).ContinueWith(t => {
			// a read that failed some other way leaves the block without its pages (never an error box over the settings)
			if (!t.IsCompletedSuccessfully) {
				return;
			}
			// (added after the page was put into the window's language: each said in it here)
			foreach (var (title, url) in t.Result.Item1) {
				docs.Children.Add(Link(a_w, WindowWords.Word(title), url));
			}
			note.Text = WindowWords.Word(t.Result.Item2 ?? "");
			note.Visibility = t.Result.Item2 == null ? Visibility.Collapsed : Visibility.Visible;
		}, TaskScheduler.FromCurrentSynchronizationContext());
		var rows = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
		var find = new Button { Content = "Find the mods it is built from", Style = (Style)a_w.FindResource("Ghost"), HorizontalAlignment = HorizontalAlignment.Left };
		find.Click += async (_, _) => {
			find.IsEnabled = false;
			rows.Children.Clear();
			rows.Children.Add(new TextBlock { Text = "Reading the profile's plugins ...", Style = (Style)a_w.FindResource("MutedText") });
			try {
				var hits = await Task.Run(() => LodGuide.Find(a_setup, Mo2Instance.Load(a_setup.Mo2Exe, a_setup.Mo2Instance), a_step));
				rows.Children.Clear();
				rows.Children.Add(new TextBlock { Text = hits.Count == 0 ? WindowWords.Word("No ticked mod changes what it builds from.") :
					WindowWords.F($"{hits.Count} ticked mod(s) change what it builds from - check each one's page for its LOD settings:"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 4) });
				foreach (var h in hits) {
					var row = new DockPanel { Margin = new Thickness(0, 2, 0, 2) };
					if (h.Page != null) {
						var open = Link(a_w, WindowWords.Word("Mod Page"), h.Page);
						DockPanel.SetDock(open, Dock.Right);
						row.Children.Add(open);
					}
					var what = string.Join(LodGuide.KindsJoin, h.What.Split(LodGuide.KindsJoin).Select(WindowWords.Word));
					row.Children.Add(new TextBlock { Text = $"{h.Mod} ({what})" + (h.Page == null ? WindowWords.Word(" - no Nexus page recorded") : ""), TextWrapping = TextWrapping.Wrap,
						VerticalAlignment = VerticalAlignment.Center });
					rows.Children.Add(row);
				}
				// (built after the window loaded: into its language like the rest of it)
				WindowWords.Tree(rows);
			} catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException) {
				rows.Children.Clear();
				rows.Children.Add(new TextBlock { Text = WindowWords.Format("Could not read the profile: {0}", WindowWords.Reason(e.Message)), TextWrapping = TextWrapping.Wrap });
			} finally {
				find.IsEnabled = true;
			}
		};
		a_host.Children.Add(find);
		a_host.Children.Add(rows);
	}

	// how much room this setup's run backups take, and a clean-up to the newest few without waiting for a run
	static void BackupsBlock(MainWindow a_w, MainViewModel a_vm, Panel a_host)
	{
		var setup = a_vm.Setup!;
		var say = new TextBlock { Style = (Style)a_w.FindResource("MutedText"), TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0),
			Text = "Measuring this setup's run backups ..." };
		var tidy = new Button { Content = "Keep only the newest now", Style = (Style)a_w.FindResource("Ghost"), IsEnabled = false, Margin = new Thickness(0, 0, 8, 6) };
		var open = new Button { Content = "Open the backups folder", Style = (Style)a_w.FindResource("Ghost"), Margin = new Thickness(0, 0, 0, 6) };
		open.Click += (_, _) => {
			if (MainViewModel.OpenFolder(setup.BackupDir) is { } why) {
				a_w.Say(WindowWords.Format("The folder did not open: {0}", WindowWords.Reason(why)));
			}
		};
		static string Gb(long a_b) => a_b >= 1L << 30 ? $"{a_b / (double)(1L << 30):0.0} GB" : $"{a_b / (double)(1L << 20):0} MB";
		async void Measure()
		{
			var all = await Task.Run(() => {
				try {
					return Runner.BackupsOf(setup, AppPaths.Runs);
				} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
					return [];
				}
			});
			var keep = Setup.Int(setup.Root, "keepBackups") ?? 5;
			say.Text = all.Count == 0 ? WindowWords.Word("This setup has no run backups yet.") :
				WindowWords.F($"This setup's run backups: {all.Count} run(s), {Gb(all.Sum(b => b.Bytes))} in all - ") +
				(keep > 0 ? WindowWords.F($"the newest {keep} are kept after each run.") : WindowWords.Word("every one is kept (Backups to keep is 0)."));
			tidy.IsEnabled = keep > 0 && all.Count > keep;
			tidy.ToolTip = WindowWords.F($"Removes all but the newest {keep} now (the number saved above); the backup of a run going now and one an unfinished run needs are never touched");
		}
		tidy.Click += async (_, _) => {
			var keep = Setup.Int(setup.Root, "keepBackups") ?? 5;
			if (!Ask.Show(a_w, "Remove old backups", WindowWords.F($"All but the newest {keep} of this setup's run backups are deleted for good (they are copies of outputs and settings from runs that finished long ago). A backup an unfinished run still needs is kept."),
			        "Remove them", "Keep them")) {
				return;
			}
			tidy.IsEnabled = false;
			using var hand = a_w.Working(WindowWords.Word("old backups are being removed"));
			try {
				var removed = await Task.Run(() => {
					// one at a time with runs and put-backs (the run lock, taken and given back on this thread)
					using var hold = Runner.HoldSoon(AppPaths.Data);
					return hold == null ? null : Runner.PruneBackupsOf(setup, AppPaths.Runs, null, keep, RunLog.Null);
				});
				a_vm.Say(removed == null ? WindowWords.Word("Not removed: a run or a put-back is going - try again when it is done.") : WindowWords.F($"{removed.Count} old backup(s) removed."), removed == null ? "bad" : "good");
			} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
				// a backup folder that went away or locked part way: said, and the button can be pressed again
				a_vm.Say(WindowWords.Format("The old backups could not all be looked at: {0}", WindowWords.Reason(e.Message)), "bad");
			} finally {
				tidy.IsEnabled = true;
			}
			Measure();
		};
		var row = new WrapPanel { Margin = new Thickness(230, -4, 0, 12) };
		row.Children.Add(say);
		row.Children.Add(tidy);
		row.Children.Add(open);
		a_host.Children.Add(row);
		Measure();
	}

	// the page that explains a step's tool: its download page (the author's description and instructions), or for the save steps
	// DynDOLOD's own help on the clean save
	public static (string Url, string What)? HelpPage(string a_step) =>
		a_step is "cleansave" or "playsave" ? ("https://dyndolod.info/Help/Clean-Save", "DynDOLOD's help on the clean save") :
		ToolInfo.Pages.TryGetValue(a_step, out var page) ? (page.Replace("?tab=files", "", StringComparison.Ordinal), "the tool's Mod Page") : null;

	// a page in the player's browser; when it does not open, the main window says why
	static void Opened(MainWindow a_w, string a_url)
	{
		if (MainViewModel.OpenPage(a_url) is { } why) {
			a_w.Say(WindowWords.Format("The page did not open: {0}", WindowWords.Reason(why)));
		}
	}

	// one line of a Windows file picker's filter: its name in the window's language (a "|" in a translation would end the name
	// there and read as the pattern), then the pattern
	public static string FilterOf(string a_name, string a_pattern) => WindowWords.Word(a_name).Replace("|", "", StringComparison.Ordinal) + "|" + a_pattern;

	// (a setting saved under an empty key still gets a name: its editor is announced by it)
	// AnvilLOD's "preset" is a word (its own low / medium / high), DynDOLOD's a file
	const string AnvilPresetLabel = "AnvilLOD preset";

	// (the DynDOLOD step reads the file for that one switch alone: DynDOLOD's window loads what was saved in it)
	const string UndersidePresetLabel = "DynDOLOD preset file, for \"Never make a terrain underside\"";

	// (in the two save steps the wait is the one after the player was moved, not one before the game closes)
	const string ArriveLabel = "Wait after the teleport (seconds)";

	// (the final save starts from the run's own clean save; the save a setup names is only for a run that made none)
	const string NoCleanSaveLabel = "Save to start from when the run made no clean save";

	static string Label(string a_key, string a_step) => a_step == "anvillod" && a_key == "preset" ? AnvilPresetLabel :
		a_step == "dyndolod" && a_key == "preset" ? UndersidePresetLabel :
		a_key == "settle_s" && Setup.SaveSteps.Contains(a_step) ? ArriveLabel :
		a_key == "save" && a_step == "playsave" ? NoCleanSaveLabel : Label(a_key);

	static string Label(string a_key) => Labels.TryGetValue(a_key, out var l) ? l : a_key.Length == 0 ? "Unnamed setting" : char.ToUpperInvariant(a_key[0]) + a_key[1..].Replace('_', ' ');

	// the picked setup's file does not read (edited by hand, cut off by another program): why, and the copy an earlier save kept
	static void BringBack(MainWindow a_w, MainViewModel a_vm, StackPanel a_stack, SetupItem a_setup, string a_fault)
	{
		void Line(string a_text, string? a_style = null) => a_stack.Children.Add(new TextBlock { Text = a_text, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8),
			Style = a_style == null ? null : (Style)a_w.FindResource(a_style) });
		Line(WindowWords.Format("The setup {0} does not read: {1}", a_setup.Name, WindowWords.Reason(a_fault)));
		if (!a_vm.SetupDamaged) {
			return;
		}
		var copies = Path.Combine(AppPaths.Data, "Setup backups");
		(string Text, DateTime At)? newest = null;
		try {
			newest = Setup.NewestCopyThatReads(a_setup.File, copies);
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			// (a folder of copies that will not list holds none that can be brought back)
		}
		if (newest is not { } copy) {
			Line(WindowWords.Word("No earlier copy of it is kept: make the setup again with New setup."));
			return;
		}
		var back = new Button { Content = WindowWords.Format("Bring back the copy of {0}", Times.Stamp(copy.At, false)),
			Style = (Style)a_w.FindResource("Primary"), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 4, 0, 8) };
		back.Click += async (_, _) => {
			back.IsEnabled = false;
			var why = await Task.Run(() => MainViewModel.WriteSetup(AppPaths.Data, a_setup.File, copy.Text, copies)).ConfigureAwait(true);
			if (why != null) {
				a_vm.Say(WindowWords.Format("The copy could not be brought back: {0}", WindowWords.Reason(why)), "bad");
				back.IsEnabled = true;
				return;
			}
			a_vm.LoadSetups(a_setup.File);
			a_vm.LoadSteps();
			a_w.ShowPanel("settings", true, true);
			a_vm.Say(WindowWords.F($"The setup is the copy of {Times.Stamp(copy.At, false)} again. Look through its settings, then press Check (F5)."), "good");
		};
		a_stack.Children.Add(back);
		Line(WindowWords.Word("A copy is kept at every save. The damaged file is kept with the copies."), "MutedText");
	}

	// Which drawing of the settings is the one on screen: counted on with every drawing, and when the settings window closes.
	// A save that ends later goes on only for the drawing it was started from (a setup's file alone does not tell: the
	// window may have been closed and opened again for the same setup, with new edits in it)
	static int s_drawing;

	public static FrameworkElement Build(MainWindow a_w, MainViewModel a_vm)
	{
		var drawing = ++s_drawing;
		s_openedFor = a_vm.Setup?.File;
		s_errors = null;
		s_shown.Clear();
		s_typedIn.Clear();
		s_showChanged = null;
		if (a_vm.Setup == null) {
			if (a_vm.SetupFault is { } fault && a_vm.SelectedSetup is { } damaged) {
				var none = new StackPanel();
				BringBack(a_w, a_vm, none, damaged, fault);
				return none;
			}
			return new TextBlock { Text = "Make or pick a setup first.", TextWrapping = TextWrapping.Wrap };
		}
		// whose settings these are, for as long as this panel stands (Save writes to no other setup)
		var (openedFor, openedName) = (a_vm.Setup.File, a_vm.Setup.Name);
		var work = (JsonObject)a_vm.Setup.Root.DeepClone();
		// the setup as these settings found it: Save writes only what was changed here over the setup as it is by then (a step
		// hidden, deleted, moved or switched in the main window meanwhile is never put back)
		var opened = (JsonObject)a_vm.Setup.Root.DeepClone();
		// the setup's steps, and which of them is open on the Steps page (-1 = none) - the search names the other steps that hold its word
		var steps = (work["steps"] as JsonArray)?.OfType<JsonObject>().ToList() ?? [];
		var shown = -1;
		HasChanges = false;
		// The settings in sub-menus. Each page is a panel of its own; the list on the left shows one at
		// a time, and the search shows the matching rows of every page at once. `stack` is the page the rows below go into.
		var pages = new List<(string Name, StackPanel Panel)>();
		StackPanel Page(string a_name)
		{
			var p = new StackPanel();
			p.Children.Add(new TextBlock { Text = a_name.ToUpperInvariant(), Style = (Style)a_w.FindResource("H2"), Margin = new Thickness(0, 0, 0, 10), Tag = HeadTag });
			pages.Add((a_name, p));
			return p;
		}
		// (each page holds what a player sets; what is set rarely, and every command line, is on Advanced)
		StackPanel setupPage = Page("Setup"), runPage = Page("Run"), gamePage = Page("Game steps"), backupPage = Page("Backups"), alertPage = Page("Alerts"),
			stepPage = Page("Steps"), toolPage = Page("Tools"), programPage = Page("Program"), keysPage = Page("Shortcuts"), advancedPage = Page("Advanced");
		// (the pages are shown in the window's language and known by their English names)
		var cats = new ListBox { MinWidth = 168, MaxWidth = 300, Margin = new Thickness(0, 0, 16, 0), ItemsSource = pages.Select(p => WindowWords.Word(p.Name)).ToList(), SelectedIndex = s_page < pages.Count ? s_page : 0,
			VerticalAlignment = VerticalAlignment.Top, BorderThickness = new Thickness(0), Background = System.Windows.Media.Brushes.Transparent };
		System.Windows.Automation.AutomationProperties.SetName(cats, "Settings pages");
		s_cats = cats;
		s_catNames = [.. pages.Select(p => p.Name)];
		var host = new StackPanel();
		var scroller = new ScrollViewer { Content = host, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(0, 0, 12, 0) };
		System.Windows.Automation.AutomationProperties.SetName(scroller, "The settings of the page picked");
		// with nothing searched for: the picked page alone; with a word: every page that still shows a row
		void ShowPages(string a_q)
		{
			for (var i = 0; i < pages.Count; ++i) {
				var p = pages[i].Panel;
				var any = p.Children.OfType<FrameworkElement>().Any(e => e.Visibility == Visibility.Visible && e is not TextBlock { Tag: HeadTag });
				p.Visibility = (a_q == "" ? i == cats.SelectedIndex : any) ? Visibility.Visible : Visibility.Collapsed;
			}
		}
		int FilterAll(string a_q)
		{
			var hits = pages.Sum(p => Filter(p.Panel, a_q));
			ShowPages(a_q);
			return hits;
		}
		var stack = setupPage;
		var errors = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) }.Live(TextBlock.ForegroundProperty, "Bad");
		s_errors = errors;
		var apply = new List<Func<string?>>();

		void Head(string a_t) => stack.Children.Add(new TextBlock { Text = a_t, Style = (Style)a_w.FindResource("H2"), Margin = new Thickness(0, 18, 0, 8), Tag = HeadTag });

		// a search over every setting (Ctrl+F while Settings is open)
		var find = new TextBox { Margin = new Thickness(0, 0, 0, 4), ToolTip = "Ctrl+F" };
		System.Windows.Automation.AutomationProperties.SetName(find, "Find a setting");
		System.Windows.Automation.AutomationProperties.SetAcceleratorKey(find, "Ctrl+F");
		var findHint = new TextBlock { Text = "Find a setting - type a word (Ctrl+F)", Style = (Style)a_w.FindResource("MutedText"), Margin = new Thickness(0, 0, 0, 6) };
		find.TextChanged += (_, _) => {
			var hits = FilterAll(find.Text.Trim());
			findHint.Text = FindHint(hits, find.Text.Trim(), steps, shown);
		};
		s_find = find;
		// picking a page ends a search (its box is emptied, which shows that page alone) and is kept for the next time
		cats.SelectionChanged += (_, _) => {
			s_page = Math.Max(0, cats.SelectedIndex);
			if (find.Text != "") {
				find.Text = "";
			} else {
				ShowPages("");
			}
			scroller.ScrollToTop();
			cats.ScrollIntoView(cats.SelectedItem);
		};
		// the search and its hint, with History and Themes to their right (added below)
		var top = new Grid();
		top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
		var findBox = new StackPanel();
		findBox.Children.Add(find);
		findBox.Children.Add(findHint);
		top.Children.Add(findBox);


		// a copy another player can import - its steps and options, nothing of this PC
		var share = new Button { Content = "Share this setup ...", Style = (Style)a_w.FindResource("Ghost"), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 8),
			ToolTip = "Writes a copy of this setup (as last saved) for another player: every path of this PC and the commands it runs before and after a run are taken out" };
		share.Click += async (_, _) => {
			if (a_vm.Setup is not { } current || !share.IsEnabled) {
				return;
			}
			// These settings stay open when another setup is picked over what was typed: the button would stand under one setup's
			// name and write a copy of the other. Only the setup these settings were opened for is shared from here
			if (!MainViewModel.StillShown(openedFor, current.File)) {
				a_vm.Say(WindowWords.F($"Not shared: these are the settings of \"{openedName}\", and \"{current.Name}\" is picked in the main window now. Pick the first one again to share it."), "bad");
				return;
			}
			// (it writes into the data folder: never while that folder is being moved, and one at a time - a Settings drawn
			// again while one writes has a Share button of its own)
			if (a_vm.MovingData) {
				a_vm.Say(a_vm.WhyNotWriting(WindowWords.Word("Not shared"))!, "bad");
				return;
			}
			if (a_vm.SharingSetup) {
				a_vm.Say("A shared copy is still being written - share again when it is done.", "bad");
				return;
			}
			// the setup as it is this moment, written off the window's thread; one share at a time
			share.IsEnabled = false;
			a_vm.SharingSetup = true;
			var text = System.Text.Encoding.UTF8.GetBytes(current.Root.ToJsonString());
			var source = current.File;
			try {
				var (file, gone) = await Task.Run(() => SetupShare.Write(Setup.Parse(text, source), Path.Combine(AppPaths.Data, "Shared setups"), MainWindow.AppVersion))
					.ConfigureAwait(true);
				if (Ask.Show(a_w, "Shared copy made", WindowWords.F($"It is ready: {Path.GetFileName(file)}") + "\n\n" + WindowWords.Word("What the other player sets themselves:") + "\n" +
				    (gone.Count == 0 ? WindowWords.Word("nothing") : string.Join("\n", gone.Select(g => "- " + WindowWords.Share(g)))) + "\n\n" + WindowWords.Word("It is brought in with New setup > Import a setup file."),
				    "Show the file", "Close") && MainViewModel.ShowFile(file) is { } notShown) {
					a_vm.Say(WindowWords.F($"It is made, and its folder did not open ({WindowWords.Reason(notShown)}): {file}"), "warn");
				}
			} catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidDataException) {
				a_vm.Say(WindowWords.Format("The copy could not be made: {0}", WindowWords.Reason(e.Message)), "bad");
			} finally {
				share.IsEnabled = true;
				a_vm.SharingSetup = false;
			}
		};
		stack.Children.Add(share);
		var mo2 = work["mo2"] as JsonObject ?? (JsonObject)(work["mo2"] = new JsonObject());
		var mo2Boxes = new[] {
			Field(stack, apply, "MO2 program (ModOrganizer.exe)", mo2, "exe"),
			Field(stack, apply, "MO2 instance folder", mo2, "instance"),
			Field(stack, apply, "MO2 profile", mo2, "profile"),
		}.OfType<TextBox>().ToArray();
		Field(stack, apply, "Backups folder", work, "backups");
		stack = gamePage;
		// the character whose saves the game steps load, picked from the characters of the profile's saves (read off the window's thread)
		CharacterChoice(stack, apply, work, a_vm.Setup!, mo2Boxes);
		// ---- Game steps (the rest of that page; the rarely changed ones are on Advanced)
		work["quietGame"] ??= false;
		Field(gamePage, apply, "Run game steps in the background", work, "quietGame", JsonValueKind.True);
		work["copySaves"] ??= true;
		Field(gamePage, apply, "Back up the saves before a game step", work, "copySaves", JsonValueKind.True);
		Choice(gamePage, apply, "Rebuild shader caches", work, "shaderRebuild", [("whenChanged", "when the shader mod changed"), ("always", "every run"), ("never", "never")]);

		// ---- Run
		// the preview before a run
		work["previewBeforeRun"] ??= true;
		Field(runPage, apply, "Show the run preview before it starts", work, "previewBeforeRun", JsonValueKind.True);
		// on by default - the tools after them build on what the skipped tools made
		work[Runner.KeepEarlierSetting] ??= true;
		Field(runPage, apply, "When a run starts at a later step, leave the earlier tools' outputs on (they are not run again)", work, Runner.KeepEarlierSetting, JsonValueKind.True);
		// the forecast of the room a run takes: on, a run that will not fit is not started; off, it is only told
		work["diskForecastStops"] ??= true;
		Field(runPage, apply, "Do not start a run that will not fit on the disk (off: warn only)", work, "diskForecastStops", JsonValueKind.True);
		work["keepMo2Open"] ??= false;
		// (Vortex always stays open)
		if (!Vortex.Spoken) Field(runPage, apply, "Keep MO2 open during a run (fewer restarts; needs the MO2 Tools menu entry)", work, "keepMo2Open", JsonValueKind.True);

		// ---- Backups: only the last few runs' kept, as a zip, their size and a clean-up
		work["keepBackups"] ??= 5;
		Field(backupPage, apply, "Backups to keep (runs; 0 = all)", work, "keepBackups", JsonValueKind.Number);
		BackupsBlock(a_w, a_vm, backupPage);
		work["zipBackups"] ??= true;
		Field(backupPage, apply, "Zip old outputs in the backup (much smaller)", work, "zipBackups", JsonValueKind.True);

		// ---- Alerts
		var alerts = work["alerts"] as JsonObject ?? (JsonObject)(work["alerts"] = new JsonObject { ["notification"] = true, ["sound"] = true, ["flash"] = false });
		Field(alertPage, apply, "Windows notification", alerts, "notification", JsonValueKind.True);
		Field(alertPage, apply, "Sound", alerts, "sound", JsonValueKind.True);
		Field(alertPage, apply, "Flash the taskbar button", alerts, "flash", JsonValueKind.True);

		stack = programPage;

		Head("LANGUAGE");
		var languageNote = new TextBlock { Text = "The window's language. A language file put in the Languages folder adds to the shipped ones, or corrects one: it holds each English text and its translation, and what it leaves out stays as it was.",
			Style = (Style)a_w.FindResource("MutedText"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) };
		var languages = new ComboBox { MinWidth = 220, Margin = new Thickness(0, 0, 10, 0), ItemsSource = WindowWords.Available(), SelectedItem = WindowWords.Picked() };
		System.Windows.Automation.AutomationProperties.SetName(languages, "The window's language");
		languages.SelectionChanged += (_, _) => {
			if (languages.SelectedItem is string picked && picked != WindowWords.Picked()) {
				try {
					WindowWords.Pick(picked);
					languageNote.Text = WindowWords.Word("It applies the next time this program starts.");
				} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
					a_vm.Say(WindowWords.Format("The language could not be kept: {0}", WindowWords.Reason(e.Message)), "bad");
				}
			}
		};
		var makeLanguage = new Button { Content = "Make a language file ...", Style = (Style)a_w.FindResource("Ghost"), ToolTip = "A file with every text of the window, ready to translate." };
		makeLanguage.Click += (_, _) => {
			try {
				var file = WindowWords.WriteTemplate(a_w);
				a_vm.Say(MainViewModel.OpenFolder(WindowWords.Folder) is { } why ? WindowWords.F($"It is made, and its folder did not open ({WindowWords.Reason(why)}): {file}") : WindowWords.F($"Made: {file}"), "good");
			} catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException) {
				a_vm.Say(WindowWords.Format("The language file could not be made: {0}", WindowWords.Reason(e.Message)), "bad");
			}
		};
		stack.Children.Add(languageNote);
		var languageRow = new ButtonRow(new Thickness(0));
		languageRow.Children.Add(languages);
		languageRow.Children.Add(makeLanguage);
		stack.Children.Add(languageRow);

		// the window's font over the theme's: kept for the whole program, used at once
		Head("FONT");
		stack.Children.Add(new TextBlock { Text = "Fonts made for Skyrim mods and pages. The ones Tool Runner ships are free to share; a font installed in Windows is listed too.",
			Style = (Style)a_w.FindResource("MutedText"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) });
		var fontNames = new List<string> { WindowWords.Word(FontPick.ThemesFont) };
		fontNames.AddRange(FontPick.Offered().Select(f => f.Name));
		var fonts = new ComboBox { MinWidth = 220, HorizontalAlignment = HorizontalAlignment.Left, ItemsSource = fontNames,
			SelectedIndex = Math.Max(0, fontNames.FindIndex(n => string.Equals(n, FontPick.Picked, StringComparison.OrdinalIgnoreCase))) };
		System.Windows.Automation.AutomationProperties.SetName(fonts, "The window's font");
		fonts.SelectionChanged += async (_, _) => {
			if (fonts.SelectedIndex >= 0) {
				await FontPick.Pick(fonts.SelectedIndex == 0 ? "" : fontNames[fonts.SelectedIndex]);
			}
		};
		stack.Children.Add(fonts);

		// a change made in Mod Organizer while the window is open: the steps are read again either way; this says so
		Head("MOD ORGANIZER");
		var mo2Notice = new CheckBox { Content = "A notice when Mod Organizer changes while Tool Runner is open", IsChecked = UiState.Flag(MainWindow.Mo2NoticeKey, true), Margin = new Thickness(0, 0, 0, 4) };
		mo2Notice.OnSwitch(() => UiState.Set(MainWindow.Mo2NoticeKey, mo2Notice.IsChecked == true));
		stack.Children.Add(mo2Notice);

		// ---- Shortcuts: every key of the main window, and the command box that finds any action
		stack = keysPage;
		var keyGrid = new Grid { Margin = new Thickness(0, 0, 0, 12) };
		keyGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(230) });
		keyGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
		foreach (var (keys, what) in MainWindow.KeyList) {
			keyGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
			var k = new TextBlock { Text = keys, Margin = new Thickness(0, 0, 12, 8) }.Live(TextBlock.ForegroundProperty, "Accent");
			var w = new TextBlock { Text = what, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) };
			Grid.SetRow(k, keyGrid.RowDefinitions.Count - 1);
			Grid.SetRow(w, keyGrid.RowDefinitions.Count - 1);
			Grid.SetColumn(w, 1);
			keyGrid.Children.Add(k);
			keyGrid.Children.Add(w);
		}
		stack.Children.Add(keyGrid);
		var openCommands = new Button { Content = "Open the command box", Style = (Style)a_w.FindResource("Ghost"), HorizontalAlignment = HorizontalAlignment.Left, ToolTip = "Ctrl+K" };
		openCommands.Click += (_, _) => a_w.ShowCommands();
		stack.Children.Add(openCommands);

		// add-ons from other modders, each allowed by the player
		stack = toolPage;
		Head("ADD-ONS");
		var addOnNote = new TextBlock { Style = (Style)a_w.FindResource("MutedText"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8),
			Text = "A modder can add a patcher with one file in their mod. The wiki has the guide and an example." };
		var addOnRows = new StackPanel();
		var lookAddOns = new Button { Content = "Look for add-ons in this profile", Style = (Style)a_w.FindResource("Ghost"), Margin = new Thickness(0, 0, 8, 0) };
		var checkAddOn = new Button { Content = "Check an add-on file ...", Style = (Style)a_w.FindResource("Ghost"), ToolTip = "For modders: says in plain words what is wrong with an add-on file" };
		lookAddOns.Click += async (_, _) => {
			addOnRows.Children.Clear();
			if (a_vm.Setup is not { } current) {
				return;
			}
			lookAddOns.IsEnabled = false;
			try {
				// a long mod list on a slow disk: off the window's thread
				var (mo2, found) = await Task.Run(() => {
					var there = Mo2Instance.Load(current.Mo2Exe, current.Mo2Instance);
					return (there, AddOns.Find(there, new Profile(there, current.Profile, () => true)));
				});
				if (a_vm.Setup != current) {
					return;
				}
				addOnNote.Text = found.Count == 0 ? WindowWords.Word("No ticked mod of this profile holds an add-on.") : WindowWords.F($"{found.Count} add-on file(s) in this profile's ticked mods.");
				foreach (var hit in found) {
					var row = new DockPanel { Margin = new Thickness(0, 2, 0, 2) };
					if (hit.AddOn is { } addOn && !AddOns.Allowed(current, addOn)) {
						var allow = new Button { Content = AddOns.InSetup(current, addOn) ? "It changed: allow it again" : "Add it", Style = (Style)a_w.FindResource("Ghost"), Margin = new Thickness(8, 0, 0, 0) };
						allow.Click += async (_, _) => {
							if (HasChanges) {
								a_vm.Say("Save or undo the changes first.", "warn");
								return;
							}
							if (AddOns.OutputTaken(mo2, current, addOn) is { } taken) {
								a_vm.Say(WindowWords.F($"{addOn.Name} would write into the mod {taken}, and a run replaces what its output holds. Rename that mod to use this add-on."), "bad");
								return;
							}
							if (Setup.Bool(current.Root, AddOns.NoAskSetting) != true && !Ask.Show(a_w, "Add this add-on?", addOn.Says(WindowWords.F), "Allow it", "Not now")) {
								return;
							}
							// the box can stay open while a run starts: a run's plan is what its preview showed
							if (await a_vm.InUseNow(WindowWords.Word("Not added")) is { } used) {
								a_vm.Say(used, "warn");
								return;
							}
							// (the setup shown may be another one by now: this add-on is this setup's; and a field typed meanwhile, or
							// settings drawn again, would be lost when the settings are drawn again below)
							if (!ReferenceEquals(a_vm.Setup, current) || drawing != s_drawing) {
								return;
							}
							if (HasChanges) {
								a_vm.Say("Save or undo the changes first.", "warn");
								return;
							}
							if (a_vm.WhyNotWriting(WindowWords.Word("Not added")) is { } notNow) {
								a_vm.Say(notNow, "warn");
								return;
							}
							// (allowed right here: a setup whose programs were the player's own stays theirs, and is not asked about again)
							var known = MainViewModel.StartsKnown(current);
							var before = (JsonObject)current.Root.DeepClone();
							var order = AddOns.AddToSetup(current.Root, addOn, current.Profile);
							if (!await a_vm.SaveSetup()) {
								// the setup shown goes back to what its file holds
								foreach (var k in current.Root.Select(x => x.Key).ToList()) {
									current.Root.Remove(k);
								}
								foreach (var (k, v) in before.ToList()) {
									current.Root[k] = v?.DeepClone();
								}
								return;
							}
							if (known) {
								MainViewModel.AllowStarts(current);
							}
							// (another setup picked while it was written keeps the window, and so does what was typed here meanwhile)
							if (!MainViewModel.StillShown(current.File, a_vm.Setup?.File)) {
								return;
							}
							a_vm.LoadSetups(current.File);
							if (drawing == s_drawing && !HasChanges) {
								a_w.ShowPanel("settings", true);
							}
							if (order != null) {
								a_vm.Say(WindowWords.Reason(order), "warn");
							}
						};
						DockPanel.SetDock(allow, Dock.Right);
						row.Children.Add(allow);
					}
					row.Children.Add(new TextBlock { TextWrapping = TextWrapping.Wrap, Text = hit.AddOn is { } a ?
						WindowWords.F($"{a.Name}, by {a.Author}, in {hit.Mod}") + (AddOns.InSetup(current, a) ? WindowWords.Word(" - in this setup") : "") :
						$"{hit.File}: {string.Join("; ", hit.Problems.Select(WindowWords.Reason))}" });
					addOnRows.Children.Add(row);
				}
				// (built after the window loaded: into its language like the rest of it)
				WindowWords.Tree(addOnRows);
			} catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException) {
				a_vm.Say(WindowWords.Format("The add-ons could not be looked for: {0}", WindowWords.Reason(e.Message)), "bad");
			} finally {
				lookAddOns.IsEnabled = true;
			}
		};
		checkAddOn.Click += (_, _) => {
			var d = new Microsoft.Win32.OpenFileDialog { Filter = FilterOf("Add-on file", "*.json"), Title = WindowWords.Word("The add-on file"), InitialDirectory = Pickers.Start() };
			if (d.ShowDialog(a_w) != true) {
				return;
			}
			try {
				var parent = Path.GetDirectoryName(d.FileName);
				var problems = AddOns.Problems(Files.ReadSharedText(d.FileName), AddOns.IsFolderInMod(Path.GetFileName(parent)) ? Path.GetDirectoryName(parent) : null);
				a_vm.Say(problems.Count == 0 ? WindowWords.Word("That add-on file is right.") : string.Join(" ", problems.Select(p => WindowWords.Reason(p).TrimEnd('.', '。', '?') + ".")), problems.Count == 0 ? "good" : "bad");
			} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
				a_vm.Say(WindowWords.Format("That file could not be read: {0}", WindowWords.Reason(e.Message)), "bad");
			}
		};
		stack.Children.Add(addOnNote);
		var addOnBar = new WrapPanel { Orientation = Orientation.Horizontal };
		addOnBar.Children.Add(lookAddOns);
		addOnBar.Children.Add(checkAddOn);
		stack.Children.Add(addOnBar);
		stack.Children.Add(addOnRows);

		// the program in Mod Organizer's Tools menu
		// (Mod Organizer's ini and its plugins folder are read off the window's thread, as the rest of Settings reads the disk: the
		// heading, its note and the button stand at once, and are filled in once the read is back)
		// (Vortex has no such menu)
		if (a_vm.Setup is { } menuSetup && !Vortex.Is(menuSetup.Mo2Exe) && Environment.ProcessPath is { } program) {
			Head("MO2 TOOLS MENU");
			var menuNote = new TextBlock { Style = (Style)a_w.FindResource("MutedText"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8),
				Text = WindowWords.Word("An entry in Mod Organizer's Tools menu that opens this program on the profile Mod Organizer shows. It is one small file in Mod Organizer's plugins folder.") };
			stack.Children.Add(menuNote);
			var addMenu = new Button { Content = "Add it to the Tools menu", Style = (Style)a_w.FindResource("Ghost"), HorizontalAlignment = HorizontalAlignment.Left, IsEnabled = false };
			stack.Children.Add(addMenu);
			Mo2Instance? menuMo2 = null;
			addMenu.Click += (_, _) => {
				if (menuMo2 == null) {
					return;
				}
				try {
					Mo2MenuEntry.Add(menuMo2, program);
					menuNote.Text = WindowWords.Word("Added. It shows the next time Mod Organizer starts.");
					addMenu.IsEnabled = false;
				} catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException) {
					a_vm.Say(WindowWords.Format("The entry could not be added: {0}", WindowWords.Reason(e.Message)), "bad");
				}
			};
			_ = Task.Run(() => {
				var there = Mo2Instance.Load(menuSetup.Mo2Exe, menuSetup.Mo2Instance);
				return (there, Mo2MenuEntry.IsCurrent(there, program));
			}).ContinueWith(t => {
				// (settings drawn again, or closed, meanwhile: this drawing's block is gone, and the newer one reads for itself)
				if (drawing != s_drawing) {
					return;
				}
				if (t.Exception?.InnerException is { } e) {
					// (only what a read of Mod Organizer's files can meet is said here; anything else is a fault of the program, as before)
					if (e is not (IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException)) {
						System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(e);
					}
					addMenu.Visibility = Visibility.Collapsed;
					a_vm.Say(WindowWords.Format("Mod Organizer could not be read: {0}", WindowWords.Reason(e.Message)), "warn");
					return;
				}
				var (there, current) = t.Result;
				menuMo2 = there;
				if (current) {
					menuNote.Text = WindowWords.Word("This program is in Mod Organizer's Tools menu. It opens here on the profile Mod Organizer shows.");
					addMenu.Visibility = Visibility.Collapsed;
				} else {
					addMenu.IsEnabled = true;
				}
			}, TaskScheduler.FromCurrentSynchronizationContext());
		}

		stack = stepPage;
		var pick = new ComboBox { ItemsSource = steps.Select(s => StepCatalog.Name(Setup.Str(s, "step") ?? "")).ToList(), Margin = new Thickness(0, 0, 0, 8) };
		System.Windows.Automation.AutomationProperties.SetName(pick, "Step to edit");
		s_pick = pick;
		s_steps = steps;
		var stepHost = new StackPanel();
		var stepApply = new List<Func<string?>>();
		pick.SelectionChanged += (_, _) => {
			// the step on screen keeps its fields until every value reads (a wrong one stays where it can be fixed)
			var wrong = stepApply.Select(f => f()).OfType<string>().ToList();
			if (wrong.Count > 0) {
				errors.Text = WindowWords.Word("Fix this step first:") + "\n" + string.Join("\n", wrong);
				pick.SelectedIndex = shown;
				return;
			}
			if (pick.SelectedIndex == shown) {
				return;
			}
			shown = pick.SelectedIndex;
			s_step = shown < 0 ? null : Setup.Str(steps[shown], "step");
			// a search in force is applied again once the new step's fields are built (else they stay hidden under the old filter)
			pick.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, () => {
				if (find.Text.Trim() is { Length: > 0 } q) {
					var hits = FilterAll(q);
					findHint.Text = FindHint(hits, q, steps, shown);
				}
			});
			stepHost.Children.Clear();
			stepApply.Clear();
			if (pick.SelectedIndex < 0) {
				return;
			}
			var o = steps[pick.SelectedIndex]["settings"] as JsonObject ?? (JsonObject)(steps[pick.SelectedIndex]["settings"] = new JsonObject());
			var aboutKey = Setup.Str(steps[pick.SelectedIndex], "step") ?? "";
			var aboutRow = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
			// help on every step - the tool's own page (its author's instructions), opened in the browser
			if (HelpPage(aboutKey) is { } help) {
				var page = new Button { Content = Setup.SaveSteps.Contains(aboutKey) ? "Help page" : "Mod Page", Style = (Style)a_w.FindResource("Ghost"), Margin = new Thickness(10, 0, 0, 0), ToolTip = help.Url,
					VerticalAlignment = VerticalAlignment.Top };
				System.Windows.Automation.AutomationProperties.SetHelpText(page, WindowWords.Word(help.What));
				page.Click += (_, _) => Opened(a_w, help.Url);
				DockPanel.SetDock(page, Dock.Right);
				aboutRow.Children.Add(page);
			}
			aboutRow.Children.Add(new TextBlock { Text = StepCatalog.Info(aboutKey).About, Style = (Style)a_w.FindResource("MutedText") });
			stepHost.Children.Add(aboutRow);
			foreach (var (key, val) in o.ToList()) {
				// (its command-line settings are on the Advanced page)
				if (CommandKeys.Contains(key)) {
					continue;
				}
				// (a key earlier versions offered and no longer read: left in the file, never shown)
				if (Retired.Contains(key)) {
					continue;
				}
				// An add-on's file and the mark of what was allowed are written where it is allowed (Tools > ADD-ONS): typed over
				// here, the step only stops at its next start. Its file is named, its mark is nothing to read
				var addOns = aboutKey.StartsWith(AddOns.KeyPrefix, StringComparison.Ordinal);
				if (addOns && key == "sha") {
					continue;
				}
				if (key.StartsWith('_') || (addOns && key == "file")) {
					stepHost.Children.Add(new TextBlock { Text = val?.ToString() ?? "", Style = (Style)a_w.FindResource("MutedText"), Margin = new Thickness(0, 0, 0, 8) });
					continue;
				}
				Field(stepHost, stepApply, Label(key, aboutKey), o, key, val?.GetValueKind() ?? JsonValueKind.String, a_step: aboutKey);
			}
			var stepKey = Setup.Str(steps[pick.SelectedIndex], "step") ?? "";
			// the tool's settings from its OWN window, kept for every run (never a copy of its window here).
			// Only while the setup picked in the main window is the one these settings were opened for: with another one picked,
			// the button would stand among this setup's steps and open - and learn for - the other setup's tool
			if (ToolSettings.CanLearn(new StepSettings(o)) && a_vm.Setup is { } setupNow && IsFor(setupNow)) {
				var name = ToolSettings.ToolName(stepKey, new StepSettings(o));
				var commandLineOnly = ToolSettings.IsFasterNgio(new StepSettings(o));
				var status = new TextBlock { TextWrapping = TextWrapping.Wrap, Style = (Style)a_w.FindResource("MutedText"), Margin = new Thickness(0, 4, 0, 6) };
				// read off the window's thread: the data folder may stand on a drive that answers slowly. The line is this view's own,
				// and what a tool being opened says there meanwhile stands
				async Task SayKept()
				{
					string says;
					try {
						says = await Task.Run(() => ToolSettings.Load(setupNow, stepKey)) is { } learned
							? WindowWords.F($"Settings kept {Times.Stamp(learned.At.ToLocalTime(), false)} ({learned.Files.Count} file(s)) - every run uses them.")
							: WindowWords.Word(commandLineOnly ? "No settings kept yet: a run gives FasterNGIO the step's command-line options only."
								: "No settings kept yet: the tool runs with the settings it last saved.");
					} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
						says = WindowWords.Word("The settings kept for this tool could not be read just now. Nothing was lost: open this page again.");
					}
					if (status.Text == "") {
						status.Text = says;
					}
				}
				_ = SayKept();
				var learn = new Button { Content = "Set up the tool (opens it)", Style = (Style)a_w.FindResource("Ghost"),
					HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 12) };
				// while a tool is being opened (or is open) to learn its settings, this button stops that wait instead. The wait
				// outlives this step's view - another step picked, Save, Undo - so every learn button stops the one that is going,
				// and none starts a second
				var learnText = learn.Content;
				void ShowLearn()
				{
					if (s_learning is { } going) {
						learn.Content = LearningHere(setupNow, stepKey) ? WindowWords.Word("Stop waiting") : WindowWords.F($"Stop waiting for {s_learningName}");
						learn.IsEnabled = !going.Stopping;
					} else {
						learn.Content = learnText;
						learn.IsEnabled = true;
					}
				}
				// the step whose tool is open: this view's line now says how it goes
				if (s_learning is { } still && LearningHere(setupNow, stepKey)) {
					s_learningSays = t => status.Text = t;
					status.Text = still.Opened ? WindowWords.F($"{name} is open - set it up, save and close it ...") : WindowWords.F($"waiting to open {name} ...");
				}
				s_showLearn = ShowLearn;
				ShowLearn();
				learn.Click += async (_, _) => {
					if (s_learning is { } o) {
						// (not open yet: stopped at once; open: only on the player's word - decided on the one state the opening sets)
						if (!o.Stopping && (o.StopIfNotOpen() || AskStopLearning(a_w))) {
							o.Stop();
							learn.IsEnabled = false;
						}
						return;
					}
					if (!Ask.Show(a_w, "Set up the tool", WindowWords.F($"{name} opens through Mod Organizer (an open Mod Organizer stays open when it can; otherwise it closes first). Set it up the way every run should use it, save, and close it - the settings are then kept with this setup. To change them later, do this again."),
					        "Open it", "Not now")) {
						return;
					}
					// (the tool opens through the setup's Mod Organizer: what the setup starts is asked about first)
					if (!a_vm.StartsFirst(setupNow)) {
						return;
					}
					using var now = new ToolOpen();
					s_learning = now;
					s_learningSetup = setupNow.File;
					s_learningStep = stepKey;
					s_learningName = name;
					s_learningSays = t => status.Text = t;
					s_showLearn?.Invoke();
					status.Text = WindowWords.F($"opening {name} ...");
					// (settings learned before this attempt stay in use when the window saves nothing - read now, not when the page was drawn)
					var hadLearned = false;
					ToolOpen.Result result;
					try {
						// (inside the cleanup's reach: a record another program holds open must not leave this button stuck)
						try {
							// (off the window's thread: an older set of learned settings moving into Configs waits for a move of the
							// data folder that another copy of the program may be making)
							hadLearned = await Task.Run(() => ToolSettings.Load(setupNow, stepKey)) != null;
						} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
							hadLearned = false;
						}
						using (a_w.Working(WindowWords.F($"{name} is open to set it up"))) {
							result = await now.Go(setupNow, stepKey,
								why => Ask.Show(a_w, WindowWords.F($"{name} cannot open yet"), $"{ToolsDialog.Capital(WindowWords.Reason(why))}.\n\n" +
								                     WindowWords.F($"{name} opens through Mod Organizer, and Mod Organizer is closed first - never while that is open. Close it and try again, or wait here: {name} opens by itself once it has ended, and the waiting can be stopped at any time."),
								                     "Wait for it", "Not now"),
								line => a_w.Dispatcher.BeginInvoke(() => {
									if (s_learning == now) {
										s_learningSays?.Invoke(now.Opened ? WindowWords.F($"{name} is open - set it up, save and close it ...") : line);
									}
								}));
						}
					} finally {
						s_learning = null;
					}
					var says = s_learningSays;
					s_learningSays = null;
					var outcome = (result.Learned is { } l
						? WindowWords.F($"Kept: {l.Files.Count} settings file(s) ({string.Join(", ", l.Files.Select(f => Path.GetFileName(f.Live)))}) - every run uses them.")
						: result.How == ToolOpen.Ending.Failed && result.Why is { } failedWhy && !failedWhy.Contains(ToolSettings.SavedNothing, StringComparison.Ordinal) ? WindowWords.Format("Not kept: {0}", WindowWords.Reason(failedWhy))
						: ToolsDialog.Capital(ToolsDialog.Outcome(name, result, commandLineOnly && !hadLearned))) + ToolsDialog.StillOn(now.StillOn);
					s_showLearn?.Invoke();
					// on the view that shows that step now, and on the main window's message line too (the settings window may be
					// on another step by now, or closed)
					says?.Invoke(outcome);
					a_vm.Say(WindowWords.F($"{name}: {outcome}"), result.Learned != null ? "" : "warn");
				};
				stepHost.Children.Add(status);
				stepHost.Children.Add(learn);
			}
			// LOD settings depend on the mods it is built from - their own pages say which
			if (LodGuide.Applies(stepKey)) {
				LodBlock(a_w, a_vm.Setup!, stepKey, stepHost);
			}
			foreach (var (key, kind, def) in Offered(stepKey, o).Where(k => !o.ContainsKey(k.Key) && !CommandKeys.Contains(k.Key)).ToList()) {
				Field(stepHost, stepApply, WindowWords.Format("{0} (default {1})", WindowWords.Word(Label(key, stepKey)), WindowWords.Word(def)), o, key, kind, def == "on", stepKey);
			}
			if (HasCommandLine(stepKey, o)) {
				stepHost.Children.Add(new TextBlock { Text = "This step's command-line settings are on the Advanced page.", Style = (Style)a_w.FindResource("MutedText"),
					TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) });
			}
			// drawn after Settings opened (another step picked): into the window's language like the rest of it
			WindowWords.Tree(stepHost);
		};
		stack.Children.Add(pick);
		stack.Children.Add(stepHost);
		// (the step looked at before the settings were drawn again; with none yet the one selected in the main window, else the
		// first one)
		foreach (var key in new[] { s_step, a_vm.SelectedStep?.Key }.OfType<string>().Where(_ => pick.SelectedIndex < 0)) {
			pick.SelectedIndex = steps.FindIndex(s => Setup.Str(s, "step") == key);
		}
		if (pick.SelectedIndex < 0 && steps.Count > 0) {
			pick.SelectedIndex = 0;
		}

		// ---- Advanced: what is rarely changed on every other page, then every setting that goes onto a command line, under the
		// page it belongs to
		stack = advancedPage;
		stack.Children.Add(new TextBlock { Text = "Settings most players never need to change. Their defaults suit most setups.",
			Style = (Style)a_w.FindResource("MutedText"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) });
		Head("SETUP");
		Field(stack, apply, "Scratch folder (emptied after a run)", work, "scratch");
		Field(stack, apply, "SKSE log folder (empty = My Games)", work, "skseLogs");
		Head("RUN");
		Field(stack, apply, "Check on a tool that sits idle for (minutes)", work, "idleMinutes", JsonValueKind.Number);
		// the LOD outputs that go off with the steps' own outputs (a new setup writes the tools' own guidance)
		Field(stack, apply, "LOD output mods switched off before the first step (one per line)", work, "lodOutputs", JsonValueKind.Array);
		Head("GAME STEPS");
		// off unless asked for - it changes the game's own saving switch in the run's game
		work["forceSave"] ??= false;
		Field(stack, apply, "Force the save when a mod blocks saving (the run's game only)", work, "forceSave", JsonValueKind.True);
		work["guidedReminderMin"] ??= 0;
		Field(stack, apply, "Reminder while a game step waits, every (minutes; 0 = off)", work, "guidedReminderMin", JsonValueKind.Number);
		// a pop-up of the game is closed at once, whatever it is - a setup may leave the ones the run
		// does not know to the player instead
		Choice(stack, apply, "A game pop-up the run does not know", work, InGame.UnknownBoxSetting,
			[("close", "close it at once (named in the log and the notes)"), ("stop", "leave it to the player (unanswered, the step stops)")]);
		work["boxWaitSeconds"] ??= 60;
		Field(stack, apply, "Wait for an answer to a game pop-up that is left to the player (seconds)", work, "boxWaitSeconds", JsonValueKind.Number);
		Field(stack, apply, "Allow writing into the game folder (only NGIO's grass cache needs it)", work, "gameFolderWrites", JsonValueKind.True);
		// a mod that puts a window of its own in front of a game start (GameMods.cs); it matters only with that mod ticked
		Choice(stack, apply, "Faster Archives' repack offer", work, FasterArchives.SettingName,
			[("ask", "wait for a choice in its window"), ("skip", "skip it during the run (it asks in a normal game)")]);
		Head("ADD-ONS");
		work[AddOns.NoAskSetting] ??= false;
		Field(stack, apply, "Do not ask before adding an add-on, or when its file changes", work, AddOns.NoAskSetting, JsonValueKind.True);
		Head("MO2 CHANGES");
		// a profile only tests use, or test mods, can be left out of what is told of Mod Organizer's changes (nothing is lost)
		var changes = work["changes"] as JsonObject ?? (JsonObject)(work["changes"] = new JsonObject());
		Field(stack, apply, "Hide these profiles (one per line)", changes, "hideProfiles", JsonValueKind.Array);
		Field(stack, apply, "Hide mods whose name starts with (one per line)", changes, "hideModsStartingWith", JsonValueKind.Array);
		// a player's AI app may drive this setup through the program's MCP connection (Mcp.cs) - only once it is allowed here
		Head("AI ASSISTANT");
		stack.Children.Add(new TextBlock { Text = "An AI app that supports MCP can check this setup, dry-run it, start a run and stop it - only when it is allowed here.",
			Style = (Style)a_w.FindResource("MutedText"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) });
		work[Mcp.Setting] ??= false;
		Field(stack, apply, "Let an AI assistant use this setup", work, Mcp.Setting, JsonValueKind.True);
		var aiNote = new TextBlock { Style = (Style)a_w.FindResource("MutedText"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) };
		var aiCopy = new Button { Content = "Copy the AI app's settings", Style = (Style)a_w.FindResource("Ghost"), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 4, 0, 0) };
		aiCopy.Click += (_, _) => {
			try {
				Clipboard.SetText(Mcp.ClientConfig(AppPaths.StartedBy));
				aiNote.Text = WindowWords.Word("Copied: paste it into the AI app's MCP settings, then start the app again.");
			} catch (System.Runtime.InteropServices.ExternalException e) {
				a_vm.Say(WindowWords.Format("The settings could not be copied: {0}", WindowWords.Reason(e.Message)), "bad");
			}
		};
		stack.Children.Add(aiCopy);
		stack.Children.Add(aiNote);
		Head("COMMAND LINE");
		stack.Children.Add(new TextBlock { Text = "Every setting below goes onto a command line: the commands run before and after a run, and the options each tool is started with.",
			Style = (Style)a_w.FindResource("MutedText"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) });
		Field(stack, apply, "Commands before a run (one per line; each must succeed)", work, "beforeRun", JsonValueKind.Array);
		Field(stack, apply, "Commands after a run (one per line)", work, "afterRun", JsonValueKind.Array);
		foreach (var step in steps) {
			var key = Setup.Str(step, "step") ?? "";
			var o = step["settings"] as JsonObject ?? new JsonObject();
			if (!HasCommandLine(key, o)) {
				continue;
			}
			// (a step with no settings gets an empty set here, as the Steps page gives it when the step is picked)
			if (step["settings"] is not JsonObject) {
				step["settings"] = o;
			}
			Head(WindowWords.Format("STEPS > {0}", WindowWords.Word(StepCatalog.Name(key)).ToUpperInvariant()));
			foreach (var k in CommandKeys.Where(o.ContainsKey)) {
				Field(stack, apply, Label(k, key), o, k, o[k]?.GetValueKind() ?? JsonValueKind.String, a_step: key);
			}
			foreach (var (k, kind, def) in Offered(key, o).Where(x => CommandKeys.Contains(x.Key) && !o.ContainsKey(x.Key)).ToList()) {
				Field(stack, apply, WindowWords.Format("{0} (default {1})", WindowWords.Word(Label(k, key)), WindowWords.Word(def)), o, k, kind, def == "on", key);
			}
		}

		// (the space sits right of and under each, so a row that wraps starts flush left)
		var gap = new Thickness(0, 0, 10, 8);
		var save = new Button { Content = "_Save", Style = (Style)a_w.FindResource("Primary"), Margin = gap };
		var undo = new Button { Content = "_Undo changes", Style = (Style)a_w.FindResource("Ghost"), Margin = gap };
		var folders = new Button { Content = "Open the data folder", Style = (Style)a_w.FindResource("Ghost"), Margin = gap };
		var pressed = false;
		save.Click += async (_, _) => {
			if (NotThisSetup(openedFor, openedName, a_vm.Setup) is { } another) {
				errors.Text = another;
				return;
			}
			// (one press at a time: a second one while the runs are read waits for none and starts nothing)
			if (pressed) {
				return;
			}
			pressed = true;
			string? inUse;
			try {
				inUse = await a_vm.InUseNow(WindowWords.Word("Not saved"));
			} finally {
				pressed = false;
			}
			// these settings were drawn again (Undo, another page of the same setup) while the runs were read: this press belonged to
			// the settings that are gone, and what they held is not saved
			if (drawing != s_drawing) {
				return;
			}
			if (inUse != null) {
				errors.Text = inUse == MainViewModel.InUseText(WindowWords.Word("Not saved"))
					? WindowWords.Word("Not saved: a run is using this setup right now - save when it is done (what was typed stays here).") : inUse;
				return;
			}
			// (another setup picked while the runs were read)
			if (NotThisSetup(openedFor, openedName, a_vm.Setup) is { } picked) {
				errors.Text = picked;
				return;
			}
			if (a_vm.Saving) {
				errors.Text = WindowWords.Word("Not saved yet: the change before this one is still being saved - press Save again in a moment (what was typed stays here).");
				return;
			}
			var problems = apply.Concat(stepApply).Select(f => f()).OfType<string>().ToList();
			if (problems.Count > 0) {
				errors.Text = WindowWords.Format("Not saved: {0}", "\n" + string.Join("\n", problems));
				return;
			}
			var trial = Setup.FromJson(Setup.MergeEdits(opened, work, a_vm.Setup!.Root), a_vm.Setup!.File);
			var p = trial.Problems();
			if (p.Count > 0) {
				errors.Text = WindowWords.Format("Not saved: {0}", string.Join("; ", p.Select(WindowWords.Reason)));
				return;
			}
			// the player reads what the save writes over before it does
			var changed = ChangedNames();
			if (changed.Count > 0 && !Ask.Show(a_w, "Save these settings?",
				WindowWords.Word("These settings change:") + "\n" + string.Join("\n", changed.Select(n => "- " + n)) + "\n\n" +
				WindowWords.F($"They replace what the setup {openedName} holds now."), "Save", "Keep editing")) {
				return;
			}
			// (what the setup started before this change, allowed or not: a change made here to a setup whose programs and
			// commands were the player's own leaves them the player's own - one never looked at stays to be asked about)
			var known = MainViewModel.StartsKnown(a_vm.Setup);
			var merged = Setup.MergeEdits(opened, work, a_vm.Setup.Root);
			foreach (var k in a_vm.Setup.Root.Select(x => x.Key).ToList()) {
				a_vm.Setup.Root.Remove(k);
			}
			foreach (var k in merged.Select(x => x.Key).ToList()) {
				a_vm.Setup.Root[k] = merged[k]?.DeepClone();
			}
			// Written away from the window's thread. Until it is done the button waits (a second press cannot start a second
			// save) and nothing in the settings can be changed: a field changed after its text was taken would be gone when
			// the settings are drawn again below - unsaved, and never asked about. After a save that failed everything is
			// free again, with what was typed, for another try. Undo waits too: it draws the settings again from the setup
			// in memory, which holds what is being saved, not what is in the file. (A button that is switched off loses the
			// keyboard: Save gets it back, so a second try needs no mouse.)
			var byKeyboard = save.IsKeyboardFocused;
			save.IsEnabled = false;
			undo.IsEnabled = false;
			host.IsEnabled = false;
			bool saved;
			try {
				saved = await a_vm.SaveSetup();
			} finally {
				save.IsEnabled = HasChanges;
				undo.IsEnabled = HasChanges;
				host.IsEnabled = true;
				if (byKeyboard) {
					save.Focus();
				}
			}
			if (saved && known) {
				MainViewModel.AllowStarts(trial);
			}
			// The settings window was closed while this was being written - or closed and opened again, for this setup or another:
			// what is on screen now is not the drawing this save was started from. It is left exactly as it is (drawn again from
			// here, edits made in the new one would be gone without a question, and a window the player has closed come back). The
			// main window's list still follows what was saved
			if (drawing != s_drawing) {
				if (NotThisSetup(openedFor, openedName, a_vm.Setup) == null) {
					a_vm.LoadSteps();
				}
				// The save failed, and settings opened again for this setup while it was being written were drawn from the setup
				// in memory - which held what was being saved, not what is in its file. They keep those values (nothing typed
				// is lost), marked as not saved - closing them asks first - and say why in the settings themselves
				if (!saved && MainViewModel.StillShown(openedFor, s_openedFor) && s_errors is { } now) {
					Changed();
					now.Text = WindowWords.Format("{0} - what these settings show is not in the setup's file yet: press Save again.", a_vm.Message);
				}
				return;
			}
			// another setup was picked while this one was being written: its file holds what was saved (or not), and the
			// setup shown now is neither read again nor are these settings drawn again over it
			if (NotThisSetup(openedFor, openedName, a_vm.Setup) != null) {
				errors.Text = saved ? "" : a_vm.Message;
				return;
			}
			if (!saved) {
				// memory back to what is on disk; Settings keeps what was typed for another try
				a_vm.LoadSteps();
				errors.Text = a_vm.Message;
				return;
			}
			a_vm.LoadSteps();
			errors.Text = "";
			s_back = (find.Text, scroller.VerticalOffset);
			a_w.ShowPanel("settings", true);
		};
		undo.Click += (_, _) => {
			s_back = (find.Text, scroller.VerticalOffset);
			a_w.ShowPanel("settings", true);
		};
		folders.Click += (_, _) => {
			if (MainViewModel.OpenFolder(AppPaths.Data) is { } why) {
				a_w.Say(WindowWords.Format("The folder did not open: {0}", WindowWords.Reason(why)));
			}
		};
		// a clean removal of everything the program keeps (to the Recycle Bin, never erased)
		var remove = new Button { Content = "Remove program data ...", Style = (Style)a_w.FindResource("Danger"), Margin = gap,
			ToolTip = "Moves Tool Runner's data and run backups to the Recycle Bin. The mods the tools created stay in Mod Organizer." };
		remove.Click += async (_, _) => {
			remove.IsEnabled = false;
			try {
				await RemoveData(a_w, errors);
			} finally {
				remove.IsEnabled = true;
			}
		};
		// (each with its room to the right and below: in a language whose words are longer they stand in two rows)
		var bar = new WrapPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) };
		undo.Margin = folders.Margin = new Thickness(0, 0, 10, 6);
		save.Margin = undo.Margin;
		bar.Children.Add(save);
		bar.Children.Add(undo);
		bar.Children.Add(folders);
		// the data kept in Windows' own app-data folder, so a new version unzipped anywhere keeps the run history
		if (!AppPaths.InAppData) {
			var keep = new Button { Content = "Keep data through updates ...", Style = (Style)a_w.FindResource("Ghost"), Margin = gap,
				ToolTip = "Moves Tool Runner's data (setups, run history, learned settings) into Windows' app-data folder, where every new version finds it" };
			keep.Click += async (_, _) => {
				keep.IsEnabled = false;
				try {
					await MoveDataToAppData(a_w, a_vm, errors);
				} finally {
					keep.IsEnabled = true;
				}
			};
			bar.Children.Add(keep);
		} else if (!AppPaths.AppDataChosen) {
			// the data is there already (this copy could not write beside itself): only a new copy elsewhere would not find it yet
			var keep = new Button { Content = "Keep data through updates", Style = (Style)a_w.FindResource("Ghost"), Margin = gap,
				ToolTip = "Every copy of Tool Runner on this PC uses this data folder from now on, also a new version unzipped into another folder" };
			keep.Click += async (_, _) => {
				keep.IsEnabled = false;
				try {
					await Task.Run(() => DataFolder.Choose(AppPaths.Data));
					bar.Children.Remove(keep);
					a_w.Say("Every copy of Tool Runner on this PC uses this data folder from now on.");
				} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
					errors.Text = WindowWords.Format("Not kept: {0}", WindowWords.Reason(e.Message));
				} finally {
					keep.IsEnabled = true;
				}
			};
			bar.Children.Add(keep);
		}
		bar.Children.Add(remove);
		var where = new TextBlock { Text = WindowWords.Format("Data folder (setups, runs, backups): {0}", AppPaths.Data), Style = (Style)a_w.FindResource("MutedText"),
			TextWrapping = TextWrapping.Wrap }.Live(TextBlock.FontFamilyProperty, "PlainFont");
		var dock = new DockPanel();
		DockPanel.SetDock(where, Dock.Bottom);
		DockPanel.SetDock(bar, Dock.Bottom);
		dock.Children.Add(where);
		DockPanel.SetDock(errors, Dock.Bottom);
		dock.Children.Add(bar);
		dock.Children.Add(errors);
		DockPanel.SetDock(top, Dock.Top);
		dock.Children.Add(top);
		foreach (var (_, p) in pages) {
			host.Children.Add(p);
		}
		ShowPages("");
		// (drawn again by its own Save or Undo: where the player was, and with what was searched for)
		if (s_back is var (sought, down)) {
			s_back = null;
			find.Text = sought;
			// (after the search has gone over the step's fields too)
			scroller.Loaded += (_, _) => scroller.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, () => scroller.ScrollToVerticalOffset(down));
		}
		// History and Themes open from here (they are not on the main window): beside the search, so the list of pages has the
		// whole left column and every page shows without scrolling
		foreach (var (text, panel, keys) in new[] { ("History", "history", "Ctrl+H"), ("Themes", "themes", "Ctrl+T") }) {
			var open = new Button { Content = text, Style = (Style)a_w.FindResource("Ghost"), MinWidth = 96, Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Top,
				ToolTip = WindowWords.Word(panel == "history" ? "Past runs and their logs" : "The window's look and text size") + " (" + keys + ")" };
			open.Click += (_, _) => a_w.ShowPanel(panel);
			Grid.SetColumn(open, top.ColumnDefinitions.Count);
			top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
			top.Children.Add(open);
		}
		// (as wide as its longest page name needs, in any language and text size)
		ScrollViewer.SetHorizontalScrollBarVisibility(cats, ScrollBarVisibility.Disabled);
		// (all of them measured, not only those in sight: a longer one further down would be cut off once it is scrolled to)
		VirtualizingPanel.SetIsVirtualizing(cats, false);
		cats.Margin = new Thickness(0, 4, 16, 0);
		// rows a little lower than the theme's, so all ten pages show without scrolling in the smallest window
		var catRow = new Style(typeof(ListBoxItem), Application.Current?.TryFindResource(typeof(ListBoxItem)) as Style);
		catRow.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(12, 5, 12, 5)));
		catRow.Setters.Add(new Setter(FrameworkElement.MinHeightProperty, 32.0));
		catRow.Setters.Add(new Setter(FrameworkElement.MarginProperty, new Thickness(0, 1, 0, 1)));
		cats.ItemContainerStyle = catRow;
		DockPanel.SetDock(cats, Dock.Left);
		dock.Children.Add(cats);
		dock.Children.Add(scroller);
		A11y.TabOrder(dock, top, cats, scroller, bar);
		// Save and Undo changes stay greyed until something is changed (nothing the drawing itself set counts)
		HasChanges = false;
		save.IsEnabled = false;
		undo.IsEnabled = false;
		s_showChanged = () => {
			save.IsEnabled = true;
			undo.IsEnabled = true;
		};
		return dock;
	}

	const string HeadTag = "head";

	// the settings that go onto a command line (a tool's options): shown on the Advanced page, under their step
	static readonly string[] CommandKeys = ["args", "extra_args", "fasterngio_args", "skse_dll"];

	// a step's keys that earlier versions offered and this one no longer reads (an old setup that holds one still loads)
	static readonly string[] Retired = ["nexus_id"];

	// a step with a command-line setting it holds or offers
	static bool HasCommandLine(string a_step, JsonObject a_settings) =>
		CommandKeys.Any(a_settings.ContainsKey) || Offered(a_step, a_settings).Any(k => CommandKeys.Contains(k.Key));
	static TextBox? s_find;
	// the page last looked at (kept while the program runs, so Save and Undo come back to it)
	static int s_page;
	// the step last looked at while the window is open, and what a drawing made by Save or Undo goes back to: the word searched for and how far down
	static string? s_step;
	static (string Find, double Down)? s_back;

	static ListBox? s_cats;
	static List<string> s_catNames = [];

	// the line of the drawing on screen that says why its settings were not saved (a save of an earlier drawing that ends
	// late writes its failure there)
	static TextBlock? s_errors;

	// A tool opened to learn its settings, while the wait for it goes (one at a time): it outlives the step view that started it
	// and the settings window, so it can always be stopped. s_learningSays: the line of the view that shows that step of that
	// setup now; s_showLearn: the learn button of the view drawn last
	static ToolOpen? s_learning;
	static string s_learningSetup = "";
	static string s_learningStep = "";
	static string s_learningName = "";
	static Action<string>? s_learningSays;
	static Action? s_showLearn;

	// the tool being learned is this setup's own step (another setup's step of the same tool learns into that setup only)
	static bool LearningHere(Setup a_setup, string a_step) =>
		s_learningStep == a_step && string.Equals(s_learningSetup, a_setup.File, StringComparison.OrdinalIgnoreCase);

	static bool AskStopLearning(Window a_over) =>
		Ask.Show(a_over, WindowWords.F($"Stop waiting for {s_learningName}?"), WindowWords.F($"{s_learningName} is open. Its settings are kept once they are saved there and it is closed.") + "\n\n" +
			WindowWords.F($"Once the waiting is stopped, {s_learningName} stays open, but nothing it saves is kept with this setup."), "Stop waiting", "Keep waiting");

	// The settings window is about to close: a wait for a tool opened from it would go on with nothing left to stop it, and keep
	// the main window from closing. One still waiting for its window is stopped (nothing is lost); one whose tool is open is
	// stopped only on the player's word - true when the window may close
	public static bool LeaveLearning(Window a_over)
	{
		if (s_learning is not { } o || o.Stopping) {
			return true;
		}
		if (o.StopIfNotOpen()) {
			return true;
		}
		if (!AskStopLearning(a_over)) {
			return false;
		}
		o.Stop();
		return true;
	}

	// the settings window closed: nothing typed is left to ask about
	public static void Closed()
	{
		s_showLearn = null;
		s_learningSays = null;
		++s_drawing;
		HasChanges = false;
		s_openedFor = null;
		s_shown.Clear();
		s_typedIn.Clear();
		s_showChanged = null;
		s_find = null;
		s_cats = null;
		s_errors = null;
		s_pick = null;
		s_steps = null;
		s_step = null;
	}

	// the drawing's step picker on the Steps page and the steps it lists
	static ComboBox? s_pick;
	static List<JsonObject>? s_steps;

	// The Steps page with a_key's settings open (a step double-clicked in the main window). False when this
	// drawing has no such step, or the step open now has a value that does not read (it stays, to be fixed first)
	public static bool ShowStep(string a_key)
	{
		if (s_cats is not { } cats || s_pick is not { } pick || s_steps is not { } steps) {
			return false;
		}
		var i = steps.FindIndex(s => Setup.Str(s, "step") == a_key);
		if (i < 0) {
			return false;
		}
		// a search left in the box would keep hiding the step's fields: the category's own change clears it, but Steps may be
		// the page already
		if (s_find is { } f && f.Text != "") {
			f.Text = "";
		}
		if (s_catNames.IndexOf("Steps") is var page and >= 0) {
			cats.SelectedIndex = page;
		}
		pick.SelectedIndex = i;
		return pick.SelectedIndex == i;
	}

	// the search box with a_q in it (the command box's "find a setting")
	public static void Find(string a_q)
	{
		if (s_find is { } f) {
			f.Text = a_q;
			f.Focus();
			f.CaretIndex = f.Text.Length;
		}
	}

	// the off-screen pictures only: the open settings turned to page a_page; its name, or null when there is no such page
	public static string? ShowPage(int a_page)
	{
		if (s_cats is not { } cats || a_page < 0 || a_page >= cats.Items.Count) {
			return null;
		}
		cats.SelectedIndex = a_page;
		return a_page < s_catNames.Count ? s_catNames[a_page] : cats.Items[a_page] as string;
	}

	// the search's line under its box: how many settings on screen hold the word, and the other steps whose settings hold it (a
	// step's own settings are on screen only while it is open on the Steps page)
	static string FindHint(int a_hits, string a_q, IReadOnlyList<JsonObject> a_steps, int a_open)
	{
		// (set after the window opened, so put into the window's language here - the walk that translates a window is past)
		if (a_q == "") {
			return WindowWords.Word("Find a setting - type a word (Ctrl+F)");
		}
		var others = StepsWith(a_steps, a_q, a_open);
		var commands = StepsWith(a_steps, a_q, -1, true);
		return (a_hits == 0 ? WindowWords.Word("No setting here has that word.") : WindowWords.Format("{0} setting(s) found.", a_hits)) +
			(others.Count == 0 ? "" : " " + WindowWords.Format("Also in the settings of: {0} (pick it on the Steps page).", string.Join(", ", others))) +
			(commands.Count == 0 ? "" : " " + WindowWords.Format("In the command-line settings of: {0} (the Advanced page).", string.Join(", ", commands)));
	}

	// the steps (all but a_skip) whose settings hold a_q - in a setting's name, its label (in English and as the step editor
	// shows it, in the window's language) or its value. a_commandLine: their command-line settings instead, by name or value (the
	// Advanced page shows every step's, and its search finds them by their labels only)
	public static List<string> StepsWith(IReadOnlyList<JsonObject> a_steps, string a_q, int a_skip, bool a_commandLine = false)
	{
		// (both sides without the joiners that keep a Korean word on one line: the query may be a label of the window itself)
		var q = WindowWords.Plain(a_q);
		bool Has(string? a_t) => WindowWords.Plain(a_t ?? "").Contains(q, StringComparison.OrdinalIgnoreCase);
		// a setting's label as the window shows it: its English words, and the words of the language in use
		bool Named(string a_key, string a_step) => Label(a_key, a_step) is var label && (Has(label) || Has(WindowWords.Word(label)));
		bool Holds(JsonNode? a_v) => a_v switch {
			JsonValue v => v.TryGetValue<string>(out var s) && Has(s),
			JsonArray a => a.Any(Holds),
			_ => false,
		};
		if (a_q.Trim() == "") {
			return [];
		}
		// (a step's command-line settings are rows of the Advanced page, not of the Steps page: they never send the player
		// to the Steps page, and are named on their own with a_commandLine)
		return a_steps.Select((s, i) => (s, i)).Where(x => (a_commandLine || x.i != a_skip) && x.s["settings"] is JsonObject o &&
				o.Any(p => a_commandLine
					? CommandKeys.Contains(p.Key) && (Has(p.Key) || Holds(p.Value))
					: !CommandKeys.Contains(p.Key) && (Has(p.Key) || Named(p.Key, Setup.Str(x.s, "step") ?? "") || Holds(p.Value))))
			.Select(x => StepCatalog.Name(Setup.Str(x.s, "step") ?? "")).Distinct(StringComparer.Ordinal).ToList();
	}

	// the window's Ctrl+F while Settings is open
	public static void FocusFind()
	{
		if (s_find is { IsVisible: true } f) {
			f.Focus();
			f.SelectAll();
		}
	}

	// every row whose words hold the query stays, the others fold away; a section's heading stays while it has a row left (or
	// matches itself, then its whole section stays). Returns how many rows are shown
	static int Filter(Panel a_stack, string a_q)
	{
		// (both sides without the joiners that keep a Korean word on one line: the query may be a label of the window itself,
		// as the off-screen pictures hand the AI section's heading over)
		a_q = WindowWords.Plain(a_q);
		bool Match(string? a_t) => WindowWords.Plain(a_t ?? "").Contains(a_q, StringComparison.OrdinalIgnoreCase);
		var shown = 0;
		TextBlock? head = null;
		var headHit = false;
		var rowsSince = 0;
		void CloseSection()
		{
			if (head != null) {
				head.Visibility = a_q == "" || headHit || rowsSince > 0 ? Visibility.Visible : Visibility.Collapsed;
			}
		}
		foreach (var e in a_stack.Children.OfType<FrameworkElement>()) {
			if (e is TextBlock { Tag: HeadTag } h) {
				CloseSection();
				head = h;
				headHit = a_q != "" && Match(h.Text);
				rowsSince = 0;
				continue;
			}
			var hit = a_q == "" || headHit || Words(e).Any(Match);
			e.Visibility = hit ? Visibility.Visible : Visibility.Collapsed;
			if (hit) {
				++rowsSince;
				++shown;
			}
		}
		CloseSection();
		return shown;
	}

	// the words a row shows: its labels, notes, button texts, a list's items, its tip
	static IEnumerable<string> Words(DependencyObject a_e)
	{
		if (a_e is FrameworkElement { ToolTip: string tip }) {
			yield return tip;
		}
		switch (a_e) {
		case TextBlock t:
			yield return t.Text;
			break;
		case ContentControl { Content: string c }:
			yield return c;
			break;
		// a tick box whose words are a wrapping text block of its own
		case ContentControl { Content: DependencyObject inner }:
			foreach (var w in Words(inner)) {
				yield return w;
			}
			break;
		case ItemsControl items:
			foreach (var i in items.Items.OfType<object>()) {
				// (an item that is a control says its class before its words: only its words are a row's words)
				yield return i is ContentControl { Content: string said } ? said : i.ToString() ?? "";
			}
			break;
		}
		if (a_e is Panel p) {
			foreach (var c in p.Children.OfType<DependencyObject>()) {
				foreach (var w in Words(c)) {
					yield return w;
				}
			}
		}
	}

	// the program's data into Windows' app-data folder (DataFolder.MoveTo), with the run lock held and no setup written meanwhile;
	// the program closes after, and starts again on the new folder
	static async Task MoveDataToAppData(MainWindow a_w, MainViewModel a_vm, TextBlock a_errors)
	{
		// (a Settings drawn again while the data moves has a button of its own: one move at a time, refused before anything changes)
		if (a_vm.MovingData) {
			a_errors.Text = WindowWords.Format("Not moved: {0}", WindowWords.Word("the program's data is already being moved"));
			return;
		}
		if (HasChanges && !Ask.Show(a_w, "Settings not saved", "Settings were changed and not saved. Go on without saving them?", "Go on", "Keep editing")) {
			return;
		}
		var to = AppPaths.AppDataFolder;
		if (!Ask.Show(a_w, "Keep data through updates", WindowWords.F($"Tool Runner's data (the setups, the run history, the settings learned from the tools) moves from\n{AppPaths.Data}\nto\n{to}") + "\n\n" +
			    WindowWords.Word("Every copy of Tool Runner on this PC then uses it, also a new version unzipped into another folder. Run backups kept outside that folder stay where they are; backups kept inside it move with the data.") + "\n\n" +
			    WindowWords.Word("Tool Runner closes when the move is done; start it again."), "Move the data", "Not now")) {
			return;
		}
		using var hand = a_w.Working(WindowWords.Word("the program's data is being moved"));
		// from here no setup is written, copied or started (MovingData); a change already on its way into its file lands first
		a_vm.MovingData = true;
		string? leftOver;
		try {
			// (a setup copy or rename under way finishes first: it reads and writes in the folder being moved)
			while (!MainViewModel.PendingSetupSave.IsCompleted || a_vm.Saving || a_vm.CopyingSetup || a_vm.Renaming || a_vm.SharingSetup) {
				try {
					await MainViewModel.PendingSetupSave.ConfigureAwait(true);
				} catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException) {
				}
				await Task.Delay(50).ConfigureAwait(true);
			}
			// (Windows refuses to move or remove a folder while a folder inside it is watched: the window's watch of the runs
			// folder lets go first, and comes back if the move is refused)
			a_w.WatchRuns(false);
			leftOver = await Task.Run(() => {
				using var hold = Runner.HoldSoon(AppPaths.Data) ?? throw new InvalidOperationException(WindowWords.Word("a run is going - move the data when it has ended"));
				// (a setup save of any copy of the program waits for the move, and finds the data moved when it goes on)
				using var writes = DataFolder.HoldWrites();
				string? left = null;
				// what the window keeps goes along (its sizes and flags), and what it writes from here on goes to the new place
				UiState.MoveWith(() => left = DataFolder.MoveTo(AppPaths.Data, to), to);
				return left;
			});
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException) {
			a_vm.MovingData = false;
			a_w.WatchRuns(true);
			a_errors.Text = WindowWords.Format("Not moved: {0}", WindowWords.Reason(e.Message));
			return;
		}
		// moved: the program runs on the new folder from its next start, so nothing is written here again before it closes
		HasChanges = false;
		Ask.Tell(a_w, "Moved", WindowWords.F($"The data is now in {to}.") + (leftOver == null ? "" : $"\n\n{WindowWords.Reason(leftOver)}") + " " + WindowWords.Word("Tool Runner closes now; start it again."), "Close");
		Application.Current.Shutdown();
	}

	// everything the program keeps to the Recycle Bin, after a plain list of what goes and what stays; the window closes after,
	// since the folder it writes into is gone. Refused while a run goes or one still needs its profile put back.
	// the slow parts (listing every backup folder, recycling) run off the window's thread; the button stays off meanwhile
	static async Task RemoveData(MainWindow a_w, TextBlock a_errors)
	{
		if (HasChanges && !Ask.Show(a_w, "Settings not saved", "Settings were changed and not saved. Go on without saving them?", "Go on", "Keep editing")) {
			return;
		}
		var keepSetups = Ask.Show(a_w, "Keep the setups?", WindowWords.Word("The setups (which steps run, in which order, with which settings) can stay, so a new copy of the program picks them up again. Everything else the program keeps goes."), "Keep the setups", "Remove them too");
		DataRemoval.Plan plan;
		try {
			plan = await Task.Run(() => DataRemoval.Make(AppPaths.Data, keepSetups));
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) {
			a_errors.Text = WindowWords.Format("Not removed: {0}", WindowWords.Format("what the program keeps could not be listed ({0})", WindowWords.Reason(e.Message)));
			return;
		}
		if (plan.Refused != null) {
			a_errors.Text = WindowWords.Format("Not removed: {0}", WindowWords.Reason(plan.Refused));
			return;
		}
		var lines = plan.Remove.Select(p => "• " + p).ToList();
		var text = WindowWords.Word("These go to the Recycle Bin (they can be brought back from there):") + "\n" + string.Join("\n", lines) +
			(plan.Kept.Count > 0 ? "\n\n" + WindowWords.Word("These stay:") + "\n" + string.Join("\n", plan.Kept.Select(p => "• " + p)) : "") +
			"\n\n" + WindowWords.Word("The mods the tools made (the outputs) stay in Mod Organizer - they are part of the load order and can be removed there.") +
			"\n\n" + WindowWords.Word("After this no run can be undone. To get the old outputs back, undo the runs first (History).") +
			"\n\n" + WindowWords.Word("The window closes afterwards. The program file itself stays where it is and can be deleted by hand.");
		if (!Ask.Show(a_w, "Remove the program's data", text, "Send them to the Recycle Bin", "Keep everything")) {
			return;
		}
		List<string> failed = [];
		using var hand = a_w.Working(WindowWords.Word("the program's data is being removed"));
		// the window's own watch on the runs folder is let go first: with it, Windows refuses to move the data folder
		a_w.WatchRuns(false);
		try {
			// (with no write of the window's own in between, and none after all of it went: UiState.RemoveWith)
			await Task.Run(() => UiState.RemoveWith(() => {
				failed = DataRemoval.Carry(plan);
				return failed.Count == 0;
			}));
		} catch (InvalidOperationException e) {
			a_w.WatchRuns(true);
			a_errors.Text = WindowWords.Format("Not removed: {0}", WindowWords.Reason(e.Message));
			return;
		}
		if (failed.Count > 0) {
			a_w.WatchRuns(true);
			a_errors.Text = WindowWords.Word("Some of it could not go to the Recycle Bin:") + "\n" + string.Join("\n", failed.Select(WindowWords.Reason));
			return;
		}
		HasChanges = false;
		Ask.Tell(a_w, "Removed", "The program's data is in the Recycle Bin. The window closes now.", "Close");
		Application.Current.Shutdown();
	}

	static readonly JsonSerializerOptions Pretty = JsonWrite.IndentedLetters;

	// "1,500" and "1.500" are fifteen hundred to some and one and a half to others: neither is guessed (read as one and a half,
	// a wait of 1,500 seconds was one of a second and a half)
	public static bool Grouped(string a_text) => System.Text.RegularExpressions.Regex.IsMatch(a_text.Trim(), @"^[1-9]\d{0,2}([.,]\d{3})+$");

	// one setting: its editor by its kind; the returned function writes it back (or says what is wrong)
	// a_onUnlessSet: a switch the setup does not hold yet shows on (its default), so saving the page keeps it what it was
	static FrameworkElement Field(Panel a_host, List<Func<string?>> a_apply, string a_label, JsonObject a_obj, string a_key, JsonValueKind a_kind = JsonValueKind.String, bool a_onUnlessSet = false,
		string? a_step = null)
	{
		var row = new Grid { Margin = new Thickness(0, 0, 0, 10) };
		row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(230) });
		row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
		var label = new TextBlock { Text = a_label, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) }
			.Live(TextBlock.ForegroundProperty, "Accent");
		row.Children.Add(label);
		FrameworkElement edit;
		var cur = a_obj[a_key];
		var kind = cur?.GetValueKind() ?? a_kind;
		// A setting with a default of the step's own that is emptied leaves the setup: kept as an empty one it does the same in a
		// run, and its line no longer says what the default is. (One that stood there empty stays as it stands)
		bool Emptied(TextBox a_box) => a_box.Text.Trim() == "" && (cur == null || (a_step != null && cur.ToString() is not ("" or "[]") && Offered(a_step, a_obj).Any(k => k.Key == a_key)));
		// (a switch not in the setup yet is written as it shows, so what it showed is what it held)
		var shownAs = Shown(a_obj, a_key, kind is JsonValueKind.True or JsonValueKind.False ? JsonValue.Create(cur?.GetValue<bool>() ?? a_onUnlessSet) : cur, a_label, a_step,
			kind is not (JsonValueKind.True or JsonValueKind.False) && !(a_step != null && OneOf.ContainsKey(a_key)));
		if (kind is JsonValueKind.True or JsonValueKind.False) {
			// a switch's words take the row's width and the switch sits at its right edge, level with the other rows' boxes
			var box = new CheckBox { IsChecked = cur?.GetValue<bool>() ?? a_onUnlessSet, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right };
			row.ColumnDefinitions[0].Width = new GridLength(1, GridUnitType.Star);
			row.ColumnDefinitions[1].Width = GridLength.Auto;
			box.OnSwitch(Changed);
			a_apply.Add(() => {
				a_obj[a_key] = box.IsChecked == true;
				return null;
			});
			edit = box;
		} else if (kind == JsonValueKind.Number) {
			// (one line high whatever the label's height: a label of three lines drew its box three lines high)
			var was = cur?.ToString() ?? "";
			var t = new TextBox { Text = was, VerticalAlignment = VerticalAlignment.Center }.Live(Control.FontFamilyProperty, "PlainFont");
			a_apply.Add(() => {
				if (t.Text.Trim() == "") {
					a_obj.Remove(a_key);
					return null;
				}
				if (t.Text != was && Grouped(t.Text)) {
					return WindowWords.Format("{0}: needs a number, 0 or more", WindowWords.Word(a_label)) + " (1500, 1.5)";
				}
				if (!double.TryParse(t.Text.Trim().Replace(',', '.'), System.Globalization.NumberStyles.Float, InvariantCulture, out var d) || !(d >= 0)) {
					return WindowWords.Format("{0}: needs a number, 0 or more", WindowWords.Word(a_label));
				}
				// (a whole number is kept as one: past what one holds, the number kept would not be the number typed)
				if (d > 2_000_000_000) {
					return WindowWords.Format("{0}: needs a number below 2,000,000,000", WindowWords.Word(a_label));
				}
				if (d < 1 && a_key.EndsWith("_min", StringComparison.Ordinal)) {
					return WindowWords.Format("{0}: needs 1 minute or more", WindowWords.Word(a_label));
				}
				a_obj[a_key] = d == Math.Floor(d) ? JsonValue.Create((long)d) : JsonValue.Create(d);
				return null;
			});
			t.TextChanged += (_, _) => TypedIn(shownAs);
			edit = t;
		} else if (kind == JsonValueKind.Array && (cur == null || (cur as JsonArray)!.All(n => n is JsonValue))) {
			var t = new TextBox { Text = string.Join("\n", (cur as JsonArray ?? []).Select(n => n?.ToString())), AcceptsReturn = true, MinHeight = 54, TextWrapping = TextWrapping.NoWrap }.Live(Control.FontFamilyProperty, "PlainFont");
			a_apply.Add(() => {
				// (a list the setup did not hold, left empty, is not written into it as an empty one - and one an earlier press
				// of Save had put in, from what was typed then, comes out again)
				if (Emptied(t)) {
					a_obj.Remove(a_key);
					return null;
				}
				a_obj[a_key] = new JsonArray(t.Text.Replace("\r", "").Split('\n').Select(s => s.Trim()).Where(s => s != "").Select(s => (JsonNode)JsonValue.Create(s)).ToArray());
				return null;
			});
			t.TextChanged += (_, _) => TypedIn(shownAs);
			edit = t;
		} else if (kind is JsonValueKind.Object or JsonValueKind.Array) {
			var t = new TextBox { Text = cur?.ToJsonString(Pretty) ?? "", AcceptsReturn = true, MinHeight = 80 }.Live(Control.FontFamilyProperty, "MonoFont").Live(Control.FontSizeProperty, "SizeLog");
			a_apply.Add(() => {
				// (emptied: the setting leaves the setup - "" is no JSON, and saving a page nobody typed into said "not valid")
				if (t.Text.Trim() == "") {
					a_obj.Remove(a_key);
					return null;
				}
				try {
					a_obj[a_key] = JsonNode.Parse(t.Text, documentOptions: JsonRead.ByHand);
					return null;
				} catch (JsonException e) {
					return WindowWords.Format("{0}: not valid ({1})", WindowWords.Word(a_label), WindowWords.Reason(e.Message));
				}
			});
			t.TextChanged += (_, _) => TypedIn(shownAs);
			edit = t;
		} else if (a_step != null && OneOf.TryGetValue(a_key, out var words)) {
			edit = OneOfBox(a_obj, a_key, words, a_apply);
		} else {
			var t = new TextBox { Text = cur?.ToString() ?? "", VerticalAlignment = VerticalAlignment.Center }.Live(Control.FontFamilyProperty, "PlainFont");
			a_apply.Add(() => {
				if (a_key is "output_mod" or "then_move_to_mod" or "executable" && t.Text.Trim() == "") {
					return WindowWords.Format("{0}: cannot be empty", WindowWords.Word(a_label));
				}
				// (a setting the setup did not hold, left empty, stays out of it - and one an earlier press of Save had put in, from
				// what was typed then, comes out again)
				if (Emptied(t)) {
					a_obj.Remove(a_key);
					return null;
				}
				a_obj[a_key] = PathKind(a_key, a_step) == null ? t.Text : TypedPath(t.Text);
				return null;
			});
			t.TextChanged += (_, _) => TypedIn(shownAs);
			edit = t;
		}
		System.Windows.Automation.AutomationProperties.SetName(edit, a_label);
		// a setting that holds a folder, a file or a program: picked with Windows' own picker, or typed
		FrameworkElement shown = edit;
		if (edit is TextBox pathBox && kind == JsonValueKind.String && PathKind(a_key, a_step) is { } pick) {
			var browse = new Button { Content = WindowWords.Word("Browse ..."), Style = (Style)Application.Current.FindResource("Ghost"), Margin = new Thickness(8, 0, 0, 0),
				ToolTip = WindowWords.Word(pick switch { PathPick.Folder => "Choose the folder", PathPick.File => "Choose the file", _ => "Choose the program" }) };
			// (the five settings of the first page have their own words for it; every other one is named by its label)
			var browseFor = "Browse for " + a_label;
			System.Windows.Automation.AutomationProperties.SetName(browse, WindowWords.Word(browseFor) is var named && named != browseFor ? named :
				WindowWords.Format("Browse for {0}", WindowWords.Word(a_label)));
			browse.Click += async (_, _) => {
				browse.IsEnabled = false;
				try {
					var now = pathBox.Text.Trim();
					// (a folder on a network share that is gone can take a while to answer: never on the window's thread)
					var start = await Task.Run(() => StartFolder(pick, now));
					// (Settings may have closed while a slow folder answered: no picker opens over a window that is gone)
					if (!browse.IsLoaded || !browse.IsVisible || Window.GetWindow(browse) is not { IsVisible: true } owner) {
						return;
					}
					if (Browse(owner, pick, start, WindowWords.Word(a_label)) is { } chosen) {
						pathBox.Text = chosen;
					}
				} finally {
					browse.IsEnabled = true;
				}
			};
			var both = new DockPanel();
			DockPanel.SetDock(browse, Dock.Right);
			both.Children.Add(browse);
			both.Children.Add(pathBox);
			A11y.TabOrder(both, pathBox, browse);
			shown = both;
		}
		Grid.SetColumn(shown, 1);
		row.Children.Add(shown);
		a_host.Children.Add(row);
		return edit;
	}

	// the settings that take one of a few words: picked from a list, so no slip of the keyboard can choose for the player
	static readonly Dictionary<string, string[]> OneOf = new(StringComparer.Ordinal) { ["by"] = ["fasterngio", "game"], ["on_crash"] = ["ask", "restart", "stop"] };

	// the list for such a setting: its words, with nothing picked (the first line, empty) while the setup does not hold it, and
	// a word the setup holds that is none of them shown as it stands
	static ComboBox OneOfBox(JsonObject a_obj, string a_key, string[] a_words, List<Func<string?>> a_apply)
	{
		var cur = Setup.Str(a_obj, a_key);
		var words = a_words.ToList();
		var at = cur == null ? -1 : words.FindIndex(w => w.Equals(cur.Trim(), StringComparison.OrdinalIgnoreCase));
		if (at < 0) {
			words.Insert(0, cur ?? "");
			at = 0;
		}
		var box = new ComboBox { ItemsSource = words, SelectedIndex = at, VerticalAlignment = VerticalAlignment.Center };
		var had = a_obj[a_key]?.DeepClone();
		box.ToolTip = words[at];
		box.SelectionChanged += (_, _) => {
			box.ToolTip = box.SelectedItem;
			Changed();
		};
		a_apply.Add(() => {
			// (the line it was drawn with: as the setup holds it, letter by letter)
			if (box.SelectedIndex == at && had != null) {
				a_obj[a_key] = had.DeepClone();
			} else if (box.SelectedItem is string { Length: > 0 } word) {
				a_obj[a_key] = word;
			} else {
				a_obj.Remove(a_key);
			}
			return null;
		});
		return box;
	}

	// A path as it was typed or pasted: the blanks round it taken off, and the quotes Explorer's "Copy as path" puts round it
	// (kept, the path would name nothing that is there)
	public static string TypedPath(string a_text)
	{
		var t = a_text.Trim();
		return t.Length >= 2 && t[0] == '"' && t[^1] == '"' ? t[1..^1].Trim() : t;
	}

	enum PathPick
	{
		Folder,
		Program,
		File,
	}

	// which settings hold a folder, a file or a program (null: none of them; a step's "executable" is the NAME of its entry in
	// Mod Organizer's Executables list, no path). a_step: the step the setting is one of
	static PathPick? PathKind(string a_key, string? a_step = null) => a_key switch {
		"exe" or "exe_path" => PathPick.Program,
		_ when a_key.EndsWith("_exe", StringComparison.Ordinal) => PathPick.Program,
		"instance" or "backups" or "scratch" or "skseLogs" or "output_dir" or "dyndolod" or "reads" => PathPick.Folder,
		"live_settings" => PathPick.File,
		"preset" when a_step != "anvillod" => PathPick.File,
		_ when a_key.EndsWith("_dir", StringComparison.Ordinal) || a_key.EndsWith("Dir", StringComparison.Ordinal) => PathPick.Folder,
		_ => null,
	};

	// the folder the picker opens in: where the setting points now, when that folder is there (null: Windows' own choice)
	static string? StartFolder(PathPick a_pick, string a_now)
	{
		try {
			var start = a_now == "" ? null : a_pick == PathPick.Folder ? a_now : Path.GetDirectoryName(a_now);
			return start != null && Directory.Exists(start) ? start : null;
		} catch (Exception e) when (e is ArgumentException or PathTooLongException or NotSupportedException) {
			return null;
		}
	}

	// Windows' own folder or file picker, opened in a_start; the path chosen, or null when it was cancelled
	static string? Browse(Window? a_owner, PathPick a_pick, string? a_start, string a_label)
	{
		var start = a_start;
		if (a_pick == PathPick.Folder) {
			var d = new Microsoft.Win32.OpenFolderDialog { Title = a_label, InitialDirectory = Pickers.Start(start) };
			return (a_owner == null ? d.ShowDialog() : d.ShowDialog(a_owner)) == true ? d.FolderName : null;
		}
		var f = new Microsoft.Win32.OpenFileDialog { Title = a_label, Filter = a_pick == PathPick.Program ? FilterOf("Programs (*.exe)", "*.exe") + "|" + FilterOf("All files", "*.*") : FilterOf("All files", "*.*"), InitialDirectory = Pickers.Start(start) };
		return (a_owner == null ? f.ShowDialog() : f.ShowDialog(a_owner)) == true ? f.FileName : null;
	}

	// The character the game steps load: the most recent save of any character, or one character's. The list holds the characters
	// found in the profile's saves, most recently played first; a name the setup holds that no save carries stays in it, marked
	const string AnyCharacter = "Most recent save (any character)";

	// a_mo2: the Setup page's Mod Organizer program, instance and profile boxes - the list is of the profile typed there, read
	// again a moment after any of them changes
	static void CharacterChoice(Panel a_host, List<Func<string?>> a_apply, JsonObject a_obj, Setup a_setup, TextBox[] a_mo2)
	{
		const string label = "Character to load";
		var row = new Grid { Margin = new Thickness(0, 0, 0, 10) };
		row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(230) });
		row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
		row.Children.Add(new TextBlock { Text = label, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) }
			.Live(TextBlock.ForegroundProperty, "Accent"));
		var current = Setup.Str(a_obj, "character");
		Shown(a_obj, "character", a_obj["character"], label, null);
		var names = new List<string> { WindowWords.Word(AnyCharacter) };
		if (current != null) {
			names.Add(current);
		}
		var box = new ComboBox { ItemsSource = names.ToList(), SelectedIndex = current == null ? 0 : 1,
		};
		// (what is picked in whole words first: a narrow box cuts a long one off)
		void SayPicked() => box.ToolTip = box.SelectedItem + "\n" + WindowWords.Word("The game steps load this character's newest save. Characters are read from the saves in this profile.");
		// (filling the list once the saves are read is no change of the player's)
		var filling = false;
		box.SelectionChanged += (_, _) => {
			SayPicked();
			if (!filling) {
				Changed();
			}
		};
		SayPicked();
		System.Windows.Automation.AutomationProperties.SetName(box, label);
		a_apply.Add(() => {
			var picked = box.SelectedIndex > 0 ? box.SelectedItem as string : null;
			var name = picked?.EndsWith(NoSaves, StringComparison.Ordinal) == true ? picked[..^NoSaves.Length] : picked;
			if (name == null) {
				a_obj.Remove("character");
			} else {
				a_obj["character"] = name;
			}
			return null;
		});
		Grid.SetColumn(box, 1);
		row.Children.Add(box);
		a_host.Children.Add(row);
		// what the list was read from: each character with its number of saves, or the folder that holds none
		var seen = new TextBlock { Style = (Style)Application.Current.FindResource("MutedText"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(230, -6, 0, 10),
			Text = WindowWords.Word("Reading the saves of this profile ...") };
		a_host.Children.Add(seen);
		// the Mod Organizer values as typed now (the setup's own where its box is not there) - the two paths as they are saved
		// (Explorer's quotes taken off), so the same path pasted with them is the same profile
		(string Exe, string? Instance, string Profile) Typed() => a_mo2.Length == 3 ?
			(TypedPath(a_mo2[0].Text), TypedPath(a_mo2[1].Text) is { Length: > 0 } i ? i : null, a_mo2[2].Text.Trim()) :
			(a_setup.Mo2Exe, a_setup.Mo2Instance, a_setup.Profile);
		var asked = 0;
		var first = Typed();
		void Read()
		{
			var look = ++asked;
			var values = Typed();
			_ = Task.Run(() => {
				try {
					var mo2 = Mo2Instance.Load(values.Exe, values.Instance);
					var dir = InGame.SavesDir(new Profile(mo2, values.Profile, () => false));
					return (Each: SaveHeader.SavesPerCharacter(dir), Dir: dir);
				} catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException) {
					return (Each: new List<(string Name, int Saves, DateTime Newest)>(), Dir: "");
				}
			}).ContinueWith(t => box.Dispatcher.BeginInvoke(() => {
				// a later look, or values typed since, make this answer out of date
				if (!t.IsCompletedSuccessfully || look != asked || Typed() != values) {
					return;
				}
				// the player may have picked meanwhile: that pick stays picked while this profile has it
				var picked = box.SelectedIndex > 0 ? box.SelectedItem as string : null;
				var found = t.Result.Each.Select(c => c.Name).ToList();
				seen.Text = t.Result.Each.Count > 0
					? WindowWords.Format("Characters in this profile's saves: {0}", string.Join(", ", t.Result.Each.Select(c => c.Name + " (" + WindowWords.Format("{0} saves", c.Saves) + ")")))
					: t.Result.Dir == "" ? WindowWords.Word("The saves of this profile could not be read.") : WindowWords.Format("No saves yet in {0}", t.Result.Dir);
				var list = new List<string> { WindowWords.Word(AnyCharacter) };
				list.AddRange(found);
				// the setup's own character, not found in its own profile's saves, is shown as such; under another profile only
				// the characters of that profile are offered
				var sameProfile = values == first;
				if (sameProfile && current != null && !found.Contains(current, StringComparer.OrdinalIgnoreCase)) {
					list.Add(current + NoSaves);
				}
				var wasFilling = filling;
				filling = true;
				box.ItemsSource = list;
				var at = picked == null ? 0 : list.FindIndex(n => string.Equals(Bare(n), Bare(picked), StringComparison.OrdinalIgnoreCase));
				static string Bare(string a_entry) => a_entry.EndsWith(NoSaves, StringComparison.Ordinal) ? a_entry[..^NoSaves.Length] : a_entry;
				box.SelectedIndex = Math.Max(0, at);
				filling = wasFilling;
				// a pick that this profile does not have went back to any character: that is a change to save
				if (picked != null && at < 0) {
					Changed();
				}
			}), TaskScheduler.Default);
		}
		Read();
		// a change of Mod Organizer, its instance or its profile reads the saves again, once the typing has paused
		var pause = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) };
		pause.Tick += (_, _) => {
			pause.Stop();
			Read();
		};
		// the values the list stands for: an edit that leaves them as they were (a space typed at an end) changes nothing
		var shownFor = first;
		foreach (var b in a_mo2) {
			b.TextChanged += (_, _) => {
				if (Typed() == shownFor) {
					return;
				}
				shownFor = Typed();
				// a character picked from the saves of the values before is no pick for these: back to any character at once,
				// so a Save pressed before the new list is read never writes one profile's character for another
				// and the list holds only that until the new one is read: no character of the old profile can be picked again
				var wasPicked = box.SelectedIndex > 0;
				var wasFilling = filling;
				filling = true;
				box.ItemsSource = new List<string> { WindowWords.Word(AnyCharacter) };
				box.SelectedIndex = 0;
				filling = wasFilling;
				seen.Text = WindowWords.Word("Reading the saves of this profile ...");
				if (wasPicked) {
					Changed();
				}
				pause.Stop();
				pause.Start();
			};
		}
		box.Unloaded += (_, _) => pause.Stop();
	}

	static string NoSaves => " (" + WindowWords.Word("no saves in this profile") + ")";

	static void Choice(Panel a_host, List<Func<string?>> a_apply, string a_label, JsonObject a_obj, string a_key, (string Value, string Text)[] a_options)
	{
		var row = new Grid { Margin = new Thickness(0, 0, 0, 10) };
		row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(230) });
		row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
		row.Children.Add(new TextBlock { Text = a_label, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) }
			.Live(TextBlock.ForegroundProperty, "Accent"));
		// shown in the window's language; what is saved is each choice's own value, by its place in the list. Each choice is an
		// item of its own: as plain texts, two choices a language file gives the same words would count as one
		var box = new ComboBox { ItemsSource = a_options.Select(o => new ComboBoxItem { Content = WindowWords.Word(o.Text) }).ToList() };
		var cur = Setup.Str(a_obj, a_key);
		box.SelectedIndex = Math.Max(0, Array.FindIndex(a_options, o => string.Equals(o.Value, cur, StringComparison.OrdinalIgnoreCase)));
		// (what a save writes for the choice shown when it was drawn: that is what it held)
		Shown(a_obj, a_key, JsonValue.Create(a_options[box.SelectedIndex].Value), a_label, null);
		// (the choice in whole words on hover: a box made narrow cuts a long one off)
		box.ToolTip = (box.SelectedItem as ComboBoxItem)?.Content;
		box.SelectionChanged += (_, _) => {
			box.ToolTip = (box.SelectedItem as ComboBoxItem)?.Content;
			Changed();
		};
		System.Windows.Automation.AutomationProperties.SetName(box, a_label);
		a_apply.Add(() => {
			a_obj[a_key] = a_options[Math.Max(0, box.SelectedIndex)].Value;
			return null;
		});
		Grid.SetColumn(box, 1);
		row.Children.Add(box);
		a_host.Children.Add(row);
	}
}
