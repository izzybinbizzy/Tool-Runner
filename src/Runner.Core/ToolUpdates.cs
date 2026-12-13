using System.Diagnostics;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace ToolRunner;

// Is a tool newer on its own page than the player's copy? Asked only when the player presses the button - never in the
// background. The player's version: MO2's own record of the mod the tool is installed in (meta.ini), else the program's file
// version. The newest: Nexus (its public GraphQL, no key) or GitHub's latest release. A download is the page itself, opened in
// the player's browser - the download stays theirs (Nexus's Mod Manager Download button).
public static partial class ToolUpdates
{
	public sealed record Source(string? NexusId, string? GitHub, string Page);

	// the tools a step runs, by step (a setup may name its own: "nexus_id" in the step's settings)
	public static readonly Dictionary<string, Source> Known = new(StringComparer.Ordinal) {
		["dyndolod"] = new("68518", null, "https://www.nexusmods.com/skyrimspecialedition/mods/68518?tab=files"),
		["texgen"] = new("68518", null, "https://www.nexusmods.com/skyrimspecialedition/mods/68518?tab=files"),
		["treelodgen"] = new("195679", null, "https://www.nexusmods.com/skyrimspecialedition/mods/195679?tab=files"),
		["pgpatcher"] = new("120946", null, "https://www.nexusmods.com/skyrimspecialedition/mods/120946?tab=files"),
		["pandora"] = new("133232", null, "https://www.nexusmods.com/skyrimspecialedition/mods/133232?tab=files"),
		["nemesis"] = new("60033", null, "https://www.nexusmods.com/skyrimspecialedition/mods/60033?tab=files"),
		["landscapefixer"] = new("198142", null, "https://www.nexusmods.com/skyrimspecialedition/mods/198142?tab=files"),
		["acmos"] = new("79205", null, "https://www.nexusmods.com/skyrimspecialedition/mods/79205?tab=files"),
		["grass"] = new("194151", null, "https://www.nexusmods.com/skyrimspecialedition/mods/194151?tab=files"),
		["anvillod"] = new("194477", null, "https://www.nexusmods.com/skyrimspecialedition/mods/194477?tab=files"),
		["synthesis"] = new(null, "Mutagen-Modding/Synthesis", "https://github.com/Mutagen-Modding/Synthesis/releases"),
	};

	// Tools = how many steps' tools the row names (TexGen and DynDOLOD share one download, so one row)
	public sealed record Result(string Step, string Tool, string Yours, string Newest, bool Newer, string Page, string? Problem, int Tools = 1);

	// the line under the rows: every tool a row names is counted, and a row that could not be asked never counts as up to date
	const string NewerText = "{0} tool(s) have a newer version - download it from its page (Mod Manager Download), then open the tool once and set it up again.";
	const string NotCheckedText = "{0} tool(s) could not be checked - see their rows; the others are up to date.";
	const string UpToDateText = "Every tool is up to date.";

	// every text the summary can be (the window says each in its own language)
	public static IReadOnlyList<string> SummaryTexts => [NewerText, NotCheckedText, UpToDateText];

	// the summary as a text with a place for its number (no number: every tool is up to date)
	public static (string Text, int? Count) SummaryParts(IReadOnlyCollection<Result> a_res)
	{
		var newer = a_res.Where(r => r.Newer).Sum(r => r.Tools);
		var notChecked = a_res.Where(r => r.Problem != null).Sum(r => r.Tools);
		return newer > 0 ? (NewerText, newer) : notChecked > 0 ? (NotCheckedText, notChecked) : (UpToDateText, null);
	}

	public static string Summary(IReadOnlyCollection<Result> a_res)
	{
		var (text, count) = SummaryParts(a_res);
		return count is { } n ? text.Replace("{0}", n.ToString(InvariantCulture), StringComparison.Ordinal) : text;
	}

	// the player's copy of a step's tool: its program file and the version read off it (or off its MO2 mod's meta.ini)
	public static (string? Exe, string Version) Yours(Mo2Instance a_mo2, StepSettings a_s)
	{
		var exe = a_s.Str("exe") ?? a_s.Str("fasterngio_exe") ?? a_mo2.Executable(a_s.Str("executable") ?? "")?.Binary;
		if (string.IsNullOrEmpty(exe) || !File.Exists(exe)) {
			return (null, "");
		}
		// Java's own version says nothing of the program it runs, and a version that cannot be read stops nothing: it is only not known
		if (Mo2Control.IsJava(Path.GetFileName(exe))) {
			return (exe, "");
		}
		try {
			return (exe, VersionOf(a_mo2, exe));
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			return (exe, "");
		}
	}

