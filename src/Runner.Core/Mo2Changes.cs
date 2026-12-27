// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace ToolRunner;

// What Mod Organizer changed: every profile's left pane (modlist.txt) and the mods folder are kept as a look in the runner's data
// folder, and the next look is compared with it - mods added to or removed from MO2, and per profile a mod added, removed,
// ticked, unticked or moved (within its section or to another), and a mod installed over with another download. Separators and MO2's own "*" lines (the base game, Creation
// Club) are not mods. The same change in several profiles is one row naming them. A run looks before it starts (what changed
// outside the runner) and after it ends (what the run changed); the window looks when its view opens.
public static class Mo2Changes
{
	public sealed record PaneMod(string Name, bool On, string Section);

	// Profiles empty = Mod Organizer itself (its mods folder)
	public sealed record Change(DateTime When, string Who, string Mod, string What, IReadOnlyList<string> Profiles);

	public sealed class Look
	{
		public DateTime Taken { get; init; }
		public DateTime Since { get; set; }
		public SortedSet<string> Mods { get; } = new(StringComparer.OrdinalIgnoreCase);
		public Dictionary<string, List<PaneMod>> Profiles { get; } = new(StringComparer.OrdinalIgnoreCase);
		// the download each mod was installed from ("" = Mod Organizer names none), and its folder's time as that was read
		public Dictionary<string, (long Stamp, string Download)> Installed { get; } = new(StringComparer.OrdinalIgnoreCase);
	}

	// The download a mod was installed from, as Mod Organizer wrote it into the mod's meta.ini. Every install writes it there, also one
	// over a mod that is there (Replace, Merge: its installationmanager.cpp). The version beside it is no sign of an update: Mod Organizer
	// writes that anew in its own spelling, and a player may set it by hand
	static string DownloadOf(string a_modDir)
	{
		try {
			var line = Files.ReadSharedText(Path.Combine(a_modDir, "meta.ini")).Split('\n').Select(l => l.Trim())
				.FirstOrDefault(l => l.StartsWith("installationFile=", StringComparison.OrdinalIgnoreCase));
			// (with its folder or without one: the same download)
			return line == null ? "" : line["installationFile=".Length..].Trim().Trim('"').Replace(@"\\", "/", StringComparison.Ordinal).Split('/')[^1];
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			return "";
		}
	}

	// Every mod's download. A folder whose time has not changed since a_last is as it was then, and its file is not read again: thousands
	// of them at every look would take a slow disk minutes
	static void ReadInstalled(Look a_look, string a_modsDir, Look? a_last)
	{
		foreach (var d in new DirectoryInfo(a_modsDir).EnumerateDirectories().Where(d => !IsSeparator(d.Name))) {
			var stamp = d.LastWriteTimeUtc.Ticks;
			(long Stamp, string Download) had = (0, "");
			if (a_last?.Installed.TryGetValue(d.Name, out had) == true && had.Stamp == stamp) {
				a_look.Installed[d.Name] = had;
				continue;
			}
			var download = DownloadOf(d.FullName);
			// (none where there was one: Mod Organizer is in the middle of replacing it, or its file is held. What was known stays,
			// and it is read again at the next look: "none" in its place would hide the update after it)
			a_look.Installed[d.Name] = download == "" && had.Download != "" ? (0, had.Download) : (stamp, download);
		}
	}

	// the mods installed over with another download since a_old (one that no look knew the download of says nothing)
	static List<(string Mod, string What)> Updated(Look a_old, Look a_new) =>
		[.. a_new.Installed.Where(m => m.Value.Download != "" && a_old.Installed.TryGetValue(m.Key, out var was) && was.Download != "" && !Names.Equals(was.Download, m.Value.Download))
			.OrderBy(m => m.Key, Names).Select(m => (m.Key, Reasons.Of(Reasons.Updated, m.Value.Download)))];

	public const string Outside = "outside the runner";
	public const int KeepRows = 10_000;
	static readonly StringComparer Names = StringComparer.OrdinalIgnoreCase;

