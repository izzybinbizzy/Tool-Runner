// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json.Nodes;
using ToolRunner;
using ToolRunner.Steps;

namespace ToolRunner.Tests;

// What is read off the game while a run has it open, and what a run is told before it starts
public static partial class Program
{
	// ------------------------------------------------------------------ in-game signals
	static void T_LoadBoxDecisions()
	{
		Equal(("answered NO", 1), DevBench.DecideBox("Would you like to search the Creations menu for missing content?", ["Yes", "No"], 2), "search -> No");
		Equal(("answered YES", 0), DevBench.DecideBox("Some content is missing. Continue loading?", ["Yes", "No"], 2), "continue -> Yes");
		Equal(("acknowledged", 0), DevBench.DecideBox("Perks reset", ["Ok"], 1), "one button");
		Equal<string?>(null, DevBench.DecideBox("Delete your save?", ["Yes", "No"], 2).Answer, "an unknown question is not answered");
		// ... it is CLOSED (whatever the box is, it is closed at once) - by the button that takes nothing on
		Equal(1, DevBench.CloseIndex(["Yes", "No"], -1, 2), "a box the run does not know: the button that declines");
		Equal(2, DevBench.CloseIndex(["Enable", "Disable", "Ask me later"], 2, 3), "the button the game itself marks as the box's cancel comes first");
		Equal(0, DevBench.CloseIndex(["Cancel", "Delete everything"], -1, 2), "a declining button wherever it stands");
		Equal(1, DevBench.CloseIndex(["Install now", "Not now"], -1, 2), "one that puts it off");
		Equal(1, DevBench.CloseIndex(["Yes, reset", "No, keep them"], -1, 2), "one whose words begin by declining");
		Equal(2, DevBench.CloseIndex(["Abort", "Retry", "Ignore"], -1, 3), "Windows' own: Ignore");
		Equal(2, DevBench.CloseIndex(["Warrior", "Mage", "Thief"], -1, 3), "none declines: the last, where the way out stands");
		Equal(0, DevBench.CloseIndex(["Ok"], -1, 1), "its only button");
		Equal(1, DevBench.CloseIndex([], -1, 2), "buttons without words: the last of them");
		Equal(1, DevBench.CloseIndex(["Yes", "No"], 7, 2), "a cancel place the box does not have says nothing");
		// the shader mod's own word about its start-up pass (Open Shaders, through DevBench): over or not, and how much it compiled
		var whole = InGame.ReadShaderPass(JsonNode.Parse("""{"compiling":false,"totalTasks":3201,"completedTasks":3201,"diskHitTasks":3201,"failedTasks":0}""")!.AsObject())!;
		Check(whole.Over && whole.Compiled == 0 && InGame.ShaderPassSaid(whole).Contains("all 3201 taken from its cache, none compiled", StringComparison.Ordinal),
			"every shader from the cache: over, and nothing compiled - " + InGame.ShaderPassSaid(whole));
		var rebuilt = InGame.ReadShaderPass(JsonNode.Parse("""{"compiling":false,"totalTasks":3201,"completedTasks":3201,"diskHitTasks":1589}""")!.AsObject())!;
		Check(rebuilt.Over && rebuilt.Compiled == 1612 && InGame.ShaderPassSaid(rebuilt).Contains("1612 of 3201 compiled", StringComparison.Ordinal), "what did not come from the cache was compiled at this start");
		var going = InGame.ReadShaderPass(JsonNode.Parse("""{"compiling":true,"totalTasks":3201,"completedTasks":40,"diskHitTasks":40}""")!.AsObject())!;
		Check(!going.Over, "still at it: not over");
		// ... and while it is still at it, what it has not done yet says nothing: 40 done, all 40 from the cache, is none
		// compiled so far - never 3,161 (a wait that can no longer ask it once took that for a cache out of date)
		Equal<long?>(0, going.CompiledSoFar, "a pass still going that has read every shader so far from its cache has compiled none");
		Equal<long?>(10, InGame.ReadShaderPass(JsonNode.Parse("""{"compiling":true,"totalTasks":3201,"completedTasks":50,"diskHitTasks":40}""")!.AsObject())!.CompiledSoFar,
			"one that has done more than it read from its cache has compiled the rest of what it did");
		Check(!InGame.ReadShaderPass(JsonNode.Parse("""{"compiling":false,"totalTasks":0,"completedTasks":0}""")!.AsObject())!.Over, "nothing queued yet (the game has only just come up): not over");
		// (as the shader mods count: one that failed is dealt with)
		var broken = InGame.ReadShaderPass(JsonNode.Parse("""{"compiling":false,"totalTasks":3201,"completedTasks":3199,"diskHitTasks":3199,"failedTasks":2}""")!.AsObject())!;
		Check(broken.Over && broken.Compiled == 0 && InGame.ShaderPassSaid(broken).Contains("2 would not compile", StringComparison.Ordinal), "two broken shaders: over all the same, and said - " + InGame.ShaderPassSaid(broken));
		Equal<long?>(null, InGame.ReadShaderPass(JsonNode.Parse("""{"compiling":false,"totalTasks":12,"completedTasks":12}""")!.AsObject())!.Compiled, "a shader mod that does not say what came from its cache");
		// as Community Shaders 2.1 answers (its DevBenchBridge.cpp): the shaders of its features apart from the others
		static InGame.ShaderPass Now(int a_beside) => InGame.ReadShaderPass(Json($$"""{"compiling":false,"standalonePending":{{a_beside}},"completedTasks":3201,"totalTasks":3201,"failedTasks":0,"currentFailedCount":0,"frame_count":9}"""))!;
		Check(!Now(12).Over && Now(0).Over && Now(0).Compiled == null, "not over while some of its features' shaders are still to come");
		Equal<InGame.ShaderPass?>(null, InGame.ReadShaderPass(JsonNode.Parse("""{"cacheFiles":3201}""")!.AsObject()), "an answer that says nothing about a pass");
	}

	static void T_FollowersAreLivingTeammates()
	{
		var reply = JsonNode.Parse("""
			{ "refs": [
				{ "formId": "0x00000014", "actor": { "playerTeammate": true, "alive": true } },
				{ "formId": "0x000A2C94", "actor": { "playerTeammate": true, "alive": true } },
				{ "formId": 2228229, "actor": { "playerTeammate": true, "alive": true } },
				{ "formId": "0x00033333", "actor": { "playerTeammate": true } },
				{ "formId": "0x000A2C94", "actor": { "playerTeammate": true, "alive": true } },
				{ "formId": "0x0001A694", "actor": { "playerTeammate": false, "alive": true } },
				{ "formId": "0x0001B07F", "actor": { "playerTeammate": true, "alive": false } },
				{ "formId": "0x00012345" },
				{ "formId": "0x00054321", "actor": { "playerTeammate": "yes" } }
			] }
			""")!.AsObject();
		Equal("0x000A2C94,0x00220005", string.Join(",", InGame.Teammates(reply)), "living teammates only, never the player, once each");
		Equal(0, InGame.Teammates([]).Count, "no list = no followers");
	}

	// a teleport reads who is with the player first, then moves, waits for the new place and moves each living follower over
	static void T_FollowersFollowATeleport()
	{
		var (order, moved) = Teleport(false);
		Equal("read,move,wait,follow", order, "followers read before the move, moved after the new place");
		Equal("0x000A2C94 MoveTo 0x00000014", moved, "the living follower moved to the player, nobody else");
	}

	// a Stop that lands while the followers are read: no teleport, nobody moved
	static void T_StopDuringTheFollowerReadMovesNobody()
	{
		var (order, moved) = Teleport(true);
		Equal("read", order, "no move after a stop during the follower read");
		Equal("", moved, "no follower moved");
	}

	// the teleport against a local stand-in for DevBench (its actor list and its Papyrus calls) -> the call order and the moves
	static (string Order, string Moved) Teleport(bool a_stopAfterRead)
	{
		using var f = new FakeMo2();
		using var cts = new CancellationTokenSource();
		using var http = new SmallServer();
		var port = http.Port;
		var order = new List<string>();
		var moved = new List<string>();
		var serve = http.Serve((path, text) => {
			var body = JsonNode.Parse(text) as JsonObject ?? [];
			string reply;
			if (path.EndsWith("/inspect", StringComparison.Ordinal)) {
				lock (order) {
					order.Add("read");
				}
				if (a_stopAfterRead) {
					cts.Cancel();
				}
				reply = """{"result":{"refs":[{"formId":"0x00000014","actor":{"playerTeammate":true,"alive":true}},{"formId":"0x000A2C94","actor":{"playerTeammate":true,"alive":true}},{"formId":"0x0001B07F","actor":{"playerTeammate":true,"alive":false}}]}}""";
			} else {
				lock (order) {
					order.Add("follow");
				}
				lock (moved) {
					moved.Add($"{body["self"]?["form"]} {body["function"]} {(body["args"] as JsonArray)?[0]?["form"]}");
				}
				reply = """{"result":{"called":true,"returned":null}}""";
			}
			return reply;
		});
		f.WriteSetup(("cleansave", new JsonObject()));
		var ctx = StepContext(f, "cleansave", new DevBench($"http://127.0.0.1:{port}/api/tool/"), cts.Token);
		using var ctxLog = ctx.Log;
		Action teleport = () => InGame.MoveWithFollowers(ctx, () => { lock (order) { order.Add("move"); } }, () => { lock (order) { order.Add("wait"); } });
		if (a_stopAfterRead) {
			Throws<OperationCanceledException>(teleport, "a stop during the follower read ends the teleport");
		} else {
			teleport();
		}
		http.Stop();
		serve.Wait(TimeSpan.FromSeconds(5));
		lock (order) {
			return (string.Join(",", order), string.Join(";", moved));
		}
	}

