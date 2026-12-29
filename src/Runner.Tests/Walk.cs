// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
using System.IO;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using ToolRunner;
using ToolRunner.Steps;

namespace ToolRunner.Tests;

// "-walk": the program itself with its window open, and a player beside it who presses, ticks and types in it by the names on it. What each
// press comes to is looked up where it counts: in the files on the disk. (Its data folder is these tests' own, beside their program)
public static partial class Program
{
	// what one control says it is: its name for a screen reader, without the mark of its key
	static string SaidName(DependencyObject a_o)
	{
		var name = AutomationProperties.GetName(a_o);
		if (name.Length == 0) {
			name = a_o switch {
				MenuItem m => m.Header?.ToString() ?? "",
				ContentControl { Content: string s } => s,
				UIElement u => UIElementAutomationPeer.CreatePeerForElement(u)?.GetName() ?? "",
				_ => "",
			};
		}
		return name.Replace("_", "", StringComparison.Ordinal);
	}

	sealed class Walker(string a_data)
	{
		public string Data { get; } = a_data;
		public string Setups => Path.Combine(Data, "Setups");
		public List<string> Wrong { get; } = [];
		public int Presses { get; private set; }
		static System.Windows.Threading.Dispatcher Ui => Application.Current.Dispatcher;

		public static T On<T>(Func<T> a_do) => Ui.Invoke(a_do, System.Windows.Threading.DispatcherPriority.Background);
		public static void On(Action a_do) => Ui.Invoke(a_do, System.Windows.Threading.DispatcherPriority.Background);

		public void Is(bool a_right, string a_what)
		{
			if (!a_right) {
				a_what = a_what.Replace("\r", "", StringComparison.Ordinal);
				Wrong.Add(a_what);
				Console.WriteLine("WRONG  " + a_what);
			}
		}

		// (five seconds and more are for something that has to come: the runs this window starts are programs of their own, and on a full PC
		// they get next to nothing of it for minutes. Less is for something that may well not)
		public static bool Until(Func<bool> a_so, double a_seconds = 20)
		{
			for (var sw = System.Diagnostics.Stopwatch.StartNew(); InTime(sw.Elapsed, TimeSpan.FromSeconds(a_seconds < 5 ? a_seconds : 300)); Thread.Sleep(40)) {
				if (a_so()) {
					return true;
				}
			}
			return a_so();
		}

		public static void Must(bool a_so, Func<string> a_else)
		{
			if (!a_so) {
				throw new InvalidOperationException(a_else());
			}
		}

		static List<Window> Open() => On(() => Application.Current.Windows.OfType<Window>().Where(w => w.IsVisible).ToList());

		public static string Titles() => On(() => string.Join(" | ", Application.Current.Windows.OfType<Window>().Where(w => w.IsVisible).Select(w => w.Title)));

		// the window of that title, waited for
		public static Window Box(string a_title)
		{
			Window? found = null;
			Must(Until(() => (found = Open().LastOrDefault(w => On(() => w.Title == a_title && w.IsLoaded))) != null), () => $"no window \"{a_title}\" - open: {Titles()}; the main window says: {Message()}");
			return found!;
		}

		public static bool Gone(Window a_w) => Until(() => On(() => !a_w.IsVisible));

		public static Window Home() => On(() => Application.Current.MainWindow!);
		public static ToolRunner.App.MainViewModel Model() => On(() => (ToolRunner.App.MainViewModel)Application.Current.MainWindow!.DataContext);
		public static string Message() => On(() => ((ToolRunner.App.MainViewModel)Application.Current.MainWindow!.DataContext).Message);

		public static List<T> All<T>(Window a_w) where T : FrameworkElement => On(() => Visuals(a_w).OfType<T>().Where(e => e.IsVisible).ToList());

		public static T Find<T>(Window a_w, string a_name) where T : FrameworkElement
		{
			T? found = null;
			Must(Until(() => (found = On(() => Visuals(a_w).OfType<T>().FirstOrDefault(e => e.IsVisible && SaidName(e) == a_name))) != null), () => $"no {typeof(T).Name} \"{a_name}\" in \"{On(() => a_w.Title)}\" - there: {On(() => string.Join(" | ", Visuals(a_w).OfType<T>().Where(e => e.IsVisible).Select(SaidName)))}");
			return found!;
		}

		public static string Words(Window a_w) => On(() => string.Join("\n", Visuals(a_w).OfType<TextBlock>().Where(t => t.IsVisible).Select(Program.Words)));

		// pressed as a screen reader presses it: only what is on can be, and what it opens is not waited for
		public void Press(ButtonBase a_button)
		{
			++Presses;
			Must(Until(() => On(() => a_button.IsEnabled)), () => $"\"{On(() => SaidName(a_button))}\" stays off");
			_ = Ui.BeginInvoke(() => {
				var peer = UIElementAutomationPeer.CreatePeerForElement(a_button);
				if (peer.GetPattern(PatternInterface.Invoke) is System.Windows.Automation.Provider.IInvokeProvider press) {
					press.Invoke();
				} else if (peer.GetPattern(PatternInterface.Toggle) is System.Windows.Automation.Provider.IToggleProvider toggle) {
					toggle.Toggle();
				}
			});
			try {
				On(() => { });
			} catch (TaskCanceledException) {
				// (that press ended the program)
			}
		}

		public void Press(Window a_w, string a_name) => Press(Find<ButtonBase>(a_w, a_name));