	static string VersionOf(Mo2Instance a_mo2, string exe)
	{
		// a tool installed as a Mod Organizer mod: MO2's own record of the version it installed
		if (Files.IsUnder(exe, a_mo2.ModsDir)) {
			var modDir = Path.Combine(a_mo2.ModsDir, Path.GetRelativePath(a_mo2.ModsDir, exe).Split(Path.DirectorySeparatorChar)[0]);
			var meta = Path.Combine(modDir, "meta.ini");
			if (File.Exists(meta) && Files.ReadSharedText(meta).Split('\n').Select(l => l.Trim())
				    .FirstOrDefault(l => l.StartsWith("version=", StringComparison.OrdinalIgnoreCase)) is { } v && v.Length > "version=".Length) {
				return v["version=".Length..];
			}
		}
		var info = FileVersionInfo.GetVersionInfo(exe);
		return info.FileVersion ?? info.ProductVersion ?? "";
	}

	[GeneratedRegex(@"\d+")]
	private static partial Regex Numbers();

	// a value with at least one number in it ("unknown" and "" have none)
	public static bool HasVersion(string a_v) => Numbers().IsMatch(a_v);

	static List<int> Parts(string a_v) => TrimZeros(Numbers().Matches(a_v).Select(m => int.TryParse(m.Value, out var n) ? n : 0).ToList());

	static List<int> TrimZeros(List<int> a_l)
	{
		while (a_l.Count > 1 && a_l[^1] == 0) {
			a_l.RemoveAt(a_l.Count - 1);
		}
		return a_l;
	}

	// is "newest" newer than "yours"? Versions are written many ways ("2.3.1.0" / "2.3.1", "3.0.0.217" / "Alpha-217"): equal
	// numbers count as the same; a page that shows one number alone is held against the program's last number; else the
	// numbers compare left to right. Unsure (no numbers) = not called newer.
	public static bool IsNewer(string a_yours, string a_newest)
	{
		var y = Parts(a_yours);
		var n = Parts(a_newest);
		if (y.Count == 0 || n.Count == 0 || y.SequenceEqual(n)) {
			return false;
		}
		// One number on the page ("Alpha-218") against a full version: the last part decides. Only for a page version written
		// as one number, never one shortened by its zeros ("2.0") - and never for two numbers or more: "1.2" ends "1.1.2"
		// and is still the newer version
		if (n.Count == 1 && y.Count > 1 && Numbers().Count(a_newest) == 1) {
			return n[0] > y[^1];
		}
		for (var i = 0; i < Math.Max(y.Count, n.Count); ++i) {
			var a = i < y.Count ? y[i] : 0;
			var b = i < n.Count ? n[i] : 0;
			if (a != b) {
				return b > a;
			}
		}
		return false;
	}

	// one client for the program's life (a client per check leaves its sockets waiting for minutes - the classic exhaustion), its
	// connections renewed every few minutes (a changed DNS answer is followed), an answer bigger than 1 MB refused (a page's
	// version is a few hundred bytes; nothing far off may fill memory), and named by the program's own name
	static readonly HttpClient Http = MakeClient();

