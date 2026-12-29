// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ToolRunner.App;

// The window drawn off the screen, for whoever looks it over (--snapshot) and for the mod's page (--page): each window in each of its
// states, for a made-up run. What makes those states up stands here too, apart from what the window does for a player
public static class Pictures
{
	static void Pump(Window a_w, int a_ms)
	{
		var waited = System.Diagnostics.Stopwatch.StartNew();
		while (waited.ElapsedMilliseconds < a_ms) {
			a_w.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Background);
			Thread.Sleep(30);
		}
	}

	// a window opened where no screen is, and given a moment to draw
	static T OffScreen<T>(T a_w, int a_ms) where T : Window
	{
		(a_w.ShowActivated, a_w.ShowInTaskbar, a_w.WindowStartupLocation, a_w.Left, a_w.Top) = (false, false, WindowStartupLocation.Manual, -30000, -30000);
		a_w.Show();
		Pump(a_w, a_ms);
		return a_w;
	}

	// each window as it is drawn, and the picture's name (the tests look over its names, colors and sizes)
	public static Action<Window, string>? Drawn { get; set; }

	// a window's content drawn into <a_dir>\<a_name>.png (never shown on screen)
	static void Picture(Window a_win, string a_dir, string a_name, int a_after = 0)
	{
		Pump(a_win, a_after);
		a_win.UpdateLayout();
		Drawn?.Invoke(a_win, a_name);
		var root = (FrameworkElement)a_win.Content;
		var bmp = new RenderTargetBitmap((int)root.ActualWidth, (int)root.ActualHeight, 96, 96, PixelFormats.Pbgra32);
		// (the window's background first: a box whose content draws none comes out see-through)
		var ground = new DrawingVisual();
		using (var dc = ground.RenderOpen()) {
			dc.DrawRectangle(a_win.Background, null, new Rect(0, 0, root.ActualWidth, root.ActualHeight));
		}
		bmp.Render(ground);
		bmp.Render(root);
		var png = new PngBitmapEncoder();
		png.Frames.Add(BitmapFrame.Create(bmp));
		using var f = File.Create(Path.Combine(a_dir, a_name + ".png"));
		png.Save(f);
	}

	// the mod page's pictures, drawn off screen for the made-up setup the data folder holds: the steps, a run going (and the whole of it,
	// a frame for each step, for a GIF), a guided step, past runs with a log, the preview, and the page's features one by one
	public static int Page(string a_dir)
	{
		Directory.CreateDirectory(a_dir);
		Theme.Apply(Theme.Default, false);
		var w = OffScreen(new MainWindow(), 2500);
		var vm = (MainViewModel)w.DataContext;
		// the pictures show a setup's steps: with none in the data folder they would be empty
		if (vm.SelectedSetup == null) {
			w.Close();
			// said where the command was started (--page never attached to that console before this line)
			ConsoleAttach.Say("no setup in the data folder - make one (New setup), then draw the pictures again");
			return 1;
		}
		var name = vm.SelectedSetup!.Name;
		w.Posed();
		vm.DemoReady();
		Picture(w, a_dir, "1 the steps", 600);
		// the whole run, step by step: ready, each step at work, finished
		w.DemoTab("log");
		var order = vm.Steps.Where(s => s.On).Select(s => s.Key).ToList();
		for (var frame = 0; frame < order.Count + 2; ++frame) {
			if (frame == 0) {
				vm.DemoReady();
			} else if (frame <= order.Count) {
				vm.DemoAt(order[frame - 1]);
			} else {
				vm.DemoEnded(false);
			}
			Picture(w, a_dir, $"run frame {frame:00}", 400);
		}
		vm.Demo(false, 2);
		Picture(w, a_dir, "2 a run going", 400);
		vm.Demo(true);
		Picture(w, a_dir, "3 a guided step", 600);
		// the page's features one by one: a few frames each ("<its name> frame <n>"), made into its GIF by whoever asked for them
		void Frames(string a_name, params Action[] a_frames)
		{
			for (var i = 0; i < a_frames.Length; ++i) {
				a_frames[i]();
				Picture(w, a_dir, $"{a_name} frame {i:00}", 500);
			}
		}
		vm.DemoReady();
		w.DemoTab("plan");
		Frames("steps hidden", () => { }, () => w.DemoHidden("synthesis", true, false), () => w.DemoHidden("pandora", true, false), () => {
			w.DemoHidden("synthesis", true, true);
			w.DemoHidden("pandora", true, true);
		});
		w.DemoHidden("synthesis", false, false);
		w.DemoHidden("pandora", false, false);
		Frames("a check before a run", () => { }, () => vm.DemoCheck(new ToolRunner.Steps.Issue("xlodgen", true, "Mod Organizer has no executable called \"xLODGen\" (Executables list)"),
			new ToolRunner.Steps.Issue("", false, "Mod Organizer's overwrite folder holds 3 file(s) - the tools will read them as part of the load order")), () => vm.DemoCheck());
		w.DemoTab("log");
		Frames("a failed step", () => vm.Demo(false, 9), () => vm.DemoEnded(true), () => vm.DemoEnded(false, "dyndolod"));
		vm.DemoEnded(false);
		Picture(w, a_dir, "6 a run finished", 600);
		vm.DemoReady();
		w.DemoTab("plan");
		for (var kept = 0; kept <= MainViewModel.DemoTools.Length; ++kept) {
			var tools = w.DemoToolsKept(kept);
			OffScreen(tools, 600);
			Picture(tools, a_dir, $"tools set up once frame {kept:00}");
			tools.Close();
		}
		// past runs: their logs written into a scratch folder for the history view to read, removed after
		var runs = Path.Combine(Path.GetTempPath(), $"Tool Runner page runs {Guid.NewGuid():N}");
		try {
			// (a profile runs one of DynDOLOD, AnvilLOD and EasyLod, and one of Pandora and Nemesis: a run with both is refused)
			var steps = StepCatalog.DefaultOrder.Where(k => k is not "anvillod" and not "easylod" and not "nemesis").ToList();
			var full = new List<string> { "21:02:10  Tool Runner - " + name + " (profile " + name + "), " + steps.Count + " steps",
				"21:02:10  every output switched off - each back on once its tool rebuilt it" };
			var at = MainViewModel.DemoStart.AddMinutes(0.2);
			foreach (var k in steps) {
				var took = MainViewModel.DemoTook(k);
				full.Add($"{at:HH:mm:ss}  === {StepCatalog.Name(k)} ===");
				if (k == "shaders") {
					full.Add($"{at:HH:mm:ss}  {MainViewModel.DemoCurrent}");
				}
				at += took;
				full.Add($"{at:HH:mm:ss}  === {StepCatalog.Name(k)} done in {Times.Took(took)} ===");
			}
			// (its length the sum of its steps' times, so the log and its row say what they add up to)
			var whole = (int)Math.Round((at - MainViewModel.DemoStart).TotalMinutes);
			full.Add($"{at:HH:mm:ss}  ALL DONE: {Verdicts.Finished(steps.Count, TimeSpan.FromMinutes(whole))}");
			var rows = new List<HistoryRow>();
			foreach (var (when, took, verdict, ok, log) in new[] {
				(Times.Stamp(new DateTime(2026, 10, 27, 21, 2, 0), true), $"{whole / 60}h {whole % 60:00}m", Verdicts.Finished(steps.Count, TimeSpan.FromMinutes(whole)), true, full),
				(Times.Stamp(new DateTime(2026, 10, 26, 23, 15, 0), true), "30m", "finished: 3 steps in 30 min", true,
					new List<string> { "23:15:02  Tool Runner - " + name + " (profile " + name + "), from TexGen: 3 steps", "23:45:10  ALL DONE: finished: 3 steps in 30 min" }),
				(Times.Stamp(new DateTime(2026, 10, 25, 22, 40, 0), true), "48m", "stopped at DynDOLOD - the profile is back as it was, with this run's finished outputs on; carry on from DynDOLOD", false,
					new List<string> { "22:40:11  Tool Runner - " + name + " (profile " + name + "), " + steps.Count + " steps", "23:28:30  stopped on request" }),
			}) {
				var folder = Path.Combine(runs, rows.Count.ToString(System.Globalization.CultureInfo.InvariantCulture));
				Directory.CreateDirectory(folder);
				File.WriteAllText(Path.Combine(folder, "log.txt"), string.Join("\n", log) + "\n");
				rows.Add(new HistoryRow(when, name, took, verdict, ok, folder));
			}
			vm.DemoReady();
			vm.DemoHistory(rows);
			var past = w.ShowPanel("history", true);
			Picture(past, a_dir, "4 past runs", 800);
		} finally {
			try {
				Files.DeleteDir(runs);
			} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			}
		}
		w.ClosePanels();
		var demo = new RunPreview();
		demo.Steps.AddRange([new("synthesis", "Synthesis", "Synthesis - " + name, false), new("xlodgen", "xLODGen", "xLODGen Output - " + name, false),
			new("texgen", "TexGen", "TexGen Output - " + name, false), new("dyndolod", "DynDOLOD", "DynDOLOD Output - " + name, false),
			new("playsave", "Final save", null, false)]);
		demo.OffForTheRun.AddRange([("Synthesis - " + name, "made by Synthesis"), ("xLODGen Output - " + name, "made by xLODGen"),
			("TexGen Output - " + name, "made by TexGen"), ("DynDOLOD Output - " + name, "made by DynDOLOD"),
			("Some Patch", "SomePatch.esp needs Synthesis.esp from Synthesis - " + name)]);
		demo.StartsTheGame.Add("Final save");
		var box = OffScreen(Ask.Make(w, "What this run will do", string.Join("\n", demo.Lines(k => MainViewModel.DemoMinutes.TryGetValue(k, out var m) ? TimeSpan.FromMinutes(m) : null, WindowWords.F, MainViewModel.Took)),
			"Start the run", "Not now", _ => { }), 600);
		Picture(box, a_dir, "5 preview before a run");
		box.Close();
		// (last: it takes the steps out of the list)
		vm.DemoFirstStart();
		w.DemoTab("plan");
		Picture(w, a_dir, "7 the first start", 600);
		// no settings picture: its foot names the data folder, wherever this copy of the program sits
		w.Close();
		return 0;
	}

	// the look the pictures are asked for in, set before the window is made; false, said, when there is none of that name
	public static bool Look(string[] a_args)
	{
		string? After(string a_name) => Array.IndexOf(a_args, a_name) is > 0 and var i && i + 1 < a_args.Length ? a_args[i + 1] : null;
		var wrong = "";
		// an option named with nothing after it (or another option in its place) would draw the default look and call it the asked one
		foreach (var name in new[] { "--theme", "--language", "--font", "--text" }) {
			if (Array.IndexOf(a_args, name) is > 0 and var at && (at + 1 >= a_args.Length || a_args[at + 1].StartsWith("--", StringComparison.Ordinal))) {
				wrong = name + " needs its value";
			}
		}
		s_look = After("--theme") ?? Theme.Default;
		if (After("--theme") is { } theme && theme != Theme.Default && !Theme.BuiltInNames.Contains(theme) && !Theme.List().Any(t => t.Name == theme)) {
			wrong = "no theme " + theme;
		}
		if (After("--language") is { } language) {
			if (WindowWords.ShippedText(language) is { } text && WindowWords.Read(text, out _) is { } words) {
				WindowWords.Use(words, language);
				WindowWords.OnEveryWindow();
			} else {
				wrong = "no language " + language;
			}
		}
		if (After("--font") is { } font) {
			// (a font that is not on offer would leave the theme's in place and call the pictures that font's)
			if (font != FontPick.ThemesFont && !FontPick.Offered().Any(x => string.Equals(x.Name, font, StringComparison.OrdinalIgnoreCase))) {
				wrong = "no font " + font;
			}
			FontPick.ForPictures = font;
			Theme.Applied += FontPick.Apply;
		}
		if (After("--text") is { } size) {
			if (double.TryParse(size, System.Globalization.CultureInfo.InvariantCulture, out var scale) && scale is >= 0.5 and <= 3) {
				Theme.ScaleForPictures(scale);
			} else {
				wrong = "no text size " + size;
			}
		}
		if (wrong == "") {
			return true;
		}
		ConsoleAttach.Say(wrong);
		return false;
	}

	static string s_look = Theme.Default;

	// the main window in each of its states, at three sizes
	public static int States(string a_dir)
	{
		Directory.CreateDirectory(a_dir);
		File.Delete(Path.Combine(a_dir, ThemeProblemsFile));
		var themeProblems = Theme.Apply(s_look, false);
		var w = OffScreen(new MainWindow(), 2500);
		var vm = (MainViewModel)w.DataContext;
		w.Posed();
		void Ready()
		{
			vm.Interrupted = "";
			vm.LoadSteps();
			vm.DemoReady();
			w.DemoTab("plan");
		}
		foreach (var (name, show) in new (string, Action)[] {
			("a setup, never run", () => { }),
			("a plan with all it can say", () => vm.DemoFullPlan()),
			("a setup with no step on", () => {
				foreach (var s in vm.Steps) {
					s.On = false;
				}
				vm.DemoReady();
			}),
			("a run going", () => vm.Demo(false)),
			("a run going, its log", () => {
				vm.Demo(false);
				w.DemoTab("log");
			}),
			("a guided game step", () => vm.Demo(true)),
			("the run waits for the player's Mod Organizer", () => vm.DemoWaitsOutside()),
			("a run finished", () => vm.DemoEnded(false)),
			("a run stopped by a problem", () => vm.DemoEnded(true)),
			("an unfinished run found", () => vm.Interrupted = MainViewModel.CutOff(new DateTime(2026, 10, 27, 21, 2, 10), vm.SelectedSetup?.Name ?? "")),
			("Mod Organizer changed", () => vm.Say(WindowWords.Word("Mod Organizer changed: the steps were read again."), "good")),
			("every step hidden but one", () => {
				foreach (var s in vm.Steps.Skip(1)) {
					s.Hidden = true;
				}
				vm.DemoRefreshOld();
			}),
			("first start", () => vm.DemoFirstStart()),
		}) {
			foreach (var (size, width, height) in new[] { ("small", w.MinWidth, w.MinHeight), ("usual", 1240.0, 800.0), ("big", 3840.0, 2100.0) }) {
				Ready();
				w.Width = width;
				w.Height = height;
				Pump(w, 200);
				show();
				Picture(w, a_dir, name + " - " + size, 400);
			}
		}
		w.Close();
		return ThemeVerdict(a_dir, themeProblems);
	}

	const string ThemeProblemsFile = "theme problems.txt";

	// A theme asked for that did not read is drawn as the player would see it (the built-in look, or the parts that read) and the
	// pictures are kept - but they are not the look that was asked for: said, written beside them, and the drawing fails
	static int ThemeVerdict(string a_dir, List<string> a_problems)
	{
		if (a_problems.Count == 0) {
			return 0;
		}
		File.WriteAllLines(Path.Combine(a_dir, ThemeProblemsFile), a_problems);
		ConsoleAttach.Say("The theme " + s_look + ": " + string.Join("; ", a_problems));
		return 1;
	}

	public static int Snapshot(string a_dir)
	{
		Directory.CreateDirectory(a_dir);
		// (an earlier drawing's verdict on the layout is not this one's)
		File.Delete(Path.Combine(a_dir, "layout problems.txt"));
		File.Delete(Path.Combine(a_dir, ThemeProblemsFile));
		// the built-in look exactly as a start with no theme picked lays it out (its accent brushes last, over the Fluent theme's)
		var themeProblems = Theme.Apply(s_look, false);
		var w = OffScreen(new MainWindow(), 2500);
		var vm = (MainViewModel)w.DataContext;
		// every text a drawing shows that no binding fills: the list a language is translated from ("window words.json")
		var words = new SortedSet<string>(StringComparer.Ordinal);
		var translated = WindowWords.Translated;
		// (a_after: how long the window is given to settle first)
		void Save(string a_name, int a_after = 0, Window? a_of = null)
		{
			Pump(w, a_after);
			Picture(a_of ?? w, a_dir, a_name);
			words.UnionWith(WindowWords.Seen(a_of ?? w));
		}
		void SaveBox(string a_name, Window a_box)
		{
			Save(a_name, 0, OffScreen(a_box, 600));
			a_box.Close();
		}
		Save("1 dashboard");
		w.DemoTab("last");
		Save("1b dashboard, the last runs", 300);
		w.DemoTab("log");
		Save("1c dashboard, the log", 300);
		w.DemoTab("plan");
		var history = w.ShowPanel("history");
		Save("2 history", 600, history);
		// the settings: each of its pages in turn
		var settings = w.ShowPanel("settings");
		Save("3 settings", 600, settings);
		for (var page = 1; SettingsPanel.ShowPage(page) is { } pageName; ++page) {
			Save($"3 settings {page + 1} {pageName.ToLowerInvariant()}", 400, settings);
		}
		// the AI assistant's rows, below the fold of the Advanced page: found through the search, as a player would
		SettingsPanel.Find(WindowWords.Word("AI ASSISTANT"));
		Save("3 settings 11 find ai assistant", 400, settings);
		SettingsPanel.Find("");
		Pump(w, 200);
		// the theme gallery: every look as its own card (its themes are read off the window's thread, so it gets a moment)
		var themes = w.ShowPanel("themes");
		Save("3d themes", 1500, themes);
		// the log in a window of its own, and the main window with its log hidden there
		var logWindow = w.PopLog();
		Save("3e the log in its own window", 600, logWindow);
		Save("3f dashboard, the log popped out");
		w.ClosePanels();
		Pump(w, 300);
		// the preview before a run, for a made-up run
		var demo = new RunPreview();
		demo.Steps.AddRange([new("synthesis", "Synthesis", "Synthesis Output", false), new("xlodgen", "xLODGen", "xLODGen Output", false),
			new("dyndolod", "DynDOLOD", "DynDOLOD Output", false), new("playsave", "Final save", null, false)]);
		demo.OffForTheRun.AddRange([("Synthesis Output", "made by Synthesis"), ("xLODGen Output", "made by xLODGen"), ("DynDOLOD Output", "made by DynDOLOD"),
			("Some Patch", "SomePatch.esp needs Synthesis.esp from Synthesis Output")]);
		demo.StartsTheGame.Add("Final save");
		SaveBox("7 preview before a run", Ask.Make(w, "What this run will do", string.Join("\n", demo.Lines(k => k == "dyndolod" ? TimeSpan.FromMinutes(24) : k == "synthesis" ? TimeSpan.FromMinutes(2) : null, WindowWords.F, MainViewModel.Took)),
			"Start the run", "Not now", _ => { }));
		// the tools of a setup that has not run yet, each to set up in its own window
		SaveBox("7c set up your tools", w.DemoToolsBox());
		// the same box opened from Tools at the top, after a first run: Check, Dry run and Refresh at its foot
		SaveBox("7c2 tools, from the top of the window", w.DemoToolsBox(false));
		// a tool's old output used instead of building it again: the box that says what that means for this tool
		SaveBox("7d use its old output", w.DemoOldOutputBox());
		// ... and the steps with one of them set so
		w.DemoUsesOld("dyndolod", true);
		Save("7e a step that uses its old output", 300);
		w.DemoUsesOld("dyndolod", false);
		Pump(w, 200);
		// a step the player hid: gone from the list, then greyed with "Show hidden steps" ticked
		w.DemoHidden("synthesis", true, false);
		Save("7f a hidden step", 300);
		w.DemoHidden("synthesis", true, true);
		Save("7g hidden steps shown", 300);
		w.DemoHidden("synthesis", false, false);
		Pump(w, 200);
		// the smallest window the program allows: nothing may be cut off there
		w.Width = w.MinWidth;
		w.Height = w.MinHeight;
		Save("4 smallest window", 600);
		// The smallest window with more findings than fit, its log hidden and shown: the run's own card keeps its room - START
		// in view, or one scroll away. Checked by measure too, not only by eye: a START squeezed out fails the whole job
		var squeezed = new List<string>();
		w.DemoFindings(16);
		w.DemoTab("plan");
		Save("4b smallest window, many findings", 600);
		if (w.RunControlsProblem() is { } hidden) {
			squeezed.Add("the smallest window, the plan, many findings: " + hidden);
		}
		w.DemoTab("log");
		Save("4c smallest window, the log", 600);
		if (w.RunControlsProblem() is { } shown) {
			squeezed.Add("the smallest window, the log: " + shown);
		}
		w.DemoFindings(0);
		w.Width = 1240;
		w.Height = 800;
		w.Posed();
		vm.Demo(false);
		Save("5 a run going", 600);
		// the compact view of that run, and the command box with a few letters typed
		SaveBox("5b the compact view", w.ShowCompact());
		SaveBox("5c the command box", w.DemoCommandBox("set"));
		vm.Demo(true);
		Save("6 a guided step", 600);
		// the same run in some of the shipped themes, a dark and a light one among them: what a theme reaches (drawn while the
		// made-up setup still has its steps - the first start below has none)
		foreach (var theme in new[] { Theme.BlackAndGold, "Midnight", "Paper", Theme.ColorBlind }) {
			var shownWith = Theme.Apply(theme, false);
			Save("8 a run going - " + theme + (shownWith.Count > 0 ? " - with problems" : ""), 800);
		}
		Theme.Apply(s_look, false);
		Pump(w, 400);
		vm.Demo(true);
		Pump(w, 300);
		// the run waits on the player's own Mod Organizer: its band without a Done button
		vm.DemoWaitsOutside();
		Save("6b the run waits for you", 600);
		// a run that ended, with its summary: finished, and stopped by a problem (that one in the smallest window too)
		vm.DemoEnded(false);
		Save("9 a run finished", 600);
		vm.DemoEnded(true);
		Save("9b a run stopped by a problem", 600);
		w.Width = w.MinWidth;
		w.Height = w.MinHeight;
		Save("9d a run stopped, smallest window", 600);
		if (w.LogHeadProblem() is { } ended) {
			squeezed.Add("a run stopped, the smallest window: " + ended);
		}
		// the first start, step by step, in the smallest window and at its usual size
		vm.DemoFirstStart();
		w.DemoTab("plan");
		Save("9e first start, smallest window", 600);
		w.Width = 1240;
		w.Height = 800;
		Save("9c first start", 600);
		// a dry run that would be refused: each reason with what to do
		var dry = new DryRunReport { SetupFile = "", SetupName = "My Profile", Preview = demo };
		dry.Refusals.Add(("", "the game is running (SkyrimSE.exe) - close it first"));
		dry.Refusals.Add(("dyndolod", "DynDOLOD is not in Expert mode (its settings file, Expert=1) - Tool Runner needs its Expert window to start it"));
		dry.Notes.Add(("", "Mod Organizer is open - the run will close it"));
		SaveBox("7b a dry run that would be refused", Ask.Make(w, "Dry run - nothing is started", string.Join("\n", dry.Lines(k => k == "dyndolod" ? TimeSpan.FromMinutes(24) : null, WindowWords.F, MainViewModel.Took)), "Close", null, _ => { }));
		// what a setup starts on this PC, asked about once before its first run from the window
		SaveBox("7h what a setup starts", w.StartsBox("My Profile", [@"Mod Organizer: D:\Games\Mod Organizer 2\ModOrganizer.exe", @"a command before each run: ""D:\Tools\copy my saves.cmd"" --quiet",
			@"xLODGen (exe): D:\Games\Tools\xLODGen\xLODGenx64.exe", @"TexGen (exe): D:\Games\Tools\DynDOLOD\TexGenx64.exe", @"DynDOLOD (exe): D:\Games\Tools\DynDOLOD\DynDOLODx64.exe",
			@"Pandora (exe): D:\Games\Tools\Pandora\Pandora Behaviour Engine+.exe", @"a command after each run: ""D:\Tools\tell me.cmd"""], _ => { }));
		// New setup as it opens, with its Import button
		// (with a Vortex picked that has no extension of this program's yet - a made-up one - and with nothing picked)
		var noVortex = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "Tool Runner picture " + Guid.NewGuid().ToString("N")[..8])).FullName;
		File.WriteAllText(Path.Combine(noVortex, "Vortex.exe"), "");
		SaveBox("9g new setup, Vortex", NewSetupDialog.Build(w, (_, _) => { }, (Path.Combine(noVortex, "Vortex.exe"), noVortex, "")));
		Directory.Delete(noVortex, true);
		SaveBox("9f new setup", NewSetupDialog.Build(w, (_, _) => { }));
		// the window in a shipped language whose words run long: nothing may be cut off or overlap. Taken last: the labels it
		// sets stay German, and no English picture or window word may come after it
		if (WindowWords.ShippedText("Deutsch") is { } de && WindowWords.Read(de, out _) is { } german) {
			WindowWords.Use(german, "Deutsch");
			// the first start's picture emptied the step list: the setup's steps read again, as picking it does
			vm.LoadSteps();
			// (a text the code gives a button is worked out again: the old-output button's words - before the made-up run, since
			// working it out shows the card as ready)
			w.DemoUsesOld("dyndolod", false);
			vm.Demo(false);
			w.SayFooter();
			// (the status lights' words are asked for again: a light whose state does not change would keep its English words)
			vm.Repaint();
			WindowWords.Tree(w);
			Pump(w, 600);
			// (pictures only: what a German drawing shows never goes into the window words, which list the English)
			Picture(w, a_dir, "10 a run going - Deutsch");
			var deSettings = w.ShowPanel("settings", true);
			WindowWords.Tree(deSettings);
			Picture(deSettings, a_dir, "10b settings - Deutsch", 600);
			// a step's settings picked after Settings opened (drawn then, so walked into the language then): labels, defaults
			if (SettingsPanel.ShowStep("dyndolod")) {
				Picture(deSettings, a_dir, "10c settings, a step - Deutsch", 600);
			}
			w.ClosePanels();
			WindowWords.Use(new Dictionary<string, string>());
		}
		w.Close();
		// (drawn in another language the texts seen are that language's, and some cannot be told back into English)
		if (!translated) {
			File.WriteAllText(Path.Combine(a_dir, "window words.json"), System.Text.Json.JsonSerializer.Serialize(words.ToDictionary(k => k, _ => ""),
				JsonWrite.IndentedLetters));
		}
		var themeVerdict = ThemeVerdict(a_dir, themeProblems);
		if (squeezed.Count > 0) {
			File.WriteAllLines(Path.Combine(a_dir, "layout problems.txt"), squeezed);
			ConsoleAttach.Say("The window's layout: " + string.Join("; ", squeezed));
			return 1;
		}
		return themeVerdict;
	}
}