	// A pop-up in the game is found and closed whatever it is. Against a local stand-in for DevBench that shows one box
	// after another: the ones the run knows get their answer, one it does not know is closed by the button that takes
	// nothing on and goes into the run's notes, a setup may leave such a box to the player, and one that will not close is
	// not answered for ever.
	static void T_AGameBoxIsClosedWhateverItIs()
	{
		using var f = new FakeMo2();
		using var http = new SmallServer();
		var port = http.Port;
		// the boxes the made-up game shows, first to last; closes: false = its answer never takes
		var boxes = new Queue<(string Body, string[] Buttons, int Cancel)>();
		var accepted = new List<int>();
		var closes = true;
		// the game's own tutorial pop-up (no message box): shown or not, and the menus the run closed by name
		var tutorial = false;
		var closedMenus = new List<string>();
		// the game's answer to "describe" held back until a test lets it go (a look that is still reading)
		ManualResetEventSlim? holdDescribe = null;
		using var describeAsked = new ManualResetEventSlim();
		var serve = http.Serve((path, text) => {
			var asked = JsonNode.Parse(text) as JsonObject ?? [];
			if (asked["action"]?.ToString() == "describe" && Volatile.Read(ref holdDescribe) is { } held) {
				describeAsked.Set();
				held.Wait(TimeSpan.FromMinutes(5));
			}
			var reply = new JsonObject();
			lock (boxes) {
				switch (asked["action"]?.ToString()) {
				case "list":
					reply["messageBoxOpen"] = boxes.Count > 0;
					reply["openMenus"] = tutorial ? new JsonArray("Main Menu", "Tutorial Menu") : new JsonArray("Main Menu");
					break;
				case "close":
					closedMenus.Add(asked["name"]?.ToString() ?? "");
					tutorial = false;
					break;
				case "describe" when boxes.Count > 0:
					var (body, buttons, cancel) = boxes.Peek();
					reply["messageBoxOpen"] = true;
					reply["bodyText"] = body;
					reply["buttons"] = new JsonArray(buttons.Select(b => (JsonNode?)b).ToArray());
					reply["cancelIndex"] = cancel;
					break;
				case "describe":
					reply["messageBoxOpen"] = false;
					break;
				case "call":
					// (the game's own words for its boxes, asked for a box that is not in English: this game has none to give)
					reply["called"] = true;
					reply["returned"] = "";
					break;
				case "accept":
					accepted.Add(asked["index"]?.GetValue<int>() ?? -1);
					if (closes && boxes.Count > 0) {
						boxes.Dequeue();
					}
					break;
				}
			}
			return new JsonObject { ["result"] = reply }.ToJsonString();
		});
		try {
			var setup = f.WriteSetup(("cleansave", new JsonObject()));
			var ctx = StepContext(f, "cleansave", new DevBench($"http://127.0.0.1:{port}/api/tool/"), CancellationToken.None);
			using (ctx.Log) {
				Equal(null, InGame.LookAtGameBox(ctx, out var none, true), "no box open: nothing to do");
				Check(none == null && accepted.Count == 0, "and nothing pressed");
				// the game's tutorial pop-up is no message box, and stops the game under it all the same: closed by its name
				tutorial = true;
				Equal(null, InGame.LookAtGameBox(ctx, out _, true), "a tutorial pop-up is no message box");
				Equal("Tutorial Menu", string.Join(",", closedMenus), "and it is closed at the look that finds it");
				InGame.LookAtGameBox(ctx, out _, true);
				Equal(1, closedMenus.Count, "once: nothing is closed that is not there");
				lock (boxes) {
					boxes.Enqueue(("Grass cache files are missing. You will see no grass unless you generate a cache.", ["Ok"], -1));
					boxes.Enqueue(("This save relies on missing content. Would you like to search for your unidentified content in the Creations menu?", ["Yes", "No"], -1));
					boxes.Enqueue(("The following content is not present. Continue loading?", ["Yes", "No"], -1));
					boxes.Enqueue(("Some Mod: a new version changed its settings. Reset them now?", ["Reset", "Keep mine", "Ask me later"], 2));
					boxes.Enqueue(("Another Mod: delete its old data?", ["Yes", "No"], -1));
					boxes.Enqueue(("Choose your path", ["Warrior", "Mage", "Thief"], -1));
				}
				for (var look = 0; look < 6; ++look) {
					Check(InGame.LookAtGameBox(ctx, out var left, true) != null && left == null, $"box {look + 1} is answered or closed at the look that finds it");
				}
				Equal("0,1,0,2,1,2", string.Join(",", accepted), "a notice acknowledged; the missing-content questions No then Yes; a box the run does not know by the game's own cancel button, " +
					"by its declining button, and - with no button that declines - by its last");
				Equal(null, InGame.LookAtGameBox(ctx, out _, true), "and the game shows nothing more");
				// what the watch answered is there for the step in hand, and what it closed without knowing it is in the run's notes
				var told = 0;
				while (ctx.TakeAnsweredBox() != null) {
					++told;
				}
				Equal(6, told, "each box the watch answered is handed to the step in hand, once");
				ctx.AddWatchNotes();
				Equal(3, ctx.Journal.Notes.Count(n => n.Contains("this run does not know", StringComparison.Ordinal)), "the three it did not know are in the run's notes: " + string.Join(" | ", ctx.Journal.Notes));
				Check(ctx.Journal.Notes.Any(n => n.Contains("\"Ask me later\"", StringComparison.Ordinal) && n.Contains("Some Mod", StringComparison.Ordinal)), "each with what it was closed with");
				Check(!ctx.Journal.Notes.Any(n => n.Contains("Grass cache", StringComparison.Ordinal)), "a box the run knows is no note");
				// a box that will not close is not answered for ever: after its tries it is left, for the watch to name and stop on
				accepted.Clear();
				closes = false;
				lock (boxes) {
					boxes.Enqueue(("A notice that stays", ["Ok"], -1));
				}
				InGame.GameBox? stuck = null;
				for (var look = 0; look < 8 && stuck == null; ++look) {
					InGame.LookAtGameBox(ctx, out stuck, true);
				}
				Check(stuck is { Body: "A notice that stays" } && accepted.Count == 5, $"answered five times, then left as a box that does not close ({accepted.Count} answers)");
				lock (boxes) {
					boxes.Clear();
				}
				closes = true;
				Equal(null, InGame.LookAtGameBox(ctx, out _, true), "(gone)");
			}
			// a setup that leaves a box the run does not know to the player: never pressed, and handed on unanswered
			setup.Root[InGame.UnknownBoxSetting] = "stop";
			setup.Save();
			Check(!InGame.ClosesUnknown(Setup.Load(f.SetupFile)) && InGame.ClosesUnknown(Setup.FromJson(new JsonObject())), "close is the rule for a setup that says nothing; \"stop\" leaves such boxes to the player");
			ctx = StepContext(f, "cleansave", new DevBench($"http://127.0.0.1:{port}/api/tool/"), CancellationToken.None);
			using (ctx.Log) {
				accepted.Clear();
				lock (boxes) {
					boxes.Enqueue(("Another Mod: delete its old data?", ["Yes", "No"], -1));
				}
				Equal(null, InGame.LookAtGameBox(ctx, out var theirs, true), "left to the player: not answered");
				Check(theirs is { Body: "Another Mod: delete its old data?" } && accepted.Count == 0, "handed on as it is, nothing pressed");
				lock (boxes) {
					boxes.Clear();
					boxes.Enqueue(("Grass cache files are missing.", ["Ok"], -1));
				}
				Check(InGame.LookAtGameBox(ctx, out var known, true) != null && known == null && accepted.Count == 1, "a box the run knows is answered all the same");
			}
			// The watch's own look answers only while the run holds the watch: a look that was
			// still reading when the run let go sends no answer into a game the run has left. A step's own look answers as ever
			ctx = StepContext(f, "cleansave", new DevBench($"http://127.0.0.1:{port}/api/tool/"), CancellationToken.None);
			using (ctx.Log) {
				using var watch = new BoxWatch(() => [], ctx.Log, _ => { });
				var watched = new RunContext { Setup = ctx.Setup, Mo2 = ctx.Mo2, Profile = ctx.Profile, Control = ctx.Control, Log = ctx.Log, Journal = ctx.Journal,
					Cancel = CancellationToken.None, BackupFolder = ctx.BackupFolder, DevBench = ctx.DevBench, Boxes = watch };
				accepted.Clear();
				lock (boxes) {
					boxes.Clear();
					boxes.Enqueue(("Grass cache files are missing.", ["Ok"], -1));
				}
				Check(InGame.LookAtGameBox(watched, out _, true) != null && accepted.Count == 1, "while the run holds the watch, its look answers the game's box");
				// what the watch answered during one game start is not the next start's: dropped where a game start begins
				watched.GameLaunched = DateTime.Now;
				Equal(null, watched.TakeAnsweredBox(), "a box answered during an earlier start is not handed to the next start's load");
				lock (boxes) {
					boxes.Enqueue(("Perks were reset.", ["Ok"], -1));
				}
				Check(InGame.LookAtGameBox(watched, out _, true) != null && watched.TakeAnsweredBox() == "Perks were reset.", "one answered during this start is");
				// The run lets go of the watch WHILE its look is reading the box (the game's answer to "describe" is held back
				// until then): a guard that only looked as the look began would still send the answer afterwards
				lock (boxes) {
					boxes.Enqueue(("A late notice.", ["Ok"], -1));
				}
				var before = accepted.Count;
				using var letDescribeGo = new ManualResetEventSlim();
				Volatile.Write(ref holdDescribe, letDescribeGo);
				var reading = Task.Run(() => InGame.LookAtGameBox(watched, out _, true));
				Check(describeAsked.Wait(TimeSpan.FromMinutes(5)), "(the watch's look is reading the game's box)");
				watch.Dispose();
				Volatile.Write(ref holdDescribe, null);
				letDescribeGo.Set();
				Check(reading.Wait(TimeSpan.FromMinutes(5)) && reading.Result == null && accepted.Count == before, "let go of while its look was reading, the watch sends no answer to the game");
				Check(InGame.LookAtGameBox(watched, out _, true) == null && accepted.Count == before, "nor at a look that begins after it");
				Check(InGame.LookAtGameBox(watched, out _, false) != null && accepted.Count == before + 1, "a step's own look answers as ever");
			}
		} finally {
			http.Stop();
			serve.Wait(TimeSpan.FromSeconds(5));
		}
	}

