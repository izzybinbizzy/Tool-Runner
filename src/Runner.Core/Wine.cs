using System.ComponentModel;
using System.Runtime.InteropServices;

namespace ToolRunner;

// Linux: the program, Mod Organizer and the tools run there under Wine, or under Proton, which is Valve's Wine for Steam. Most of
// Windows is there, some of it is missing or does nothing, and this says which side the program is on. Everything that is done
// another way on Linux asks Here, so each such place is found by looking for it.
public static class Wine
{
	[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
	delegate nint GetVersion();

	// Wine's version ("9.0"), null on Windows. Wine's own ntdll.dll exports it for exactly this question, Windows' has no such
	// name. (A Wine that is told to hide itself does not export it: it is then taken for Windows, as it asks to be)
	public static string? Version { get; } = Read();

	static string? Read()
	{
		if (!NativeLibrary.TryLoad("ntdll.dll", out var ntdll) || !NativeLibrary.TryGetExport(ntdll, "wine_get_version", out var at)) {
			return null;
		}
		return Marshal.PtrToStringUTF8(Marshal.GetDelegateForFunctionPointer<GetVersion>(at)()) ?? "";
	}

	// (the offline tests answer for it)
	public static bool Here { get; set; } = Version != null;

	const uint CREATE_NEW_CONSOLE = 0x10, CREATE_UNICODE_ENVIRONMENT = 0x400;
	const int STARTF_USESHOWWINDOW = 1;

	[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
	struct STARTUPINFO
	{
		public int cb;
		public string? lpReserved, lpDesktop, lpTitle;
		public int dwX, dwY, dwXSize, dwYSize, dwXCountChars, dwYCountChars, dwFillAttribute, dwFlags;
		public short wShowWindow, cbReserved2;
		public nint lpReserved2, hStdInput, hStdOutput, hStdError;
	}

	[StructLayout(LayoutKind.Sequential)]
	struct PROCESS_INFORMATION
	{
		public nint hProcess, hThread;
		public int dwProcessId, dwThreadId;
	}

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	static extern bool CreateProcessW(string? a_app, char[] a_cmd, nint a_pa, nint a_ta, bool a_inherit, uint a_flags, nint a_env,
		string a_cwd, ref STARTUPINFO a_si, out PROCESS_INFORMATION a_pi);

	[DllImport("kernel32.dll")]
	static extern bool CloseHandle(nint a_h);

	// A program started on its own. Windows' management service, which starts it there, cannot be told how to show a window under
	// Wine and refuses (0x80041002, measured). It is not needed either: what it is asked for on Windows is a process outside a
	// job that would limit it, and nothing here puts this program into one. None of this program's own files and pipes go along:
	// a Mod Organizer that held the end of one kept whoever read this program's output waiting
	public static int Start(string a_commandLine, string a_cwd, int a_show)
	{
		var si = new STARTUPINFO { cb = Marshal.SizeOf<STARTUPINFO>(), dwFlags = STARTF_USESHOWWINDOW, wShowWindow = (short)a_show };
		// (CreateProcessW may write into the command line: a writable, zero-ended buffer)
		if (!CreateProcessW(null, (a_commandLine + "\0").ToCharArray(), 0, 0, false, CREATE_NEW_CONSOLE | CREATE_UNICODE_ENVIRONMENT, 0, a_cwd, ref si, out var pi)) {
			var code = Marshal.GetLastWin32Error();
			throw new InvalidOperationException($"Windows could not start {a_commandLine} (code {code}: {new Win32Exception(code).Message})");
		}
		CloseHandle(pi.hThread);
		CloseHandle(pi.hProcess);
		return pi.dwProcessId;
	}
}
