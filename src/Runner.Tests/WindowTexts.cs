// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json.Nodes;
using ToolRunner;
using ToolRunner.Steps;

namespace ToolRunner.Tests;

// The window's words in every language, its themes and its small rules
public static partial class Program
{
	// Two buttons of the main window, or two entries of the step list's menu, that stand there together never share an access
	// key - in English and in every shipped language: the second press would only move the focus, never press
	static void T_NoTwoButtonsShareAnAccessKey()
	{
		string[] always = ["_New setup", "_Put the profile back", "Compact _view", "T_ools", "_Settings", "Pop ou_t"];
		string[] ready = [.. always, "_Check", "_Dry run", "Run _again from {0}"];
		string[] running = [.. always, "Stop _after this step", "Stop _now", "_Done"];
		string[] menu = ["Run _only this step", "Run _from this step", "Run un_til this step", "D_elete this step", "Show h_idden steps ({0})", "Open _settings", "Open the output _mod's folder", "Open the tool's Mod _Page",
			"Move _up", "Move _down"];
		List<(string Where, string[] Texts)> together = [];
		foreach (var use in new[] { "Use o_ld output", "Build it a_gain" }) {
			together.Add(("the window, nothing running", [.. ready, use]));
			// (New setup is greyed while a run goes)
			together.Add(("the window, a run going", [.. running.Where(b => b != "_New setup"), use]));
			foreach (var hide in new[] { "_Hide this step", "Sho_w this step again" }) {
				together.Add(("the step's menu", [.. menu, use, hide]));
			}
		}
		var found = new List<string>();
		foreach (var name in ToolRunner.App.WindowWords.Shipped().Prepend("English")) {
			var words = name == "English" ? [] : ToolRunner.App.WindowWords.Read(ToolRunner.App.WindowWords.ShippedText(name)!, out _)!;
			foreach (var (where, texts) in together) {
				Check(name == "English" || texts.All(words.ContainsKey), $"{name} holds every one of them: {string.Join(" | ", texts.Where(x => !words.ContainsKey(x)))}");
				found.AddRange(texts.Select(x => words.GetValueOrDefault(x, x)).GroupBy(w => char.ToUpperInvariant(w[w.IndexOf('_') + 1])).Where(g => g.Count() > 1)
					.Select(g => $"{name}, {where}, Alt+{g.Key}: {string.Join(" | ", g)}"));
			}
		}
		Check(found.Count == 0, "shared access keys - " + string.Join("; ", found.Distinct()));
	}

	// The languages shipped inside the program: each one reads, gives every text a translation (none left empty), keeps one access
	// key where the English has one and every key shortcut the English names, and is offered in the language list
	static void T_EveryShippedLanguageReadsWhole()
	{
		var shipped = ToolRunner.App.WindowWords.Shipped();
		foreach (var name in new[] { "Deutsch", "Español", "Français", "Italiano", "Polski", "Português (Brasil)", "Türkçe", "Русский", "Українська", "日本語", "简体中文", "한국어" }) {
			Check(shipped.Contains(name), "shipped: " + name);
		}
		var offered = ToolRunner.App.WindowWords.Available();
		Check(offered[0] == ToolRunner.App.WindowWords.English && shipped.All(offered.Contains), "English first, then every shipped language: " + string.Join(", ", offered));
		foreach (var name in shipped) {
			var words = ToolRunner.App.WindowWords.Read(ToolRunner.App.WindowWords.ShippedText(name)!, out var problem);
			Check(words != null, $"{name} reads: {problem}");
			Check(words!.Count >= 300, $"{name} holds the window's texts ({words.Count})");
			foreach (var (english, word) in words) {
				Check(!string.IsNullOrWhiteSpace(word), $"{name}: no empty translation for {english}");
				if (english.Count(c => c == '_') == 1) {
					Check(word.Count(c => c == '_') == 1, $"{name}: one access key in {word}");
				}
				foreach (var key in System.Text.RegularExpressions.Regex.Matches(english, @"Ctrl\+(?:Enter|[A-Z,])|\bF\d\b").Select(m => m.Value)) {
					Check(word.Contains(key, StringComparison.Ordinal), $"{name}: {key} kept in {word}");
				}
			}
		}
	}

	// Every text the window's code hands to WindowWords - Word("..."), Format("...", values), F($"...") - has its words in every
	// shipped language. Read off Runner.App's own source: a text added without its words fails here, not in front of a player
	static void T_EveryTextTheCodeShowsIsInEveryLanguage()
	{
		var app = Path.Combine(Path.GetDirectoryName(SourceDir())!, "Runner.App");
		if (!Directory.Exists(app)) {
			throw new NotNowException($"the source is not at {app}");
		}
		// (the scan itself, on a made-up file: a call inside a comment is no text the window shows, and an escape is read as
		// the compiler reads it)
		var fixture = SourceWindowWords("// WindowWords.Word(\"Draft label\")\n/* WindowWords.Word(\"Also a draft\") */\nvar a = WindowWords.Word(\"\\x0041\");\n" +
			"var b = WindowWords.Word(\"\\x41g\\U0001F600\\a\");\nvar c = WindowWords.Word(Name('\\x41'));\nvar d = Other(\"Not shown\") + Other(\"x\");\n", "Fixture.cs");
		Equal("A | Ag\U0001F600\a", string.Join(" | ", fixture.Keys), "only the real calls, their escapes read as the compiler reads them (an escaped character in a call too)");
		Equal("One | Three | Two", string.Join(" | ", SourceWindowWords("\t_vm.Say(\"One\", \"bad\");\n\tSay(late ? \"Two\" : \"Three\", \"\");\n\tA11y.Say(w, \"no\");\n\tSay(why, \"bad\");\n", "Fixture.cs").Keys), "and what the message line says");
		Throws<Exception>(() => SourceWindowWords("\tSay(\"Not read: \" + e.Message, \"bad\");\n", "Fixture.cs"), "one put together of parts is found");
		Throws<Exception>(() => SourceWindowWords("\tSay($\"Not read: {why}\", \"bad\");\n", "Fixture.cs"), "and one with its values in it already");
		var keys = new SortedDictionary<string, string>(StringComparer.Ordinal);
		Equal("Fixture.cs:1 | Fixture.cs:2", string.Join(" | ", SourceSetInEnglish("\terrors.Text = \"Not saved: \" + e.Message;\n\tnote.ToolTip = $\"{a} did not open\";\n\terrors.Text = WindowWords.Format(\"Not saved: {0}\", \"x\");\n" +
			"\ta.Text = \"\";\n\tw.Content = new Border { Background = Brushes2.Get(\"Panel\") };\n\tt.Text = at.ToString(\"HH:mm ddd\") + \" - \" + Named;\n", "Fixture.cs")), "a text set in English is found");
		Equal("Fixture.cs:1 | Fixture.cs:3", string.Join(" | ", SourceRawReasons("\tSay(WindowWords.Format(\"Not read: {0}\", e.Message), \"bad\");\n\tSay(WindowWords.Format(\"Not read: {0}\", WindowWords.Reason(e.Message)), \"bad\");\n" +
			"\tSay(WindowWords.F($\"Not open ({why}): {file}\"), \"warn\");\n\tif (Late(WindowWords.Word(\"Not changed\")) is { } why) {\n", "Fixture.cs")), "a reason put into a sentence as it came is found");
		var english = new List<string>();
		var raw = new List<string>();
		foreach (var file in Directory.GetFiles(app, "*.cs")) {
			foreach (var (key, where) in SourceWindowWords(File.ReadAllText(file), Path.GetFileName(file))) {
				keys.TryAdd(key, where);
			}
			english.AddRange(SourceSetInEnglish(File.ReadAllText(file), Path.GetFileName(file)));
			raw.AddRange(SourceRawReasons(File.ReadAllText(file), Path.GetFileName(file)));
		}
		Check(raw.Count == 0, "a reason inside a sentence of the window is looked up too (WindowWords.Reason): " + string.Join(" | ", raw));
		Check(english.Count == 0, "a text set once the window stands goes through WindowWords: " + string.Join(" | ", english));
		keys.TryAdd(DataRemoval.RunGoing, "DataRemoval.cs");
		keys.TryAdd(DataRemoval.RunUnfinished, "DataRemoval.cs");
		Check(keys.Count > 250, "the texts were found in the source: " + keys.Count);
		// what the engine works out and the window shows in its own language
		foreach (var (file, least, one) in new[] { ("RunSummary.cs", 30, "Finished in {0}"), ("RunPreview.cs", 18, "The game starts for: {0}."), ("DryRun.cs", 5, "A start now would go ahead."),
			         ("RunnerErrors.cs", 2, "What to do: {0}"), ("DiskForecast.cs", 6, "{0} about {1} of {2} free"), ("LastRuns.cs", 35, "last run {0}: finished in {1}"), ("OldOutput.cs", 18, "It holds {0}.") }) {
			var said = SourceWindowWords(File.ReadAllText(Path.Combine(Path.GetDirectoryName(app)!, "Runner.Core", file)), file);
			Check(said.Count >= least && said.ContainsKey(one), $"{file}'s texts: {string.Join(" | ", said.Keys)}");
			foreach (var (key, where) in said) {
				keys.TryAdd(key, where);
			}
		}
		var advice = RunnerErrors.All.Select(e => e.Todo).Concat(ToolErrors.Advice).ToList();
		foreach (var key in Asks.Forms.Concat(Reasons.Forms).Concat(Verdicts.Forms).Concat(Verdicts.Tails).Concat(Doings.Forms).Concat(Shares.Forms).Concat(OldOutput.Meanings).Concat(advice)) {
			keys.TryAdd(key, "the engine's tables");
		}
		// (each is said through a format: one with a brace in it would throw as it is shown)
		Equal("", string.Join(" | ", advice.Where(t => Reasons.Plain(Reasons.English, t) != t)), "what to do about each problem reads as it is written");
		// a plugin of another author this program does not work with is named to no player
		foreach (var e in RunnerErrors.All) {
			Check(!(e.What + e.Todo).Contains("Root Builder", StringComparison.OrdinalIgnoreCase), $"{e.Code} names Root Builder");
		}
		foreach (var language in ToolRunner.App.WindowWords.Shipped()) {
			var words = ToolRunner.App.WindowWords.Read(ToolRunner.App.WindowWords.ShippedText(language)!, out _)!;
			var missing = keys.Where(k => !words.ContainsKey(k.Key)).Select(k => $"\"{k.Key}\" ({k.Value})").ToList();
			Check(missing.Count == 0, $"{language} lacks {missing.Count} text(s) the code shows: {string.Join(" | ", missing.Take(4))}");
		}
	}