	static void T_CompilingSignals()
	{
		using var f = new FakeMo2();
		var logs = Path.Combine(f.Root, "Logs");
		Directory.CreateDirectory(logs);
		var log = Path.Combine(logs, "BottledShaders.log");
		string Dated(double a_minutesAgo) => DateTime.Now.AddMinutes(-a_minutesAgo).ToString("yyyy-MM-dd HH:mm:ss.fff", System.Globalization.CultureInfo.InvariantCulture);
		File.WriteAllText(log, $"[{Dated(0.5)}] [info] [ShaderTiming] x remaining=2707\n");
		Check(InGame.Compiling(logs, f.Overwrite, DateTime.Now.AddMinutes(-1)), "dated stamp, remaining > 0");
		// a count above 0 that is old by its own date, under newer lines of other kinds (Bottled Shaders ends a compile that way)
		File.WriteAllText(log, $"[{Dated(7)}] [info] [ShaderTiming] Very slow x remaining=549\n[{Dated(0.1)}] [info] [ReverseZ.cpp:683] ReverseZ: camera\n");
		Check(!InGame.Compiling(logs, f.Overwrite, DateTime.Now.AddMinutes(-10)), "a slow-shader count 7 minutes old is not a compile, whatever the log gained since");
		File.WriteAllText(log, "[17:50:34.017] [info] [ShaderTiming] x remaining=0\n");
		Check(!InGame.Compiling(logs, f.Overwrite, DateTime.Now.AddMinutes(-1)), "remaining 0 = done");
		var open = Path.Combine(logs, "OpenShaders.log");
		File.WriteAllText(open, "[info] Shader compilation started\n");
		// the newer log by its write time (a fast machine writes both in the same clock tick)
		File.SetLastWriteTimeUtc(open, File.GetLastWriteTimeUtc(log).AddSeconds(5));
		Check(InGame.Compiling(logs, f.Overwrite, DateTime.Now.AddMinutes(-1)), "Open Shaders: started, no completed (the newest log wins)");
		File.AppendAllText(open, "[info] Shader compilation completed: 3169/3169 tasks\n");
		File.SetLastWriteTimeUtc(open, File.GetLastWriteTimeUtc(log).AddSeconds(10));
		Check(!InGame.Compiling(logs, f.Overwrite, DateTime.Now.AddMinutes(-1)), "completed");
		var cache = Path.Combine(f.Overwrite, "ShaderCache");
		Directory.CreateDirectory(cache);
		File.WriteAllText(Path.Combine(cache, "a.bin"), "x");
		Check(InGame.Compiling(logs, f.Overwrite, DateTime.Now.AddMinutes(-1)), "a fresh cache file = compiling, whatever the log says");
		Directory.Delete(cache, true);
		Check(!InGame.Compiling(logs, f.Overwrite, DateTime.Now.AddMinutes(10)), "a log older than the start does not count");
	}

