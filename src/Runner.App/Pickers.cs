// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
namespace ToolRunner.App;

// where a Windows file or folder picker opens
public static class Pickers
{
	// a test that presses every button names a made-up folder here, so no picker of it ever stands in a real one
	public const string Variable = "ToolRunnerPickersStartAt";

	// a_place: the folder a setting names now ("": the one Windows remembers)
	public static string Start(string? a_place = null) => Environment.GetEnvironmentVariable(Variable) is { Length: > 0 } asked ? asked : a_place ?? "";
}
