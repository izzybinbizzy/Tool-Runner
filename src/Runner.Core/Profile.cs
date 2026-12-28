// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
using System.Text;

namespace ToolRunner;

// an order file was about to be written while Mod Organizer is open (it would write its own lists over it when it closes)
public sealed class Mo2OpenException(string a_message) : InvalidOperationException(a_message);

// One MO2 profile's order files. modlist.txt: one mod per line, '+' ticked, '-' unticked, '*' MO2's own entries (DLC,
// Creation Club) - the LAST line is the top of MO2's left pane. Every write: MO2 closed (MO2 rewrites the files from memory
// when it exits), atomic, the file's own line ending kept, every line it does not change kept byte for byte.
public sealed class Profile(Mo2Instance a_mo2, string a_name, Func<bool> a_mo2Running)
{
	public static readonly string[] OrderFiles = ["plugins.txt", "loadorder.txt", "lockedorder.txt", "archives.txt", "modlist.txt"];

	public string Name { get; } = a_name;
	public Mo2Instance Mo2 { get; } = a_mo2;
	public string Dir => Mo2.ProfileDir(Name);
	public string ModList => Path.Combine(Dir, "modlist.txt");
	public string PluginsTxt => Path.Combine(Dir, "plugins.txt");
	public string LoadOrderTxt => Path.Combine(Dir, "loadorder.txt");

	// mod folders this run created (an output mod that did not exist); a restore keeps their lines
	public HashSet<string> Added { get; } = new(StringComparer.OrdinalIgnoreCase);

	public bool Exists => File.Exists(ModList);

	void MustBeClosed(string a_what)
	{
		if (a_mo2Running()) {
			throw new Mo2OpenException($"Mod Organizer is open - {a_what} can only change while it is closed");
		}
	}

	// the mods in modlist.txt's own order: the FIRST is the lowest in Mod Organizer's left pane, the one whose files win
	public List<string> ModOrder() => Mods(ReadLines(ModList).Lines).Select(m => m.Name).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

