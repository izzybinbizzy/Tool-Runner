// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
using System.IO;
using System.Text.Json.Nodes;
using ToolRunner;
using ToolRunner.Steps;

namespace ToolRunner.Tests;

// What the window and the program's other doors (the AI assistant's line) do with a setup
public static partial class Program
{
	static JsonObject Json(string a_text) => (JsonObject)JsonNode.Parse(a_text)!;

	// Settings edits a copy made when it was drawn. A step ticked, moved or set to its old output in the main window meanwhile
	// was put back as it had been by the next Save in Settings, with no word
	static void T_ASaveInSettingsKeepsWhatTheMainWindowChanged()
	{
		const string at = """
			{ "newGame": false, "keepBackups": 5, "mo2": { "exe": "a", "profile": "P" }, "steps": [
				{ "step": "xlodgen", "on": true, "settings": { "min_files": 100 } },
				{ "step": "texgen", "on": true, "settings": { "min_files": 1 } },
				{ "step": "dyndolod", "on": true, "useOld": true, "settings": {} } ] }
			""";
		var drawn = Json(at);
		var copy = Json(at);
		var texgen = (JsonObject)copy["steps"]![1]!["settings"]!;
		// in Settings: a step's value and a number of the setup
		copy["keepBackups"] = 9;
		// in the main window: another order, a tick, an old output no longer used, a new game, a step added
		var now = Json("""
			{ "newGame": true, "keepBackups": 5, "mo2": { "exe": "a", "profile": "P" }, "steps": [
				{ "step": "texgen", "on": false, "settings": { "min_files": 1 } },
				{ "step": "xlodgen", "on": true, "settings": { "min_files": 100 } },
				{ "step": "dyndolod", "on": true, "settings": {} },
				{ "step": "pandora", "on": true, "settings": {} } ] }
			""");
		texgen["min_files"] = 7;
		copy = Setup.MergeEdits(drawn, copy, now);
		Check(JsonNode.DeepEquals(copy, Json("""
			{ "newGame": true, "keepBackups": 9, "mo2": { "exe": "a", "profile": "P" }, "steps": [
				{ "step": "texgen", "on": false, "settings": { "min_files": 7 } },
				{ "step": "xlodgen", "on": true, "settings": { "min_files": 100 } },
				{ "step": "dyndolod", "on": true, "settings": {} },
				{ "step": "pandora", "on": true, "settings": {} } ] }
			""")), "both changes stand: " + copy.ToJsonString());
		// nothing changed meanwhile: the copy is saved as it was edited
		var same = Json(at);
		same["keepBackups"] = 2;
		var before = same.ToJsonString();
		same = Setup.MergeEdits(Json(at), same, Json(at));
		Equal(before, same.ToJsonString(), "an unchanged setup changes nothing");
		// the same value changed in both: the one edited in Settings is the one its Save is pressed for
		var mine = Json("""{ "a": 1 }""");
		mine["a"] = 2;
		mine = Setup.MergeEdits(Json("""{ "a": 1 }"""), mine, Json("""{ "a": 3 }"""));
		Equal(2, mine["a"]!.GetValue<int>(), "a value edited here is not taken back");
		// a step listed twice
		var twice = Json("""{ "steps": [ { "step": "acmos", "on": true, "n": 1 }, { "step": "acmos", "on": true, "n": 2 } ] }""");
		twice = Setup.MergeEdits((JsonObject)twice.DeepClone(), twice, Json("""{ "steps": [ { "step": "acmos", "on": true, "n": 1 }, { "step": "acmos", "on": false, "n": 2 } ] }"""));
		Equal("""{"steps":[{"step":"acmos","on":true,"n":1},{"step":"acmos","on":false,"n":2}]}""", twice.ToJsonString(), "each of the two keeps its own tick");
	}

