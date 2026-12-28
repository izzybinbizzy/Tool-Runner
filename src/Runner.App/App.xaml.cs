// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ToolRunner.App;

//   "Tool Runner.exe"                       the window
//   "Tool Runner.exe" run | check | ...     the command line (Cli.cs) - no window
//   "Tool Runner.exe" --snapshot <folder>   the window drawn off screen into <folder>\*.png (nothing is shown); after the folder:
//        --theme <name>, --language <name>, --font <name>, --text <1.15 | 1.3 | 1.5>: drawn in that look;
//        --states: the main window alone, in every state it can be in, small, at its usual size and on a big screen
public partial class App : Application
{
	// started for the command line or the off-screen pictures (no window of the player's): what only a player's own window does is left out
	public static bool Headless { get; internal set; }

	static bool s_logging;

	// the box that says an error is on screen: an error that comes again meanwhile is written down, never a second box
	static bool s_telling;

	// what no window can show is written down: an error on a thread of its own, and a background task that failed with nobody
	// waiting on it (a start, a check, a look at Mod Organizer) instead of vanishing without a trace
	public static void LogCrashes()
	{
		if (s_logging) {
			return;
		}
		s_logging = true;
		AppDomain.CurrentDomain.UnhandledException += (_, e) => {
			if (e.ExceptionObject is Exception ex) {
				LogCrash(ex);
			}
		};
		TaskScheduler.UnobservedTaskException += (_, e) => {
			LogCrash(e.Exception);
			e.SetObserved();
		};
	}

	// the crash notes never grow without end: past this many bytes the older ones move to "crash (older).txt"
	public const long CrashNotesMost = 512 * 1024;

