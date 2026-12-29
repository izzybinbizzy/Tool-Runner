// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
using System.Windows;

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
				ConsoleAttach.Say("Something went wrong: " + e.Exception.Message + " (written in crash.txt in the data folder)");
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
				ConsoleAttach.Say(args[0] + " needs the folder to draw into first (" + args[0] + " <folder> ...)");
				Shutdown(1);
				return;
			}
			Shutdown(args[0] == "--page" ? Pictures.Page(args[1]) : !Pictures.Look(args) ? 1 : args.Contains("--states") ? Pictures.States(args[1]) : Pictures.Snapshot(args[1]));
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
}