	// The AI assistant's line: whatever arrives on it is answered, and nothing on it ends the server
	static void T_TheAssistantsLineSurvivesWhatItIsSent()
	{
		var dir = Path.Combine(Path.GetTempPath(), "Tool Runner tests", "mcp " + Guid.NewGuid().ToString("N")[..8], "Setups");
		Directory.CreateDirectory(dir);
		(string, int) Run(string[] a_args, bool a_starts) => throw new System.Text.Json.JsonException("a record that does not read");
		string? Line(string a_line) => App.Mcp.Reply(a_line, dir, Run)?.ToJsonString();
		try {
			Check(Line("not json")!.Contains("-32700", StringComparison.Ordinal), "no JSON at all");
			Check(Line("""{"id":1,"id":2,"method":"ping"}""")!.Contains("-32700", StringComparison.Ordinal), "a name given twice in one message: " + Line("""{"id":1,"id":2,"method":"ping"}"""));
			Check(Line("""{"id":1,"method":"tools/call","params":{"name":"status","name":"stop"}}""")!.Contains("error", StringComparison.Ordinal), "and deeper in it");
			Check(Line("5")!.Contains("-32600", StringComparison.Ordinal) && Line("[]")!.Contains("-32600", StringComparison.Ordinal) && Line("null")!.Contains("-32600", StringComparison.Ordinal), "no request");
			Equal<string?>(null, Line("""{"method":"notifications/initialized"}"""), "a notice gets no answer");
			var several = JsonNode.Parse(Line("""[{"id":1,"method":"ping"},{"method":"notifications/initialized"},{"id":2,"method":"ping"}]""")!) as JsonArray;
			Equal(2, several?.Count ?? 0, "several messages in one line: one list, with an answer to each that wants one");
			Equal<string?>(null, Line("""[{"method":"notifications/initialized"}]"""), "a list of notices gets none");
			string Version(string a_asked) => JsonNode.Parse(Line($$$"""{"id":1,"method":"initialize","params":{"protocolVersion":"{{{a_asked}}}"}}""")!)!["result"]!["protocolVersion"]!.GetValue<string>();
			Equal("2024-11-05", Version("2024-11-05"), "a version it speaks is agreed to");
			Equal(App.Mcp.Protocols[0], Version("1999-01-01"), "one it does not speak is answered with its newest");
			File.WriteAllText(Path.Combine(dir, "Mine.json"), $$"""{ "{{App.Mcp.Setting}}": true }""");
			Check(Line("""{"id":3,"method":"tools/call","params":{"name":"check","arguments":{"setup":"Mine"}}}""")!.Contains("a record that does not read", StringComparison.Ordinal), "a command that breaks off is an answer too");
			// a message of many megabytes, then a small one: each is answered, in its order
			using var said = new StringWriter();
			var big = $$$"""{"id":4,"method":"no such thing","params":{"text":"{{{new string('x', 20_000_000)}}}"}}""";
			Equal(0, App.Mcp.Serve(new StringReader(big + "\n\n" + """{"id":5,"method":"ping"}""" + "\n"), said, dir, Run), "the app closed its end");
			var answers = said.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
			Check(answers.Length == 2 && answers[0].Contains("-32601", StringComparison.Ordinal) && answers[1].Contains("\"id\":5", StringComparison.Ordinal), "the huge one and the one after it: " + string.Join(" | ", answers.Select(a => a[..Math.Min(a.Length, 90)])));
		} finally {
			Directory.Delete(Path.GetDirectoryName(dir)!, true);
		}
	}

	// Mod Organizer's own record of a mod, rewritten while a tool works, is no file of the tool's
	static void T_ModOrganizersRecordIsNoOutput()
	{
		using var f = new FakeMo2();
		var mod = Path.Combine(f.Mods, "Output A");
		var old = DateTime.UtcNow.AddDays(-2);
		File.SetLastWriteTimeUtc(Path.Combine(mod, "OutA.esp"), old);
		File.WriteAllText(Path.Combine(mod, "meta.ini"), "[General]\r\nversion=2\r\n");
		Equal(old, Files.NewestWrite(mod), "the newest of the tool's own files");
	}

