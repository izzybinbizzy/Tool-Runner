using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using ToolRunner;
using ToolRunner.Steps;

namespace ToolRunner.Tests;

// The tools' windows, for real: a second copy of the tests shows Windows' own message boxes, or a window laid out as a tool's is,
// and the program reads and presses them through UI Automation as it does in a run. Wine has no UI Automation: there these
// tests say so and look at nothing
public static partial class Program
{
	[DllImport("user32.dll", CharSet = CharSet.Unicode)]
	static extern int MessageBoxW(nint a_owner, string a_text, string a_title, uint a_type);

	[DllImport("user32.dll", CharSet = CharSet.Unicode)]
	static extern bool SetDlgItemTextW(nint a_box, int a_id, string a_text);

	[DllImport("kernel32.dll", CharSet = CharSet.Ansi, BestFitMapping = false, ThrowOnUnmappableChar = true)]
	static extern nint GetProcAddress(nint a_module, string a_name);

	static bool OnWine() => GetProcAddress(NativeLibrary.Load("ntdll.dll"), "wine_get_version") != 0;

	static bool NoUiAutomation()
	{
		if (OnWine()) {
			Console.WriteLine("      (Wine has no UI Automation: not looked at here)");
			return true;
		}
		return false;
	}

	// what a copy started with -window shows; its exit code is the button that was pressed
	static int StandInWindow(string a_kind)
	{
		const uint YesNo = 4, YesNoCancel = 3, Question = 0x20;
		switch (a_kind) {
			case "question":
				return MessageBoxW(0, "Save the changes to Skyrim.ini?", "Some Tool", YesNo | Question);
			case "notice":
				return MessageBoxW(0, "All done.", "Some Tool", 0);
			case "own words":
				// TexGen's last question: buttons of its own under the ids of Yes, No and Cancel
				new Thread(() => {
					for (var i = 0; i < 100; ++i) {
						foreach (var h in Native.TopWindowsOf([Environment.ProcessId]).Where(h => Native.ClassName(h) == "#32770")) {
							SetDlgItemTextW(h, 6, "Check log");
							SetDlgItemTextW(h, 7, "Restart");
							SetDlgItemTextW(h, 2, "Zip and Exit");
							return;
						}
						Thread.Sleep(50);
					}
				}) { IsBackground = true }.Start();
				return MessageBoxW(0, "TexGen completed successfully.", "TexGen", YesNoCancel);
			case "ticks": {
				// every third row ticked at first; what is ticked at its end goes to its output
				System.Windows.Forms.Application.EnableVisualStyles();
				var list = new System.Windows.Forms.CheckedListBox { Dock = System.Windows.Forms.DockStyle.Fill };
				for (var i = 0; i < 40; ++i) {
					list.Items.Add("World" + i.ToString(System.Globalization.CultureInfo.InvariantCulture), i % 3 == 0);
				}
				using var form = new System.Windows.Forms.Form { Text = "Worlds", Width = 300, Height = 260, Controls = { list } };
				System.Windows.Forms.Application.Run(form);
				Console.WriteLine(string.Join(",", list.CheckedItems.Cast<string>()));
				return 0;
			}
			default:
				return 99;
		}
	}

	static Process ShowWindow(string a_kind) => Process.Start(new ProcessStartInfo(Environment.ProcessPath!) { ArgumentList = { "-window", a_kind }, UseShellExecute = false })!;

	static T Soon<T>(Func<T?> a_look, string a_what, int a_seconds = 30) where T : class
	{
		for (var sw = Stopwatch.StartNew(); sw.Elapsed < TimeSpan.FromSeconds(a_seconds);) {
			if (a_look() is { } there) {
				return there;
			}
			Thread.Sleep(100);
		}
		throw new InvalidOperationException("not seen in " + a_seconds + " s: " + a_what);
	}

	static int EndOf(Process a_p) => a_p.WaitForExit(15_000) ? a_p.ExitCode : throw new InvalidOperationException("the box is still open");