public partial class MainWindow
{
	// the live view stops, and the window shows what it is told
	public void Posed()
	{
		_demo = _vm.Still = true;
		_timer.Stop();
	}

	// the off-screen pictures: that box for a made-up DynDOLOD output with changes since, and tools built again before it
	public Window DemoOldOutputBox()
	{
		var look = new OldOutput.Look("dyndolod", "DynDOLOD", "DynDOLOD Output", true, true, new DateTime(2026, 10, 27, 21, 52, 0, DateTimeKind.Local), true,
			[("Blubbos Trees", Reasons.Of(Reasons.AddedOn, "Trees")), ("Skyland AIO", Reasons.Ticked), ("Old Town Overhaul", Reasons.Of(Reasons.Removed, "Cities"))], ["xLODGen", "TexGen"], [], null);
		return Ask.Make(this, "Use DynDOLOD's old output?", _vm.OldOutputText(look), "Use the old output", "Build it again", _ => { });
	}

	// the off-screen pictures: a step of the made-up setup shown as using its old output, selected so the button reads for it
	public void DemoUsesOld(string a_key, bool a_on)
	{
		if (_vm.Steps.FirstOrDefault(s => s.Key == a_key) is { } row) {
			row.UsesOld = a_on;
			_vm.SelectedStep = a_on ? row : null;
			_vm.DemoRefreshOld();
		}
	}

