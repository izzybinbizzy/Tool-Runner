// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace ToolRunner;

// DevBench (Nexus 181326) - the game's remote control the in-game steps use when it is installed: load, save, console,
// Papyrus calls, the message boxes. Without it the in-game steps are guided (the player does them, the window waits).
// (every call and answer here is held to DevBench's own source, github.com/alandtse/devbench, as of its version 1.43)
public sealed class DevBench(string a_baseUrl = DevBench.UsualUrl, string? a_portFile = null)
{
	const string UsualUrl = "http://127.0.0.1:8920/api/tool/";

	// DevBench takes the next free port when its own is taken (or the port its config names), and writes the one it took here.
	// (this place, not the one beside its DLL: that one is inside Mod Organizer's folders)
	static readonly string PortFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "devbench", "se", "runtime.json");

	readonly string? _portFile = a_portFile ?? (a_baseUrl == UsualUrl ? PortFile : null);
	string _url = a_baseUrl;

	// where DevBench says it answers, when that is another place than the one asked last (null: it says nothing else)
	string? MovedTo()
	{
		try {
			return _portFile != null && File.Exists(_portFile) && (JsonNode.Parse(Files.ReadSharedText(_portFile), documentOptions: JsonRead.Plain) as JsonObject)?["port"] is JsonValue p &&
				p.TryGetValue<int>(out var port) && port is > 0 and < 65536 && $"http://127.0.0.1:{port}/api/tool/" is var url && url != _url ? url : null;
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException) {
			return null;
		}
	}

	// (never through a proxy: it is on this PC, and one named in the environment would be asked for "127.0.0.1" of its own)
	static readonly HttpClient Http = new(new SocketsHttpHandler { UseProxy = false });

	// An answer that does not come in time is a failed call (HttpRequestException, as a refused connection is), never .NET's own
	// "cancelled": a run reads that one as the player's Stop, and would say "stopped on request" of a game that hangs
	public JsonObject Call(string a_tool, object a_args, int a_timeoutSeconds = 15)
	{
		try {
			return Ask(a_tool, a_args, a_timeoutSeconds);
		} catch (OperationCanceledException e) {
			throw new HttpRequestException($"DevBench did not answer \"{a_tool}\" within {a_timeoutSeconds} second(s)", e);
		}
	}

	JsonObject Ask(string a_tool, object a_args, int a_timeoutSeconds)
	{
		using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(a_timeoutSeconds));
		// (with its length said, and in one piece: left to itself, .NET sends JSON in chunks of no known size, which not every
		// small server reads)
		using var asked = JsonContent.Create(a_args);
		asked.LoadIntoBufferAsync(cts.Token).GetAwaiter().GetResult();
		using var resp = Http.PostAsync(_url + a_tool, asked, cts.Token).GetAwaiter().GetResult();
		if (!resp.IsSuccessStatusCode) {
			// (its own words say what it refused; the number alone said nothing)
			throw new HttpRequestException($"DevBench refused \"{a_tool}\": {Refusal(resp.Content.ReadAsStringAsync(cts.Token).GetAwaiter().GetResult(), (int)resp.StatusCode)}", null, resp.StatusCode);
		}
		using var body = resp.Content.ReadAsStream(cts.Token);
		var node = JsonNode.Parse(body, documentOptions: JsonRead.Plain) as JsonObject ?? [];
		return node["result"] as JsonObject ?? node;
	}

	static string Refusal(string a_body, int a_status)
	{
		try {
			if ((JsonNode.Parse(a_body, documentOptions: JsonRead.Plain) as JsonObject)?["error"]?.ToString() is { Length: > 0 } said) {
				return said.Length > 400 ? said[..400] + " ..." : said;
			}
		} catch (JsonException) {
		}
		return $"error {a_status}";
	}

	// a refusal that stays one however often it is asked (a wrong name, nothing like it there), told from a game that is busy
	public static bool RefusedForGood(Exception a_e) =>
		a_e is HttpRequestException { StatusCode: System.Net.HttpStatusCode.BadRequest or System.Net.HttpStatusCode.NotFound };

	public bool Answers()
	{
		if (Healthy()) {
			return true;
		}
		if (MovedTo() is not { } other) {
			return false;
		}
		var before = _url;
		_url = other;
		if (Healthy()) {
			return true;
		}
		_url = before;
		return false;
	}

	bool Healthy()
	{
		try {
			return Call("inspect", new { kind = "health" }, 5)["frame"] != null;
		} catch (Exception e) when (e is HttpRequestException or JsonException) {
			return false;
		}
	}

	public long? Frame()
	{
		try {
			return Call("inspect", new { kind = "health" }, 5)["frame"]?.GetValue<long>();
		} catch (Exception e) when (NoAnswer(e)) {
			return null;
		}
	}

	// (timeoutMs: DevBench itself gives a script three seconds unless told otherwise, and a big load order's scripts run behind
	// for longer than that just after a save has loaded)
	public JsonNode? Papyrus(string a_script, string a_function, params object[] a_args) =>
		Returned(Call("papyrus", new { action = "call", script = a_script, function = a_function, args = Arguments(a_args), timeoutMs = 25000 }, 30), a_script, a_function);

	// a Papyrus member function called on one reference (its form id, e.g. "0x00000014" for the player)
	public JsonNode? PapyrusOn(string a_self, string a_script, string a_function, params object[] a_args) =>
		Returned(Call("papyrus", new { action = "call", script = a_script, function = a_function, args = Arguments(a_args), self = new { form = a_self }, timeoutMs = 35000 }, 40), a_script, a_function);

	// A number with a decimal point is written with one: .NET writes 70.0 as 70, DevBench reads that as a whole number, and the
	// game then takes the whole number's bits for a decimal one (next to nothing)
	static object[] Arguments(object[] a_args) =>
		[.. a_args.Select(a => a is double d ? JsonNode.Parse(d.ToString("0.0##############", InvariantCulture))! : a)];

	static JsonNode? Returned(JsonNode a_r, string a_script, string a_function)
	{
		if (a_r["called"] is not JsonValue c || !c.TryGetValue<bool>(out var called) || !called) {
			var text = a_r.ToJsonString();
			throw new StepFailedException($"the game did not run {a_script}.{a_function}: {text[..Math.Min(300, text.Length)]}");
		}
		return a_r["returned"];
	}

	// a returned reference's form id as "0xXXXXXXXX"
	public static string? FormKey(JsonNode? a_v)
	{
		var v = a_v is JsonObject o ? o["formId"] ?? o["formID"] : a_v;
		if (v is JsonValue jv && jv.TryGetValue<long>(out var n)) {
			return $"0x{n:X8}";
		}
		var s = v?.ToString().Trim();
		if (string.IsNullOrEmpty(s)) {
			return null;
		}
		// "0x...", a hex letter, or an 8-digit id padded with a leading zero are hex; any other plain number is decimal (an
		// 8-digit decimal with no leading zero stays decimal)
		var hex = s.StartsWith("0x", StringComparison.OrdinalIgnoreCase) || s.Any(char.IsAsciiLetter) || s.Length == 8 && s[0] == '0';
		var digits = s.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? s[2..] : s;
		return long.TryParse(digits, hex ? System.Globalization.NumberStyles.HexNumber : System.Globalization.NumberStyles.None, InvariantCulture, out var h)
			? $"0x{h:X8}" : null;
	}

	public void Console(string a_command) => Call("console", new { action = "exec", command = a_command });

	// a call that brought nothing: refused, not answered (a game that loads, or has gone), or an answer that is not what was asked for
	public static bool NoAnswer(Exception a_e) => a_e is HttpRequestException or TaskCanceledException or InvalidOperationException or FormatException or JsonException;

	// is DevBench in this profile (its DLL in a ticked mod)?
	public static bool InProfile(Profile a_profile) => a_profile.HasDll("devbench.dll");

	// a load box answered by its TEXT and the button's LABEL: a save with missing / inactive plugins first asks "search ...?" /
	// "Activate now?" -> No (activating a plugin in game can crash it), then "... continue loading?" -> Yes; a one-button notice
	// is acknowledged; anything else is not answered (null). a_words: the game's own text for those boxes and buttons, for a game
	// that is not in English
	public static (string? Answer, int Index) DecideBox(string a_body, IReadOnlyList<string> a_labels, int? a_buttonCount, GameWords? a_words = null)
	{
		var body = a_body.ToLowerInvariant();
		var low = a_labels.Select(l => l.Trim().ToLowerInvariant()).ToList();
		string want;
		if (body.Contains("activate now") || body.Contains("currently inactive") || (body.Contains("search") && (body.Contains("creations") || body.Contains("content"))) || a_words?.AsksNo(a_body) == true) {
			want = "no";
		} else if ((body.Contains("continue") && body.Contains("load")) || a_words?.AsksYes(a_body) == true) {
			want = "yes";
		} else if (a_labels.Count == 1 || (a_labels.Count == 0 && a_buttonCount == 1)) {
			return ("acknowledged", 0);
		} else {
			return (null, -1);
		}
		var i = low.IndexOf(want);
		if (i < 0 && a_words != null) {
			i = a_words.Button(want == "yes", a_labels);
		}
		if (i >= 0) {
			return ("answered " + want.ToUpperInvariant(), i);
		}
		return a_labels.Count == 0 ? ("answered " + want.ToUpperInvariant(), want == "yes" ? 0 : 1) : (null, -1);
	}

	// the words by which a button declines, puts off or leaves - the most telling first
	static readonly string[] Declines = ["cancel", "no", "close", "not now", "later", "skip", "back", "exit", "ignore", "dismiss", "decline", "never", "no thanks", "don't", "do not"];

	// Which button closes a box the run does not know (whatever the box is, it is closed at once).
	// The one that takes nothing on: the button the game itself marks as the box's cancel; else one whose words decline or
	// leave; else the game's own word for No (a game in another language); else its only button; else its last - where the
	// game's own boxes and Windows' put the way out (Yes / No, OK / Cancel, Abort / Retry / Ignore).
	// a_labels: the buttons' words (none given: a_buttonCount says how many there are).
	public static int CloseIndex(IReadOnlyList<string> a_labels, int a_cancelIndex, int? a_buttonCount, GameWords? a_words = null)
	{
		var count = a_labels.Count > 0 ? a_labels.Count : Math.Max(1, a_buttonCount ?? 1);
		if (a_cancelIndex >= 0 && a_cancelIndex < count) {
			return a_cancelIndex;
		}
		var low = a_labels.Select(l => l.Replace("&", "", StringComparison.Ordinal).Trim().TrimEnd('.', '!').ToLowerInvariant()).ToList();
		foreach (var word in Declines) {
			if (low.IndexOf(word) is >= 0 and var said) {
				return said;
			}
		}
		if (a_words != null && a_labels.Count > 0 && a_words.Button(false, a_labels) is >= 0 and var no) {
			return no;
		}
		var begins = low.FindIndex(l => l.StartsWith("no ", StringComparison.Ordinal) || l.StartsWith("no,", StringComparison.Ordinal) || l.StartsWith("not ", StringComparison.Ordinal) ||
			l.StartsWith("don't", StringComparison.Ordinal) || l.StartsWith("do not", StringComparison.Ordinal) || l.StartsWith("cancel", StringComparison.Ordinal));
		return begins >= 0 ? begins : count - 1;
	}
}
