// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace ToolRunner.App;

// "Tool Runner.exe" mcp: the program as an MCP server (the Model Context Protocol, JSON-RPC 2.0, one message a line on the
// standard input and output), so a player's AI assistant can check a setup, dry-run it,
// start a run, follow it and stop it - in the player's own words, with no command typed. Each tool is one of the program's own
// commands with --json, started as a program of its own: the assistant gets exactly what a script gets, and nothing here does
// a command's work again. A setup answers only when the player allowed it (Settings > Advanced, the setup's "aiControl"); a run
// is started and left to go on its own (it takes minutes to hours) - "status" follows it, "stop" ends it. A failure while a
// command is carried out is the answer's error text, never the end of this server.
public static class Mcp
{
	public const string Setting = Setup.AiSetting;
	// the versions of the protocol this server speaks, the newest first (all it uses - tools and their text answers - is the
	// same in each). An app that asks for another one is answered with the newest, and decides
	public static readonly IReadOnlyList<string> Protocols = ["2025-11-25", "2025-06-18", "2025-03-26", "2024-11-05"];

	sealed record Tool(string Name, string About, string Command, bool NeedsSetup, bool Steps = false, bool Starts = false, bool Changes = false);

	static readonly Tool[] Tools = [
		new("list_setups", "The setups of this Tool Runner, and whether each allows an AI assistant.", "", false),
		new("check", "The checks a run starts with, for one setup: what would stop it, and what to do about it.", "check", true),
		new("dry_run", "Everything a run of the setup would meet and do, with nothing started and nothing written.", "dryrun", true, Steps: true),
		new("preview", "What a run of the setup would do, step by step, and how long it usually takes.", "preview", true, Steps: true),
		new("start_run", "Starts a run of the setup and returns at once; the run goes on by itself. Follow it with status.", "run", true, Steps: true, Starts: true, Changes: true),
		new("retry", "Starts the setup's last run again from the step that did not finish, and returns at once.", "retry", true, Starts: true, Changes: true),
		new("status", "What is going right now - the run of any setup, its step - and how the last run ended.", "status", false),
		new("stop", "Asks the running run to stop; everything it changed is put back.", "stop", false, Changes: true),
		new("changes", "What changed in Mod Organizer, newest first.", "changes", true),
		new("catalog", "Every refusal and failure of the program: its code, what it means and what to do.", "catalog", false),
	];

	public static int Serve()
	{
		var utf8 = new System.Text.UTF8Encoding(false);
		using var input = new StreamReader(Console.OpenStandardInput(), utf8);
		using var output = new StreamWriter(Console.OpenStandardOutput(), utf8) { AutoFlush = true, NewLine = "\n" };
		return Serve(input, output, AppPaths.Setups, Execute);
	}

	// the requests of one app, a line each, until it closes its end
	public static int Serve(TextReader a_in, TextWriter a_out, string a_setups, Func<string[], bool, (string Output, int Exit)> a_run)
	{
		try {
			string? line;
			while ((line = a_in.ReadLine()) != null) {
				if (line.Trim().Length > 0 && Reply(line, a_setups, a_run) is { } reply) {
					a_out.WriteLine(reply.ToJsonString());
				}
			}
		} catch (IOException) {
			// the app at the other end has gone: so does this server
		}
		return 0;
	}

	// One line taken and answered (null: nothing in it wants an answer). A line may hold several messages at once, as a list
	// (version 2025-03-26 of the protocol): their answers go back as one list
	public static JsonNode? Reply(string a_line, string a_setups, Func<string[], bool, (string Output, int Exit)> a_run)
	{
		JsonNode? read;
		try {
			// (a name given twice in one object is refused here, as JSON that does not read: found later, while a member is looked
			// for, it is another kind of error)
			read = JsonNode.Parse(a_line, documentOptions: JsonRead.Plain);
		} catch (JsonException e) {
			return Error(null, -32700, "the message does not read as JSON: " + e.Message);
		}
		static JsonObject NoRequest() => Error(null, -32600, "a message is one JSON object");
		if (read is JsonArray { Count: > 0 } several) {
			var answers = several.Select(m => m is JsonObject one ? Answer(one, a_setups, a_run) : NoRequest()).OfType<JsonNode>().ToArray();
			return answers.Length > 0 ? new JsonArray(answers) : null;
		}
		return read is JsonObject msg ? Answer(msg, a_setups, a_run) : NoRequest();
	}