	// the off-screen pictures: a step of the made-up setup hidden, with the list set to show hidden steps or not
	public void DemoHidden(string a_key, bool a_hidden, bool a_show)
	{
		if (_vm.Steps.FirstOrDefault(s => s.Key == a_key) is { } row) {
			row.Hidden = a_hidden;
			row.ShowHidden = a_show;
			_vm.DemoRefreshOld();
		}
	}

	// the off-screen pictures only: one of the stage's tabs ("log", "plan", "last"), and a long list of made-up findings
	public void DemoTab(string a_tab) => (a_tab == "log" ? TabLog : a_tab == "plan" ? TabPlan : TabLast).IsChecked = true;

	public void DemoFindings(int a_count)
	{
		_vm.Issues.Clear();
		for (var i = 1; i <= a_count; ++i) {
			_vm.Issues.Add($"{Theme.Glyph(i % 4 == 0 ? "IssueBlocks" : "IssueNote")}  A made-up finding, number {i}: long enough to wrap in a narrow window, as a real one about a tool or a setting would");
		}
	}

	// the off-screen pictures: that box as it shows before a first run, with made-up tools, one of them set up already
	public Window DemoToolsBox(bool a_beforeFirstRun = true) => ToolsDialog.Make(this, _vm, _vm.Setup ?? Setup.FromJson([], "My Profile.json"), [
		new("xlodgen", "xLODGen", null), new("texgen", "TexGen", new ToolSettings.Learned { At = new DateTime(2026, 10, 27, 20, 14, 0, DateTimeKind.Local), Files = [new()] }),
		new("dyndolod", "DynDOLOD", null, false, ["xLODGen"]), new("pandora", "Pandora", null)], a_beforeFirstRun, out _);

