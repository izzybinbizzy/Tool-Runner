// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
using System.Text;

namespace ToolRunner;

// Which character a save belongs to (pick the character for the in-game steps). Only the start of a save's
// header is read - the layout the UESP wiki documents for Skyrim Special Edition saves: "TESV_SAVEGAME", the header's size, its
// version, the save number, then the player's name (a 16-bit length and its characters). Nothing else of the save is touched.
public static class SaveHeader
{
	const string Magic = "TESV_SAVEGAME";

	// The Windows Western code page the game writes names in. A game in Russian, Polish, Japanese ... writes them as UTF-8; a Western
	// name with an accent in the old code page is never valid UTF-8, so the two are told apart
	static readonly Encoding Western = CodePagesEncodingProvider.Instance.GetEncoding(1252)!;

	// what a power cut or a full disk left of a save as the game wrote it: nothing, or zeros. One that cannot be read right now is not
	// known to be damaged, and is not called so
	public static bool Damaged(string a_file)
	{
		try {
			using var fs = Files.Open(a_file);
			var start = new byte[Magic.Length];
			return !start.AsSpan(0, fs.ReadAtLeast(start, start.Length, false)).ContainsAnyExcept((byte)0);
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			return false;
		}
	}

	// the player's name in a save, or null when the file is no save this reads (locked, cut short, another game's)
	public static string? PlayerName(string a_file)
	{
		try {
			using var fs = Files.Open(a_file);
			using var r = new BinaryReader(fs, Encoding.Latin1);
			if (fs.Length < Magic.Length + 14 || Encoding.ASCII.GetString(r.ReadBytes(Magic.Length)) != Magic) {
				return null;
			}
			r.ReadUInt32();
			r.ReadUInt32();
			r.ReadUInt32();
			var len = r.ReadUInt16();
			if (len == 0 || len > 256 || fs.Position + len > fs.Length) {
				return null;
			}
			var name = Files.DecodeName(r.ReadBytes(len), Western).Trim();
			return name == "" ? null : name;
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException or EndOfStreamException) {
			return null;
		}
	}

	// every character with a save in a folder, the most recently played first
	public static List<string> Characters(string a_savesDir) => [.. SavesPerCharacter(a_savesDir).Select(c => c.Name)];

	// every character with a save in a folder, the most recently played first: how many saves each has and when its newest was made
	public static List<(string Name, int Saves, DateTime Newest)> SavesPerCharacter(string a_savesDir)
	{
		if (!Directory.Exists(a_savesDir)) {
			return [];
		}
		try {
			return [.. new DirectoryInfo(a_savesDir).EnumerateFiles("*.ess").Select(f => (Name: PlayerName(f.FullName), At: f.LastWriteTimeUtc)).Where(x => x.Name != null)
				.GroupBy(x => x.Name!, StringComparer.OrdinalIgnoreCase)
				.Select(g => (Name: g.MaxBy(x => x.At).Name!, Saves: g.Count(), Newest: g.Max(x => x.At)))
				.OrderByDescending(c => c.Newest)];
		} catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
			return [];
		}
	}
}
