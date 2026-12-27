// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
using System.Text.Json;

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
