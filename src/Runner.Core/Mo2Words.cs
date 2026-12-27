// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
namespace ToolRunner;

// What Mod Organizer says when a start of a second copy of itself (how every tool is asked for) goes wrong, in each language it
// comes in: read off its own translation files, 2.5.2. Known in English alone, the box of a Mod Organizer set to another language
// would stay open unanswered
public static class Mo2Words
{
	// the open one could not read a request, or the copy could not hand it over: the request is lost, and is made again
	static readonly string[] s_lost = [
		"secondary process", "failed to connect to running process", "failed to communicate with running process",
		"sekundärem Prozess", "mit laufendem Prozess zu kommunizieren", "zum laufenden Prozess zu verbinden",
		"del proceso secundario", "con el proceso en ejecución", "al proceso en ejecución",
		"depuis processus secondaire", "avec le processus en cours", "au processus en cours",
		"dal processo secondario", "con il processo in esecuzione",
		"派生プロセスからのデータ", "実行中のプロセスとのやりとり", "実行中のプロセスへの接続",
		"2차 객체(프로세스)", "실행중인 객체(프로세스)",
		"van secundair proces", "met lopend proces",
		"od dodatkowego procesu", "z aktywnym procesem",
		"de processo secundário", "com processo aberto", "ao processo aberto",
		"данные вторичного процесса", "с запущенным процессом", "к запущенному процессу",
		"ikincil işlemden", "çalışan işlemle", "çalışan işleme",
		"від вторинного процесу", "зі запущеним процесом", "до запущеного процесу",
		"次要进程中的数据", "正在运行中的进程",
		"次要程序的資料", "執行中的程序",
	];

	// a copy started with no request of its own while one is open: it says so and ends
	static readonly string[] s_already = [
		"already running", "Mod Organizer läuft bereits", "Ya se está ejecutando una instancia", "est déjà en cours d'utilisation", "E' già in esecuzione",
		"のインスタンスはすでに実行されています", "이미 실행중입니다", "is al actief", "jest już uruchomiona", "já está aberta", "уже запущен", "zaten çalışıyor", "вже запускається",
		"已有一个实例在运行", "環境正在執行中",
	];

	// Before it starts any program, Mod Organizer asks about Steam when the game's folder has Steam's file and Steam is closed
	// ("Launch Steam": start it, go on without, cancel), or runs as administrator ("restart as administrator, go on, cancel"). Its
	// name is the same in all languages but one. The second answer goes on in both
	public static bool AsksAboutSteam(string a_asked, IReadOnlyList<string> a_answers) =>
		a_answers.Count == 3 && (Steam(a_asked) || (Steam(a_answers[0]) && Steam(a_answers[1])));

	static bool Steam(string a_text) => a_text.Contains("Steam", StringComparison.OrdinalIgnoreCase) || a_text.Contains("스팀", StringComparison.Ordinal);

	// Mod Organizer takes every space out of what Windows says of a failed start (its uibase 2.5.2: trimWString, meant for the
	// ends alone), so its own window reads "Thisversionof%1isnotcompatible... (0xd8)". The number tells which message it is: put
	// in as Windows words it, the program's name in its place - and only where it is that very message, letter for letter
	// a_windowsSays: Windows' message for a number (the offline tests answer for it)
	public static string Readable(string a_said, string a_program, Func<int, string>? a_windowsSays = null) =>
		System.Text.RegularExpressions.Regex.Replace(a_said, @"(\S+) \(0x([0-9a-fA-F]{1,8})\)", m => {
			var message = (a_windowsSays ?? (n => new System.ComponentModel.Win32Exception(n).Message))(unchecked((int)Convert.ToUInt32(m.Groups[2].Value, 16)));
			return string.Concat(message.Where(c => !char.IsWhiteSpace(c))) == m.Groups[1].Value
				? $"{string.Join(' ', message.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).Replace("%1", a_program, StringComparison.Ordinal)} (0x{m.Groups[2].Value})"
				: m.Value;
		});

	public static bool RequestLost(string a_box) => s_lost.Any(w => a_box.Contains(w, StringComparison.OrdinalIgnoreCase));