		// a line of a menu (the setup's, a step's): run as the menu runs it
		public void Choose(ContextMenu a_menu, string a_name)
		{
			++Presses;
			_ = Ui.BeginInvoke(() => {
				var item = a_menu.Items.OfType<MenuItem>().Single(m => SaidName(m) == a_name);
				item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent, item));
			});
			On(() => { });
		}

		public static void Type(Window a_w, string a_name, string a_text)
		{
			var box = Find<TextBox>(a_w, a_name);
			On(() => {
				box.Focus();
				box.Text = a_text;
			});
		}

		public static void Leave(Window a_w, string a_name)
		{
			var box = Find<TextBox>(a_w, a_name);
			On(() => box.RaiseEvent(new RoutedEventArgs(UIElement.LostFocusEvent, box)));
		}

		// a key pressed with that control in hand
		public static void Key(UIElement a_on, System.Windows.Input.Key a_key) => On(() => {
			var source = PresentationSource.FromVisual(a_on)!;
			foreach (var e in new[] { System.Windows.Input.Keyboard.PreviewKeyDownEvent, System.Windows.Input.Keyboard.KeyDownEvent }) {
				var press = new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice, source, 0, a_key) { RoutedEvent = e };
				a_on.RaiseEvent(press);
				if (press.Handled) {
					break;
				}
			}
		});

		public void Section(string a_name, Action a_do)
		{
			var sw = System.Diagnostics.Stopwatch.StartNew();
			var before = Wrong.Count;
			try {
				a_do();
			} catch (Exception e) when (e is not OutOfMemoryException) {
				Is(false, $"{a_name}: {e.Message}");
			}
			if (Application.Current == null || Ui.HasShutdownStarted) {
				Console.WriteLine($"{(Wrong.Count == before ? "right" : "WRONG")}  {a_name}  ({sw.Elapsed.TotalSeconds:0.0} s)");
				return;
			}
			// (a box a section left open would stand over the next one)
			foreach (var w in Open().Where(w => On(() => w != Application.Current.MainWindow)).Reverse()) {
				_ = Ui.BeginInvoke(w.Close);
				Gone(w);
			}
			Console.WriteLine($"{(Wrong.Count == before ? "right" : "WRONG")}  {a_name}  ({sw.Elapsed.TotalSeconds:0.0} s)");
		}
	}

	static int Walk(string[] a_parts)
	{
		var data = ToolRunner.App.AppPaths.Data;
		if (Directory.Exists(data) && Directory.EnumerateFileSystemEntries(data).Any(f => Path.GetFileName(f) != "Runs")) {
			Console.WriteLine($"-walk wants a data folder nobody used yet: {data}");
			return 2;
		}
		// (the window starts its runs as its own program, which is this one: it is then the engine, with the tools of this walk)
		Environment.SetEnvironmentVariable(WalkVariable, "1");
		Environment.SetEnvironmentVariable("ToolRunnerLockScope", $" walk {Environment.ProcessId}");
		WalkTools();
		using var f = new FakeMo2();
		foreach (var other in new[] { "Other", "Third" }.Select(p => Path.Combine(f.Instance, "profiles", p))) {
			Directory.CreateDirectory(other);
			foreach (var file in Directory.GetFiles(f.ProfileDir)) {
				File.Copy(file, Path.Combine(other, Path.GetFileName(file)));
			}
		}
		foreach (var tool in new[] { "TexGenx64.exe", "DynDOLODx64.exe", "xLODGenx64.exe", "Pandora Behaviour Engine+.exe" }) {
			Directory.CreateDirectory(Path.Combine(f.Root, "Tools", "DynDOLOD"));
			File.WriteAllText(Path.Combine(f.Root, "Tools", "DynDOLOD", tool), "");
		}
		var w = new Walker(data);
		var ended = -1;
		var shown = new Thread(() => ended = ToolRunner.App.Program.Main([]));
		shown.SetApartmentState(ApartmentState.STA);
		shown.Start();
		Walker.Must(Walker.Until(() => Application.Current != null && Walker.On(() => Application.Current.MainWindow is { IsLoaded: true }), 60), () => "the window did not open");
		Thread.Sleep(1500);
		w.Section("a first setup", () => WalkNewSetup(w, f));
		w.Section("a setup copied and renamed", () => WalkCopyAndRename(w));
		w.Section("the steps", () => WalkSteps(w));
		bool Asked(string a_part) => a_parts.Length == 0 || a_parts.Contains(a_part);
		if (Asked("settings")) {
			w.Section("every setting changed, saved and changed back", () => WalkSettings(w));
		}
		var rest = Asked("rest");
		void Part(string a_name, Action a_walk, bool a_files = false)
		{
			// (Windows opens its box to pick a file only where a screen belongs to it: "-walk files" there, the others anywhere)
			if (a_files ? rest && Environment.UserInteractive || a_parts.Contains("files") : rest) {
				w.Section(a_name, a_walk);
			} else if (rest) {
				Console.WriteLine($"NOT RUN  {a_name}: no file box opens here");
			}
		}
		Part("settings not saved yet", () => WalkUnsaved(w));
		Part("shared and brought in", () => WalkShare(w, f), true);
		Part("looks, log, compact view, commands", () => WalkAround(w));
		Part("the tools set up one after the other", () => WalkToolByTool(w));
		Part("runs", () => WalkRuns(w, f));
		Part("a run that waits, one that dies, parts of a run, an old output", () => WalkPartRuns(w, f));
		Part("the log's own window, a bug report, old backups", () => WalkRecords(w));
		Part("another profile, a damaged setup, a change in Mod Organizer", () => WalkOthers(w, f));
		Part("an add-on, the Tools menu, language and font", () => WalkExtras(w, f), true);
		Part("the program started again", () => WalkAgain(w, f));
		// (each of these ends the program: asked for by its name)
		if (a_parts.Contains("moves")) {
			w.Section("the data kept in the user's app data", () => WalkDataMoves(w, shown));
		} else if (a_parts.Contains("removes")) {
			w.Section("the data removed", () => WalkDataGoes(w, shown));
		}
		if (File.Exists(Path.Combine(data, "crash.txt"))) {
			w.Is(false, "crash.txt: " + File.ReadAllText(Path.Combine(data, "crash.txt")));
		}
		if (shown.IsAlive) {
			_ = Application.Current.Dispatcher.BeginInvoke(() => Application.Current.MainWindow!.Close());
		}
		w.Is(shown.Join(TimeSpan.FromMinutes(5)) && ended == 0, $"the window closes and the program ends ({ended})");
		Console.WriteLine($"{w.Presses} presses, {w.Wrong.Count} wrong");
		if (!shown.Join(0)) {
			Environment.Exit(1);
		}
		return w.Wrong.Count == 0 ? 0 : 1;
	}

	static void WalkNewSetup(Walker a_w, FakeMo2 f)
	{
		Window Box()
		{
			a_w.Press(Walker.Home(), "New setup");
			return Walker.Box("New setup");
		}
		var box = Box();
		// another Mod Organizer first: the name of its profile is not the setup's once this one is typed over it
		using var other = new FakeMo2();
		Directory.Move(other.ProfileDir, Path.Combine(Path.GetDirectoryName(other.ProfileDir)!, "Elsewhere"));
		Walker.Type(box, "The mod manager's program (ModOrganizer.exe or Vortex.exe)", other.Exe);
		Walker.Leave(box, "The mod manager's program (ModOrganizer.exe or Vortex.exe)");
		a_w.Is(Walker.Until(() => Walker.On(() => Walker.Find<TextBox>(box, "Setup name").Text) == "Elsewhere"), "named after the only profile there: " + Walker.On(() => Walker.Find<TextBox>(box, "Setup name").Text));
		// (whatever Mod Organizer this PC has open or installed is the box's first guess: written over)
		Walker.Type(box, "The mod manager's program (ModOrganizer.exe or Vortex.exe)", "\"" + f.Exe + "\"");
		Walker.Leave(box, "The mod manager's program (ModOrganizer.exe or Vortex.exe)");
		a_w.Is(Walker.Until(() => Walker.Words(box).Contains("Found 3 profile(s)", StringComparison.Ordinal)), "its profiles are read: " + Walker.Words(box));
		var profile = Walker.Find<ComboBox>(box, "Profile");
		a_w.Is(Walker.On(() => profile.SelectedItem as string) == "Test", "the profile Mod Organizer shows is picked");
		a_w.Is(Walker.On(() => Walker.Find<TextBox>(box, "Setup name").Text) == "Test", "and names the setup");
		// the tools beside it: found, and put into Mod Organizer's list
		a_w.Press(box, "Find the tools ...");
		a_w.Is(Walker.Until(() => Walker.Words(box).Contains("tool(s) not found", StringComparison.Ordinal)), "the tools are looked for: " + Walker.Words(box));
		var add = Walker.All<Button>(box).SingleOrDefault(b => Walker.On(() => SaidName(b)).StartsWith("Add the ", StringComparison.Ordinal));
		a_w.Is(add != null, "found tools can be added: " + Walker.Words(box));
		// (and be seen without turning the wheel: the button in sight, the found ones right below it)
		a_w.Is(add != null && Walker.On(() => {
			for (DependencyObject? up = add; up != null; up = System.Windows.Media.VisualTreeHelper.GetParent(up)) {
				if (up is ScrollViewer { ActualHeight: < 260 } view) {
					return add.TransformToAncestor(view).Transform(new Point(0, add.ActualHeight)).Y <= view.ActualHeight && view.VerticalOffset == 0;
				}
			}
			return false;
		}), "the button that adds them is in sight");
		if (add != null) {
			a_w.Press(add);
			a_w.Is(Walker.Until(() => Walker.Words(box).Contains("Added to Mod Organizer's list:", StringComparison.Ordinal)), "added: " + Walker.Words(box));
			var ini = File.ReadAllText(Path.Combine(f.Instance, "ModOrganizer.ini"));
			a_w.Is(ini.Contains("TexGenx64.exe", StringComparison.Ordinal) && ini.Contains("DynDOLODx64.exe", StringComparison.Ordinal) && ini.Contains("skse64_loader.exe", StringComparison.Ordinal), "written beside what stood there: " + ini);
		}
		// another Mod Organizer typed and Enter pressed in its field: never a setup of that one with the instance and profile read from the one before
		using (var g = new FakeMo2()) {
			Walker.Type(box, "The mod manager's program (ModOrganizer.exe or Vortex.exe)", g.Exe);
			a_w.Press(box, "Make the setup");
			a_w.Is(Walker.Until(() => Walker.Words(box).Contains("Found 1 profile(s)", StringComparison.Ordinal), 5) && Walker.On(() => box.IsVisible), "the one typed is read and shown first: " + Walker.Words(box));
			a_w.Is(!Directory.Exists(a_w.Setups) || Directory.GetFiles(a_w.Setups, "*.json").Length == 0, "and no setup is made of the two");
			Walker.Type(box, "The mod manager's program (ModOrganizer.exe or Vortex.exe)", f.Exe);
			Walker.Leave(box, "The mod manager's program (ModOrganizer.exe or Vortex.exe)");
			a_w.Is(Walker.Until(() => Walker.Words(box).Contains("Found 3 profile(s)", StringComparison.Ordinal)), "and back to the first");
		}
		// no program named at all: the press says what is missing
		Walker.Type(box, "The mod manager's program (ModOrganizer.exe or Vortex.exe)", "");
		a_w.Press(box, "Make the setup");
		a_w.Is(Walker.Until(() => Walker.Words(box).Contains("Pick Mod Organizer, a profile and a name", StringComparison.Ordinal), 5) && Walker.On(() => box.IsVisible), "an empty program: " + Walker.Words(box));
		Walker.Type(box, "The mod manager's program (ModOrganizer.exe or Vortex.exe)", f.Exe);
		Walker.Leave(box, "The mod manager's program (ModOrganizer.exe or Vortex.exe)");
		_ = Walker.Until(() => Walker.On(() => Walker.Find<ComboBox>(box, "Profile").SelectedItem as string) == "Test");
		// names no setup can have, and a pattern that would put every output into one mod: refused with a word, nothing written
		foreach (var (name, pattern, words) in new[] { ("", "{output}", "a profile and a name"), ("con", "{output}", "cannot be a setup's name"), ("Fine", "All of it", "need {output} in them") }) {
			Walker.Type(box, "Setup name", name);
			Walker.Type(box, "Output mod names ({output} and {profile} are filled in)", pattern);
			a_w.Press(box, "Make the setup");
			a_w.Is(Walker.Until(() => Walker.Words(box).Contains(words, StringComparison.Ordinal), 5), $"\"{name}\", \"{pattern}\": {Walker.Words(box)}");
		}
		a_w.Is(!Directory.Exists(a_w.Setups) || Directory.GetFiles(a_w.Setups, "*.json").Length == 0, "nothing written for any of them");
		Walker.Type(box, "Setup name", "First");
		Walker.Type(box, "Output mod names ({output} and {profile} are filled in)", "{output} of {profile}");
		a_w.Press(box, "Make the setup");
		a_w.Is(Walker.Gone(box), "made, and the box closes: " + Walker.Words(box));
		var file = Path.Combine(a_w.Setups, "First.json");
		a_w.Is(Walker.Until(() => File.Exists(file)) && File.ReadAllText(file) is var made && made.Contains("TexGen Output of Test", StringComparison.Ordinal) && made.Contains("\"dyndolod\"", StringComparison.Ordinal), "its file: " + (File.Exists(file) ? File.ReadAllText(file) : "none"));
		a_w.Is(Walker.Until(() => Walker.Model().Setup?.Name == "First"), "and the window shows it");
		Thread.Sleep(500);
		// the same name again: asked, and kept when told to
		var before = File.ReadAllBytes(file);
		foreach (var (answer, same) in new[] { ("Keep it", true), ("Replace", false) }) {
			// (what the setup was made for is what the box starts with)
			box = Box();
			Walker.Type(box, "The mod manager's program (ModOrganizer.exe or Vortex.exe)", f.Exe);
			Walker.Leave(box, "The mod manager's program (ModOrganizer.exe or Vortex.exe)");
			_ = Walker.Until(() => Walker.Words(box).Contains("Found 3 profile(s)", StringComparison.Ordinal));
			Walker.Type(box, "Setup name", "First");
			a_w.Press(box, "Make the setup");
			a_w.Press(Walker.Box("Replace that setup?"), answer);
			if (same) {
				Thread.Sleep(700);
				a_w.Is(Walker.On(() => box.IsVisible), "kept: the box stays for another name");
				a_w.Press(box, "Cancel");
			}
			a_w.Is(Walker.Gone(box), "the box closes");
			a_w.Is(before.AsSpan().SequenceEqual(File.ReadAllBytes(file)) == same, answer + ": the file " + (same ? "is as it was" : "is the new one"));
		}
		a_w.Is(Directory.Exists(Path.Combine(a_w.Data, "Setup backups")) && Directory.GetFiles(Path.Combine(a_w.Data, "Setup backups"), "*", SearchOption.AllDirectories).Any(c => before.AsSpan().SequenceEqual(File.ReadAllBytes(c))), "the replaced one is kept as a copy");
	}

	// the setup's own menu, on the list of setups
	static ContextMenu SetupMenu() => Walker.On(() => Visuals(Application.Current.MainWindow!).OfType<FrameworkElement>().Select(e => e.ContextMenu).OfType<ContextMenu>().First(m => m.Items.OfType<MenuItem>().Any(i => SaidName(i) == "Copy this setup ...")));

	static ContextMenu StepMenu() => Walker.On(() => Visuals(Application.Current.MainWindow!).OfType<FrameworkElement>().Select(e => e.ContextMenu).OfType<ContextMenu>().First(m => m.Items.OfType<MenuItem>().Any(i => SaidName(i) == "Run only this step")));

	static void WalkCopyAndRename(Walker a_w)
	{
		var first = Path.Combine(a_w.Setups, "First.json");
		var was = File.ReadAllBytes(first);
		a_w.Choose(SetupMenu(), "Copy this setup ...");
		var box = Walker.Box("Copy this setup");
		// a name that is taken, whatever its letters, and one no file can have
		foreach (var bad in new[] { "first", "a/b", "", "nul", "x." }) {
			Walker.Type(box, "Copy this setup", bad);
			a_w.Press(box, "Make the copy");
			Thread.Sleep(400);
			a_w.Is(Walker.On(() => box.IsVisible), $"\"{bad}\" is not taken");
		}
		a_w.Is(Directory.GetFiles(a_w.Setups, "*.json").Length == 1, "nothing made of them: " + string.Join(", ", Directory.GetFiles(a_w.Setups)));
		Walker.Type(box, "Copy this setup", " Zweites – ü ");
		a_w.Press(box, "Make the copy");
		var second = Path.Combine(a_w.Setups, "Zweites – ü.json");
		a_w.Is(Walker.Gone(box) && Walker.Until(() => File.Exists(second)), "copied: " + Walker.Message());
		a_w.Is(Walker.Until(() => Walker.Model().Setup?.Name == "Zweites – ü"), "and shown: " + Walker.Message());
		a_w.Is(was.AsSpan().SequenceEqual(File.ReadAllBytes(first)), "the first is as it was");
		Thread.Sleep(300);
		a_w.Choose(SetupMenu(), "Rename this setup ...");
		box = Walker.Box("Rename this setup");
		Walker.Type(box, "Rename this setup", "FIRST");
		a_w.Press(box, "Rename");
		Thread.Sleep(400);
		a_w.Is(Walker.On(() => box.IsVisible) && File.Exists(second), "a name that is taken");
		Walker.Type(box, "Rename this setup", "zweites – Ü");
		a_w.Press(box, "Rename");
		a_w.Is(Walker.Gone(box) && Walker.Until(() => Walker.Message().StartsWith("Renamed to", StringComparison.Ordinal)), "only its letters changed: " + Walker.Message());
		a_w.Is(Directory.GetFiles(a_w.Setups, "*.json").Select(Path.GetFileName).OrderBy(n => n, StringComparer.Ordinal).SequenceEqual(["First.json", "zweites – Ü.json"]), "its file has that name: " + string.Join(", ", Directory.GetFiles(a_w.Setups)));
	}

	static JsonObject WalkSetup(Walker a_w)
	{
		// (a save on its way lands first)
		_ = Walker.Until(() => ToolRunner.App.MainViewModel.PendingSetupSave.IsCompleted && !Walker.Model().Saving);
		return Json(File.ReadAllText(Walker.Model().Setup!.File));
	}

	static void WalkSteps(Walker a_w)
	{
		var main = Walker.Home();
		string Order() => string.Join(" ", WalkSetup(a_w)["steps"]!.AsArray().Select(s => ((bool?)s!["on"] == false ? "-" : "") + ((bool?)s["hidden"] == true ? "." : "") + s["step"]));
		void Pick(string a_key) => Walker.On(() => (Walker.Model().SelectedStep = Walker.Model().Steps.Single(s => s.Key == a_key)) != null);
		var was = Order();
		Console.WriteLine("       " + was);
		// a tick off and on
		var tick = Walker.All<CheckBox>(main).Where(c => Walker.On(() => c.DataContext is ToolRunner.App.StepRow { Key: "texgen" })).ToList();
		a_w.Is(tick.Count == 1, $"TexGen's tick: {tick.Count}");
		a_w.Press(tick[0]);
		a_w.Is(Walker.Until(() => Order().Contains("-texgen", StringComparison.Ordinal), 5), "off: " + Order());
		a_w.Press(tick[0]);
		a_w.Is(Walker.Until(() => Order() == was, 5), "on: " + Order());
		// a setup's file that cannot be written just now: each edit is taken back whole, and the next one counts
		bool AsOnFile() => Walker.On(() => JsonNode.DeepEquals(Walker.Model().Setup!.Root, Json(File.ReadAllText(Walker.Model().Setup!.File)))) && Order() == was;
		var file = Walker.On(() => Walker.Model().Setup!.File);
		foreach (var (what, edit) in new (string, Func<ToolRunner.App.MainViewModel, ToolRunner.App.StepRow, Task>)[] { ("a tick", (m, r) => m.SetOn(r, false)), ("hidden", (m, r) => m.SetHidden(r, true)),
			("its old output", (m, r) => m.SetUseOld(r, true)), ("moved", (m, r) => m.MoveTo(r, 0)) }) {
			using (new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read)) {
				var done = Walker.On(() => edit(Walker.Model(), Walker.Model().Steps.Single(s => s.Key == "texgen")));
				a_w.Is(Walker.Until(() => done.IsCompleted, 60) && Walker.Message().StartsWith("Not saved", StringComparison.Ordinal), $"{what}, not saved: {Walker.Message()}");
			}
			a_w.Is(AsOnFile() && Walker.On(() => Walker.Model().Steps.Single(s => s.Key == "texgen")) is { On: true, Hidden: false, UsesOld: false }, $"{what}, taken back: {Order()}");
		}
		// moved against the order the tools want: asked, kept, moved, and back without a question
		Pick("dyndolod");
		a_w.Choose(StepMenu(), "Move up");
		a_w.Press(Walker.Box("Out of the recommended order"), "Keep the order");
		Thread.Sleep(300);
		a_w.Is(Order() == was, "kept: " + Order());
		a_w.Choose(StepMenu(), "Move up");
		a_w.Press(Walker.Box("Out of the recommended order"), "Move anyway");
		a_w.Is(Walker.Until(() => Order() == was.Replace("texgen dyndolod", "dyndolod texgen", StringComparison.Ordinal), 5) && Order() != was, "moved: " + Order());
		a_w.Choose(StepMenu(), "Move down");
		a_w.Is(Walker.Until(() => Order() == was, 5), $"back: {Order()}; {Walker.Titles()}");
		// hidden and shown again; a step that comes with the program is never deleted
		Pick("texgen");
		Thread.Sleep(200);
		var hide = Walker.On(() => StepMenu().Items.OfType<MenuItem>().Select(SaidName).ToList());
		a_w.Choose(StepMenu(), hide.Single(h => h.StartsWith("Hide", StringComparison.Ordinal)));
		a_w.Is(Walker.Until(() => Order().Contains(".texgen", StringComparison.Ordinal), 5), $"hidden: {Order()} ({string.Join(" | ", hide)})");
		Walker.On(() => Walker.Model().ShowHiddenSteps = true);
		Pick("texgen");
		Thread.Sleep(300);
		hide = Walker.On(() => StepMenu().Items.OfType<MenuItem>().Select(SaidName).ToList());
		a_w.Choose(StepMenu(), hide.Single(h => h.StartsWith("Show this step", StringComparison.Ordinal)));
		a_w.Is(Walker.Until(() => Order() == was, 5), $"shown: {Order()} ({string.Join(" | ", hide)})");
		a_w.Choose(StepMenu(), "Delete this step");
		a_w.Is(Walker.Until(() => Walker.Message().Contains("can be hidden, not deleted", StringComparison.Ordinal), 5) && Order() == was, "not deleted: " + Walker.Message());
	}

	// Every page of Settings: each tick, each choice and each typed value changed alone and saved - which writes that one thing and nothing else -
	// and changed back and saved: the setup is, letter for letter, what it was
	static void WalkSettings(Walker a_w)
	{
		static IEnumerable<string> Differences(JsonNode? a_a, JsonNode? a_b, string a_at = "")
		{
			if (a_a is JsonObject x && a_b is JsonObject y) {
				return x.Select(p => p.Key).Union(y.Select(p => p.Key)).SelectMany(k => Differences(x[k], y[k], a_at + "/" + k));
			}
			if (a_a is JsonArray p1 && a_b is JsonArray p2 && p1.Count == p2.Count) {
				return Enumerable.Range(0, p1.Count).SelectMany(i => Differences(p1[i], p2[i], $"{a_at}/{i}"));
			}
			return JsonNode.DeepEquals(a_a, a_b) ? [] : [$"{a_at}: {a_a?.ToJsonString() ?? "none"} -> {a_b?.ToJsonString() ?? "none"}"];
		}
		a_w.Press(Walker.Home(), "Settings");
		var box = Walker.Box("Settings");
		ListBox Pages() => Walker.Find<ListBox>(box, "Settings pages");
		var names = Walker.On(() => Pages().Items.OfType<string>().ToList());
		void Turn(string a_page) => Walker.On(() => Pages().SelectedIndex = names.IndexOf(a_page));
		// what the setup holds: each with its page (and step), its place among that page's, its name
		static bool OfTheSetup(Control a_c) => a_c is CheckBox or ComboBox or TextBox && Walker.On(() => SaidName(a_c)) is not ("Find a setting" or "The window's language" or "The window's font" or "Step to edit" or
			"A notice when Mod Organizer changes while Tool Runner is open");
		List<Control> Here() => Walker.All<Control>(box).Where(OfTheSetup).ToList();
		void Pick(int a_step)
		{
			if (a_step >= 0) {
				Walker.On(() => Walker.Find<ComboBox>(box, "Step to edit").SelectedIndex = a_step);
			}
		}
		// saved as a player does: what the box names is what was changed
		string Save()
		{
			var pressed = Walker.Find<Button>(box, "Save");
			a_w.Press(pressed);
			var asked = Walker.Until(() => Walker.Titles().Contains("Save these settings?", StringComparison.Ordinal), 3) ? Walker.Box("Save these settings?") : null;
			var says = asked == null ? "" : Walker.Words(asked);
			if (asked != null) {
				a_w.Press(asked, "Save");
				Walker.Gone(asked);
			}
			// (drawn again, with a Save of its own that is off until the next change)
			Walker.Must(Walker.Until(() => Walker.On(() => Visuals(box).OfType<Button>().FirstOrDefault(b => b.IsVisible && SaidName(b) == "Save")) is { } now && !ReferenceEquals(now, pressed) && Walker.On(() => !now.IsEnabled), 30), () => "not saved: " + Walker.Words(box) + " / " + Walker.Message());
			return says;
		}
		// the first save writes what a new setup leaves unsaid; from there every change is its own
		Turn("Alerts");
		a_w.Press(box, "Sound");
		Save();
		a_w.Press(box, "Sound");
		Save();
		var start = WalkSetup(a_w);
		var text = File.ReadAllText(Walker.Model().Setup!.File);
		var steps = Walker.On(() => {
			Pages().SelectedIndex = names.IndexOf("Steps");
			return Walker.Find<ComboBox>(box, "Step to edit").Items.Count;
		});
		// (a page turned to writes the switches it shows as they stand: every step's page once, then the setup is whole)
		for (var step = 0; step < steps; ++step) {
			Pick(step);
			Thread.Sleep(250);
			a_w.Is(Walker.On(() => Walker.Find<ComboBox>(box, "Step to edit").SelectedIndex) == step, $"step {step} is shown");
			var any = Here().OfType<TextBox>().First();
			Walker.On(() => any.Text += "x");
			Save();
			a_w.Is(Walker.Until(() => Walker.On(() => Walker.Find<ComboBox>(box, "Step to edit").SelectedIndex) == step, 3), $"a save stays at step {step}");
			any = Here().OfType<TextBox>().First();
			Walker.On(() => any.Text = any.Text[..^1]);
			Save();
		}
		a_w.Is(!Differences(start, WalkSetup(a_w)).Any(d => !d.Contains(": none -> true", StringComparison.Ordinal) && !d.Contains(": none -> false", StringComparison.Ordinal)), "which changes nothing else: " + string.Join("; ", Differences(start, WalkSetup(a_w))));
		(start, text) = (WalkSetup(a_w), File.ReadAllText(Walker.Model().Setup!.File));
		static string Plain(string a_name) => a_name.Split(" (default")[0];
		var (changed, refused) = (0, 0);
		foreach (var (page, step) in names.SelectMany(n => n == "Steps" ? Enumerable.Range(0, steps).Select(i => (n, i)) : [(n, -1)])) {
			Turn(page);
			Thread.Sleep(200);
			Pick(step);
			Thread.Sleep(200);
			// (by its name, and its place among those of the same name: a setting the setup now holds stands further up)
			var all = Here().Select(c => Plain(Walker.On(() => SaidName(c)))).ToList();
			foreach (var (name, nth) in all.Select((n, i) => (n, all.Take(i).Count(x => x == n)))) {
				Control It() => Here().Where(c => Plain(Walker.On(() => SaidName(c))) == name).Skip(nth).First();
				string Shows() => Walker.On(() => It() switch { TextBox t => t.Text, ComboBox c => c.SelectedItem?.ToString() ?? "", CheckBox c => c.IsChecked.ToString()!, _ => "" });
				var where = $"{page}{(step < 0 ? "" : " " + step)} > {name}{(nth > 0 ? " " + (nth + 1) : "")}";
				try {
					var was = Shows();
					var it = It();
					var number = it is TextBox && new[] { "minutes", "seconds", "runs;" }.Any(w => name.Contains(w, StringComparison.Ordinal)) || new[] { "Fewest", "Restarts", "Times " }.Any(w => name.StartsWith(w, StringComparison.Ordinal));
					if (number) {
						foreach (var bad in new[] { "-1", "many", "1,500", "1e30", "NaN" }) {
							Walker.On(() => ((TextBox)It()).Text = bad);
							a_w.Press(box, "Save");
							a_w.Is(Walker.Until(() => Walker.Words(box).Contains("needs a number", StringComparison.Ordinal), 5), $"{where}: \"{bad}\" is refused; {Walker.Titles()}");
							++refused;
						}
						a_w.Press(box, "Undo changes");
						Thread.Sleep(150);
						a_w.Is(Shows() == was, $"{where}: undone: {Shows()}");
					}
					void Set(string a_to) => Walker.On(() => {
						if (It() is TextBox t) {
							t.Text = a_to;
						} else if (It() is ComboBox c) {
							c.SelectedItem = c.Items.OfType<object>().First(o => o.ToString() == a_to);
						}
					});
					if (it is CheckBox) {
						a_w.Press((CheckBox)It());
					} else if (it is ComboBox) {
						if (Walker.On(() => ((ComboBox)It()).Items.OfType<object>().Select(o => o.ToString()).FirstOrDefault(o => o != was)) is not { } another) {
							continue;
						}
						Set(another);
					} else {
						Set(number ? (was == "7" ? "8" : "7") : Walker.On(() => ((TextBox)It()).AcceptsReturn) ? (was == "" ? "" : was + "\n") + "One more – ü" :
							name.Contains("older", StringComparison.Ordinal) || name.Contains("(ModOrganizer.exe)", StringComparison.Ordinal) ? @"C:\Not\There" : "Another – ü");
					}
					var says = Save();
					var differ = Differences(start, WalkSetup(a_w)).ToList();
					a_w.Is(differ.Count == 1, $"{where}: one thing changes: {string.Join("; ", differ)}");
					a_w.Is(says.Contains(name, StringComparison.Ordinal), $"{where}: and is what the box named: {says.Replace('\n', '/')}");
					if (it is CheckBox) {
						a_w.Press((CheckBox)It());
					} else {
						Set(was);
					}
					Save();
					var back = Differences(start, WalkSetup(a_w)).ToList();
					// (a setting of the whole setup that was not there stands there empty: its label says what empty means)
					if (step < 0 && back is [var only] && (only.EndsWith(": none -> \"\"", StringComparison.Ordinal) || only.EndsWith(": none -> []", StringComparison.Ordinal))) {
						(start, text) = (WalkSetup(a_w), File.ReadAllText(Walker.Model().Setup!.File));
						back.Clear();
					}
					a_w.Is(back.Count == 0 && File.ReadAllText(Walker.Model().Setup!.File) == text, $"{where}: back as it was: {string.Join("; ", back)}");
					++changed;
				} catch (Exception e) when (e is InvalidOperationException or ArgumentException or InvalidCastException) {
					a_w.Is(false, $"{where}: {e.Message[..Math.Min(400, e.Message.Length)]}");
					if (Walker.All<Button>(box).FirstOrDefault(b => Walker.On(() => SaidName(b) == "Undo changes" && b.IsEnabled)) is { } undo) {
						a_w.Press(undo);
						Thread.Sleep(300);
					}
				}
			}
		}
		Console.WriteLine($"       {changed} settings changed and changed back, {refused} wrong values refused");
	}

	const string WalkVariable = "ToolRunnerWalk";

	// What this PC is up to is no test's business: a game or a Mod Organizer that is open, an update waiting, its battery, how the
	// test was started
	static void NotThisPc()
	{
		Preflight.GameCheck = () => [];
		Mo2Control.GameProbe = () => [];
		Mo2Control.CurrentInstance = () => "";
		SystemChecks.SelfAdmin = () => false;
		SystemChecks.Mo2Unreadable = _ => false;
		SystemChecks.AdminFlagged = _ => false;
		SystemChecks.Mo2Paths = () => [];
		SystemChecks.Mo2Version = _ => new Version(2, 5, 2);
		SystemChecks.Mo2HidesReminder = () => false;
		SystemChecks.RestartPending = () => false;
		SystemChecks.Battery = () => null;
		SystemChecks.MemoryProbe = () => (32, 16);
		SystemChecks.ControlledFolderAccess = () => false;
		SystemChecks.CloudFolders = () => [];
		SystemChecks.ProgramFolders = () => [];
		SystemChecks.IsNetwork = _ => false;
		InGame.FreeBytes = _ => 1L << 50;
		DiskForecast.Real = DiskForecast.Real with { Free = _ => 1L << 50 };
		SystemChecks.SteamRunning = () => false;
	}

	// the tools of the walk: each writes thirty files into its output mod, in about two seconds
	static void WalkTools()
	{
		NotThisPc();
		Runner.LockScope = Environment.GetEnvironmentVariable("ToolRunnerLockScope") ?? "";
		foreach (var key in new[] { "xlodgen", "texgen", "dyndolod", "pandora" }) {
			StepRegistry.Replace(new FakeStep(key, (ctx, s) => {
				var mod = s.OutputMod!;
				StepKit.ParkMod(ctx, key, mod);
				for (var i = 0; i < 30; ++i) {
					ctx.Cancel.ThrowIfCancellationRequested();
					ctx.Activity(key, $"file {i + 1} of 30");
					Directory.CreateDirectory(ctx.Mo2.ModDir(mod));
					File.WriteAllText(Path.Combine(ctx.Mo2.ModDir(mod), $"{key} {i}.txt"), ctx.Journal.Folder);
					ctx.Pause(TimeSpan.FromMilliseconds(70));
				}
				if (key == "xlodgen" && Environment.GetEnvironmentVariable(WalkVariable) == "waits") {
					ctx.Guide.Ask(key, "Look at it, then press Done.", ctx.Cancel);
				}
				ctx.SetAfter(mod);
			}));
		}
	}

	static void WalkUnsaved(Walker a_w)
	{
		a_w.Press(Walker.Home(), "Settings");
		var box = Walker.Box("Settings");
		var pages = Walker.Find<ListBox>(box, "Settings pages");
		Walker.On(() => pages.SelectedIndex = pages.Items.IndexOf("Backups"));
		var file = Walker.Model().Setup!.File;
		var before = File.ReadAllText(file);
		const string keep = "Backups to keep (runs; 0 = all)";
		var was = Walker.On(() => Walker.Find<TextBox>(box, keep).Text);
		Walker.Type(box, keep, "77");
		_ = Application.Current.Dispatcher.BeginInvoke(box.Close);
		a_w.Press(Walker.Box("Settings not saved"), "Keep editing");
		Thread.Sleep(300);
		a_w.Is(Walker.On(() => box.IsVisible && Walker.Find<TextBox>(box, keep).Text == "77"), "kept open, with what was typed");
		// another setup picked meanwhile: what was typed stays, and is written into neither
		var model = Walker.Model();
		var other = Walker.On(() => model.Setups.First(s => !ReferenceEquals(s, model.SelectedSetup)));
		var mine = Walker.On(() => model.SelectedSetup!);
		var others = File.ReadAllText(other.File);
		Walker.On(() => model.SelectedSetup = other);
		_ = Walker.Until(() => Walker.Model().Setup?.File == other.File);
		a_w.Is(Walker.On(() => Walker.Find<TextBox>(box, keep).Text) == "77", "another setup picked: what was typed stays");
		a_w.Press(box, "Save");
		a_w.Is(Walker.Until(() => Walker.Words(box).Contains("Not saved: these are the settings of", StringComparison.Ordinal), 5), "and its Save says whose it is: " + Walker.Titles());
		a_w.Is(File.ReadAllText(file) == before && File.ReadAllText(other.File) == others, "neither file changed");
		Walker.On(() => model.SelectedSetup = model.Setups.Single(s => s.File == mine.File));
		_ = Walker.Until(() => Walker.Model().Setup?.File == mine.File);
		a_w.Press(box, "Undo changes");
		a_w.Is(Walker.Until(() => Walker.On(() => Walker.Find<TextBox>(box, keep).Text) == was, 5), "undone");
		// the search: only what holds the word, on every page
		Walker.Type(box, "Find a setting", "backup");
		Thread.Sleep(300);
		var hits = Walker.All<Control>(box).Where(c => c is CheckBox or TextBox).Select(c => Walker.On(() => SaidName(c))).Where(n => n != "Find a setting").ToList();
		a_w.Is(hits.Count >= 3 && hits.All(h => h.Contains("backup", StringComparison.OrdinalIgnoreCase) || h.Contains("Back up", StringComparison.OrdinalIgnoreCase)), "found: " + string.Join(" | ", hits));
		// changed from within a search, and saved: the search is still there
		a_w.Press(box, "Zip old outputs in the backup (much smaller)");
		a_w.Press(box, "Save");
		a_w.Press(Walker.Box("Save these settings?"), "Save");
		a_w.Is(Walker.Until(() => !Walker.On(() => Walker.Find<Button>(box, "Save").IsEnabled)) && Walker.On(() => Walker.Find<TextBox>(box, "Find a setting").Text) == "backup", "saved, and the search stays");
		a_w.Press(box, "Zip old outputs in the backup (much smaller)");
		_ = Application.Current.Dispatcher.BeginInvoke(box.Close);
		a_w.Press(Walker.Box("Settings not saved"), "Leave without saving");
		a_w.Is(Walker.Gone(box) && WalkSetup(a_w)["zipBackups"]!.GetValue<bool>() != (Json(before)["zipBackups"]?.GetValue<bool>() ?? true), "left without the last change");
	}

	[System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
	static extern nint SendMessageW(nint a_window, uint a_message, nint a_w, string a_l);
	[System.Runtime.InteropServices.DllImport("user32.dll")]
	static extern bool PostMessageW(nint a_window, uint a_message, nint a_w, nint a_l);
	[System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
	static extern nint FindWindowExW(nint a_parent, nint a_after, string? a_class, string? a_title);

	// Windows' own box to pick a file: the path typed into its name line (the box of text that stands in a list, under Wine by itself), and OK
	static void PickFile(string a_file)
	{
		static nint NameLine(nint a_in)
		{
			for (var child = FindWindowExW(a_in, 0, null, null); child != 0; child = FindWindowExW(a_in, child, null, null)) {
				if (Native.ClassName(child) == "Edit" && Native.ClassName(a_in) is ("ComboBox" or "#32770")) {
					return child;
				}
				if (Native.ClassName(child) != "SHELLDLL_DefView" && NameLine(child) is not 0 and var deeper) {
					return deeper;
				}
			}
			return 0;
		}
		static string Holds(nint a_in)
		{
			var all = new List<string>();
			for (var child = FindWindowExW(a_in, 0, null, null); child != 0; child = FindWindowExW(a_in, child, null, null)) {
				all.Add(Native.ClassName(child) + (Holds(child) is { Length: > 0 } inside ? $" ({inside})" : ""));
			}
			return string.Join(", ", all);
		}
		nint box = 0, line = 0;
		Walker.Must(Walker.Until(() => (box = Native.TopWindowsOf([Environment.ProcessId]).FirstOrDefault(h => Native.ClassName(h) == "#32770")) != 0 && (line = NameLine(box)) != 0), () => $"no file box ({box}, {line}) - open: {Walker.Titles()}; it holds: {Holds(box)}");
		Thread.Sleep(700);
		SendMessageW(line, 0x000C, 0, a_file);
		Thread.Sleep(200);
		PostMessageW(box, 0x0111, 1, 0);
		Walker.Must(Walker.Until(() => !Native.TopWindowsOf([Environment.ProcessId]).Contains(box)), () => "the file box stays open");
	}

	static void WalkShare(Walker a_w, FakeMo2 f)
	{
		a_w.Press(Walker.Home(), "Settings");
		var box = Walker.Box("Settings");
		var pages = Walker.Find<ListBox>(box, "Settings pages");
		Walker.On(() => pages.SelectedIndex = 0);
		a_w.Press(box, "Share this setup ...");
		var done = Walker.Box("Shared copy made");
		var words = Walker.Words(done);
		a_w.Press(done, "Close");
		var shared = Directory.GetFiles(Path.Combine(a_w.Data, "Shared setups"), "*.json");
		a_w.Is(shared.Length == 1 && words.Contains(Path.GetFileName(shared[0]), StringComparison.Ordinal), "one file, named in the box: " + words);
		a_w.Is(!File.ReadAllText(shared[0]).Contains(f.Root.Replace("\\", "\\\\", StringComparison.Ordinal)[..20], StringComparison.OrdinalIgnoreCase), "nothing of this PC in it: " + File.ReadAllText(shared[0]));
		_ = Application.Current.Dispatcher.BeginInvoke(box.Close);
		Walker.Gone(box);
		var before = Directory.GetFiles(a_w.Setups, "*.json");
		a_w.Press(Walker.Home(), "New setup");
		box = Walker.Box("New setup");
		Walker.Type(box, "The mod manager's program (ModOrganizer.exe or Vortex.exe)", f.Exe);
		Walker.Leave(box, "The mod manager's program (ModOrganizer.exe or Vortex.exe)");
		_ = Walker.Until(() => Walker.Words(box).Contains("Found 3 profile(s)", StringComparison.Ordinal));
		Walker.On(() => Walker.Find<ComboBox>(box, "Profile").SelectedItem = "Other");
		// a file that is no setup first
		var junk = Path.Combine(f.Root, "junk.json");
		File.WriteAllText(junk, "{ \"steps\": 5 ");
		a_w.Press(box, "Import a setup file ...");
		PickFile(junk);
		a_w.Is(Walker.Until(() => Walker.Words(box).Contains("Not imported:", StringComparison.Ordinal)), "a file that is no setup: " + Walker.Words(box));
		a_w.Press(box, "Import a setup file ...");
		PickFile(shared[0]);
		a_w.Press(Walker.Box("Setup imported"), "Close");
		var made = Directory.GetFiles(a_w.Setups, "*.json").Except(before).ToList();
		a_w.Is(made.Count == 1 && Walker.Until(() => Walker.Model().Setup?.File == made[0]) && Walker.Model().Setup!.Profile == "Other" && Files.SamePath(Walker.Model().Setup!.Mo2Exe, f.Exe),
			$"brought in for that profile, and shown: {string.Join(", ", made)}; {Walker.Model().Setup?.Name} {Walker.Model().Setup?.Profile}");
	}

	static void WalkAround(Walker a_w)
	{
		a_w.Press(Walker.Home(), "Settings");
		var settings = Walker.Box("Settings");
		a_w.Press(settings, "Themes");
		var box = Walker.Box("Themes");
		var first = ToolRunner.App.Theme.Current;
		_ = Walker.Until(() => Walker.All<Button>(box).Count(b => Walker.On(() => SaidName(b)).Contains(" theme, ", StringComparison.Ordinal)) >= 12);
		foreach (var name in Walker.All<Button>(box).Select(b => Walker.On(() => SaidName(b))).Where(n => n.Contains(" theme, ", StringComparison.Ordinal)).Append(first + (Walker.All<Button>(box).Any(b => Walker.On(() => SaidName(b)) == first + " theme, dark") ? " theme, dark" : " theme, light"))) {
			a_w.Press(box, name);
			a_w.Is(Walker.Until(() => ToolRunner.App.Theme.Current == name.Split(" theme, ")[0], 8), $"{name}: in use is {ToolRunner.App.Theme.Current}");
		}
		var size = Walker.Find<ComboBox>(box, "Text size");
		var at = Walker.On(() => size.SelectedIndex);
		for (var i = 0; i < Walker.On(() => size.Items.Count); ++i) {
			Walker.On(() => size.SelectedIndex = i);
			Thread.Sleep(120);
		}
		Walker.On(() => size.SelectedIndex = at);
		a_w.Press(box, "New theme from the one in use ...");
		a_w.Is(Walker.Until(() => Walker.Message().StartsWith("Made: ", StringComparison.Ordinal)), "a theme made: " + Walker.Message());
		_ = Application.Current.Dispatcher.BeginInvoke(box.Close);
		Walker.Gone(box);
		// the command box, by its letters and Enter
		var pages = Walker.Find<ListBox>(settings, "Settings pages");
		Walker.On(() => pages.SelectedIndex = pages.Items.IndexOf("Shortcuts"));
		a_w.Press(settings, "Open the command box");
		box = Walker.Box("Commands");
		Walker.Type(box, "Type what to do", "hist");
		Walker.Key(Walker.Find<TextBox>(box, "Type what to do"), System.Windows.Input.Key.Enter);
		var history = Walker.Box("History");
		a_w.Is(Walker.Gone(box) && Walker.Words(history).Contains("No runs of this setup yet", StringComparison.Ordinal), "History opens, and says it is empty: " + Walker.Words(history));
		a_w.Press(settings, "Open the command box");
		box = Walker.Box("Commands");
		Walker.Type(box, "Type what to do", "zip old");
		Walker.Key(Walker.Find<TextBox>(box, "Type what to do"), System.Windows.Input.Key.Enter);
		a_w.Is(Walker.Gone(box) && Walker.Until(() => Walker.On(() => Walker.Find<TextBox>(settings, "Find a setting").Text) == "zip old", 5), "words that are no command are looked for in Settings");
		foreach (var open in new[] { history, settings }) {
			_ = Application.Current.Dispatcher.BeginInvoke(open.Close);
			Walker.Gone(open);
		}
		// the compact view and back
		a_w.Press(Walker.Home(), "Compact view");
		box = Walker.Box("Tool Runner - compact");
		a_w.Press(box, "Main window");
		a_w.Is(Walker.Gone(box) && Walker.On(() => Application.Current.MainWindow!.WindowState != WindowState.Minimized), "back in the main window");
		// put away, and a click on the icon beside the clock (or on a notification): up again, as large as it was
		var handle = Walker.On(() => new System.Windows.Interop.WindowInteropHelper(Application.Current.MainWindow!).Handle);
		foreach (var (state, click) in new[] { (WindowState.Normal, 0x400), (WindowState.Maximized, 0x405) }) {
			Walker.On(() => Application.Current.MainWindow!.WindowState = state);
			Thread.Sleep(300);
			Walker.On(() => Application.Current.MainWindow!.WindowState = WindowState.Minimized);
			Thread.Sleep(300);
			PostMessageW(handle, ToolRunner.App.Tray.Said, 1, 0x10000 | 0x200);
			Thread.Sleep(300);
			a_w.Is(Walker.On(() => Application.Current.MainWindow!.WindowState) == WindowState.Minimized, "the pointer moving over it is no click");
			PostMessageW(handle, ToolRunner.App.Tray.Said, 1, 0x10000 | click);
			a_w.Is(Walker.Until(() => Walker.On(() => Application.Current.MainWindow!.WindowState) == state, 5), $"clicked, it is {Walker.On(() => Application.Current.MainWindow!.WindowState)}, as before {state}");
		}
		Walker.On(() => Application.Current.MainWindow!.WindowState = WindowState.Normal);
	}

	static string WalkMods(FakeMo2 f) => string.Join("\n", new[] { f.Mods, f.ProfileDir }.SelectMany(d => Directory.GetFiles(d, "*", SearchOption.AllDirectories)).OrderBy(p => p, StringComparer.Ordinal).Select(p => $"{p[f.Root.Length..]} {Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(p)))[..12]}"));

	static void WalkRuns(Walker a_w, FakeMo2 f)
	{
		var model = Walker.Model();
		var home = Walker.Home();
		Walker.On(() => model.SelectedSetup = model.Setups.Single(s => s.Name == "First"));
		_ = Walker.Until(() => Walker.Model().Setup?.Name == "First");
		Thread.Sleep(500);
		var untouched = WalkMods(f);
		// looked at first: nothing is changed by it
		a_w.Press(home, "Dry run");
		var box = Walker.Box("Dry run - nothing is started");
		var words = Walker.Words(box);
		a_w.Press(box, Walker.All<Button>(box).Select(b => Walker.On(() => SaidName(b))).First(n => n is "Close" or "Not now"));
		a_w.Is(words.Contains("TexGen", StringComparison.Ordinal) && WalkMods(f) == untouched, "a dry run: " + words);
		a_w.Press(home, "Check");
		a_w.Is(Walker.Until(() => Walker.Message() is not ("" or "Checking every tool and setting ..."), 40), "checked: " + Walker.Message());
		Console.WriteLine("       check: " + Walker.Message());
		void Start(string a_button) => WalkStart(a_w, () => a_w.Press(home, a_button));
		string Ended() => WalkEnded();
		Start("Start");
		// nothing of the setup is changed under it
		var tick = Walker.All<CheckBox>(home).First(c => Walker.On(() => c.DataContext is ToolRunner.App.StepRow { Key: "texgen" }));
		a_w.Is(!Walker.On(() => tick.IsEnabled), "the steps' ticks are off while it runs");
		_ = Walker.Until(() => Walker.On(() => model.NowTitle).Contains("TexGen", StringComparison.Ordinal) || !Walker.Model().IsRunning, 30);
		// (these tools tell no share of their work: the step's bar only says that something is done - where Windows shows motion at all - and the
		// run's own goes on with every step)
		a_w.Is(Walker.On(() => model.ProgressBusy == ToolRunner.App.Drawing.Motion), "the step is at work");
		var seen = new List<double>();
		_ = Walker.Until(() => {
			seen.Add(Walker.On(() => model.RunProgress));
			return !Walker.Model().IsRunning;
		}, 60);
		a_w.Is(seen.Distinct().Count() >= 3 && seen.SequenceEqual(seen.Order()) || seen is [.., 0] && seen.SkipLast(1).SequenceEqual(seen.SkipLast(1).Order()), "the run's bar goes forward: " + string.Join(" ", seen.Distinct()));
		var verdict = Ended();
		var finished = WalkMods(f);
		a_w.Is(verdict.Contains("finished", StringComparison.OrdinalIgnoreCase) && finished.Contains("dyndolod 29.txt", StringComparison.Ordinal), "a whole run: " + verdict);
		// stopped in the middle, and run again from there
		Start("Start");
		_ = Walker.Until(() => Walker.On(() => model.NowTitle).Contains("DynDOLOD", StringComparison.Ordinal) || !Walker.Model().IsRunning, 60);
		Thread.Sleep(400);
		a_w.Press(home, "Stop now");
		a_w.Is(Walker.Message() == "Stopping now: the tool is closed and the profile put back.", "the press is answered: " + Walker.Message());
		verdict = Ended();
		a_w.Is(verdict.Contains("stopped", StringComparison.OrdinalIgnoreCase), "stopped: " + verdict);
		Start("Run again from DynDOLOD");
		verdict = Ended();
		a_w.Is(verdict.Contains("finished", StringComparison.OrdinalIgnoreCase), "from there on: " + verdict);
		// the runs in History, and all of them undone, the last one first
		a_w.Press(home, "History");
		var history = Walker.Box("History");
		var list = Walker.Find<ListBox>(history, "Runs");
		a_w.Is(Walker.Until(() => Walker.On(() => list.Items.Count) == 3, 8), "three runs: " + Walker.On(() => list.Items.Count));
		var undone = 0;
		for (var i = 0; i < 6 && undone < 3; ++i) {
			var row = Math.Min(i, Walker.On(() => list.Items.Count) - 1);
			Walker.On(() => list.SelectedIndex = row);
			a_w.Is(Walker.Until(() => Walker.On(() => Walker.Find<TextBox>(history, "The run's log").Text).Length > 100, 8), $"run {row + 1}'s log is shown");
			Walker.On(() => model.Say("", ""));
			a_w.Press(history, "Undo this run ...");
			// (asked, or refused with a word on it)
			bool Asks() => Walker.Titles().Contains("Undo this run?", StringComparison.Ordinal);
			_ = Walker.Until(() => Asks() || Walker.Message() != "");
			if (!Asks()) {
				Console.WriteLine($"       run {row + 1}: {Walker.Message()}");
				continue;
			}
			a_w.Press(Walker.Box("Undo this run?"), "Undo the run");
			a_w.Is(Walker.Until(() => Walker.Message().StartsWith("undone", StringComparison.Ordinal) && !Walker.Model().Busy && Walker.Model().InHand == "", 60), "undone: " + Walker.Message());
			Console.WriteLine($"       run {row + 1}: {Walker.Message()}");
			++undone;
		}
		a_w.Is(undone == 3, $"{undone} undone");
		a_w.Is(WalkMods(f) == untouched, "everything as before the first run:\n" + string.Join("\n", untouched.Split('\n').Except(WalkMods(f).Split('\n')).Select(l => "- " + l).Concat(WalkMods(f).Split('\n').Except(untouched.Split('\n')).Select(l => "+ " + l)).Take(12)));
		// the window closed over a run: asked, kept open, then stopped and closed by Walk's own end
		_ = Application.Current.Dispatcher.BeginInvoke(history.Close);
		Walker.Gone(history);
		Start("Start");
		_ = Application.Current.Dispatcher.BeginInvoke(home.Close);
		a_w.Press(Walker.Box("A run is going"), "Keep the window open");
		Thread.Sleep(300);
		a_w.Is(Walker.On(() => home.IsVisible) && Walker.Model().IsRunning, "kept open, and the run goes on");
		a_w.Press(home, "Stop after this step");
		a_w.Is(Walker.Message() == "It will stop when this step is done, and put the profile back.", "that press too: " + Walker.Message());
		a_w.Press(home, "Stop now");
		Ended();
	}

	// a run begun by a_press, past every box that asks before it
	static void WalkStart(Walker a_w, Action a_press)
	{
		string[] boxes = ["Set up the tools", "What this run will do", "This run would be refused", "This setup starts programs"];
		string? Shown() => Walker.Titles().Split(" | ").LastOrDefault(boxes.Contains);
		a_press();
		for (var i = 0; i < 6; ++i) {
			Walker.Must(Walker.Until(() => Shown() != null, 30), () => $"no box after the start: {Walker.Titles()}; {Walker.Message()}");
			var title = Shown()!;
			var asked = Walker.Box(title);
			var says = Walker.Words(asked);
			Walker.Must(title != "This run would be refused", () => says);
			a_w.Press(asked, title switch { "Set up the tools" => "Continue to the run", "This setup starts programs" => "Allow it", _ => "Start the run" });
			Walker.Gone(asked);
			if (title == "What this run will do") {
				Walker.Must(Walker.Until(() => Walker.Model().IsRunning, 30), () => "no run: " + Walker.Message());
				return;
			}
		}
		throw new InvalidOperationException("boxes without end");
	}

	// how the run ended, as the window says it
	static string WalkEnded()
	{
		var ended = Walker.Until(() => !Walker.Model().IsRunning && !Walker.Model().Busy, 90);
		var verdict = ended ? Walker.On(() => Walker.Model().Verdict) : "still running";
		Console.WriteLine("       " + verdict);
		Thread.Sleep(1200);
		return verdict;
	}

	static void WalkPartRuns(Walker a_w, FakeMo2 f)
	{
		var home = Walker.Home();
		var model = Walker.Model();
		string Lists() => string.Join("\n", Directory.GetFiles(f.ProfileDir).Select(File.ReadAllText));
		void Pick(string a_key) => Walker.On(() => (Walker.Model().SelectedStep = Walker.Model().Steps.Single(s => s.Key == a_key)) != null);
		// one that waits for the player
		Environment.SetEnvironmentVariable(WalkVariable, "waits");
		WalkStart(a_w, () => {
			Pick("xlodgen");
			a_w.Choose(StepMenu(), "Run only this step");
		});
		Environment.SetEnvironmentVariable(WalkVariable, "1");
		a_w.Is(Walker.Until(() => Walker.On(() => model.Waiting).Contains("press Done", StringComparison.Ordinal), 30), "it says what it waits for: " + Walker.On(() => model.Waiting));
		a_w.Press(home, "Done");
		var verdict = WalkEnded();
		a_w.Is(verdict.Contains("finished: 1 step", StringComparison.Ordinal), "one step, gone on with: " + verdict);
		// from a step on, and up to one
		foreach (var (key, line, steps) in new[] { ("dyndolod", "Run from this step", 2), ("texgen", "Run until this step", 2) }) {
			WalkStart(a_w, () => {
				Pick(key);
				a_w.Choose(StepMenu(), line);
			});
			verdict = WalkEnded();
			a_w.Is(verdict.Contains($"finished: {steps} steps", StringComparison.Ordinal), $"{line}, {key}: {verdict}");
		}
		// the same from the box of commands: a run, and one step alone
		foreach (var (typed, words) in new[] { ("Start", "finished"), ("Run only TexGen", "finished: 1 step") }) {
			WalkStart(a_w, () => {
				_ = Application.Current.Dispatcher.BeginInvoke(() => ((ToolRunner.App.MainWindow)home).ShowCommands());
				var box = Walker.Box("Commands");
				Walker.Type(box, "Type what to do", typed);
				Walker.Key(Walker.Find<TextBox>(box, "Type what to do"), System.Windows.Input.Key.Enter);
			});
			verdict = WalkEnded();
			a_w.Is(verdict.Contains(words, StringComparison.Ordinal), $"\"{typed}\" in the box of commands: {verdict}");
		}
		// the run's own program gone in the middle: said, nothing else starts, and the profile put back by the button
		var lists = Lists();
		WalkStart(a_w, () => a_w.Press(home, "Start"));
		_ = Walker.Until(() => Walker.On(() => model.NowTitle).Contains("TexGen", StringComparison.Ordinal) || !Walker.Model().IsRunning, 60);
		var going = ToolRunner.App.Engine.Active()!;
		using (var engine = System.Diagnostics.Process.GetProcessById(going.Pid)) {
			engine.Kill();
			engine.WaitForExit(10_000);
		}
		a_w.Is(Walker.Until(() => Walker.On(() => model.Interrupted) != "", 40), "a run that broke off is said: " + Walker.On(() => model.Verdict));
		Console.WriteLine("       " + Walker.On(() => model.Interrupted));
		a_w.Press(home, "Start");
		a_w.Is(Walker.Until(() => Walker.Message().Contains("put the profile back first", StringComparison.Ordinal), 5) && !Walker.Model().IsRunning, "nothing starts over it: " + Walker.Message());
		a_w.Press(home, "Put the profile back");
		if (Walker.Until(() => Walker.Titles().Contains(" | ", StringComparison.Ordinal), 3)) {
			var asked = Walker.Box(Walker.Titles().Split(" | ").Last());
			Console.WriteLine("       asked: " + Walker.Words(asked).Replace("\n", " / ", StringComparison.Ordinal));
			a_w.Press(asked, Walker.On(() => SaidName(Walker.All<Button>(asked).First(b => SaidName(b) is not ("Not now" or "Cancel")))));
		}
		a_w.Is(Walker.Until(() => Walker.On(() => model.Interrupted) == "" && !Walker.Model().Busy && Walker.Model().InHand == "", 60), "put back: " + Walker.Message());
		a_w.Is(Lists() == lists, "the lists as before it");
		Thread.Sleep(1000);
		// an old output used, and built again
		Pick("texgen");
		a_w.Press(home, "Use old output");
		var old = Walker.Box("Use TexGen's old output?");
		a_w.Press(old, "Use the old output");
		a_w.Is(Walker.Until(() => Walker.On(() => model.Steps.Single(s => s.Key == "texgen").UsesOld), 10) && WalkSetup(a_w).ToJsonString().Contains("\"useOld\":true", StringComparison.Ordinal), "its old output is used: " + Walker.Message());
		Pick("texgen");
		a_w.Choose(StepMenu(), "Run only this step");
		a_w.Is(Walker.Until(() => Walker.Message().Contains("uses its old output", StringComparison.Ordinal), 5), "and is not run: " + Walker.Message());
		a_w.Press(home, "Build it again");
		a_w.Is(Walker.Until(() => !Walker.On(() => model.Steps.Single(s => s.Key == "texgen").UsesOld), 10) && !WalkSetup(a_w).ToJsonString().Contains("\"useOld\":true", StringComparison.Ordinal), "built again: " + Walker.Message());
	}

	// What is on the clipboard now, every kind of it: it is the one of whoever sits at this PC, and is put back
	static DataObject Clipped()
	{
		var (kept, theirs) = (new DataObject(), Clipboard.GetDataObject());
		foreach (var kind in theirs?.GetFormats(false) ?? []) {
			try {
				if (theirs!.GetData(kind, false) is { } data) {
					kept.SetData(kind, data);
				}
			} catch (System.Runtime.InteropServices.COMException) {
				// (a kind the program it was copied in no longer gives)
			}
		}
		return kept;
	}

	static void WalkCopies(Walker a_w, ToolRunner.App.MainViewModel a_model, Window a_box)
	{
		a_w.Press(a_box, "Copy all");
		a_w.Is(Walker.Until(() => Walker.Message().Contains("clipboard", StringComparison.Ordinal), 5) && Walker.Until(() => Walker.On(() => Clipboard.GetText()).Length > 100, 5), "copied: " + Walker.Message());
		// pressed in the very moment the log is switched, before the other one is read: the whole of the one asked for, never the old or half of one
		var (copyAll, shownLog) = (Walker.Find<System.Windows.Controls.Button>(a_box, "Copy all"), Walker.Find<ToolRunner.App.LogView>(a_box, "Run log"));
		foreach (var detailed in new[] { false, true, false, true }) {
			Walker.On(() => {
				Clipboard.SetText("nothing yet");
				a_model.DetailedLog = detailed;
				copyAll.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
			});
			// (read until it is so: while another program of Windows holds the clipboard, it reads as empty)
			var (got, shown) = ("", "");
			a_w.Is(Walker.Until(() => {
				(got, shown) = Walker.On(() => (Clipboard.GetText(), shownLog.Text));
				return shown.Length > 100 && got.ReplaceLineEndings() == shown.ReplaceLineEndings();
			}, 5), $"the {(detailed ? "detailed" : "simple")} log whole: {got.Length} of {shown.Length} characters");
		}
	}

	static void WalkRecords(Walker a_w)
	{
		var model = Walker.Model();
		a_w.Press(Walker.Home(), "Pop out");
		var box = Walker.Box("Log");
		a_w.Is(Walker.Words(box).Length > 0, "the log's window");
		a_w.Press(box, "Wrap lines");
		a_w.Press(box, "Detailed");
		Walker.Type(box, "Find in the log", "no such words in it");
		a_w.Press(box, "Find next");
		a_w.Is(Walker.Until(() => Walker.Words(box).Contains("Not in the log.", StringComparison.Ordinal), 5), "words that are not in it");
		a_w.Press(box, "First problem");
		var clipped = Walker.On(Clipped);
		try {
			WalkCopies(a_w, model, box);
		} finally {
			Walker.On(() => Clipboard.SetDataObject(clipped, true));
		}
		a_w.Press(box, "Detailed");
		a_w.Press(Walker.Home(), "Bring back");
		a_w.Is(Walker.Gone(box), "and back in the main window");
		// a bug report of the newest run
		a_w.Press(Walker.Home(), "History");
		var history = Walker.Box("History");
		Walker.On(() => Walker.Find<ListBox>(history, "Runs").SelectedIndex = 0);
		a_w.Press(history, "Bug report ...");
		a_w.Press(Walker.Box("Bug report made"), "Close");
		var zip = Directory.GetFiles(Path.Combine(a_w.Data, "Bug reports"), "*.zip");
		a_w.Is(zip.Length == 1, "one zip");
		using (var read = System.IO.Compression.ZipFile.OpenRead(zip[0])) {
			a_w.Is(read.Entries.Count >= 3, "with the run's records: " + string.Join(", ", read.Entries.Select(e => e.FullName)));
		}
		_ = Application.Current.Dispatcher.BeginInvoke(history.Close);
		Walker.Gone(history);
		// all but the newest backup removed
		var backups = model.Setup!.BackupDir;
		var had = Directory.GetDirectories(backups).Length;
		a_w.Press(Walker.Home(), "Settings");
		var settings = Walker.Box("Settings");
		var pages = Walker.Find<ListBox>(settings, "Settings pages");
		Walker.On(() => pages.SelectedIndex = pages.Items.IndexOf("Backups"));
		Walker.Type(settings, "Backups to keep (runs; 0 = all)", "1");
		a_w.Press(settings, "Save");
		a_w.Press(Walker.Box("Save these settings?"), "Save");
		_ = Walker.Until(() => Walker.Words(settings).Contains("the newest 1 are kept", StringComparison.Ordinal), 10);
		a_w.Press(settings, "Keep only the newest now");
		a_w.Press(Walker.Box("Remove old backups"), "Remove them");
		a_w.Is(Walker.Until(() => Walker.Message().Contains("old backup(s) removed", StringComparison.Ordinal), 20) && Directory.GetDirectories(backups).Length == 1 && had > 1, $"{had} backups, now {Directory.GetDirectories(backups).Length}: {Walker.Message()}");
	}

	// The box that opens every tool of the setup, one after the other. The tools are this walk's own: each is open until it is closed here
	static void WalkToolByTool(Walker a_w)
	{
		var home = Walker.Home();
		var (look, learn) = (ToolOpen.BusyLook, ToolOpen.LearnWith);
		var opened = new System.Collections.Concurrent.ConcurrentQueue<string>();
		using var close = new SemaphoreSlim(0);
		string? busy = null, fails = null;
		ToolOpen.BusyLook = (_, _, _) => Volatile.Read(ref busy);
		ToolOpen.LearnWith = (_, step, log, ct, _, up) => {
			up();
			opened.Enqueue(step);
			log.Say("its window is open");
			close.Wait(ct);
			return Volatile.Read(ref fails) is { } why ? throw new StepFailedException(why) : new ToolSettings.Learned { Step = step, Tool = step, At = DateTime.Now, Files = [new() { Live = "x.ini", Stored = "x.ini" }] };
		};
		try {
			var tools = ToolSettings.ToSetUp(Walker.Model().Setup!);
			a_w.Is(tools.Count >= 4, $"tools enough to go through: {tools.Count}");
			Window Box()
			{
				a_w.Press(home, "Tools");
				return Walker.Box("Set up the tools");
			}
			bool On(Window a_box, string a_name) => Walker.On(() => Walker.Find<Button>(a_box, a_name).IsEnabled);
			void Opens(int a_count, string a_what) => a_w.Is(Walker.Until(() => opened.Count == a_count, 10), $"{a_what}: {string.Join(", ", opened)}");

			// (its first start of any program is asked about)
			a_w.Press(home, "Tools");
			_ = Walker.Until(() => Walker.Titles().Contains("This setup starts programs", StringComparison.Ordinal) || Walker.Titles().Contains("Set up the tools", StringComparison.Ordinal));
			if (Walker.Titles().Contains("This setup starts programs", StringComparison.Ordinal)) {
				a_w.Press(Walker.Box("This setup starts programs"), "Allow it");
			}
			var box = Walker.Box("Set up the tools");
			a_w.Press(box, "Set up each in turn");
			Opens(1, "the first opens");
			a_w.Is(Walker.Until(() => Walker.Words(box).Contains($"{tools[0].Name} is open - set it up, save and close it", StringComparison.Ordinal), 5), "and says so: " + Walker.Words(box));
			a_w.Is(!On(box, "Set it up: " + tools[1].Name) && !On(box, "Close") && !On(box, "Check"), "nothing else can be started meanwhile");
			close.Release();
			Opens(2, "the second opens by itself once the first is closed");
			a_w.Is(Walker.Until(() => Walker.Words(box).Contains("settings kept (1 settings file(s))", StringComparison.Ordinal), 5), "the first one's settings are kept: " + Walker.Words(box));
			a_w.Press(box, "Stop after this one");
			a_w.Is(!On(box, "Stops after this one ..."), "it is heard");
			close.Release();
			a_w.Is(Walker.Until(() => Walker.Words(box).Contains("Stopped. The tools left are as they were.", StringComparison.Ordinal), 5) && opened.Count == 2, "no third one opens: " + string.Join(", ", opened));
			a_w.Is(On(box, "Set up again: " + tools[0].Name) && On(box, "Set up again: " + tools[1].Name) && On(box, "Set it up: " + tools[2].Name) && On(box, "Close"), "two are set up, the others are not");

			// on with those left: one that fails is told, and the next one opens all the same; the last is given up with its window open
			a_w.Press(box, "Set up each in turn");
			Opens(3, "on with the third");
			a_w.Is(opened.Last() == tools[2].Step, "never one that is set up");
			fails = "it closed at once";
			close.Release();
			Opens(4, "one that failed does not hold up the next");
			fails = null;
			a_w.Is(Walker.Until(() => Walker.Words(box).Contains("it closed at once", StringComparison.Ordinal), 5), "and says why: " + Walker.Words(box));
			a_w.Press(box, "Stop waiting");
			a_w.Press(Walker.Box($"Stop waiting for {tools[3].Name}?"), "Keep waiting");
			Thread.Sleep(300);
			a_w.Is(On(box, "Stop waiting") && !On(box, "Close"), "kept waiting");
			a_w.Press(box, "Stop waiting");
			a_w.Press(Walker.Box($"Stop waiting for {tools[3].Name}?"), "Stop waiting");
			a_w.Is(Walker.Until(() => On(box, "Close"), 5) && Walker.Words(box).Contains("Stopped. The tools left are as they were.", StringComparison.Ordinal) && opened.Count == 4, "given up, and no other opens: " + Walker.Words(box));

			// Mod Organizer in use: asked about, never opened over it
			busy = "the game is running";
			a_w.Press(box, "Set it up: " + tools[2].Name);
			var asks = Walker.Box($"{tools[2].Name} cannot open yet");
			a_w.Is(Walker.Words(asks).Contains("The game is running", StringComparison.Ordinal), "why it cannot: " + Walker.Words(asks));
			a_w.Press(asks, "Not now");
			a_w.Is(Walker.Until(() => On(box, "Close"), 5) && opened.Count == 4, "not opened");
			busy = null;

			// the box closed with a tool open: asked about too, then it goes
			a_w.Press(box, "Set it up: " + tools[2].Name);
			Opens(5, "one alone");
			_ = Application.Current.Dispatcher.BeginInvoke(box.Close);
			a_w.Press(Walker.Box($"Stop waiting for {tools[2].Name}?"), "Keep waiting");
			Thread.Sleep(300);
			a_w.Is(Walker.On(() => box.IsVisible), "the box stays");
			_ = Application.Current.Dispatcher.BeginInvoke(box.Close);
			a_w.Press(Walker.Box($"Stop waiting for {tools[2].Name}?"), "Stop waiting");
			a_w.Is(Walker.Gone(box), "the box is gone");
			// nothing was really kept: every one of them is there to be set up, and all of them gone through end with that word
			box = Box();
			opened.Clear();
			close.Release(tools.Count);
			a_w.Press(box, "Set up each in turn");
			a_w.Is(Walker.Until(() => Walker.Words(box).Contains("That was the last one.", StringComparison.Ordinal), 20) && opened.SequenceEqual(tools.Select(t => t.Step)), "all of them, in the setup's order: " + string.Join(", ", opened));
			a_w.Press(box, "Set up each in turn");
			a_w.Is(Walker.Until(() => Walker.Words(box).Contains("Every tool is set up already.", StringComparison.Ordinal), 5) && opened.Count == tools.Count, "once more: nothing opens");
			a_w.Press(box, "Close");
			a_w.Is(Walker.Gone(box), "closed");
		} finally {
			(ToolOpen.BusyLook, ToolOpen.LearnWith) = (look, learn);
		}
	}

	static void WalkOthers(Walker a_w, FakeMo2 f)
	{
		var home = Walker.Home();
		var model = Walker.Model();
		var profiles = Walker.On(() => (ComboBox)Application.Current.MainWindow!.FindName("ProfileBox"));
		// (its setup is brought in by another half of the walk: without that one it is made here)
		if (!Directory.GetFiles(a_w.Setups, "*.json").Any(x => Setup.Load(x).Profile == "Other")) {
			Walker.On(() => profiles.SelectedItem = "Other");
			a_w.Press(Walker.Box("No setup for this profile yet"), "Make a setup");
			var make = Walker.Box("New setup");
			a_w.Is(Walker.Until(() => Walker.On(() => Walker.Find<TextBox>(make, "Setup name").Text) == "Other", 10), "the box has the profile's name");
			a_w.Press(make, "Make the setup");
			a_w.Is(Walker.Gone(make) && Walker.Until(() => Walker.Model().Setup?.Name == "Other", 10), "a setup for it is made: " + Walker.Message());
			Thread.Sleep(500);
			Walker.On(() => profiles.SelectedItem = "Test");
			_ = Walker.Until(() => Walker.Model().Setup?.Profile == "Test", 10);
			Thread.Sleep(500);
		}
		// a profile that has a setup shows it, one that has none is offered one
		Walker.On(() => profiles.SelectedItem = "Other");
		a_w.Is(Walker.Until(() => Walker.Model().Setup?.Profile == "Other", 10), "the setup of the profile picked: " + Walker.Model().Setup?.Name);
		Thread.Sleep(500);
		Walker.On(() => profiles.SelectedItem = "Third");
		a_w.Press(Walker.Box("No setup for this profile yet"), "Not now");
		a_w.Is(Walker.Until(() => Walker.On(() => profiles.SelectedItem as string) == "Other", 5), "not taken: the list goes back to the setup shown");
		Walker.On(() => profiles.SelectedItem = "Third");
		a_w.Press(Walker.Box("No setup for this profile yet"), "Make a setup");
		var box = Walker.Box("New setup");
		a_w.Is(Walker.Until(() => Walker.On(() => Walker.Find<ComboBox>(box, "Profile").SelectedItem as string) == "Third" && Walker.On(() => Walker.Find<TextBox>(box, "Setup name").Text) == "Third", 10), "the box has it picked");
		a_w.Press(box, "Make the setup");
		a_w.Is(Walker.Gone(box) && Walker.Until(() => Walker.Model().Setup?.Name == "Third", 10), "and made: " + Walker.Message());
		// its file damaged by something else: said, and the copy brought back
		var file = Walker.Model().Setup!.File;
		var tick = Walker.All<CheckBox>(home).First(c => Walker.On(() => c.DataContext is ToolRunner.App.StepRow { Key: "texgen" }));
		a_w.Press(tick);
		a_w.Is(Walker.Until(() => Setup.Load(file).Steps.Any(s => s.Key == "texgen" && !s.On), 15), "TexGen's tick is saved: " + Walker.Message());
		var good = Json(File.ReadAllText(file));
		_ = WalkSetup(a_w);
		File.WriteAllText(file, "{ \"steps\": [ { ");
		Walker.On(() => model.SelectedSetup = model.Setups.Single(s => s.Name == "First"));
		_ = Walker.Until(() => Walker.Model().Setup?.Name == "First", 10);
		Walker.On(() => model.SelectedSetup = model.Setups.Single(s => s.Name == "Third"));
		a_w.Is(Walker.Until(() => Walker.On(() => model.SetupFault) != null, 10), "damage is said: " + Walker.Message());
		a_w.Press(home, "Settings");
		var settings = Walker.Box("Settings");
		// (the box is there a moment before what it holds is drawn)
		Button? back = null;
		_ = Walker.Until(() => (back = Walker.All<Button>(settings).SingleOrDefault(b => Walker.On(() => SaidName(b)).StartsWith("Bring back the copy of", StringComparison.Ordinal))) != null, 10);
		a_w.Is(back != null, "a copy is offered: " + Walker.Words(settings));
		if (back != null) {
			a_w.Press(back);
			a_w.Is(Walker.Until(() => Walker.Model().Setup?.Name == "Third", 10), "brought back: " + Walker.Message());
			a_w.Is(Json(File.ReadAllText(file))["steps"]!.AsArray().Count == good["steps"]!.AsArray().Count, "whole again");
		}
		_ = Application.Current.Dispatcher.BeginInvoke(settings.Close);
		Walker.Gone(settings);
		// a mod ticked in Mod Organizer: noticed
		Walker.On(() => model.SelectedSetup = model.Setups.Single(s => s.Name == "First"));
		_ = Walker.Until(() => Walker.Model().Setup?.Name == "First", 10);
		Thread.Sleep(3500);
		Walker.On(() => model.Say("", ""));
		var list = Path.Combine(f.ProfileDir, "modlist.txt");
		File.WriteAllText(list, File.ReadAllText(list).Replace("+Replaced", "-Replaced", StringComparison.Ordinal));
		a_w.Is(Walker.Until(() => Walker.Message().Contains("Mod Organizer changed", StringComparison.Ordinal), 20), "a change in Mod Organizer is noticed: " + Walker.Message());
	}

	// the program started once more while its window is open (by Mod Organizer's Tools menu)
	static int WindowAgain(string[] a_args)
	{
		var exit = -1;
		var start = new Thread(() => exit = ToolRunner.App.Program.Main(a_args));
		start.SetApartmentState(ApartmentState.STA);
		start.Start();
		start.Join();
		return exit;
	}

	static void WalkAgain(Walker a_w, FakeMo2 f)
	{
		var home = Walker.Home();
		var model = Walker.Model();
		Walker.On(() => model.SelectedSetup = model.Setups.Single(s => s.Name == "First"));
		_ = Walker.Until(() => Walker.Model().Setup?.Name == "First", 10);
		(int Exit, double Seconds) Again(string a_profile)
		{
			var sw = System.Diagnostics.Stopwatch.StartNew();
			using var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Environment.ProcessPath!, ["--for-profile", a_profile, "--mo2", f.Exe, "--base", f.Instance]) { UseShellExecute = false, CreateNoWindow = true })!;
			if (!p.WaitForExit(300_000)) {
				p.Kill();
				return (-99, sw.Elapsed.TotalSeconds);
			}
			return (p.ExitCode, sw.Elapsed.TotalSeconds);
		}
		// (more than once: that a window came up again after one press says little of the next)
		var (exit, took) = (0, 0.0);
		for (var round = 0; round < 7; ++round) {
			var to = round % 2 == 0 ? "Other" : "Test";
			Walker.On(() => home.WindowState = WindowState.Minimized);
			Thread.Sleep(300 - 50 * round);
			(exit, took) = Again(to);
			var up = exit == 0 && Walker.Until(() => Walker.On(() => home.WindowState) != WindowState.Minimized && Walker.Model().Setup?.Profile == to, 5);
			a_w.Is(up, $"the open window comes up on that profile, and the second start ends (time {round + 1}): {exit}, {took:0.0} s, {Walker.Model().Setup?.Profile}, {Walker.On(() => home.WindowState)}");
			if (!up) {
				break;
			}
		}
		Console.WriteLine($"       the second start took {took:0.0} s");
		// a box that waits stays where it is
		a_w.Press(home, "New setup");
		var box = Walker.Box("New setup");
		(exit, _) = Again("Test");
		a_w.Is(exit == 0 && Walker.On(() => box.IsVisible) && Walker.Until(() => Walker.Model().Setup?.Profile == "Test", 5), $"with a box open: {exit}, {Walker.Model().Setup?.Profile}");
		a_w.Press(box, "Cancel");
		Walker.Gone(box);
		// three at once
		var many = Enumerable.Range(0, 3).Select(_ => Task.Run(() => Again("Other"))).ToArray();
		Task.WaitAll(many);
		a_w.Is(many.All(m => m.Result.Exit == 0), "three in one moment: " + string.Join(", ", many.Select(m => m.Result)));
		// callers that are no second start of the program, or one that froze: none of them may leave the window deaf
		foreach (var (what, sends, stays) in new[] { ("rubbish", "\0\u0001{{[\n", 0), ("nothing in its list", "[null, null]\n", 0), ("no list", "{\"a\":1}\n", 0), ("a word of no meaning", "[\"--for-profile\"]\n", 0),
			("far too much", new string('x', 60_000), 0), ("one that hangs up", "", 0), ("one that never reads its answer", "[]\n", 7000), ("one that never says anything", "", 7000) }) {
			using (var pipe = new System.IO.Pipes.NamedPipeClientStream(".", ToolRunner.App.OneWindow.Name(), System.IO.Pipes.PipeDirection.InOut, System.IO.Pipes.PipeOptions.Asynchronous)) {
				try {
					pipe.Connect(8000);
					if (sends != "") {
						using var late = new CancellationTokenSource(3000);
						pipe.WriteAsync(System.Text.Encoding.UTF8.GetBytes(sends), late.Token).AsTask().GetAwaiter().GetResult();
					}
				} catch (Exception e) when (e is IOException or TimeoutException or OperationCanceledException) {
					// (cut off by the window: as it should be)
				}
				Thread.Sleep(stays);
			}
			var profile = Walker.Model().Setup?.Profile == "Other" ? "Test" : "Other";
			(exit, took) = Again(profile);
			a_w.Is(exit == 0 && Walker.Until(() => Walker.Model().Setup?.Profile == profile, 5), $"after {what} the next start is heard: {exit}, {took:0.0} s, {Walker.Model().Setup?.Profile}");
		}
	}

	static void WalkExtras(Walker a_w, FakeMo2 f)
	{
		var home = Walker.Home();
		var mod = Path.Combine(f.Mods, "Base Mod");
		Directory.CreateDirectory(Path.Combine(mod, AddOns.FolderInMod));
		Directory.CreateDirectory(Path.Combine(mod, "tools"));
		File.WriteAllText(Path.Combine(mod, "tools", "MyPatcher.exe"), "");
		var file = Path.Combine(mod, AddOns.FolderInMod, "patcher.json");
		File.WriteAllText(file, """
			{ "schema": 1, "name": "My Patcher", "author": "A Modder", "page": "https://example.com/p", "program": "tools/MyPatcher.exe", "arguments": "--auto",
			  "output": "My Patcher Output", "minutes": 30, "makes": "MyPatch.esp", "after": "texgen" }
			""");
		Thread.Sleep(3500);
		a_w.Press(home, "Settings");
		var settings = Walker.Box("Settings");
		void Turn(string a_page) => Walker.On(() => Walker.Find<ListBox>(settings, "Settings pages").SelectedIndex = Walker.Find<ListBox>(settings, "Settings pages").Items.IndexOf(a_page));
		Turn("Tools");
		a_w.Press(settings, "Check an add-on file ...");
		PickFile(file);
		a_w.Is(Walker.Until(() => Walker.Message().Contains("That add-on file is right", StringComparison.Ordinal), 10), "its file looked at: " + Walker.Message());
		a_w.Press(settings, "Look for add-ons in this profile");
		a_w.Press(settings, "Add it");
		var asked = Walker.Box("Add this add-on?");
		a_w.Is(Walker.Words(asked).Contains("MyPatcher.exe", StringComparison.Ordinal), "what it starts is said: " + Walker.Words(asked));
		a_w.Press(asked, "Not now");
		Thread.Sleep(300);
		a_w.Is(!WalkSetup(a_w).ToJsonString().Contains("My Patcher", StringComparison.Ordinal), "not taken");
		var copies = Path.Combine(Path.GetDirectoryName(a_w.Setups)!, "Setup backups");
		HashSet<string> Copies() => Directory.Exists(copies) ? [.. Directory.GetFiles(copies)] : [];
		var had = Copies();
		a_w.Press(settings, "Add it");
		a_w.Press(Walker.Box("Add this add-on?"), "Allow it");
		a_w.Is(Walker.Until(() => Walker.On(() => Walker.Model().Steps.Any(s => s.Name == "My Patcher")), 10), "a step of its own: " + Walker.Message());
		a_w.Is(Copies().Except(had).Any(), "the setup as it was before it is kept, as at every save");
		// the entry in Mod Organizer's Tools menu
		Turn("Tools");
		a_w.Press(settings, "Add it to the Tools menu");
		a_w.Is(Walker.Until(() => Directory.Exists(Path.Combine(f.Instance, "plugins")) && Directory.GetFiles(Path.Combine(f.Instance, "plugins"), "*.py", SearchOption.AllDirectories).Length > 0, 10), "the entry is a file in its plugins: " + Walker.Words(settings));
		// language and font
		Turn("Program");
		foreach (var (name, first) in new[] { ("The window's language", "Deutsch"), ("The window's font", "") }) {
			var list = Walker.Find<ComboBox>(settings, name);
			var was = Walker.On(() => list.SelectedIndex);
			Walker.On(() => list.SelectedIndex = first == "" ? 1 : list.Items.IndexOf(first));
			Thread.Sleep(600);
			a_w.Is(Walker.On(() => list.SelectedIndex) != was && (first == "" || Walker.Words(settings).Contains("applies the next time", StringComparison.Ordinal)), $"{name}: {Walker.On(() => list.SelectedItem)}");
			Walker.On(() => Walker.Find<ComboBox>(settings, name).SelectedIndex = was);
			Thread.Sleep(600);
		}
		_ = Application.Current.Dispatcher.BeginInvoke(settings.Close);
		Walker.Gone(settings);
		// the add-on's step deleted, which only the setup knows
		Walker.On(() => (Walker.Model().SelectedStep = Walker.Model().Steps.Single(s => s.Name == "My Patcher")) != null);
		a_w.Choose(StepMenu(), "Delete this step");
		a_w.Press(Walker.Box("Delete My Patcher?"), "Delete");
		a_w.Is(Walker.Until(() => !Walker.On(() => Walker.Model().Steps.Any(s => s.Name == "My Patcher")), 10) && !WalkSetup(a_w).ToJsonString().Contains("My Patcher", StringComparison.Ordinal) && File.Exists(file), "gone from the setup, there in the mod: " + Walker.Message());
	}

	static void WalkDataMoves(Walker a_w, Thread a_window)
	{
		var to = ToolRunner.App.AppPaths.AppDataFolder;
		Walker.Must(!Directory.Exists(to), () => $"{to} is there: not touched");
		var setups = Directory.GetFiles(a_w.Setups).Select(Path.GetFileName).OrderBy(n => n, StringComparer.Ordinal).ToList();
		a_w.Press(Walker.Home(), "Settings");
		var settings = Walker.Box("Settings");
		a_w.Press(settings, "Keep data through updates ...");
		var asked = Walker.Box("Keep data through updates");
		a_w.Press(asked, Walker.On(() => SaidName(Walker.All<Button>(asked).First(b => !b.IsCancel))));
		a_w.Press(Walker.Box("Moved"), "Close");
		a_w.Is(a_window.Join(TimeSpan.FromMinutes(5)), "the window closes");
		a_w.Is(Directory.GetFiles(Path.Combine(to, "Setups")).Select(Path.GetFileName).OrderBy(n => n, StringComparer.Ordinal).SequenceEqual(setups), "every setup is there: " + string.Join(", ", Directory.GetFiles(Path.Combine(to, "Setups"))));
		a_w.Is(!Directory.Exists(a_w.Setups), "and none is left where they were");
		Directory.Delete(to, true);
	}

	static void WalkDataGoes(Walker a_w, Thread a_window)
	{
		a_w.Press(Walker.Home(), "Settings");
		var settings = Walker.Box("Settings");
		foreach (var (keep, go) in new[] { (true, false), (true, true) }) {
			a_w.Press(settings, "Remove program data ...");
			var first = Walker.Box("Keep the setups?");
			a_w.Press(first, "Keep the setups");
			var asked = Walker.Box("Remove the program's data");
			var words = Walker.Words(asked);
			a_w.Is(words.Contains("These stay:", StringComparison.Ordinal) && keep, "what goes and what stays: " + words);
			a_w.Press(asked, go ? "Send them to the Recycle Bin" : "Keep everything");
			if (!go) {
				Walker.Gone(asked);
				a_w.Is(Directory.Exists(Path.Combine(a_w.Data, "Runs")), "nothing went");
			}
		}
		if (Walker.Until(() => Walker.Titles().Contains("Removed", StringComparison.Ordinal), 60)) {
			a_w.Press(Walker.Box("Removed"), "Close");
			a_w.Is(a_window.Join(TimeSpan.FromMinutes(5)), "the window closes");
		} else {
			a_w.Is(false, "not removed: " + Walker.Words(settings));
		}
		a_w.Is(Directory.GetFiles(a_w.Setups, "*.json").Length > 0 && !Directory.Exists(Path.Combine(a_w.Data, "Runs")), "the setups stay, the rest is gone: " + string.Join(", ", Directory.GetFileSystemEntries(a_w.Data).Select(Path.GetFileName)));
	}
}
