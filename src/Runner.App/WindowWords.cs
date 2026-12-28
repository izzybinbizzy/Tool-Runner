// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;

namespace ToolRunner.App;

// The window in other languages. A language is { "the English words": "their translation" }: the program ships some inside itself
// (Languages\<its name>.json in the source), and a file of the same shape in the data folder's Languages folder adds a language or
// corrects a shipped one, text by text. Whatever a language leaves out stays English, and text a binding fills (what a run is
// doing) is left alone. Settings makes such a file from what the window shows.
public static class WindowWords
{
	public const string English = "English";

	// The shipped languages stand in the program as one packed file (as plain text they would be a third of the program file). Its
	// list of names is read without unpacking anything, and a language is unpacked only when it is asked for
	const string ShippedPack = "Languages.zip";

	static System.IO.Compression.ZipArchive? Pack()
	{
		var s = typeof(WindowWords).Assembly.GetManifestResourceStream(ShippedPack);
		if (s == null) {
			return null;
		}
		try {
			return new System.IO.Compression.ZipArchive(s, System.IO.Compression.ZipArchiveMode.Read);
		} catch (InvalidDataException) {
			s.Dispose();
			return null;
		}
	}

	// the languages inside the program
	public static List<string> Shipped()
	{
		using var pack = Pack();
		return pack == null ? [] : [.. pack.Entries.Where(e => e.FullName.EndsWith(".json", StringComparison.OrdinalIgnoreCase)).Select(e => e.FullName[..^".json".Length]).Order(StringComparer.Ordinal)];
	}

	public static string? ShippedText(string a_name)
	{
		using var pack = Pack();
		if (pack?.GetEntry(a_name + ".json") is not { } entry) {
			return null;
		}
		using var r = new StreamReader(entry.Open());
		return r.ReadToEnd();
	}

	static Dictionary<string, string> s_words = new(StringComparer.Ordinal);
	// back from a translation to its English, so a file made with a language in use still has English keys
	static Dictionary<string, string> s_english = new(StringComparer.Ordinal);

	public static string Folder => Path.Combine(AppPaths.Data, "Languages");
	static string PickedFile => Path.Combine(AppPaths.Data, "language.txt");

	// the language Windows shows its words in (the tests name one: none of them goes by the PC it runs on)
	public static Func<System.Globalization.CultureInfo> WindowsSpeaks { get; set; } = () => CurrentUICulture;

	// The shipped language of a language of Windows', English where none is shipped. (Portuguese is shipped as Brazil writes it, and read in Portugal all the
	// same; Chinese is written with two sets of letters, and only the simplified ones are shipped)
	public static string ShippedFor(System.Globalization.CultureInfo a_windows)
	{
		for (var c = a_windows; c.Name != ""; c = c.Parent) {
			if (s_cultures.FirstOrDefault(p => p.Value.Equals(c.Name, StringComparison.OrdinalIgnoreCase)).Key is { } shipped) {
				return shipped;
			}
		}
		return a_windows.TwoLetterISOLanguageName == "pt" ? "Português (Brasil)" : English;
	}

	// The language picked in Settings; until one is, Windows' where it is shipped. That is not written down: a Windows set to another language takes the
	// window along. (The off-screen pictures are drawn in the language they are asked for, in English with none named)
	public static string Picked()
	{
		try {
			return File.Exists(PickedFile) ? File.ReadAllText(PickedFile).Trim() : App.Headless ? English : ShippedFor(WindowsSpeaks());
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			return English;
		}
	}