	// one folder per MO2 instance (two setups of one instance share it): its folder name and a short hash of its ini's path
	public static string Dir(string a_dataDir, Mo2Instance a_mo2)
	{
		var ini = Path.GetFullPath(a_mo2.IniPath).ToUpperInvariant();
		var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(ini)))[..8].ToLowerInvariant();
		var name = Path.GetFileName(Path.GetDirectoryName(Path.GetFullPath(a_mo2.IniPath))) ?? "MO2";
		name = string.Concat(name.Select(c => Path.GetInvalidFileNameChars().Contains(c) || c == '_' ? '-' : c)).Trim();
		return Path.Combine(a_dataDir, "MO2 Changes", $"{name} {hash}");
	}

	public static bool IsSeparator(string a_name) => a_name.EndsWith("_separator", StringComparison.OrdinalIgnoreCase);

	public static string Where(string a_section) => a_section == "" ? Reasons.NoSection : a_section;

	// modlist.txt -> its mods top-down as MO2's left pane shows them (the file lists them bottom-up), each with the separator
	// it sits under
	public static List<PaneMod> Pane(IEnumerable<string> a_lines)
	{
		var pane = new List<PaneMod>();
		var section = "";
		// (a name listed twice counts where the file names it first: Mod Organizer reads it so, and leaves the other out at its next write)
		foreach (var (sign, name) in Profile.Mods(a_lines).DistinctBy(m => m.Name, Names).Where(m => m.Sign != '*').Reverse()) {
			if (IsSeparator(name)) {
				section = name[..^"_separator".Length];
			} else {
				pane.Add(new PaneMod(name, sign == '+', section));
			}
		}
		return pane;
	}

	// a_last: the look before, for what need not be read again
	public static Look Take(Mo2Instance a_mo2, DateTime? a_now = null, Look? a_last = null)
	{
		var look = new Look { Taken = a_now ?? DateTime.Now };
		if (Directory.Exists(a_mo2.ModsDir)) {
			foreach (var d in Directory.EnumerateDirectories(a_mo2.ModsDir)) {
				var n = Path.GetFileName(d);
				if (!IsSeparator(n)) {
					look.Mods.Add(n);
				}
			}
			ReadInstalled(look, a_mo2.ModsDir, a_last);
		}
		foreach (var p in a_mo2.Profiles()) {
			var file = Path.Combine(a_mo2.ProfileDir(p), "modlist.txt");
			if (File.Exists(file)) {
				look.Profiles[p] = Pane(Files.DecodeText(ReadWhole(file, p)).Split('\n'));
			}
		}
		look.Since = look.Taken;
		return look;
	}

	// a mod list read while something rewrites it would report its missing mods as removed (and the next look as added): it
	// counts only when two reads in a row agree and it is not empty (MO2 always writes its first line) - else no look at all
	public static TimeSpan BetweenReads { get; set; } = TimeSpan.FromMilliseconds(60);

	// the offline tests' writer, once the first read is made
	public static Action? AfterFirstRead { get; set; }

	public static byte[] ReadWhole(string a_file, string a_profile)
	{
		var last = Files.ReadShared(a_file);
		AfterFirstRead?.Invoke();
		for (var i = 0; i < 5; ++i) {
			// (time between the first two reads as well: a list its writer is half way through reads the same twice at once)
			Thread.Sleep(i == 0 ? BetweenReads : TimeSpan.FromMilliseconds(200));
			var again = Files.ReadShared(a_file);
			if (again.AsSpan().SequenceEqual(last) && again.Length > 0) {
				return again;
			}
			last = again;
		}
		throw new IOException($"profile {a_profile}'s mod list was being changed (or was empty) while it was read - nothing noted this time");
	}

	// one profile's pane before and now -> (mod, what changed)
	public static List<(string Mod, string What)> Compare(IReadOnlyList<PaneMod> a_before, IReadOnlyList<PaneMod> a_now)
	{
		// (a look kept by an older version can name a mod twice: once is enough)
		static (List<PaneMod> List, Dictionary<string, PaneMod> ByName) Once(IReadOnlyList<PaneMod> a_pane)
		{
			var byName = new Dictionary<string, PaneMod>(Names);
			return (a_pane.Where(m => byName.TryAdd(m.Name, m)).ToList(), byName);
		}
		var (before, was) = Once(a_before);
		var (after, now) = Once(a_now);
		var rows = new List<(string, string)>();
		foreach (var m in after.Where(m => !was.ContainsKey(m.Name))) {
			rows.Add((m.Name, Reasons.Of(m.On ? Reasons.AddedOn : Reasons.AddedOff, Where(m.Section))));
		}
		foreach (var m in before.Where(m => !now.ContainsKey(m.Name))) {
			rows.Add((m.Name, Reasons.Of(Reasons.Removed, Where(m.Section))));
		}
		foreach (var m in after.Where(m => was.TryGetValue(m.Name, out var w) && w.On != m.On)) {
			rows.Add((m.Name, m.On ? Reasons.Ticked : Reasons.Unticked));
		}
		// a separator moved past mods changes their section, not their place among the other mods: only a mod whose place
		// changed counts as moved
		var kept = before.Where(m => now.ContainsKey(m.Name)).Select(m => m.Name).ToList();
		var order = after.Where(m => was.ContainsKey(m.Name)).Select(m => m.Name).ToList();
		var stayed = Stayed(kept, order);
		foreach (var n in order.Where(n => !stayed.Contains(n))) {
			var (from, to) = (was[n].Section, now[n].Section);
			rows.Add((n, from == to ? Reasons.Of(Reasons.MovedWithin, Where(to)) : Reasons.Of(Reasons.MovedTo, Where(from), Where(to))));
		}
		return rows;
	}

	// the mods that kept their place: the longest list of them that is in the same order before and now (both lists hold the
	// same names once each) - the fewest mods named as moved
	static HashSet<string> Stayed(List<string> a_before, List<string> a_now)
	{
		var pos = new Dictionary<string, int>(Names);
		for (var i = 0; i < a_before.Count; ++i) {
			pos[a_before[i]] = i;
		}
		var seq = a_now.Select(n => pos[n]).ToArray();
		// the longest rising run of old places, built by binary search, each entry linked back to rebuild it
		var ends = new List<int>();
		var back = new int[seq.Length];
		for (var i = 0; i < seq.Length; ++i) {
			int lo = 0, hi = ends.Count;
			while (lo < hi) {
				var mid = (lo + hi) / 2;
				if (seq[ends[mid]] < seq[i]) {
					lo = mid + 1;
				} else {
					hi = mid;
				}
			}
			back[i] = lo > 0 ? ends[lo - 1] : -1;
			if (lo == ends.Count) {
				ends.Add(i);
			} else {
				ends[lo] = i;
			}
		}
		var stayed = new HashSet<string>(Names);
		for (var k = ends.Count > 0 ? ends[^1] : -1; k >= 0; k = back[k]) {
			stayed.Add(a_now[k]);
		}
		return stayed;
	}

	public static List<Change> Between(Look a_old, Look a_new, string a_who)
	{
		var when = a_new.Taken;
		var rows = new List<Change>();
		rows.AddRange(a_new.Mods.Where(m => !a_old.Mods.Contains(m)).Select(m => new Change(when, a_who, m, "added to Mod Organizer", [])));
		rows.AddRange(a_old.Mods.Where(m => !a_new.Mods.Contains(m)).Select(m => new Change(when, a_who, m, "removed from Mod Organizer", [])));
		rows.AddRange(a_new.Profiles.Keys.Where(p => !a_old.Profiles.ContainsKey(p)).Order(Names).Select(p => new Change(when, a_who, p, "profile added", [p])));
		rows.AddRange(a_old.Profiles.Keys.Where(p => !a_new.Profiles.ContainsKey(p)).Order(Names).Select(p => new Change(when, a_who, p, "profile removed", [p])));
		// (in the profiles that have it ticked: the others do not read it)
		rows.AddRange(Updated(a_old, a_new).Select(u => new Change(when, a_who, u.Mod, u.What,
			[.. a_new.Profiles.Where(p => p.Value.Any(m => m.On && Names.Equals(m.Name, u.Mod))).Select(p => p.Key).Order(Names)])));
		// a mod spelt "PG Patch" in one profile and "PG patch" in another is one mod (one row, the first spelling)
		var grouped = new Dictionary<(string Mod, string What), List<string>>(new ModAndWhat());
		foreach (var (p, now) in a_new.Profiles.OrderBy(p => p.Key, Names)) {
			if (!a_old.Profiles.TryGetValue(p, out var before)) {
				continue;
			}
			foreach (var key in Compare(before, now)) {
				if (!grouped.TryGetValue(key, out var ps)) {
					grouped[key] = ps = [];
				}
				ps.Add(p);
			}
		}
		rows.AddRange(grouped.OrderBy(g => g.Key.Mod, Names).ThenBy(g => g.Key.What, StringComparer.Ordinal)
			.Select(g => new Change(when, a_who, g.Key.Mod, g.Key.What, g.Value)));
		return rows;
	}

	// a new look: the changes since the last one are kept as a_who's and returned; the very first look only starts watching
	public static List<Change> Record(Mo2Instance a_mo2, string a_dataDir, string a_who)
	{
		var dir = Dir(a_dataDir, a_mo2);
		Directory.CreateDirectory(dir);
		using var gate = Gate.Take(dir);
		var lookFile = Path.Combine(dir, "last look.json");
		var nextFile = Path.Combine(dir, "next look.json");
		Settle(dir, lookFile, nextFile);
		var old = ReadLook(lookFile);
		var now = Take(a_mo2, null, old);
		if (old != null) {
			// a profile of the last look whose folder is there but whose mod list is not (MO2 replacing it) is not "removed"
			if (old.Profiles.Keys.FirstOrDefault(p => !now.Profiles.ContainsKey(p) && Directory.Exists(a_mo2.ProfileDir(p))) is { } gone) {
				throw new IOException($"profile {gone}'s mod list is missing for now - nothing noted this time");
			}
			now.Since = old.Since;
		}
		var rows = old == null ? [] : Between(old, now, a_who);
		// one commit point: the next look first, then its rows, then the next look becomes the last one - stopped in between, the
		// next look is finished (its rows were kept) or dropped (they were not) the next time, so no change is ever kept twice
		Files.WriteAtomic(nextFile, LookJson(now).ToJsonString());
		if (rows.Count > 0) {
			var all = ReadKept(dir);
			all.AddRange(rows);
			WriteRows(dir, all.Count > KeepRows ? all[^KeepRows..] : all);
		}
		Files.Move(nextFile, lookFile, true);
		return rows;
	}

	// a look named as made outside the runner - only while no run or put-back goes and none is left unfinished (their changes
	// would read as made outside them): the run lock held from the check to the end of the look. Null = not looked.
	public static int? RecordOutside(Mo2Instance a_mo2, string a_dataDir)
	{
		using var hold = Runner.HoldIfFree();
		if (hold == null || Journal.Interrupted(Runner.RunsDir(a_dataDir)) != null) {
			return null;
		}
		return Record(a_mo2, a_dataDir, Outside).Count;
	}

	// what changed in one profile's pane since the last look, not kept yet - read only: no look is taken, nothing is written.
	// Null when it cannot be told: Mod Organizer was never looked at, the profile was not in that look, or its mod list was being
	// rewritten as it was read
	public static List<(string Mod, string What)>? Pending(Mo2Instance a_mo2, string a_dataDir, string a_profile)
	{
		try {
			// the baseline read inside the handler too: an unreadable last look means "not known", never an error
			return PendingAgainst(ReadLook(Path.Combine(Dir(a_dataDir, a_mo2), "last look.json")), a_mo2, a_profile);
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			return null;
		}
	}

	static List<(string Mod, string What)>? PendingAgainst(Look? a_last, Mo2Instance a_mo2, string a_profile)
	{
		var file = Path.Combine(a_mo2.ProfileDir(a_profile), "modlist.txt");
		if (a_last == null || !a_last.Profiles.TryGetValue(a_profile, out var before) || !File.Exists(file)) {
			return null;
		}
		var pane = Pane(Files.DecodeText(ReadWhole(file, a_profile)).Split('\n'));
		var now = new Look();
		if (a_last.Installed.Count > 0 && Directory.Exists(a_mo2.ModsDir)) {
			ReadInstalled(now, a_mo2.ModsDir, a_last);
		}
		var on = pane.Where(m => m.On).Select(m => m.Name).ToHashSet(Names);
		return [.. Compare(before, pane), .. Updated(a_last, now).Where(u => on.Contains(u.Mod))];
	}

	// the kept rows, what is not kept yet in one profile, and since when Mod Organizer is watched - read together under the looks'
	// gate (two separate reads with a look between them would count its changes twice, or not at all). Read only. A look cut off
	// after keeping its rows and before becoming the last one is the baseline, as the next look will settle it
	public static (List<Change> Rows, List<(string Mod, string What)>? Pending, DateTime? WatchedSince) Snapshot(Mo2Instance a_mo2, string a_dataDir, string a_profile)
	{
		var dir = Dir(a_dataDir, a_mo2);
		if (!Directory.Exists(dir)) {
			return ([], null, null);
		}
		try {
			using var gate = Gate.Take(dir);
			// a kept file that does not read is no history at all: not known
			var file = Path.Combine(dir, "changes.json");
			// (read and parsed once: it holds up to 10,000 rows)
			List<Change> rows = [];
			if (File.Exists(file)) {
				try {
					rows = ParseRows(Files.ReadSharedText(file));
				} catch (Exception e) when (e is JsonException or InvalidOperationException or FormatException) {
					return ([], null, null);
				}
			}
			var next = ReadLook(Path.Combine(dir, "next look.json"));
			var last = next != null && rows.Any(r => r.When == next.Taken) ? next : ReadLook(Path.Combine(dir, "last look.json"));
			// one that was set aside (unreadable) started the kept history over: it is whole only since then
			var since = last?.Since;
			foreach (var aside in Directory.GetFiles(dir, "changes unreadable *.json")) {
				if (DateTime.TryParseExact(Path.GetFileNameWithoutExtension(aside)["changes unreadable ".Length..], "yyyy-MM-dd HH-mm-ss", InvariantCulture,
					    System.Globalization.DateTimeStyles.AssumeLocal, out var at) && (since == null || at > since)) {
					since = at;
				}
			}
			return (rows, PendingAgainst(last, a_mo2, a_profile), since);
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			return ([], null, null);
		}
	}

	static void Settle(string a_dir, string a_lookFile, string a_nextFile)
	{
		if (!File.Exists(a_nextFile)) {
			return;
		}
		var next = ReadLook(a_nextFile);
		if (next != null && Read(a_dir).Any(r => r.When == next.Taken)) {
			Files.Move(a_nextFile, a_lookFile, true);
		} else {
			Files.Delete(a_nextFile);
		}
	}

	// what is kept, oldest first; and since when MO2 is watched (null = never looked)
	public static List<Change> Read(string a_dir)
	{
		var file = Path.Combine(a_dir, "changes.json");
		if (!File.Exists(file)) {
			return [];
		}
		try {
			return ParseRows(Files.ReadSharedText(file));
		} catch (Exception e) when (e is JsonException or InvalidOperationException or FormatException) {
			return [];
		}
	}

	static List<Change> ParseRows(string a_text) =>
		(JsonNode.Parse(a_text, documentOptions: JsonRead.Plain) as JsonArray ?? new JsonArray()).OfType<JsonObject>().Select(RowOf).OfType<Change>().ToList();

	// the rows to add to: a kept file that does not read is never written over - it is set aside under its own name and a new
	// one starts
	static List<Change> ReadKept(string a_dir)
	{
		var file = Path.Combine(a_dir, "changes.json");
		if (!File.Exists(file)) {
			return [];
		}
		try {
			return ParseRows(Files.ReadSharedText(file));
		} catch (Exception e) when (e is JsonException or InvalidOperationException or FormatException) {
			Files.Move(file, Path.Combine(a_dir, $"changes unreadable {DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss", InvariantCulture)}.json"));
			return [];
		}
	}

	public static DateTime? WatchedSince(string a_dir) => ReadLook(Path.Combine(a_dir, "last look.json"))?.Since;

	// the rows a player wants: profiles left out are taken off each row (a row left with none of its profiles is dropped), and
	// a mod whose name starts with a text left out is dropped (a profile's own row is left to the profiles left out)
	public static List<Change> Shown(IEnumerable<Change> a_rows, IReadOnlyCollection<string> a_hideProfiles, IReadOnlyCollection<string> a_hideModsStarting)
	{
		var hide = new HashSet<string>(a_hideProfiles, Names);
		var shown = new List<Change>();
		foreach (var r in a_rows) {
			var profileRow = r.What is "profile added" or "profile removed";
			if (!profileRow && a_hideModsStarting.Any(s => s != "" && r.Mod.StartsWith(s, StringComparison.OrdinalIgnoreCase))) {
				continue;
			}
			if (r.Profiles.Count == 0) {
				shown.Add(r);
				continue;
			}
			var left = r.Profiles.Where(p => !hide.Contains(p)).ToList();
			if (left.Count > 0) {
				shown.Add(left.Count == r.Profiles.Count ? r : r with { Profiles = left });
			}
		}
		return shown;
	}

	static Change? RowOf(JsonObject a_o)
	{
		if (a_o["when"]?.GetValue<string>() is not { } w || !DateTime.TryParse(w, InvariantCulture, System.Globalization.DateTimeStyles.RoundtripKind, out var when)) {
			return null;
		}
		var profiles = (a_o["profiles"] as JsonArray)?.Select(n => n?.ToString() ?? "").Where(s => s != "").ToList() ?? [];
		return new Change(when, a_o["who"]?.ToString() ?? "", a_o["mod"]?.ToString() ?? "", a_o["what"]?.ToString() ?? "", profiles);
	}

	static void WriteRows(string a_dir, IEnumerable<Change> a_rows)
	{
		var arr = new JsonArray();
		foreach (var r in a_rows) {
			arr.Add(new JsonObject {
				["when"] = r.When.ToString("o", InvariantCulture), ["who"] = r.Who, ["mod"] = r.Mod, ["what"] = r.What,
				["profiles"] = new JsonArray(r.Profiles.Select(p => (JsonNode)JsonValue.Create(p)).ToArray()),
			});
		}
		Files.WriteAtomic(Path.Combine(a_dir, "changes.json"), arr.ToJsonString(JsonWrite.IndentedLetters));
	}

	static JsonObject LookJson(Look a_l)
	{
		var profiles = new JsonObject();
		foreach (var (p, pane) in a_l.Profiles) {
			profiles[p] = new JsonArray(pane.Select(m => (JsonNode)new JsonArray(m.Name, m.On, m.Section)).ToArray());
		}
		// to the tick: a look's time is the name its rows carry (Settle tells two looks of one second apart)
		return new JsonObject {
			["taken"] = a_l.Taken.ToString("o", InvariantCulture), ["since"] = a_l.Since.ToString("o", InvariantCulture),
			["mods"] = new JsonArray(a_l.Mods.Select(m => (JsonNode)JsonValue.Create(m)).ToArray()), ["profiles"] = profiles,
			["installed"] = new JsonObject(a_l.Installed.Select(m => KeyValuePair.Create(m.Key, (JsonNode?)new JsonArray(m.Value.Stamp, m.Value.Download)))),
		};
	}

	// an unreadable last look starts the watch again (never a failed run)
	static Look? ReadLook(string a_file)
	{
		if (!File.Exists(a_file)) {
			return null;
		}
		try {
			if (JsonNode.Parse(Files.ReadSharedText(a_file), documentOptions: JsonRead.Plain) is not JsonObject o ||
			    !DateTime.TryParse(o["taken"]?.ToString(), InvariantCulture, System.Globalization.DateTimeStyles.RoundtripKind, out var taken)) {
				return null;
			}
			var look = new Look { Taken = taken };
			look.Since = DateTime.TryParse(o["since"]?.ToString(), InvariantCulture, System.Globalization.DateTimeStyles.RoundtripKind, out var since) ? since : taken;
			foreach (var m in (o["mods"] as JsonArray ?? new JsonArray()).Select(n => n?.ToString() ?? "").Where(s => s != "")) {
				look.Mods.Add(m);
			}
			foreach (var (p, node) in o["profiles"] as JsonObject ?? new JsonObject()) {
				look.Profiles[p] = (node as JsonArray ?? new JsonArray()).OfType<JsonArray>().Where(a => a.Count == 3)
					.Select(a => new PaneMod(a[0]?.ToString() ?? "", a[1]?.GetValue<bool>() == true, a[2]?.ToString() ?? "")).ToList();
			}
			// (a look an earlier version took has none: nothing is said of updates until the next one)
			foreach (var (m, node) in o["installed"] as JsonObject ?? new JsonObject()) {
				if (node is JsonArray { Count: 2 } a && a[0] is JsonValue s && s.TryGetValue<long>(out var stamp)) {
					look.Installed[m] = (stamp, a[1]?.ToString() ?? "");
				}
			}
			return look;
		} catch (Exception e) when (e is JsonException or InvalidOperationException or FormatException) {
			return null;
		}
	}

	sealed class ModAndWhat : IEqualityComparer<(string Mod, string What)>
	{
		public bool Equals((string Mod, string What) a_x, (string Mod, string What) a_y) => Names.Equals(a_x.Mod, a_y.Mod) && a_x.What == a_y.What;
		public int GetHashCode((string Mod, string What) a_k) => HashCode.Combine(Names.GetHashCode(a_k.Mod), a_k.What.GetHashCode(StringComparison.Ordinal));
	}

	// the window and a command-line run may look at once: one at a time per instance
	sealed class Gate : IDisposable
	{
		readonly Mutex _m;

		Gate(Mutex a_m) => _m = a_m;

		public static Gate Take(string a_dir)
		{
			var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Path.GetFullPath(a_dir).ToUpperInvariant())))[..16];
			var m = new Mutex(false, "Tool Runner changes " + key);
			try {
				if (!m.WaitOne(TimeSpan.FromSeconds(30))) {
					m.Dispose();
					throw new IOException("another look at Mod Organizer's changes is still going");
				}
			} catch (AbandonedMutexException) {
			}
			return new Gate(m);
		}

		public void Dispose()
		{
			_m.ReleaseMutex();
			_m.Dispose();
		}
	}
}
