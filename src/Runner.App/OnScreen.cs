using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace ToolRunner.App;

// A box that is as tall as what it holds stays on its screen. It opens in the middle of the window it belongs to and grows
// downwards from there: New setup with the tools it found went past the bottom of the screen, and its own buttons with it.
public static class OnScreen
{
	[StructLayout(LayoutKind.Sequential)]
	struct Rect
	{
		public int Left, Top, Right, Bottom;
	}

	[StructLayout(LayoutKind.Sequential)]
	struct MonitorInfo
	{
		public int Size;
		public Rect Whole, Work;
		public uint Flags;
	}

	[DllImport("user32.dll")]
	static extern nint MonitorFromWindow(nint a_window, uint a_flags);

	[DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetMonitorInfoW")]
	[return: MarshalAs(UnmanagedType.Bool)]
	static extern bool GetMonitorInfo(nint a_monitor, ref MonitorInfo a_info);

	const uint Nearest = 2;

	// the top a box of that height needs to end above the bottom of its screen; never above the screen's own top, where its
	// title bar would be out of reach
	public static double TopFor(double a_top, double a_height, double a_roomTop, double a_roomBottom) =>
		Math.Max(a_roomTop, Math.Min(a_top, a_roomBottom - a_height));

	// every window sized by its content, for as long as it is (one the player has sized is theirs)
	public static void KeepEveryBox() => EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent, new RoutedEventHandler((a_s, _) => {
		var w = (Window)a_s;
		if (w.Owner == null || App.Headless || w.SizeToContent == SizeToContent.Manual) {
			return;
		}
		Keep(w);
		w.SizeChanged += (_, _) => {
			if (w.SizeToContent != SizeToContent.Manual && w.WindowState == WindowState.Normal) {
				Keep(w);
			}
		};
	}));

	static void Keep(Window a_w)
	{
		if (PresentationSource.FromVisual(a_w) is not HwndSource { CompositionTarget: { } target } source) {
			return;
		}
		var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
		if (!GetMonitorInfo(MonitorFromWindow(source.Handle, Nearest), ref info)) {
			return;
		}
		// (Windows counts in the screen's own dots, a window in its units)
		var (top, bottom) = (target.TransformFromDevice.Transform(new Point(0, info.Work.Top)).Y, target.TransformFromDevice.Transform(new Point(0, info.Work.Bottom)).Y);
		if (a_w.MaxHeight > bottom - top) {
			a_w.MaxHeight = bottom - top;
		}
		var fits = TopFor(a_w.Top, Math.Min(a_w.ActualHeight, bottom - top), top, bottom);
		if (Math.Abs(fits - a_w.Top) > 0.5) {
			a_w.Top = fits;
		}
	}
}