	// the page's pictures: that box later on, so many of its tools set up
	public Window DemoToolsKept(int a_kept)
	{
		var at = new DateTime(2026, 10, 27, 20, 14, 0, DateTimeKind.Local);
		return ToolsDialog.Make(this, _vm, _vm.Setup ?? Setup.FromJson([], "My Profile.json"), [.. MainViewModel.DemoTools
			.Select((key, i) => new ToolSettings.ToSet(key, StepCatalog.Name(key), i < a_kept ? new ToolSettings.Learned { At = at.AddMinutes(i * 3), Files = [new()] } : null))], false, out _);
	}

	// the off-screen pictures: the box with a few letters typed
	public Window DemoCommandBox(string a_typed)
	{
		var w = CommandBox.Make(this, CommandList(), _ => { }, out var type);
		type(a_typed);
		return w;
	}
}

public sealed partial class MainViewModel
{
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

	// the page's pictures: what a check of the made-up setup found
	public void DemoCheck(params ToolRunner.Steps.Issue[] a_found)
	{
		Issues.Clear();
		ShowFound(a_found);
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
		Waiting = a_waiting ? WindowWords.Asked(Asks.Lines(Asks.LoadNewest, Asks.Settle, Asks.DynDolodOff, Asks.NotePlace, Reasons.Of(Asks.GoToCell, "QASmoke"), Asks.SaveThere, Asks.QuitAndDone)) : "";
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
}