	static HttpClient MakeClient()
	{
		// the client owns its handler (disposeHandler) and both live as long as the program
#pragma warning disable CA2000
		var c = new HttpClient(new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(5), AutomaticDecompression = System.Net.DecompressionMethods.All }, true) {
			Timeout = TimeSpan.FromSeconds(20), MaxResponseContentBufferSize = 1024 * 1024,
		};
#pragma warning restore CA2000
		c.DefaultRequestHeaders.UserAgent.ParseAdd("Tool-Runner/" + (typeof(ToolUpdates).Assembly.GetName().Version?.ToString(2) ?? "1.0"));
		return c;
	}

	public static async Task<List<Result>> Check(Setup a_setup, Mo2Instance a_mo2, CancellationToken a_ct)
	{
		var http = Http;
		var outList = new List<Result>();
		foreach (var step in a_setup.EnabledSteps) {
			var s = new StepSettings(step.Settings);
			var src = s.Str("nexus_id") is { } id ? new Source(id, null, $"https://www.nexusmods.com/skyrimspecialedition/mods/{id}?tab=files") :
				Known.GetValueOrDefault(step.Key);
			if (src == null) {
				continue;
			}
			var (exe, yours) = Yours(a_mo2, s);
			var tool = StepCatalog.Name(step.Key);
			// two steps of one download (TexGen and DynDOLOD): one row naming both
			var same = outList.FindIndex(r => r.Page == src.Page && r.Yours == (yours == "" ? "?" : yours));
			if (same >= 0) {
				outList[same] = outList[same] with { Tool = outList[same].Tool + " / " + tool, Tools = outList[same].Tools + 1 };
				continue;
			}
			try {
				// never back on the caller's thread (a window thread that waits on this would deadlock)
				var newest = src.NexusId != null ? await Nexus(http, src.NexusId, a_ct).ConfigureAwait(false) : await GitHub(http, src.GitHub!, a_ct).ConfigureAwait(false);
				outList.Add(new Result(step.Key, tool, yours == "" ? "?" : yours, newest, exe != null && yours != "" && IsNewer(yours, newest), src.Page,
					exe == null ? "its program was not found" : yours == "" ? "its version could not be read" : null));
				// (NotSupported: an answer that is no JSON at all - the sign-in page a hotel's or a school's network puts in front of every address)
				// (IOException: an answer cut off while it was read - the connection went after its headers had come)
			} catch (Exception e) when (e is HttpRequestException or IOException or TaskCanceledException or System.Text.Json.JsonException or InvalidOperationException or NotSupportedException) {
				// (an unread version is "?" here too: the next step of the same download is folded into this row by it)
				outList.Add(new Result(step.Key, tool, yours == "" ? "?" : yours, "", false, src.Page, "could not ask its page: " + e.Message));
			}
		}
		return outList;
	}

	static async Task<string> Nexus(HttpClient a_http, string a_id, CancellationToken a_ct)
	{
		// a setup's own "nexus_id" may be anything the player typed: a bad one is that tool's problem, not the whole check's
		if (!int.TryParse(a_id, System.Globalization.NumberStyles.None, InvariantCulture, out var modId) || modId <= 0) {
			throw new InvalidOperationException($"\"{a_id}\" is not a Nexus mod number");
		}
		var query = new JsonObject {
			["query"] = "query($ids: [CompositeDomainWithIdInput!]!) { legacyModsByDomain(ids: $ids) { nodes { modId version } } }",
			["variables"] = new JsonObject { ["ids"] = new JsonArray(new JsonObject { ["gameDomain"] = "skyrimspecialedition", ["modId"] = modId }) },
		};
		using var r = await a_http.PostAsJsonAsync("https://api.nexusmods.com/v2/graphql", query, a_ct).ConfigureAwait(false);
		r.EnsureSuccessStatusCode();
		var o = await r.Content.ReadFromJsonAsync<JsonObject>(a_ct).ConfigureAwait(false);
		// a mod number Nexus does not know answers with no nodes at all (an index into them would end the whole check); a service
		// error answers with its own "errors" - said as that, never as a missing mod
		var nodes = o?["data"]?["legacyModsByDomain"]?["nodes"] as JsonArray;
		if (nodes is not { Count: > 0 }) {
			var errors = o?["errors"] as JsonArray;
			var detail = errors is { Count: > 0 } ? errors[0]?["message"]?.ToString() : null;
			throw new InvalidOperationException(detail != null ? "Nexus error: " + detail : $"Nexus has no mod {modId}");
		}
		return nodes[0]?["version"]?.ToString() ?? throw new InvalidOperationException($"Nexus gave no version for mod {modId}");
	}

	// the newest version published on a Nexus page, else a GitHub repository's latest release (the program's own notice uses it)
	public static Task<string> Newest(string? a_nexusId, string? a_gitHub, CancellationToken a_ct) =>
		a_nexusId != null ? Nexus(Http, a_nexusId, a_ct) :
		a_gitHub != null ? GitHub(Http, a_gitHub, a_ct) :
		throw new InvalidOperationException("no page to read the version from");

	static async Task<string> GitHub(HttpClient a_http, string a_repo, CancellationToken a_ct)
	{
		var o = await a_http.GetFromJsonAsync<JsonObject>($"https://api.github.com/repos/{a_repo}/releases/latest", a_ct).ConfigureAwait(false);
		return o?["tag_name"]?.ToString() ?? throw new InvalidOperationException("GitHub gave no release");
	}

	// a repository's latest release as GitHub describes it: its tag and its files (the program's own download reads it)
	public static Task<JsonObject?> GitHubRelease(string a_repo, CancellationToken a_ct) =>
		Http.GetFromJsonAsync<JsonObject>($"https://api.github.com/repos/{a_repo}/releases/latest", a_ct);

	// A download's limits: the client's own 20 s covers only the wait for an answer's headers, never the file that follows - a
	// server that sends its headers and then nothing would hold the download for good. So the whole of it has a deadline, and
	// a stretch with no byte coming ends it sooner (the offline tests shorten both).
	public static TimeSpan FetchDeadline { get; set; } = TimeSpan.FromMinutes(15);
	public static TimeSpan FetchQuiet { get; set; } = TimeSpan.FromSeconds(60);

	// A file fetched into a_to as it comes: never held in memory (the client's 1 MB limit is for answers it reads whole), and
	// never more than a_max bytes of it. a_progress hears how many bytes have come so far.
	public static async Task Fetch(string a_url, Stream a_to, long a_max, IProgress<long>? a_progress, CancellationToken a_ct)
	{
		using var whole = CancellationTokenSource.CreateLinkedTokenSource(a_ct);
		whole.CancelAfter(FetchDeadline);
		try {
			using var r = await Http.GetAsync(a_url, HttpCompletionOption.ResponseHeadersRead, whole.Token).ConfigureAwait(false);
			r.EnsureSuccessStatusCode();
			var from = await r.Content.ReadAsStreamAsync(whole.Token).ConfigureAwait(false);
			await using (from.ConfigureAwait(false)) {
				await CopyWatched(from, a_to, a_max, a_progress, whole.Token).ConfigureAwait(false);
			}
		} catch (OperationCanceledException e) when (!a_ct.IsCancellationRequested && whole.IsCancellationRequested) {
			throw new HttpRequestException($"the download did not finish in {FetchDeadline.TotalMinutes:0} minutes", e);
		}
	}

	// Copy, ended when no byte has come for FetchQuiet (said as the download having stopped); the caller's own cancel stays its own
	public static async Task CopyWatched(Stream a_from, Stream a_to, long a_max, IProgress<long>? a_progress, CancellationToken a_ct)
	{
		using var quiet = CancellationTokenSource.CreateLinkedTokenSource(a_ct);
		quiet.CancelAfter(FetchQuiet);
		var heard = new Heard(n => {
			quiet.CancelAfter(FetchQuiet);
			a_progress?.Report(n);
		});
		try {
			await Copy(a_from, a_to, a_max, heard, quiet.Token).ConfigureAwait(false);
		} catch (OperationCanceledException e) when (!a_ct.IsCancellationRequested && quiet.IsCancellationRequested) {
			throw new HttpRequestException($"the download stopped: nothing came for {FetchQuiet.TotalSeconds:0} seconds", e);
		}
	}

	// told at once on the copying thread (System.Progress would post it to a thread of its own, too late to hold a quiet stretch off)
	sealed class Heard(Action<long> a_heard) : IProgress<long>
	{
		public void Report(long a_value) => a_heard(a_value);
	}

	// the same for any stream (the offline tests hand in a file's)
	public static async Task Copy(Stream a_from, Stream a_to, long a_max, IProgress<long>? a_progress, CancellationToken a_ct)
	{
		var buffer = new byte[81920];
		long total = 0;
		int n;
		while ((n = await a_from.ReadAsync(buffer, a_ct).ConfigureAwait(false)) > 0) {
			total += n;
			if (total > a_max) {
				throw new InvalidOperationException($"the download is bigger than {a_max / (1024 * 1024)} MB - more than it can be");
			}
			await a_to.WriteAsync(buffer.AsMemory(0, n), a_ct).ConfigureAwait(false);
			a_progress?.Report(total);
		}
	}
}