	// One message answered (null: a notice, which gets no answer). a_run carries out a command and gives its output and exit
	// code - the program itself in a real session, a stand-in in the tests
	public static JsonObject? Answer(JsonObject a_msg, string a_setups, Func<string[], bool, (string Output, int Exit)> a_run)
	{
		var id = a_msg["id"]?.DeepClone();
		if (id == null) {
			return null;
		}
		// a member of the wrong kind (a method or a name that is no text) is answered with the request's own id
		try {
			return Request(id, a_msg, a_setups, a_run);
		} catch (Exception e) when (e is InvalidOperationException or FormatException) {
			return Error(id, -32602, "the request's parameters are not of the kind this server reads: " + e.Message);
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or ArgumentException or System.ComponentModel.Win32Exception) {
			// (a setups folder or a run's record Windows will not let be read this moment: said, and the next request is taken)
			return Error(id, -32603, "Tool Runner could not look that up: " + e.Message);
		}
	}

	static JsonObject Request(JsonNode a_id, JsonObject a_msg, string a_setups, Func<string[], bool, (string Output, int Exit)> a_run)
	{
		var id = a_id;
		if (a_msg["method"]?.GetValue<string>() is not { } method) {
			return Error(id, -32600, "the message names no method");
		}
		switch (method) {
			case "initialize":
				return Result(id, new JsonObject {
					["protocolVersion"] = a_msg["params"]?["protocolVersion"]?.GetValue<string>() is { } asked && Protocols.Contains(asked) ? asked : Protocols[0],
					["capabilities"] = new JsonObject { ["tools"] = new JsonObject() },
					["serverInfo"] = new JsonObject { ["name"] = "tool-runner", ["version"] = typeof(Mcp).Assembly.GetName().Version?.ToString(2) ?? "" },
					["instructions"] = "Tool Runner runs a Skyrim player's patchers (DynDOLOD, PGPatcher, Synthesis and the rest) in order through Mod Organizer. " +
						"Check a setup before a run; a run takes minutes to hours and changes the player's mod list, so start one only when the player asked for it.",
				});
			case "ping":
				return Result(id, new JsonObject());
			case "tools/list":
				return Result(id, new JsonObject { ["tools"] = new JsonArray([.. Tools.Select(Describe)]) });
			case "tools/call":
				var name = a_msg["params"]?["name"]?.GetValue<string>() ?? "";
				var args = a_msg["params"]?["arguments"] as JsonObject ?? [];
				if (Tools.FirstOrDefault(t => t.Name == name) is not { } tool) {
					return Error(id, -32602, $"no tool \"{name}\"");
				}
				var (text, failed) = Call(tool, args, a_setups, a_run);
				return Result(id, new JsonObject { ["content"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = text }), ["isError"] = failed });
			default:
				return Error(id, -32601, $"no method \"{method}\"");
		}
	}

	static JsonObject Describe(Tool a_tool)
	{
		var props = new JsonObject();
		var required = new JsonArray();
		if (a_tool.NeedsSetup) {
			props["setup"] = new JsonObject { ["type"] = "string", ["description"] = "The setup's name, as list_setups gives it." };
			required.Add("setup");
		}
		if (a_tool.Steps) {
			foreach (var (k, what) in new[] { ("only", "only this step"), ("from", "from this step on"), ("until", "up to this step") }) {
				props[k] = new JsonObject { ["type"] = "string", ["description"] = $"Optional: {what} (a step's name or key, as preview shows them)." };
			}
		}
		return new JsonObject { ["name"] = a_tool.Name, ["description"] = a_tool.About,
			["inputSchema"] = new JsonObject { ["type"] = "object", ["properties"] = props, ["required"] = required },
			// (what an app asks the player about before it calls one: a look goes through, a run or a stop is asked for)
			["annotations"] = new JsonObject { ["readOnlyHint"] = !a_tool.Changes, ["destructiveHint"] = a_tool.Changes, ["openWorldHint"] = false } };
	}

	// the setups, by name: a setup is a JSON file of the Setups folder
	public static List<(string Name, bool Allowed)> Setups(string a_setups)
	{
		if (!Directory.Exists(a_setups)) {
			return [];
		}
		// (the program's own files beside the setups are no setups)
		return [.. Directory.EnumerateFiles(a_setups, "*.json").Where(f => !Setup.IsStore(f)).Order(StringComparer.OrdinalIgnoreCase)
			.Select(f => (Path.GetFileNameWithoutExtension(f), Allowed(f)))];
	}

	// (a setup that cannot be read allows nothing; one is read as the program reads it, comments and a trailing comma included)
	static bool Allowed(string a_file)
	{
		try {
			return Setup.RootOf(Files.ReadSharedText(a_file)) is { } o && Setup.Bool(o, Setting) == true;
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException) {
			return false;
		}
	}

	static (string Text, bool Failed) Call(Tool a_tool, JsonObject a_args, string a_setups, Func<string[], bool, (string Output, int Exit)> a_run)
	{
		if (a_tool.Name == "list_setups") {
			var all = Setups(a_setups);
			return (all.Count == 0 ? "No setups yet: the player makes one in Tool Runner's window." :
				string.Join("\n", all.Select(s => s.Name + (s.Allowed ? "" : " (not allowed for an AI assistant: Settings > Advanced in Tool Runner)"))), false);
		}
		var cmd = new List<string> { a_tool.Command };
		var file = "";
		var name = "";
		if (a_tool.NeedsSetup) {
			name = a_args["setup"]?.GetValue<string>() ?? "";
			file = Path.Combine(a_setups, name + ".json");
			if (name.Length == 0 || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || Setup.IsStore(file) || !File.Exists(file)) {
				return ($"There is no setup \"{name}\" - list_setups names them.", true);
			}
			if (!Allowed(file)) {
				return ($"The player has not allowed an AI assistant to use the setup \"{name}\". It is allowed in Tool Runner: Settings > Advanced > AI ASSISTANT.", true);
			}
			cmd.AddRange(["--setup", file]);
		} else if (!Setups(a_setups).Any(s => s.Allowed)) {
			// (status, stop and the catalog name no setup: they answer once the player allowed an assistant on any one)
			return ("The player has not allowed an AI assistant on any setup. It is allowed in Tool Runner: Settings > Advanced > AI ASSISTANT.", true);
		} else if (a_tool.Command == "stop") {
			// a stop reaches only a run of a setup the player allowed (a run started by hand of another setup is theirs), and only
			// THAT run: the command names its folder, so a run that started in its place since is never stopped
			if (RunningSetup(a_setups) is not { } running) {
				return ("No run is going.", false);
			}
			if (!Allowed(running.File)) {
				return ($"The run going now is of the setup \"{running.Name}\", which the player has not allowed an AI assistant to use. It is allowed in Tool Runner: Settings > Advanced > AI ASSISTANT.", true);
			}
			cmd.AddRange(["--run", running.Folder]);
		}
		if (a_tool.Steps) {
			List<string>? keys = null;
			foreach (var k in new[] { "only", "from", "until" }) {
				if (a_args[k]?.GetValue<string>() is { Length: > 0 } v) {
					// (only a step of that setup goes on to the command line: anything else is answered here, in words)
					keys ??= StepKeys(file);
					// (by its key or by the name the window shows, as the command line takes it; the key goes on)
					var key = keys.FirstOrDefault(x => x.Equals(v, StringComparison.OrdinalIgnoreCase)) ?? keys.FirstOrDefault(x => StepCatalog.Name(x).Equals(v, StringComparison.OrdinalIgnoreCase));
					if (key == null) {
						return ($"The setup \"{name}\" has no step \"{v}\" - its steps: {string.Join(", ", keys)}.", true);
					}
					cmd.AddRange(["--" + k, key]);
				}
			}
		}
		// (stop says its outcome in words; every other command can give its JSON)
		if (a_tool.Command is not ("stop" or "")) {
			cmd.Add("--json");
		}
		string text;
		int exit;
		try {
			(text, exit) = a_run([.. cmd], a_tool.Starts);
		} catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception or IOException or UnauthorizedAccessException) {
			return ("Tool Runner could not carry it out: " + e.Message, true);
		}
		if (a_tool.Starts) {
			return (exit == 0 ? (text.Length > 0 ? text : "The run has started. status follows it; stop ends it.") : text, exit != 0);
		}
		// an exit code that is the command's answer, never a failure: refused / not ready (1), a run going (5)
		return (text, exit is not (0 or 1 or 5));
	}

	// the step keys a setup names, as the program reads it (none when it does not read)
	static List<string> StepKeys(string a_file)
	{
		try {
			return Setup.RootOf(Files.ReadSharedText(a_file)) is { } o ? [.. Setup.FromJson(o).Steps.Select(s => s.Key)] : [];
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException) {
			return [];
		}
	}

	// the run going now (its record says so and its program still runs), by its setup's name and file and its own folder; null: none
	static (string Name, string File, string Folder)? RunningSetup(string a_setups)
	{
		var data = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(a_setups)) ?? a_setups;
		return RunStatus.Take(data).Run is { } run ? (run.SetupName, run.SetupFile, run.Folder) : null;
	}

	// How long a started run's checks may take before the answer says they are still going. Under a minute with the ten seconds the
	// wait after a late start has at least: the usual client gives a request up after 60 seconds, and an assistant that heard nothing
	// would start the run once more
	public static readonly TimeSpan StartAnswerWait = TimeSpan.FromSeconds(45);

	static (string Output, int Exit) StartAnswer(int a_pid, DateTime a_since, TimeSpan a_wait)
	{
		Process? started = null;
		try {
			started = Process.GetProcessById(a_pid);
		} catch (Exception e) when (e is ArgumentException or InvalidOperationException) {
			// (gone already: the refusal file, or its record, still says)
		}
		using (started) {
			var until = Environment.TickCount64 + (long)a_wait.TotalMilliseconds;
			// (asked twice a second: a record is parsed again only when its file changed)
			var runs = new JournalCache(AppPaths.Runs);
			while (true) {
				if (runs.Read().FirstOrDefault(j => j.Live && j.OwnerAlive) is { } run && run.Pid == a_pid) {
					return ("", 0);
				}
				var ended = true;
				try {
					ended = started == null || started.WaitForExit(500);
				} catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) {
					// (not to be looked at: taken as ended, and the files say how)
				}
				if (ended) {
					// that very start's own answer first (a refusal of retry writes no shared refusal), then the shared one
					if (Engine.StartResult(a_pid, a_since) is { } own) {
						return own.Exit == 0 ? ("The run started and has ended already - status says how it went.", 0) : ("The run did not start: " + own.Why, own.Exit);
					}
					return Engine.LastRefusal(a_since) is { } why ? ("The run did not start: " + why, 1)
						: ("The run started and has ended already - status says how it went.", 0);
				}
				if (Environment.TickCount64 >= until) {
					return ("The run is still going through its checks before it starts - status says whether it started.", 0);
				}
			}
		}
	}

	// the program itself with a command: its output, or (a run) its start alone
	static (string Output, int Exit) Execute(string[] a_args, bool a_starts)
	{
		if (a_starts) {
			// A run is started apart, hidden, by Windows' management service (as Mod Organizer is): nothing it prints can reach
			// the assistant's line, which carries only this server's messages, and it goes on when the assistant's app closes
			var since = DateTime.Now;
			var waitFrom = Environment.TickCount64;
			int pid;
			try {
				pid = Mo2Control.StartDetached(string.Join(' ', new[] { AppPaths.Exe }.Concat(a_args).Select(Mo2Control.Quote)), AppPaths.Data, 0);
			} catch (Mo2Control.StartUnansweredException e) {
				// Windows has not answered yet, and its start may still come: never "did not start" (the assistant would start it
				// again). Its answer is waited for a while; a start that comes is followed as any other
				var late = e.Answer.Wait(StartAnswerWait) ? e.Answer.Result : -1;
				if (late < 0) {
					return ("Windows has not answered the start yet, so the run may still start - status says whether it did; do not start it again before that.", 0);
				}
				if (late == 0) {
					return ("The run did not start: " + e.Message, 1);
				}
				pid = late;
			} catch (InvalidOperationException e) {
				return ("The run did not start: " + e.Message, 1);
			}
			// A run refused at its start ends and writes why (its own start result, and Engine.RefusalFile); one that passed its
			// checks puts its record on the drive under its own process number. The answer waits for whichever comes first: the
			// checks can take a while
			var left = StartAnswerWait - TimeSpan.FromMilliseconds(Environment.TickCount64 - waitFrom);
			return StartAnswer(pid, since, left > TimeSpan.FromSeconds(10) ? left : TimeSpan.FromSeconds(10));
		}
		// (every stream of its own: what it prints never reaches the assistant's line)
		var psi = new ProcessStartInfo(AppPaths.Exe) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = AppPaths.Data,
			RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true, StandardOutputEncoding = new System.Text.UTF8Encoding(false) };
		foreach (var a in a_args) {
			psi.ArgumentList.Add(a);
		}
		var p = Process.Start(psi) ?? throw new InvalidOperationException("Tool Runner could not be started");
		using (p) {
			p.StandardInput.Close();
			p.ErrorDataReceived += (_, _) => { };
			p.BeginErrorReadLine();
			var text = p.StandardOutput.ReadToEnd();
			p.WaitForExit();
			return (text.Trim(), p.ExitCode);
		}
	}

	static JsonObject Result(JsonNode a_id, JsonObject a_result) => new() { ["jsonrpc"] = "2.0", ["id"] = a_id, ["result"] = a_result };

	static JsonObject Error(JsonNode? a_id, int a_code, string a_text) =>
		new() { ["jsonrpc"] = "2.0", ["id"] = a_id, ["error"] = new JsonObject { ["code"] = a_code, ["message"] = a_text } };

	// what a player pastes into the MCP settings of an AI app, for this program where it stands
	public static string ClientConfig(string a_exe) =>
		new JsonObject { ["mcpServers"] = new JsonObject { ["tool-runner"] = new JsonObject { ["command"] = a_exe, ["args"] = new JsonArray("mcp") } } }
			.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
}