	static void T_ShaderFingerprintChangesWithTheMod()
	{
		using var f = new FakeMo2();
		var mo2 = Mo2Instance.Load(f.Exe, f.Instance);
		f.Mod("Shader Mod");
		var dll = Path.Combine(f.Mods, "Shader Mod", "SKSE", "Plugins", "Shaders.dll");
		Directory.CreateDirectory(Path.GetDirectoryName(dll)!);
		File.WriteAllText(dll, "v1");
		var c = new ShaderStep.Cache("Shader Mod", "Cache Mod", null);
		var a = ShaderStep.Fingerprint(mo2, c);
		File.WriteAllText(dll, "v2");
		Check(a != ShaderStep.Fingerprint(mo2, c), "a new DLL = a new fingerprint");
		Check(ShaderStep.WhyStale(mo2, c) != null, "no cache = not up to date");
		// the shader mod's meta.ini counts by the version it names: what Mod Organizer writes there on its own (an update
		// check, an endorsement) never makes the cache old - only the old way of reading a stamp counts the whole file
		var meta = Path.Combine(f.Mods, "Shader Mod", "meta.ini");
		File.WriteAllText(meta, "[General]\r\nmodid=192816\r\nversion=2.0.1\r\ninstallationFile=Shader Mod 2.0.1.7z\r\nlastNexusQuery=2026-11-01T10:00:00Z\r\nendorsed=0\r\n");
		var queried = ShaderStep.Fingerprint(mo2, c);
		var queriedOld = ShaderStep.Fingerprint(mo2, c, null, null, null, true, true, false);
		File.WriteAllText(meta, "[General]\r\nmodid=192816\r\nversion=2.0.1\r\ninstallationFile=Shader Mod 2.0.1.7z\r\nlastNexusQuery=2026-11-24T15:00:00Z\r\nendorsed=1\r\n");
		Equal(queried, ShaderStep.Fingerprint(mo2, c), "an update check or an endorsement leaves it as it was");
		Check(queriedOld != ShaderStep.Fingerprint(mo2, c, null, null, null, true, true, false), "(the old way counted the whole file)");
		File.WriteAllText(meta, "[General]\r\nmodid=192816\r\nversion=2.0.2\r\ninstallationFile=Shader Mod 2.0.2.7z\r\nlastNexusQuery=2026-11-24T15:00:00Z\r\nendorsed=1\r\n");
		Check(queried != ShaderStep.Fingerprint(mo2, c), "a new version of the shader mod makes it new");
		// with the profile: a feature mod's shader file changes it; what a generator writes (a plugin, a mesh) never does
		var p = ProfileOf(f);
		var feature = Path.Combine(f.Mods, "Base Mod", "Shaders", "Features", "Grass.ini");
		Directory.CreateDirectory(Path.GetDirectoryName(feature)!);
		File.WriteAllText(feature, "[Info]\r\nVersion=1-0-0\r\n");
		var withProfile = ShaderStep.Fingerprint(mo2, c, p);
		File.WriteAllText(feature, "[Info]\r\nVersion=1-1-0\r\n");
		var changed = ShaderStep.Fingerprint(mo2, c, p);
		Check(withProfile != changed, "a ticked mod's shader file is part of it");
		File.Move(feature, feature.Replace("Grass.ini", "Grass Lighting.ini", StringComparison.Ordinal));
		Check(changed != ShaderStep.Fingerprint(mo2, c, p), "the same bytes under another name are another shader file");
		File.Move(feature.Replace("Grass.ini", "Grass Lighting.ini", StringComparison.Ordinal), feature);
		FakeMo2.Plugin(Path.Combine(f.Mods, "Output A", "OutA.esp"), true);
		var mesh = Path.Combine(f.Mods, "Output A", "Meshes", "lod.nif");
		Directory.CreateDirectory(Path.GetDirectoryName(mesh)!);
		File.WriteAllText(mesh, "a rebuilt LOD mesh");
		Equal(changed, ShaderStep.Fingerprint(mo2, c, p), "a rebuilt plugin or mesh leaves it as it was");
		// two ticked mods that ship the same shader file: the game reads the winner's, so which one wins is part of it
		foreach (var m in new[] { "Look A", "Look B" }) {
			f.Mod(m);
			Directory.CreateDirectory(Path.Combine(f.Mods, m, "Shaders"));
			File.WriteAllText(Path.Combine(f.Mods, m, "Shaders", "Lighting.hlsl"), m);
		}
		var list = Path.Combine(f.ProfileDir, "modlist.txt");
		var rest = File.ReadAllText(list);
		File.WriteAllText(list, "+Look A\r\n+Look B\r\n" + rest);
		var aWins = ShaderStep.Fingerprint(mo2, c, p);
		File.WriteAllText(list, "+Look B\r\n+Look A\r\n" + rest);
		Check(aWins != ShaderStep.Fingerprint(mo2, c, p), "the other mod wins the shared file now: a new fingerprint");
		// a stamp from before this was known is read the way it was written: no such cache is built again for it
		var older = ShaderStep.Fingerprint(mo2, c, p, null, null, false);
		File.WriteAllText(list, "+Look A\r\n+Look B\r\n" + rest);
		Check(older == ShaderStep.Fingerprint(mo2, c, p, null, null, false) && older != aWins, "the older fingerprint knows no winner, and is still what an older stamp holds");
		File.WriteAllText(list, "+Look B\r\n+Look A\r\n" + rest);
		// ... and only then: with no file shared, the order of the two changes nothing
		File.Move(Path.Combine(f.Mods, "Look B", "Shaders", "Lighting.hlsl"), Path.Combine(f.Mods, "Look B", "Shaders", "Water.hlsl"));
		var apart = ShaderStep.Fingerprint(mo2, c, p);
		File.WriteAllText(list, "+Look A\r\n+Look B\r\n" + rest);
		Equal(apart, ShaderStep.Fingerprint(mo2, c, p), "an order that changes no winner leaves the fingerprint, and the cache, as they were");

		// The shader mod's settings file counts by the features it switches off at the game's start and by nothing else in it:
		// the game rewrites the rest by itself (three preset fields changed at a start, and the next run built the whole cache
		// again for it)
		var settings = Path.Combine(f.Mods, "Shader Mod", "SKSE", "Plugins", "CommunityShaders", "SettingsUser.json");
		Directory.CreateDirectory(Path.GetDirectoryName(settings)!);
		f.Mod("Cache Mod");
		var withCacheMod = ShaderStep.Fingerprint(mo2, c, p);
		File.WriteAllText(settings, """{ "Menu": { "LastSettingsSection": "General" }, "Presets": { "activePackId": "legacy:effects11" }, "Disable at Boot": { "Grass Lighting": false, "Skylighting": true } }""");
		var set = ShaderStep.Fingerprint(mo2, c, p);
		var setOld = ShaderStep.Fingerprint(mo2, c, p, null, null, true, false);
		Check(set != withCacheMod, "(the settings file is part of it)");
		File.WriteAllText(settings, """{ "Presets": { "activePackId": "" }, "Menu": { "LastSettingsSection": "ShadersCache" }, "Disable at Boot": { "Skylighting": true, "Grass Lighting": false } }""");
		Equal(set, ShaderStep.Fingerprint(mo2, c, p), "values the game rewrites by itself (the menu's last page, the active preset) leave the cache current");
		Check(setOld != ShaderStep.Fingerprint(mo2, c, p, null, null, true, false), "read the way an older stamp was written, every value still counts");
		// a stamp says which way it was written, and is read that way
		var cacheDir = Path.Combine(f.Mods, "Cache Mod", "ShaderCache");
		Directory.CreateDirectory(cacheDir);
		File.WriteAllText(Path.Combine(cacheDir, "a shader.bin"), "compiled");
		var stamp = Path.Combine(f.Mods, "Cache Mod", Brand.Name + " cache.json");
		File.WriteAllText(stamp, new JsonObject { ["fingerprint"] = set, ["files"] = 1, ["verified"] = true, ["winners"] = true, ["settings"] = "boot", ["meta"] = "version" }.ToJsonString());
		Equal(null, ShaderStep.WhyStale(mo2, c, p), "a cache stamped the new way is current");
		File.WriteAllText(settings, """{ "Presets": { "activePackId": "another" }, "Disable at Boot": { "Skylighting": true, "Grass Lighting": false } }""");
		Check(ShaderStep.WhyStale(mo2, c, p) == null, "and stays current when the game rewrites its settings");
		File.WriteAllText(settings, """{ "Presets": { "activePackId": "another" }, "Disable at Boot": { "Skylighting": false, "Grass Lighting": false } }""");
		Check((ShaderStep.WhyStale(mo2, c, p) ?? "").Contains("features switched off at the game's start", StringComparison.Ordinal),
			"a feature switched at the game's start is another cache, and the reason is said: " + ShaderStep.WhyStale(mo2, c, p));
		File.WriteAllText(stamp, new JsonObject { ["fingerprint"] = ShaderStep.Fingerprint(mo2, c, p, null, null, true, false, false), ["files"] = 1, ["verified"] = true, ["winners"] = true }.ToJsonString());
		Equal(null, ShaderStep.WhyStale(mo2, c, p), "an older stamp (every value counted) is read the way it was written: no cache is built again for the change");
		// one written while settings counted by their boot part but meta.ini whole: read that way too
		File.WriteAllText(stamp, new JsonObject { ["fingerprint"] = ShaderStep.Fingerprint(mo2, c, p, null, null, true, true, false), ["files"] = 1, ["verified"] = true, ["winners"] = true, ["settings"] = "boot" }.ToJsonString());
		Equal(null, ShaderStep.WhyStale(mo2, c, p), "a stamp from before meta.ini counted by its version is read the way it was written");
		// what Community Shaders 2.1 keeps beside its shaders of all it has compiled (ShaderCache\ContentStore) is no shader of the cache: with it
		// gone, trimmed or cleared in its menu, the cache is as whole as before
		var store = Path.Combine(cacheDir, "ContentStore", "0f");
		Directory.CreateDirectory(store);
		for (var i = 1; i < 20; ++i) {
			File.WriteAllText(Path.Combine(cacheDir, $"{i}.pso"), "compiled");
		}
		foreach (var blob in new[] { "0fa.bin", "0fb.bin" }) {
			File.WriteAllText(Path.Combine(store, blob), "compiled");
		}
		Equal(20, ShaderStep.CountShaders(cacheDir), "twenty shaders, and what the store holds is not counted");
		string Stamped(int a_files, bool a_marked)
		{
			var o = new JsonObject { ["fingerprint"] = ShaderStep.Fingerprint(mo2, c, p), ["files"] = a_files, ["verified"] = true, ["winners"] = true, ["settings"] = "boot", ["meta"] = "version" };
			if (a_marked) {
				o["counts"] = "shaders";
			}
			File.WriteAllText(stamp, o.ToJsonString());
			return ShaderStep.WhyStale(mo2, c, p) ?? "current";
		}
		Equal("current", Stamped(20, true), "with its store");
		Equal("current", Stamped(22, false), "a stamp that counted every file is held to every file");
		Directory.Delete(Path.Combine(cacheDir, "ContentStore"), true);
		Equal("current", Stamped(20, true), "without it: still current");
		for (var i = 1; i < 20; ++i) {
			File.Delete(Path.Combine(cacheDir, $"{i}.pso"));
		}
		Check(Stamped(20, true).Contains("holds 1 shader(s), and held 20", StringComparison.Ordinal), "shaders that are gone are told: " + Stamped(20, true));
		File.WriteAllText(stamp, new JsonObject { ["fingerprint"] = ShaderStep.Fingerprint(mo2, c, p, null, null, true, true, false), ["files"] = 1, ["verified"] = true, ["winners"] = true, ["settings"] = "boot" }.ToJsonString());
		File.Delete(Path.Combine(cacheDir, "a shader.bin"));
		Check((ShaderStep.WhyStale(mo2, c, p) ?? "").Contains("holds 0 shader(s)", StringComparison.Ordinal), "a cache that lost its shaders says so: " + ShaderStep.WhyStale(mo2, c, p));
		File.Delete(stamp);
		Check((ShaderStep.WhyStale(mo2, c, p) ?? "").Contains("no record", StringComparison.Ordinal), "no stamp: built, and the reason is said");
		// a file saved with a byte order mark is the same settings
		File.WriteAllText(settings, """{ "Disable at Boot": { "Skylighting": true } }""", new UTF8Encoding(false));
		var plain = ShaderStep.Fingerprint(mo2, c, p);
		File.WriteAllText(settings, """{ "Menu": 1, "Disable at Boot": { "Skylighting": true } }""", new UTF8Encoding(true));
		Equal(plain, ShaderStep.Fingerprint(mo2, c, p), "a byte order mark in front of the settings changes nothing");
		// a settings file that does not read counts whole
		File.WriteAllText(settings, "not settings at all");
		var unread = ShaderStep.Fingerprint(mo2, c, p);
		File.WriteAllText(settings, "still not settings");
		Check(unread != ShaderStep.Fingerprint(mo2, c, p), "a settings file that does not read counts with all of it");
	}