	// Windows' own boxes: read whole, their buttons told apart, the right one pressed
	static void T_RealBoxesAreReadAndAnswered()
	{
		if (NoUiAutomation()) {
			return;
		}
		(Process P, Uia.Box Box) Shown(string a_kind, Func<Uia.Box, bool>? a_when = null)
		{
			var p = ShowWindow(a_kind);
			try {
				return (p, Soon(() => Uia.Boxes([p.Id]).FirstOrDefault(b => b.Buttons.Count > 0 && (a_when?.Invoke(b) ?? true)), a_kind));
			} catch {
				p.Kill();
				throw;
			}
		}
		var (question, box) = Shown("question");
		using (question) {
			Equal("Some Tool", box.Title, "its title");
			Check(box.Text.Contains("Save the changes to Skyrim.ini?", StringComparison.Ordinal), "its words: " + box.Text);
			Equal("Yes,No", string.Join(",", Uia.BoxNames(box.Buttons)), "its buttons, the title bar's Close not among them");
			Check(Uia.NoByPlace(box.Buttons) is { } last && Uia.StandardName(Uia.AutomationId(last)) == "No", "No stands last");
			Check(Uia.Button(box.Element, "OK", "Close") == null, "nothing to acknowledge in a question");
			Check(Uia.Button(box.Element, "No") is { } no && Uia.Press(no), "No is there and pressed");
			Equal(7, EndOf(question), "and it was No");
			Equal(0, Uia.Boxes([question.Id]).Count, "gone with its program");
			Equal("", Uia.TextOf(box.Element), "a box that is gone reads as nothing, and is no error");
			Check(!Uia.Press(box.Buttons[0]), "nor can it be pressed");
		}
		var (notice, one) = Shown("notice");
		using (notice) {
			Equal("OK", string.Join(",", Uia.BoxNames(one.Buttons)), "a notice's lone button, which Windows gives Cancel's id");
			Check(Uia.Button(one.Element, "OK", "Close") is { } ok && Uia.Press(ok), "acknowledged");
			Equal(1, EndOf(notice), "by its OK");
		}
		var (own, three) = Shown("own words", b => b.Buttons.Any(x => Uia.Name(x) == "Zip and Exit"));
		using (own) {
			Equal("Check log,Restart,Zip and Exit", string.Join(",", Uia.BoxNames(three.Buttons)), "a tool's own words under Windows' ids stay its own");
			Check(Uia.Button(three.Element, "No") == null && Uia.Button(three.Element, "Cancel", "OK", "Yes") == null, "and none of them is taken for Windows' button");
			Check(Uia.Button(three.Element, "Zip and Exit") is { } exit && Uia.Press(exit), "the one asked for is pressed");
			Equal(2, EndOf(own), "by its own words");
		}
	}

	// ----- a Synthesis of paper: the layout, names and words of its window (its source, 0.36.6 and 0.37.1) -----

	const string InsideMo2 = "TOOL_RUNNER_TEST_INSIDE_MO2";

