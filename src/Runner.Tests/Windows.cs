// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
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

	[DllImport("kernel32.dll")]
	static extern bool FreeConsole();

	const nint PerMonitor = -4;

	[DllImport("user32.dll")]
	static extern nint SetThreadDpiAwarenessContext(nint a_context);

	[DllImport("user32.dll")]
	static extern nint GetThreadDpiAwarenessContext();

	[DllImport("user32.dll")]
	static extern bool AreDpiAwarenessContextsEqual(nint a_one, nint a_other);

	static bool OnWine() => GetProcAddress(NativeLibrary.Load("ntdll.dll"), "wine_get_version") != 0;

	// what a copy started with -window shows; its exit code is the button that was pressed
	static int StandInWindow(string a_kind)
	{
		const uint YesNo = 4, Question = 0x20;
		switch (a_kind) {
			case "question":
				return MessageBoxW(0, "Save the changes to Skyrim.ini?", "Some Tool", YesNo | Question);
			case "notice":
				return MessageBoxW(0, "All done.", "Some Tool", 0);
			case "own words":
				// TexGen's last question: buttons of its own under the ids of Yes, No and Cancel
				return OwnWords("TexGen completed successfully.", "TexGen", "Check log", "Restart", "Zip and Exit");
			case "late button": {
				// Windows' box as it stands for a moment while it is made: there, and its button not yet
				const uint Child = 0x40000000, Shown = 0x10000000, Popup = 0x80000000;
				var box = CreateWindowExW(0, "#32770", "Some Tool", Popup | Shown, 60, 60, 260, 120, 0, 0, 0, 0);
				using var t = new System.Windows.Forms.Timer { Interval = 2000, Enabled = true };
				t.Tick += (_, _) => {
					t.Stop();
					CreateWindowExW(0, "BUTTON", "OK", Child | Shown, 80, 40, 80, 26, box, 1, 0, 0);
				};
				System.Windows.Forms.Application.Run();
				return 0;
			}
			case "ticks" or "late ticks" or "nothing yet" or "nothing ever" or "last row late" or "old page" or "stands still": {
				// every third row ticked at first; what is ticked at its end goes to its output
				System.Windows.Forms.Application.EnableVisualStyles();
				var list = new TickList(a_kind == "late ticks", a_kind switch { "nothing yet" => 4, "nothing ever" => 1000, _ => 0 }) { Dock = System.Windows.Forms.DockStyle.Fill, Behind = a_kind is "last row late" or "old page" or "stands still" ? a_kind : "" };
				for (var i = 0; i < 40; ++i) {
					list.Add("World" + i.ToString(System.Globalization.CultureInfo.InvariantCulture), i % 3 == 0);
				}
				using var form = new System.Windows.Forms.Form { Text = "Worlds", Width = 300, Height = 260, Controls = { list } };
				System.Windows.Forms.Application.Run(form);
				Console.WriteLine(string.Join(",", list.Ticked));
				return 0;
			}
			default:
				return 99;
		}
	}

	// Windows' box with a program's own words on its Yes, No and Cancel (6, 7 and 2)
	static int OwnWords(string a_text, string a_title, string a_yes, string a_no, string a_cancel)
	{
		new Thread(() => {
			for (var i = 0; i < 100; ++i) {
				foreach (var h in Native.TopWindowsOf([Environment.ProcessId]).Where(h => Native.ClassName(h) == "#32770")) {
					SetDlgItemTextW(h, 6, a_yes);
					SetDlgItemTextW(h, 7, a_no);
					SetDlgItemTextW(h, 2, a_cancel);
					return;
				}
				Thread.Sleep(50);
			}
		}) { IsBackground = true }.Start();
		return MessageBoxW(0, a_text, a_title, 3);
	}

	// A tick list as Delphi's is (TCheckListBox): Windows' plain list box, whose rows tell UI Automation no tick, with a box drawn
	// in this Windows' own look one point from the start of each row, and a Space that changes the selected row's tick at once
	sealed class TickList : System.Windows.Forms.ListBox
	{
		readonly HashSet<int> _on = [];

		public TickList(bool a_late = false, int a_blind = 0)
		{
			_late = a_late;
			_blind = a_blind;
			if (a_blind > 0) {
				var t = new System.Windows.Forms.Timer { Interval = a_blind * 1000, Enabled = true };
				t.Tick += (_, _) => {
					t.Dispose();
					_blind = 0;
					Invalidate();
				};
			}
			DrawMode = System.Windows.Forms.DrawMode.OwnerDrawFixed;
			ItemHeight = 15;
		}

		// a busy PC: the list shows a tick two seconds after it was set, and the third press of all is lost
		readonly bool _late;
		// so many seconds it shows nothing at all
		int _blind;
		HashSet<int> _shown = [];
		int _presses;

		// for most of a second after a scroll its last row is not painted yet ("last row late"), or it shows what it did before ("old page");
		// or its window answers nothing for longer than one message is given, once ("stands still")
		[System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
		public string Behind { get; init; } = "";
		(int Was, int Is) _tops;
		bool _behindNow;

		public IEnumerable<string> Ticked => Items.Cast<string>().Where((_, i) => _on.Contains(i));

		public void Add(string a_row, bool a_on)
		{
			if (a_on) {
				_on.Add(Items.Count);
				_shown.Add(Items.Count);
			}
			Items.Add(a_row);
		}

		protected override void OnDrawItem(System.Windows.Forms.DrawItemEventArgs e)
		{
			using var back = new System.Drawing.SolidBrush(BackColor);
			e.Graphics.FillRectangle(back, e.Bounds);
			if (_blind > 0) {
				return;
			}
			if (Behind == "stands still" && TopIndex != 0 && !_behindNow) {
				_behindNow = true;
				Thread.Sleep(9000);
			}
			if (Behind is "last row late" or "old page" && TopIndex != _tops.Is) {
				_tops = (_tops.Is, TopIndex);
				_behindNow = true;
				var t = new System.Windows.Forms.Timer { Interval = 700, Enabled = true };
				t.Tick += (_, _) => {
					t.Dispose();
					_behindNow = false;
					Invalidate();
				};
			}
			if (_behindNow && Behind == "last row late" && e.Bounds.Bottom + ItemHeight > ClientSize.Height) {
				return;
			}
			var row = _behindNow && Behind == "old page" ? Math.Clamp(e.Index - _tops.Is + _tops.Was, 0, Items.Count - 1) : e.Index;
			System.Windows.Forms.CheckBoxRenderer.DrawCheckBox(e.Graphics, new System.Drawing.Point(e.Bounds.Left + 1, e.Bounds.Top + 1),
				(_late ? _shown : _on).Contains(row) ? System.Windows.Forms.VisualStyles.CheckBoxState.CheckedNormal : System.Windows.Forms.VisualStyles.CheckBoxState.UncheckedNormal);
			System.Windows.Forms.TextRenderer.DrawText(e.Graphics, (string)Items[row], Font, new System.Drawing.Point(e.Bounds.Left + 17, e.Bounds.Top), ForeColor);
		}

		protected override void OnKeyPress(System.Windows.Forms.KeyPressEventArgs e)
		{
			if (e.KeyChar == ' ' && SelectedIndex is >= 0 and var at) {
				e.Handled = true;
				if (_late) {
					if (++_presses == 3) {
						return;
					}
					var t = new System.Windows.Forms.Timer { Interval = 2000, Enabled = true };
					t.Tick += (_, _) => {
						t.Dispose();
						if (!_shown.Remove(at)) {
							_shown.Add(at);
						}
						Invalidate();
					};
				}
				if (!_on.Remove(at)) {
					_on.Add(at);
				}
				Invalidate();
				e.Handled = true;
			}
		}
	}

	static Process ShowWindow(string a_kind) => Process.Start(new ProcessStartInfo(Environment.ProcessPath!) { ArgumentList = { "-window", a_kind }, UseShellExecute = false, CreateNoWindow = true })!;

	// something that has to come: minutes, for a PC whose other programs leave these next to nothing
	static T Soon<T>(Func<T?> a_look, string a_what, int a_seconds = 300) where T : class
	{
		for (var sw = Stopwatch.StartNew(); InTime(sw.Elapsed, TimeSpan.FromSeconds(a_seconds));) {
			if (a_look() is { } there) {
				return there;
			}
			Thread.Sleep(100);
		}
		throw new InvalidOperationException("not seen in " + a_seconds + " s: " + a_what);
	}

	static int EndOf(Process a_p) => a_p.WaitForExit(300_000) ? a_p.ExitCode : throw new InvalidOperationException("the box is still open");

	// what Windows itself puts into a program is no window that program shows
	static void T_WindowsInputMarksAreNoWindowOfTheProgram()
	{
		const uint Popup = 0x80000000, Shown = 0x10000000, NoActivate = 0x08000000, Tool = 0x80;
		foreach (var (name, counts) in new[] { ("UAC_InputIndicatorOverlayWnd", false), ("UAC Input Indicator", false), ("A tool's window", true) }) {
			DelphiClass("STATIC", name);
			var h = CreateWindowExW(NoActivate | Tool, name, "", Popup | Shown, 0, 0, 8, 8, 0, 0, 0, 0);
			try {
				Check(h != 0 && Native.IsWindowVisible(h), name + " was made");
				Equal(counts, Native.TopWindowsOf([Environment.ProcessId]).Contains(h), name);
				Check(Native.TopWindowsOf([Environment.ProcessId], false).Contains(h), name + ", with the hidden ones");
			} finally {
				DestroyWindow(h);
			}
		}
	}

	// Windows' own boxes: read whole, their buttons told apart, the right one pressed
	static void T_RealBoxesAreReadAndAnswered()
	{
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
			Equal("No | Save the changes to Skyrim.ini? | Some Tool | Yes", string.Join(" | ", box.Text.Split(" | ").Order(StringComparer.Ordinal)), "its words, and none of the title bar's own");
			Equal("Yes,No", string.Join(",", Uia.BoxNames(box.Buttons)), "its buttons, the title bar's Close not among them");
			Check(Uia.NoByPlace(box.Buttons) is { } last && Uia.StandardName(Uia.AutomationId(last)) == "No", "No stands last");
			Check(Uia.Button(box.Element, "OK", "Close") == null, "nothing to acknowledge in a question");
			var says = StepKit.Says(box.Element);
			Check(!Uia.Closed(box.Element) && says().Contains("Save the changes to Skyrim.ini?", StringComparison.Ordinal), "it is there, and what it says is told: " + says());
			Check(Uia.Button(box.Element, "No") is { } no && Uia.Press(no), "No is there and pressed");
			Equal(7, EndOf(question), "and it was No");
			Equal(0, Uia.Boxes([question.Id]).Count, "gone with its program");
			Equal("gone", says(), "and known as gone, though it was there when the wait for it began");
			Equal("gone", StepKit.Says(box.Element)(), "or was gone already");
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

	// one met while Windows still draws it is read again at the next look, not half a minute later
	static void T_ABoxStillBeingDrawnIsReadAgain()
	{
		using var p = ShowWindow("late button");
		try {
			var reader = new RunWindows.Reader();
			var family = new Dictionary<int, (bool, string)> { [p.Id] = (false, "Some Tool.exe") };
			string Seen() => reader.Boxes(family) is [var one] ? "a box with " + string.Join(",", one.Box.Buttons) : "";
			Equal("a box with ", Soon(() => Seen() is { Length: > 0 } s ? s : null, "the box"), "there, without its button");
			Soon(() => Seen() == "a box with OK" ? "" : null, "its button", 12);
		} finally {
			p.Kill();
		}
	}

	// ----- a Synthesis of paper: the layout, names and words of its window (its source, 0.36.6 and 0.37.1) -----

	const string InsideMo2 = "TOOL_RUNNER_TEST_INSIDE_MO2";

	// It reads what it is from "stand-in.txt" beside it: "mo2 mode" or "no mode", "busy" (inside Mod Organizer it does not answer for most of a minute), "asks" (its question at the first start inside
	// Mod Organizer), "no game" (it finds none by itself, and blocks its groups while its settings name no data folder or it minds
	// missing plugins, as 0.37.1 does), "builds on" (its patchers are never built), and "group <name>" for each group. "overwrite <folder>": where a plugin it makes lands
	static int FakeSynthesis()
	{
		// (a console of its own, titled with this program's path, is no window of Synthesis's)
		FreeConsole();
		var here = AppContext.BaseDirectory;
		var what = File.ReadAllLines(Path.Combine(here, "stand-in.txt"));
		var inside = Environment.GetEnvironmentVariable(InsideMo2) == "1";
		var groups = what.Where(l => l.StartsWith("group ", StringComparison.Ordinal)).Select(l => l[6..]).ToList();
		var overwrite = what.First(l => l.StartsWith("overwrite ", StringComparison.Ordinal))[10..];
		File.AppendAllText(Path.Combine(here, "starts.txt"), (inside ? "inside" : "outside") + "\n");
		// (its settings and its logs are beside its program: wherever it is started, the real one goes there first)
		var its = Path.Combine(here, "PipelineSettings.json");
		var pipeline = File.Exists(its) ? JsonNode.Parse(File.ReadAllText(its)) : null;
		var profile = pipeline?["Profiles"]![0]!;
		var mode = what.Contains("mo2 mode") || (bool?)pipeline?["BlockBuildingWithinMo2"] == true;
		if (profile != null) {
			File.AppendAllText(Path.Combine(here, "settings seen.txt"), $"{(inside ? "inside" : "outside")}: {(profile["DataPathOverride"] == null ? "no game" : "the game")}, missing plugins {((bool?)profile["IgnoreMissingMods"] == true ? "passed over" : "minded")}, {(mode ? "MO2 mode" : "no mode")}\n");
		}
		string? blocked = !what.Contains("no game") ? null : profile?["DataPathOverride"] == null ? "DataFolder: Could not automatically locate Data folder.  Run game once to properly register things." :
			!inside && !mode ? "The following mods are listed in your load order but could not be found in your data folder." : null;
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
				if (!what.Contains("builds on")) {
					built.Start();
				}
			}
			if (blocked != null) {
				Directory.CreateDirectory(Path.Combine(here, "logs"));
				File.WriteAllText(Path.Combine(here, "logs", "blocked.log"), $"2026-12-24 06:48:22.013 +00:00 [WRN] [T2] Encountered blocking overall error: \"{groups[0]}\" has a blocking error: (Fail, {blocked}), Halting: True\r\n");
				window.Content = new StackPanel { Children = { new TextBlock { Text = "GroupVm" }, new TextBlock { Text = "Blocking Error" } } };
			} else if (inside && what.Contains("asks")) {
				var page = new StackPanel();
				page.Children.Add(new TextBlock { Text = "Detected Mod Organizer 2" });
				page.Children.Add(new CheckBox { Name = "EnableMo2ModeBox", Content = "Enable MO2 mode", IsChecked = true });
				page.Children.Add(Named("ConfirmButton", "Confirm"));
				window.Content = page;
			} else {
				Main();
			}
			if (inside && what.Contains("busy")) {
				var busy = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
				busy.Tick += (_, _) => {
					busy.Stop();
					Thread.Sleep(TimeSpan.FromSeconds(50));
				};
				busy.Start();
			}
			if (what.Contains("minimized")) {
				window.WindowState = WindowState.Minimized;
			}
			window.ShowDialog();
		});
		ui.SetApartmentState(ApartmentState.STA);
		ui.Start();
		ui.Join();
		return 0;
	}

	// A step run whole against a stand-in tool: this test program under the tool's name in a folder of its own, and a console in
	// Mod Organizer's place that starts what it is handed as a child of its own
	sealed class ToolStage : IDisposable
	{
		readonly (TimeSpan Quiet, TimeSpan Limit, TimeSpan Poll) _was = (Mo2Control.ReadyQuiet, Mo2Control.ReadyLimit, Mo2Control.Poll);
		readonly string _image;

		public string Folder { get; }
		public string Exe { get; }

		// the "Start in" of its entry in Mod Organizer, when that is another folder than its program's
		public string? StartIn { get; set; }

		public ToolStage(string a_image)
		{
			if (Procs.Pids(a_image).Count > 0) {
				throw new NotNowException($"{a_image} is open on this PC, and a stand-in for it would be taken for that one");
			}
			if (a_image == "SkyrimSE.exe" && Environment.GetEnvironmentVariable("ToolRunnerNoGame") == "1") {
				throw new NotNowException("ToolRunnerNoGame is set: other programs on this PC look for a game of that name");
			}
			_image = a_image;
			Folder = Path.Combine(Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory))!, "Tool Runner test tool " + Guid.NewGuid().ToString("N"));
			Directory.CreateDirectory(Folder);
			foreach (var file in Directory.GetFiles(AppContext.BaseDirectory)) {
				File.Copy(file, Path.Combine(Folder, Path.GetFileName(file)));
			}
			Exe = Path.Combine(Folder, a_image);
			File.Copy(Environment.ProcessPath!, Exe);
			(Mo2Control.ReadyQuiet, Mo2Control.ReadyLimit, Mo2Control.Poll) = (TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(20), TimeSpan.FromMilliseconds(100));
		}

		// its entry in Mod Organizer's list
		public void Listed(FakeMo2 a_f, string a_title, string a_arguments)
		{
			File.Copy(Path.Combine(Environment.SystemDirectory, "cmd.exe"), a_f.Exe, true);
			var ini = Path.Combine(a_f.Instance, "ModOrganizer.ini");
			File.WriteAllText(ini, File.ReadAllText(ini).Replace("size=1\r\n",
				$"size=2\r\n2\\title={a_title}\r\n2\\binary={Exe.Replace('\\', '/')}\r\n2\\arguments={ToolFinder.QtText(a_arguments)}\r\n{(StartIn == null ? "" : $"2\\workingDirectory={StartIn.Replace('\\', '/')}\r\n")}", StringComparison.Ordinal));
		}

		// null: the step went through; else why it failed. a_after: with what the run does behind a step, its files put back
		public string? Run(FakeMo2 a_f, IStep a_step, bool a_after = false)
		{
			var ctx = StepContext(a_f, a_step.Key);
			(ctx.Control.ReadyProbe, ctx.Control.Launch) = Hand(a_f);
			try {
				a_step.Run(ctx, new StepSettings(ctx.Setup.StepSettings(a_step.Key)!));
				return null;
			} catch (StepFailedException e) {
				return e.Message;
			} finally {
				EndAll();
				if (a_after) {
					StepKit.PutFilesBack(ctx);
				}
				ctx.Log.Dispose();
			}
		}

		Process? _mo2;

		// a Mod Organizer the player has open: it is there after the tool as before it
		public bool Stays { get; set; }
		public bool Open => _mo2 is { HasExited: false };

		// what stands in for Mod Organizer: it is ready at once, and starts what it is handed
		public (Func<Mo2Control.ReadySignals> Ready, Func<string, string, int> Launch) Hand(FakeMo2 a_f) => (() => new(true, true, TimeSpan.Zero, null), (cmd, folder) => {
				if (!cmd.Contains(" run ", StringComparison.Ordinal)) {
					var made = _mo2 = Process.Start(new ProcessStartInfo(a_f.Exe) { Arguments = "/d /q /k", UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, Environment = { [InsideMo2] = "1" } })!;
					// (it has no window to close: it goes once the tool it started has come and gone)
					_ = Task.Run(() => {
						var came = false;
						while (!made.HasExited) {
							var there = Procs.Pids(_image).Count > 0;
							if (came && !there && !Stays) {
								made.Kill();
							}
							came |= there;
							Thread.Sleep(200);
						}
					});
					return made.Id;
				}
				const string given = "--arguments=";
				var at = cmd.IndexOf(given, StringComparison.Ordinal);
				var args = at < 0 ? "" : cmd[(at + given.Length)..].Trim('"').Replace("\\\"", "\"", StringComparison.Ordinal);
				// (put together again as Mod Organizer does: Mo2Control.Told)
				args = System.Text.Encoding.UTF8.GetString(System.Text.Encoding.Latin1.GetBytes(args));
				// (Wine's "start" is a program of its own, which is gone before the tool's parent is asked for. "/b": without it the tool gets a
				// console of its own, and Windows Terminal opens that on the screen in use, whatever desktop the tests are on)
				string[] lines = [$"cd /d \"{StartIn ?? Folder}\"", $"{(OnWine() ? "" : "start \"\" /b ")}\"{Exe}\" {args}"];
				if (OnWine()) {
					lines.ToList().ForEach(_mo2!.StandardInput.WriteLine);
				} else {
					// (from a file it reads as UTF-8: what is typed to it goes through this PC's old code page, which lacks letters of the tests' folders)
					var go = Path.Combine(Folder, "go.cmd");
					File.WriteAllLines(go, ["@chcp 65001>nul", .. lines.Select(l => "@" + l.Replace("%", "%%", StringComparison.Ordinal))]);
					_mo2!.StandardInput.WriteLine($"\"{go}\"");
				}
				return _mo2!.Id;
		});

		public void EndAll()
		{
			if (_mo2 is { HasExited: false }) {
				_mo2.Kill();
				// (gone, it starts no tool any more behind the look for one)
				_mo2.WaitForExit(5000);
			}
			EndFrom(_image, Folder);
		}

		public void Dispose()
		{
			(Mo2Control.ReadyQuiet, Mo2Control.ReadyLimit, Mo2Control.Poll) = _was;
			for (var i = 0; i < 20 && Directory.Exists(Folder); i++) {
				try {
					Directory.Delete(Folder, true);
				} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
					Thread.Sleep(250);
				}
			}
		}
	}

	// Pandora as a run starts it: it builds into the folder its settings beside it name, and closes
	static int FakePandora()
	{
		var output = JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Settings.json")))!["games"]!["SkyrimSE"]!["outputPath"]!.ToString();
		var mesh = Path.Combine(output, "meshes", "actors", "character", "behaviors", "0_master.hkx");
		Directory.CreateDirectory(Path.GetDirectoryName(mesh)!);
		foreach (var made in new[] { mesh, Path.Combine(output, "meshes", "animationdatasinglefile.txt"), Path.Combine(output, "meshes", "animationsetdatasinglefile.txt") }) {
			File.WriteAllText(made, "built");
		}
		File.WriteAllText(Path.Combine(output, "Engine.log"), "INFO : done\r\n");
		Thread.Sleep(1500);
		return 0;
	}

	// Nemesis as its window shows it to UI Automation: its class, its three buttons by the names its author gave them, none of them to be
	// pressed while it works, and its Warning Check only after a build that went well. Its command line does what the real
	// one's does: nothing, without an end. "stand-in.txt": what this one shall do
	sealed class NemesisEngine : Window
	{
		sealed class Peer(Window a_of) : System.Windows.Automation.Peers.WindowAutomationPeer(a_of)
		{
			protected override string GetClassNameCore() => nameof(NemesisEngine);
		}

		protected override System.Windows.Automation.Peers.AutomationPeer OnCreateAutomationPeer() => new Peer(this);
	}

	static int FakeNemesis()
	{
		FreeConsole();
		var here = AppContext.BaseDirectory;
		var what = File.ReadAllLines(Path.Combine(here, "stand-in.txt"));
		void Did(string a_what) => File.AppendAllText(Path.Combine(here, "did.txt"), a_what + "\n");
		if (Environment.GetCommandLineArgs().Contains("-generate")) {
			Thread.Sleep(TimeSpan.FromMinutes(1));
			return 0;
		}
		var overwrite = what.First(l => l.StartsWith("overwrite ", StringComparison.Ordinal))[10..];
		// (where Mod Organizer has the real one write them)
		var logs = Path.Combine(overwrite, "Nemesis_Engine");
		var ui = new Thread(() => {
			static Button Named(string a_id, string a_text, bool a_on)
			{
				var b = new Button { Content = a_text, IsEnabled = a_on, Margin = new Thickness(4), Padding = new Thickness(8) };
				System.Windows.Automation.AutomationProperties.SetAutomationId(b, "NemesisMainGUIClass." + a_id);
				return b;
			}
			// (words of no language the step knows: it goes by the buttons' own names)
			var (check, update, launch) = (Named("buttonCheck", "Prüfen", false), Named("buttonUpdate", "Erneuern", true), Named("buttonLaunch", "Los", true));
			var window = new NemesisEngine { Title = "Nemesis Unlimited Behavior Engine", Width = 400, Height = 300, ShowActivated = false, Left = 40, Top = 40,
				Content = new StackPanel { Children = { launch, check, update } } };
			void Work(string a_did, string a_log, Func<bool> a_job)
			{
				Did(a_did);
				(check.IsEnabled, update.IsEnabled, launch.IsEnabled) = (false, false, false);
				_ = Task.Run(() => {
					File.WriteAllText(Path.Combine(logs, a_log), "[24-12-2026 08:09:36] Nemesis Behavior Version: v0.84\n");
					Thread.Sleep(2500);
					var well = a_job();
					// (its Warning Check comes a while after the other two)
					window.Dispatcher.Invoke(() => (update.IsEnabled, launch.IsEnabled) = (true, !what.Contains("locked")));
					Thread.Sleep(3000);
					window.Dispatcher.Invoke(() => check.IsEnabled = well && a_did == "launch");
				});
			}
			update.Click += (_, _) => {
				if (what.Contains("closes")) {
					Environment.Exit(0);
				}
				if (!what.Contains("deaf")) {
					Work("update", "UpdateLog.txt", () => true);
				}
			};
			launch.Click += (_, _) => Work("launch", "PatchLog.txt", () => {
				if (what.Contains("fails")) {
					File.AppendAllText(Path.Combine(logs, "PatchLog.txt"), "[24-12-2026 08:09:37] ERROR(1027): Unable to open file\n");
				}
				if (what.Any(l => l.StartsWith("fails", StringComparison.Ordinal))) {
					return false;
				}
				var mesh = Path.Combine(overwrite, "meshes", "actors", "character", "behaviors", "0_master.hkx");
				Directory.CreateDirectory(Path.GetDirectoryName(mesh)!);
				File.WriteAllText(mesh, "built");
				// (a ticked mod with alternate animations: it deletes their script's source where that stands, and compiles two scripts)
				if (what.FirstOrDefault(l => l.StartsWith("source ", StringComparison.Ordinal)) is { } source) {
					File.Delete(source[7..]);
					Directory.CreateDirectory(Path.Combine(overwrite, "scripts", "source"));
					foreach (var script in new[] { "FNIS_aa.pex", "Nemesis_AA_Core.pex" }) {
						File.WriteAllText(Path.Combine(overwrite, "scripts", script), "compiled");
					}
				}
				return true;
			});
			new Application().Run(window);
		});
		ui.SetApartmentState(ApartmentState.STA);
		ui.Start();
		ui.Join();
		return 0;
	}

	// The whole step against that window: Update Engine, then Launch, each waited for to its end, and what it built filed. Driven by its
	// command line, as it was, the real Nemesis never built anything
	static void T_NemesisIsWorkedThroughItsWindow()
	{
		using var stage = new ToolStage("Nemesis Unlimited Behavior Engine.exe");
		(string? Failed, string Did, bool Built) Step(params string[] a_what)
		{
			using var f = new FakeMo2();
			stage.Listed(f, "Nemesis", "");
			File.WriteAllLines(Path.Combine(stage.Folder, "stand-in.txt"), [.. a_what, "overwrite " + f.Overwrite]);
			File.WriteAllText(Path.Combine(stage.Folder, "did.txt"), "");
			var picks = Path.Combine(f.Overwrite, "Nemesis_Engine", "cache", "mod settings");
			Directory.CreateDirectory(Path.GetDirectoryName(picks)!);
			File.WriteAllText(picks, RealPicks + "\n");
			Directory.CreateDirectory(Path.Combine(f.Mods, "Nemesis Output"));
			Ticked(f, "Nemesis Output");
			f.WriteSetup(("nemesis", new JsonObject { ["executable"] = "Nemesis", ["output_mod"] = "Nemesis Output", ["deadline_min"] = 30 }));
			var failed = stage.Run(f, new NemesisStep());
			return (failed, File.ReadAllText(Path.Combine(stage.Folder, "did.txt")).Trim().Replace('\n', ','),
				File.Exists(Path.Combine(f.Mods, "Nemesis Output", "meshes", "actors", "character", "behaviors", "0_master.hkx")));
		}
		var good = Step();
		Equal<string?>(null, good.Failed, "the whole step");
		Equal("update,launch", good.Did, "its two buttons, each once and in this order");
		Check(good.Built, "and what it built is in the output mod");
		// with alternate animations: both scripts it compiles are in the output mod, none left in overwrite, and the source it deleted in a
		// mod of the player's is there again
		using (var f = new FakeMo2()) {
			stage.Listed(f, "Nemesis", "");
			var source = Path.Combine(f.Mods, "FNIS Behavior", "scripts", "source", "FNIS_aa.psc");
			Directory.CreateDirectory(Path.GetDirectoryName(source)!);
			File.WriteAllText(source, "the player's");
			File.WriteAllLines(Path.Combine(stage.Folder, "stand-in.txt"), ["source " + source, "overwrite " + f.Overwrite]);
			var picks = Path.Combine(f.Overwrite, "Nemesis_Engine", "cache", "mod settings");
			Directory.CreateDirectory(Path.GetDirectoryName(picks)!);
			File.WriteAllText(picks, RealPicks + "\n");
			var output = Path.Combine(f.Mods, "Nemesis Output");
			Directory.CreateDirectory(output);
			Ticked(f, "Nemesis Output");
			Ticked(f, "FNIS Behavior");
			f.WriteSetup(("nemesis", new JsonObject { ["executable"] = "Nemesis", ["output_mod"] = "Nemesis Output", ["deadline_min"] = 30 }));
			Equal<string?>(null, stage.Run(f, new NemesisStep()), "the step with alternate animations");
			Check(File.Exists(Path.Combine(output, "scripts", "FNIS_aa.pex")) && File.Exists(Path.Combine(output, "scripts", "Nemesis_AA_Core.pex")), "both of its scripts are in the output mod");
			Check(!Directory.Exists(Path.Combine(f.Overwrite, "scripts")), "and nothing of them in overwrite");
			Equal("the player's", File.Exists(source) ? File.ReadAllText(source) : "(gone)", "the source it deleted in a mod is back");
		}
		var bad = Step("fails");
		Check(bad.Failed?.Contains("ERROR(1027)", StringComparison.Ordinal) == true && !bad.Built, "its own error is told: " + bad.Failed);
		var mute = Step("fails without a word");
		Check(mute.Failed?.Contains("ended without building", StringComparison.Ordinal) == true, "a build that failed is never taken for done: " + mute.Failed);
		foreach (var (how, said, did) in new[] { ("closes", "Nemesis closed before it was done", ""), ("locked", "button not be pressed", "update"), ("deaf", "did nothing when its", "") }) {
			var shows = NemesisStep.PressShows;
			NemesisStep.PressShows = how == "deaf" ? TimeSpan.FromSeconds(2) : shows;
			try {
				var ran = Step(how);
				Check(ran.Failed?.Contains(said, StringComparison.Ordinal) == true && RunnerErrors.Find(ran.Failed)?.Code == "TR-335" && !ran.Built, $"one that is \"{how}\": {ran.Failed}");
				Equal(did, ran.Did, $"one that is \"{how}\": what it did");
			} finally {
				NemesisStep.PressShows = shows;
			}
		}
	}

	// PGPatcher as a run starts it (its 2.6 source: main.cpp, CompletionDialog.cpp): it builds into the folder its settings name, packs that into a
	// zip and deletes the files when they say so, says in its log that it is over, and shows a last box in the language of its window.
	// "stand-in.txt": what this one shall do
	static int FakePgPatcher(string[] a_args)
	{
		FreeConsole();
		var here = AppContext.BaseDirectory;
		var what = File.ReadAllLines(Path.Combine(here, "stand-in.txt"));
		File.WriteAllText(Path.Combine(here, "did.txt"), string.Join(" ", a_args));
		if (what.Contains("invalid")) {
			return 0;
		}
		var log = Path.Combine(here, "log", "PGPatcher.log");
		Directory.CreateDirectory(Path.GetDirectoryName(log)!);
		void Log(string a_level, string a_line) => File.AppendAllText(log, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] [{a_level}] {a_line}\r\n");
		File.WriteAllText(log, "");
		Log("info", "Welcome to PGPatcher");
		if (what.Contains("refuses")) {
			Log("critical", "DynDoLOD and TexGen outputs must be disabled prior to running PGPatcher. It is recommended to generate LODs after running PGPatcher with the PGPatcher output enabled.");
			return 0;
		}
		var output = JsonNode.Parse(File.ReadAllText(Path.Combine(here, "cfg", "settings.json")))!["params"]!["output"]!;
		var dir = output["dir"]!.ToString();
		var mesh = Path.Combine(dir, "meshes", "t", "rock.nif");
		Thread.Sleep(1000);
		if (!what.Contains("nothing")) {
			Directory.CreateDirectory(Path.GetDirectoryName(mesh)!);
			File.WriteAllText(mesh, "patched");
			if ((bool?)output["zip"] == true) {
				File.WriteAllText(Path.Combine(dir, "PGPatcher_Output.zip"), "all of it");
				Directory.Delete(Path.Combine(dir, "meshes"), true);
			}
		}
		Log("info", "PGPatcher took 1 seconds to complete (does not include time in user interface)");
		var turkish = what.Contains("turkish");
		_ = Task.Run(() => {
			// (its OK in its own language)
			while (turkish) {
				Thread.Sleep(20);
				foreach (var box in Native.TopWindowsOf([Environment.ProcessId])) {
					SetDlgItemTextW(box, 1, "Tamam");
					SetDlgItemTextW(box, 2, "Tamam");
				}
			}
		});
		_ = MessageBoxW(0, turkish ? $"PGPatcher \u00E7\u0131kt\u0131 olu\u015Fturmay\u0131 tamamlad\u0131.\n\n\u0130\u015Flem S\u00FCresi: 1 saniye\n\u00C7\u0131kt\u0131 Konumu:\n{dir}\nUyar\u0131lar\u0131 G\u00F6ster (3)\nHatalar\u0131 G\u00F6ster (1)" :
			$"PGPatcher has completed generating output.\n\nProcessing Time: 1 seconds\nOutput Location:\n{dir}\nShow Warnings (3)\nShow Errors (1)", "PGPatcher", 0);
		return 0;
	}

	// The whole step against it: the files themselves in the mod, whatever is ticked in its window, its counts told once, and over as soon as
	// it is, in whichever language; its settings as they were
	static void T_PgPatcherIsRunToItsLastBox()
	{
		using var stage = new ToolStage("PGPatcher.exe");
		(string? Failed, double Seconds, List<string> Notes, string Made) Step(string a_output, params string[] a_what)
		{
			using var f = new FakeMo2();
			stage.Listed(f, "PGPatcher", "");
			File.WriteAllLines(Path.Combine(stage.Folder, "stand-in.txt"), a_what);
			var settings = Path.Combine(stage.Folder, "cfg", "settings.json");
			Directory.CreateDirectory(Path.GetDirectoryName(settings)!);
			var theirs = """{"params":{"game":{"dir":"C:\\Other"},"output":""" + a_output + ""","processing":{"pglitemode":false}},"ui":{"language":"tr"} }""";
			File.WriteAllText(settings, theirs);
			var mod = Path.Combine(f.Mods, "PG Output");
			Directory.CreateDirectory(mod);
			File.WriteAllText(Path.Combine(mod, "old.txt"), "the last run's");
			Ticked(f, "PG Output");
			f.WriteSetup(("pgpatcher", new JsonObject { ["executable"] = "PGPatcher", ["output_mod"] = "PG Output", ["deadline_min"] = 30 }));
			var clock = Stopwatch.StartNew();
			var failed = stage.Run(f, new PgPatcherStep());
			clock.Stop();
			Equal(theirs, File.ReadAllText(settings), "its settings as they were");
			var notes = Directory.GetFiles(f.Root, "journal.json", SearchOption.AllDirectories).Select(File.ReadAllText).Select(t => Json(t)["Notes"] as JsonArray).OfType<JsonArray>().SelectMany(n => n.Select(x => x!.ToString())).ToList();
			return (failed, clock.Elapsed.TotalSeconds, notes, Directory.Exists(mod) ? string.Join(",", Directory.GetFiles(mod, "*", SearchOption.AllDirectories).Select(Path.GetFileName).Order(StringComparer.Ordinal)) : "(gone)");
		}
		const string plain = """{"dir":"C:\\Somewhere","zip":false}""", zipped = """{"dir":"C:\\Somewhere","zip":true}""";
		foreach (var (output, what) in new[] { (plain, "english"), (zipped, "english"), (zipped, "turkish") }) {
			var ran = Step(output, what);
			Check(ran.Failed == null, $"{what}, {output}: {ran.Failed}");
			Equal("--autostart", File.ReadAllText(Path.Combine(stage.Folder, "did.txt")), "started to run by itself");
			Equal("rock.nif", ran.Made, $"{what}, {output}: the files themselves, and nothing of the last run");
			Check(InTime(TimeSpan.FromSeconds(ran.Seconds), TimeSpan.FromSeconds(40)), $"{what}: over when it is over ({ran.Seconds:0} s)");
			Equal("PGPatcher: 3 warning(s), 1 error(s)", string.Join(" | ", ran.Notes), what + ": its counts, once");
		}
		var nothing = Step(plain, "english", "nothing");
		Check(nothing.Failed != null && RunnerErrors.Find(nothing.Failed)?.Code == "TR-446", "nothing to patch is told as that: " + nothing.Failed);
		var refuses = Step(plain, "refuses");
		Check(refuses.Failed?.Contains("must be disabled prior to running", StringComparison.Ordinal) == true, "a refusal is told in its own words: " + refuses.Failed);
		Equal(0, Mo2Control.EndedAtOnce("a tool").AtOnce, "one that was gone before it was seen is known as that");
		// (it closes with 0 and without a word when its settings do not pass: the log that stands there is the last run's)
		var invalid = Step(plain, "invalid");
		Check(invalid.Failed != null && RunnerErrors.Find(invalid.Failed)?.Code == "TR-448", "settings it does not take are told as that: " + invalid.Failed);
	}

	// A tool whose entry in Mod Organizer names its program under another of its names (Pandora's without the plus, the 32-bit
	// DynDOLOD) is waited for under that one. A new setup takes both names, and the step then waited for a program that never came
	static void T_AToolIsWaitedForUnderItsEntrysName()
	{
		using (var stage = new ToolStage("Pandora Behaviour Engine.exe")) {
			using var f = new FakeMo2();
			stage.Listed(f, "Pandora", "");
			Directory.CreateDirectory(Path.Combine(f.Mods, "Pandora Output"));
			Ticked(f, "Pandora Output");
			f.WriteSetup(("pandora", new JsonObject { ["executable"] = "Pandora", ["output_mod"] = "Pandora Output", ["output_dir"] = Path.Combine(f.Root, "Scratch", "Pandora") }));
			Equal<string?>(null, stage.Run(f, new PandoraStep()), "the whole step");
			Check(File.Exists(Path.Combine(f.Mods, "Pandora Output", "meshes", "actors", "character", "behaviors", "0_master.hkx")), "and its output is filed");
		}
		using var g = new FakeMo2();
		var ini = Path.Combine(g.Instance, "ModOrganizer.ini");
		var was = File.ReadAllText(ini);
		string Named(string a_file, string a_tool, string a_usual, string? a_own = null)
		{
			File.WriteAllText(ini, ToolFinder.WithExecutable(was, "The tool", Path.Combine(g.Root, "Tools", a_file), ""));
			return StepKit.Image(Mo2Instance.Load(g.Exe, g.Instance), new StepSettings(new JsonObject { ["executable"] = "The tool", ["image"] = a_own }), a_tool, a_usual);
		}
		// every name a new setup takes a tool by
		foreach (var (step, tool, usual) in new[] { ("xlodgen", "xLODGen", "xLODGenx64.exe"), ("texgen", "TexGen", "TexGenx64.exe"), ("dyndolod", "DynDOLOD", "DynDOLODx64.exe"), ("pgpatcher", "PGPatcher", "PGPatcher.exe"),
			("synthesis", "Synthesis", "Synthesis.exe"), ("pandora", "Pandora", "Pandora Behaviour Engine+.exe"), ("nemesis", "Nemesis", "Nemesis Unlimited Behavior Engine.exe") }) {
			var names = ToolFinder.Tools.Single(t => t.Step == step).Binaries;
			Check(names.Contains(usual), $"{usual} is one of them");
			foreach (var name in names) {
				Equal(name, Named(name, tool, usual), "an entry with " + name);
			}
			Equal(usual, Named("start it.bat", tool, usual), "an entry that names a script");
			Equal("Mine.exe", Named(usual, tool, usual, "Mine.exe"), "the setup's own word");
		}
	}

	static void Ticked(FakeMo2 a_f, string a_mod)
	{
		var list = Path.Combine(a_f.ProfileDir, "modlist.txt");
		File.WriteAllText(list, File.ReadAllText(list).Replace("+Needs B", $"+{a_mod}\r\n+Needs B", StringComparison.Ordinal));
	}

	// The whole step against that window: built outside Mod Organizer, run inside it, every group's plugin made and filed
	static void T_SynthesisIsBuiltRunAndEveryGroupMade()
	{
		using var stage = new ToolStage("Synthesis.exe");
		(string? Failed, string Made, string Starts) Step(params string[] a_what)
		{
			using var f = new FakeMo2();
			stage.Listed(f, "Synthesis", "");
			File.WriteAllLines(Path.Combine(stage.Folder, "stand-in.txt"), [.. a_what, "overwrite " + f.Overwrite]);
			File.Delete(Path.Combine(stage.Folder, "starts.txt"));
			f.Mod("Synthesis Output", ("Old Group.esp", false, []));
			Ticked(f, "Synthesis Output");
			f.WriteSetup(("synthesis", new JsonObject { ["executable"] = "Synthesis", ["output_mod"] = "Synthesis Output", ["build_min"] = a_what.Contains("builds on") ? 1 : 30 }));
			var failed = stage.Run(f, new SynthesisStep());
			if (failed?.Contains("did not finish building", StringComparison.Ordinal) == true && !a_what.Contains("builds on")) {
				Console.WriteLine(LastStepLog(f));
			}
			var made = string.Join(",", Directory.GetFiles(Path.Combine(f.Mods, "Synthesis Output"), "*.esp").Select(Path.GetFileName).Order(StringComparer.Ordinal));
			return (failed, made, File.ReadAllText(Path.Combine(stage.Folder, "starts.txt")).Trim().Replace('\n', ','));
		}
		var now = Step("mo2 mode", "group First", "group Second");
		Check(now.Failed == null && now.Starts == "outside,inside", $"built outside, run inside ({now.Starts}): {now.Failed}");
		Equal("First.esp,Second.esp", now.Made, "every group's plugin, not the first group's alone, and no old one");
		var off = Step("no mode", "group First", "group Second");
		Check(off.Failed == null, "with its MO2 mode off, or before it had one, nothing says \"Building complete\": " + off.Failed);
		Equal("First.esp,Second.esp", off.Made, "every group then too");
		var small = Step("mo2 mode", "minimized", "group First", "group Second");
		Check(small.Failed == null, "its window minimized: " + small.Failed);
		Equal("First.esp,Second.esp", small.Made, "and every group");
		// too busy with itself to answer, for longer than half a minute: its window is there, and is waited for
		var busy = Step("mo2 mode", "busy", "group First");
		Check(busy.Failed == null && busy.Made == "First.esp", "a window that does not answer for a while: " + busy.Failed);
		// a PC that has no game on record, and a plugin list outside Mod Organizer that names one its Data does not hold
		var settings = Path.Combine(stage.Folder, "PipelineSettings.json");
		File.WriteAllText(settings, """{ "Version": 2, "Profiles": [ { "ID": "one", "DataPathOverride": null, "IgnoreMissingMods": false } ] }""");
		var none = Step("no mode", "no game", "group First", "group Second");
		Check(none.Failed == null, "built and run where Synthesis finds no game by itself: " + none.Failed);
		Equal("First.esp,Second.esp", none.Made, "every group there too");
		Equal("outside: the game, missing plugins passed over, MO2 mode|inside: the game, missing plugins minded, no mode", File.ReadAllText(Path.Combine(stage.Folder, "settings seen.txt")).Trim().Replace("\n", "|", StringComparison.Ordinal),
			"what the build alone needs is not the run's");
		// "Start in" of its entry names another folder: nothing changes, its settings and logs are beside its program all the same
		File.Delete(Path.Combine(stage.Folder, "settings seen.txt"));
		stage.StartIn = Path.Combine(stage.Folder, "Started here");
		Directory.CreateDirectory(stage.StartIn);
		var was = File.ReadAllText(settings);
		var other = Step("no mode", "no game", "group First", "group Second");
		Check(other.Failed == null, "started in another folder: " + other.Failed);
		Equal("First.esp,Second.esp", other.Made, "every group then too");
		Equal("outside: the game, missing plugins passed over, MO2 mode|inside: the game, missing plugins minded, no mode", File.ReadAllText(Path.Combine(stage.Folder, "settings seen.txt")).Trim().Replace("\n", "|", StringComparison.Ordinal),
			"both read the settings beside it");
		Equal(was, File.ReadAllText(settings), "which are as they were");
		stage.StartIn = null;
		// (with no settings to give the game in: told in Synthesis's own words)
		File.Delete(settings);
		var told = Step("no mode", "no game", "group First");
		Check(told.Failed?.Contains("its group \"First\" is blocked - DataFolder: Could not automatically locate", StringComparison.Ordinal) == true, "a build that is blocked says why: " + told.Failed);
		var asks = Step("mo2 mode", "asks", "group First");
		Check(asks.Failed != null && RunnerErrors.Find(asks.Failed)?.Code == "TR-336", "its question at the first start is told as what it is: " + asks.Failed);
		Equal("Old Group.esp", asks.Made, "and the old output is still there");
		var long_ = Step("mo2 mode", "builds on", "group First");
		Check(long_.Failed?.Contains("did not finish building within 1 minutes", StringComparison.Ordinal) == true && RunnerErrors.Find(long_.Failed)?.Code == "TR-408", "its patchers are waited for as long as the setting says: " + long_.Failed);
		Check(long_.Starts == "outside" && long_.Made == "Old Group.esp", $"never run then, and the old output is still there: {long_.Starts}, {long_.Made}");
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
		File.WriteAllText(ini, File.ReadAllText(ini).Replace("size=1\r\n", $"size=2\r\n2\\title=Synthesis\r\n2\\binary={exe.Replace('\\', '/')}\r\n2\\arguments=\r\n2\\workingDirectory={f.Root.Replace('\\', '/')}\r\n", StringComparison.Ordinal));
		var mo2 = Mo2Instance.Load(f.Exe, f.Instance);
		var s = new StepSettings(new JsonObject { ["executable"] = "Synthesis", ["output_mod"] = "Output A" });
		List<Issue> Blocking() => [.. new SynthesisStep().Check(new CheckContext { Setup = f.WriteSetup(("synthesis", [])), Mo2 = mo2, Profile = ProfileOf(f), States = ProfileOf(f).States() }, s).Where(i => i.Blocking)];
		Equal(0, Blocking().Count, "no settings yet: not known");
		var gui = Path.Combine(dir, "GuiSettings.json");
		File.WriteAllText(gui, """{ "Version": 2, "ShowHelp": true, "HasSeenMo2Prompt": false }""");
		Check(Blocking().Single() is { } i && RunnerErrors.Find(i.Text)?.Code == "TR-336", "not answered yet");
		File.WriteAllText(gui, """{ "Version": 2, "ShowHelp": true, "HasSeenMo2Prompt": true }""");
		Equal(0, Blocking().Count, "answered");
		File.WriteAllText(gui, """{ "Version": 2, "ShowHelp": true }""");
		Equal(0, Blocking().Count, "an older version does not ask");
		File.WriteAllText(gui, "{ broken");
		Equal(0, Blocking().Count, "a file that does not read says nothing");
	}

	// a list whose picture is behind it, and which loses a press, ends with the rows asked for all the same
	static void T_ATickListThatShowsItsTicksLateIsSet()
	{
		using var p = Process.Start(new ProcessStartInfo(Environment.ProcessPath!) { ArgumentList = { "-window", "late ticks" }, UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true })!;
		try {
			var list = nint.Parse(Soon(() => Native.TopWindowsOf([p.Id]).SelectMany(Native.ChildWindows).Where(h => Native.ClassName(h).Contains("LISTBOX", StringComparison.OrdinalIgnoreCase))
				.Select(h => h.ToString(System.Globalization.CultureInfo.InvariantCulture)).FirstOrDefault(), "the list"), System.Globalization.CultureInfo.InvariantCulture);
			Thread.Sleep(1000);
			var names = Enumerable.Range(0, 40).Select(i => "World" + i.ToString(System.Globalization.CultureInfo.InvariantCulture)).ToList();
			using var f = new FakeMo2();
			f.WriteSetup(("xlodgen", []));
			var ctx = StepContext(f, "xlodgen");
			static bool Want(string a_name) => a_name is "World0" or "World5" or "World39";
			CheckList.Set(ctx, list, [.. names], Want);
			ctx.Log.Dispose();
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

	// A list that is scrolled paints row by row, and on a busy PC its picture is behind it: a row not painted yet was read as not ticked,
	// and the page from before the scroll as the one after it. Read twice: the second look begins where the first one left the list
	static void T_ATickListBehindItsScrollIsReadRight()
	{
		var wrong = new List<string>();
		foreach (var kind in new[] { "last row late", "old page", "stands still" }) {
			using var p = Process.Start(new ProcessStartInfo(Environment.ProcessPath!) { ArgumentList = { "-window", kind }, UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true })!;
			try {
				var list = nint.Parse(Soon(() => Native.TopWindowsOf([p.Id]).SelectMany(Native.ChildWindows).Where(h => Native.ClassName(h).Contains("LISTBOX", StringComparison.OrdinalIgnoreCase))
					.Select(h => h.ToString(System.Globalization.CultureInfo.InvariantCulture)).FirstOrDefault(), "the list"), System.Globalization.CultureInfo.InvariantCulture);
				foreach (var look in new[] { "first", "second" }) {
					var now = CheckList.Ticks(list, 40);
					if (Enumerable.Range(0, 40).Where(i => now[i] != (i % 3 == 0)).ToList() is { Count: > 0 } rows) {
						wrong.Add($"{kind}, the {look} look: {string.Join(",", rows)}");
					}
				}
			} finally {
				p.Kill();
			}
		}
		Equal("", string.Join("; ", wrong), "rows read the wrong way round");
	}

	// A list that shows nothing when it is first looked at is looked at again, and set; one that never shows anything is said to be so, in
	// about eight seconds, and not a row of it is touched
	static void T_ATickListThatShowsNothingYetIsWaitedFor()
	{
		foreach (var kind in new[] { "nothing yet", "nothing ever" }) {
			using var p = Process.Start(new ProcessStartInfo(Environment.ProcessPath!) { ArgumentList = { "-window", kind }, UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true })!;
			try {
				var list = nint.Parse(Soon(() => Native.TopWindowsOf([p.Id]).SelectMany(Native.ChildWindows).Where(h => Native.ClassName(h).Contains("LISTBOX", StringComparison.OrdinalIgnoreCase))
					.Select(h => h.ToString(System.Globalization.CultureInfo.InvariantCulture)).FirstOrDefault(), "the list"), System.Globalization.CultureInfo.InvariantCulture);
				var names = Enumerable.Range(0, 40).Select(i => "World" + i.ToString(System.Globalization.CultureInfo.InvariantCulture)).ToList();
				using var f = new FakeMo2();
				f.WriteSetup(("xlodgen", []));
				var ctx = StepContext(f, "xlodgen");
				static bool Want(string a_name) => a_name is "World0" or "World5" or "World39";
				var sw = Stopwatch.StartNew();
				string? said = null;
				try {
					CheckList.Set(ctx, list, [.. names], Want);
				} catch (StepFailedException e) {
					said = e.Message;
				}
				ctx.Log.Dispose();
				Equal(kind == "nothing ever" ? "could not draw the worldspace list to read its ticks" : null, said, kind);
				Check(InTime(sw.Elapsed, TimeSpan.FromSeconds(60)), $"{kind}: {sw.Elapsed.TotalSeconds:0} s");
				foreach (var h in Native.TopWindowsOf([p.Id])) {
					Native.PostMessage(h, Native.WM_CLOSE, 0, 0);
				}
				Equal(string.Join(",", names.Where((n, i) => kind == "nothing ever" ? i % 3 == 0 : Want(n))), p.StandardOutput.ReadToEnd().Trim(), kind + ": what the list itself says is ticked");
			} finally {
				if (!p.WaitForExit(5000)) {
					p.Kill();
				}
			}
		}
	}

	// A tick list as this Windows draws it - Windows 11 fills a ticked box with a color, Windows 10 draws a dark tick on
	// white - is read row by row, scrolled, and set to the rows asked for
	static void T_ARealTickListIsReadAndSet()
	{
		using var p = Process.Start(new ProcessStartInfo(Environment.ProcessPath!) { ArgumentList = { "-window", "ticks" }, UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true })!;
		try {
			var list = nint.Parse(Soon(() => Native.TopWindowsOf([p.Id]).SelectMany(Native.ChildWindows).Where(h => Native.ClassName(h).Contains("LISTBOX", StringComparison.OrdinalIgnoreCase))
				.Select(h => h.ToString(System.Globalization.CultureInfo.InvariantCulture)).FirstOrDefault(), "the list"), System.Globalization.CultureInfo.InvariantCulture);
			Thread.Sleep(1000);
			var names = Enumerable.Range(0, 40).Select(i => "World" + i.ToString(System.Globalization.CultureInfo.InvariantCulture)).ToList();
			var pic = Capture.Client(list)!;
			static string Look(Picture a_pic, int a_y) => string.Concat(Enumerable.Range(0, 18).Select(x => a_pic.At(x, a_y) is var (r, g, b) && Math.Max(r, Math.Max(g, b)) - Math.Min(r, Math.Min(g, b)) > 60 ? '*' :
				(r + g + b) / 3 < 100 ? '#' : (r + g + b) / 3 < 200 ? '+' : '.'));
			for (var y = 0; y < 31 && y < pic.Height; ++y) {
				Console.WriteLine("      " + Look(pic, y));
			}
			// (this thread as the program's own are: it knows each screen's scale, the list's program does not)
			var was = SetThreadDpiAwarenessContext(PerMonitor);
			var now = CheckList.Ticks(list, names.Count);
			// (Wine tells no two of these apart, and stretches no window)
			Check(OnWine() || AreDpiAwarenessContextsEqual(GetThreadDpiAwarenessContext(), PerMonitor), "the thread sees the screen as before");
			using (new Native.OwnPoints(list)) {
				Check(OnWine() || !AreDpiAwarenessContextsEqual(GetThreadDpiAwarenessContext(), PerMonitor), "and as the list's program does while it looks at it");
			}
			SetThreadDpiAwarenessContext(was);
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

	// ----- xLODGen, TexGen and DynDOLOD of paper: their windows' names, classes and words as the steps know them from real runs -----

	[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
	struct WindowClass
	{
		public uint Size, Style;
		public nint Proc;
		public int ClassExtra, WindowExtra;
		public nint Instance, Icon, Cursor, Background, Menu, Name, SmallIcon;
	}

	[DllImport("user32.dll", CharSet = CharSet.Unicode)]
	static extern bool GetClassInfoExW(nint a_instance, string a_name, ref WindowClass a_class);

	[DllImport("user32.dll", CharSet = CharSet.Unicode)]
	static extern ushort RegisterClassExW(ref WindowClass a_class);

	[DllImport("user32.dll", CharSet = CharSet.Unicode)]
	static extern bool SetWindowTextW(nint a_window, string a_text);

	// Windows' own control under Delphi's name for it (VCL's TMemo and TButton are that): what UI Automation says of it, and does
	// with it, is Windows' own, and a press returns to who made it whatever the tool does then. WinForms' controls answer for
	// themselves, and one whose press opens a box answers nothing until that box is closed
	static void DelphiClass(string a_windows, string a_delphi)
	{
		var its = new WindowClass { Size = (uint)Marshal.SizeOf<WindowClass>() };
		GetClassInfoExW(0, a_windows, ref its);
		its.Name = Marshal.StringToHGlobalUni(a_delphi);
		its.Instance = Marshal.GetHINSTANCE(typeof(Program).Module);
		RegisterClassExW(ref its);
	}

	delegate nint WindowProc(nint a_window, uint a_message, nint a_w, nint a_l);

	[DllImport("user32.dll")]
	static extern nint DefWindowProcW(nint a_window, uint a_message, nint a_w, nint a_l);

	// The LOD tools' buttons as Windows sees them (looked at in TexGen: class TButton, and made of no control of Windows' own): pressed by
	// the posted message, never by UI Automation, which first takes the front for them and can fail at that. A tick box is none
	static void T_AToolsButtonIsPressedByAMessage()
	{
		var got = new System.Collections.Concurrent.ConcurrentQueue<nint>();
		WindowProc proc = (h, m, w, l) => {
			if (m == Native.BM_CLICK) {
				got.Enqueue(h);
				return 0;
			}
			return DefWindowProcW(h, m, w, l);
		};
		var made = new TaskCompletionSource<(nint Start, nint Tick)>();
		var ui = new Thread(() => {
			const uint Child = 0x40000000, Shown = 0x10000000, TickBox = 0x3;
			var its = new WindowClass { Size = (uint)Marshal.SizeOf<WindowClass>(), Proc = Marshal.GetFunctionPointerForDelegate(proc), Name = Marshal.StringToHGlobalUni("TButtonOfATool"),
				Instance = Marshal.GetHINSTANCE(typeof(Program).Module) };
			RegisterClassExW(ref its);
			// (never shown: its parts are read and pressed all the same)
			using var form = new System.Windows.Forms.Form();
			made.SetResult((CreateWindowExW(0, "TButtonOfATool", "Start", Child | Shown, 10, 10, 90, 26, form.Handle, 0, 0, 0),
				CreateWindowExW(0, "TButtonOfATool", "Tick", Child | Shown | TickBox, 10, 40, 90, 26, form.Handle, 0, 0, 0)));
			System.Windows.Forms.Application.Run();
		}) { IsBackground = true };
		ui.SetApartmentState(ApartmentState.STA);
		ui.Start();
		var (start, tick) = made.Task.GetAwaiter().GetResult();
		Check(start != 0 && !Native.RealClassName(start).Equals("Button", StringComparison.OrdinalIgnoreCase), "Windows does not know it for a button: " + Native.RealClassName(start));
		Check(Uia.Press(System.Windows.Automation.AutomationElement.FromHandle(start)), "it is pressed");
		Soon(() => got.IsEmpty ? null : "", "the press");
		Equal(start, got.Single(), "once, and that button");
		Check(!Native.IsPushButton(tick), "a tick box of that class is no button to press");
		GC.KeepAlive(proc);
	}

	sealed class OptionsForm : System.Windows.Forms.Form
	{
		// (its number alone: the window that holds it lets it go)
		public long Go;
		public Action? Pressed;

		protected override void WndProc(ref System.Windows.Forms.Message m)
		{
			base.WndProc(ref m);
			const int Command = 0x0111;
			if (m.Msg == Command && m.LParam == Go && Go != 0 && (m.WParam >> 16) == 0) {
				Pressed?.Invoke();
			}
		}
	}

	// It writes one file into its -o: folder, and what was asked of it into "asked.txt" beside itself
	static int FakeLodTool(string a_name, string[] a_args)
	{
		FreeConsole();
		var here = AppContext.BaseDirectory;
		var into = a_args.First(a => a.StartsWith("-o:", StringComparison.Ordinal))[3..].Trim('"');
		void Asked(string a_line) => File.AppendAllText(Path.Combine(here, "asked.txt"), a_line + "\n");
		// the player minimizes it: with its options open, and again while it works (and the PC is busy: the options' button comes late)
		var small = File.Exists(Path.Combine(here, "minimized.txt"));
		var ui = new Thread(() => {
			System.Windows.Forms.Application.EnableVisualStyles();
			using var main = new System.Windows.Forms.Form { Text = a_name == "xLODGen" ? "xLODGen 4.1.5 x64" : a_name + " 3.00 Alpha-200 x64", Width = 600, Height = 400 };
			DelphiClass("EDIT", "TMemo");
			DelphiClass("BUTTON", "TButton");
			const uint Child = 0x40000000, Shown = 0x10000000, Lines = 0x0004;
			var memo = CreateWindowExW(0, "TMemo", "", Child | Shown | Lines, 0, 0, 560, 340, main.Handle, 0, 0, 0);
			var log = "";
			void Log(string a_line) => SetWindowTextW(memo, log += a_line + "\r\n");
			void Made(string a_file)
			{
				Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(into, a_file))!);
				File.WriteAllText(Path.Combine(into, a_file), "made");
			}
			async void Loaded()
			{
				Log("[00:00] Background Loader: loading");
				await Task.Delay(2500);
				Log("[00:02] Background Loader: finished");
				var options = new OptionsForm { Text = a_name == "DynDOLOD" ? "DynDOLOD Expert" : a_name == "TexGen" ? "TexGen Options" : "LODGen Options", Width = 420, Height = 360 };
				var levels = new TickList { Left = 10, Top = 10, Width = 80, Height = 100 };
				foreach (var level in new[] { "4", "8", "16", "32" }) {
					levels.Add(level, true);
				}
				var worlds = new TickList { Left = 110, Top = 10, Width = 250, Height = 100 };
				foreach (var (world, on) in new[] { ("Tamriel [WRLD:0000003C]", true), ("DLC2SolstheimWorld [WRLD:04000800]", false), ("MarkarthWorld [WRLD:00016BB4]", true), ("Sovngarde [WRLD:0002EE41]", false),
					("SkuldafnWorld [WRLD:000278DD]", true), ("Blackreach [WRLD:0001EE62]", false), ("AlftandWorld [WRLD:0004F838]", true), ("DeepwoodRedoubtWorld [WRLD:000C5A27]", false), ("WindhelmWorld [WRLD:0001691D]", true) }) {
					worlds.Add(world, on);
				}
				var gone = new TaskCompletionSource();
				options.Pressed = () => {
					options.Pressed = null;
					Asked("worlds " + string.Join(",", worlds.Ticked.Select(w => w.Split(' ')[0])));
					Asked("levels " + levels.Ticked.Count());
					options.Close();
					gone.TrySetResult();
				};
				void Button() => options.Go = CreateWindowExW(0, "TButton", a_name == "xLODGen" ? "Generate" : "Start", Child | Shown, 10, 200, 90, 26, options.Handle, 0, 0, 0);
				if (a_name != "TexGen") {
					options.Controls.AddRange([levels, worlds]);
				}
				if (!small) {
					Button();
				}
				options.Show(main);
				if (small) {
					// (the moment its options are up, and again once the run has found them)
					main.WindowState = System.Windows.Forms.FormWindowState.Minimized;
					await Task.Delay(4000);
					main.WindowState = System.Windows.Forms.FormWindowState.Minimized;
					await Task.Delay(4000);
					Button();
				}
				await gone.Task;
				if (small) {
					main.WindowState = System.Windows.Forms.FormWindowState.Minimized;
				}
				if (a_name == "TexGen") {
					Asked("pbr " + MessageBoxW(main.Handle, "PBR textures detected. Continue?", "TexGen", 4));
				}
				Log("[00:03] Generating [1/2]");
				await Task.Delay(1500);
				Made(@"textures\made.dds");
				if (a_name == "xLODGen") {
					Log("[00:05] LOD generation done");
					return;
				}
				if (a_name == "TexGen") {
					Log("[00:05] TexGen completed successfully");
					Asked("end " + OwnWords("TexGen completed successfully.", "TexGen", "Zip and Exit", "Restart", "Exit TexGen"));
				} else {
					Log("[00:05] Save DynDOLOD plugins, save plugins and zip output");
					int End() => OwnWords("DynDOLOD plugins generated successfully.", "DynDOLOD", "Save and Zip and Exit", "Save and Exit", "Exit");
					if (small) {
						// (the first press is lost: the same question stands there still)
						End();
					}
					var end = End();
					Asked("end " + end);
					await Task.Delay(1000);
					if (end == 7) {
						Made("DynDOLOD.esm");
						Made("DynDOLOD.esp");
					}
				}
				main.Close();
			}
			main.Shown += (_, _) => Loaded();
			System.Windows.Forms.Application.Run(main);
		});
		ui.SetApartmentState(ApartmentState.STA);
		ui.Start();
		ui.Join();
		return 0;
	}

	// Each LOD step whole against such a window: its options found, the worlds ticked, started, its questions answered, its
	// output filed
	static void T_TheLodToolsAreDrivenThroughTheirWindows()
	{
		var quiet = DynDolodStep.SaveQuiet;
		DynDolodStep.SaveQuiet = TimeSpan.FromSeconds(2);
		try {
			foreach (var small in new[] { false, true })
			foreach (var (name, step, asked, made) in new (string, IStep, string, string)[] {
				("xLODGen", new XLodGenStep(), "worlds Tamriel,DLC2SolstheimWorld,WindhelmWorld|levels 4", @"textures\made.dds"),
				("TexGen", new TexGenStep(), "worlds Tamriel,MarkarthWorld,SkuldafnWorld,AlftandWorld,WindhelmWorld|levels 4|pbr 6|end 2", @"textures\made.dds"),
				("DynDOLOD", new DynDolodStep(), "worlds Tamriel,DLC2SolstheimWorld,WindhelmWorld|levels 4|end 7", @"DynDOLOD.esm|DynDOLOD.esp|textures\made.dds"),
			}) {
				using var stage = new ToolStage(name + "x64.exe");
				using var f = new FakeMo2();
				if (small) {
					File.WriteAllText(Path.Combine(stage.Folder, "minimized.txt"), "");
				}
				var output = Path.Combine(stage.Folder, "output of it");
				stage.Listed(f, name, $"-sse -o:\"{output}\"");
				f.Mod("LOD Output", ("Old.esp", false, []));
				Ticked(f, "LOD Output");
				f.WriteSetup((step.Key, new JsonObject { ["executable"] = name, ["output_mod"] = "LOD Output", ["output_dir"] = output, ["min_files"] = 1, ["deadline_min"] = 30,
					["worldspaces"] = new JsonArray("Tamriel", "DLC2SolstheimWorld", "WindhelmWorld") }));
				var took = Stopwatch.StartNew();
				var failed = stage.Run(f, step);
				Console.WriteLine($"      {name}{(small ? ", minimized" : "")}: {failed ?? "done"} in {took.Elapsed.TotalSeconds:0} s");
				var says = Path.Combine(stage.Folder, "asked.txt");
				Check(failed == null, $"{name}{(small ? ", minimized" : "")}: {failed} (asked: {(File.Exists(says) ? File.ReadAllText(says).Replace('\n', '|') : "nothing")})");
				Equal(asked, string.Join("|", File.ReadAllLines(says)), name + ": what was asked of it");
				var mod = Path.Combine(f.Mods, "LOD Output");
				Equal(made, string.Join("|", Directory.GetFiles(mod, "*", SearchOption.AllDirectories).Select(x => Path.GetRelativePath(mod, x)).Where(x => x != "meta.ini").Order(StringComparer.Ordinal)), name + ": its output, and no old one");
			}
		} finally {
			DynDolodStep.SaveQuiet = quiet;
		}
	}

	// ----- a launcher of paper (Landscape Fixer's kind): one button, grey while it works -----

	// its settings are the test's own file: the real one's stand in this PC's app data
	sealed class PaperLauncher(string a_settings, bool a_alone = false) : LauncherStep
	{
		protected override string? WorksAlone(string? a_exe) => a_alone ? "--autostart" : null;
		protected override string? OwnLog => Path.Combine(Path.GetDirectoryName(a_settings)!, "autostart.log");
		protected override string? TranslationFolder => "words";
		public override string Key => "landscapefixer";
		protected override string TitleRx => "^Landscape Fixer";
		protected override string[] StartNames => ["Generate", "Start"];
		protected override string? OutputPlugin => "LandscapeFixer.esp";
		protected override string SettingsFile(RunContext a_ctx) => a_settings;
		protected override string? FirstSettings => Path.Combine(Path.GetDirectoryName(a_settings)!, "all.json");
	}

	static int FakeLauncher(string[] a_args)
	{
		FreeConsole();
		var here = AppContext.BaseDirectory;
		// what it is given, and what stands in the mod list it reads (the settings go back as they were after it)
		File.Copy(Path.Combine(here, "settings.json"), Path.Combine(here, "seen settings.txt"), true);
		var told = JsonNode.Parse(File.ReadAllText(Path.Combine(here, "settings.json")))!;
		File.Copy(Path.Combine(told["Mo2InstancePath"]!.ToString(), "profiles", told["Mo2ProfileName"]!.ToString(), "modlist.txt"), Path.Combine(here, "seen modlist.txt"), true);
		if (a_args.Contains("--autostart")) {
			var code = int.Parse(File.ReadAllText(Path.Combine(here, "ends with.txt")), System.Globalization.CultureInfo.InvariantCulture);
			Thread.Sleep(3000);
			if (code == 0) {
				var made = JsonNode.Parse(File.ReadAllText(Path.Combine(here, "settings.json")))!["OutputLocation"]!.ToString();
				File.WriteAllText(Path.Combine(made, "mesh.nif"), "made");
				File.WriteAllText(Path.Combine(made, "LandscapeFixer.esp"), "made");
			}
			File.WriteAllText(Path.Combine(here, "autostart.log"), $"2026-12-24T10:00:00 exit code {code}\r\n{(code == 0 ? "Fertig" : "No game folder")}\r\n\r\nohne PBR generiert\r\nmeshes: 3\r\n{string.Join(' ', a_args)}");
			return code;
		}
		var ui = new Thread(() => {
			System.Windows.Forms.Application.EnableVisualStyles();
			using var main = new System.Windows.Forms.Form { Text = "Landscape Fixer 2.0", Width = 500, Height = 300 };
			var go = new System.Windows.Forms.Button { Text = "Generate", Left = 10, Top = 10 };
			var small = File.Exists(Path.Combine(here, "minimized.txt"));
			go.Click += async (_, _) => {
				go.Enabled = false;
				if (small) {
					main.WindowState = System.Windows.Forms.FormWindowState.Minimized;
				}
				var into = JsonNode.Parse(File.ReadAllText(Path.Combine(here, "settings.json")))!["OutputLocation"]!.ToString();
				await Task.Delay(4000);
				File.WriteAllText(Path.Combine(into, "mesh.nif"), "made");
				File.WriteAllText(Path.Combine(into, "LandscapeFixer.esp"), "made");
				go.Enabled = true;
			};
			main.Controls.Add(go);
			if (small) {
				main.WindowState = System.Windows.Forms.FormWindowState.Minimized;
			}
			System.Windows.Forms.Application.Run(main);
		});
		ui.SetApartmentState(ApartmentState.STA);
		ui.Start();
		ui.Join();
		return 0;
	}

	// a window that says nothing yet is waited for, for minutes; one that speaks and has no such button for the usual time alone
	static void T_AWindowThatSaysNothingYetIsWaitedFor()
	{
		var awake = 1_000_000_000UL;
		AwakeClock.AwakeProbe = () => awake;
		void Later(double a_seconds) => awake += (ulong)TimeSpan.FromSeconds(a_seconds).Ticks;
		try {
			var (says, asked) = ("Options | Cancel", 0);
			StepKit.Patience Waits() => new(() => {
				++asked;
				return says;
			}, TimeSpan.FromMinutes(1));
			var speaks = Waits();
			Check(!speaks.Over() && asked == 0, "within its time nothing is asked");
			Later(61);
			Check(!speaks.Over(), "one that speaks: a moment more");
			Later(11);
			Check(speaks.Over(), "and no longer");
			says = "";
			var silent = Waits();
			Later(9 * 60);
			Check(!silent.Over(), "one that says nothing is waited for");
			says = "Generate";
			Check(!silent.Over(), "it speaks: its button may come now");
			says = "";
			Later(5);
			Check(!silent.Over(), "(no answer for once is not the first silence again)");
			Later(6);
			Check(silent.Over(), "a moment from its first word on");
			var never = Waits();
			Later(10 * 60 + 1);
			Check(never.Over(), "and one that never speaks not for good");
		} finally {
			AwakeClock.AwakeProbe = null;
		}
	}

	// started, seen to work and seen to end - its window as it is, and minimized by the player
	static void T_ALauncherIsStartedAndItsEndSeen()
	{
		foreach (var small in new[] { false, true }) {
			using var stage = new ToolStage("LandscapeFixer.exe");
			using var f = new FakeMo2();
			if (small) {
				File.WriteAllText(Path.Combine(stage.Folder, "minimized.txt"), "");
			}
			stage.Listed(f, "Landscape Fixer", "");
			f.Mod("Landscape Output", ("Old.esp", false, []));
			Ticked(f, "Landscape Output");
			f.WriteSetup(("landscapefixer", new JsonObject { ["executable"] = "Landscape Fixer", ["output_mod"] = "Landscape Output", ["min_files"] = 2, ["deadline_min"] = 30 }));
			var failed = stage.Run(f, new PaperLauncher(Path.Combine(stage.Folder, "settings.json")));
			Check(failed == null, (small ? "minimized: " : "") + failed);
			Equal("LandscapeFixer.esp,mesh.nif", string.Join(",", Directory.GetFiles(Path.Combine(f.Mods, "Landscape Output")).Select(Path.GetFileName).Where(n => n != "meta.ini").Order(StringComparer.Ordinal)), "its output, and no old one");
		}
	}

	// told in a file beside it: its code, its output and where a new file beside it lands under Mod Organizer
	static int FakeTreeLodGen()
	{
		var told = File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "told.txt"));
		Thread.Sleep(2500);
		if (told[0] == "0") {
			File.WriteAllText(Path.Combine(told[1], "TreeLODGen_report.csv"), "tree");
		}
		File.WriteAllText(Path.Combine(told[2], "TreeLODGen.log"), "TreeLODGen\r\nthe last word\r\n\r\n");
		return int.Parse(told[0], System.Globalization.CultureInfo.InvariantCulture);
	}

	// started inside Mod Organizer it is judged by its code and its report, and its log is kept with the run, not in the overwrite
	static void T_TreeLodGenInsideMo2KeepsItsLog()
	{
		foreach (var code in new[] { "0", "1" }) {
			using var stage = new ToolStage("TreeLODGen.exe");
			using var f = new FakeMo2();
			stage.Listed(f, "TreeLODGen", "");
			var ini = Path.Combine(f.Instance, "ModOrganizer.ini");
			var mo2 = Mo2Instance.Load(f.Exe, f.Instance);
			var away = Path.Combine(f.Root, "Away", "Mods");
			Directory.CreateDirectory(Path.GetDirectoryName(away)!);
			Directory.Move(mo2.ModsDir, away);
			var text = File.ReadAllText(ini);
			var line = "[Settings]\r\nmod_directory=" + ToolFinder.QtText(away.Replace('\\', '/'));
			File.WriteAllText(ini, text.Contains("[Settings]", StringComparison.Ordinal) ? text.Replace("[Settings]", line, StringComparison.Ordinal) : text + "\r\n" + line + "\r\n");
			f.WriteSetup(("treelodgen", new JsonObject { ["exe"] = stage.Exe, ["output_mod"] = "Trees Out", ["deadline_min"] = 30 }));
			Directory.CreateDirectory(mo2.OverwriteDir);
			Directory.CreateDirectory(Path.Combine(away, "Trees Out"));
			File.WriteAllLines(Path.Combine(stage.Folder, "told.txt"), [code, Path.Combine(away, "Trees Out"), mo2.OverwriteDir]);
			var failed = stage.Run(f, new TreeLodGenStep());
			Check(code == "0" ? failed == null : failed != null && failed.Contains("the last word", StringComparison.Ordinal), $"code {code}: {failed}");
			Check(File.ReadAllText(Directory.GetFiles(Runner.RunsDir(f.Data), "TreeLODGen output.txt", SearchOption.AllDirectories).Single()).Contains("the last word", StringComparison.Ordinal), "its log is with the run");
			Check(!File.Exists(Path.Combine(mo2.OverwriteDir, "TreeLODGen.log")), "and not left in the overwrite");
		}
	}

	// one that can do its run by itself (Landscape Fixer 2.0.4 and newer) is asked to, and judged by its exit code and its log
	static void T_ALauncherThatWorksAloneIsLeftTo()
	{
		foreach (var (version, alone) in new[] { ("2.0.3.0", false), ("2.0.4.0", true), ("2.0.7.0", true), ("2.1.0", true), ("", false), (null, false) }) {
			Equal(alone, LandscapeFixerStep.KnowsAutostart(version), "version " + version);
		}
		foreach (var code in new[] { 0, 1, 2 }) {
			using var stage = new ToolStage("LandscapeFixer.exe");
			using var f = new FakeMo2();
			File.WriteAllText(Path.Combine(stage.Folder, "ends with.txt"), code.ToString(System.Globalization.CultureInfo.InvariantCulture));
			Directory.CreateDirectory(Path.Combine(stage.Folder, "words"));
			File.WriteAllText(Path.Combine(stage.Folder, "words", "de.json"), """{ "launcher": { "generatePbrSlots": { "unattended": "ohne PBR generiert" } } }""");
			stage.Listed(f, "Landscape Fixer", "--own");
			f.Mod("Landscape Output", ("Old.esp", false, []));
			Ticked(f, "Landscape Output");
			// (as a run has it by then)
			File.WriteAllText(Path.Combine(f.ProfileDir, "modlist.txt"), f.Text("modlist.txt").Replace("+Landscape Output", "-Landscape Output", StringComparison.Ordinal));
			File.WriteAllText(Path.Combine(stage.Folder, "all.json"), code == 1 ? "{ no settings" : """{ "UiLanguage": "de", "OutputLocation": "C:\\Elsewhere" }""");
			f.WriteSetup(("landscapefixer", new JsonObject { ["executable"] = "Landscape Fixer", ["output_mod"] = "Landscape Output", ["min_files"] = 2, ["deadline_min"] = 30 }));
			var failed = stage.Run(f, new PaperLauncher(Path.Combine(stage.Folder, "settings.json"), true), true);
			var log = File.ReadAllText(Directory.GetFiles(Runner.RunsDir(f.Data), "log.txt", SearchOption.AllDirectories).Single());
			var given = JsonNode.Parse(File.ReadAllText(Path.Combine(stage.Folder, "seen settings.txt")))!;
			Equal(Path.Combine(f.Mods, "Landscape Output"), given["OutputLocation"]!.ToString(), "it builds straight into the output mod");
			Equal(code == 1 ? null : "de", given["UiLanguage"]?.ToString(), "with no settings for this Mod Organizer yet, the ones it kept for all of them carry over");
			Check(File.ReadAllText(Path.Combine(stage.Folder, "seen modlist.txt")).Contains("-Landscape Output", StringComparison.Ordinal), "the output mod is off while it looks for meshes");
			Check(!File.Exists(Path.Combine(stage.Folder, "settings.json")), "a settings file made for the run is gone after it");
			if (code == 0) {
				Check(failed == null, failed ?? "");
				Check(log.Contains("! Landscape Fixer: ohne PBR generiert", StringComparison.Ordinal), "what it did without is told: " + log);
				Check(File.ReadAllText(Directory.GetFiles(Runner.RunsDir(f.Data), "Landscape Fixer output.txt", SearchOption.AllDirectories).Single()).Contains("--own --autostart", StringComparison.Ordinal), "its entry's own arguments stay");
			} else {
				Check(failed != null && failed.Contains(code == 2 ? "did not start its run" : "stopped on an error", StringComparison.Ordinal) && failed.Contains("No game folder", StringComparison.Ordinal), "its code and its words: " + failed);
				Equal("TR-417", Explain.For("landscapefixer", failed!)?.Code, "and what to do about it is known");
			}
		}
	}

	// Mod Organizer's helper asks at its start whether to take over the download links: answered No in one the run started,
	// never in the player's
	static void T_TheLinkHelpersQuestionIsAnsweredNo()
	{
		foreach (var ours in new[] { true, false }) {
			using var f = new FakeMo2();
			foreach (var file in Directory.GetFiles(AppContext.BaseDirectory)) {
				File.Copy(file, Path.Combine(f.Instance, Path.GetFileName(file)));
			}
			File.Copy(Environment.ProcessPath!, Path.Combine(f.Instance, "nxmhandler.exe"));
			File.Copy(Path.Combine(Environment.SystemDirectory, "cmd.exe"), f.Exe, true);
			var answer = Path.Combine(f.Instance, "answer.txt");
			Process? mo2 = null;
			Process Open() => mo2 = Process.Start(new ProcessStartInfo(f.Exe) { Arguments = "/d /q /k", WorkingDirectory = f.Instance, UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true })!;
			using var over = new CancellationTokenSource();
			try {
				var c = new Mo2Control(Mo2Instance.Load(f.Exe, f.Instance), "Test", RunLog.Null) {
					ReadyProbe = () => new(true, true, TimeSpan.Zero, null), AllowCloseTheirs = true, Launch = (cmd, folder) => Open().Id,
				};
				if (ours) {
					c.Start(over.Token);
				} else {
					Open();
				}
				mo2!.StandardInput.WriteLine(".\\nxmhandler.exe");
				Soon(() => Uia.Boxes(Procs.Pids("nxmhandler.exe")).FirstOrDefault(b => b.Buttons.Count > 1), "its question");
				// (the stand-in has no window of its own to close: the close is ended once the question is dealt with)
				var close = Task.Run(() => {
					try {
						c.Close(TimeSpan.FromMinutes(6), over.Token);
					} catch (Exception e) when (e is OperationCanceledException or StepFailedException) {
					}
				});
				for (var sw = Stopwatch.StartNew(); !File.Exists(answer) && sw.Elapsed < TimeSpan.FromSeconds(ours ? 300 : 10);) {
					Thread.Sleep(100);
				}
				Thread.Sleep(300);
				over.Cancel();
				close.Wait(TimeSpan.FromMinutes(5));
				Equal(ours ? "7" : "", File.Exists(answer) ? File.ReadAllText(answer) : "", ours ? "No, in the run's own" : "left alone in the player's");
			} finally {
				EndFrom("nxmhandler.exe", f.Instance);
				if (mo2 is { HasExited: false }) {
					mo2.Kill();
					mo2.WaitForExit(5000);
				}
				mo2?.Dispose();
			}
		}
	}
}
