// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
using System.Text;

namespace ToolRunner;

// a plugin's file that was read and is not whole (never one that only could not be read just now)
public sealed class DamagedPluginException(string a_message, Exception? a_inner = null) : IOException(a_message, a_inner);

// Plugin headers: the master list (so switching a mod off never leaves a plugin without its master - a start-up crash) and
// the master flag (where a new master-flagged plugin goes in the load order).
public static class Plugins
{
	static readonly string[] Ext = [".esp", ".esm", ".esl"];

	public static bool IsPlugin(string a_name) => Ext.Any(e => a_name.EndsWith(e, StringComparison.OrdinalIgnoreCase));

	public static List<string> InMod(string a_modDir) => TryInMod(a_modDir, out var plugins) ? plugins : [];

	// the plugins of a mod's folder; false when the folder is there and would not be read - its plugins are then not known,
	// which is not the same as having none
	public static bool TryInMod(string a_modDir, out List<string> a_plugins)
	{
		try {
			a_plugins = Directory.Exists(a_modDir) ? Directory.GetFiles(a_modDir).Select(Path.GetFileName).OfType<string>().Where(IsPlugin).ToList() : [];
			return true;
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			a_plugins = [];
			return false;
		}
	}

	// A plugin's masters as last read, with the file's time and size then: read again only when the file changed. What a run
	// switches off, each preview and the Plan tab (worked out again after every change while it shows) ask for the masters of
	// every ticked plugin - on a list of 1,200 plugins, each header read again every time. A file written in the last two
	// seconds is always read again: a second write within the clock's tick of the first could leave its time and size as they were
	static readonly System.Collections.Concurrent.ConcurrentDictionary<string, (DateTime Stamp, long Size, string[] Masters)> s_masters = new(StringComparer.OrdinalIgnoreCase);
	static readonly TimeSpan MastersSettled = TimeSpan.FromSeconds(2);

	// the clock the two seconds are counted on (the offline tests hold it still)
	public static Func<DateTime> UtcNow { get; set; } = () => DateTime.UtcNow;

	// The plugins a plugin needs. A file that is no plugin (it does not begin as one) needs none. One that begins as a plugin
	// and ends before its header is whole, or whose header does not add up, throws an IOException: its masters are not known,
	// and it is never taken for a plugin that needs none (nor kept)
	public static List<string> Masters(string a_path)
	{
		var info = new FileInfo(a_path);
		var settled = info.Exists && UtcNow() - info.LastWriteTimeUtc >= MastersSettled;
		if (settled && s_masters.TryGetValue(a_path, out var known) && known.Stamp == info.LastWriteTimeUtc && known.Size == info.Length) {
			return [.. known.Masters];
		}
		var read = ReadMasters(a_path);
		if (settled) {
			// (never without end: a load order has a few thousand plugins at most)
			if (s_masters.Count > 20000) {
				s_masters.Clear();
			}
			s_masters[a_path] = (info.LastWriteTimeUtc, info.Length, [.. read]);
		}
		return read;
	}