	// It reads what it is from "stand-in.txt" beside it: "mo2 mode" or "no mode", "asks" (its question at the first start inside
	// Mod Organizer), and "group <name>" for each group. "overwrite <folder>": where a plugin it makes lands
	static int FakeSynthesis()
	{
		var here = AppContext.BaseDirectory;
		var what = File.ReadAllLines(Path.Combine(here, "stand-in.txt"));
		var inside = Environment.GetEnvironmentVariable(InsideMo2) == "1";
		var mode = what.Contains("mo2 mode");
		var groups = what.Where(l => l.StartsWith("group ", StringComparison.Ordinal)).Select(l => l[6..]).ToList();
		var overwrite = what.First(l => l.StartsWith("overwrite ", StringComparison.Ordinal))[10..];
		File.AppendAllText(Path.Combine(here, "starts.txt"), (inside ? "inside" : "outside") + "\n");
		var ui = new Thread(() => {
			var window = new Window { Title = "Synthesis", Width = 700, Height = 500, ShowActivated = false, Left = 40, Top = 40 };
			static Button Named(string a_id, object? a_content = null)
			{
				var b = new Button { Name = a_id, Content = a_content ?? new Grid { Width = 25, Height = 25 }, Margin = new Thickness(4) };
				return b;
			}
			void Run(IReadOnlyList<string> a_groups)
			{
				var said = new TextBlock { Text = "Patching" };
				window.Content = said;
				_ = Task.Run(() => {
					var log = Path.Combine(here, "logs", DateTime.Now.ToString("MM-dd-yyyy HH'h'mm'm'ss's'", System.Globalization.CultureInfo.InvariantCulture) + ".log");
					Directory.CreateDirectory(Path.GetDirectoryName(log)!);
					void Log(string a_line) => File.AppendAllText(log, $"{DateTime.Now:HH:mm:ss} [INF] [T1] {a_line}\r\n");
					foreach (var g in a_groups) {
						Log($"================= Starting Group Run: {g} =================");
						Log("================= Starting Patcher Some Patcher Run =================");
						Thread.Sleep(1500);
						FakeMo2.Plugin(Path.Combine(overwrite, g + ".esp"), false, "Skyrim.esm");
						window.Dispatcher.Invoke(() => said.Text = "Patched " + g);
					}
					Log("Finished patcher run");
				});
			}
			void Main()
			{
				// (the list first, the button for all of them below it: the order UI Automation gives them in)
				var body = new Grid { RowDefinitions = { new(), new() { Height = GridLength.Auto }, new() { Height = GridLength.Auto } } };
				var list = new ListBox { Name = "GroupsList" };
				var runs = new List<Button>();
				foreach (var g in groups) {
					var row = new StackPanel { Orientation = Orientation.Horizontal };
					row.Children.Add(new TextBlock { Text = g });
					var one = Named("GoButton");
					one.Click += (_, _) => Run([g]);
					runs.Add(one);
					row.Children.Add(one);
					list.Items.Add(new ListBoxItem { Content = row });
				}
				var all = Named("GoButton");
				all.Click += (_, _) => Run(groups);
				all.IsEnabled = false;
				runs.Add(all);
				var status = new TextBlock { Text = "Preparing patchers" };
				if (mode && !inside) {
					runs.ForEach(b => b.Visibility = Visibility.Collapsed);
				} else {
					status.Visibility = Visibility.Collapsed;
				}
				foreach (var (part, at) in new (UIElement, int)[] { (list, 0), (all, 1), (status, 2) }) {
					Grid.SetRow(part, at);
					body.Children.Add(part);
				}
				window.Content = body;
				var built = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
				built.Tick += (_, _) => {
					built.Stop();
					all.IsEnabled = true;
					status.Text = "Building complete.  Open in MO2 to run";
				};
				built.Start();
			}
			if (inside && what.Contains("asks")) {
				var page = new StackPanel();
				page.Children.Add(new TextBlock { Text = "Detected Mod Organizer 2" });
				page.Children.Add(new CheckBox { Name = "EnableMo2ModeBox", Content = "Enable MO2 mode", IsChecked = true });
				page.Children.Add(Named("ConfirmButton", "Confirm"));
				window.Content = page;
			} else {
				Main();
			}
			window.ShowDialog();
		});
		ui.SetApartmentState(ApartmentState.STA);
		ui.Start();
		ui.Join();
		return 0;
	}

