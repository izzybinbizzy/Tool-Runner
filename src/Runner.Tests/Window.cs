using System.IO;
using System.Text.Json.Nodes;
using ToolRunner;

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
		Setup.TakeOver(copy, drawn, now);
		// (typed after: the editor still holds the very object that is saved)
		texgen["min_files"] = 7;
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
		Setup.TakeOver(same, Json(at), Json(at));
		Equal(before, same.ToJsonString(), "an unchanged setup changes nothing");
		// the same value changed in both: the one edited in Settings is the one its Save is pressed for
		var mine = Json("""{ "a": 1 }""");
		mine["a"] = 2;
		Setup.TakeOver(mine, Json("""{ "a": 1 }"""), Json("""{ "a": 3 }"""));
		Equal(2, mine["a"]!.GetValue<int>(), "a value edited here is not taken back");
		// a step listed twice
		var twice = Json("""{ "steps": [ { "step": "acmos", "on": true, "n": 1 }, { "step": "acmos", "on": true, "n": 2 } ] }""");
		Setup.TakeOver(twice, (JsonObject)twice.DeepClone(), Json("""{ "steps": [ { "step": "acmos", "on": true, "n": 1 }, { "step": "acmos", "on": false, "n": 2 } ] }"""));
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
}
