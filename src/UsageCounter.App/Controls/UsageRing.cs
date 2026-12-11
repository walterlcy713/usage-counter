using System.Windows;
using System.Windows.Media;

namespace UsageCounter.App.Controls;

/// <summary>A progress ring: a track circle plus an arc from 12 o'clock, clockwise, with round caps.</summary>
public sealed class UsageRing : FrameworkElement
{
    private static readonly Brush DefaultTrack = Presentation.Palette.Frozen(Color.FromArgb(64, 127, 127, 127));

    public static readonly DependencyProperty PercentProperty = Register(nameof(Percent), 0.0);
    public static readonly DependencyProperty DiameterProperty = Register(nameof(Diameter), 22.0, FrameworkPropertyMetadataOptions.AffectsMeasure);
    public static readonly DependencyProperty StrokeProperty = Register(nameof(Stroke), 4.0);
    public static readonly DependencyProperty RingBrushProperty = Register<Brush?>(nameof(RingBrush), Brushes.Gray);
    public static readonly DependencyProperty TrackBrushProperty = Register<Brush?>(nameof(TrackBrush), DefaultTrack);

    public double Percent { get => (double)GetValue(PercentProperty); set => SetValue(PercentProperty, value); }
    public double Diameter { get => (double)GetValue(DiameterProperty); set => SetValue(DiameterProperty, value); }
    public double Stroke { get => (double)GetValue(StrokeProperty); set => SetValue(StrokeProperty, value); }
    public Brush? RingBrush { get => (Brush?)GetValue(RingBrushProperty); set => SetValue(RingBrushProperty, value); }
    public Brush? TrackBrush { get => (Brush?)GetValue(TrackBrushProperty); set => SetValue(TrackBrushProperty, value); }

    private static DependencyProperty Register<T>(string name, T fallback,
        FrameworkPropertyMetadataOptions options = FrameworkPropertyMetadataOptions.AffectsRender) =>
        DependencyProperty.Register(name, typeof(T), typeof(UsageRing),
            new FrameworkPropertyMetadata(fallback, options | FrameworkPropertyMetadataOptions.AffectsRender));

    protected override Size MeasureOverride(Size availableSize) => new(Diameter, Diameter);

    protected override void OnRender(DrawingContext dc)
    {
        var radius = (Diameter - Stroke) / 2;
        if (radius <= 0)
            return;
        var centre = new Point(Diameter / 2, Diameter / 2);
        dc.DrawEllipse(null, new Pen(TrackBrush, Stroke), centre, radius, radius);

        var percent = Percent;
        if (percent <= 0 || double.IsNaN(percent))
            return;

        var pen = new Pen(RingBrush, Stroke) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        if (percent >= 100)
        {
            dc.DrawEllipse(null, pen, centre, radius, radius);
            return;
        }

        var angle = 2 * Math.PI * percent / 100;
        var start = new Point(centre.X, centre.Y - radius);
        var end = new Point(centre.X + radius * Math.Sin(angle), centre.Y - radius * Math.Cos(angle));
        var arc = new StreamGeometry();
        using (var ctx = arc.Open())
        {
            ctx.BeginFigure(start, isFilled: false, isClosed: false);
            ctx.ArcTo(end, new Size(radius, radius), 0, isLargeArc: angle > Math.PI, SweepDirection.Clockwise, isStroked: true, isSmoothJoin: false);
        }
        arc.Freeze();
        dc.DrawGeometry(null, pen, arc);
    }
}