	// a profile may keep a cache for each of two shader mods - switching the tick between them, or
	// updating one, must leave the other's cache current
	static void T_TwoShaderCachesStayApart()
	{
		using var f = new FakeMo2();
		var mo2 = Mo2Instance.Load(f.Exe, f.Instance);
		foreach (var m in new[] { "Shader A", "Shader B" }) {
			var hlsl = Path.Combine(f.Mods, m, "Shaders", "Common.hlsl");
			Directory.CreateDirectory(Path.GetDirectoryName(hlsl)!);
			File.WriteAllText(hlsl, m + " v1");
		}
		var ml = Path.Combine(f.ProfileDir, "modlist.txt");
		var baseList = f.Text("modlist.txt");
		var a = new ShaderStep.Cache("Shader A", "Cache A", null);
		var b = new ShaderStep.Cache("Shader B", "Cache B", null);
		var notA = ShaderStep.OtherCacheMods([a, b], a);
		var p = ProfileOf(f);
		File.WriteAllText(ml, "+Shader A\r\n-Shader B\r\n" + baseList);
		var aTicked = ShaderStep.Fingerprint(mo2, a, p, notA);
		File.WriteAllText(ml, "-Shader A\r\n+Shader B\r\n" + baseList);
		Equal(aTicked, ShaderStep.Fingerprint(mo2, a, p, notA), "the tick moved to the other shader mod: A's cache is still current");
		File.WriteAllText(Path.Combine(f.Mods, "Shader B", "Shaders", "Common.hlsl"), "Shader B v2");
		Equal(aTicked, ShaderStep.Fingerprint(mo2, a, p, notA), "the other shader mod updated: A's cache is still current");
		File.WriteAllText(Path.Combine(f.Mods, "Shader A", "Shaders", "Common.hlsl"), "Shader A v2");
		Check(aTicked != ShaderStep.Fingerprint(mo2, a, p, notA), "its own shader files changed (ticked or not): A's cache is stale");
	}

	// the final save never starts from an old clean save when the player played after it
	static void T_SaveToPlayStartsFromTheRightSave()
	{
		var mon = new DateTime(2026, 10, 26, 3, 0, 0, DateTimeKind.Utc);
		var thu = mon.AddDays(3);
		Equal("Tool Runner - clean save", InGame.PlaySaveFrom("Tool Runner - clean save", null, mon, "Save9", thu).Save, "this run's clean save first");
		Equal("Named", InGame.PlaySaveFrom(null, "Named", mon, "Save9", thu).Save, "then the one the setup names");
		Equal("Save9", InGame.PlaySaveFrom(null, null, mon, "Save9", thu).Save, "an old clean save loses to newer progress of the player's");
		Equal("Tool Runner - clean save", InGame.PlaySaveFrom(null, null, thu, "Save9", mon).Save, "a clean save newer than every save of theirs is used");
		Equal("Save9", InGame.PlaySaveFrom(null, null, null, "Save9", mon).Save, "no clean save: the player's newest");
		Equal<string?>(null, InGame.PlaySaveFrom(null, null, null, null, null).Save, "nothing at all: no save");
		// only the runner's GAME steps count as its own time - a save the player made while a tool step ran is theirs
		var steps = new[] {
			new StepRecord { Key = "cleansave", Started = mon, Ended = mon.AddMinutes(5) },
			new StepRecord { Key = "dyndolod", Started = mon.AddMinutes(5), Ended = mon.AddMinutes(30) },
			new StepRecord { Key = "playsave", Started = mon.AddMinutes(30), Ended = null },
			new StepRecord { Key = "pandora", Started = null },
		};
		var times = InGame.GameTimes(steps, mon.AddMinutes(40)).ToList();
		Equal(2, times.Count, "the clean save and the final save");
		Check(!times.Any(t => mon.AddMinutes(15) >= t.From && mon.AddMinutes(15) <= t.To), "a save made during DynDOLOD is the player's");
		// a run that died in a game step - its open step ends where its record stopped, so a save made a
		// day later is still the player's
		var died = InGame.GameTimes([new StepRecord { Key = "cleansave", Started = mon, Ended = null }], mon.AddMinutes(3)).Single();
		Check(!(thu >= died.From && thu <= died.To), "a save three days after a crashed run is the player's");
		Equal(mon.AddMinutes(3), died.To, "the open step ends where the dead run's record stopped");
	}