	// How: what the file is written in, its mark included (a mod list that begins with a UTF-8 mark keeps it, one in the PC's
	// own code page stays in it) - every write below goes back the same way, so a line taken out again leaves the file's
	// bytes as they were before the run
	(List<string> Lines, string Nl, Encoding How) ReadLines(string a_path)
	{
		byte[] raw;
		try {
			raw = Files.ReadPatiently(a_path);
		} catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException) {
			// (said as what it is: the profile was renamed or deleted, or the setup names none)
			throw new FileNotFoundException(string.IsNullOrWhiteSpace(Name) ? Reasons.ProfileUnset : Reasons.Of(Reasons.NoProfile, Name), a_path, e);
		}
		var text = Files.DecodeText(raw, out var how);
		var (lines, nl) = Split(text);
		return (lines, nl, how);
	}

	// a text's lines, and the line ending it is written back with
	static (List<string> Lines, string Nl) Split(string a_text)
	{
		// A list with both kinds of line ending (one edited by hand) is still read line by line - split by one kind alone, two mods
		// come back as one line - and is written back in the kind most of its lines have. Mod Organizer writes one kind
		var windows = a_text.AsSpan().Count("\r\n");
		var plain = a_text.AsSpan().Count('\n') - windows;
		return (a_text.Replace("\r\n", "\n").Split('\n').ToList(), windows > 0 && windows >= plain ? "\r\n" : "\n");
	}

	static readonly char[] s_blanks = [' ', '\t', '\v', '\f', '\r'];

	// What a line of a mod list says, as Mod Organizer reads it (its source, 2.5.2: Profile::refreshModStatus): the blanks round
	// the line and round the mod's name are no part of it, and a name with no sign before it is a ticked mod. Null: a line that
	// names no mod. (A list whose line endings were turned into Windows' twice ends each line in two carriage returns, and with one
	// left on its name every mod would be another one.) The line itself is never changed for it: a list is written back byte for
	// byte but for what was switched
	public static (char Sign, string Name)? ModLine(string a_line)
	{
		var line = a_line.Trim(s_blanks);
		if (line.Length == 0 || line[0] == '#') {
			return null;
		}
		var name = line[0] is '+' or '-' or '*' ? line[1..].TrimStart(s_blanks) : line;
		return name.Length == 0 ? null : (line[0] is '-' or '*' ? line[0] : '+', name);
	}

	public static IEnumerable<(char Sign, string Name)> Mods(IEnumerable<string> a_lines) => a_lines.Select(ModLine).OfType<(char Sign, string Name)>();

	static bool Names(string a_line, string a_mod) => ModLine(a_line) is { } m && m.Name.Equals(a_mod, StringComparison.OrdinalIgnoreCase);

	// the line with another sign, and nothing else of it changed
	static string WithSign(string a_line, char a_sign)
	{
		var at = a_line.Length - a_line.TrimStart(s_blanks).Length;
		return a_line[..at] + a_sign + a_line[(a_line[at] is '+' or '-' or '*' ? at + 1 : at)..];
	}

	static void WriteLines(string a_path, List<string> a_lines, string a_nl, Encoding a_how) => Files.WriteAtomic(a_path, Files.EncodeText(string.Join(a_nl, a_lines), a_how));

	// mod names as Windows sees folders: "PG patch" and "PG Patch" are one mod (the list's own spelling is kept when written)
	public Dictionary<string, char> States()
	{
		var st = new Dictionary<string, char>(StringComparer.OrdinalIgnoreCase);
		// (a mod listed twice, by a hand that edited the list: the first line counts, as Mod Organizer reads it)
		foreach (var (sign, name) in Mods(ReadLines(ModList).Lines)) {
			st.TryAdd(name, sign);
		}
		return st;
	}

	public bool IsOn(string a_mod) => States().TryGetValue(a_mod, out var c) && c == '+';

	// the ticked mods in modlist.txt's own order (the first one's files win), from one read of the list: ModOrder() filtered by
	// States(), without reading the file twice (a name listed twice counts once, by its first line, as States has it)
	public List<string> TickedInOrder()
	{
		return [.. Mods(ReadLines(ModList).Lines).DistinctBy(m => m.Name, StringComparer.OrdinalIgnoreCase).Where(m => m.Sign == '+').Select(m => m.Name)];
	}

	// the plugin ticks a snapshot's plugins.txt holds, read as the live file is read: the same decoding, the same names
	public static Dictionary<string, bool> MarksOf(IReadOnlyDictionary<string, byte[]> a_snap) =>
		a_snap.TryGetValue("plugins.txt", out var b) ? MarksIn(DecodePluginFile("plugins.txt", b).Lines) : new(StringComparer.OrdinalIgnoreCase);

	// the mod states in a snapshot's modlist.txt (empty when it holds none)
	public static Dictionary<string, char> StatesOf(IReadOnlyDictionary<string, byte[]> a_snap)
	{
		var st = new Dictionary<string, char>(StringComparer.OrdinalIgnoreCase);
		if (a_snap.TryGetValue("modlist.txt", out var b)) {
			foreach (var (sign, name) in Mods(Files.DecodeText(b).Split('\n'))) {
				st.TryAdd(name, sign);
			}
		}
		return st;
	}

	// the mod states as this tool last left them: every write of its own keeps it current, so what differs at the put-back
	// was changed by the player (a mod ticked, unticked or installed in Mod Organizer while the run went on) - kept, never undone
	Dictionary<string, char>? _ours;

	// the expectation kept in the run folder too, so the put-back after a crash still tells the player's changes from the run's
	// own (null = memory only)
	public const string WatchFileName = "player watch.json";
	public string? OursFile { get; set; }

	// Beside it, for a switch of this tool: the mods it is switching (each with the state the run expected, the list's state
	// and the state it writes) and the list's fingerprint before and after the write, kept until the expectation says the
	// switch; and the player's own state of each mod this tool switched over it, kept while the switch stands
	public const string SwitchFileName = "player watch switch.json";
	string? SwitchFile => OursFile == null ? null : Path.Combine(Path.GetDirectoryName(OursFile) ?? "", SwitchFileName);

	public sealed class SwitchOf
	{
		public char? Prior { get; set; }
		public char From { get; set; }
		public char To { get; set; }
		// the list was written with it and the expectation could not be saved to say so: it is this tool's switch, whatever the
		// list's fingerprint reads later
		public bool Written { get; set; }
	}

	public sealed class SwitchRecord
	{
		public DateTime At { get; set; }
		public string? Before { get; set; }
		public string? After { get; set; }
		public Dictionary<string, SwitchOf> Mods { get; set; } = new(StringComparer.OrdinalIgnoreCase);
		public Dictionary<string, char> Theirs { get; set; } = new(StringComparer.OrdinalIgnoreCase);
	}

	SwitchRecord _switch = new();

	public static string ListPrint(byte[] a_bytes) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(a_bytes));

	// how long after the record a write of the list still counts as this tool's own: the write follows the record at once, and
	// the player cannot have Mod Organizer up and a change saved within it
	static readonly TimeSpan s_ownWrite = TimeSpan.FromSeconds(10);

	public void WatchForOthers()
	{
		_ours = States();
		_switch = new SwitchRecord();
		SaveOurs();
		SaveSwitch();
	}

	// a lost write costs only the crash case its knowledge, as SaveOurs
	void SaveSwitch()
	{
		if (SwitchFile is not { } file) {
			return;
		}
		try {
			if (_switch.Mods.Count == 0 && _switch.Theirs.Count == 0) {
				Files.TryDelete(file);
			} else {
				Files.WriteAtomic(file, System.Text.Json.JsonSerializer.Serialize(_switch));
			}
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
		}
	}

	// the player's state of a mod this tool switched over it is kept only while that switch stands: once the list holds
	// another state than the run expects, the list itself tells the player's change
	void TrimTheirs()
	{
		if (_switch.Theirs.Count == 0 || _ours == null || !Exists) {
			return;
		}
		Dictionary<string, char> st;
		try {
			st = States();
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			return;
		}
		foreach (var m in _switch.Theirs.Keys.ToList()) {
			if (!st.TryGetValue(m, out var c) || !_ours.TryGetValue(m, out var o) || c != o || c == _switch.Theirs[m]) {
				_switch.Theirs.Remove(m);
			}
		}
	}

	// The expectation a cut-off run left in its folder (false = none: an older run's, nothing counts as the player's). One that
	// is there but does not read - the expectation or its switch record - may hold the only note of a change the player made
	// over a switch of this tool: the put-back stops before anything is written, its record kept and the put-back on offer,
	// never read as none (which would undo that change)
	public bool LoadOurs()
	{
		if (ReadOurs() is not { } read) {
			return false;
		}
		_ours = read;
		try {
			LoadSwitch();
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Text.Json.JsonException) {
			throw Unreadable(SwitchFile ?? OursFile!, e);
		}
		return true;
	}

	// the expectation in the run's folder, read only (null: none there)
	public Dictionary<string, char>? ReadOurs()
	{
		if (OursFile == null) {
			return null;
		}
		Dictionary<string, char>? read;
		try {
			read = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, char>>(Files.ReadPatiently(OursFile));
		} catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException) {
			return null;
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Text.Json.JsonException) {
			throw Unreadable(OursFile, e);
		}
		if (read == null) {
			throw Unreadable(OursFile, new System.Text.Json.JsonException("it holds nothing"));
		}
		var ours = new Dictionary<string, char>(StringComparer.OrdinalIgnoreCase);
		foreach (var (m, c) in read) {
			ours[m] = c;
		}
		return ours;
	}

	// A file held or locked may read later: the put-back waits for it. One whose contents are broken never will: it is set aside
	// (beside, renamed), so the next put-back the player asks for goes ahead without it - a choice made by pressing again, told
	// what it costs, never a dead end
	static IOException Unreadable(string a_file, Exception a_e)
	{
		var what = $"the file that keeps what was changed in Mod Organizer during the run ({a_file}) could not be read ({a_e.Message})";
		if (a_e is System.Text.Json.JsonException) {
			try {
				File.Move(a_file, a_file + ".unreadable", true);
				return new IOException(what + " and was set aside - the profile is not put back now. Put it back again to go ahead " +
					"without it: what was changed in Mod Organizer during the run may then be undone", a_e);
			} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
				// (held: it stays, and the next put-back reads it again)
			}
		}
		return new IOException(what + " - the profile is not put back now and keeps those changes; put it back once that file can be read", a_e);
	}

	// A switch of this tool cut off between its record and the expectation that says it. The list tells whether it was
	// written: as it was before (not written: each mod's expectation as before the switch), as this tool wrote it and no later
	// than the write would have been (written: the switched state is this tool's). Written over since by someone else, the two
	// cannot be told apart, and what the list holds is read as the player's - a player's change is never undone on a guess
	void LoadSwitch()
	{
		if (SwitchFile is not { } file || _ours == null) {
			return;
		}
		// opened, never first asked whether it is there: a look that cannot see the file answers "not there" as an absent one does
		SwitchRecord? rec;
		try {
			rec = System.Text.Json.JsonSerializer.Deserialize<SwitchRecord>(Files.ReadPatiently(file));
		} catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException) {
			return;
		}
		if (rec == null) {
			throw new System.Text.Json.JsonException("it holds nothing");
		}
		_switch = new SwitchRecord {
			Theirs = new Dictionary<string, char>(rec.Theirs, StringComparer.OrdinalIgnoreCase),
		};
		if (rec.Mods.Count > 0) {
			var said = rec.Mods.All(p => _ours.TryGetValue(p.Key, out var o) && o == p.Value.To);
			var print = ListPrint(Files.ReadPatiently(ModList));
			var written = said || (print == rec.After && File.GetLastWriteTimeUtc(ModList) <= rec.At + s_ownWrite);
			foreach (var (m, s) in rec.Mods) {
				if (written || s.Written) {
					_ours[m] = s.To;
				} else if (s.Prior is { } prior) {
					_ours[m] = prior;
				} else {
					_ours.Remove(m);
				}
			}
			if (!SaveOurs()) {
				// the expectation did not save: the record stays, each switch read as written marked so, so a later look - after
				// the list changed again - still reads them the same
				foreach (var (m, s) in rec.Mods) {
					s.Written |= written;
				}
				_switch.Mods = new Dictionary<string, SwitchOf>(rec.Mods, StringComparer.OrdinalIgnoreCase);
				(_switch.At, _switch.Before, _switch.After) = (rec.At, rec.Before, rec.After);
			}
		}
		TrimTheirs();
		SaveSwitch();
	}

	// a lost write only costs the crash case its knowledge of the player's changes, never the run; false when it did not save
	// (a switch record waiting on it then stays)
	bool SaveOurs()
	{
		if (OursFile == null || _ours == null) {
			return true;
		}
		try {
			Files.WriteAtomic(OursFile, System.Text.Json.JsonSerializer.Serialize(_ours));
			return true;
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			return false;
		}
	}

	// a step's own switch-and-put-back (Toggle) leaves the expectation as it was before it, so neither its switches nor its
	// put-back read as the player's
	public Dictionary<string, char>? OursNow() => _ours == null ? null : new(_ours, StringComparer.OrdinalIgnoreCase);

	// the lists are back as they were: each mod they name is expected as they say, any other as it was expected before
	public void Expect(IReadOnlyDictionary<string, char> a_states)
	{
		var now = OursNow();
		foreach (var (m, c) in a_states) {
			now?[m] = c;
		}
		OursBack(now);
	}

	// A switch kept on record because its expectation did not save is a switch this step has now taken back: its record says the
	// state put back, so a crash before the expectation saves reads the list as the step left it - never the undone switch as
	// standing, and the put-back as the player's change. Once the expectation is saved, nothing on record is needed
	public void OursBack(Dictionary<string, char>? a_was)
	{
		if (a_was != null) {
			_ours = a_was;
			foreach (var (m, s) in _switch.Mods.ToList()) {
				if (a_was.TryGetValue(m, out var back)) {
					s.To = back;
					s.Written = true;
				} else {
					_switch.Mods.Remove(m);
				}
			}
			if (SaveOurs()) {
				_switch.Mods.Clear();
			}
			TrimTheirs();
			SaveSwitch();
		}
	}

	void Ours(string a_mod, char a_state)
	{
		if (_ours != null) {
			_ours[a_mod] = a_state;
		}
	}

	// name -> its state now, for every mod someone other than this tool ticked, unticked or added since WatchForOthers
	public Dictionary<string, char> ChangedByOthers()
	{
		var outList = new Dictionary<string, char>(StringComparer.OrdinalIgnoreCase);
		if (_ours == null || !Exists) {
			return outList;
		}
		var st = States();
		foreach (var (m, c) in st) {
			// Mod Organizer lists every mod folder it finds as off, so a line new to the list counts only once it is ticked
			if (c is '+' or '-' && (_ours.TryGetValue(m, out var was) ? was != c : c == '+')) {
				outList[m] = c;
			}
		}
		// the player's state of a mod this tool's switch stands over now (a step's mods switched for its tool)
		foreach (var (m, t) in _switch.Theirs) {
			if (!outList.ContainsKey(m) && st.TryGetValue(m, out var c) && c != t && _ours.TryGetValue(m, out var o) && o == c) {
				outList[m] = t;
			}
		}
		return outList;
	}

	// tick / untick; returns the mods whose state really changed (name -> old flag)
	public Dictionary<string, char> SetMods(IEnumerable<string> a_enable, IEnumerable<string> a_disable, RunLog? a_log = null)
	{
		var en = new HashSet<string>(a_enable, StringComparer.OrdinalIgnoreCase);
		var dis = new HashSet<string>(a_disable, StringComparer.OrdinalIgnoreCase);
		if (en.Count == 0 && dis.Count == 0) {
			return [];
		}
		var both = en.Intersect(dis).ToList();
		if (both.Count > 0) {
			throw new ArgumentException("asked to switch on and off at once: " + string.Join(", ", both));
		}
		MustBeClosed("the mod list");
		var (lines, nl, how) = ReadLines(ModList);
		var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		var changed = new Dictionary<string, char>(StringComparer.OrdinalIgnoreCase);
		for (int i = 0; i < lines.Count; ++i) {
			if (ModLine(lines[i]) is not ('+' or '-', _) line) {
				continue;
			}
			var (sign, name) = line;
			if (!en.Contains(name) && !dis.Contains(name)) {
				continue;
			}
			// (the first of two lines of one mod: the one Mod Organizer reads - the other stays as it is)
			if (!seen.Add(name)) {
				continue;
			}
			var want = en.Contains(name) ? '+' : '-';
			if (sign != want) {
				changed.TryAdd(name, sign);
				lines[i] = WithSign(lines[i], want);
			}
		}
		var missing = en.Concat(dis).Where(m => !seen.Contains(m)).ToList();
		// a "*" line is Mod Organizer's own (the base game, a Creation Club file): in the list, and never switched by anyone
		var its = States().Where(s => s.Value == '*').Select(s => s.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
		if (missing.FirstOrDefault(its.Contains) is { } own) {
			throw new KeyNotFoundException($"\"{own}\" is one of Mod Organizer's fixed entries (the game's or a Creation Club file's) and cannot be switched on or off");
		}
		if (missing.Count > 0) {
			throw new KeyNotFoundException("not in the mod list: " + string.Join(", ", missing));
		}
		if (changed.Count > 0) {
			// The switch is on record before the list is written (each mod's expectation, its state in the list, the state written,
			// and the list's fingerprint before and after), and the expectation says it once the list is written. Cut off between
			// the two, the recovery (LoadSwitch) reads from the list which side of the write it stopped on, and keeps the player's
			// own state of each mod apart from it. A write that fails takes the record back
			var after = Files.EncodeText(string.Join(nl, lines), how);
			// an earlier switch still on record for a mod switched again now: put back on record if this write fails
			List<KeyValuePair<string, SwitchOf>> superseded = [];
			if (_ours != null) {
				foreach (var (n, c) in changed) {
					// the list differs from what the run expects: the player's own switch, kept before this tool switches over it
					if (_ours.TryGetValue(n, out var e) ? e != c : c == '+') {
						_switch.Theirs[n] = c;
					}
				}
				_switch.At = DateTime.UtcNow;
				_switch.Before = ListPrint(Files.ReadPatiently(ModList));
				_switch.After = ListPrint(after);
				// an earlier switch whose expectation did not save stays on record (marked written) beside this one
				var earlier = _switch.Mods.Where(p => p.Value.Written && !changed.ContainsKey(p.Key)).ToList();
				superseded = [.. _switch.Mods.Where(p => p.Value.Written && changed.ContainsKey(p.Key))];
				_switch.Mods = changed.ToDictionary(p => p.Key,
					p => new SwitchOf { Prior = _ours.TryGetValue(p.Key, out var e) ? e : null, From = p.Value, To = en.Contains(p.Key) ? '+' : '-' },
					StringComparer.OrdinalIgnoreCase);
				foreach (var (m, s) in earlier) {
					_switch.Mods[m] = s;
				}
				SaveSwitch();
			}
			try {
				Files.WriteAtomic(ModList, after);
			} catch {
				foreach (var n in changed.Keys) {
					_switch.Mods.Remove(n);
				}
				foreach (var (m, s) in superseded) {
					_switch.Mods[m] = s;
				}
				SaveSwitch();
				throw;
			}
			foreach (var n in changed.Keys.Order(StringComparer.OrdinalIgnoreCase)) {
				a_log?.Detail($"{(en.Contains(n) ? "ON " : "OFF")} {n}");
				Ours(n, en.Contains(n) ? '+' : '-');
			}
			// the record goes only once the expectation says the switch: a crash after a save that failed still reads it as
			// this tool's
			if (SaveOurs()) {
				_switch.Mods.Clear();
			} else {
				foreach (var s in _switch.Mods.Values) {
					s.Written = true;
				}
			}
			SaveSwitch();
		}
		return changed;
	}

	// an output mod the run fills: its folder (with a meta.ini) and an unticked line if either is missing. The new line goes
	// FIRST in the file = the bottom of MO2's left pane, where MO2 itself puts a new mod.
	public void EnsureMod(string a_mod, RunLog? a_log = null)
	{
		var d = Mo2.ModDir(a_mod);
		var made = !Directory.Exists(d);
		if (made) {
			Directory.CreateDirectory(d);
			Files.WriteAtomic(Path.Combine(d, "meta.ini"), $"[General]\r\nmodid=0\r\nversion=\r\ncomments={MadeBy}{Brand.Name}\r\n");
			a_log?.Detail($"made the output mod {a_mod}");
		}
		try {
			ListMod(a_mod, a_log);
		} catch (Exception e) when (made && e is IOException or UnauthorizedAccessException or InvalidOperationException) {
			// its line could not be written (Mod Organizer open, a name the list cannot hold): what this call made a moment ago
			// goes again - left there, it is an empty mod nothing has on record. Only its own meta.ini, then the folder only while
			// it is empty: whatever another program put there meanwhile stays
			try {
				File.Delete(Path.Combine(d, "meta.ini"));
				Directory.Delete(d, false);
			} catch (Exception again) when (again is IOException or UnauthorizedAccessException) {
			}
			throw;
		}
		Added.Add(a_mod);
	}

	// A mod with no line in the mod list gets one, unticked and FIRST in the file (the bottom of MO2's left pane, where MO2
	// itself puts a mod it finds): nothing can be switched that the list does not name. Its folder is not touched, and it
	// is not counted among the mods this run made (Added). False: the list named it already.
	public bool ListMod(string a_mod, RunLog? a_log = null)
	{
		if (States().ContainsKey(a_mod)) {
			return false;
		}
		MustBeClosed("the mod list");
		var (lines, nl, how) = ReadLines(ModList);
		// A list in the PC's own code page cannot hold every name: written there, a letter it lacks becomes "?" and the line
		// no longer names the mod (nothing could find it again, and each try added a line). Such a name is refused, nothing written
		if (how.GetString(how.GetBytes(a_mod)) != a_mod) {
			throw new IOException($"the mod list is written in this PC's code page ({how.WebName}), which cannot hold the name \"{a_mod}\" - " +
				"rename that mod with letters it can hold, or let Mod Organizer write its mod list again (it writes UTF-8)");
		}
		var at = lines.FindIndex(l => ModLine(l) != null);
		lines.Insert(at < 0 ? lines.Count : at, "-" + a_mod);
		WriteLines(ModList, lines, nl, how);
		a_log?.Detail($"{a_mod} added to the mod list (unticked)");
		Ours(a_mod, '-');
		SaveOurs();
		AfterListMod?.Invoke(a_mod);
		return true;
	}

	// The offline tests only: told right after a mod got its line in the mod list. A test that must show what a run has on
	// record at that very moment - a crash there is put back from that record alone - takes its copy of the run's files here
	public static Action<string>? AfterListMod { get; set; }

	// A mod's line taken out of the mod list again: the line a run had given a mod that had none (ListMod), when the run then
	// left that mod as it was. Its folder is not touched. False: the list does not name it.
	public bool UnlistMod(string a_mod, RunLog? a_log = null)
	{
		if (!States().ContainsKey(a_mod)) {
			return false;
		}
		MustBeClosed("the mod list");
		var (lines, nl, how) = ReadLines(ModList);
		lines.RemoveAll(l => Names(l, a_mod));
		WriteLines(ModList, lines, nl, how);
		Added.Remove(a_mod);
		_ours?.Remove(a_mod);
		SaveOurs();
		a_log?.Detail($"{a_mod}: it had no line in the mod list before this run, and the run neither built nor used it - the line is taken out again (its folder is as it was)");
		return true;
	}

	// an output mod this tool made that holds nothing but its meta.ini (a step that failed, was stopped or wrote nothing): its
	// mod-list line goes and the folder moves into a_parkIn (never erased) - so no empty outputs sit in Mod Organizer
	public static bool IsEmptyOutput(string a_dir) =>
		Directory.Exists(a_dir) &&
		Directory.EnumerateFileSystemEntries(a_dir).All(e => Path.GetFileName(e).Equals("meta.ini", StringComparison.OrdinalIgnoreCase)) &&
		File.Exists(Path.Combine(a_dir, "meta.ini")) &&
		MadeByUs(File.ReadAllText(Path.Combine(a_dir, "meta.ini")));

	// the mark an output mod it made carries in its meta.ini, under the name the program had then
	const string MadeBy = "made by ";

	public static bool MadeByUs(string a_metaText) => Brand.AllNames.Any(n => a_metaText.Contains(MadeBy + n, StringComparison.OrdinalIgnoreCase));

	public bool TakeOutEmptyOutput(string a_mod, string a_parkIn, RunLog? a_log = null)
	{
		var d = Mo2.ModDir(a_mod);
		var to = Path.Combine(a_parkIn, "empty outputs", a_mod);
		// (cut off between its folder and the first file in it, there is nothing in it at all)
		Files.DropHalfWritten(d);
		var empty = IsEmptyOutput(d) || (Directory.Exists(d) && !Directory.EnumerateFileSystemEntries(d).Any());
		// Its folder is out already, only a line is left: an earlier take-out cut off between the two, or a saved mod list (which
		// holds the line, read after the run had made it) laid back since. Not while the mods folder itself is away (its drive)
		var lineLeft = !Directory.Exists(d) && (File.Exists(Path.Combine(to, "meta.ini")) || Directory.Exists(Mo2.ModsDir));
		if (!empty && !lineLeft) {
			return false;
		}
		MustBeClosed("the mod list");
		if (empty) {
			// the folder first: one that cannot move (a file of it held open) leaves the folder and its line as they were
			Directory.CreateDirectory(Path.GetDirectoryName(to)!);
			Files.MoveDirectory(d, to);
		}
		var (lines, nl, how) = ReadLines(ModList);
		var n = lines.RemoveAll(l => Names(l, a_mod));
		if (n > 0) {
			WriteLines(ModList, lines, nl, how);
		}
		Added.Remove(a_mod);
		_ours?.Remove(a_mod);
		SaveOurs();
		if (n == 0 && !empty) {
			return false;
		}
		a_log?.Detail($"{a_mod}: nothing was built into it - taken out of the mod list (its empty folder is in the run's backup)");
		return true;
	}

	// ---- the order files, byte for byte ----
	// The lists a profile cannot be without, as they stood whole when Mod Organizer was last started
	static readonly string[] s_needed = ["modlist.txt", "plugins.txt", "loadorder.txt"];
	readonly Dictionary<string, byte[]> _whole = new(StringComparer.OrdinalIgnoreCase);

	// Mod Organizer takes a list away and puts the new one in its place (its SafeWriteFile): ended between the two - a crash, a
	// kill - it leaves none. Started again without its mod list it makes a new one with every mod off, and a put-back that reads
	// the list has nothing to read. One that is gone is laid back as it was at the last start, or as a_else has it. a_starting: Mod
	// Organizer starts next, so what stands there now is kept for the next time
	public void Mend(RunLog a_log, IReadOnlyDictionary<string, byte[]>? a_else = null, bool a_starting = false)
	{
		if (!Directory.Exists(Dir) || a_mo2Running()) {
			return;
		}
		foreach (var f in s_needed) {
			var p = Path.Combine(Dir, f);
			// (one that is there and holds zeros is as good as gone: what a power cut leaves of it)
			var there = File.Exists(p) ? Files.ReadPatiently(p) : null;
			var damage = there == null ? null : Files.Damage(there);
			if ((there == null || damage != null) && (_whole.TryGetValue(f, out var was) || a_else?.TryGetValue(f, out was) == true) && Files.Damage(was!) == null) {
				Files.WriteAtomic(p, was!);
				a_log.Warn(damage == null ? $"{f} was gone (Mod Organizer ended while it was writing it) - the one from before is back" : $"{f} was damaged ({damage}) - the one from before is back");
			} else if (a_starting && there != null && damage == null) {
				_whole[f] = there;
			}
		}
	}

	public Dictionary<string, byte[]> Snapshot()
	{
		var snap = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
		foreach (var f in OrderFiles) {
			var p = Path.Combine(Dir, f);
			if (File.Exists(p)) {
				snap[f] = Files.ReadPatiently(p);
			}
		}
		return snap;
	}

	public void Restore(IReadOnlyDictionary<string, byte[]> a_snap)
	{
		MustBeClosed("the order files");
		// an order file that did not exist then (MO2 made it during the run) goes again - only for a real snapshot (its mod list)
		if (a_snap.ContainsKey("modlist.txt")) {
			foreach (var f in OrderFiles.Where(f => !a_snap.ContainsKey(f))) {
				Files.TryDelete(Path.Combine(Dir, f));
			}
		}
		Files.DropHalfWritten(Dir);
		var newMods = a_snap.TryGetValue("modlist.txt", out var savedList) ? Newcomers(savedList) : [];
		var newPlugins = newMods.SelectMany(m => Plugins.InMod(Mo2.ModDir(m))).ToHashSet(StringComparer.OrdinalIgnoreCase);
		foreach (var (f, data) in a_snap) {
			var bytes = data;
			if (f.Equals("modlist.txt", StringComparison.OrdinalIgnoreCase)) {
				var keep = Added.Concat(newMods).ToList();
				if (keep.Count > 0) {
					bytes = KeepAdded(data, States(), keep, ReadLines(ModList).Lines);
				}
			} else if (newPlugins.Count > 0 && f.ToLowerInvariant() is "plugins.txt" or "loadorder.txt") {
				bytes = KeepPlugins(f, data, newPlugins);
			}
			var p = Path.Combine(Dir, f);
			if (!File.Exists(p) || !Files.ReadPatiently(p).AsSpan().SequenceEqual(bytes)) {
				Files.WriteAtomic(p, bytes);
			}
		}
	}

	// The mods in the list now that a saved one does not hold and this tool did not list: installed by the player since, ticked
	// or not. They keep their lines when the saved list is laid back - without one, Mod Organizer lists a mod anew above all
	List<string> Newcomers(byte[] a_modlist)
	{
		if (_ours == null || !Exists) {
			return [];
		}
		var saved = StatesOf(new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase) { ["modlist.txt"] = a_modlist });
		return [.. States().Where(s => s.Value is '+' or '-' && !saved.ContainsKey(s.Key) && !_ours.ContainsKey(s.Key) && Directory.Exists(Mo2.ModDir(s.Key))).Select(s => s.Key)];
	}

	// a saved modlist with a line for every name in a_added it lacks (its state now; '-' when unknown)
	// (written back the way the saved file was: its mark, its code page)
	// a_now: the lines of the list as it stands. A mod's place in it says which mods it wins over, so each one keeps its place:
	// directly above the mod it stands above now. All put first in the file, as they were, a texture mod the player had installed
	// since the run would stand over every patch and output after an undo. One the list does not hold goes first
	public static byte[] KeepAdded(byte[] a_modlist, IReadOnlyDictionary<string, char> a_states, IEnumerable<string> a_added, IReadOnlyList<string>? a_now = null)
	{
		var (lines, nl) = Split(Files.DecodeText(a_modlist, out var how));
		var have = Mods(lines).Select(m => m.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
		var at = lines.FindIndex(l => ModLine(l) != null);
		if (at < 0) {
			at = lines.Count;
		}
		static string? NameOf(string a_line) => ModLine(a_line)?.Name;
		KeepPlaces(lines, a_now ?? [], a_added.Where(a => !have.Contains(a)).OrderDescending(StringComparer.Ordinal), NameOf,
			name => (a_states.TryGetValue(name, out var c) && c is '+' or '-' ? c : '-') + name, at);
		// (a list in the PC's own code page that cannot hold one of these names is written as Mod Organizer writes and reads it: a "?" in a name
		// is another mod, and a put-back refuses nothing)
		var text = string.Join(nl, lines);
		return Files.EncodeText(text, how.GetString(how.GetBytes(text)) == text ? how : Files.Utf8);
	}

	// a saved plugin list with the lines, as they are now, of these plugins of mods installed since, each where it stands now (all
	// put at the end, they would load after DynDOLOD's own plugin and whatever else belongs last)
	byte[] KeepPlugins(string a_file, byte[] a_saved, HashSet<string> a_plugins)
	{
		var path = Path.Combine(Dir, a_file);
		if (!File.Exists(path)) {
			return a_saved;
		}
		var (lines, nl, how) = DecodePluginFile(a_file, a_saved);
		var now = ReadPluginFile(path).Lines;
		static string? NameOf(string a_line) => PluginLine(a_line)?.Name;
		var have = lines.Select(NameOf).OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);
		var since = now.Where(l => NameOf(l) is { Length: > 0 } n && a_plugins.Contains(n) && !have.Contains(n)).DistinctBy(l => NameOf(l), StringComparer.OrdinalIgnoreCase)
			.ToDictionary(l => NameOf(l)!, l => l, StringComparer.OrdinalIgnoreCase);
		if (since.Count == 0) {
			return a_saved;
		}
		KeepPlaces(lines, now, since.Keys, NameOf, n => since[n], lines.Count);
		return Files.EncodeText(string.Join(nl, lines) + nl, how);
	}

	// A line for each of a_names put into a_lines where it stands in a_now: directly above the nearest one below it there that
	// a_lines holds too, else below the nearest above it. One a_now does not hold goes to a_else
	static void KeepPlaces(List<string> a_lines, IReadOnlyList<string> a_now, IEnumerable<string> a_names, Func<string, string?> a_nameOf, Func<string, string> a_line, int a_else)
	{
		var now = a_now.Select(a_nameOf).OfType<string>().ToList();
		var have = a_lines.Select(a_nameOf).OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);
		int At(string a_name) => a_lines.FindIndex(l => a_name.Equals(a_nameOf(l), StringComparison.OrdinalIgnoreCase));
		int Place(int a_i)
		{
			if (a_i < 0) {
				return a_else;
			}
			if (now.Skip(a_i + 1).FirstOrDefault(have.Contains) is { } below) {
				return At(below);
			}
			return now.Take(a_i).LastOrDefault(have.Contains) is { } above ? At(above) + 1 : a_else;
		}
		// (from the bottom up: several beside each other keep their order, each finding the one below it in place)
		foreach (var (name, i) in a_names.Distinct(StringComparer.OrdinalIgnoreCase).Select(n => (n, At: now.FindIndex(x => x.Equals(n, StringComparison.OrdinalIgnoreCase)))).OrderByDescending(n => n.At).ToList()) {
			a_lines.Insert(Place(i), a_line(name));
			have.Add(name);
		}
	}

	// ---- plugins ----
	// where each plugin file lives: the game's Data folder, then every ticked mod (later in the left pane wins), then Mod
	// Organizer's overwrite, which wins over them all
	public Dictionary<string, string> PluginPaths()
	{
		var idx = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		var data = Path.Combine(Mo2.GameDir, "Data");
		if (Directory.Exists(data)) {
			foreach (var f in Directory.GetFiles(data).Where(f => Plugins.IsPlugin(f))) {
				idx[Path.GetFileName(f)] = f;
			}
		}
		var lines = ReadLines(ModList).Lines;
		for (int i = lines.Count - 1; i >= 0; --i) {
			if (ModLine(lines[i]) is ('+', var name)) {
				var dir = Mo2.ModDir(name);
				foreach (var p in Plugins.InMod(dir)) {
					idx[p] = Path.Combine(dir, p);
				}
			}
		}
		foreach (var p in Plugins.InMod(Mo2.OverwriteDir)) {
			idx[p] = Path.Combine(Mo2.OverwriteDir, p);
		}
		return idx;
	}

	static string Bare(string a_line) => (PluginLine(a_line)?.Name ?? "").ToLowerInvariant();

	// Each of the two files is read, and written back, the way Mod Organizer itself reads and writes it: plugins.txt in the PC's
	// own code page, loadorder.txt as UTF-8 (read off Mod Organizer's public source, its game_bethesda plugin: CreationGamePlugins
	// writes plugins.txt with Qt's "System" encoding and reads it with fromLocal8Bit; GamebryoGamePlugins writes loadorder.txt as
	// UTF-8). Read and written as UTF-8, a plugin name with an accent in plugins.txt comes back as a line that names no file: Mod
	// Organizer drops it and lists the real plugin as new - unticked, at the end of the load order. A file that carries a mark of
	// its own is read by that mark.
	static (List<string> Lines, string Nl, Encoding How) ReadPluginFile(string a_path) => DecodePluginFile(Path.GetFileName(a_path), Files.ReadPatiently(a_path));

	// One reading of a plugin list's bytes, the file's own or a snapshot's: a plugins.txt with no mark is in the PC's own code
	// page (as Mod Organizer writes it), any other by its mark or as UTF-8
	static (List<string> Lines, string Nl, Encoding How) DecodePluginFile(string a_name, byte[] a_raw)
	{
		Encoding how;
		string text;
		if (a_name.Equals("plugins.txt", StringComparison.OrdinalIgnoreCase) && !Files.HasMark(a_raw)) {
			how = Files.AnsiEncoding;
			text = how.GetString(a_raw);
		} else {
			text = Files.DecodeText(a_raw, out how);
		}
		var nl = text.Contains("\r\n") ? "\r\n" : "\n";
		return (text.Replace("\r\n", "\n").Split('\n').Where(l => l != "").ToList(), nl, how);
	}

	// One rule for the plugin a line of plugins.txt names, and whether it is ticked: blanks round the line and the name taken
	// off, the tick ("*") too. Null for a comment or a blank line
	static (string Name, bool On)? PluginLine(string a_line)
	{
		var l = a_line.Trim();
		return l.Length == 0 || l.StartsWith('#') ? null : (l.TrimStart('*').Trim(), l.StartsWith('*'));
	}

	static Dictionary<string, bool> MarksIn(IEnumerable<string> a_lines)
	{
		var marks = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
		foreach (var line in a_lines) {
			if (PluginLine(line) is { } p && p.Name.Length > 0) {
				marks[p.Name] = p.On;
			}
		}
		return marks;
	}

	static void WritePluginFile(string a_path, List<string> a_lines, string a_nl, Encoding a_how) =>
		Files.WriteAtomic(a_path, Files.EncodeText(string.Join(a_nl, a_lines) + a_nl, a_how));

	// the plugins ticked in plugins.txt ("*name")
	public List<string> ActivePlugins() => File.Exists(PluginsTxt)
		? ReadPluginFile(PluginsTxt).Lines.Select(PluginLine).Where(p => p is { On: true, Name.Length: > 0 }).Select(p => p!.Value.Name).ToList()
		: [];

	public sealed record PlaceRule(string Plugin, string Where, bool Active = false);

	// generated plugins put where they go (the setup's placement rules), in plugins.txt and loadorder.txt:
	//   last_master  directly below the last master-flagged plugin;  after:<name>  directly below that plugin;  end  the end.
	// Active also ticks it in plugins.txt. A plugin not in the list is never added; every other plugin keeps its place.
	public List<string> PlacePlugins(IReadOnlyList<PlaceRule> a_rules)
	{
		var moved = new List<string>();
		if (a_rules.Count == 0) {
			return moved;
		}
		MustBeClosed("the plugin list");
		var paths = PluginPaths();
		var ruled = a_rules.Select(r => r.Plugin.ToLowerInvariant()).ToHashSet();
		// which plugins are masters, looked up once for the whole call and only when a rule asks
		HashSet<string>? masters = null;
		foreach (var fn in new[] { "plugins.txt", "loadorder.txt" }) {
			var p = Path.Combine(Dir, fn);
			if (!File.Exists(p)) {
				continue;
			}
			var (lines, nl, how) = ReadPluginFile(p);
			var before = lines.ToList();
			foreach (var rule in a_rules) {
				var idx = lines.FindIndex(l => !l.StartsWith('#') && string.Equals(Bare(l), rule.Plugin, StringComparison.OrdinalIgnoreCase));
				if (idx < 0) {
					continue;
				}
				var entry = lines[idx];
				lines.RemoveAt(idx);
				// only a plugin something ticked provides: a line with no file behind it stops Synthesis (and a game start asks about it)
				if (fn == "plugins.txt" && rule.Active && PluginLine(entry) is { On: false } un && paths.ContainsKey(rule.Plugin)) {
					entry = "*" + un.Name;
				}
				int pos;
				if (rule.Where == "last_master") {
					masters ??= paths.Where(kv => Plugins.IsMaster(kv.Value)).Select(kv => kv.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
					var last = -1;
					for (int i = 0; i < lines.Count; ++i) {
						if (lines[i].StartsWith('#') || ruled.Contains(Bare(lines[i]))) {
							continue;
						}
						if (masters.Contains(Bare(lines[i]))) {
							last = i;
						}
					}
					pos = last >= 0 ? last + 1 : FirstPlace(lines);
				} else if (rule.Where.StartsWith("after:", StringComparison.OrdinalIgnoreCase)) {
					var a = rule.Where[6..].ToLowerInvariant();
					var j = lines.FindIndex(l => Bare(l) == a);
					pos = j < 0 ? idx : j + 1;
				} else {
					pos = lines.Count;
				}
				lines.Insert(Math.Min(pos, lines.Count), entry);
			}
			if (!lines.SequenceEqual(before)) {
				WritePluginFile(p, lines, nl, how);
				moved.Add(fn);
			}
		}
		return moved;
	}

	// Where the first plugin of a list stands, below its opening comment: a master's place when the list names no other one.
	// (plugins.txt leaves the game's own masters out: with none of the player's there, a new master would go to its very end, below
	// every plugin that may need it, while loadorder.txt, which names them all, has it below the masters)
	static int FirstPlace(List<string> a_lines)
	{
		var first = a_lines.FindIndex(l => !l.StartsWith('#'));
		return first >= 0 ? first : a_lines.Count;
	}

	// tick the plugins of these (just switched on) mods; a plugin the files do not list yet gets a place in BOTH files
	// (the setup's place_after anchor, else masters at the end of the master block, else the very end) - left to MO2 it
	// moves a neighbour
	public List<string> ActivatePlugins(IEnumerable<string> a_mods, IReadOnlyDictionary<string, string>? a_placeAfter = null)
	{
		var news = InPluginMasterOrder(a_mods.SelectMany(m => Plugins.InMod(Mo2.ModDir(m)).Select(pl => (pl, Path.Combine(Mo2.ModDir(m), pl)))).ToList());
		var changed = new List<string>();
		if (news.Count == 0) {
			return changed;
		}
		MustBeClosed("the plugin list");
		Dictionary<string, string>? paths = null;
		foreach (var (fn, star) in new[] { ("plugins.txt", "*"), ("loadorder.txt", "") }) {
			var p = Path.Combine(Dir, fn);
			if (!File.Exists(p)) {
				continue;
			}
			var (lines, nl, how) = ReadPluginFile(p);
			var before = lines.ToList();
			// the plugin last placed after each anchor in this call: several new plugins at one anchor keep their master order,
			// each going after the one placed there before it (each at the anchor itself put the later one first)
			var lastAt = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
			foreach (var (pl, path) in news) {
				var i = lines.FindIndex(l => string.Equals(Bare(l), pl, StringComparison.OrdinalIgnoreCase));
				if (i >= 0) {
					if (star != "" && PluginLine(lines[i]) is { On: false } un) {
						lines[i] = "*" + un.Name;
						changed.Add(pl);
					}
					continue;
				}
				int pos;
				var anchor = a_placeAfter != null && a_placeAfter.TryGetValue(pl, out var an) ? an.ToLowerInvariant() : "";
				var ai = anchor == "" ? -1 : lines.FindIndex(l => Bare(l) == anchor);
				if (ai >= 0) {
					var prev = lastAt.TryGetValue(anchor, out var placed) ? lines.FindIndex(l => string.Equals(Bare(l), placed, StringComparison.OrdinalIgnoreCase)) : -1;
					pos = (prev >= 0 ? prev : ai) + 1;
					lastAt[anchor] = pl;
				} else if (Plugins.IsMaster(path)) {
					paths ??= PluginPaths();
					var last = -1;
					for (int k = 0; k < lines.Count; ++k) {
						if (!lines[k].StartsWith('#') && paths.TryGetValue(Bare(lines[k]), out var q) && Plugins.IsMaster(q)) {
							last = k;
						}
					}
					pos = last >= 0 ? last + 1 : FirstPlace(lines);
				} else {
					pos = lines.Count;
				}
				lines.Insert(pos, star + pl);
				changed.Add(pl);
			}
			if (!lines.SequenceEqual(before)) {
				WritePluginFile(p, lines, nl, how);
			}
		}
		return changed.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
	}

	// The plugins of these mods that stand before one they need, each moved right behind the last one it needs - as Mod Organizer does when it
	// reads the lists - and then every plugin that now stands before a moved one it needs. All others keep their places. a_first: done
	// before the first write, when there is one. Returns the ones moved
	public List<string> BehindTheirMasters(IEnumerable<string> a_mods, Action? a_first = null)
	{
		var moved = new List<string>();
		var mine = a_mods.SelectMany(m => Plugins.InMod(Mo2.ModDir(m))).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
		if (mine.Count == 0) {
			return moved;
		}
		var paths = PluginPaths();
		List<string> Needs(string a_plugin)
		{
			try {
				// (the game loads every master-flagged plugin before all others, wherever it stands)
				return !paths.TryGetValue(a_plugin, out var at) ? [] : Plugins.IsMaster(at) ? [.. Plugins.Masters(at).Where(m => paths.TryGetValue(m, out var q) && Plugins.IsMaster(q))] : Plugins.Masters(at);
			} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
				return [];
			}
		}
		foreach (var p in new[] { PluginsTxt, Path.Combine(Dir, "loadorder.txt") }.Where(File.Exists)) {
			var (lines, nl, how) = ReadPluginFile(p);
			int At(string a_plugin) => lines.FindIndex(l => !l.StartsWith('#') && string.Equals(Bare(l), a_plugin, StringComparison.OrdinalIgnoreCase));
			var before = lines.ToList();
			// (two that need each other never come to rest: each is moved so many times and no more)
			var left = lines.Count;
			var look = new Queue<string>(mine);
			while (look.TryDequeue(out var plugin) && left > 0) {
				var at = At(plugin);
				var last = at < 0 ? -1 : Needs(plugin).Select(At).DefaultIfEmpty(-1).Max();
				if (last <= at) {
					continue;
				}
				var line = lines[at];
				lines.RemoveAt(at);
				lines.Insert(last, line);
				--left;
				if (!moved.Contains(plugin, StringComparer.OrdinalIgnoreCase)) {
					moved.Add(plugin);
				}
				foreach (var needy in lines.Skip(at).Take(last - at).Where(l => !l.StartsWith('#')).Select(Bare).Where(l => Needs(l).Contains(plugin, StringComparer.OrdinalIgnoreCase)).ToList()) {
					look.Enqueue(needy);
				}
			}
			if (!lines.SequenceEqual(before)) {
				a_first?.Invoke();
				a_first = null;
				MustBeClosed("the plugin list");
				WritePluginFile(p, lines, nl, how);
			}
		}
		return moved;
	}

	// The plugins in the order they are given, except that each one another of them names as a master comes before it -
	// plugin by plugin, whichever mods hold them: two mods can each hold a plugin the other's plugin needs, and taken mod by
	// mod one of the two orders always put a plugin before its master. A plugin whose masters cannot be read, plugins that
	// need each other, and plugins that need none of the others keep the order they were given in
	public static List<(string Plugin, string Path)> InPluginMasterOrder(List<(string Plugin, string Path)> a_plugins)
	{
		if (a_plugins.Count < 2) {
			return a_plugins;
		}
		var names = a_plugins.Select(p => p.Plugin).ToHashSet(StringComparer.OrdinalIgnoreCase);
		var needs = a_plugins.Select(p => {
			try {
				return Plugins.Masters(p.Path).Where(m => names.Contains(m) && !m.Equals(p.Plugin, StringComparison.OrdinalIgnoreCase)).ToHashSet(StringComparer.OrdinalIgnoreCase);
			} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
				return new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			}
		}).ToList();
		var left = Enumerable.Range(0, a_plugins.Count).ToList();
		var placed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		var order = new List<(string, string)>(a_plugins.Count);
		while (left.Count > 0) {
			// the first one given whose masters among them are all placed; none such (they need each other): the first one left
			var free = left.FirstOrDefault(i => needs[i].All(placed.Contains), -1);
			var next = free >= 0 ? free : left[0];
			order.Add(a_plugins[next]);
			placed.Add(a_plugins[next].Plugin);
			left.Remove(next);
		}
		return order;
	}

	// plugins.txt's ticks as the file is now (name -> ticked)
	public Dictionary<string, bool> PluginMarks()
	{
		return File.Exists(PluginsTxt) ? MarksIn(ReadPluginFile(PluginsTxt).Lines) : new(StringComparer.OrdinalIgnoreCase);
	}

	// these plugins ticked or unticked as given (only lines the file has; a plugin it does not list is left to ActivatePlugins)
	public void SetPluginMarks(IReadOnlyDictionary<string, bool> a_marks)
	{
		if (a_marks.Count == 0 || !File.Exists(PluginsTxt)) {
			return;
		}
		MustBeClosed("the plugin list");
		var (lines, nl, how) = ReadPluginFile(PluginsTxt);
		var changed = false;
		for (int i = 0; i < lines.Count; ++i) {
			if (PluginLine(lines[i]) is not { } p || !a_marks.TryGetValue(p.Name, out var on) || p.On == on) {
				continue;
			}
			lines[i] = (on ? "*" : "") + p.Name;
			changed = true;
		}
		if (changed) {
			WritePluginFile(PluginsTxt, lines, nl, how);
		}
	}

	// the plugin files ticked mods other than a_except provide, the game's Data folder and Mod Organizer's overwrite
	HashSet<string> ProvidedElsewhere(IEnumerable<string> a_except)
	{
		var except = new HashSet<string>(a_except, StringComparer.OrdinalIgnoreCase);
		var provided = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		foreach (var mod in States().Where(s => s.Value == '+' && !except.Contains(s.Key)).Select(s => s.Key)) {
			provided.UnionWith(Plugins.InMod(Mo2.ModDir(mod)));
		}
		var data = Path.Combine(Mo2.GameDir, "Data");
		if (Directory.Exists(data)) {
			provided.UnionWith(Plugins.InMod(data));
		}
		provided.UnionWith(Plugins.InMod(Mo2.OverwriteDir));
		return provided;
	}

	// untick (never remove) the plugins of these mods in plugins.txt. a_keepProvided: a plugin another ticked mod (or the game's
	// Data folder) still provides stays ticked - only that mod went off, not the plugin
	public List<string> DeactivatePlugins(IEnumerable<string> a_mods, bool a_keepProvided = false)
	{
		var mods = a_mods.ToList();
		var names = mods.SelectMany(m => Plugins.InMod(Mo2.ModDir(m))).Select(n => n.ToLowerInvariant()).ToHashSet();
		if (a_keepProvided && names.Count > 0) {
			names.ExceptWith(ProvidedElsewhere(mods).Select(n => n.ToLowerInvariant()));
		}
		var off = new List<string>();
		if (names.Count == 0 || !File.Exists(PluginsTxt)) {
			return off;
		}
		MustBeClosed("the plugin list");
		var (lines, nl, how) = ReadPluginFile(PluginsTxt);
		for (int i = 0; i < lines.Count; ++i) {
			if (PluginLine(lines[i]) is { On: true } p && names.Contains(p.Name.ToLowerInvariant())) {
				off.Add(p.Name);
				lines[i] = p.Name;
			}
		}
		if (off.Count > 0) {
			WritePluginFile(PluginsTxt, lines, nl, how);
		}
		return off;
	}

	// mods that must also go off because a ticked plugin of theirs masters a plugin of a mod going off (repeats until stable)
	public Dictionary<string, string> Dependents(IEnumerable<string> a_turningOff) => DependentsOf(Mo2, States(), a_turningOff);

	// the same for mod states read earlier (the look at an old output that is used works out what a run would switch off)
	public static Dictionary<string, string> DependentsOf(Mo2Instance a_mo2, IReadOnlyDictionary<string, char> a_states, IEnumerable<string> a_turningOff)
	{
		var st = a_states;
		var off = new HashSet<string>(a_turningOff, StringComparer.OrdinalIgnoreCase);
		// every ticked mod that ships each plugin, and the game's Data folder: a master goes missing only when every copy of
		// it goes off (a second mod's copy, or the game's, keeps it there)
		var providers = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
		var data = Path.Combine(a_mo2.GameDir, "Data");
		var inData = Directory.Exists(data) ? Directory.GetFiles(data).Select(Path.GetFileName).OfType<string>().Where(Plugins.IsPlugin).ToHashSet(StringComparer.OrdinalIgnoreCase) : [];
		// (Mod Organizer's overwrite folder is in the game's Data whatever is ticked: a copy there keeps a master there too)
		inData.UnionWith(Plugins.InMod(a_mo2.OverwriteDir));
		// each mod folder listed once (the loop below repeats until nothing more goes off)
		var inModCache = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
		List<string> InMod(string a_mod) => inModCache.TryGetValue(a_mod, out var l) ? l : inModCache[a_mod] = Plugins.InMod(a_mo2.ModDir(a_mod));
		foreach (var (name, flag) in st) {
			if (flag == '+') {
				foreach (var p in InMod(name)) {
					(providers.TryGetValue(p, out var ps) ? ps : providers[p] = []).Add(name);
				}
			}
		}
		var extra = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		var mastersCache = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
		bool changed = true;
		while (changed) {
			changed = false;
			var gone = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
			foreach (var m in off) {
				foreach (var p in InMod(m)) {
					gone.TryAdd(p, m);
				}
			}
			foreach (var (name, flag) in st) {
				if (flag != '+' || off.Contains(name)) {
					continue;
				}
				foreach (var p in InMod(name)) {
					var full = Path.Combine(a_mo2.ModDir(name), p);
					if (!mastersCache.TryGetValue(full, out var ms)) {
						try {
							ms = Plugins.Masters(full);
						} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
							// a plugin whose masters are not known may need one that goes off: it is never left on as if it needed none
							throw new IOException($"the plugin {p} of the mod {name} could not be read to see which plugins it needs ({e.Message}) - close whatever holds it, or put a whole copy of it back if the file is damaged, then start again", e);
						}
						mastersCache[full] = ms;
					}
					// (the off set ignores case: the setup may spell a mod otherwise than the list - "output a" / "Output A")
					var hit = ms.FirstOrDefault(m => gone.ContainsKey(m) && !inData.Contains(m) && providers.TryGetValue(m, out var ps) && ps.All(off.Contains));
					if (hit != null) {
						extra[name] = Reasons.Of(Reasons.NeedsFrom, p, hit, gone[hit]);
						off.Add(name);
						changed = true;
						break;
					}
				}
			}
		}
		return extra;
	}
}
