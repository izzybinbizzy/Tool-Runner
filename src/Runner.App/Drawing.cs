// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
namespace ToolRunner.App;

// How the window is drawn: always without the graphics card. A page of text and a few bars gains nothing from one, and WPF's
// hardware path holds some 24 MB more for as long as the window is open and starts about a third slower (measured on a busy
// PC: 77 MB of private memory with it, 53 without).
public static class Drawing
{
	// before the first window exists: WPF takes the mode once, for the whole process
	public static void Apply() => System.Windows.Media.RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;

	// Windows' own "show animations" switch (Settings > Accessibility > Visual effects): off means nothing in this window moves
	// by itself either
	public static bool Motion => System.Windows.SystemParameters.ClientAreaAnimation;
}