	// A program that lies inside a mod is started by a second copy of Mod Organizer (its "launch" command), and that copy reads the
	// program's arguments with its own list of options before it hands them on (its source, 2.5.2: CommandLine::process, for every
	// command). Over one it takes for its own and cannot take (given twice, without the value it wants, with one it does not) it
	// ends without a word. Which one that is, null: none. The rules are those of the parser it is built with (Boost's
	// program_options: a long name may be cut short, a short one has its value joined on), held against that parser itself
	public static string? HelperGivesUpOver(string a_args)
	{
		var words = Words(a_args);
		// (the command is given: "launch")
		var given = new HashSet<string>(StringComparer.Ordinal) { "command" };
		static bool IsOption(string a_word) => a_word.Length > 1 && a_word[0] == '-';
		// ("--name=" and nothing after it is refused whatever the name)
		static bool Empty(string a_word) => a_word.StartsWith("--", StringComparison.Ordinal) && a_word.IndexOf('=', StringComparison.Ordinal) == a_word.Length - 1;
		for (var i = 0; i < words.Count && words[i] != "--"; ++i) {
			var word = words[i];
			if (!IsOption(word)) {
				continue;
			}
			string name;
			string? value = null;
			if (word.StartsWith("--", StringComparison.Ordinal)) {
				var at = word.IndexOf('=', StringComparison.Ordinal);
				var start = at < 0 ? word[2..] : word[2..at];
				// ("---p" is the short one with two dashes too many)
				var fits = start is "-p" ? ["profile"] : start is "-i" ? ["instance"] : start == "" ? [] : s_helperOptions.Where(o => o.StartsWith(start, StringComparison.Ordinal)).ToList();
				if (Empty(word)) {
					return word;
				}
				if (fits.Count == 0) {
					continue;
				}
				if (fits.Count > 1) {
					return word;
				}
				(name, value) = (fits[0], at < 0 ? null : word[(at + 1)..]);
			} else if (word[1] is 'p' or 'i') {
				(name, value) = (word[1] == 'p' ? "profile" : "instance", word.Length > 2 ? word[2..] : null);
			} else {
				continue;
			}
			if (name is "help" or "multiple" or "pick" or "logs") {
				if (value != null || !given.Add(name)) {
					return word;
				}
				continue;
			}
			if (value == null) {
				if (name == "instance") {
					// (its value may be left out: it takes the next word that is no option, and none is no second time)
					if (i + 1 >= words.Count || IsOption(words[i + 1])) {
						given.Add(name);
						continue;
					}
				} else if (i + 1 >= words.Count || words[i + 1] is "-p" or "-i" || Empty(words[i + 1])) {
					return word;
				}
				value = words[++i];
			}
			if (!given.Add(name) && name != "subargs") {
				return word;
			}
		}
		return null;
	}

	static readonly string[] s_helperOptions = ["help", "multiple", "pick", "logs", "instance", "profile", "command", "subargs"];

	// a command line's words as Windows' own rules part them: quotes hold a word together, backslashes count only before a quote
	static List<string> Words(string a_line)
	{
		var words = new List<string>();
		var word = new System.Text.StringBuilder();
		var (inWord, quoted) = (false, false);
		for (var i = 0; i < a_line.Length; ++i) {
			var slashes = 0;
			while (i < a_line.Length && a_line[i] == '\\') {
				++slashes;
				++i;
			}
			var quote = i < a_line.Length && a_line[i] == '"';
			if (slashes > 0) {
				word.Append('\\', quote ? slashes / 2 : slashes);
				inWord = true;
			}
			if (i >= a_line.Length) {
				break;
			}
			if (quote && slashes % 2 == 1) {
				word.Append('"');
			} else if (quote) {
				(quoted, inWord) = (!quoted, true);
			} else if (!quoted && (a_line[i] is ' ' or '\t')) {
				if (inWord) {
					words.Add(word.ToString());
					word.Clear();
					inWord = false;
				}
			} else {
				word.Append(a_line[i]);
				inWord = true;
			}
		}
		if (inWord) {
			words.Add(word.ToString());
		}
		return words;
	}

	public static bool AlreadyOpen(string a_box) => s_already.Any(w => a_box.Contains(w, StringComparison.OrdinalIgnoreCase));
}