	// The whole step against that window: built outside Mod Organizer, run inside it, every group's plugin made and filed. A
	// console stands in for Mod Organizer: it starts what it is handed as a child of its own
	static void T_SynthesisIsBuiltRunAndEveryGroupMade()
	{
		if (NoUiAutomation()) {
			return;
		}
		var scratch = Path.Combine(Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory))!, "Tool Runner test synthesis " + Guid.NewGuid().ToString("N"));
		var (quiet, limit, poll) = (Mo2Control.ReadyQuiet, Mo2Control.ReadyLimit, Mo2Control.Poll);
		try {
			Directory.CreateDirectory(scratch);
			foreach (var file in Directory.GetFiles(AppContext.BaseDirectory)) {
				File.Copy(file, Path.Combine(scratch, Path.GetFileName(file)));
			}
			var exe = Path.Combine(scratch, "Synthesis.exe");
			File.Copy(Environment.ProcessPath!, exe);
			(Mo2Control.ReadyQuiet, Mo2Control.ReadyLimit, Mo2Control.Poll) = (TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(20), TimeSpan.FromMilliseconds(100));

			(string? Failed, string Made, string Starts) Step(params string[] a_what)
			{
				using var f = new FakeMo2();
				File.Copy(Path.Combine(Environment.SystemDirectory, "cmd.exe"), f.Exe, true);
				var ini = Path.Combine(f.Instance, "ModOrganizer.ini");
				File.WriteAllText(ini, File.ReadAllText(ini).Replace("size=1\r\n", $"size=2\r\n2\\title=Synthesis\r\n2\\binary={exe.Replace('\\', '/')}\r\n2\\arguments=\r\n", StringComparison.Ordinal));
				File.WriteAllLines(Path.Combine(scratch, "stand-in.txt"), [.. a_what, "overwrite " + f.Overwrite]);
				File.Delete(Path.Combine(scratch, "starts.txt"));
				f.Mod("Synthesis Output", ("Old Group.esp", false, []));
				var list = Path.Combine(f.ProfileDir, "modlist.txt");
				File.WriteAllText(list, File.ReadAllText(list).Replace("+Needs B", "+Synthesis Output\r\n+Needs B", StringComparison.Ordinal));
				f.WriteSetup(("synthesis", new JsonObject { ["executable"] = "Synthesis", ["output_mod"] = "Synthesis Output", ["build_min"] = 1 }));
				var ctx = StepContext(f, "synthesis");
				Process? mo2 = null;
				ctx.Control.ReadyProbe = () => new(true, true, TimeSpan.Zero, null);
				ctx.Control.Launch = (cmd, folder) => {
					if (!cmd.Contains(" run ", StringComparison.Ordinal)) {
						mo2 = Process.Start(new ProcessStartInfo(f.Exe) { Arguments = "/d /q /k", UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, Environment = { [InsideMo2] = "1" } })!;
						// (it has no window to close: it goes once the tool it started has come and gone)
						_ = Task.Run(() => {
							var came = false;
							while (!mo2.HasExited) {
								var there = Procs.Pids("Synthesis.exe").Count > 0;
								if (came && !there) {
									mo2.Kill();
								}
								came |= there;
								Thread.Sleep(200);
							}
						});
						return mo2.Id;
					}
					mo2!.StandardInput.WriteLine($"start \"\" \"{exe}\"");
					return mo2.Id;
				};
				string? failed = null;
				try {
					new SynthesisStep().Run(ctx, new StepSettings(ctx.Setup.StepSettings("synthesis")!));
				} catch (StepFailedException e) {
					failed = e.Message;
				} finally {
					foreach (var p in Process.GetProcessesByName("Synthesis")) {
						using (p) {
							p.Kill();
						}
					}
					if (mo2 is { HasExited: false }) {
						mo2.Kill();
					}
					mo2?.Dispose();
					ctx.Log.Dispose();
				}
				var made = string.Join(",", Directory.GetFiles(Path.Combine(f.Mods, "Synthesis Output"), "*.esp").Select(Path.GetFileName).Order(StringComparer.Ordinal));
				Console.WriteLine("      " + string.Join(", ", a_what) + ": " + (failed ?? "done") + " - " + made);
				return (failed, made, File.ReadAllText(Path.Combine(scratch, "starts.txt")).Trim().Replace('\n', ','));
			}

			var now = Step("mo2 mode", "group First", "group Second");
			Check(now.Failed == null && now.Starts == "outside,inside", $"built outside, run inside ({now.Starts}): {now.Failed}");
			Equal("First.esp,Second.esp", now.Made, "every group's plugin, not the first group's alone, and no old one");
			var off = Step("no mode", "group First", "group Second");
			Check(off.Failed == null, "with its MO2 mode off, or before it had one, nothing says \"Building complete\": " + off.Failed);
			Equal("First.esp,Second.esp", off.Made, "every group then too");
			var asks = Step("mo2 mode", "asks", "group First");
			Check(asks.Failed != null && RunnerErrors.Find(asks.Failed)?.Code == "TR-333", "its question at the first start is told as what it is: " + asks.Failed);
			Equal("Old Group.esp", asks.Made, "and the old output is still there");
		} finally {
			(Mo2Control.ReadyQuiet, Mo2Control.ReadyLimit, Mo2Control.Poll) = (quiet, limit, poll);
			for (var i = 0; i < 20 && Directory.Exists(scratch); i++) {
				try {
					Directory.Delete(scratch, true);
				} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
					Thread.Sleep(250);
				}
			}
		}
	}

	// asked before the run: its settings say whether its question has been answered
	static void T_SynthesisThatAsksFirstIsSaidBeforeTheRun()
	{
		using var f = new FakeMo2();
		var dir = Path.Combine(f.Root, "Synthesis");
		Directory.CreateDirectory(dir);
		var exe = Path.Combine(dir, "Synthesis.exe");
		File.WriteAllText(exe, "");
		var ini = Path.Combine(f.Instance, "ModOrganizer.ini");
		File.WriteAllText(ini, File.ReadAllText(ini).Replace("size=1\r\n", $"size=2\r\n2\\title=Synthesis\r\n2\\binary={exe.Replace('\\', '/')}\r\n2\\arguments=\r\n", StringComparison.Ordinal));
		var mo2 = Mo2Instance.Load(f.Exe, f.Instance);
		var s = new StepSettings(new JsonObject { ["executable"] = "Synthesis", ["output_mod"] = "Output A" });
		List<Issue> Blocking() => [.. new SynthesisStep().Check(new CheckContext { Setup = f.WriteSetup(("synthesis", [])), Mo2 = mo2, Profile = ProfileOf(f), States = ProfileOf(f).States() }, s).Where(i => i.Blocking)];
		Equal(0, Blocking().Count, "no settings yet: not known");
		var gui = Path.Combine(dir, "GuiSettings.json");
		File.WriteAllText(gui, """{ "Version": 2, "ShowHelp": true, "HasSeenMo2Prompt": false }""");
		Check(Blocking().Single() is { } i && RunnerErrors.Find(i.Text)?.Code == "TR-333", "not answered yet");
		File.WriteAllText(gui, """{ "Version": 2, "ShowHelp": true, "HasSeenMo2Prompt": true }""");
		Equal(0, Blocking().Count, "answered");
		File.WriteAllText(gui, """{ "Version": 2, "ShowHelp": true }""");
		Equal(0, Blocking().Count, "an older version does not ask");
		File.WriteAllText(gui, "{ broken");
		Equal(0, Blocking().Count, "a file that does not read says nothing");
	}

	// A tick list as this Windows draws it - Windows 11 fills a ticked box with a color, Windows 10 draws a dark tick on
	// white - is read row by row, scrolled, and set to the rows asked for
	static void T_ARealTickListIsReadAndSet()
	{
		if (OnWine()) {
			Console.WriteLine("      (Wine draws no window into a picture: not looked at here)");
			return;
		}
		using var p = Process.Start(new ProcessStartInfo(Environment.ProcessPath!) { ArgumentList = { "-window", "ticks" }, UseShellExecute = false, RedirectStandardOutput = true })!;
		try {
			var list = nint.Parse(Soon(() => Native.TopWindowsOf([p.Id]).SelectMany(Native.ChildWindows).Where(h => Native.ClassName(h).Contains("LISTBOX", StringComparison.OrdinalIgnoreCase))
				.Select(h => h.ToString(System.Globalization.CultureInfo.InvariantCulture)).FirstOrDefault(), "the list"), System.Globalization.CultureInfo.InvariantCulture);
			Thread.Sleep(1000);
			var names = Enumerable.Range(0, 40).Select(i => "World" + i.ToString(System.Globalization.CultureInfo.InvariantCulture)).ToList();
			var pic = Capture.Client(list)!;
			for (var y = 0; y < 34 && y < pic.Height; ++y) {
				Console.WriteLine("      " + string.Concat(Enumerable.Range(0, 18).Select(x => pic.At(x, y) is var (r, g, b) && Math.Max(r, Math.Max(g, b)) - Math.Min(r, Math.Min(g, b)) > 60 ? '*' : (r + g + b) / 3 < 100 ? '#' : (r + g + b) / 3 < 200 ? '+' : '.')));
			}
			var now = CheckList.Ticks(list, names.Count);
			Equal(string.Join(",", names.Where((_, i) => i % 3 == 0)), string.Join(",", names.Where((_, i) => now[i])), "the ticks as they are drawn");
			using var f = new FakeMo2();
			f.WriteSetup(("xlodgen", []));
			var ctx = StepContext(f, "xlodgen");
			bool Want(string a_name) => a_name.EndsWith('5') || a_name == "World0" || a_name == "World39";
			var changed = CheckList.Set(ctx, list, [.. names], Want);
			ctx.Log.Dispose();
			Check(changed > 0, "rows changed");
			foreach (var h in Native.TopWindowsOf([p.Id])) {
				Native.PostMessage(h, Native.WM_CLOSE, 0, 0);
			}
			Equal(string.Join(",", names.Where(Want)), p.StandardOutput.ReadToEnd().Trim(), "what the list itself says is ticked");
		} finally {
			if (!p.WaitForExit(5000)) {
				p.Kill();
			}
		}
	}
}