	static List<string> ReadMasters(string a_path)
	{
		var outList = new List<string>();
		using var fs = new FileStream(a_path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
		var head = new byte[24];
		// one Read may stop short of what was asked (a network drive): read until the header is whole or the file ends
		var got = fs.ReadAtLeast(head, 24, false);
		var name = Path.GetFileName(a_path);
		if (got < 4 || Encoding.ASCII.GetString(head, 0, 4) != "TES4") {
			// (one to three bytes that are how a plugin begins: a plugin cut short, not a file that is none)
			if (got is > 0 and < 4 && "TES4"u8[..got].SequenceEqual(head.AsSpan(0, got))) {
				throw new DamagedPluginException($"{name} ends inside its header");
			}
			return outList;
		}
		if (got < 24) {
			throw new DamagedPluginException($"{name} ends inside its header");
		}
		var size = BitConverter.ToUInt32(head, 4);
		if (size > 16 * 1024 * 1024) {
			throw new DamagedPluginException($"{name}'s header says it is {size:#,0} bytes long, more than a plugin's header can be");
		}
		var data = new byte[size];
		try {
			fs.ReadExactly(data);
		} catch (EndOfStreamException e) {
			throw new DamagedPluginException($"{name} ends inside its header", e);
		}
		// a field over 65,535 bytes long (the list of overridden records in a big master) has its length in an XXXX field before it
		uint big = 0;
		var i = 0;
		while (i + 6 <= data.Length) {
			var type = Encoding.ASCII.GetString(data, i, 4);
			long len = big != 0 ? big : BitConverter.ToUInt16(data, i + 4);
			big = 0;
			if (i + 6 + len > data.Length) {
				throw new DamagedPluginException($"{name}'s header does not add up (a field of it runs past its end)");
			}
			if (type == "XXXX" && len == 4) {
				big = BitConverter.ToUInt32(data, i + 6);
			} else if (type == "MAST") {
				var body = data.AsSpan(i + 6, (int)len);
				var z = body.IndexOf((byte)0);
				// (read as the file's name reads in Windows: a Cyrillic master read letter by letter is never found, and would
				// count as missing)
				outList.Add(Files.DecodeName(z >= 0 ? body[..z] : body));
			}
			i += 6 + (int)len;
		}
		if (i != data.Length || big != 0) {
			throw new DamagedPluginException($"{name}'s header does not add up (bytes left after its last field)");
		}
		return outList;
	}

	// What is wrong with a plugin's file, in words; null when nothing is, or when it cannot be told right now (another program holds it).
	// A power cut or a download that broke off leaves one empty, full of zeros or cut short, and the game is given it all the same
	public static string? Damage(string a_path)
	{
		var name = Path.GetFileName(a_path);
		try {
			// (what the header's look keeps says it for nearly every plugin, with no file opened again)
			if (Masters(a_path).Count > 0 || Header(a_path) is { Begins: true }) {
				return null;
			}
			using var fs = new FileStream(a_path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
			Span<byte> head = stackalloc byte[4];
			var got = fs.ReadAtLeast(head, 4, false);
			return got == 0 ? $"{name} is a file with nothing in it" : got == 4 && head.SequenceEqual("TES4"u8) ? null : head[..got].ContainsAnyExcept((byte)0) ? $"{name} does not begin as a plugin does" : $"{name} holds zeros where a plugin begins";
		} catch (DamagedPluginException e) {
			return e.Message;
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			return null;
		}
	}

	// the record types a plugin holds: the labels of its top-level groups, read off their headers only (the file is not parsed)
	public static HashSet<string> TopGroups(string a_path)
	{
		var outSet = new HashSet<string>(StringComparer.Ordinal);
		using var fs = new FileStream(a_path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
		var head = new byte[24];
		if (fs.ReadAtLeast(head, 24, false) < 24 || Encoding.ASCII.GetString(head, 0, 4) != "TES4") {
			return outSet;
		}
		fs.Seek(BitConverter.ToUInt32(head, 4), SeekOrigin.Current);
		while (fs.Position + 24 <= fs.Length && fs.ReadAtLeast(head, 24, false) == 24) {
			var size = BitConverter.ToUInt32(head, 4);
			if (Encoding.ASCII.GetString(head, 0, 4) != "GRUP" || size < 24) {
				break;
			}
			outSet.Add(Encoding.ASCII.GetString(head, 8, 4));
			fs.Seek(size - 24, SeekOrigin.Current);
		}
		return outSet;
	}

	// what a plugin holds, read off record and group HEADERS only (nothing decompressed): its top-level group labels, "TREE" also
	// for a STAT record flagged "Has Tree LOD" (flag 0x40), and with a_land "LAND" when a worldspace group holds a landscape record
	public static HashSet<string> Kinds(string a_path, bool a_land)
	{
		var outSet = new HashSet<string>(StringComparer.Ordinal);
		using var fs = new FileStream(a_path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
		var head = new byte[24];
		if (fs.ReadAtLeast(head, 24, false) < 24 || Encoding.ASCII.GetString(head, 0, 4) != "TES4") {
			return outSet;
		}
		fs.Seek(BitConverter.ToUInt32(head, 4), SeekOrigin.Current);
		while (fs.Position + 24 <= fs.Length && fs.ReadAtLeast(head, 24, false) == 24) {
			var size = BitConverter.ToUInt32(head, 4);
			if (Encoding.ASCII.GetString(head, 0, 4) != "GRUP" || size < 24) {
				break;
			}
			var label = Encoding.ASCII.GetString(head, 8, 4);
			outSet.Add(label);
			var end = fs.Position - 24 + size;
			if ((label == "STAT" && !outSet.Contains("TREE")) || (label == "WRLD" && a_land && !outSet.Contains("LAND"))) {
				// inside the group: a nested group's header is stepped into, a record is skipped by its data size
				while (fs.Position + 24 <= end && fs.ReadAtLeast(head, 24, false) == 24) {
					var type = Encoding.ASCII.GetString(head, 0, 4);
					if (type == "GRUP") {
						continue;
					}
					if (label == "STAT" && (BitConverter.ToUInt32(head, 8) & 0x40) != 0) {
						outSet.Add("TREE");
						break;
					}
					if (label == "WRLD" && type == "LAND") {
						outSet.Add("LAND");
						break;
					}
					fs.Seek(BitConverter.ToUInt32(head, 4), SeekOrigin.Current);
				}
			}
			fs.Seek(end, SeekOrigin.Begin);
		}
		return outSet;
	}

	// a light plugin takes no full load-order slot: an .esl file, or an .esp / .esm whose TES4 record carries the light flag (0x200)
	public static bool IsLight(string a_path) => LightOrNot(a_path) == true;

	// light or full; null when the file cannot be read (it is neither said to be light nor counted as full)
	public static bool? LightOrNot(string a_path) =>
		a_path.EndsWith(".esl", StringComparison.OrdinalIgnoreCase) ? true : HeaderFlags(a_path) is { } f ? (f & 0x200) != 0 : null;

	// A plugin's flags as last read, with the file's time and size then: read again only when the file changed. A run asks for the
	// master flag of every plugin in the load order after each step (for each placement rule, in both order files) - on a list of
	// 1,200 plugins that is thousands of files opened every time
	static readonly System.Collections.Concurrent.ConcurrentDictionary<string, (DateTime Stamp, long Size, (uint Flags, bool Begins) Head)> s_flags = new(StringComparer.OrdinalIgnoreCase);

	// the TES4 record's flags; 0 when the file is not a plugin; null when it cannot be read
	static uint? HeaderFlags(string a_path) => Header(a_path)?.Flags;

	// the same, and whether the file begins as a plugin does
	static (uint Flags, bool Begins)? Header(string a_path)
	{
		(uint, bool)? asRead = null;
		try {
			var info = new FileInfo(a_path);
			if (!info.Exists) {
				return null;
			}
			if (s_flags.TryGetValue(a_path, out var known) && known.Stamp == info.LastWriteTimeUtc && known.Size == info.Length) {
				asRead = known.Head;
				// (one written a moment ago is read again, as for its masters: a flag set in it changes neither its size nor, at once, its time)
				if (UtcNow() - info.LastWriteTimeUtc >= MastersSettled) {
					return asRead;
				}
			}
			using var fs = new FileStream(a_path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
			var h = new byte[12];
			var begins = fs.ReadAtLeast(h, 12, false) == 12 && Encoding.ASCII.GetString(h, 0, 4) == "TES4";
			var head = (begins ? BitConverter.ToUInt32(h, 8) : 0, begins);
			// (never without end: a load order has a few thousand plugins at most)
			if (s_flags.Count > 20000) {
				s_flags.Clear();
			}
			s_flags[a_path] = (info.LastWriteTimeUtc, info.Length, head);
			return head;
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			// (another program holds it: what was read of it stands, as nothing says it changed)
			return asRead;
		}
	}

	// ESM-flagged (TES4 record flag bit 0) or an .esm file
	public static bool IsMaster(string a_path)
	{
		// the game loads every .esl in the master block too, flagged or not
		return a_path.EndsWith(".esm", StringComparison.OrdinalIgnoreCase) || a_path.EndsWith(".esl", StringComparison.OrdinalIgnoreCase) ||
		       ((HeaderFlags(a_path) ?? 0) & 1) != 0;
	}
}