	public static List<string> Available()
	{
		var names = new List<string>(Shipped());
		try {
			if (Directory.Exists(Folder)) {
				names.AddRange(Directory.GetFiles(Folder, "*.json").Select(f => Path.GetFileNameWithoutExtension(f)!));
			}
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
		}
		return [English, .. names.Where(n => n != English).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase)];
	}

	public static void Pick(string a_name)
	{
		Directory.CreateDirectory(AppPaths.Data);
		Files.WriteAtomic(PickedFile, a_name);
	}

	// a text the code shows in a list (not one the window's walk reaches) in the language in use
	public static string Word(string a_english) => Word(a_english, Vortex.Spoken);

	// ... of the mod manager named
	public static string Word(string a_english, bool a_vortex)
	{
		var word = s_words.GetValueOrDefault(a_english, a_english);
		if (!a_vortex) {
			return word;
		}
		var said = OnVortex.GetValueOrDefault(a_english) ?? (Vortex.SaysElse(a_english) ? Vortex.Words(a_english) : null);
		var shown = said != null ? s_words.GetValueOrDefault(said, said) : Vortex.Words(Bent(word));
		if (shown != word) {
			s_own[shown] = word;
		}
		return shown;
	}

	// the name as Polish and Turkish bend it, the longer form first (the other name bends another way), and inside a German word
	static readonly (string Mo2, string Vortex)[] s_bent = [
		("Mod-Organizer-", "Vortex-"),
		("Mod Organizerowi", "Vortexowi"), ("Mod Organizerem", "Vortexem"), ("Mod Organizerze", "Vortexie"), ("Mod Organizera", "Vortexa"),
		("Mod Organizer'daki", "Vortex'teki"), ("Mod Organizer'dan", "Vortex'ten"), ("Mod Organizer'da", "Vortex'te"), ("Mod Organizer'ını", "Vortex'ini"),
		("Mod Organizer'ın", "Vortex'in"), ("Mod Organizer'ı", "Vortex'i"), ("Mod Organizer'a", "Vortex'e"), ("MO2'deki", "Vortex'teki"), ("MO2'nin", "Vortex'in"), ("MO2'yi", "Vortex'i"),
	];

	static string Bent(string a_word) => s_bent.Aggregate(a_word, (w, b) => w.Replace(b.Mo2, b.Vortex, StringComparison.Ordinal));

	// What is not true of Vortex with its name alone put in: a run needs it open and never closes it, it has no list of programs with
	// that name, and a tool found on the PC goes into this program's own
	public static readonly IReadOnlyDictionary<string, string> OnVortex = new Dictionary<string, string>(StringComparer.Ordinal) {
		["Each output goes back to what it was before this run, and the mod and plugin lists too. Mod Organizer closes for it. Mods ticked, unticked or installed since stay as they are; a change of order goes back with the lists. This run's outputs stay in its backup."] =
			"Each output goes back to what it was before this run, and the mod and plugin lists too. Vortex stays open and deploys them. Mods ticked, unticked or installed since stay as they are. This run's outputs stay in its backup.",
		["{0} opens through Mod Organizer (an open Mod Organizer stays open when it can; otherwise it closes first). Set it up the way every run should use it, save, and close it - the settings are then kept with this setup. To change them later, do this again."] =
			"{0} opens on the mods as Vortex deploys them now. Set it up the way every run should use it, save, and close it - the settings are then kept with this setup. To change them later, do this again.",
		["{0} opens through Mod Organizer, and Mod Organizer is closed first - never while that is open. Close it and set the tool up again, or wait here: {1} opens by itself once it has ended, and the waiting can be stopped at any time."] =
			"{0} opens on the mods as Vortex deploys them, never while that is open. Close it and try again, or wait here: {1} opens by itself once it has ended, and the waiting can be stopped at any time.",
		["{0} opens through Mod Organizer, and Mod Organizer is closed first - never while that is open. Close it and try again, or wait here: {1} opens by itself once it has ended, and the waiting can be stopped at any time."] =
			"{0} opens on the mods as Vortex deploys them, never while that is open. Close it and try again, or wait here: {1} opens by itself once it has ended, and the waiting can be stopped at any time.",
		["Opens {0} through Mod Organizer (an open Mod Organizer stays open when it can)"] =
			"Opens {0} on the mods as Vortex deploys them now",
		["The grass cache NGIO and DynDOLOD read: made by FasterNGIO in seconds, or by NGIO in the game, as its Mod Organizer button does."] =
			"The grass cache NGIO and DynDOLOD read: made by FasterNGIO in seconds, or by NGIO in the game.",
		["MO2 Executables entry"] = "Tool on Vortex's dashboard",
		["MOD ORGANIZER"] = "VORTEX",
		["MO2 CHANGES"] = "VORTEX CHANGES",
		["Game launcher (MO2 Executables entry)"] = "Game launcher (tool on Vortex's dashboard)",
		["MO2 instance"] = "Vortex's data folder",
		["MO2 instance folder"] = "Vortex's data folder",
		["Browse for MO2 instance folder"] = "Browse for Vortex's data folder",
		["Add the {0} found tool(s) to Mod Organizer's list"] =
			"Add the {0} found tool(s) to this program's list",
		["Added to Mod Organizer's list: {0}."] = "Added to this program's list: {0}.",
		["{0}: in Mod Organizer's list"] = "{0}: in this program's list",
		["On this PC, but not in Mod Organizer's list: {0}. A setup has a step only for a tool in that list. Go back and press Find the tools to add them."] =
			"On this PC, but not in this program's list: {0}. A setup has a step only for a tool in that list. Go back and press Find the tools to add them.",
		["Mod Organizer's list holds none of the tools, so this setup would have nothing to run. Go back and press Find the tools: it says where to get each one."] =
			"This program's list holds none of the tools, so this setup would have nothing to run. Go back and press Find the tools: it says where to get each one.",
		["Says which tools Mod Organizer's list holds, which are on this PC but not listed, and where to get the rest"] =
			"Says which tools are on Vortex's dashboard or in this program's list, which are on this PC but in neither, and where to get the rest",
	};

	// the texts shown with the setup's own mod manager in them, by what is shown: another setup's window reads them as they were
	static readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> s_own = new(StringComparer.Ordinal);

	// the mod manager a window speaks of where it is not the setup's: New setup's is the one picked in it
	static readonly DependencyProperty s_ofVortex = DependencyProperty.RegisterAttached("OfVortex", typeof(bool?), typeof(WindowWords));

	// (a box opened from such a window speaks of the same)
	public static bool OfVortex(DependencyObject a_root)
	{
		for (var w = a_root as Window ?? Window.GetWindow(a_root); w != null; w = w.Owner) {
			if (w.GetValue(s_ofVortex) is bool its) {
				return its;
			}
		}
		return Vortex.Spoken;
	}

	public static void SpeakIn(Window a_w, string a_program)
	{
		a_w.SetValue(s_ofVortex, Vortex.Is(a_program));
		Tree(a_w);
	}

	// the setup in use is of this mod manager: every open window's texts say so
	public static void Speak(string a_mo2Exe)
	{
		if (Vortex.Spoken == Vortex.Is(a_mo2Exe)) {
			return;
		}
		Vortex.Spoken = !Vortex.Spoken;
		if (Application.Current is { } app) {
			foreach (var w in app.Windows.OfType<Window>()) {
				Tree(w);
			}
		}
	}

	// a text with names put into it ("Run only {0}"): the language's own form of it, the names as they are; a translation whose
	// places do not fit falls back to the English form
	public static string Format(string a_english, params object?[] a_args) => Filled(a_english, Vortex.Spoken, a_args);

	static string Filled(string a_english, bool a_vortex, object?[] a_args)
	{
		try {
			return string.Format(System.Globalization.CultureInfo.CurrentCulture, Word(a_english, a_vortex), a_args);
		} catch (FormatException) {
			return string.Format(System.Globalization.CultureInfo.CurrentCulture, a_english, a_args);
		}
	}

	// a text with values put into it, as the code writes it ($"Use {name}'s old output?"): the language's own form of it - its key
	// in a language file is the text with {0}, {1} ... where the values stand - with the values as they are
	public static string F(FormattableString a_text) => F(a_text, Vortex.Spoken);

	public static string F(FormattableString a_text, bool a_vortex) => Filled(a_text.Format, a_vortex, a_text.GetArguments());

	// what a run asks of the player or tells them while it waits: each line in the language in use (one that is no such line is one of
	// the engine's sentences, or stays as the log has it)
	public static string Asked(string a_text) => !Translated ? Vortex.Own(a_text) :
		string.Join("\n", a_text.Split('\n').Select(l => Asks.FormOf(l) is { } f ? Format(f.Form, [.. f.Values]) : Reason(l)));

	// what a row of the step list says of itself: a row is made from a template, which the walk over a window does not reach
	public static string RowLeftOut => Word("left out: a new game has no save to keep clean");
	public static string RowUsesOld => Word("not run: its old output is used");
	public static string RowUsualTip => Word("its usual time");

	// The engine's sentences are keys of the language like any other text, and one that comes as plain text is found again by them. The key that
	// holds the most words of it is the one it was made from; one that is little more than its places fits everything and is no sentence, but for
	// one with its value behind a colon ("it shows a box: {0}"), which the words in front of it tell
	static (string Form, string[] Values)? KeyOf(string a_text) => s_words.ContainsKey(a_text) ? (a_text, []) :
		// (one told of Vortex comes here in Vortex's words: found by them, and given as the key it was made from)
		Vortex.Spoken && s_told.Value.Told.TryGetValue(a_text, out var key) ? (key, []) :
		Fits(a_text, s_forms.Value) ?? (Vortex.Spoken && Fits(a_text, s_told.Value.Forms) is { } f ? (s_told.Value.Told[f.Form], f.Values) : null);

	static (string Form, string[] Values)? Fits(string a_text, (string Key, string Longest)[] a_forms) =>
		TextForm.Of(a_text, [.. a_forms.Where(f => a_text.Contains(f.Longest, StringComparison.Ordinal)).Select(f => f.Key)]);

	// (each with the longest piece between its places: a text without that piece is not looked at closer)
	static Lazy<(string Key, string Longest)[]> s_forms = new([]);
	static Lazy<(Dictionary<string, string> Told, (string Key, string Longest)[] Forms)> s_told = new((new(StringComparer.Ordinal), []));

	static (Dictionary<string, string> Told, (string Key, string Longest)[] Forms) Told(IEnumerable<string> a_keys)
	{
		var told = new Dictionary<string, string>(StringComparer.Ordinal);
		foreach (var key in a_keys) {
			if (Vortex.Words(key) is var said && said != key) {
				told.TryAdd(said, key);
			}
		}
		return (told, Sentences(told.Keys));
	}

	static (string Key, string Longest)[] Sentences(IEnumerable<string> a_keys) => [.. a_keys.Where(k => k.Contains("{0}", StringComparison.Ordinal))
		.Select(k => (Key: k, Pieces: System.Text.RegularExpressions.Regex.Split(k, "{[0-9]}"))).Select(k => (k.Key, Longest: k.Pieces.MaxBy(p => p.Length)!, Words: k.Pieces.Sum(p => p.Count(char.IsLetter))))
		.Where(k => k.Words >= (k.Key.EndsWith(": {0}", StringComparison.Ordinal) ? 8 : 12)).OrderByDescending(k => k.Words).Select(k => (k.Key, k.Longest))];

	// a reason the engine gives (Reasons.cs), in the language in use; one of another kind - what Windows or a file said - as it stands
	public static string Reason(string a_text) => Engine(a_text, t => Reasons.In(F, t));

	// a line the engine keeps in English, through the table that knows it (a_in); one the table has no form for is told of the
	// player's mod manager all the same
	public static string Engine(string a_text, Func<string, string> a_in) => !Translated && !Vortex.Spoken ? a_text : a_in(a_text) is var said && said != a_text ? said : Vortex.Own(a_text);

	// the boxes the run's watch names (BoxWatch), one behind the other with "; " between them: a box's words can hold a "; " too
	public static string Boxes(string a_text) => string.Join("; ", System.Text.RegularExpressions.Regex.Split(a_text, "; (?=a box is open - |Faster Archives asks )").Select(Reason));

	// Why a start was refused: one finding, or several with "; " between them, each behind its step's name. (A finding can hold a "; " of its own:
	// the longest piece that is a sentence of the engine's is taken first)
	public static string Refusal(string a_text)
	{
		if (!Translated) {
			return Vortex.Own(a_text);
		}
		var (parts, said) = (a_text.Split("; "), new List<string>());
		for (var i = 0; i < parts.Length;) {
			var n = parts.Length - i;
			var (piece, words) = Piece(string.Join("; ", parts, i, n));
			while (n > 1 && words == null) {
				(piece, words) = Piece(string.Join("; ", parts, i, --n));
			}
			said.Add(words ?? piece);
			i += n;
		}
		return string.Join("; ", said);

		static (string Text, string? Words) Piece(string a_piece)
		{
			var step = StepCatalog.DefaultOrder.Select(StepCatalog.Name).FirstOrDefault(n => a_piece.StartsWith(n + ": ", StringComparison.Ordinal)) is { } name ? name + ": " : "";
			var words = Reason(a_piece[step.Length..]);
			return (a_piece, words == a_piece[step.Length..] ? null : step + words);
		}
	}

	// a line about what a setup starts, or what a shared or imported one leaves out (Shares.cs)
	public static string Share(string a_text) => Engine(a_text, t => Shares.In(F, t));

	// a language other than English is in use
	public static bool Translated => s_words.Count > 0;

	// Korean is written with spaces between its words and broken only there, but WPF breaks a line between any two Hangul letters
	// ("실행/합니다"): a word joiner, which has no width, between the letters of a word that touch a Hangul letter keeps each word whole
	// on its line. A word longer than its line still breaks (the window's texts wrap with TextWrapping.Wrap)
	public const char Joiner = '⁠';

	static bool Hangul(char a_c) => a_c is >= '가' and <= '힣' or >= 'ᄀ' and <= 'ᇿ' or >= '㄰' and <= '㆏';

	// ('_' marks an access key: the letter after it must follow it at once)
	static bool Joined(char a_left, char a_right) =>
		(Hangul(a_left) || Hangul(a_right)) && !char.IsWhiteSpace(a_left) && !char.IsWhiteSpace(a_right) && a_left != '_' && a_left != Joiner && a_right != Joiner;

	public static string KeepWordsWhole(string a_text)
	{
		if (!a_text.Any(Hangul)) {
			return a_text;
		}
		var b = new System.Text.StringBuilder(a_text.Length * 2);
		for (var i = 0; i < a_text.Length; ++i) {
			// (and a tool's argument, "-memory", is no "-" at the end of one line and a word on the next)
			if (i > 0 && (Joined(a_text[i - 1], a_text[i]) || a_text[i - 1] == '-' && char.IsAsciiLetter(a_text[i]) && (i == 1 || char.IsWhiteSpace(a_text[i - 2])))) {
				b.Append(Joiner);
			}
			b.Append(a_text[i]);
		}
		return b.ToString();
	}

	// a text as a player types it or a screen reader says it: without the joiners
	public static string Plain(string a_text) => a_text.Contains(Joiner) ? a_text.Replace(Joiner.ToString(), "", StringComparison.Ordinal) : a_text;

	// whose days and months each shipped language writes
	static readonly Dictionary<string, string> s_cultures = new(StringComparer.OrdinalIgnoreCase) {
		["Deutsch"] = "de", ["Español"] = "es", ["Français"] = "fr", ["Italiano"] = "it", ["Polski"] = "pl", ["Português (Brasil)"] = "pt-BR", ["Türkçe"] = "tr",
		["Русский"] = "ru", ["Українська"] = "uk", ["日本語"] = "ja", ["简体中文"] = "zh-Hans", ["한국어"] = "ko",
	};

	public static string? CultureOf(string a_language) => s_cultures.GetValueOrDefault(a_language);

	// a_language: whose words these are; one a player added is taken to be the language Windows itself is in
	public static void Use(IReadOnlyDictionary<string, string> a_words, string a_language = "")
	{
		try {
			Times.Reader = a_words.Count == 0 ? InvariantCulture : CultureOf(a_language) is { } c ? GetCultureInfo(c) : CurrentCulture;
		} catch (System.Globalization.CultureNotFoundException) {
			// (a system without that language's dates - a bare Wine prefix, say: its words are used all the same)
			Times.Reader = CurrentCulture;
		}
		s_words = a_words.Where(p => !string.IsNullOrWhiteSpace(p.Value)).ToDictionary(p => p.Key, p => KeepWordsWhole(p.Value), StringComparer.Ordinal);
		var keys = s_words.Keys;
		s_forms = new(() => Sentences(keys));
		s_told = new(() => Told(keys));
		Reasons.Learned = s_words.Count == 0 ? null : KeyOf;
		s_english = new(StringComparer.Ordinal);
		foreach (var (english, word) in s_words) {
			s_english.TryAdd(word, english);
			// (a screen reader's name holds the words without their joiners)
			s_english.TryAdd(Plain(word), english);
		}
	}

	// the words of a language file; null, with why, when it does not read
	// (a language file a player wrote may hold comments and a last comma; made once - JsonWrite says why)
	static readonly JsonSerializerOptions ReadOptions = new() { AllowTrailingCommas = true, ReadCommentHandling = JsonCommentHandling.Skip };

	public static Dictionary<string, string>? Read(string a_text, out string a_problem)
	{
		a_problem = "";
		try {
			return JsonSerializer.Deserialize<Dictionary<string, string>>(a_text, ReadOptions) ?? [];
		} catch (JsonException e) {
			a_problem = e.Message;
			return null;
		}
	}

	// at the start, before the window is drawn; returns what went wrong with the picked file ("" = nothing): the window stays in English then
	public static string LoadPicked()
	{
		var name = Picked();
		if (name == English) {
			return "";
		}
		// a name only: this file is read at every start, and what it names must stay in the languages folder
		if (!GoodName(name)) {
			return $"the language {name} is no language's name: the window stays in English";
		}
		var file = Path.Combine(Folder, name + ".json");
		// the shipped words first, then the player's own file over them, text by text
		var words = new Dictionary<string, string>(StringComparer.Ordinal);
		var shipped = Shipped().FirstOrDefault(s => s.Equals(name, StringComparison.OrdinalIgnoreCase)) is { } sn ? ShippedText(sn) : null;
		if (shipped != null && Read(shipped, out _) is { } inside) {
			foreach (var (k, v) in inside) {
				words[k] = v;
			}
		}
		try {
			if (File.Exists(file)) {
				if (Read(Files.ReadSharedText(file), out var problem) is not { } own) {
					if (shipped == null) {
						return $"the language file {name} does not read ({problem}): the window stays in English";
					}
					Use(words, name);
					return $"the added language file {name} does not read ({problem}): the window uses the shipped {name}";
				}
				foreach (var (k, v) in own.Where(p => !string.IsNullOrWhiteSpace(p.Value))) {
					words[k] = v;
				}
			} else if (shipped == null) {
				return $"the language {name} was not found: the window stays in English";
			}
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			if (shipped == null) {
				return $"the language file {name} could not be read ({e.Message}): the window stays in English";
			}
			Use(words, name);
			return $"the language file {name} could not be read ({e.Message}): the window uses the shipped {name}";
		}
		Use(words, name);
		return "";
	}

	public static bool GoodName(string a_name) => a_name.Trim().Length > 0 && a_name == Path.GetFileName(a_name) && a_name is not ("." or "..");

	public static void OnEveryWindow() =>
		EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent, new RoutedEventHandler((a_s, _) => Tree((Window)a_s)));

	// every piece of text under a_root that no binding fills: each one seen is given to a_seen, and put in the language when one is in use
	// (a_vortex: the mod manager its window speaks of)
	static void Walk(DependencyObject a_root, Action<string>? a_seen, bool a_vortex)
	{
		// written only where a translation differs: a value set here would end a theme's resource, a style's value or a text's inlines
		void Do(string a_text, Action<string> a_set)
		{
			var text = s_own.GetValueOrDefault(a_text, a_text);
			var english = s_english.GetValueOrDefault(text, text);
			a_seen?.Invoke(english);
			if (Word(english, a_vortex) is var word && word != a_text) {
				a_set(word);
			}
		}
		bool Free(DependencyProperty a_p) => !BindingOperations.IsDataBound(a_root, a_p);
		switch (a_root) {
			case TextBlock t when Free(TextBlock.TextProperty) && !MadeOfRuns(t) && !string.IsNullOrWhiteSpace(t.Text):
				Do(t.Text, w => t.Text = w);
				break;
			case ContentControl c when Free(ContentControl.ContentProperty) && c.Content is string s && !string.IsNullOrWhiteSpace(s):
				Do(s, w => c.Content = w);
				break;
			case HeaderedItemsControl h when Free(HeaderedItemsControl.HeaderProperty) && h.Header is string hs && !string.IsNullOrWhiteSpace(hs):
				Do(hs, w => h.Header = w);
				break;
		}
		// the words a menu entry shows at its right instead of a key ("Double-click"): a key's name ("Ctrl+N") stays as Windows
		// writes it, and is in no language file
		if (a_root is MenuItem item && Free(MenuItem.InputGestureTextProperty) && !string.IsNullOrWhiteSpace(item.InputGestureText)) {
			Do(item.InputGestureText, w => item.InputGestureText = w);
		}
		// a window's own title (its title bar and the taskbar's list of windows)
		if (a_root is Window win && Free(Window.TitleProperty) && !string.IsNullOrWhiteSpace(win.Title)) {
			Do(win.Title, w => win.Title = w);
		}
		if (a_root is FrameworkElement fe) {
			if (Free(FrameworkElement.ToolTipProperty) && fe.ToolTip is string tip && !string.IsNullOrWhiteSpace(tip)) {
				Do(tip, w => fe.ToolTip = w);
			}
			if (Free(AutomationProperties.NameProperty) && AutomationProperties.GetName(fe) is { Length: > 0 } name) {
				Do(name, w => AutomationProperties.SetName(fe, Plain(w)));
			}
			// what a screen reader says after the name (the Restore button's, a theme card's): left out, it would stay English in
			// every language
			if (Free(AutomationProperties.HelpTextProperty) && AutomationProperties.GetHelpText(fe) is { Length: > 0 } help) {
				Do(help, w => AutomationProperties.SetHelpText(fe, Plain(w)));
			}
			// a context menu is no logical child of what it opens on
			if (fe.ContextMenu is { } menu) {
				Walk(menu, a_seen, a_vortex);
			}
		}
		foreach (var child in LogicalTreeHelper.GetChildren(a_root).OfType<DependencyObject>().ToList()) {
			Walk(child, a_seen, a_vortex);
		}
	}

	// A text put together from several runs, or from a run a binding fills (the status bar's lights: a colored dot and the words
	// beside it). Its Text reads as the runs' texts in a row; set, it would throw the runs away - and the light would then stand at
	// the words of the moment for good
	static bool MadeOfRuns(TextBlock a_t)
	{
		var runs = LogicalTreeHelper.GetChildren(a_t).OfType<System.Windows.Documents.Inline>().ToList();
		return runs.Count > 1 || runs.Any(r => r is System.Windows.Documents.Run run && BindingOperations.IsDataBound(run, System.Windows.Documents.Run.TextProperty));
	}

	public static void Tree(DependencyObject a_root)
	{
		if (OfVortex(a_root) is var vortex && (vortex || s_words.Count > 0 || !s_own.IsEmpty)) {
			Walk(a_root, null, vortex);
		}
	}

	public static List<string> Seen(DependencyObject a_root)
	{
		var seen = new HashSet<string>(StringComparer.Ordinal);
		Walk(a_root, s => seen.Add(s), OfVortex(a_root));
		return [.. seen.Order(StringComparer.Ordinal)];
	}

	// a language file with every text of the program: new words added with no translation, what a file already holds kept
	public static string WriteTemplate(DependencyObject a_root, string a_name = "My language")
	{
		Directory.CreateDirectory(Folder);
		var file = Path.Combine(Folder, a_name + ".json");
		var words = new SortedDictionary<string, string>(StringComparer.Ordinal);
		if (File.Exists(file)) {
			// a translator's work is never replaced by an empty file
			var had = Read(Files.ReadSharedText(file), out var problem) ?? throw new InvalidDataException($"{file} does not read ({problem}): fix it or move it first, so nothing in it is lost");
			foreach (var (k, v) in had) {
				words[k] = v ?? "";
			}
		}
		foreach (var s in Seen(a_root)) {
			words.TryAdd(s, "");
		}
		// the other windows open now (Settings, where this is asked for, is one of them)
		if (Application.Current is { } app && app.Dispatcher.CheckAccess()) {
			foreach (var open in app.Windows.OfType<Window>().Where(o => !ReferenceEquals(o, a_root))) {
				foreach (var s in Seen(open)) {
					words.TryAdd(s, "");
				}
			}
		}
		// what the code puts together (a line a binding fills, a box that is not open) is in no window's walk: every shipped
		// language lists those texts, so one of them names them all
		if (Shipped().FirstOrDefault() is { } any && ShippedText(any) is { } text && Read(text, out _) is { } listed) {
			foreach (var k in listed.Keys) {
				words.TryAdd(k, "");
			}
		}
		// two English texts with one translation read back as one: the language in use still has both
		foreach (var k in s_words.Keys) {
			words.TryAdd(k, "");
		}
		Files.WriteAtomic(file, JsonSerializer.Serialize(words, JsonWrite.IndentedLetters));
		return file;
	}
}