	// What a tool uses counts per process: one that ends never makes it fall, a new one counts whole. Its own window's drawing is no
	// work, a large file read or written is
	static void T_WhatAToolUsesIsItsWork()
	{
		static Procs.Used Of(double a_seconds, long a_mb = 0) => new(TimeSpan.FromSeconds(a_seconds), a_mb << 20);
		var before = new Dictionary<int, Procs.Used> { [1] = Of(5), [2] = Of(9, 50) };
		Check(!Procs.Worked(before, new Dictionary<int, Procs.Used> { [1] = Of(5.1) }), "2 ended, 1 used a tenth of a second: nothing to speak of");
		Check(Procs.Worked(before, new Dictionary<int, Procs.Used> { [1] = Of(5.1), [3] = Of(2) }), "3 is new, and worked");
		Check(!Procs.Worked(before, new Dictionary<int, Procs.Used> { [1] = Of(8), [2] = Of(9, 50) }, 1), "the window of 1 only drew itself");
		Check(Procs.Worked(before, new Dictionary<int, Procs.Used> { [1] = Of(5, 40), [2] = Of(9, 50) }, 1), "it wrote 40 MB meanwhile");
		// a program that reads all the time and hardly uses the processor, as one on a slow disk
		var big = Path.Combine(Path.GetTempPath(), "Tool Runner tests", "read " + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(Path.GetDirectoryName(big)!);
		File.WriteAllBytes(big, new byte[4 << 20]);
		try {
			using var reads = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"), $"/d /c \"ping -n 2 127.0.0.1 >nul & copy /b /y \"{big}\" \"{big} 2\" >nul & ping -n 30 127.0.0.1 >nul\"") { UseShellExecute = false, CreateNoWindow = true })!;
			try {
				var was = Procs.TreeUsed(reads.Id);
				Soon(() => File.Exists(big + " 2") && new FileInfo(big + " 2").Length == 4 << 20 && Procs.TreeUsed(reads.Id) is var now && Procs.Worked(was, now, reads.Id) ? "" : null, "its copy counts");
				Thread.Sleep(500);
				was = Procs.TreeUsed(reads.Id);
				Thread.Sleep(1500);
				Check(!Procs.Worked(was, Procs.TreeUsed(reads.Id)), "and while it only waits it does nothing");
			} finally {
				Procs.KillWhole(reads);
				reads.WaitForExit();
			}
		} finally {
			File.Delete(big);
			File.Delete(big + " 2");
		}
	}

	// a form id read either way, a setup read from bytes, a task's own setup file
	static void T_FormIdsAndSetupsAreReadHoweverWritten()
	{
		Equal("0x0000003B", DevBench.FormKey(JsonValue.Create("0x3B")), "0x is hex");
		Equal("0xFF000801", DevBench.FormKey(JsonValue.Create("FF000801")), "an 8-digit id is hex");
		Equal("0x0000007B", DevBench.FormKey(JsonValue.Create("123")), "a plain number is decimal");
		Equal("0x0000003B", DevBench.FormKey(JsonValue.Create("0000003B")), "a padded 8-digit id is hex");
		Equal("0x00BC614E", DevBench.FormKey(JsonValue.Create("12345678")), "an 8-digit decimal is decimal");
		Equal("0x0000003B", DevBench.FormKey(JsonValue.Create(59)), "a JSON number");
		var s = Setup.Parse(System.Text.Encoding.UTF8.GetPreamble().Concat(System.Text.Encoding.UTF8.GetBytes("{\"schema\":1,\"name\":\"From bytes\"}")).ToArray(), @"C:\x.json");
		Equal("From bytes", s.Name, "a setup read from its bytes (a BOM in front)");
	}

	// the folder an older setup has Landscape Fixer fill first is another profile's output as often as not: it is an old output, off
	// for this profile, and never emptied
	static void T_AnOlderSetupsLandscapeFolderIsAnOldOutput()
	{
		using var f = new FakeMo2();
		string Reads(string a_output, params string[] a_replaces)
		{
			f.WriteSetup(("landscapefixer", new JsonObject { ["output_mod"] = a_output, ["tool_writes"] = "LandscapeFixer Output", ["replaces"] = new JsonArray([.. a_replaces.Select(r => (JsonNode?)r)]) }), ("synthesis", []));
			var set = Setup.Load(f.SetupFile).StepSettings("landscapefixer")!;
			Check(!set.ContainsKey("tool_writes"), "the old setting is gone");
			return string.Join("|", new StepSettings(set).Replaces);
		}
		Equal("LandscapeFixer Output", Reads("LandscapeFixer Output - Test"), "an old output");
		Equal("Snow|LandscapeFixer Output", Reads("LandscapeFixer Output - Test", "Snow"), "behind those it named");
		Equal("landscapefixer output", Reads("LandscapeFixer Output - Test", "landscapefixer output"), "once");
		Equal("", Reads("landscapefixer Output"), "never where it is the output mod itself");
		// a new setup names it as well, but where the output has that very name
		Directory.CreateDirectory(Path.Combine(f.Root, "Tools"));
		var exe = Path.Combine(f.Root, "Tools", "LandscapeFixer.exe");
		File.WriteAllText(exe, "");
		var ini = Path.Combine(f.Instance, "ModOrganizer.ini");
		File.WriteAllText(ini, File.ReadAllText(ini).Replace("size=1\r\n", $"size=2\r\n2\\title=Landscape Fixer\r\n2\\binary={exe.Replace('\\', '/')}\r\n", StringComparison.Ordinal));
		string New(string a_pattern) => string.Join("|", new StepSettings(SetupMaker.Make(f.Exe, f.Instance, "Test", "New", f.Data, a_pattern).StepSettings("landscapefixer")!).Raw.Select(s => s.Key == "replaces" ? "replaces " + s.Value![0] : s.Key));
		Equal("executable|image|output_mod|deadline_min|replaces LandscapeFixer Output", New("{output} - {profile}"), "a new setup");
		Equal("executable|image|output_mod|deadline_min", New("{output}"), "one whose outputs have the plain names");
	}

	// the watch puts a program on record from a thread of its own, whatever the run is doing to the record at that moment
	static void T_AProgramGoesOnRecordWhileTheRunChangesIt()
	{
		using var f = new FakeMo2();
		var j = new Journal { Folder = Path.Combine(f.Data, "Runs", "busy"), Notes = [.. Enumerable.Range(0, 20000).Select(i => "note " + i)] };
		Directory.CreateDirectory(j.Folder);
		using var over = new CancellationTokenSource();
		string[] all = [.. j.Notes];
		var run = Task.Run(() => {
			while (!over.IsCancellationRequested) {
				j.Notes.Add("one more");
				j.Notes.RemoveAt(j.Notes.Count - 1);
				j.Notes.Clear();
				j.Notes.AddRange(all);
				// (Wine cannot stop a thread that never waits, and .NET's memory clean-up would wait for this one without end)
				Thread.Yield();
			}
		});
		for (var pid = 1; pid <= 400; ++pid) {
			j.AddProgram(pid, DateTime.UtcNow, "tool.exe");
		}
		over.Cancel();
		run.Wait();
		j.Save();
		Equal(400, Journal.Load(j.Folder).Programs.Count, "each one is on record");
	}

	// what is moved into the place it is in stays there: each folder would be emptied into itself and deleted
	static void T_AFolderMovedIntoItselfStays()
	{
		using var f = new FakeMo2();
		var mod = Path.Combine(f.Mods, "Output A");
		Directory.CreateDirectory(Path.Combine(mod, "meshes", "landscape"));
		File.WriteAllText(Path.Combine(mod, "meshes", "landscape", "rock.nif"), "x");
		Files.MoveContents(mod, mod.ToUpperInvariant() + "\\");
		Check(File.Exists(Path.Combine(mod, "meshes", "landscape", "rock.nif")) && File.Exists(Path.Combine(mod, "OutA.esp")), "all of it");
	}

	// Picked for what a tool makes, the folder or the mod the tool is in would go into the backup with the tool. And the program file set for
	// Synthesis is looked for like any other
	static void T_AToolIsNeverMovedAwayForItsOutput()
	{
		using var f = new FakeMo2();
		var tools = Path.Combine(f.Root, "Tools");
		var ini = Path.Combine(f.Instance, "ModOrganizer.ini");
		var list = "size=3\r\n";
		foreach (var (i, title, exe) in new[] { (2, "xLODGen", Path.Combine(tools, "xLODGen", "xLODGenx64.exe")), (3, "PGPatcher", Path.Combine(f.Mods, "PGPatcher Tool", "PGPatcher", "PGPatcher.exe")) }) {
			Directory.CreateDirectory(Path.GetDirectoryName(exe)!);
			File.WriteAllText(exe, "");
			list += $"{i}\\title={title}\r\n{i}\\binary={exe.Replace('\\', '/')}\r\n";
		}
		File.WriteAllText(ini, File.ReadAllText(ini).Replace("size=1\r\n", list, StringComparison.Ordinal));
		string Said(string a_step, JsonObject a_settings, string a_word)
		{
			f.WriteSetup((a_step, a_settings));
			return Preflight.Whole(Setup.Load(f.SetupFile)).FirstOrDefault(i => i.Blocking && i.Text.Contains(a_word, StringComparison.Ordinal)) is { } i ? RunnerErrors.Find(i.Text)?.Code ?? "no code" : "";
		}
		string Folder(string a_dir) => Said("xlodgen", new JsonObject { ["executable"] = "xLODGen", ["output_dir"] = a_dir, ["output_mod"] = "Terrain" }, ".exe is in - ");
		Equal("TR-302", Folder(Path.Combine(tools, "xLODGen")), "the tool's folder");
		Equal("TR-302", Folder(tools), "one that holds it");
		Equal("", Folder(Path.Combine(tools, "xLODGen", "Output")), "a folder in the tool's is fine");
		var other = Path.Combine(f.Root, "Other");
		Directory.CreateDirectory(Path.Combine(other, "Some Tool"));
		Equal("", Folder(other), "a folder with no program");
		File.WriteAllText(Path.Combine(other, "Some Tool", "some.exe"), "");
		Equal("TR-302", Folder(other), "a program Mod Organizer does not list");
		string Into(string a_step, string a_exe, string a_mod, bool a_moved = true) => Said(a_step, new JsonObject { ["executable"] = a_exe, ["output_dir"] = other, ["output_mod"] = a_mod, ["into_mod"] = a_moved }, "is the mod its program is in");
		Equal("TR-340", Into("pgpatcher", "PGPatcher", "PGPatcher Tool"), "the mod a tool is in");
		Equal("", Into("pgpatcher", "PGPatcher", "PG Patch") + Into("xlodgen", "PGPatcher", "PGPatcher Tool", false), "another one, and one nothing is moved into");
		Equal("TR-304", Said("synthesis", new JsonObject { ["executable"] = "xLODGen", ["exe_path"] = @"X:\gone\Synthesis.exe", ["output_mod"] = "Synthesis" }, "Synthesis's program is not found"), "Synthesis's program file");
	}

	// A run ended from outside leaves what it started going; its record names each one (number and start time), and the put-back
	// ends exactly those - never a program that is not on record, nor one whose number is somebody else's by now
	static void T_APutBackEndsWhatTheCutOffRunStarted()
	{
		using var f = new FakeMo2();
		f.WriteSetup(("synthesis", []));
		var ctx = StepContext(f, "synthesis");
		using var log = ctx.Log;
		Process Ping() => Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "PING.EXE"), "-n 60 127.0.0.1") { UseShellExecute = false, CreateNoWindow = true })!;
		using var ours = Ping();
		using var theirs = Ping();
		using var endOurs = new StandIn(ours);
		using var endTheirs = new StandIn(theirs);
		var oursAt = Procs.StartTime(ours.Id) ?? throw new InvalidOperationException("the stand-in's start time could not be read");
		var theirsAt = Procs.StartTime(theirs.Id) ?? throw new InvalidOperationException("the stand-in's start time could not be read");
		// what a run puts on record as it starts its programs (the started set tells the record)
		var set = new StartedSet { Recorded = ctx.Journal.AddProgram };
		set.Add(ours.Id);
		Check(Journal.Load(ctx.Journal.Folder).Programs.Any(p => p.Pid == ours.Id && p.StartedUtc == oursAt && p.Image.Equals("PING.EXE", StringComparison.OrdinalIgnoreCase)),
			"a program the run starts is in its record on disk at once, by its number, start time and program");
		// the other one's number on record with another start time: the number is somebody else's by now
		ctx.Journal.AddProgram(theirs.Id, theirsAt.AddSeconds(-30), "PING.EXE");
		// Faster Archives' repacker on record too (a stand-in under its name), its program not read as it went on record: asked again
		// and never ended - a repack cut off leaves archives half written
		var repackDir = Path.Combine(f.Root, "repacker");
		Directory.CreateDirectory(repackDir);
		File.Copy(Path.Combine(Environment.SystemDirectory, "PING.EXE"), Path.Combine(repackDir, FasterArchives.ToolImage));
		using var repacker = Process.Start(new ProcessStartInfo(Path.Combine(repackDir, FasterArchives.ToolImage), "-n 60 127.0.0.1") { UseShellExecute = false, CreateNoWindow = true })!;
		using var endRepacker = new StandIn(repacker);
		ctx.Journal.AddProgram(repacker.Id, Procs.StartTime(repacker.Id) ?? throw new InvalidOperationException("the stand-in's start time could not be read"), "");
		// the game on record (a stand-in under its name): it may be writing a save
		File.Copy(Path.Combine(Environment.SystemDirectory, "PING.EXE"), Path.Combine(repackDir, InGame.GameImage));
		using var game = Process.Start(new ProcessStartInfo(Path.Combine(repackDir, InGame.GameImage), "-n 60 127.0.0.1") { UseShellExecute = false, CreateNoWindow = true })!;
		using var endGame = new StandIn(game);
		ctx.Journal.AddProgram(game.Id, Procs.StartTime(game.Id) ?? throw new InvalidOperationException("the stand-in's start time could not be read"), InGame.GameImage);
		// a Mod Organizer on record (a before-run command started it): it may hold a change of the player's, so the close after this ends it
		File.Copy(Path.Combine(Environment.SystemDirectory, "PING.EXE"), Path.Combine(repackDir, "ModOrganizer.exe"));
		using var manager = Process.Start(new ProcessStartInfo(Path.Combine(repackDir, "ModOrganizer.exe"), "-n 60 127.0.0.1") { UseShellExecute = false, CreateNoWindow = true })!;
		using var endManager = new StandIn(manager);
		ctx.Journal.AddProgram(manager.Id, Procs.StartTime(manager.Id) ?? throw new InvalidOperationException("the stand-in's start time could not be read"), "ModOrganizer.exe");
		set.Release();
		Runner.EndCutOffPrograms(Journal.Load(ctx.Journal.Folder), log);
		Check(!manager.HasExited, "Mod Organizer is left to its own close, never cut off");
		Check(ours.WaitForExit(10_000), "the put-back ends the program the cut-off run started");
		Check(!theirs.HasExited, "and never one whose number is another program's by now");
		Check(!repacker.HasExited, "nor Faster Archives' repacker, on record or not");
		Check(!game.HasExited, "nor the game, which may be writing a save");
		// a program on record with another under it that is not (started after the run was cut off): only the one on record is
		// ended, and the other once it is on record itself
		using var parent = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"), "/d /c \"ping -n 60 127.0.0.1 >nul\"") { UseShellExecute = false, CreateNoWindow = true })!;
		using var endParent = new StandIn(parent);
		var child = 0;
		for (var i = 0; i < 100 && child == 0; ++i) {
			child = Procs.Tree(parent.Id).FirstOrDefault(p => p != parent.Id && Procs.Image(p).Equals("PING.EXE", StringComparison.OrdinalIgnoreCase));
			if (child == 0) {
				Thread.Sleep(50);
			}
		}
		Check(child != 0, "(the stand-in started its child)");
		var childAt = Procs.StartTime(child) ?? throw new InvalidOperationException("the child's start time could not be read");
		try {
			ctx.Journal.AddProgram(parent.Id, Procs.StartTime(parent.Id) ?? throw new InvalidOperationException("the stand-in's start time could not be read"), "cmd.exe");
			Runner.EndCutOffPrograms(Journal.Load(ctx.Journal.Folder), log);
			Check(parent.WaitForExit(10_000), "a program on record is ended");
			Check(Procs.StartTime(child) == childAt, "but alone: one under it that is not on record is never ended");
			// something a tool opened, under a name the run started nothing by, stays the player's (an own program of that name went above:
			// the record is a new one)
			var opened = new Journal { Folder = ctx.Journal.Folder };
			opened.AddProgram(child, childAt, "PING.EXE", false);
			Runner.EndCutOffPrograms(opened, log);
			Check(Procs.StartTime(child) == childAt, "what a tool merely opened is never ended");
			// the same process, known since as one the run started: on record as its own, and kept so whatever a later look says
			opened.AddProgram(child, childAt, "PING.EXE");
			opened.AddProgram(child, childAt, "PING.EXE", false);
			Check(opened.Programs.Single().Own && Journal.Load(ctx.Journal.Folder).Programs.Single().Own, "found under another program first, then the run's own");
			ctx.Journal.AddProgram(child, childAt, "PING.EXE", false);
			Runner.EndCutOffPrograms(Journal.Load(ctx.Journal.Folder), log);
			Check(Procs.StartTime(child) == null, "a child under the name of a program the run started is that tool, and is ended by its own number and start time");
		} finally {
			Procs.KillTree(child, childAt);
		}
	}

	// Settings saved while the main window changed the setup: what Settings changed is written, what the main window did meanwhile
	// stays - a step hidden, deleted, moved or switched - and a change to a step deleted meanwhile goes with it
	static void T_SettingsKeepWhatTheMainWindowChanged()
	{
		JsonObject Step(string a_key, JsonObject? a_settings = null) => new() { ["step"] = a_key, ["on"] = true, ["settings"] = a_settings ?? new JsonObject() };
		var opened = new JsonObject {
			["name"] = "Test", ["keepBackups"] = 5, ["alerts"] = new JsonObject { ["sound"] = true, ["flash"] = false },
			["steps"] = new JsonArray(Step("synthesis"), Step("texgen", new JsonObject { ["deadline_min"] = 30 }), Step("myaddon", new JsonObject { ["file"] = "a.json" }), Step("dyndolod")),
		};
		// in Settings: a run-wide number, one alert, TexGen's limit, the add-on's limit, and DynDOLOD switched off
		var edited = (JsonObject)opened.DeepClone();
		edited["keepBackups"] = 2;
		edited["alerts"]!["sound"] = false;
		edited["steps"]![1]!["settings"]!["deadline_min"] = 45;
		edited["steps"]![2]!["settings"]!["deadline_min"] = 9;
		edited["steps"]![3]!["on"] = false;
		// meanwhile in the main window: Synthesis hidden, the add-on deleted, DynDOLOD moved to the top, a new game ticked, the flash on
		var now = (JsonObject)opened.DeepClone();
		now["steps"]![0]![Setup.HiddenKey] = true;
		var steps = now["steps"]!.AsArray();
		steps.RemoveAt(2);
		var dyn = steps[2]!;
		steps.RemoveAt(2);
		steps.Insert(0, dyn);
		now["newGame"] = true;
		now["alerts"]!["flash"] = true;
		var merged = Setup.MergeEdits(opened, edited, now);
		var keys = merged["steps"]!.AsArray().Select(n => Setup.Str((JsonObject)n!, "step")).ToList();
		Equal("dyndolod,synthesis,texgen", string.Join(",", keys), "the main window's order stands, the deleted add-on stays deleted");
		Check(merged["steps"]![1]![Setup.HiddenKey]?.GetValue<bool>() == true, "the step hidden meanwhile stays hidden");
		Check(merged["steps"]![0]!["on"]?.GetValue<bool>() == false, "Settings' switch reaches DynDOLOD where it stands now");
		Equal(45, merged["steps"]![2]!["settings"]!["deadline_min"]!.GetValue<int>(), "Settings' change to a step is written");
		Equal(2, merged["keepBackups"]!.GetValue<int>(), "and its run-wide one");
		Check(merged["newGame"]?.GetValue<bool>() == true, "a setting only the main window changed stays");
		Check(merged["alerts"]!["sound"]!.GetValue<bool>() == false && merged["alerts"]!["flash"]!.GetValue<bool>(), "inside one setting, each side's own change");
		Check(!merged.ToJsonString().Contains("myaddon", StringComparison.Ordinal), "the change to the add-on deleted meanwhile goes with it");
		// nothing changed in the main window: the save is exactly what Settings holds
		Check(JsonNode.DeepEquals(Setup.MergeEdits(opened, edited, (JsonObject)opened.DeepClone()), edited), "with nothing changed meanwhile, what Settings holds is saved as it is");
		// a step listed twice: the second one's change reaches the second one
		var twice = new JsonObject { ["steps"] = new JsonArray(Step("pandora"), Step("pandora")) };
		var twiceEdited = (JsonObject)twice.DeepClone();
		twiceEdited["steps"]![1]!["on"] = false;
		var twiceNow = (JsonObject)twice.DeepClone();
		twiceNow["steps"]![0]![Setup.HiddenKey] = true;
		var both = Setup.MergeEdits(twice, twiceEdited, twiceNow)["steps"]!.AsArray();
		Check(both[0]![Setup.HiddenKey]?.GetValue<bool>() == true && both[0]!["on"]!.GetValue<bool>() && both[1]!["on"]!.GetValue<bool>() == false, "a step listed twice: each entry keeps its own changes");
		// ... and one moved in the main window meanwhile is found again by what it held
		var apart = (JsonObject)twice.DeepClone();
		apart["steps"]![1]![Setup.HiddenKey] = true;
		var apartEdited = (JsonObject)apart.DeepClone();
		apartEdited["steps"]![0]!["on"] = false;
		var moved = new JsonObject { ["steps"] = new JsonArray(apart["steps"]![1]!.DeepClone(), apart["steps"]![0]!.DeepClone()) };
		var after = Setup.MergeEdits(apart, apartEdited, moved)["steps"]!.AsArray();
		Check(after[0]!["on"]!.GetValue<bool>() && after[1]!["on"]!.GetValue<bool>() == false, "the change reaches the row it was made on, wherever it stands now");
	}

	// a tick is told from an empty box in every look Windows gives them
	static void T_CheckBoxPixels()
	{
		// one row of a list, 40 x 15: a box of 13 at its start in its frame, a_inside drawn in it, and the row's words after it
		static Picture Row(int a_back, int a_frame, int a_box, Func<int, int, int?>? a_inside = null)
		{
			var px = new int[40 * 15];
			for (var y = 0; y < 15; ++y) {
				for (var x = 0; x < 40; ++x) {
					var (bx, by) = (x - 1, y - 1);
					var inBox = bx is >= 0 and < 13 && by is >= 0 and < 13;
					px[y * 40 + x] = !inBox ? x > 16 && (x + y) % 3 == 0 ? a_frame : a_back : bx is 0 or 12 || by is 0 or 12 ? a_frame : a_inside?.Invoke(bx, by) ?? a_box;
				}
			}
			return new Picture(40, 15, px);
		}
		const int White = 0xFFFFFF, Black = 0x000000, Grey = 0x7A7574, Blue = 0x2060E0, Dark = 0x202020, Light = 0xF3F3F3;
		// a tick mark, two points thick
		static bool Mark(int x, int y) => (x is >= 3 and <= 5 && y - x is 3 or 4) || (x is >= 5 and <= 10 && x + y is 13 or 14);
		bool Ticked(Picture a_row) => CheckList.IsTicked(a_row, 0, 7);
		Check(Ticked(Row(White, Blue, Blue, (x, y) => Mark(x, y) ? White : null)), "Windows 11: filled with the accent color");
		Check(!Ticked(Row(White, 0x8A8A8A, Light)), "and empty");
		Check(Ticked(Row(White, 0x333333, White, (x, y) => Mark(x, y) ? 0x333333 : null)), "Windows 10: a dark tick on white");
		Check(!Ticked(Row(White, 0x333333, White)), "and empty");
		Check(Ticked(Row(White, Grey, Grey, (x, y) => Mark(x, y) ? White : null)), "a grey accent color");
		Check(Ticked(Row(Dark, 0xA0A0A0, Dark, (x, y) => Mark(x, y) ? 0xE0E0E0 : null)), "a dark look");
		Check(!Ticked(Row(Dark, 0xA0A0A0, Dark)), "and empty");
		Check(Ticked(Row(Black, White, Black, (x, y) => Mark(x, y) ? White : null)) && !Ticked(Row(Black, White, Black)), "high contrast");
		Check(!Ticked(Row(White, 0x333333, White, (_, y) => 0xF8F8F8 - y * 0x020202)), "a soft shade in an empty box is no tick");
		// a list that draws its boxes a little off
		foreach (var off in new[] { -2, -1, 1, 2 }) {
			Check(CheckList.IsTicked(Row(White, 0x333333, White, (x, y) => Mark(x, y) ? 0x333333 : null), off, 7), "a tick drawn " + off + " off");
			Check(!CheckList.IsTicked(Row(White, 0x333333, White), off, 7), "an empty box drawn " + off + " off");
		}
		// the rows of the real xLODGen (4.1.5, Windows 11, read off its list): a box of 11 five points in, its frame 160, its inside 243,
		// filled with the accent and a white mark when it is ticked
		static Picture RealRow(bool a_ticked)
		{
			var px = Enumerable.Repeat(White, 40 * 15).ToArray();
			for (var y = 2; y < 13; ++y) {
				for (var x = 5; x < 16; ++x) {
					var (bx, by) = (x - 5, y - 2);
					px[y * 40 + x] = bx is 0 or 10 || by is 0 or 10 ? 0xA0A0A0 : !a_ticked ? 0xF3F3F3 : (bx is >= 2 and <= 4 && by - bx is 3) || (bx is >= 4 and <= 8 && bx + by is 11) ? White : 0x005FB8;
				}
			}
			for (var x = 18; x < 40; x += 3) {
				px[7 * 40 + x] = Black;
			}
			return new Picture(40, 15, px);
		}
		Check(CheckList.IsTicked(RealRow(true), 0, 7), "xLODGen's own list, a ticked world");
		Check(!CheckList.IsTicked(RealRow(false), 0, 7), "and one that is not: its box's frame is no tick");
		// a grey accent: the same box in no color at all, on a white list and on a dark one - ticked by its fill, empty by its
		// border alone, the check mark across the fill left uncounted
		static Picture GreyRow(int a_back, int a_border, int a_fill, int a_mark)
		{
			static int Grey(int a_v) => unchecked((int)0xFF000000) | a_v << 16 | a_v << 8 | a_v;
			var row = Enumerable.Repeat(Grey(a_back), 20 * 9).ToArray();
			for (var y = 2; y < 8; ++y) {
				for (var x = 3; x < 15; ++x) {
					row[y * 20 + x] = Grey(x is 3 or 14 ? a_border : x is 7 or 8 ? a_mark : a_fill);
				}
			}
			return new Picture(20, 9, row);
		}
		Check(CheckList.IsTicked(GreyRow(255, 96, 96, 255), 0, 5), "a grey accent's filled box is ticked");
		Check(!CheckList.IsTicked(GreyRow(255, 96, 245, 245), 0, 5), "its empty box is not, for all its border");
		Check(CheckList.IsTicked(GreyRow(32, 150, 170, 20), 0, 5), "a dark list's filled box is ticked");
		Check(!CheckList.IsTicked(GreyRow(32, 150, 45, 45), 0, 5), "and its empty one is not");
		// a time or a size is never broken in two, in English or in a shipped language's units; a word that only begins like one is left
		var nb = "\u00A0";
		Equal("1" + nb + "h" + nb + "27" + nb + "min, 3.6" + nb + "GB", ToolRunner.App.MainViewModel.Kept("1 h 27 min, 3.6 GB"), "English");
		Equal("1" + nb + "godz." + nb + "27" + nb + "min", ToolRunner.App.MainViewModel.Kept("1 godz. 27 min"), "Polish");
		Equal("28" + nb + "мин", ToolRunner.App.MainViewModel.Kept("28 мин"), "Russian");
		var wj = "\u2060";
		Equal("問題のため1" + nb + "時" + wj + "間" + nb + "27" + nb + "分で停止しました", ToolRunner.App.MainViewModel.Kept("問題のため1 時間 27 分で停止しました"), "Japanese, the next word right behind it");
		Equal("1" + nb + "小" + wj + "时" + nb + "27" + nb + "分" + wj + "钟 后", ToolRunner.App.MainViewModel.Kept("1 小时 27 分钟 后"), "Chinese");
		Equal("時間がかかったもの", ToolRunner.App.MainViewModel.Kept("時間がかかったもの"), "the same word with no number before it");
		Equal("2 steps, 3 sizes", ToolRunner.App.MainViewModel.Kept("2 steps, 3 sizes"), "no unit inside a word");
	}
}
