// Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner - GPL-3.0-or-later. Code taken from here keeps this line (CREDIT.txt)
using System.Windows;
using System.Windows.Media;

namespace ToolRunner.App;

// a share done as a ring, clockwise from the top. Drawn only when its value or its size changes: an idle window draws nothing
public sealed class Ring : FrameworkElement
{
	static DependencyProperty Make<T>(string a_name, T a_default) =>
		DependencyProperty.Register(a_name, typeof(T), typeof(Ring), new FrameworkPropertyMetadata(a_default, FrameworkPropertyMetadataOptions.AffectsRender));

	public static readonly DependencyProperty ValueProperty = Make(nameof(Value), 0.0);
	public static readonly DependencyProperty ThicknessProperty = Make(nameof(Thickness), 10.0);
	public static readonly DependencyProperty TrackProperty = Make<Brush?>(nameof(Track), null);
	public static readonly DependencyProperty FillProperty = Make<Brush?>(nameof(Fill), null);

	public double Value { get => (double)GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
	public double Thickness { get => (double)GetValue(ThicknessProperty); set => SetValue(ThicknessProperty, value); }
	public Brush? Track { get => (Brush?)GetValue(TrackProperty); set => SetValue(TrackProperty, value); }
	public Brush? Fill { get => (Brush?)GetValue(FillProperty); set => SetValue(FillProperty, value); }

	double Share => double.IsNaN(Value) ? 0 : Math.Clamp(Value, 0, 1);

	// where a share ends on a ring of this radius around a_middle
	public static Point EndOf(double a_share, Point a_middle, double a_radius)
	{
		var turn = 2 * Math.PI * a_share;
		return new Point(a_middle.X + a_radius * Math.Sin(turn), a_middle.Y - a_radius * Math.Cos(turn));
	}

	protected override void OnRender(DrawingContext a_dc)
	{
		var radius = (Math.Min(ActualWidth, ActualHeight) - Thickness) / 2;
		if (radius <= 0) {
			return;
		}
		var middle = new Point(ActualWidth / 2, ActualHeight / 2);
		a_dc.DrawEllipse(null, new Pen(Track, Thickness), middle, radius, radius);
		var share = Share;
		if (share <= 0) {
			return;
		}
		var pen = new Pen(Fill, Thickness) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
		// (an arc that ends where it starts is no arc: a whole ring is a circle)
		if (share >= 0.999) {
			a_dc.DrawEllipse(null, pen, middle, radius, radius);
			return;
		}
		var arc = new StreamGeometry();
		using (var g = arc.Open()) {
			g.BeginFigure(EndOf(0, middle, radius), false, false);
			g.ArcTo(EndOf(share, middle, radius), new Size(radius, radius), 0, share > 0.5, SweepDirection.Clockwise, true, false);
		}
		arc.Freeze();
		a_dc.DrawGeometry(null, pen, arc);
	}

	// a screen reader reads it as a picture with its name and the share done
	protected override System.Windows.Automation.Peers.AutomationPeer OnCreateAutomationPeer() => new RingPeer(this);

	sealed class RingPeer(Ring a_owner) : System.Windows.Automation.Peers.FrameworkElementAutomationPeer(a_owner)
	{
		protected override string GetClassNameCore() => nameof(Ring);
		protected override System.Windows.Automation.Peers.AutomationControlType GetAutomationControlTypeCore() => System.Windows.Automation.Peers.AutomationControlType.Image;
		protected override string GetItemStatusCore() => $"{((Ring)Owner).Share * 100:0}%";
	}
}
