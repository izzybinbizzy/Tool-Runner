// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace ToolRunner.App;

// The usable area of the monitor a window stands on, in the window's own units. SystemParameters.WorkArea is the primary
// monitor's: a box sized or kept on screen by it on a second monitor (above, beside, smaller) was sized for the wrong screen,
// and one moved to fit it left its owner's monitor
public static partial class Screens
{
	[StructLayout(LayoutKind.Sequential)]
	struct Rect32
	{
		public int Left, Top, Right, Bottom;
	}

	[StructLayout(LayoutKind.Sequential)]
	struct MonitorInfo
	{
		public int Size;
		public Rect32 Monitor, Work;
		public uint Flags;
	}

	const uint NearestMonitor = 2;

	[LibraryImport("user32.dll")]
	private static partial nint MonitorFromWindow(nint a_hwnd, uint a_flags);

	[LibraryImport("user32.dll", EntryPoint = "GetMonitorInfoW")]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static partial bool GetMonitorInfo(nint a_monitor, ref MonitorInfo a_info);

	// a_window: the window itself once it has its handle, else the window it belongs to (a box about to open on its owner);
	// the primary monitor's area when neither has a handle yet, or Windows does not say
	public static Rect WorkArea(Window? a_window)
	{
		if (a_window != null && new WindowInteropHelper(a_window).Handle is var hwnd && hwnd != 0 && MonitorFromWindow(hwnd, NearestMonitor) is var monitor && monitor != 0) {
			var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
			if (GetMonitorInfo(monitor, ref info) && PresentationSource.FromVisual(a_window)?.CompositionTarget?.TransformFromDevice is { } toUnits) {
				var w = info.Work;
				var topLeft = toUnits.Transform(new Point(w.Left, w.Top));
				var bottomRight = toUnits.Transform(new Point(w.Right, w.Bottom));
				return new Rect(topLeft, bottomRight);
			}
		}
		return SystemParameters.WorkArea;
	}
}