	// anything unexpected: written to the data folder's "crash.txt" and said in a message, never Windows' crash box
	public static void LogCrash(Exception a_e)
	{
		try {
			Files.AppendCapped(Path.Combine(AppPaths.Data, "crash.txt"), $"{DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", InvariantCulture)}  {a_e}\r\n\r\n", CrashNotesMost);
		} catch (IOException) {
		} catch (UnauthorizedAccessException) {
		}
	}

	// The arrows of the theme's lists and menus are letters of an icon font Windows brings along. Linux has none, and shows an
	// empty box in their place: there the program's own drawing of them is used
	public static void Symbols(ResourceDictionary a_into, bool a_linux)
	{
		if (a_linux) {
			// (made when it is asked for: the "pack:" of an address is known only once WPF has begun, and a command begins none)
			var own = new System.Windows.Media.FontFamily(new Uri("pack://application:,,,/Tool Runner;component/Linux/"), "./#Tool Runner Symbols");
			a_into["SymbolThemeFontFamily"] = own;
			a_into[Marks.Font] = own;
			foreach (var key in new[] { "UiFont", "PlainFont", "HeadFont", "MonoFont" }) {
				if (a_into[key] is System.Windows.Media.FontFamily font) {
					a_into[key] = Family(font.Source, true);
				}
			}
		}
	}

	// A font of the window by its names. Where none of them is there, WPF sends each kind of letter to the font Windows has for it: on Linux the
	// blank that holds "53 min" together, and every Chinese, Japanese and Korean letter, was an empty box. There the fonts a Linux
	// has stand behind the names
	public static System.Windows.Media.FontFamily Family(string a_names, bool a_linux) => new(a_linux ? a_names + OnLinux : a_names);

	const string OnLinux = ", Arial, Tahoma, Noto Sans CJK JP, Noto Sans CJK KR, Noto Sans CJK SC, Source Han Sans, WenQuanYi Micro Hei, WenQuanYi Zen Hei, NanumGothic, IPAGothic, TakaoPGothic, DejaVu Sans";

	protected override void OnStartup(StartupEventArgs a_e)
	{
		base.OnStartup(a_e);
		Symbols(Resources, Wine.Here);
		// with no window of its own (the off-screen pictures; a command never comes this far - Program.Main) an error ends the
		// program with exit code 1: a box there would sit on the player's screen with nothing behind it, and the program would
		// wait on it forever
		var headless = a_e.Args is ["--snapshot", _, ..] or ["--page", _];
		Headless = headless;
		DispatcherUnhandledException += (_, e) => {
			LogCrash(e.Exception);
			e.Handled = true;
			if (headless) {
				// said where the command was started too (exit 1 alone reads like a plain refusal); --snapshot / --page never
				// attach to that console, a command already has (a second attach changes nothing)
				ConsoleAttach.ToParent();
				try {
					Console.Error.WriteLine("Something went wrong: " + e.Exception.Message + " (written in crash.txt in the data folder)");
				} catch (IOException) {
				}
				Shutdown(1);
				return;
			}
			// One box at a time. A box keeps the window alive under it, so an error that comes back with every look the window
			// takes (once a second during a run) would open box upon box without end
			if (s_telling) {
				return;
			}
			s_telling = true;
			var text = $"{WindowWords.Word("Something went wrong")}: {e.Exception.Message}\n\n{WindowWords.Word("It is written in crash.txt in the data folder. A run that is going is not affected.")}";
			// the themed box over the window (every pop-up wears the theme); Windows' own box only when the window cannot carry one
			var noWindow = MainWindow is not { IsLoaded: true };
			try {
				if (MainWindow is { IsLoaded: true } owner && Ask.Show(owner, "Something went wrong", text, "Open the data folder", "Close")) {
					_ = MainViewModel.OpenFolder(AppPaths.Data);
				} else if (noWindow) {
					MessageBox.Show(text, Brand.Name, MessageBoxButton.OK, MessageBoxImage.Warning);
				}
			} catch (Exception e2) when (e2 is InvalidOperationException or System.ComponentModel.Win32Exception) {
				MessageBox.Show(text, Brand.Name, MessageBoxButton.OK, MessageBoxImage.Warning);
			} finally {
				s_telling = false;
			}
			// The error came before the window stood (the start itself failed): no window will ever close, so nothing would end
			// the program - it would stay in memory unseen. It ends here, as a start that failed
			if (noWindow) {
				Shutdown(1);
			}
		};
		LogCrashes();
		var args = a_e.Args;
		if (headless) {
			// The pictures' own window is the first one made, so it is the program's main window, and closing a main window ends
			// the program with exit code 0 before the Shutdown below can give its own: a drawing that finds the layout broken (or
			// no setup to draw) would come back as a success. Here only Shutdown ends the program.
			ShutdownMode = ShutdownMode.OnExplicitShutdown;
			// the folder comes first: "--snapshot --states" would draw into a folder called "--states"
			if (args[1].StartsWith("--", StringComparison.Ordinal)) {
				ConsoleAttach.ToParent();
				try {
					Console.Error.WriteLine(args[0] + " needs the folder to draw into first (" + args[0] + " <folder> ...)");
				} catch (IOException) {
				}
				Shutdown(1);
				return;
			}
			Shutdown(args[0] == "--page" ? Page(args[1]) : !Look(args) ? 1 : args.Contains("--states") ? States(args[1]) : Snapshot(args[1]));
			return;
		}
		if (OneWindow.TakenOver(args)) {
			Shutdown(0);
			return;
		}
		// what moves in the window (the bar of a step whose share is not known) is drawn thirty times a second, not sixty: it
		// looks the same and costs half - set before the first animation exists
		System.Windows.Media.Animation.Timeline.DesiredFrameRateProperty.OverrideMetadata(typeof(System.Windows.Media.Animation.Timeline), new FrameworkPropertyMetadata(30));
		// the theme picked last time, before the window is drawn (and the font picked in Settings over every theme's own)
		Theme.Applied += FontPick.Apply;
		Theme.ApplySaved();
		// (what is kept for the window could not be read at the start and is known now: its font and text size are put on)
		UiState.Recovered += () => Current?.Dispatcher.BeginInvoke(() => {
			_ = Theme.ReapplyAsync();
			(Current?.MainWindow?.DataContext as MainViewModel)?.TakeRecovered();
		});
		WindowFrame.PaintEveryWindowOnOpen();
		A11y.NameScrollButtons();
		A11y.HandFocusBackOnClose();
		EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent, new RoutedEventHandler(PanelLoaded));
		var languageProblem = WindowWords.LoadPicked();
		WindowWords.OnEveryWindow();
		A11y.KeepTheKeyboard();
		OnScreen.KeepEveryBox();
		var w = new MainWindow();
		if (Theme.Icon is { } icon) {
			w.Icon = icon;
		}
		MainWindow = w;
		w.Show();
		if (languageProblem != "") {
			w.Say(languageProblem);
		}
		GiveBackSoon();
		For(args);
		OneWindow.Listen(async again => await w.Dispatcher.InvokeAsync(() => {
			if (!w.ComeUp()) {
				return false;
			}
			For(again);
			return true;
		}));

		// started from Mod Organizer's Tools menu, on the profile it shows
		void For(string[] a_args)
		{
			if (a_args.Length == 6 && a_args[0] == "--for-profile" && a_args[2] == "--mo2" && a_args[4] == "--base") {
				w.ShowProfile(a_args[3], a_args[5], a_args[1]);
			}
		}
	}

	// One full collection once the window is up and has settled, and again once a panel was closed. What starting it took (the
	// markup read, the theme's first pass, the first look at every run record) and what a panel held (its page, a run's log) is
	// given back then; left alone it is held until memory runs short, which for an idle window is never (measured: about 6 MB
	// less private memory after the start). Several panels closed in a row are one collection, after the last
	static int s_giveBack;

	static void GiveBackSoon()
	{
		var asked = Interlocked.Increment(ref s_giveBack);
		_ = Task.Run(async () => {
			await Task.Delay(TimeSpan.FromSeconds(8)).ConfigureAwait(false);
			if (asked != Volatile.Read(ref s_giveBack)) {
				return;
			}
			System.Runtime.GCSettings.LargeObjectHeapCompactionMode = System.Runtime.GCLargeObjectHeapCompactionMode.CompactOnce;
			GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, true, true);
		});
	}

	static void PanelLoaded(object a_s, RoutedEventArgs a_e)
	{
		if (a_s is Window w && w != Current?.MainWindow) {
			w.Closed -= PanelClosed;
			w.Closed += PanelClosed;
		}
	}

	static void PanelClosed(object? a_s, EventArgs a_e) => GiveBackSoon();

	// What the window remembers is written before the process ends. A window that closes has done that already, away from
	// its own thread and waited for (MainWindow.OnClosing): nothing is left here then, and nothing is written. Only an end
	// that passes the window by (Windows logging off, a start that failed) still finds something to write - written here,
	// in place, since a task left behind would end with the process before its write
	protected override void OnExit(ExitEventArgs a_e)
	{
		// (a setup still being written runs on a worker and needs nothing of this thread: waited for, never left to end with
		// the process; it says itself when it could not write)
		try {
			MainViewModel.PendingSetupSave.Wait(TimeSpan.FromSeconds(30));
		} catch (AggregateException) {
		}
		// (a window that closed the usual way has written on a worker, and tried once more there: nothing is written here
		// then, on the window's thread - this write is for an end that passed the closing window by)
		if (!UiState.WrittenAtClose && UiState.Unsaved) {
			UiState.Save();
		}
		base.OnExit(a_e);
	}

	static void Pump(Window a_w, int a_ms)
	{
		var waited = System.Diagnostics.Stopwatch.StartNew();
		while (waited.ElapsedMilliseconds < a_ms) {
			a_w.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Background);
			Thread.Sleep(30);
		}
	}

	// each window as it is drawn, and the picture's name (the tests look over its names, colors and sizes)
	public static Action<Window, string>? Drawn { get; set; }

	// a window's content drawn into <a_dir>\<a_name>.png (never shown on screen)
	static void Picture(Window a_win, string a_dir, string a_name)
	{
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

	static Window ShowBox(MainWindow a_w, RunPreview a_preview)
	{
		var box = Ask.Make(a_w, "What this run will do", string.Join("\n", a_preview.Lines(k => MainViewModel.DemoMinutes.TryGetValue(k, out var m) ? TimeSpan.FromMinutes(m) : null, WindowWords.F, MainViewModel.Took)),
			"Start the run", "Not now", _ => { });
		box.ShowActivated = false;
		box.WindowStartupLocation = WindowStartupLocation.Manual;
		box.Left = -30000;
		box.Top = -30000;
		box.Show();
		Pump(box, 600);
		return box;
	}

	// the mod page's pictures, drawn off screen for the made-up setup the data folder holds: the steps, a run going (and the whole of it,
	// a frame for each step, for a GIF), a guided step, past runs with a log, the preview, and the page's features one by one
	static int Page(string a_dir)
	{
		Directory.CreateDirectory(a_dir);
		Theme.Apply(Theme.Default, false);
		var w = new MainWindow { ShowActivated = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual, Left = -30000, Top = -30000 };
		w.Show();
		Pump(w, 2500);
		// the pictures show a setup's steps: with none in the data folder they would be empty
		if ((w.DataContext as MainViewModel)?.SelectedSetup == null) {
			w.Close();
			// said where the command was started (--page never attached to that console before this line)
			ConsoleAttach.ToParent();
			try {
				Console.Error.WriteLine("no setup in the data folder - make one (New setup), then draw the pictures again");
			} catch (IOException) {
			}
			return 1;
		}
		var name = (w.DataContext as MainViewModel)!.SelectedSetup!.Name;
		w.DemoReady();
		Pump(w, 600);
		Picture(w, a_dir, "1 the steps");
		// the whole run, step by step: ready, each step at work, finished
		w.DemoTab("log");
		var order = (w.DataContext as MainViewModel)!.Steps.Where(s => s.On).Select(s => s.Key).ToList();
		for (var frame = 0; frame < order.Count + 2; ++frame) {
			if (frame == 0) {
				w.DemoReady();
			} else if (frame <= order.Count) {
				w.DemoAt(order[frame - 1]);
			} else {
				w.DemoEnded(false);
			}
			Pump(w, 400);
			Picture(w, a_dir, $"run frame {frame:00}");
		}
		w.Demo(false, 2);
		Pump(w, 400);
		Picture(w, a_dir, "2 a run going");
		w.Demo(true);
		Pump(w, 600);
		Picture(w, a_dir, "3 a guided step");
		// the page's features one by one: a few frames each ("<its name> frame <n>"), made into its GIF by whoever asked for them
		void Frames(string a_name, params Action[] a_frames)
		{
			for (var i = 0; i < a_frames.Length; ++i) {
				a_frames[i]();
				Pump(w, 500);
				Picture(w, a_dir, $"{a_name} frame {i:00}");
			}
		}
		var vm = (MainViewModel)w.DataContext;
		w.DemoReady();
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
		Frames("a failed step", () => w.Demo(false, 9), () => w.DemoEnded(true), () => w.DemoEnded(false, "dyndolod"));
		w.DemoEnded(false);
		Pump(w, 600);
		Picture(w, a_dir, "6 a run finished");
		w.DemoReady();
		w.DemoTab("plan");
		for (var kept = 0; kept <= MainViewModel.DemoTools.Length; ++kept) {
			var tools = w.DemoToolsKept(kept);
			tools.ShowActivated = false;
			tools.WindowStartupLocation = WindowStartupLocation.Manual;
			tools.Left = -30000;
			tools.Top = -30000;
			tools.Show();
			Pump(tools, 600);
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
			w.DemoReady();
			w.DemoHistory(rows);
			var past = w.ShowPanel("history", true);
			Pump(w, 800);
			Picture(past, a_dir, "4 past runs");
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
		var box = ShowBox(w, demo);
		Picture(box, a_dir, "5 preview before a run");
		box.Close();
		// (last: it takes the steps out of the list)
		w.DemoFirstStart();
		w.DemoTab("plan");
		Pump(w, 600);
		Picture(w, a_dir, "7 the first start");
		// no settings picture: its foot names the data folder, wherever this copy of the program sits
		w.Close();
		return 0;
	}

	// the look the pictures are asked for in, set before the window is made; false, said, when there is none of that name
	static bool Look(string[] a_args)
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
		ConsoleAttach.ToParent();
		try {
			Console.Error.WriteLine(wrong);
		} catch (IOException) {
		}
		return false;
	}

	static string s_look = Theme.Default;

	// the main window in each of its states, at three sizes
	static int States(string a_dir)
	{
		Directory.CreateDirectory(a_dir);
		File.Delete(Path.Combine(a_dir, ThemeProblemsFile));
		var themeProblems = Theme.Apply(s_look, false);
		var w = new MainWindow { ShowActivated = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual, Left = -30000, Top = -30000 };
		w.Show();
		Pump(w, 2500);
		var vm = (MainViewModel)w.DataContext;
		void Ready()
		{
			vm.Interrupted = "";
			vm.LoadSteps();
			w.DemoReady();
			w.DemoTab("plan");
		}
		foreach (var (name, show) in new (string, Action)[] {
			("a setup, never run", () => { }),
			("a plan with all it can say", () => vm.DemoFullPlan()),
			("a setup with no step on", () => {
				foreach (var s in vm.Steps) {
					s.On = false;
				}
				w.DemoReady();
			}),
			("a run going", () => w.Demo(false)),
			("a run going, its log", () => {
				w.Demo(false);
				w.DemoTab("log");
			}),
			("a guided game step", () => w.Demo(true)),
			("the run waits for the player's Mod Organizer", () => w.DemoWaitsOutside()),
			("a run finished", () => w.DemoEnded(false)),
			("a run stopped by a problem", () => w.DemoEnded(true)),
			("an unfinished run found", () => vm.Interrupted = MainViewModel.CutOff(new DateTime(2026, 10, 27, 21, 2, 10), vm.SelectedSetup?.Name ?? "")),
			("Mod Organizer changed", () => vm.Say(WindowWords.Word("Mod Organizer changed: the steps were read again."), "good")),
			("every step hidden but one", () => {
				foreach (var s in vm.Steps.Skip(1)) {
					s.Hidden = true;
				}
				vm.DemoRefreshOld();
			}),
			("first start", () => w.DemoFirstStart()),
		}) {
			foreach (var (size, width, height) in new[] { ("small", w.MinWidth, w.MinHeight), ("usual", 1240.0, 800.0), ("big", 3840.0, 2100.0) }) {
				Ready();
				w.Width = width;
				w.Height = height;
				Pump(w, 200);
				show();
				Pump(w, 400);
				Picture(w, a_dir, name + " - " + size);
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
		ConsoleAttach.ToParent();
		try {
			Console.Error.WriteLine("The theme " + s_look + ": " + string.Join("; ", a_problems));
		} catch (IOException) {
		}
		return 1;
	}

	static int Snapshot(string a_dir)
	{
		Directory.CreateDirectory(a_dir);
		// (an earlier drawing's verdict on the layout is not this one's)
		File.Delete(Path.Combine(a_dir, "layout problems.txt"));
		File.Delete(Path.Combine(a_dir, ThemeProblemsFile));
		// the built-in look exactly as a start with no theme picked lays it out (its accent brushes last, over the Fluent theme's)
		var themeProblems = Theme.Apply(s_look, false);
		var w = new MainWindow { ShowActivated = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual, Left = -30000, Top = -30000 };
		w.Show();
		Pump(w, 2500);
		// every text a drawing shows that no binding fills: the list a language is translated from ("window words.json")
		var words = new SortedSet<string>(StringComparer.Ordinal);
		var translated = WindowWords.Translated;
		void Save(string a_name, Window? a_of = null)
		{
			Picture(a_of ?? w, a_dir, a_name);
			words.UnionWith(WindowWords.Seen(a_of ?? w));
		}
		Save("1 dashboard");
		w.DemoTab("last");
		Pump(w, 300);
		Save("1b dashboard, the last runs");
		w.DemoTab("log");
		Pump(w, 300);
		Save("1c dashboard, the log");
		w.DemoTab("plan");
		var history = w.ShowPanel("history");
		Pump(w, 600);
		Save("2 history", history);
		// the settings: each of its pages in turn
		var settings = w.ShowPanel("settings");
		Pump(w, 600);
		Save("3 settings", settings);
		for (var page = 1; SettingsPanel.ShowPage(page) is { } pageName; ++page) {
			Pump(w, 400);
			Save($"3 settings {page + 1} {pageName.ToLowerInvariant()}", settings);
		}
		// the AI assistant's rows, below the fold of the Advanced page: found through the search, as a player would
		SettingsPanel.Find(WindowWords.Word("AI ASSISTANT"));
		Pump(w, 400);
		Save("3 settings 11 find ai assistant", settings);
		SettingsPanel.Find("");
		Pump(w, 200);
		// the theme gallery: every look as its own card (its themes are read off the window's thread, so it gets a moment)
		var themes = w.ShowPanel("themes");
		Pump(w, 1500);
		Save("3d themes", themes);
		// the log in a window of its own, and the main window with its log hidden there
		var logWindow = w.PopLog();
		Pump(w, 600);
		Save("3e the log in its own window", logWindow);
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
		var box = Ask.Make(w, "What this run will do", string.Join("\n", demo.Lines(k => k == "dyndolod" ? TimeSpan.FromMinutes(24) : k == "synthesis" ? TimeSpan.FromMinutes(2) : null, WindowWords.F, MainViewModel.Took)),
			"Start the run", "Not now", _ => { });
		box.ShowActivated = false;
		box.WindowStartupLocation = WindowStartupLocation.Manual;
		box.Left = -30000;
		box.Top = -30000;
		box.Show();
		Pump(box, 600);
		Save("7 preview before a run", box);
		box.Close();
		// the tools of a setup that has not run yet, each to set up in its own window
		var toolsBox = w.DemoToolsBox();
		toolsBox.ShowActivated = false;
		toolsBox.WindowStartupLocation = WindowStartupLocation.Manual;
		toolsBox.Left = -30000;
		toolsBox.Top = -30000;
		toolsBox.Show();
		Pump(toolsBox, 600);
		Save("7c set up your tools", toolsBox);
		toolsBox.Close();
		// the same box opened from Tools at the top, after a first run: Check, Dry run and Refresh at its foot
		var toolsLater = w.DemoToolsBox(false);
		toolsLater.ShowActivated = false;
		toolsLater.WindowStartupLocation = WindowStartupLocation.Manual;
		toolsLater.Left = -30000;
		toolsLater.Top = -30000;
		toolsLater.Show();
		Pump(toolsLater, 600);
		Save("7c2 tools, from the top of the window", toolsLater);
		toolsLater.Close();
		// a tool's old output used instead of building it again: the box that says what that means for this tool
		var oldBox = w.DemoOldOutputBox();
		oldBox.ShowActivated = false;
		oldBox.WindowStartupLocation = WindowStartupLocation.Manual;
		oldBox.Left = -30000;
		oldBox.Top = -30000;
		oldBox.Show();
		Pump(oldBox, 600);
		Save("7d use its old output", oldBox);
		oldBox.Close();
		// ... and the steps with one of them set so
		w.DemoUsesOld("dyndolod", true);
		Pump(w, 300);
		Save("7e a step that uses its old output");
		w.DemoUsesOld("dyndolod", false);
		Pump(w, 200);
		// a step the player hid: gone from the list, then greyed with "Show hidden steps" ticked
		w.DemoHidden("synthesis", true, false);
		Pump(w, 300);
		Save("7f a hidden step");
		w.DemoHidden("synthesis", true, true);
		Pump(w, 300);
		Save("7g hidden steps shown");
		w.DemoHidden("synthesis", false, false);
		Pump(w, 200);
		// the smallest window the program allows: nothing may be cut off there
		w.Width = w.MinWidth;
		w.Height = w.MinHeight;
		Pump(w, 600);
		Save("4 smallest window");
		// The smallest window with more findings than fit, its log hidden and shown: the run's own card keeps its room - START
		// in view, or one scroll away. Checked by measure too, not only by eye: a START squeezed out fails the whole job
		var squeezed = new List<string>();
		w.DemoFindings(16);
		w.DemoTab("plan");
		Pump(w, 600);
		Save("4b smallest window, many findings");
		if (w.RunControlsProblem() is { } hidden) {
			squeezed.Add("the smallest window, the plan, many findings: " + hidden);
		}
		w.DemoTab("log");
		Pump(w, 600);
		Save("4c smallest window, the log");
		if (w.RunControlsProblem() is { } shown) {
			squeezed.Add("the smallest window, the log: " + shown);
		}
		w.DemoFindings(0);
		w.Width = 1240;
		w.Height = 800;
		w.Demo(false);
		Pump(w, 600);
		Save("5 a run going");
		// the compact view of that run, and the command box with a few letters typed
		var compact = w.ShowCompact();
		compact.ShowActivated = false;
		compact.ShowInTaskbar = false;
		compact.WindowStartupLocation = WindowStartupLocation.Manual;
		compact.Left = -30000;
		compact.Top = -30000;
		compact.Show();
		Pump(compact, 600);
		Save("5b the compact view", compact);
		compact.Close();
		var commands = w.DemoCommandBox("set");
		commands.ShowActivated = false;
		commands.WindowStartupLocation = WindowStartupLocation.Manual;
		commands.Left = -30000;
		commands.Top = -30000;
		commands.Show();
		Pump(commands, 600);
		Save("5c the command box", commands);
		commands.Close();
		w.Demo(true);
		Pump(w, 600);
		Save("6 a guided step");
		// the same run in some of the shipped themes, a dark and a light one among them: what a theme reaches (drawn while the
		// made-up setup still has its steps - the first start below has none)
		foreach (var theme in new[] { Theme.BlackAndGold, "Midnight", "Paper", Theme.ColorBlind }) {
			var shownWith = Theme.Apply(theme, false);
			Pump(w, 800);
			Save("8 a run going - " + theme + (shownWith.Count > 0 ? " - with problems" : ""));
		}
		Theme.Apply(s_look, false);
		Pump(w, 400);
		w.Demo(true);
		Pump(w, 300);
		// the run waits on the player's own Mod Organizer: its band without a Done button
		w.DemoWaitsOutside();
		Pump(w, 600);
		Save("6b the run waits for you");
		// a run that ended, with its summary: finished, and stopped by a problem (that one in the smallest window too)
		w.DemoEnded(false);
		Pump(w, 600);
		Save("9 a run finished");
		w.DemoEnded(true);
		Pump(w, 600);
		Save("9b a run stopped by a problem");
		w.Width = w.MinWidth;
		w.Height = w.MinHeight;
		Pump(w, 600);
		Save("9d a run stopped, smallest window");
		if (w.LogHeadProblem() is { } ended) {
			squeezed.Add("a run stopped, the smallest window: " + ended);
		}
		// the first start, step by step, in the smallest window and at its usual size
		w.DemoFirstStart();
		w.DemoTab("plan");
		Pump(w, 600);
		Save("9e first start, smallest window");
		w.Width = 1240;
		w.Height = 800;
		Pump(w, 600);
		Save("9c first start");
		// a dry run that would be refused: each reason with what to do
		var dry = new DryRunReport { SetupFile = "", SetupName = "My Profile", Preview = demo };
		dry.Refusals.Add(("", "the game is running (SkyrimSE.exe) - close it first"));
		dry.Refusals.Add(("dyndolod", "DynDOLOD is not in Expert mode (its settings file, Expert=1) - Tool Runner needs its Expert window to start it"));
		dry.Notes.Add(("", "Mod Organizer is open - the run will close it"));
		var dryBox = Ask.Make(w, "Dry run - nothing is started", string.Join("\n", dry.Lines(k => k == "dyndolod" ? TimeSpan.FromMinutes(24) : null, WindowWords.F, MainViewModel.Took)), "Close", null, _ => { });
		dryBox.ShowActivated = false;
		dryBox.WindowStartupLocation = WindowStartupLocation.Manual;
		dryBox.Left = -30000;
		dryBox.Top = -30000;
		dryBox.Show();
		Pump(dryBox, 600);
		Save("7b a dry run that would be refused", dryBox);
		dryBox.Close();
		// what a setup starts on this PC, asked about once before its first run from the window
		var startsBox = w.StartsBox("My Profile", [@"Mod Organizer: D:\Games\Mod Organizer 2\ModOrganizer.exe", @"a command before each run: ""D:\Tools\copy my saves.cmd"" --quiet",
			@"xLODGen (exe): D:\Games\Tools\xLODGen\xLODGenx64.exe", @"TexGen (exe): D:\Games\Tools\DynDOLOD\TexGenx64.exe", @"DynDOLOD (exe): D:\Games\Tools\DynDOLOD\DynDOLODx64.exe",
			@"Pandora (exe): D:\Games\Tools\Pandora\Pandora Behaviour Engine+.exe", @"a command after each run: ""D:\Tools\tell me.cmd"""], _ => { });
		startsBox.ShowActivated = false;
		startsBox.WindowStartupLocation = WindowStartupLocation.Manual;
		startsBox.Left = -30000;
		startsBox.Top = -30000;
		startsBox.Show();
		Pump(startsBox, 600);
		Save("7h what a setup starts", startsBox);
		startsBox.Close();
		// New setup as it opens, with its Import button
		Window NewBox(string a_name, (string Exe, string? Instance, string Profile)? a_for)
		{
			var box = NewSetupDialog.Build(w, (_, _) => { }, a_for);
			box.ShowActivated = false;
			box.WindowStartupLocation = WindowStartupLocation.Manual;
			box.Left = -30000;
			box.Top = -30000;
			box.Show();
			Pump(box, 600);
			Save(a_name, box);
			return box;
		}
		// the same with a Vortex picked that has no extension of this program's yet (a made-up one)
		var noVortex = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "Tool Runner picture " + Guid.NewGuid().ToString("N")[..8])).FullName;
		File.WriteAllText(Path.Combine(noVortex, "Vortex.exe"), "");
		NewBox("9g new setup, Vortex", (Path.Combine(noVortex, "Vortex.exe"), noVortex, "")).Close();
		Directory.Delete(noVortex, true);
		var newBox = NewBox("9f new setup", null);
		newBox.Close();
		// the window in a shipped language whose words run long: nothing may be cut off or overlap. Taken last: the labels it
		// sets stay German, and no English picture or window word may come after it
		if (WindowWords.ShippedText("Deutsch") is { } de && WindowWords.Read(de, out _) is { } german) {
			WindowWords.Use(german, "Deutsch");
			// the first start's picture emptied the step list: the setup's steps read again, as picking it does
			(w.DataContext as MainViewModel)?.LoadSteps();
			// (a text the code gives a button is worked out again: the old-output button's words - before the made-up run, since
			// working it out shows the card as ready)
			w.DemoUsesOld("dyndolod", false);
			w.Demo(false);
			w.SayFooter();
			// (the status lights' words are asked for again: a light whose state does not change would keep its English words)
			(w.DataContext as MainViewModel)?.Repaint();
			WindowWords.Tree(w);
			Pump(w, 600);
			// (pictures only: what a German drawing shows never goes into the window words, which list the English)
			Picture(w, a_dir, "10 a run going - Deutsch");
			var deSettings = w.ShowPanel("settings", true);
			WindowWords.Tree(deSettings);
			Pump(w, 600);
			Picture(deSettings, a_dir, "10b settings - Deutsch");
			// a step's settings picked after Settings opened (drawn then, so walked into the language then): labels, defaults
			if (SettingsPanel.ShowStep("dyndolod")) {
				Pump(w, 600);
				Picture(deSettings, a_dir, "10c settings, a step - Deutsch");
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
			ConsoleAttach.ToParent();
			try {
				Console.Error.WriteLine("The window's layout: " + string.Join("; ", squeezed));
			} catch (IOException) {
			}
			return 1;
		}
		return themeVerdict;
	}
}