	// A message that sends the player to a page of Settings, or to History, names one that is there, and on it a label that is
	// there: read off the window's own source, page by page. A setting moved to another page fails here
	static void T_EveryPlaceAMessageNamesIsThere()
	{
		var app = Path.Combine(Path.GetDirectoryName(SourceDir())!, "Runner.App");
		if (!Directory.Exists(app)) {
			throw new NotNowException($"the source is not at {app}");
		}
		var source = File.ReadAllText(Path.Combine(app, "SettingsPanel.cs"));
		var pages = System.Text.RegularExpressions.Regex.Matches(source, @"(\w+Page) = Page\(""([^""]+)""\)").ToDictionary(m => m.Groups[1].Value, m => (Name: m.Groups[2].Value, Labels: new List<string>()));
		Check(pages.Count == 10, "the ten pages were found: " + string.Join(", ", pages.Values.Select(p => p.Name)));
		// (what stands under the pages - Remove program data and its neighbours - is on none of them)
		var onNone = new List<string>();
		var on = "setupPage";
		foreach (var line in source.Split('\n')) {
			if (System.Text.RegularExpressions.Regex.Match(line, @"\bstack = (\w+Page);") is { Success: true } turned) {
				on = turned.Groups[1].Value;
			}
			var to = System.Text.RegularExpressions.Regex.Match(line, @"(?:Field|Choice)\((\w+Page),") is { Success: true } named ? named.Groups[1].Value : on;
			foreach (System.Text.RegularExpressions.Match text in System.Text.RegularExpressions.Regex.Matches(line, @"(?:(?:Field|Choice)\(\w+, apply, |Head\(|Content = )""((?:[^""\\]|\\.)+)""")) {
				(line.Contains("Button { Content", StringComparison.Ordinal) ? onNone : pages[to].Labels).Add(text.Groups[1].Value.Replace("_", "", StringComparison.Ordinal).Replace(" ...", "", StringComparison.Ordinal));
			}
		}
		pages["backupPage"].Labels.Add("Keep only the newest now");
		// (the character's list is drawn by a method of its own, called for the Game steps page)
		Check(source.Contains("CharacterChoice(stack, apply, work", StringComparison.Ordinal) && source.Contains("const string label = \"Character to load\"", StringComparison.Ordinal), "(the character's list is where it was)");
		pages["gamePage"].Labels.Add("Character to load");
		pages["stepPage"].Labels.AddRange([.. App.SettingsPanel.StepLabels, .. StepCatalog.All.Select(s => s.Name), .. onNone]);
		pages["toolPage"].Labels.AddRange(onNone);
		var history = System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(Path.Combine(app, "MainWindow.xaml.cs")), @"Content = ""([^""]+?)(?: \.\.\.)?""").Select(m => m.Groups[1].Value).ToList();
		static bool Named(IEnumerable<string> a_labels, string a_place) => a_labels.Any(l => a_place.StartsWith(l.Split(" (")[0], StringComparison.OrdinalIgnoreCase) || l.StartsWith(a_place, StringComparison.OrdinalIgnoreCase));
		var wrong = new List<string>();
		var looked = 0;
		var labels = 0;
		foreach (var (code, text) in RunnerErrors.All.Select(e => (e.Code, e.Todo))) {
			foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(text, @"(Settings|History) > ""?([A-Z][^>.,;()""]*)(?:"")?(?:> ""?([^>.,;()""]+))?")) {
				++looked;
				labels += m.Groups[3].Success ? 1 : 0;
				var (first, second) = (m.Groups[2].Value.Trim(), m.Groups[3].Value.Trim());
				var page = pages.Values.FirstOrDefault(p => first.StartsWith(p.Name, StringComparison.Ordinal));
				if (m.Groups[1].Value == "History" ? !Named(history, first) : page.Name == null ? !Named(onNone, first) : second != "" && !Named(page.Labels, second)) {
					wrong.Add($"{code}: {m.Value}");
				}
			}
		}
		// (the boxes of the main window's own buttons: their buttons, and in Tools a tool's name)
		List<string> InBox(params string[] a_files) => [.. a_files.SelectMany(f => System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(Path.Combine(app, f)), @"Content = (?:[^,;]*? )?""([^""]+?)(?: \.\.\.)?""").Select(m => m.Groups[1].Value.Replace("_", "", StringComparison.Ordinal)))];
		var boxes = new Dictionary<string, List<string>> { ["New setup"] = InBox("NewSetupDialog.cs"), ["Tools"] = [.. InBox("ToolsDialog.cs"), .. StepCatalog.All.Select(s => s.Name)] };
		foreach (var (code, text) in RunnerErrors.All.Select(e => (e.Code, e.Todo))) {
			foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(text, @"(?<!> )\b(New setup|Tools) > ""?([A-Z][^>.,;()""]*)")) {
				++looked;
				if (!Named(boxes[m.Groups[1].Value], m.Groups[2].Value.Trim())) {
					wrong.Add($"{code}: {m.Value}");
				}
			}
		}
		Check(looked > 15 && labels > 8, $"the places were found in the texts ({looked}, {labels} of them with a label)");
		Check(wrong.Count == 0, "places that are not there: " + string.Join(" | ", wrong));
	}

	// a folder this user made is this user's; one that is not there is nobody's
	static void T_AFolderOfOnesOwnIsNotAnothers()
	{
		using var f = new FakeMo2();
		Check(!Files.IsSomeoneElses(f.Root), "a folder made here");
		Check(!Files.IsSomeoneElses(Path.Combine(f.Root, "not there")), "a folder that is not there");
		// (Windows' own folder is its installer's: neither this user's nor an administrator's)
		if (!Wine.Here) {
			Check(Files.IsSomeoneElses(Environment.GetFolderPath(Environment.SpecialFolder.Windows)), "a folder of another's");
		}
		Check(Files.UserNumber.Length > 0 && Files.UserNumber.All(char.IsAsciiDigit), "the user's number: " + Files.UserNumber);
	}

	// A color a converter picks is picked again when the look changes: every value the window colors that way is told of by
	// Repaint, or stands in a list that is drawn again there. One left out kept the old look's color until its value changed
	static void T_ANewLookRepaintsEveryPickedColor()
	{
		var app = Path.Combine(Path.GetDirectoryName(SourceDir())!, "Runner.App");
		if (!Directory.Exists(app)) {
			throw new NotNowException($"the source is not at {app}");
		}
		var colored = System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(Path.Combine(app, "MainWindow.xaml")), @"\{Binding (\w+), Converter=\{StaticResource (?:KindBrush|StateBrush)\}").Select(m => m.Groups[1].Value).Distinct().ToList();
		Check(colored.Count >= 8, "the colored values were found: " + string.Join(", ", colored));
		var repaint = string.Concat(System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(Path.Combine(app, "MainViewModel.cs")).Replace("\r", "", StringComparison.Ordinal), @"public void Repaint\(\)\n\t\{.*?\n\t\}", System.Text.RegularExpressions.RegexOptions.Singleline).Select(m => m.Value));
		// (a row's right side is said again by a function of its own)
		repaint += System.Text.RegularExpressions.Regex.Match(File.ReadAllText(Path.Combine(app, "MainViewModel.cs")).Replace("\r", "", StringComparison.Ordinal), @"void RowChanged\(\)\n\t\{.*?\n\t\}", System.Text.RegularExpressions.RegexOptions.Singleline).Value;
		// (the guide's marks and titles, and the plan's: both whole lists are drawn again)
		string[] inGuide = repaint.Contains("Guide = [.. Guide]", StringComparison.Ordinal) && repaint.Contains("Plan = [.. Plan]", StringComparison.Ordinal) ? ["Kind", "TitleKind"] : [];
		var left = colored.Where(c => !repaint.Contains($"nameof({c})", StringComparison.Ordinal) && !inGuide.Contains(c)).ToList();
		Check(left.Count == 0, "a new look leaves these in the old one's color: " + string.Join(", ", left));
	}

	// After a run that stopped, going on where it stopped leads: START builds everything again, and it stood there as the one bright button
	static void T_GoingOnLeadsAfterARunThatStopped()
	{
		Equal("Primary, OnAccent", string.Join(", ", ToolRunner.App.MainWindow.StartLooks(false).Style, ToolRunner.App.MainWindow.StartLooks(false).Words), "nothing to go on with: START leads");
		Equal("Ghost, AccentLight", string.Join(", ", ToolRunner.App.MainWindow.StartLooks(true).Style, ToolRunner.App.MainWindow.StartLooks(true).Words), "a run to go on with: START steps back");
		var window = Path.Combine(Path.GetDirectoryName(SourceDir())!, "Runner.App", "MainWindow.xaml");
		if (!File.Exists(window)) {
			throw new NotNowException($"the source is not at {window}");
		}
		var xaml = File.ReadAllText(window);
		var (again, start) = (xaml.IndexOf("x:Name=\"RetryButton\"", StringComparison.Ordinal), xaml.IndexOf("x:Name=\"StartButton\"", StringComparison.Ordinal));
		Check(again > 0 && again < start, "\"Run again from\" stands first, for the eye and for the Tab key");
		Check(xaml[again..xaml.IndexOf("/>", again, StringComparison.Ordinal)].Contains("{StaticResource Primary}", StringComparison.Ordinal), "and is the bright one");
	}

	// What stays after the program's data went, and how to be rid of the entry in Mod Organizer's menu, is said where it matters
	static void T_WhatIsLeftBehindIsSaid()
	{
		var src = Path.GetDirectoryName(SourceDir())!;
		if (!Directory.Exists(Path.Combine(src, "Runner.App"))) {
			throw new NotNowException($"the source is not at {src}");
		}
		var box = File.ReadAllText(Path.Combine(src, "Runner.App", "SettingsPanel.cs"));
		var (warned, asked) = (box.IndexOf("After this no run can be undone.", StringComparison.Ordinal), box.IndexOf("\"Send them to the Recycle Bin\"", StringComparison.Ordinal));
		Check(warned > 0 && warned < asked, "the runs that can no longer be undone, before the question is answered");
		Check(File.ReadAllText(Path.Combine(src, "Runner.Core", "AddOn", "menu.py")).Contains("delete toolrunner.py from Mod Organizer's plugins folder", StringComparison.Ordinal), "an entry whose program is gone says which file it is");
	}

	// Space on a step: a list keeps that key for its own choosing, so it reaches the window only when it is heard on its way down.
	// Heard on its way up, as it was, it did nothing on a step that had been clicked
	static void T_SpaceReachesTheStepsBeforeTheirList()
	{
		Exception? failed = null;
		var t = new Thread(() => {
			try {
				var list = new System.Windows.Controls.ListBox();
				var item = new System.Windows.Controls.ListBoxItem { Content = "a step" };
				list.Items.Add(item);
				var (down, up) = (0, 0);
				list.PreviewKeyDown += (_, _) => ++down;
				list.KeyDown += (_, _) => ++up;
				using var source = new System.Windows.Interop.HwndSource(new System.Windows.Interop.HwndSourceParameters("a list nobody sees") { WindowStyle = 0 }) { RootVisual = list };
				list.UpdateLayout();
				foreach (var e in new[] { System.Windows.Input.Keyboard.PreviewKeyDownEvent, System.Windows.Input.Keyboard.KeyDownEvent }) {
					item.RaiseEvent(new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice, source, 0, System.Windows.Input.Key.Space) { RoutedEvent = e });
				}
				Equal("1, 0", $"{down}, {up}", "heard on the way down, kept by the list on the way up");
			} catch (Exception e) when (e is not OutOfMemoryException) {
				failed = e;
			}
		});
		t.SetApartmentState(ApartmentState.STA);
		t.Start();
		t.Join();
		if (failed != null) {
			throw new InvalidOperationException(failed.Message, failed);
		}
		var window = Path.Combine(Path.GetDirectoryName(SourceDir())!, "Runner.App", "MainWindow.xaml");
		if (File.Exists(window)) {
			Check(File.ReadAllText(window).Contains(" PreviewKeyDown=\"StepList_KeyDown\"", StringComparison.Ordinal), "the steps' list hears its keys on the way down");
		}
	}

	// What the program says reaches Windows as a screen reader hears it: a listener of Windows' own on a window nobody sees, and
	// the program's one way of saying things with nothing in its place
	static void T_WhatIsSaidReachesAScreenReader()
	{
		if (Wine.Here) {
			throw new NotNowException("Windows alone: Wine hands nothing on to a screen reader");
		}
		var (at, anchor, failed) = ((nint)0, (System.Windows.Controls.TextBlock?)null, (Exception?)null);
		using var up = new ManualResetEventSlim(false);
		var t = new Thread(() => {
			try {
				anchor = new System.Windows.Controls.TextBlock { Text = "a line" };
				using var source = new System.Windows.Interop.HwndSource(new System.Windows.Interop.HwndSourceParameters("a line nobody sees") { WindowStyle = 0 }) { RootVisual = anchor };
				at = source.Handle;
				up.Set();
				System.Windows.Threading.Dispatcher.Run();
			} catch (Exception e) when (e is not OutOfMemoryException) {
				failed = e;
				up.Set();
			}
		}) { IsBackground = true };
		t.SetApartmentState(ApartmentState.STA);
		t.Start();
		Check(up.Wait(TimeSpan.FromSeconds(20)) && failed == null, "the window is there: " + failed?.Message);
		using var heard = new ManualResetEventSlim(false);
		var said = "";
		System.Windows.Automation.AutomationEventHandler listen = (_, e) => {
			if (e is System.Windows.Automation.NotificationEventArgs n) {
				said = $"{n.NotificationProcessing}: {n.DisplayString}";
				heard.Set();
			}
		};
		var window = System.Windows.Automation.AutomationElement.FromHandle(at);
		var saying = System.Windows.Automation.AutomationElement.NotificationEvent;
		System.Windows.Automation.Automation.AddAutomationEventHandler(saying, window, System.Windows.Automation.TreeScope.Subtree, listen);
		try {
			anchor!.Dispatcher.Invoke(() => ToolRunner.App.A11y.Say(anchor, "To do in the game", true));
			Check(heard.Wait(TimeSpan.FromSeconds(20)), "Windows hands it on to who listens");
			Equal("ImportantMostRecent: To do in the game", said, "with its words, as an important one");
		} finally {
			System.Windows.Automation.Automation.RemoveAutomationEventHandler(saying, window, listen);
			anchor!.Dispatcher.InvokeShutdown();
			t.Join(TimeSpan.FromSeconds(20));
		}
	}

	// The grass cache's two ways, read one way everywhere: the step, its check, the preview and the tool's own window. Any word
	// but the exact "fasterngio" used to start the game for hours, unsaid by the preview
	static void T_TheGrassRouteIsReadOneWay()
	{
		static StepSettings By(string? a_word) => new(a_word == null ? [] : new JsonObject { ["by"] = a_word });
		Check(GrassStep.ByFasterNgio(By(null)) && GrassStep.ByFasterNgio(By("FasterNGIO")) && GrassStep.ByFasterNgio(By(" fasterngio ")), "FasterNGIO, however it is written, and when nothing is");
		Check(GrassStep.ByGame(By("Game")) && !GrassStep.ByFasterNgio(By("Game")), "the game");
		Check(!GrassStep.ByGame(By("faster ngio")) && !GrassStep.ByFasterNgio(By("faster ngio")), "another word is neither");
		using var f = new FakeMo2();
		var setup = f.WriteSetup(("grass", new JsonObject { ["by"] = "faster ngio", ["output_mod"] = "Output A" }));
		var found = Preflight.Run(setup, Mo2Instance.Load(f.Exe, f.Instance), ["grass"]).Where(i => i.Blocking && i.Text.Contains("\"by\"", StringComparison.Ordinal)).ToList();
		Check(found.Count == 1 && RunnerErrors.Find(found[0].Text)?.Code == "TR-308", "the check stops on it, with what to do: " + string.Join(" | ", found.Select(i => i.Text)));
	}

	// a number with a group's mark in it is asked about, never guessed
	static void T_AGroupedNumberIsNotGuessed()
	{
		foreach (var text in new[] { "1,500", "1.500", " 20,000 ", "1,500,000" }) {
			Check(App.SettingsPanel.Grouped(text), text);
		}
		foreach (var text in new[] { "1500", "1.5", "0,5", "0.125", "12", "", "1,50" }) {
			Check(!App.SettingsPanel.Grouped(text), "read as it stands: " + text);
		}
	}

	// A box's list: each entry in a row of its own, no word lost, and no piece of it put into the window's language alone
	static void T_ABoxsListKeepsItsWords()
	{
		Exception? failed = null;
		var t = new Thread(() => {
			try {
				ToolRunner.App.WindowWords.Use(new Dictionary<string, string> { ["Final save"] = "Letzter Spielstand", ["Nothing has been changed yet."] = "Noch nichts geändert." });
				static string Of(System.Windows.DependencyObject a_o) => a_o switch {
					System.Windows.Controls.TextBlock b => string.Concat(b.Inlines.OfType<System.Windows.Documents.Run>().Select(r => r.Text)),
					System.Windows.Controls.DockPanel d => string.Concat(d.Children.Cast<System.Windows.DependencyObject>().Select(Of)),
					System.Windows.Controls.Panel p => string.Join("\n", p.Children.Cast<System.Windows.DependencyObject>().Select(Of)),
					_ => "?",
				};
				const string text = "The tools that run:\n  1. xLODGen - remakes it\n  12. Final save\nAbout 5 min.\n\n- a line - with a dash\n      What to do: this\n\nNothing has been changed yet.";
				var body = ToolRunner.App.Ask.Body(text);
				ToolRunner.App.WindowWords.Tree(body);
				Equal(text, Of(body), "every word stands as it was");
				Equal(4, ((System.Windows.Controls.StackPanel)body).Children.OfType<System.Windows.Controls.DockPanel>().Count(), "four entries, each a row");
				var plain = ToolRunner.App.Ask.Body("Nothing has been changed yet.");
				ToolRunner.App.WindowWords.Tree(plain);
				Equal("Noch nichts geändert.", ((System.Windows.Controls.TextBlock)plain).Text, "a text with no list is put into the language whole");
				// a folder's path is never written in one of the ornamental fonts
				static string Fonts(System.Windows.FrameworkElement a_body)
				{
					var box = new System.Windows.Controls.Grid();
					box.Resources["PlainFont"] = new System.Windows.Media.FontFamily("Plain");
					box.Resources["UiFont"] = new System.Windows.Media.FontFamily("Picked");
					box.Children.Add(a_body);
					static IEnumerable<System.Windows.Controls.TextBlock> In(object a_o) => a_o is System.Windows.Controls.TextBlock b ? [b] :
						((System.Windows.Controls.Panel)a_o).Children.Cast<object>().SelectMany(In);
					return string.Join(",", In(a_body).Select(b => b.FontFamily.Source).Distinct());
				}
				Equal("Plain", Fonts(ToolRunner.App.Ask.Body("It is in C:/Backups.".Replace('/', Path.DirectorySeparatorChar))), "a text with a path");
				Equal("Plain", Fonts(ToolRunner.App.Ask.Body("It goes:\n  - C:/Backups\nDone.".Replace('/', Path.DirectorySeparatorChar))), "a list with a path");
				Equal("Picked", Fonts(ToolRunner.App.Ask.Body("It goes:\n  - nothing\nDone.")), "a list without one");
				Equal("Picked", Fonts(ToolRunner.App.Ask.Body("Nothing.")), "a text without one");
			} catch (Exception e) when (e is not OutOfMemoryException) {
				failed = e;
			} finally {
				ToolRunner.App.WindowWords.Use(new Dictionary<string, string>());
			}
		});
		t.SetApartmentState(ApartmentState.STA);
		t.Start();
		t.Join();
		if (failed != null) {
			throw new InvalidOperationException(failed.Message, failed);
		}
	}

	// a row a screen reader comes to is said in words, never as "GuideRow { Mark = 2, Title = ..."
	static void T_EveryRowIsSaidInWords()
	{
		var steps = ToolRunner.App.MainViewModel.FirstSteps(true, false, false).Select(r => r.ToString()).ToList();
		Equal("Make a setup, done", steps[0], "a step behind");
		Check(steps[1].StartsWith("2. Check it. Press Check (F5).", StringComparison.Ordinal), "the next one with what it says: " + steps[1]);
		Equal("3. Try a dry run", steps[2], "a later one by its name");
		Equal("Why: out of memory", new RunSummary.Row("Why", "out of memory").ToString(), "a line of the summary");
	}
}