	// The texts one C# file hands to WindowWords - Word("..."), Format("...", values), F($"...") - and to the message line (Say("...")), each with where it stands.
	// A call inside a comment hands nothing over, and is left out
	static SortedDictionary<string, string> SourceWindowWords(string a_code, string a_name)
	{
		var keys = new SortedDictionary<string, string>(StringComparer.Ordinal);
		var comment = SourceCommentMask(a_code);
		// (in its own file the calls stand without the class's name: the ones its properties make, never a method's own first line)
		var own = a_name == "WindowWords.cs";
		var engine = a_name is "RunnerErrors.cs" or "RunSummary.cs" or "RunPreview.cs" or "DryRun.cs" or "DiskForecast.cs" or "LastRuns.cs" or "OldOutput.cs";
		foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(a_code, own ? @"(?<![A-Za-z_.])(Word|Format)\(" : engine ? @"(?<![A-Za-z_.])(Say)\((?=\$"")" : @"WindowWords\.(Word|Format|F)\(|(?<=vm\.|a_w\.|[ \t])(Say)\((?=\$?""|[A-Za-z_.]+ \? "")")) {
			if (comment[m.Index] || own && a_code[Math.Max(0, m.Index - 30)..m.Index].TrimEnd().EndsWith("string", StringComparison.Ordinal)) {
				continue;
			}
			var start = m.Index + m.Length;
			var where = $"{a_name}:{a_code.AsSpan(0, start).Count('\n') + 1}";
			if (engine) {
				keys.TryAdd(SourceInterpolated(a_code, start).Format, where);
			} else if (m.Groups[2].Success) {
				Check(a_code[start] != '$', $"{where}: a text with values in it goes through WindowWords.F or Format before it is said");
				// (what is said is put into the language as a whole text: one put together of parts would stay English)
				var end = SourceSkip(a_code, start, ",)");
				Check(!System.Text.RegularExpressions.Regex.IsMatch(a_code[start..end], @"""\s*\+|\+\s*"""), $"{where}: a text with values in it goes through WindowWords.F or Format before it is said");
				foreach (var text in SourceLiterals(a_code, start, end).Where(x => x.Trim() != "")) {
					keys.TryAdd(text, where);
				}
			} else if (m.Groups[1].Value == "F") {
				var at = start;
				while (char.IsWhiteSpace(a_code[at])) {
					++at;
				}
				Check(a_code[at] == '$' && a_code[at + 1] == '"', $"{where}: F( takes one $\"...\" text");
				keys.TryAdd(SourceInterpolated(a_code, at).Format, where);
			} else {
				var end = SourceSkip(a_code, start, m.Groups[1].Value == "Format" ? ")," : ")");
				foreach (var text in SourceLiterals(a_code, start, end).Where(x => x.Trim() != "")) {
					keys.TryAdd(text, where);
				}
			}
		}
		return keys;
	}

	// Where a C# file puts a reason into a sentence of the window as it came (an exception's message, the "why" of something that did not
	// work): the sentence is then in the window's language and the reason in English
	static List<string> SourceRawReasons(string a_code, string a_name) =>
		[.. a_code.Split('\n').Select((line, i) => (Line: line, At: i + 1)).Where(l => l.Line.Contains("WindowWords.", StringComparison.Ordinal) && !l.Line.Contains("WithTodo(", StringComparison.Ordinal) &&
			System.Text.RegularExpressions.Regex.IsMatch(l.Line.Split(" is { } why)")[0], @"(?<!Reason\(|Ending\()\b(e\.Message|\w+\.Error\?\.Message|why|failedWhy|notShown|a_fault)(?=[)},])")).Select(l => $"{a_name}:{l.At}")];

	// Where a C# file sets a control's words (errors.Text = "...") without the window's language: the walk that translates a window
	// is past by then, so such a text stays English whatever language is picked. (A control made with its words is reached by the walk)
	static List<string> SourceSetInEnglish(string a_code, string a_name)
	{
		var found = new List<string>();
		foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(a_code, @"(?m)^[ \t]*[\w.]+\.(Text|ToolTip|Title|Content) = (?!new )")) {
			var said = a_code[(m.Index + m.Length)..SourceSkip(a_code, m.Index + m.Length, ";")];
			while (System.Text.RegularExpressions.Regex.Match(said, @"(WindowWords\.\w+|ToString|Brushes2\.Get|FindResource)\(") is { Success: true } call) {
				said = said.Remove(call.Index, SourceSkip(said, call.Index + call.Length, ")") + 1 - call.Index);
			}
			for (var i = 0; i < said.Length; ++i) {
				if (said[i] != '"' && !(said[i] == '$' && i + 1 < said.Length && said[i + 1] == '"')) {
					continue;
				}
				var (text, after) = said[i] == '"' ? SourceString(said, i) : SourceInterpolated(said, i);
				if (System.Text.RegularExpressions.Regex.IsMatch(text, "[A-Za-z]{3}")) {
					found.Add($"{a_name}:{a_code.AsSpan(0, m.Index).Count('\n') + 1}");
					break;
				}
				i = after - 1;
			}
		}
		return found;
	}

	// no text of the program speaks to its reader: read off everything between quotes in the source, comments left out (the names of the
	// off-screen pictures are no texts)
	static void T_NoTextSpeaksToItsReader()
	{
		static List<string> Speaking(string a_code, string a_name)
		{
			var code = a_code;
			if (a_name.EndsWith(".cs", StringComparison.Ordinal)) {
				var mask = SourceCommentMask(a_code);
				code = string.Concat(a_code.Select((c, i) => mask[i] && c != '\n' ? ' ' : c));
			} else {
				code = System.Text.RegularExpressions.Regex.Replace(code, a_name.EndsWith(".xaml", StringComparison.Ordinal) ? "(?s)<!--.*?-->" : @"(?m)^\s*(?:#|//).*$", "");
			}
			code = System.Text.RegularExpressions.Regex.Replace(code, "\\bSave(?:Box)?\\(\"[^\"]*\"", "");
			// (a verbatim text, a text, a character, a text of Python or JavaScript)
			return [.. System.Text.RegularExpressions.Regex.Matches(code, "@\"(?:[^\"]|\"\")*\"|\"(?:[^\"\\\\\\n]|\\\\.)*\"|'(?:[^'\\\\\\n]|\\\\.)*'").Select(m => m.Value)
				.Where(t => System.Text.RegularExpressions.Regex.IsMatch(t, @"\b(?:you|your|yours|yourself|we|our)\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase)).Select(t => $"{a_name}: {t}")];
		}
		Equal("a.cs: \"press Done when you are back\" | a.cs: @\"C:\\\"\" is your drive\" | b.py: 'Your profile'",
			string.Join(" | ", Speaking("// you\nx = '\"'; Say(\"press Done when you are back\"); // your\nSave(\"7c set up your tools\"); y = @\"C:\\\"\" is your drive\";", "a.cs").Concat(Speaking("# you\ntell('Your profile')", "b.py"))),
			"what the reader finds");
		var src = Path.GetDirectoryName(SourceDir())!;
		if (!Directory.Exists(src)) {
			throw new NotNowException($"the source is not at {src}");
		}
		string[] kinds = [".cs", ".xaml", ".py", ".js", ".sh"];
		var files = new[] { "Runner.Core", "Runner.App" }.SelectMany(p => Directory.EnumerateFiles(Path.Combine(src, p), "*", SearchOption.AllDirectories))
			.Where(f => kinds.Contains(Path.GetExtension(f)) && !Path.GetRelativePath(src, f).Split(Path.DirectorySeparatorChar).Any(d => d is "obj" or "bin")).ToList();
		Check(files.Count > 90, $"the files were found ({files.Count})");
		Equal("", string.Join("\n", files.SelectMany(f => Speaking(File.ReadAllText(f), Path.GetFileName(f)))), "texts that speak to the reader");
	}

	// Which characters of a C# file stand inside a comment (// to the line's end, /* to */). Strings and characters are
	// stepped over - a // inside a text is no comment - regular, verbatim (@"", with "" for a quote) and interpolated alike
	static bool[] SourceCommentMask(string a_s)
	{
		var mask = new bool[a_s.Length + 1];
		for (var i = 0; i < a_s.Length; ++i) {
			var c = a_s[i];
			var next = i + 1 < a_s.Length ? a_s[i + 1] : '\0';
			if (c == '/' && next == '/') {
				var end = a_s.IndexOf('\n', i);
				end = end < 0 ? a_s.Length : end;
				Array.Fill(mask, true, i, end - i);
				i = end;
			} else if (c == '/' && next == '*') {
				var end = a_s.IndexOf("*/", i + 2, StringComparison.Ordinal);
				end = end < 0 ? a_s.Length : end + 2;
				Array.Fill(mask, true, i, end - i);
				i = end - 1;
			} else if (c == '@' && next == '"' || c is '$' or '@' && next is '$' or '@' && i + 2 < a_s.Length && a_s[i + 2] == '"') {
				// a verbatim text: it ends at a lone quote
				var j = a_s.IndexOf('"', i) + 1;
				while (j < a_s.Length && !(a_s[j] == '"' && (j + 1 >= a_s.Length || a_s[j + 1] != '"'))) {
					j += a_s[j] == '"' ? 2 : 1;
				}
				i = j;
			} else if (c == '"') {
				i = SourceString(a_s, i).After - 1;
			} else if (c == '$' && next == '"') {
				i = SourceInterpolated(a_s, i).After - 1;
			} else if (c == '\'') {
				// (an escaped quote or a \u escape closes after its escape: the quote looked for begins past the backslash's own character)
				i += next == '\\' ? (a_s.IndexOf('\'', i + 3) - i) : 2;
			}
		}
		return mask;
	}

	// One escape of a C# text at a_s[a_i] (a backslash), read as the compiler reads it: what it stands for, and how many
	// characters it takes. \x takes one to four hex digits, as many as follow; \U eight, one character past the first plane
	static (string Value, int Length) SourceEscape(string a_s, int a_i)
	{
		static bool Hex(char a_c) => char.IsAsciiHexDigit(a_c);
		int Digits(int a_most) {
			var n = 0;
			while (n < a_most && a_i + 2 + n < a_s.Length && Hex(a_s[a_i + 2 + n])) {
				++n;
			}
			return n;
		}
		int Value(int a_n) => int.Parse(a_s.AsSpan(a_i + 2, a_n), System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture);
		var n = a_s[a_i + 1];
		switch (n) {
			case 'u':
				return (((char)Value(4)).ToString(), 6);
			case 'x': {
				var d = Digits(4);
				return (((char)Value(d)).ToString(), 2 + d);
			}
			case 'U':
				return (char.ConvertFromUtf32(Value(8)), 10);
			default:
				return ((n switch {
					'n' => '\n', 't' => '\t', 'r' => '\r', '0' => '\0', 'a' => '\a', 'b' => '\b', 'f' => '\f', 'v' => '\v', 'e' => '\u001b',
					_ => n,
				}).ToString(), 2);
		}
	}

	// --- C# source read for its texts: a string, an interpolated string, and the code between them
	// a_s[a_i] opens a plain string: what it holds, and the place after its closing quote
	static (string Value, int After) SourceString(string a_s, int a_i)
	{
		var sb = new StringBuilder();
		var i = a_i + 1;
		while (a_s[i] != '"') {
			if (a_s[i] != '\\') {
				sb.Append(a_s[i++]);
				continue;
			}
			var (value, length) = SourceEscape(a_s, i);
			sb.Append(value);
			i += length;
		}
		return (sb.ToString(), i + 1);
	}

	// from a_i on, code is stepped over - strings, characters, comments, and brackets with all they hold - to the first of
	// a_closers that stands outside every one of them: its place
	static int SourceSkip(string a_s, int a_i, string a_closers)
	{
		var depth = 0;
		for (var i = a_i; ; ++i) {
			var c = a_s[i];
			if (depth == 0 && a_closers.Contains(c)) {
				return i;
			}
			if (c is '(' or '[' or '{') {
				++depth;
			} else if (c is ')' or ']' or '}') {
				--depth;
			} else if (c == '"') {
				i = SourceString(a_s, i).After - 1;
			} else if (c == '$' && a_s[i + 1] == '"') {
				i = SourceInterpolated(a_s, i).After - 1;
			} else if (c == '\'') {
				// (an escaped character closes after its escape, a \u escape too: the quote looked for begins past the backslash's own character)
				i += a_s[i + 1] == '\\' ? (a_s.IndexOf('\'', i + 3) - i) : 2;
			} else if (c == '/' && a_s[i + 1] == '/') {
				i = a_s.IndexOf('\n', i);
			}
		}
	}

	// a_s[a_i] is the $ of $"...": the text as a FormattableString gives it ({0}, {1:00} where the values stand), and the
	// place after its closing quote
	static (string Format, int After) SourceInterpolated(string a_s, int a_i)
	{
		var sb = new StringBuilder();
		var holes = 0;
		var i = a_i + 2;
		while (a_s[i] != '"') {
			var c = a_s[i];
			if (c == '\\') {
				var (value, length) = SourceEscape(a_s, i);
				sb.Append(value);
				i += length;
			} else if ((c == '{' || c == '}') && a_s[i + 1] == c) {
				sb.Append(c).Append(c);
				i += 2;
			} else if (c == '{') {
				// (a value ends at its bracket, or at the comma or colon that begins how it is laid out)
				var end = SourceSkip(a_s, i + 1, "},:");
				var spec = "";
				if (a_s[end] != '}') {
					var close = SourceSkip(a_s, end, "}");
					spec = a_s[end..close];
					end = close;
				}
				sb.Append('{').Append(holes.ToString(System.Globalization.CultureInfo.InvariantCulture)).Append(spec).Append('}');
				++holes;
				i = end + 1;
			} else {
				sb.Append(c);
				++i;
			}
		}
		return (sb.ToString(), i + 1);
	}

	// the texts in the expression a_s[a_i..a_stop]: literals joined by + are one text, the two sides of a choice are two, and a
	// literal a comparison stands right before is none (it is compared with, not shown)
	static List<string> SourceLiterals(string a_s, int a_i, int a_stop)
	{
		var found = new List<string>();
		string? cur = null;
		var joined = false;
		var compared = false;
		for (var i = a_i; i < a_stop; ++i) {
			var c = a_s[i];
			if (c == '"') {
				var (value, after) = SourceString(a_s, i);
				if (compared) {
					compared = false;
				} else if (cur != null && joined) {
					cur += value;
				} else {
					if (cur != null) {
						found.Add(cur);
					}
					cur = value;
				}
				joined = false;
				i = after - 1;
			} else if (c == '$' && a_s[i + 1] == '"') {
				Check(false, "a text with values in it goes through F($\"...\"), never Word or Format: " + a_s[i..Math.Min(a_s.Length, i + 60)]);
			} else if (c == '/' && a_s[i + 1] == '/') {
				i = a_s.IndexOf('\n', i);
			} else if (c == '+') {
				joined = true;
			} else if (c is '=' or '!' && a_s[i + 1] == '=') {
				var next = i + 2;
				while (char.IsWhiteSpace(a_s[next])) {
					++next;
				}
				compared = a_s[next] == '"';
				++i;
			} else if (!char.IsWhiteSpace(c)) {
				if (c is '?' or ':' or ',') {
					joined = false;
				}
				if ((char.IsLetter(c) || c is '_' or '(') && cur != null && !joined) {
					found.Add(cur);
					cur = null;
				}
			}
		}
		if (cur != null) {
			found.Add(cur);
		}
		return found;
	}

	// a part of a window drawn again is walked again: a translation that is another text's English, with a translation of its
	// own, would then be translated twice. And every value a text takes ({0}, {1:0.0}) is in its translation
	static void T_NoTranslationIsAnotherTextsEnglish()
	{
		foreach (var name in ToolRunner.App.WindowWords.Shipped()) {
			var words = ToolRunner.App.WindowWords.Read(ToolRunner.App.WindowWords.ShippedText(name)!, out _)!;
			var twice = words.Where(p => p.Value != p.Key && words.TryGetValue(p.Value, out var again) && again != p.Value).Select(p => p.Key).ToList();
			Check(twice.Count == 0, $"{name}: nothing is translated twice ({string.Join(" | ", twice.Take(5))})");
			foreach (var (english, word) in words) {
				var places = System.Text.RegularExpressions.Regex.Matches(english, @"\{\d+(?:[,:][^}]*)?\}").Select(m => m.Value).Order(StringComparer.Ordinal).ToList();
				var kept = System.Text.RegularExpressions.Regex.Matches(word, @"\{\d+(?:[,:][^}]*)?\}").Select(m => m.Value).Order(StringComparer.Ordinal).ToList();
				Check(places.SequenceEqual(kept), $"{name}: every value of \"{english}\" has its place in \"{word}\"");
			}
		}
	}

	// "Settings > Game steps > Character to load" in a message or a refusal's advice: the page is one the window has, and the
	// setting it names stands on that page
	static void T_AdviceNamesThePageASettingIsOn()
	{
		var app = Path.Combine(Path.GetDirectoryName(SourceDir())!, "Runner.App");
		var panel = File.ReadAllLines(Path.Combine(app, "SettingsPanel.cs"));
		var pages = panel.SelectMany(l => System.Text.RegularExpressions.Regex.Matches(l, "(\\w+) = Page\\(\"([^\"]+)\"\\)")).ToDictionary(m => m.Groups[1].Value, m => m.Groups[2].Value);
		Check(pages.Count == 10, $"the settings' pages are read off the window's source: {pages.Count}");
		var on = new List<(string Label, string Page)>();
		var now = "";
		foreach (var line in panel) {
			if (System.Text.RegularExpressions.Regex.Match(line, "\\bstack = (\\w+);") is { Success: true } moved) {
				now = pages.GetValueOrDefault(moved.Groups[1].Value, now);
			}
			string Of(string a_panel) => a_panel == "stack" ? now : pages.GetValueOrDefault(a_panel, "");
			foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(line, "\\b(?:Field|Choice)\\((\\w+), apply, \"([^\"]+)\"")) {
				on.Add((m.Groups[2].Value, Of(m.Groups[1].Value)));
			}
			if (System.Text.RegularExpressions.Regex.Match(line, "^\\s*CharacterChoice\\((\\w+), apply") is { Success: true } who) {
				on.Add(("Character to load", Of(who.Groups[1].Value)));
			}
		}
		Check(on.Count > 25 && on.Contains(("Character to load", "Game steps")) && on.Contains(("Scratch folder (emptied after a run)", "Advanced")), $"each setting with its page: {on.Count}");
		// what else a page shows, by the words its source draws (headings, buttons, a step's own settings) and the steps' names
		var words = panel.SelectMany(l => System.Text.RegularExpressions.Regex.Matches(l, "\"([A-Z][^\"]{2,})\"")).Select(m => System.Text.RegularExpressions.Regex.Replace(m.Groups[1].Value.Replace("_", "", StringComparison.Ordinal), " (?:\\(|\\.\\.\\.).*", ""))
			.Concat(StepCatalog.DefaultOrder.Select(StepCatalog.Name)).ToHashSet(StringComparer.Ordinal);
		// the same words by the page that draws them (a step's own page holds the steps' names): advice that names a heading or a
		// button sends the player to the page it stands on
		var drawnOn = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
		// a part drawn by a function of its own ("BackupsBlock(a_w, a_vm, backupPage)") belongs to the page it is drawn on
		var inPart = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
		var page2 = "";
		var part = "";
		foreach (var line in panel) {
			if (System.Text.RegularExpressions.Regex.Match(line, "^\\tstatic \\S+ (\\w+)\\(") is { Success: true } fn) {
				part = fn.Groups[1].Value;
			}
			if (System.Text.RegularExpressions.Regex.Match(line, "\\bstack = (\\w+);") is { Success: true } moved) {
				page2 = pages.GetValueOrDefault(moved.Groups[1].Value, page2);
			}
			if (!drawnOn.TryGetValue(page2, out var here)) {
				drawnOn[page2] = here = new HashSet<string>(StringComparer.Ordinal);
			}
			if (!inPart.TryGetValue(part, out var mine)) {
				inPart[part] = mine = new HashSet<string>(StringComparer.Ordinal);
			}
			foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(line, "\"([A-Z][^\"]{2,})\"")) {
				var w = System.Text.RegularExpressions.Regex.Replace(m.Groups[1].Value.Replace("_", "", StringComparison.Ordinal), " (?:\\(|\\.\\.\\.).*", "");
				here.Add(w);
				mine.Add(w);
			}
		}
		foreach (var line in panel) {
			foreach (System.Text.RegularExpressions.Match call in System.Text.RegularExpressions.Regex.Matches(line, "\\b(\\w+)\\([^()]*\\b(\\w+Page)\\)")) {
				if (inPart.TryGetValue(call.Groups[1].Value, out var drawn) && pages.TryGetValue(call.Groups[2].Value, out var onPage)) {
					if (!drawnOn.TryGetValue(onPage, out var there)) {
						drawnOn[onPage] = there = new HashSet<string>(StringComparer.Ordinal);
					}
					there.UnionWith(drawn);
				}
			}
		}
		drawnOn.TryAdd("Steps", []);
		drawnOn["Steps"].UnionWith(StepCatalog.DefaultOrder.Select(StepCatalog.Name));
		// (the labels of a step's settings stand at the top of the file, before any page is drawn: a step's page shows them)
		drawnOn["Steps"].UnionWith(inPart.GetValueOrDefault("") ?? []);
		bool OnPage(string a_page, string a_shown) => drawnOn.TryGetValue(a_page, out var w) && w.Any(x => a_shown.StartsWith(x, StringComparison.Ordinal));
		// the add-ons' heading stands on Tools: advice naming it on another page is caught
		Check(OnPage("Tools", "ADD-ONS") && !OnPage("Program", "ADD-ONS"), "a heading is known by the page it stands on");
		var seen = 0;
		foreach (var file in new[] { SourceDir(), app }.SelectMany(d => Directory.EnumerateFiles(d, "*.cs", SearchOption.AllDirectories)).Where(f => !System.Text.RegularExpressions.Regex.IsMatch(f, @"\\(obj|bin)\\"))) {
			foreach (var line in File.ReadLines(file).Where(l => !l.TrimStart().StartsWith("//", StringComparison.Ordinal))) {
				foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(line, "(?<!Mod Organizer \\()Settings > ([A-Z][a-z]+(?: steps)?)( > )?(.*)")) {
					var (page, rest) = (m.Groups[1].Value, m.Groups[3].Value);
					Check(pages.ContainsValue(page), $"{Path.GetFileName(file)} names a page the settings do not have: {m.Value}");
					seen++;
					if (m.Groups[2].Success) {
						var quoted = System.Text.RegularExpressions.Regex.Match(rest, "^\\\\\"([^\\\\\"]+)\\\\\"");
						var named = on.Where(o => quoted.Success ? o.Label.StartsWith(quoted.Groups[1].Value, StringComparison.Ordinal) : rest.StartsWith(System.Text.RegularExpressions.Regex.Replace(o.Label, " \\(.*", ""), StringComparison.Ordinal)).ToList();
						// (a heading or a button of the page, which no field declares)
						if (named.Count == 0) {
							var shown = quoted.Success ? quoted.Groups[1].Value : rest;
							Check(words.Any(w => shown.StartsWith(w, StringComparison.Ordinal)), $"{Path.GetFileName(file)} names a setting no page has: {m.Value}");
							Check(OnPage(page, shown), $"{Path.GetFileName(file)} names what {page} does not show: {m.Value}");
							continue;
						}
						Check(named.Any(o => o.Page == page), $"{Path.GetFileName(file)} sends the player to the wrong page: {m.Value} - it is on {string.Join(" / ", named.Select(o => o.Page))}");
					}
				}
			}
		}
		Check(seen > 20, $"the advice was read: {seen}");
		// "History > Bug report": a button of that window, by the words on it
		var history = File.ReadAllText(Path.Combine(app, "MainWindow.xaml.cs"));
		history = history[history.IndexOf("	Grid HistoryPanel()", StringComparison.Ordinal)..];
		history = history[..history.IndexOf("\n	}", StringComparison.Ordinal)];
		var buttons = System.Text.RegularExpressions.Regex.Matches(history, "new Button \\{ Content = \"([^\"]+)\"").Select(m => m.Groups[1].Value.Replace(" ...", "", StringComparison.Ordinal)).ToHashSet(StringComparer.Ordinal);
		Check(buttons.Contains("Bug report") && buttons.Contains("Undo this run"), "History's buttons are read off its panel: " + string.Join(", ", buttons));
		// each "History > ..." of a text: the button's whole label, then the end of the words caught or a blank ("Open folder shows
		// it") - never a label that only starts the same ("Bug reporter" is not "Bug report")
		IEnumerable<(string Said, bool Known)> HistoryButtons(string a_text) =>
			System.Text.RegularExpressions.Regex.Matches(a_text, "History > ([A-Z][a-z]+(?: [a-z]+)*)").Select(m => (m.Value,
				buttons.Any(b => b.Length > 4 && (m.Groups[1].Value == b || m.Groups[1].Value.StartsWith(b + " ", StringComparison.Ordinal)))));
		foreach (var entry in RunnerErrors.All) {
			foreach (var (said, known) in HistoryButtons(entry.Todo)) {
				Check(known, $"{entry.Code} names a button History does not have: {said}");
			}
		}
		Check(HistoryButtons("send it (History > Bug report).").Single().Known && HistoryButtons("History > Open folder shows it").Single().Known &&
			!HistoryButtons("send it (History > Bug reporter).").Single().Known, "a button is named by its whole label");
	}

	// the languages packed into the program are the language files, every one, byte for byte, each found by its name (names
	// with letters of other alphabets too) - and nothing else is in the pack
	static void T_ThePackedLanguagesAreTheLanguageFiles()
	{
		var folder = Path.Combine(Path.GetDirectoryName(SourceDir())!, "Runner.App", "Languages");
		if (!Directory.Exists(folder)) {
			throw new NotNowException($"the source is not at {folder}");
		}
		var files = Directory.GetFiles(folder, "*.json").Select(f => Path.GetFileNameWithoutExtension(f)!).Order(StringComparer.Ordinal).ToList();
		Check(files.Count >= 12, "the language files were found: " + files.Count);
		Equal(string.Join("|", files), string.Join("|", ToolRunner.App.WindowWords.Shipped()), "the pack holds every language file and nothing else");
		foreach (var name in files) {
			Equal(File.ReadAllText(Path.Combine(folder, name + ".json")), ToolRunner.App.WindowWords.ShippedText(name), name + ": the packed text is the file's");
			// laid out as "Make a language file" writes one: one entry a line, by key in ordinal order (a translator's file made from
			// it lines up with the shipped ones, and a key added out of place is seen in review)
			var whole = File.ReadAllText(Path.Combine(folder, name + ".json"));
			Check(whole.Replace("\r\n", "", StringComparison.Ordinal).IndexOfAny(['\r', '\n']) < 0, name + ": every line ends as the language file writer ends it (CR LF, no lone CR or LF)");
			var lines = whole.Split('\n').Select(l => l.TrimEnd('\r')).Where(l => l.StartsWith("  \"", StringComparison.Ordinal)).ToList();
			var keys = lines.Select(l => System.Text.Json.Nodes.JsonNode.Parse("{" + l.TrimEnd(',') + "}")!.AsObject().Single().Key).ToList();
			Equal(ToolRunner.App.WindowWords.Read(ToolRunner.App.WindowWords.ShippedText(name)!, out _)!.Count, keys.Count, name + ": one entry a line");
			Check(keys.SequenceEqual(keys.Order(StringComparer.Ordinal)), name + ": the keys in order, first out of place: " + keys.Where((k, i) => i > 0 && string.CompareOrdinal(keys[i - 1], k) > 0).FirstOrDefault());
		}
		Equal<string?>(null, ToolRunner.App.WindowWords.ShippedText("No Such Language"), "a language that is not there");
	}

	// a folder counted, sized and dated without an object for each file comes to what the walk over every file came to
	static void T_AFolderIsCountedAsEveryFileInIt()
	{
		using var f = new FakeMo2();
		var dir = Path.Combine(f.Root, "counted");
		Directory.CreateDirectory(Path.Combine(dir, "sub", "deeper"));
		Directory.CreateDirectory(Path.Combine(dir, "empty"));
		var written = new[] { ("a.txt", 3, 2026), ("sub/b.dds", 5, 2025), ("sub/deeper/c.nif", 7, 2024), ("sub/.hidden", 11, 2023) };
		foreach (var (name, size, year) in written) {
			var file = Path.Combine(dir, name.Replace('/', '\\'));
			File.WriteAllBytes(file, new byte[size]);
			File.SetLastWriteTimeUtc(file, new DateTime(year, 3, 4, 5, 6, 7, DateTimeKind.Utc));
		}
		File.SetAttributes(Path.Combine(dir, "sub", ".hidden"), FileAttributes.Hidden | FileAttributes.ReadOnly);
		try {
			var every = new DirectoryInfo(dir).EnumerateFiles("*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = 0 }).ToList();
			Equal(every.Count, Files.CountFiles(dir), "as many files as the walk over every file finds, a hidden one too");
			Equal(every.Sum(x => x.Length), Files.SizeOf(dir), "their size");
			Equal(every.Max(x => x.LastWriteTimeUtc), Files.NewestWrite(dir), "the newest time");
			Equal(new DateTime(2026, 3, 4, 5, 6, 7, DateTimeKind.Utc), Files.NewestWrite(dir), "... which is the newest file's, in UTC");
			Equal(4, Files.CountFiles(dir), "four files");
			Equal(26L, Files.SizeOf(dir), "26 bytes");
			var gone = Path.Combine(dir, "not there");
			Check(Files.CountFiles(gone) == 0 && Files.SizeOf(gone) == 0 && Files.NewestWrite(gone) == DateTime.MinValue, "a folder that is not there");
		} finally {
			File.SetAttributes(Path.Combine(dir, "sub", ".hidden"), FileAttributes.Normal);
		}
	}

	// a shader-log line that counts what is left and also says a compile ended is kept as both: a later count never takes
	// away that the compile ended
	static void T_AShaderLogLineWithACountAndAMarkIsKeptAsBoth()
	{
		var d = new ShaderStep.LogDigest();
		// the line alone first: its count is kept with it, not only its mark
		d.Take("[12:00:00.000] [info] [ShaderTiming] Shader compilation completed, remaining=7\n");
		Check(d.Text.Contains("Shader compilation completed", StringComparison.Ordinal), "the line that says the compile ended is kept: " + d.Text);
		Equal<int?>(7, InGame.RemainingIn(d.Text), "and so is its count");
		// a later count takes the count's place, never the mark's
		d.Take("[12:00:01.000] [info] [ShaderTiming] slow shader: 10 ms, remaining=3\n");
		Check(d.Text.Contains("Shader compilation completed", StringComparison.Ordinal), "the line that says the compile ended stays: " + d.Text);
		Equal<int?>(3, InGame.RemainingIn(d.Text), "the newest count is the one asked");
		Check(d.Text.EndsWith("slow shader: 10 ms, remaining=3", StringComparison.Ordinal), "and stands last");
	}

	// what a screen reader says of a control - its name, and the help text after it - goes into the window's language with
	// the rest of its words; a help text a binding fills is the binding's (a step row's own, already in the language)
	static void T_AScreenReadersWordsAreInTheWindowsLanguage()
	{
		Exception? failed = null;
		var t = new Thread(() => {
			try {
				ToolRunner.App.WindowWords.Use(new Dictionary<string, string> {
					["Restore"] = "Wiederherstellen", ["Puts it back"] = "Stellt es wieder her", ["Restore the run"] = "Den Lauf wiederherstellen", ["Double-click"] = "Doppelklick",
				});
				Equal("Den Lauf wiederherstellen. Stellt es wieder her", ToolRunner.App.Ask.Spoken("Restore the run", "Puts it back"), "a question box, its title and its text");
				var button = new System.Windows.Controls.Button { Content = "Restore" };
				System.Windows.Automation.AutomationProperties.SetName(button, "Restore the run");
				System.Windows.Automation.AutomationProperties.SetHelpText(button, "Puts it back");
				var bound = new System.Windows.Controls.Button { Content = "Restore", DataContext = new { Help = "Puts it back" } };
				System.Windows.Data.BindingOperations.SetBinding(bound, System.Windows.Automation.AutomationProperties.HelpTextProperty, new System.Windows.Data.Binding("Help"));
				var menu = new System.Windows.Controls.ContextMenu();
				var entry = new System.Windows.Controls.MenuItem { Header = "Restore", InputGestureText = "Double-click" };
				var key = new System.Windows.Controls.MenuItem { Header = "Restore", InputGestureText = "Ctrl+N" };
				menu.Items.Add(entry);
				menu.Items.Add(key);
				button.ContextMenu = menu;
				var panel = new System.Windows.Controls.StackPanel();
				panel.Children.Add(button);
				panel.Children.Add(bound);
				ToolRunner.App.WindowWords.Tree(panel);
				Check(entry.Header as string == "Wiederherstellen" && entry.InputGestureText == "Doppelklick", "a menu entry's words, and the words at its right");
				Equal("Ctrl+N", key.InputGestureText, "a key's name stays as Windows writes it");
				Equal("Wiederherstellen", button.Content as string, "its words");
				Equal("Den Lauf wiederherstellen", System.Windows.Automation.AutomationProperties.GetName(button), "its name for a screen reader");
				Equal("Stellt es wieder her", System.Windows.Automation.AutomationProperties.GetHelpText(button), "and the help text after it");
				Check(System.Windows.Data.BindingOperations.IsDataBound(bound, System.Windows.Automation.AutomationProperties.HelpTextProperty),
					"a help text a binding fills keeps its binding");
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
			throw new InvalidOperationException("the walk over a made-up window failed: " + failed.Message, failed);
		}
	}

	// a text with values in it is looked up by its form ("Use {0}'s old output?"), the values put in as they are
	static void T_ATextWithValuesIsLookedUpByItsForm()
	{
		var tool = "DynDOLOD";
		var at = 3;
		var of = 13;
		Check(ToolRunner.App.WindowWords.F($"Use {tool}'s old output?") == "Use DynDOLOD's old output?", "with no language in use it reads as written");
		try {
			ToolRunner.App.WindowWords.Use(new Dictionary<string, string> {
				["Use {0}'s old output?"] = "Alte Ausgabe von {0} verwenden?", ["step {0} of {1}"] = "Schritt {0} von {1}", ["broken {0}"] = "kaputt {0} {1}",
			});
			Check(ToolRunner.App.WindowWords.F($"Use {tool}'s old output?") == "Alte Ausgabe von DynDOLOD verwenden?", "the language's form of it, the value as it is");
			Check(ToolRunner.App.WindowWords.F($"step {at} of {of}") == "Schritt 3 von 13", "two values");
			Check(ToolRunner.App.WindowWords.F($"broken {tool}") == "broken DynDOLOD", "a translation whose places do not fit falls back to the English");
			Check(ToolRunner.App.WindowWords.F($"not in the file: {tool}") == "not in the file: DynDOLOD", "a text the language lacks stays English");
		} finally {
			ToolRunner.App.WindowWords.Use(new Dictionary<string, string>());
		}
	}

	// What a run asks of the player and what it is summed up with are in the window's language, line by line; what a step itself
	// said (why it stopped) stays as the log has it, and so do the log's own lines
	static void T_WhatARunAsksAndHowItEndedAreInTheWindowsLanguage()
	{
		foreach (var form in Asks.Forms) {
			var line = Reasons.Of(form, "SkyrimSE.exe (1), \"A\"");
			Check(Asks.FormOf(line) is { } f && f.Form == form && Reasons.Of(f.Form, [.. f.Values]) == line, "found again by its words: " + line);
		}
		Check(Asks.FormOf("the game CRASHED while it compiled the shaders.") == null, "the run's own words are no such line");
		var asked = Asks.Lines(Reasons.Of(Asks.LoadNewestOf, "Lydia"), null, "the game CRASHED.", Asks.QuitAndDone);
		Equal(asked, ToolRunner.App.WindowWords.Asked(asked), "with no language in use it reads as written");
		var j = new Journal {
			State = RunState.Failed, Started = DateTime.Now.AddMinutes(-65), Ended = DateTime.Now, SetupName = "One", BackupDir = @"D:\Backups\one",
			Steps = [new StepRecord { Key = "pgpatcher", Name = "PGPatcher", State = StepState.Done }, new StepRecord { Key = "dyndolod", Name = "DynDOLOD", State = StepState.Failed, Note = "Out of memory" },
				new StepRecord { Key = "pandora", Name = "Pandora", State = StepState.Pending }],
		};
		j.Built.Add("Output A");
		j.Retire.Add("Old mod");
		var english = RunSummary.Of(j).Lines();
		foreach (var language in ToolRunner.App.WindowWords.Shipped()) {
			try {
				ToolRunner.App.WindowWords.Use(ToolRunner.App.WindowWords.Read(ToolRunner.App.WindowWords.ShippedText(language)!, out _)!);
				var lines = ToolRunner.App.WindowWords.Asked(asked).Split('\n');
				Check(lines.Length == 3 && lines[0].Contains("Lydia", StringComparison.Ordinal) && lines[0] != asked.Split('\n')[0] && lines[1] == "the game CRASHED." && lines[2] != Asks.QuitAndDone,
					$"{language}: what the run asks: {string.Join(" | ", lines)}");
				var said = RunSummary.Of(j, ToolRunner.App.WindowWords.F, ToolRunner.App.MainViewModel.Took);
				Check(!english.Contains(said.Title) && said.Rows.Count == english.Count - 1, $"{language}: {said.Title}");
				foreach (var (row, was) in said.Rows.Zip(RunSummary.Of(j).Rows)) {
					// ("Note" is the same word in some of them)
					Check(row.Label != was.Label || was.Label == "Note", $"{language}: the row \"{was.Label}\" is still English");
					Check(was.Label is "Why" or "What to do" || row.Text != was.Text, $"{language}: \"{was.Text}\" is still English");
				}
				Equal("DynDOLOD: Out of memory", said.Rows[1].Text, language + ": the tool's own words");
				Equal(string.Join("\n", english), string.Join("\n", RunSummary.Of(j).Lines()), language + ": the log's lines stay as they are");
			} finally {
				ToolRunner.App.WindowWords.Use(new Dictionary<string, string>());
			}
		}
	}

	// what the check found, and why a start was refused, in the window's language: found again by the words of the language itself
	static void T_WhatTheCheckFindsIsInTheWindowsLanguage()
	{
		const string game = "the game is running (SkyrimSE.exe) - close it first", old = "its old output cannot be used: Out.esp needs A.esm, which is no longer in the load order - the game would not start with it. " +
			"Build it again (select the step and press \"Build it again\")";
		Equal(game, ToolRunner.App.WindowWords.Refusal(game), "in English it reads as the log has it");
		try {
			ToolRunner.App.WindowWords.Use(ToolRunner.App.WindowWords.Read(ToolRunner.App.WindowWords.ShippedText("Deutsch")!, out _)!, "Deutsch");
			const string spiel = "das Spiel läuft (SkyrimSE.exe) – schließe es zuerst";
			Equal(spiel, ToolRunner.App.WindowWords.Reason(game), "a finding");
			Equal("seine alte Ausgabe ist nicht brauchbar: Out.esp braucht A.esm, das nicht mehr in der Ladereihenfolge ist – das Spiel würde damit nicht starten. Baue sie neu (Schritt auswählen und „Neu erstellen“ drücken)",
				ToolRunner.App.WindowWords.Reason(old), "one with another in it");
			Equal("DynDOLOD: keine Ausgabe-Mod ist festgelegt; " + spiel, ToolRunner.App.WindowWords.Refusal("DynDOLOD: no output mod is set; " + game), "a refusal of two, one behind its step's name");
			// a value said twice, places with their folders behind them (one of those with a bracket too), several faults in one finding
			var plugins = PluginPlaces.Check(["Late.esp", "Occlusion.esp", "DynDOLOD.esp"]).Select(i => ToolRunner.App.WindowWords.Reason(i.Text)).ToList();
			Check(plugins.Contains("Occlusion.esp lädt vor DynDOLOD.esp, und laut der Hilfe von DynDOLOD gehört es direkt dahinter – verschiebe Occlusion.esp in der Plugin-Reihenfolge unter DynDOLOD.esp"), "a plugin's place: " + string.Join(" | ", plugins));
			Equal(@"auf einem Netzlaufwerk: Mods von Mod Organizer (Z:\Mods (x86)\mods); Ausgabeordner von xLODGen (Z:\LOD) – die Tools lesen und schreiben dort Tausende Dateien, langsam und mit Sperren, die das Netzwerk halten kann; ein lokales Laufwerk ist sicherer",
				ToolRunner.App.WindowWords.Reason(SystemChecks.TroubleFolders(new([("Mod Organizer's mods", @"Z:\Mods (x86)\mods"), ("xLODGen's output folder", @"Z:\LOD")], "", [], [], false, _ => true)).Single().Text), "places");
			Equal("2 eingeschaltete(s) Plugin(s) beschädigt, wie es ein Stromausfall oder ein abgebrochener Download mit einer Datei macht: A.esp ist eine leere Datei (in \"Mod A\"); B.esp endet mitten im Kopf (in \"Mod B\") – " +
				"das Spiel oder ein Tool kann daran stehen bleiben: Installiere diese Mods neu", ToolRunner.App.WindowWords.Reason("2 switched-on plugin(s) are damaged, as a power cut or a download that broke off leaves a file: " +
				"A.esp is a file with nothing in it (in \"Mod A\"); B.esp ends inside its header (in \"Mod B\") - the game or a tool can stop on them: install those mods again"), "several faults");
			Equal(null, TextForm.Of("A loads after B - move C above B", ["{0} loads after {1} - move {0} above {1}"]), "one value said two ways is another text");
			Equal("ein Fenster ist offen – TexGen.exe: \"TexGen\" - Weiter? [Yes / No] – beantworte es innerhalb von 60 Sekunden, sonst endet der Schritt hier; ein Fenster ist offen – x.exe: \"B\"",
				ToolRunner.App.WindowWords.Boxes("a box is open - TexGen.exe: \"TexGen\" - Weiter? [Yes / No] - answer it within 60 seconds, or the step stops here; a box is open - x.exe: \"B\""), "what stands open while a run goes");
			const string words = "The grass needs a mod from its author";
			Equal(words, ToolRunner.App.WindowWords.Reason(words), "a sentence of someone else's with \"needs\" and \"from\" in it is not taken for one about plugins");
			Equal("P.esp braucht O.esp aus Old", ToolRunner.App.WindowWords.Reason("P.esp needs O.esp from Old"), "one about plugins is");
			// why a run stopped: with what stands behind it, and inside the line a run ended with
			foreach (var (said, german) in new[] {
				("xLODGen closed before it finished (it ended with the code 5)", "xLODGen hat sich geschlossen, bevor es fertig war (es endete mit dem Code 5)"),
				("TexGen's window did not appear within 5 minutes - the last line of its log: Loading A - B.esp", "Fenster von TexGen erschien nicht innerhalb von 5 Minuten – die letzte Zeile seines Logs: Loading A - B.esp"),
				("PGPatcher sat idle for 2 minutes without finishing. Its window shows: OK", "PGPatcher hat 2 Minuten lang nichts getan und wurde nicht fertig. Sein Fenster zeigt: OK"),
				("PGPatcher sat idle for 2 minutes without finishing.", "PGPatcher hat 2 Minuten lang nichts getan und wurde nicht fertig."),
				("the game closed while it was saving - it crashed; its crash report: a.log", "das Spiel hat sich geschlossen (beim Speichern) – es ist abgestürzt; der Absturzbericht: a.log"),
				("the game closed while it was saving", "das Spiel hat sich geschlossen (beim Speichern)"),
				("Mod Organizer did not close within 3 min - DynDOLODx64.exe still runs under it; let it finish or close it, then start again",
					"Mod Organizer hat sich nicht innerhalb von 3 min geschlossen – DynDOLODx64.exe läuft noch darunter; lass es fertig werden oder schließe es und starte dann erneut") }) {
				Equal(german, ToolRunner.App.WindowWords.Reason(said), "a stop");
				Check(ToolRunner.App.MainViewModel.Ending(Verdicts.Stopped("xLODGen", null, said)).Contains(german, StringComparison.Ordinal), "and in the line it ended with: " + ToolRunner.App.MainViewModel.Ending(Verdicts.Stopped("xLODGen", null, said)));
			}
			Equal("das Spiel ist beim Kompilieren der Shader von Community Shaders ABGESTÜRZT (Start 1, 40 Shader bisher geschrieben) – sein Absturzbericht: C:\\crash.log – das letzte Fenster, das es zeigte: A - B",
				ToolRunner.App.WindowWords.Reason("the game CRASHED while it compiled the Community Shaders shaders (start 1, 40 shader(s) written so far) - its crash report: C:\\crash.log - the last box it showed: A - B"), "a crash while shaders compile");
			Equal("Windows konnte Mod Organizer nicht starten: \"D:\\MO2\\ModOrganizer.exe\" -p Test (Code 9: Das Programm oder sein Ordner ist nicht da)",
				ToolRunner.App.WindowWords.Reason(Mo2Control.NotStarted("\"D:\\MO2\\ModOrganizer.exe\" -p Test") + $" ({Mo2Control.StartCode(9)})"), "a program Windows does not start");
			Equal("etwas Unerwartetes ist schiefgegangen (X: y) – mehr steht im ausführlichen Log des Laufs", ToolRunner.App.WindowWords.Reason("something unexpected went wrong (X: y) - the run's detailed log has more"), "a fault of the program's");
			// what a tool's box says is quoted whole, however many dashes and sentences it has, and found at once
			var box = "The following files are damaged. - a.nif - b.nif" + string.Concat(Enumerable.Range(0, 200).Select(i => $" - meshes\\{i}.nif (not read). Next"));
			var sw = Stopwatch.StartNew();
			Equal("PGPatcher stellt eine Frage, die dieser Schritt nicht beantwortet: " + box, ToolRunner.App.WindowWords.Reason("PGPatcher asks a question this step does not answer: " + box), "a long box");
			Check(InTime(sw.Elapsed, TimeSpan.FromSeconds(5)), "and it took no time: " + sw.Elapsed);
			foreach (var own in new[] { @"Access to the path 'D:\a.txt' is denied.", "DynDOLOD's window said: Out of memory", "Open Shaders", "" }) {
				Equal(own, ToolRunner.App.WindowWords.Refusal(own), "words that are none of the program's stay");
			}
			var dry = new DryRunReport { SetupFile = "", Refusals = { ("dyndolod", "no output mod is set"), ("", game) }, Notes = { ("", "Mod Organizer is open - the run will close it") } };
			var lines = string.Join("\n", dry.Lines(_ => null, ToolRunner.App.WindowWords.F, ToolRunner.App.MainViewModel.Took));
			Check(lines.Contains("  - DynDOLOD: keine Ausgabe-Mod ist festgelegt\n", StringComparison.Ordinal) && lines.Contains("  - " + spiel + "\n", StringComparison.Ordinal) &&
				lines.Contains("  - Mod Organizer ist offen – der Lauf schließt ihn\n", StringComparison.Ordinal) && !lines.Contains("close it", StringComparison.Ordinal), "the dry run: " + lines);
		} finally {
			ToolRunner.App.WindowWords.Use(new Dictionary<string, string>());
		}
		Equal(game, ToolRunner.App.WindowWords.Reason(game), "and English again");
		// a folder a run may not empty is said in the language, however short its words are: every one that KeptFolder knows
		var kept = System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(Path.Combine(SourceDir(), "Steps", "StepBase.cs")), @"\), ""((?:the|Windows') [^""]+)""\)")
			.Select(m => m.Groups[1].Value).Append(StepKit.KeptFolder(Path.GetPathRoot(Environment.SystemDirectory)!)!).Distinct().ToList();
		Check(kept.Count > 8 && kept.Contains("the Downloads folder"), "found in the source: " + string.Join(", ", kept));
		foreach (var language in new[] { "Deutsch", "日本語" }) {
			try {
				ToolRunner.App.WindowWords.Use(ToolRunner.App.WindowWords.Read(ToolRunner.App.WindowWords.ShippedText(language)!, out _)!, language);
				foreach (var what in kept.Append("the folder the program xLODGen.exe is in")) {
					var said = ToolRunner.App.WindowWords.Reason($@"its output folder X:\LOD is (or holds) {what} - a run empties this folder into its backup: use a separate empty folder");
					Check(!said.Contains(what, StringComparison.Ordinal) && !said.Contains("folder", StringComparison.Ordinal), said);
				}
				var place = ToolRunner.App.WindowWords.Reason(SystemChecks.TroubleFolders(new([("the game's folder", @"C:\Program Files\Skyrim")], "", [@"C:\Program Files"], [], false, _ => false)).Single().Text);
				Check(!place.Contains("game", StringComparison.Ordinal), place);
			} finally {
				ToolRunner.App.WindowWords.Use(new Dictionary<string, string>());
			}
		}
		// ... and so is every step that stands where it should not, with its reason, and what a Mod Organizer that is not ready shows
		foreach (var language in ToolRunner.App.WindowWords.Shipped()) {
			try {
				ToolRunner.App.WindowWords.Use(ToolRunner.App.WindowWords.Read(ToolRunner.App.WindowWords.ShippedText(language)!, out _)!, language);
				foreach (var (before, after, why) in StepCatalog.MustPrecede) {
					var said = ToolRunner.App.WindowWords.Reason("out of the recommended order: " + StepCatalog.OrderWarnings([after, before]).Single());
					Check(said.Contains(ToolRunner.App.WindowWords.Word(why), StringComparison.Ordinal) && !said.Contains(why, StringComparison.Ordinal) && !said.Contains("recommended", StringComparison.Ordinal) &&
						!said.Contains(" runs after ", StringComparison.Ordinal) && said.Contains(StepCatalog.Name(before), StringComparison.Ordinal) && said.Contains(StepCatalog.Name(after), StringComparison.Ordinal), $"{language}: {said}");
				}
				var shows = ToolRunner.App.WindowWords.Reason("Mod Organizer was not ready after 5 minutes - it shows a box: Weiter - oder nicht?");
				Check(shows.EndsWith("Weiter - oder nicht?", StringComparison.Ordinal) && !shows.Contains("ready", StringComparison.Ordinal) && !shows.Contains("it shows", StringComparison.Ordinal), $"{language}: {shows}");
			} finally {
				ToolRunner.App.WindowWords.Use(new Dictionary<string, string>());
			}
		}
	}

	// how a run, a put-back or an undo ended is kept in English with the run and shown in the window's language (History, the line at
	// the end of a run, the notification): every form is found again by its words, whatever stands in it
	static void T_HowARunEndedIsSaidInTheWindowsLanguage()
	{
		Equal("finished: 1 step in less than a minute", Verdicts.Finished(1, TimeSpan.FromSeconds(5)), "one step");
		Equal("finished: 12 steps in 1 h 47 min", Verdicts.Finished(12, TimeSpan.FromMinutes(107)), "more of them");
		const string same = " - the profile is back as it was, with this run's finished outputs on";
		Equal("stopped at the start" + same, Verdicts.Stopped(null, null, null), "before any step");
		Equal("stopped at the start: no room" + same, Verdicts.Stopped(null, null, "no room"), "and why");
		Equal("stopped at TexGen" + same, Verdicts.Stopped("TexGen", "Synthesis", ""), "at a step, none of the reasons known");
		Equal("stopped at TexGen: a: b - c" + same, Verdicts.Stopped("TexGen", "Synthesis", "a: b - c"), "at a step, and why");
		Equal("stopped after Synthesis" + same, Verdicts.Stopped(null, "Synthesis", null), "between two");
		Equal("stopped after Synthesis: no room" + same, Verdicts.Stopped(null, "Synthesis", "no room"), "between two, and why");
		// a stand-in language that marks what it says: [the form|its values]
		static string Mark(FormattableString a_t) => "[" + a_t.Format + "|" + string.Join("|", a_t.GetArguments()) + "]";
		string In(string a_text) => Verdicts.In(Mark, t => $"<{t.TotalMinutes:0.#}>", a_text);
		foreach (var form in Verdicts.Forms) {
			var made = form.Contains("{0} steps", StringComparison.Ordinal) ? Reasons.Of(form, "3", "45 min") : Reasons.Of(form, "Some tool", "it said - \"no\" (5)\nand more");
			Check(TextForm.Of(made, Verdicts.Forms) is { } f && f.Form == form, "found again by its words: " + made);
			Check(In(made).StartsWith("[" + form + "|", StringComparison.Ordinal), "and said: " + In(made));
			foreach (var tail in Verdicts.Tails) {
				var longer = Reasons.Of(tail, made, "One, two");
				Check(In(longer).StartsWith("[" + tail + "|[" + form + "|", StringComparison.Ordinal), "with what stands behind it: " + In(longer));
			}
		}
		Equal("[" + Verdicts.Many + "|12|<107>]", In("finished: 12 steps in 1 h 47 min"), "its time as the window writes one");
		Equal("[" + Verdicts.One + "|<0.5>]", In("finished: 1 step in less than a minute"), "a short one");
		Equal("[" + Verdicts.Early + "|[" + Verdicts.StopPressed + "|]]", In("stopped before anything was changed: Stop was pressed"), "Stop in its words");
		Equal("[" + Verdicts.NotPutBack + "|[" + Reasons.RunsMo2Gone + "|D:/MO2/ModOrganizer.exe]]", In("could not put the profile back: " + Reasons.Of(Reasons.RunsMo2Gone, "D:/MO2/ModOrganizer.exe")),
			"a reason of the program's own behind it, in the same language");
		Equal("[" + Verdicts.SetupUnread + "|[" + Reasons.NoSetupFile + "|One.json]]", In("the setup does not read: " + Reasons.Of(Reasons.NoSetupFile, "One.json")), "and why a setup does not read");
		Equal("[" + Verdicts.Many + "|2|<5>] - a warning - of the save", In("finished: 2 steps in 5 min - a warning - of the save"), "what was found of the last save stays as it was found");
		Equal("a tool's own words", In("a tool's own words"), "what is made from no form stays");
		foreach (var language in ToolRunner.App.WindowWords.Shipped()) {
			try {
				ToolRunner.App.WindowWords.Use(ToolRunner.App.WindowWords.Read(ToolRunner.App.WindowWords.ShippedText(language)!, out _)!, language);
				foreach (var form in Verdicts.Forms.Concat(Verdicts.Tails)) {
					var made = Verdicts.Tails.Contains(form) ? Reasons.Of(form, Verdicts.AtStart, "ABC") : Reasons.Of(form, "7", "7");
					var said = Verdicts.In(ToolRunner.App.WindowWords.F, ToolRunner.App.MainViewModel.Took, made);
					Check(said != made && !System.Text.RegularExpressions.Regex.IsMatch(said, "finished|stopped|the profile|put back|once the|backup", System.Text.RegularExpressions.RegexOptions.CultureInvariant) || language == "Português (Brasil)" && said.Contains("backup", StringComparison.Ordinal) || language == "Italiano" && said.Contains("backup", StringComparison.Ordinal), $"{language}: {said}");
				}
			} finally {
				ToolRunner.App.WindowWords.Use(new Dictionary<string, string>());
			}
		}
	}

	// The box before a run, the dry run, a tool's last run and what an old output means: every line of them is in the window's language
	// (but for the names in it, and what the check found, which the log has word for word)
	static void T_ThePreviewAndTheLastRunsAreInTheWindowsLanguage()
	{
		foreach (var form in Reasons.Forms) {
			var made = Reasons.Of(form, "Some Patch.esp", "a \"b\" (c)", "One, two", "made by X");
			Check(TextForm.Of(made, Reasons.Forms) is { } f && f.Form == form && Reasons.Of(f.Form, [.. f.Values]) == made, "found again by its words: " + made);
			Equal(made, Reasons.In(Reasons.English, made), "and in English it reads as written");
		}
		Equal("the tool's own words", Reasons.In(_ => "?", "the tool's own words"), "what is made from no form stays");
		foreach (var form in Shares.Forms) {
			var made = Reasons.Of(form, "One", "a (b): c", "Two");
			Check(TextForm.Of(made, Shares.Forms) is { } f && f.Form == form, "what a setup starts or leaves out, found again by its words: " + made);
			Equal(made, Shares.In(Reasons.English, made), "and in English as the command line has it");
		}
		static string Marked(FormattableString a_t) => "[" + a_t.Format + "|" + string.Join("|", a_t.GetArguments()) + "]";
		Equal("[" + Shares.TakenOut + "|[" + Shares.Mo2Started + "|]; [" + Shares.ProgramStarted + "|TexGen|exe]]",
			Shares.In(Marked, Reasons.Of(Shares.TakenOut, Shares.Together([Shares.Mo2Started, Reasons.Of(Shares.ProgramStarted, "TexGen", "exe")]))), "each thing taken out in the same language");
		Equal("[" + Reasons.Damaged + "|plugins.txt|[" + Reasons.Zeros + "|]|" + @"D:\MO2\profiles\One\plugins.txt]",
			Reasons.In(Marked, Mo2Instance.DamagedText(@"D:\MO2\profiles\One\plugins.txt", Files.Damage(new byte[9])!)), "a damaged file, and how it looks, in the same language");
		// what the window shows behind "could not be read", "does not read" and "not moved" comes from these, word for word
		using (var there = new FakeMo2()) {
			Directory.CreateDirectory(there.Data);
			foreach (var (what, fails) in new (string, Action)[] {
				("no Mod Organizer named", () => Mo2Instance.Load("")), ("one that is gone", () => Mo2Instance.Load(Path.Combine(there.Root, "Gone", "ModOrganizer.exe"))),
				("an instance that is gone", () => Mo2Instance.Load(there.Exe, Path.Combine(there.Root, "Gone"))),
				("a profile that is gone", () => new Profile(Mo2Instance.Load(there.Exe, there.Instance), "Gone", () => false).ModOrder()),
				("no profile named", () => new Profile(Mo2Instance.Load(there.Exe, there.Instance), "", () => false).ModOrder()),
				("a file that is no setup", () => Setup.Parse("[]"u8.ToArray(), "One.json")), ("a setup with a null character", () => Setup.Parse("{\"name\":\"a\\u0000\"}"u8.ToArray(), "One.json")),
				("the data's own folder", () => DataFolder.MoveTo(there.Data, there.Data)), ("a folder inside the data", () => DataFolder.MoveTo(there.Data, Path.Combine(there.Data, "In it"))),
			}) {
				string? said = null;
				try {
					fails();
				} catch (Exception e) {
					said = e.Message;
				}
				Check(said != null && TextForm.Of(said, Reasons.Forms) != null, $"{what}: told in the window's language: {said}");
			}
		}
		Equal("[" + Shares.BeforeRun + "|evil.exe (Mod Organizer's entry): xLODGen]", Shares.In(Marked, Reasons.Of(Shares.BeforeRun, "evil.exe (Mod Organizer's entry): xLODGen")),
			"a command that reads like another line is told as the command it is");
		foreach (var form in Doings.Forms) {
			var made = Reasons.Of(form, form == Doings.Mo2Held ? Reasons.Of(Reasons.GameRuns, "SkyrimSE.exe") : "A tool", "12", "30");
			Check(TextForm.Of(made, Doings.Forms) is { } f && f.Form == form, "what a step does, found again by its words: " + made);
			Equal(made, Doings.In(Reasons.English, made), "and in English as the log has it");
		}
		Equal("[" + Doings.Mo2Held + "|[" + Reasons.GameRuns + "|SkyrimSE.exe]|30]", Doings.In(t => "[" + t.Format + "|" + string.Join("|", t.GetArguments()) + "]",
			Reasons.Of(Doings.Mo2Held, Reasons.Of(Reasons.GameRuns, "SkyrimSE.exe"), "30")), "with what holds Mod Organizer in the same language");
		Equal("[00:12] Creating atlas 3", Doings.In(_ => "?", "[00:12] Creating atlas 3"), "a line of the tool's own log stays as the tool wrote it");
		var preview = new RunPreview();
		preview.Steps.AddRange([new("texgen", "TexGen", "Output A", true), new("dyndolod", "DynDOLOD", "Output B", false), new("playsave", "Final save", null, false)]);
		preview.OffForTheRun.AddRange([("Output B", Reasons.Of(Reasons.MadeBy, "DynDOLOD")), ("Old", Reasons.Of(Reasons.ReplacedBy, "TexGen")), ("LOD", Reasons.LodOutput)]);
		preview.ReplacedForGood.Add("Old");
		preview.LeftOffWithThem.Add(("Patch", Reasons.Of(Reasons.NeedsFrom, "P.esp", "O.esp", "Old")));
		preview.LeftOutForNewGame.Add("Clean save");
		preview.StartsTheGame.Add("Final save");
		preview.CommandsBefore.Add("one.cmd");
		preview.CommandsAfter.Add("two.cmd");
		var at = new DateTime(2026, 5, 4, 3, 2, 0);
		IReadOnlyList<(string, string)> changes = [("One", Reasons.Of(Reasons.AddedOn, Reasons.NoSection)), ("Two", Reasons.Of(Reasons.MovedTo, "Grass", "Trees")), ("Three", Reasons.Unticked)];
		var look = new OldOutput.Look("grass", "Grass cache", "Output C", true, false, at, true, changes, ["Synthesis"], ["DynDOLOD"], null) {
			OffInRun = Reasons.Of(Reasons.NeedsOffIn, "P.esp", "O.esp", "Old", Reasons.Of(Reasons.ReplacedBy, "TexGen")),
		};
		preview.UsesOld.Add(look);
		OldOutput.Look[] looks = [look with { There = false }, look with { Made = null, ChangedSince = null }, look with { ByRun = false, ChangedSince = [] }, look with { MissingMaster = Reasons.Of(Reasons.NeedsGone, "P.esp", "O.esp") },
			look with { Damaged = "it is empty" }, .. StepCatalog.All.Where(s => OldOutput.MakesOutput(s.Key)).Select(s => look with { Step = s.Key })];
		var disk = new DiskForecast.Disk { Key = "D", Shown = @"D:\", Free = 50L << 30 };
		disk.Parts.AddRange([new("texgen", Reasons.Of(Reasons.NewWritten, "Output A", "TexGen"), 3L << 30, true), new("", Reasons.Packing, 1L << 30, false)]);
		var room = new DiskForecast();
		room.Disks.Add(disk);
		room.NotKnown.Add("Pandora");
		var ran = new LastRuns.Ran(at, "", "TexGen", StepState.Done, at, at.AddMinutes(9), "", "Output A");
		var bad = ran with { State = StepState.Failed, RunFolder = "2" };
		LastRuns.Section[] sections = [new("texgen", ran, ran, changes), new("texgen", ran, ran, []), new("texgen", ran, ran, null), new("texgen", bad, ran, []), new("texgen", bad, null, null), new("texgen", null, null, null),
			new("texgen", bad with { CutOff = true }, null, null), new("texgen", ran with { State = StepState.Stopped, Ended = null }, null, null), new("texgen", ran with { State = StepState.Running, Ended = null }, null, null),
			new("texgen", ran, ran, [], "Output Z"), new("texgen", ran, ran, []) { OutputGone = true }, new("texgen", ran, ran, []) { BuiltAgainBefore = ["Synthesis"] }];
		var refused = new DryRunReport { SetupFile = "", Preview = preview };
		refused.Refusals.AddRange([("", "the game is running"), ("", "another reason")]);
		refused.Notes.Add(("", "a note"));
		var one = new DryRunReport { SetupFile = "" };
		one.Refusals.Add(("", "the game is running"));
		List<string> Said(Func<FormattableString, string>? a_say, Func<TimeSpan, string>? a_span) => [
			.. new DryRunReport { SetupFile = "", Preview = preview }.Lines(k => k == "texgen" ? TimeSpan.FromMinutes(90) : null, a_say, a_span), .. preview.Lines(k => TimeSpan.FromSeconds(9), a_say, a_span),
			.. refused.Lines(_ => null, a_say, a_span), .. one.Lines(_ => null, a_say, a_span), .. room.Lines(a_say), .. looks.SelectMany(l => OldOutput.Warning(l, "Test", a_say)),
			.. sections.Select(s => LastRuns.Line(s, a_say, a_span)), .. sections.SelectMany(s => LastRuns.Detail(s, "Test", ["a line of its log"], a_say, a_span)),
			.. new[] { "shaders", "cleansave", "texgen" }.Select(k => OldOutput.WhyNot(k, new StepSettings([]), a_say)!)];
		var english = Said(null, null);
		Check(english.Count > 180 && english.All(l => !l.Contains("{0}", StringComparison.Ordinal)), "the lines of all of them: " + english.Count);
		// (a mod's name alone on its line, a reason the check gave, and a line of the log)
		string[] names = ["  - Old", "  3. Final save", "  - Grass cache: \"Output C\"", "  - the game is running", "  - another reason", "  - a note", "  a line of its log"];
		foreach (var language in ToolRunner.App.WindowWords.Shipped()) {
			try {
				ToolRunner.App.WindowWords.Use(ToolRunner.App.WindowWords.Read(ToolRunner.App.WindowWords.ShippedText(language)!, out _)!);
				var said = Said(ToolRunner.App.WindowWords.F, ToolRunner.App.MainViewModel.Took);
				Equal(english.Count, said.Count, language + ": as many lines");
				var still = english.Zip(said).Where(p => p.First == p.Second && p.First != "" && !names.Contains(p.First) && !p.First.Contains("What to do:", StringComparison.Ordinal)).Select(p => p.First).Distinct().ToList();
				Check(still.Count == 0, $"{language}: still English: {string.Join(" | ", still)}");
				Check(!said.Any(l => l.Contains("made by", StringComparison.Ordinal) || l.Contains("no section", StringComparison.Ordinal) || l.Contains("unticked", StringComparison.Ordinal)), language + ": the reasons too");
				Equal(string.Join("\n", english), string.Join("\n", Said(null, null)), language + ": the log and the command line stay as they are");
			} finally {
				ToolRunner.App.WindowWords.Use(new Dictionary<string, string>());
			}
		}
	}

	static void T_TimeBetweenTwoClockReadings()
	{
		// (two instants three hours apart, read as the PC's own clock shows them - in many places a daylight-saving change lies between)
		var from = new DateTime(2026, 3, 29, 0, 30, 0, DateTimeKind.Utc).ToLocalTime();
		var to = new DateTime(2026, 3, 29, 3, 30, 0, DateTimeKind.Utc).ToLocalTime();
		Check(Times.Between(from, to) == TimeSpan.FromHours(3), "three hours are three hours, whatever the clock did between them");
		Check(Times.WholeMinutes(TimeSpan.FromMinutes(59.6)) == 60 && Times.WholeMinutes(TimeSpan.FromMinutes(-5)) == 0, "whole minutes, never below nothing");
		Check(Times.HoursAndMinutes(TimeSpan.FromMinutes(59.6)) == "1 h 00 min", "59.6 minutes read 1 h 00 min: " + Times.HoursAndMinutes(TimeSpan.FromMinutes(59.6)));
		Check(Times.Took(TimeSpan.FromSeconds(8.2)) == "8 s" && Times.Took(TimeSpan.FromMinutes(17.5)) == "17.5 min", "a step's time: seconds while they are few");
		Check(Times.HoursAndMinutes(TimeSpan.FromMinutes(44.4)) == "44 min" && Times.HoursAndMinutes(TimeSpan.FromMinutes(125)) == "2 h 05 min", "minutes, and hours with minutes");
		Check(RunSummary.Span(TimeSpan.FromMinutes(119.6)) == "2 h 00 min", "the summary rounds the same way: " + RunSummary.Span(TimeSpan.FromMinutes(119.6)));
		Check(ToolRunner.App.MainViewModel.Short(TimeSpan.FromMinutes(59.6)) == "1h 00m", "the window's short form: " + ToolRunner.App.MainViewModel.Short(TimeSpan.FromMinutes(59.6)));
		Check(ToolRunner.App.MainViewModel.Short(TimeSpan.FromSeconds(-300)) == "0s", "a time below nothing shows as none");
		Check(ToolRunner.App.MainViewModel.Long(TimeSpan.FromMinutes(59.6)) == "1 h 00 min", "the window's long form");
		// the ring beside the verdict "less than a minute" said "1 min in all"
		foreach (var (seconds, says) in new[] { (0.0, "<1 min"), (19, "<1 min"), (59.9, "<1 min"), (60, "1 min"), (3576, "1 h 00 min") }) {
			Equal(says, ToolRunner.App.MainViewModel.Took(TimeSpan.FromSeconds(seconds)), $"what a run of {seconds} s took");
			Equal(says == "<1 min", RunSummary.Span(TimeSpan.FromSeconds(seconds)) == "less than a minute", "and its verdict says the same");
		}
	}

	static void T_NamesWindowsKeepsForDevices()
	{
		foreach (var name in new[] { "CON", "nul", "COM1", "LPT9", "NUL.txt", "con.json" }) {
			Check(Setup.IsDeviceName(name) && !Setup.PlainName(name), name + " is a device's name, no folder's");
		}
		foreach (var name in new[] { "Console", "COM10", "Nullable", "My setup", "DynDOLOD Output - My Profile" }) {
			Check(!Setup.IsDeviceName(name) && Setup.PlainName(name), name + " is a plain name");
		}
		Check(SetupFiles.BadName(Path.GetTempPath(), "AUX") is { } why && why.Contains("Windows keeps", StringComparison.Ordinal), "a setup cannot be called AUX");
	}

	static void T_AThemeColorIsHexDigitsOrAName()
	{
		foreach (var good in new[] { "#FFF", "#1F6FD1", "#660B1A2E", "#abcd", "Red", " transparent " }) {
			Check(ToolRunner.App.Theme.PlainColor(good), good + " is a color");
		}
		foreach (var bad in new[] { "", "#12", "#GGGGGG", "ContextColor file:///C:/x.icc 1,0,0", "sc#1,0,0", "#FF FF FF", "Red;Blue" }) {
			Check(!ToolRunner.App.Theme.PlainColor(bad), "\"" + bad + "\" is refused");
		}
	}

	// A theme's picture is kept no larger than it is ever shown: a large one is made small as it is read, a small one is taken
	// as it is, and its file is let go either way (a theme's folder must stay free to move or remove)
	static void T_AThemesPictureIsKeptSmall()
	{
		// (on a single-threaded apartment of its own, as the window reads a theme's picture and as every other test here that
		// makes WPF objects runs)
		Exception? failed = null;
		var t = new Thread(() => {
			try {
				ThemesPictureIsKeptSmall();
			} catch (Exception e) when (e is not OutOfMemoryException) {
				failed = e;
			}
		});
		t.SetApartmentState(ApartmentState.STA);
		t.Start();
		t.Join();
		if (failed != null) {
			throw new InvalidOperationException("a theme's picture: " + failed.Message, failed);
		}
	}

	static void ThemesPictureIsKeptSmall()
	{
		var dir = Path.Combine(Path.GetTempPath(), "Tool Runner tests", "icon " + Guid.NewGuid().ToString("N")[..8]);
		Directory.CreateDirectory(dir);
		try {
			string Picture(string a_name, int a_wide, int a_high)
			{
				var file = Path.Combine(dir, a_name);
				var made = System.Windows.Media.Imaging.BitmapSource.Create(a_wide, a_high, 96, 96, System.Windows.Media.PixelFormats.Bgra32, null, new byte[a_wide * a_high * 4], a_wide * 4);
				var png = new System.Windows.Media.Imaging.PngBitmapEncoder();
				png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(made));
				using var to = File.Create(file);
				png.Save(to);
				return file;
			}
			var wide = ToolRunner.App.Theme.IconFrom(Picture("wide.png", 1200, 600));
			Equal((256, 128), (wide.PixelWidth, wide.PixelHeight), "a wide picture is read at 256 across, its shape kept");
			var tall = ToolRunner.App.Theme.IconFrom(Picture("tall.png", 300, 900));
			Check(tall.PixelHeight == 256 && tall.PixelWidth is >= 85 and <= 86, $"a tall one at 256 high: {tall.PixelWidth} x {tall.PixelHeight}");
			var small = ToolRunner.App.Theme.IconFrom(Picture("small.png", 64, 64));
			Equal((64, 64), (small.PixelWidth, small.PixelHeight), "a small one is taken as it is");
			Check(wide.IsFrozen && tall.IsFrozen && small.IsFrozen, "each can be used from any thread");
			foreach (var f in Directory.GetFiles(dir)) {
				File.Delete(f);
			}
			Check(Directory.GetFiles(dir).Length == 0, "no picture file is held open after it was read");
		} finally {
			Directory.Delete(dir, true);
		}
	}

	// Until a language is picked the window speaks the one Windows does, where it is shipped; nothing is written down by that, and a pick - English too - counts
	static void T_TheFirstStartSpeaksWindowsLanguage()
	{
		foreach (var (windows, language) in new[] { ("de-DE", "Deutsch"), ("de-AT", "Deutsch"), ("fr-CA", "Français"), ("es-MX", "Español"), ("pt-BR", "Português (Brasil)"), ("pt-PT", "Português (Brasil)"), ("ja-JP", "日本語"),
			         ("zh-CN", "简体中文"), ("zh-SG", "简体中文"), ("zh-TW", "English"), ("zh-HK", "English"), ("uk-UA", "Українська"), ("en-GB", "English"), ("nl-NL", "English"), ("", "English") }) {
			Equal(language, ToolRunner.App.WindowWords.ShippedFor(System.Globalization.CultureInfo.GetCultureInfo(windows)), $"Windows in \"{windows}\"");
		}
		Check(ToolRunner.App.WindowWords.Shipped().All(l => ToolRunner.App.WindowWords.CultureOf(l) is { } c && ToolRunner.App.WindowWords.ShippedFor(System.Globalization.CultureInfo.GetCultureInfo(c)) == l), "every shipped language is found from Windows'");
		var picked = Path.Combine(ToolRunner.App.AppPaths.Data, "language.txt");
		var (was, speaks) = (File.Exists(picked) ? File.ReadAllBytes(picked) : null, ToolRunner.App.WindowWords.WindowsSpeaks);
		try {
			File.Delete(picked);
			ToolRunner.App.WindowWords.WindowsSpeaks = () => System.Globalization.CultureInfo.GetCultureInfo("de-DE");
			Equal("Deutsch", ToolRunner.App.WindowWords.Picked(), "none picked: Windows'");
			Check(!File.Exists(picked), "and that is written nowhere");
			Directory.CreateDirectory(Path.GetDirectoryName(picked)!);
			File.WriteAllText(picked, "English");
			Equal("English", ToolRunner.App.WindowWords.Picked(), "English picked on a German Windows stays English");
		} finally {
			ToolRunner.App.WindowWords.WindowsSpeaks = speaks;
			File.Delete(picked);
			if (was != null) {
				File.WriteAllBytes(picked, was);
			}
		}
	}

	static void T_SmallTextRulesOfTheWindow()
	{
		Check(ToolRunner.App.PanelWindow.Plain("HISTORY") == "History" && ToolRunner.App.PanelWindow.Plain("MO2 CHANGES") == "MO2 Changes", "a heading as a window title");
		Check(ToolRunner.App.SettingsPanel.TypedPath("  \"C:\\Tools\\x.exe\"  ") == "C:\\Tools\\x.exe", "a path pasted with Explorer's quotes loses them");
		Check(ToolRunner.App.SettingsPanel.TypedPath(" C:\\a b ") == "C:\\a b" && ToolRunner.App.SettingsPanel.TypedPath("\"") == "\"", "a path without them is only trimmed");
		Check(ToolRunner.App.Cli.Handles(["frobnicate"]) && !ToolRunner.App.Cli.Handles(["--snapshot"]) && !ToolRunner.App.Cli.Handles([]), "a word that is no command is the command line's to refuse, not the window's to open on");
	}

	// what the window shows only once it is used - the step editor's labels, the settings choices not picked, the command box's
	// entries - is in every shipped language as well, not only what a picture of the window showed
	static void T_EveryShippedLanguageHasTheSettingsTexts()
	{
		string[] more = [.. ToolFinder.WhereTexts, .. LodGuide.Words, .. StepCatalog.All.Select(s => s.About), StepCatalog.Info(AddOns.KeyPrefix + "x").About, StepCatalog.RunsAfter,
			.. StepCatalog.MustPrecede.Select(r => r.Why).Distinct(), "LOD output mods switched off before the first step (one per line)",
			"{0} (default {1})", "Show setup: {0}", "Settings of {0}", "Run only {0}", "Find in the settings: \"{0}\"", "Most recent save (any character)",
			"leave it to the player (unanswered, the step stops)", "every run", "never", "skip it during the run (it asks in a normal game)",
			"off", "on", "none", "set by the step", "Data folder (setups, runs, backups): {0}", ToolRunner.App.MainWindow.FooterText, "Data folder: {0}",
			"Advanced", "Shortcuts", "COMMAND LINE", "STEPS > {0}", "This step's command-line settings are on the Advanced page.", "Characters in this profile's saves: {0}", "{0} saves",
			"No saves yet in {0}", "Reading the saves of this profile ...", "The theme's font", "These settings change:", "Mod Page", "Help page", "the tool's Mod Page"];
		var must = ToolRunner.App.SettingsPanel.StepLabels.Concat(more).ToList();
		Check(must.Count >= 55, $"the texts looked for ({must.Count})");
		foreach (var name in ToolRunner.App.WindowWords.Shipped()) {
			var words = ToolRunner.App.WindowWords.Read(ToolRunner.App.WindowWords.ShippedText(name)!, out _)!;
			var missing = must.Where(m => !words.ContainsKey(m)).ToList();
			Check(missing.Count == 0, $"{name} lacks {missing.Count}: {string.Join(" | ", missing.Take(5))}");
		}
		// a text with a name put into it: the language's own form, and English when a translation's places do not fit
		try {
			ToolRunner.App.WindowWords.Use(new Dictionary<string, string> { ["Run only {0}"] = "Nur {0} ausführen" });
			Equal("Nur xLODGen ausführen", ToolRunner.App.WindowWords.Format("Run only {0}", "xLODGen"), "the language's own form");
			ToolRunner.App.WindowWords.Use(new Dictionary<string, string> { ["Run only {0}"] = "Nur {1} ausführen" });
			Equal("Run only xLODGen", ToolRunner.App.WindowWords.Format("Run only {0}", "xLODGen"), "a translation whose places do not fit: English");
		} finally {
			ToolRunner.App.WindowWords.Use(new Dictionary<string, string>());
		}
	}

	// "Make a language file" lists every text the program can show, also the ones no window holds at that moment
	static void T_ALanguageFileListsEveryText()
	{
		var name = "a test " + Guid.NewGuid().ToString("N")[..8];
		var mine = Path.Combine(ToolRunner.App.WindowWords.Folder, name + ".json");
		try {
			Exception? failed = null;
			var t = new Thread(() => {
				try {
					ToolRunner.App.WindowWords.WriteTemplate(new System.Windows.Controls.StackPanel(), name);
				} catch (Exception e) {
					failed = e;
				}
			});
			t.SetApartmentState(ApartmentState.STA);
			t.Start();
			t.Join();
			if (failed != null) {
				throw failed;
			}
			var made = ToolRunner.App.WindowWords.Read(File.ReadAllText(mine), out var problem) ?? [];
			Check(problem == "", "the file made reads: " + problem);
			var shipped = ToolRunner.App.WindowWords.Read(ToolRunner.App.WindowWords.ShippedText("Deutsch")!, out _)!;
			var lacking = shipped.Keys.Where(k => !made.ContainsKey(k)).ToList();
			Check(lacking.Count == 0, $"the file made lacks {lacking.Count} of the program's texts: {string.Join(" | ", lacking.Take(3))}");
			Check(made.Count > 0 && made.Values.All(v => v == ""), "every text waits for its translation");
			Equal("Run xLODGen", new ToolRunner.App.StepRow { Key = "xlodgen", Name = "xLODGen", About = "" }.TickName, "a step's tick, named for a screen reader");
		} finally {
			File.Delete(mine);
		}
	}

	// a language file: a value left empty stays English, a name is only a name, and a file that does not read is not replaced
	static void T_ALanguageFileCannotHarmTheWindow()
	{
		ToolRunner.App.WindowWords.Use(new Dictionary<string, string> { ["Start"] = "Starten", ["Empty"] = null!, ["Blank"] = "  " });
		ToolRunner.App.WindowWords.Use(new Dictionary<string, string>());
		Check(ToolRunner.App.WindowWords.GoodName("Deutsch") && ToolRunner.App.WindowWords.GoodName("My language"), "a name");
		foreach (var bad in new[] { @"..\outside", "a/b", @"C:\x", "..", ".", " " }) {
			Check(!ToolRunner.App.WindowWords.GoodName(bad), "no language's name: " + bad);
		}
		var name = "a test " + Guid.NewGuid().ToString("N")[..8];
		var mine = Path.Combine(ToolRunner.App.WindowWords.Folder, name + ".json");
		Directory.CreateDirectory(ToolRunner.App.WindowWords.Folder);
		File.WriteAllText(mine, "{ broken");
		try {
			Exception? failed = null;
			var t = new Thread(() => {
				try {
					Throws<InvalidDataException>(() => ToolRunner.App.WindowWords.WriteTemplate(new System.Windows.Controls.StackPanel(), name), "a file that does not read stops it");
				} catch (Exception e) {
					failed = e;
				}
			});
			t.SetApartmentState(ApartmentState.STA);
			t.Start();
			t.Join();
			if (failed != null) {
				throw failed;
			}
			Equal("{ broken", File.ReadAllText(mine), "a translator's file that does not read is left as it is");
		} finally {
			File.Delete(mine);
		}
	}

	// A screen reader switches a check box through UI Automation's toggle, which raises no Click: a setting switched that way left
	// Settings' Save greyed. Every switch the window acts on hears the change itself, however it was made
	static void T_AScreenReadersToggleIsAChange()
	{
		Exception? failed = null;
		var t = new Thread(() => {
			try {
				var box = new System.Windows.Controls.CheckBox { IsChecked = false };
				var (clicks, heard) = (0, 0);
				box.Click += (_, _) => ++clicks;
				ToolRunner.App.Switches.OnSwitch(box, () => ++heard);
				var toggle = (System.Windows.Automation.Provider.IToggleProvider)new System.Windows.Automation.Peers.CheckBoxAutomationPeer(box);
				toggle.Toggle();
				Check(box.IsChecked == true, "the toggle switched it on");
				Equal(0, clicks, "the toggle raised no Click (the cause)");
				Equal(1, heard, "the switch was heard");
				toggle.Toggle();
				Equal(2, heard, "and switched off again, heard again");
			} catch (Exception e) {
				failed = e;
			}
		});
		t.SetApartmentState(ApartmentState.STA);
		t.Start();
		t.Join();
		if (failed != null) {
			throw failed;
		}
		// no check box of the window acts on Click alone
		var src = Path.Combine(Path.GetDirectoryName(SourceDir())!, "Runner.App");
		var clickOnly = Directory.GetFiles(src, "*.cs").SelectMany(f => File.ReadLines(f).Select((l, i) => (f, i, l)))
			.Where(x => System.Text.RegularExpressions.Regex.IsMatch(x.l, @"\b(box|wrap|newVersions|mo2Notice)\.Click \+=")).Select(x => $"{Path.GetFileName(x.f)}:{x.i + 1}").ToList();
		Check(clickOnly.Count == 0, "a check box acting on Click alone: " + string.Join(", ", clickOnly));
	}

	// Korean lines break between its words only: its window words carry word joiners, which WPF's line breaking keeps together;
	// a text with places and one with an access key keep both, what is typed and heard goes without them, and other languages
	// are left as they are
	static void T_KoreanLinesBreakOnlyBetweenWords()
	{
		const string j = "⁠";
		try {
			ToolRunner.App.WindowWords.Use(new Dictionary<string, string> { ["Run only {0}"] = "{0}만 실행", ["_Check"] = "확인(_C)", ["Settings"] = "Einstellungen" });
			var run = ToolRunner.App.WindowWords.Format("Run only {0}", "xLODGen");
			Check(run.Contains(j), "the words of a Korean text are joined");
			Equal("xLODGen만 실행", ToolRunner.App.WindowWords.Plain(run), "its places are filled, and it reads the same without the joiners");
			Check(ToolRunner.App.WindowWords.Word("_Check").Contains("(_C)"), "an access key's mark stays before its letter");
			Equal("Einstellungen", ToolRunner.App.WindowWords.Word("Settings"), "another language is left as it is");
			Equal(1, ToolRunner.App.CommandBox.Match([ToolRunner.App.WindowWords.Word("_Check"), "Start"], s => s, "확인").Count, "the command box finds a Korean word as typed");
			Check(ToolRunner.App.WindowWords.KeepWordsWhole("TexGen은 -memory 인수도 받습니다").Contains(" -" + j + "memory ", StringComparison.Ordinal), "a tool's argument keeps its dash");
			// a label of the window handed in as the query (the off-screen pictures look up the AI section by its heading)
			var joined = ToolRunner.App.WindowWords.KeepWordsWhole("확인");
			Equal(1, ToolRunner.App.CommandBox.Match([ToolRunner.App.WindowWords.Word("_Check"), "Start"], s => s, joined).Count, "... and by a label with its joiners");
			var steps = new List<JsonObject> { new() { ["step"] = "xlodgen", ["settings"] = new JsonObject { ["note"] = "확인하세요" } } };
			Equal(1, ToolRunner.App.SettingsPanel.StepsWith(steps, joined, -1).Count, "the settings' search finds a step's Korean value by a joined query");
		} finally {
			ToolRunner.App.WindowWords.Use(new Dictionary<string, string>());
		}
		// WPF itself: a line just too narrow for both words takes the joined words one to a line, never part of the second on the first
		Exception? failed = null;
		var t = new Thread(() => {
			try {
				double Widest(string a_text, double a_room)
				{
					var f = new System.Windows.Media.FormattedText(a_text, System.Globalization.CultureInfo.GetCultureInfo("ko-KR"), System.Windows.FlowDirection.LeftToRight,
						new System.Windows.Media.Typeface("Segoe UI"), 14, System.Windows.Media.Brushes.Black, 1) { MaxTextWidth = a_room };
					return f.Width;
				}
				var first = Widest("실행합니다 확", 10000);
				var room = first + 1;
				var loose = Widest("실행합니다 확인하세요", room);
				var joined = Widest(ToolRunner.App.WindowWords.KeepWordsWhole("실행합니다 확인하세요"), room);
				Check(loose > joined + 1, $"without joiners the first line takes a letter of the next word ({loose:0.0} wide), with them it ends at the space ({joined:0.0})");
				// a time in Japanese: a line with room for the first letter of "hours" alone ends before the time
				room = Widest("問題のため1 時", 10000) + 1;
				loose = Widest("問題のため1 時間 27 分", room);
				joined = Widest(ToolRunner.App.MainViewModel.Kept("問題のため1 時間 27 分"), room);
				Check(loose > joined + 1, $"a time stays whole: {loose:0.0} wide without, {joined:0.0} with");
				// a step's name with a "+" at its end, in a row just too narrow for that
				var pandora = new ToolRunner.App.StepRow { Key = "pandora", Name = StepCatalog.Name("pandora"), About = "" };
				room = Widest("Pandora Behaviour Engine", 10000) + 1;
				loose = Widest(pandora.Name, room);
				joined = Widest(pandora.Shown, room);
				Check(loose > joined + 1, $"the plus goes down with its word: {loose:0.0} wide without, {joined:0.0} with");
			} catch (Exception e) {
				failed = e;
			}
		});
		t.SetApartmentState(ApartmentState.STA);
		t.Start();
		t.Join();
		if (failed != null) {
			throw failed;
		}
	}
}
