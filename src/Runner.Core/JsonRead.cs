// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
using System.Text.Json;
using System.Text.Json.Nodes;

namespace ToolRunner;

// How every JSON file is read into nodes. A name written twice in one object reads without a word and then fails at the first look
// into that object, with an error no reader of a file expects. Refused where the file is read, it is a file that does not read -
// with the name said - and every reader already knows what to do with one
public static class JsonRead
{
	// a file a program wrote
	public static readonly JsonDocumentOptions Plain = new() { AllowDuplicateProperties = false };

	// a file a person may have written: comments and a last comma are allowed
	public static readonly JsonDocumentOptions ByHand = new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true, AllowDuplicateProperties = false };

	// every text in a tree, where it stands: there it can be replaced (ReplaceWith) or taken out of its Parent
	public static List<(JsonValue At, string Text)> Texts(JsonNode? a_in) => a_in switch {
		JsonValue v => v.TryGetValue<string>(out var text) ? [(v, text)] : [],
		JsonArray list => [.. list.SelectMany(Texts)],
		JsonObject o => [.. o.SelectMany(p => Texts(p.Value))],
		_ => [],
	};
}

// A small store beside the setups, one for all of them: what is known of a thing by its name, in one file
public sealed class Store<T>(string a_name)
{
	string FileOf(Setup a_setup) => Path.Combine(Path.GetDirectoryName(a_setup.File) ?? "", a_name);

	// a store that does not read is no store
	public Dictionary<string, T> Load(Setup a_setup) => Files.Or([], () => Read(a_setup, Files.ReadShared));

	Dictionary<string, T> Read(Setup a_setup, Func<string, byte[]> a_read)
	{
		var known = new Dictionary<string, T>(StringComparer.OrdinalIgnoreCase);
		var f = FileOf(a_setup);
		try {
			foreach (var (k, v) in File.Exists(f) ? JsonSerializer.Deserialize<Dictionary<string, T>>(a_read(f)) ?? [] : []) {
				known[k] = v;
			}
		} catch (JsonException) {
			// (a damaged one is made anew)
		}
		return known;
	}

	public void Change(Setup a_setup, Action<Dictionary<string, T>> a_change)
	{
		// (held by another program it is waited for, and then left as it is: written over unread, what every other setup had in it was gone)
		var known = Read(a_setup, Files.ReadPatiently);
		a_change(known);
		Files.WriteAtomic(FileOf(a_setup), JsonSerializer.Serialize(known, JsonWrite.Indented));
	}
}

// How JSON is written, each way made once for the whole program. A set of options made anew for one write is no small thing: each
// set builds and keeps its own picture of every type it writes
public static class JsonWrite
{
	// one value to a line
	public static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

	// ... with every letter written as it is (a name with an accent or a non-Latin letter reads as itself in the file)
	public static readonly JsonSerializerOptions IndentedLetters = new() { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
}
