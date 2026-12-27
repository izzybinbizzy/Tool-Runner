// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
using System.Diagnostics;

namespace ToolRunner;

// A command file run inside Mod Organizer without a console. Mod Organizer gives each program it starts a window of its own, and the
// command interpreter's is an empty black one in front of whatever the player does: what its program prints goes into a file. It
// cannot be told otherwise, so this very program is what it starts: one that starts the interpreter with no window, waits for it
// and ends with its code
public static class Quiet
{
	// the word this program is started with, the command file after it
	public const string Word = "command-file";

	// this program (null: the interpreter is started straight, as the offline tests have it)
	public static string? Program { get; set; } = Environment.ProcessPath;

	static string Shell => Path.Combine(Environment.SystemDirectory, "cmd.exe");

	// What Mod Organizer is asked to start for a_file (a path without spaces), and its arguments. The interpreter itself where this program
	// is no file of its own (built and run from the source), or lies in a mod: those are started another way
	public static (string Program, string Args) For(string a_file, Mo2Instance a_mo2) =>
		Program is { } own && !Path.GetFileNameWithoutExtension(own).Equals("dotnet", StringComparison.OrdinalIgnoreCase) && !Files.IsUnder(own, a_mo2.ModsDir)
			? (own, $"{Word} {a_file}") : (Shell, "/c " + a_file);

	// The other end of it. Only a command file this program wrote is run: the word on its command line starts nothing else
	public static int Run(string a_file)
	{
		const int NotRun = 3;
		if (!a_file.EndsWith(".cmd", StringComparison.OrdinalIgnoreCase) || !Files.IsUnder(a_file, Brand.WorkRoot) || !File.Exists(a_file)) {
			return NotRun;
		}
		var psi = new ProcessStartInfo(Shell, "/c \"" + Path.GetFullPath(a_file) + "\"") { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Path.GetDirectoryName(Path.GetFullPath(a_file))! };
		using var p = Process.Start(psi);
		if (p == null) {
			return NotRun;
		}
		p.WaitForExit();
		return p.ExitCode;
	}
}
