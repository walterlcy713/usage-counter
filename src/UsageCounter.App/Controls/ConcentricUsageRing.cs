using System.Windows;
using System.Windows.Media;

namespace UsageCounter.App.Controls;

/// <summary>
/// A concentric dual-ring progress indicator: outer ring for the primary (5-hour) Window
/// and an optional inner ring for the weekly Window, drawn clockwise from 12 o'clock.
/// </summary>
public sealed class ConcentricUsageRing : FrameworkElement
{
    private static readonly Brush DefaultTrack = Presentation.Palette.Frozen(Color.FromArgb(48, 127, 127, 127));

    public static readonly DependencyProperty DiameterProperty = Register(nameof(Diameter), 28.0, FrameworkPropertyMetadataOptions.AffectsMeasure);
    public static readonly DependencyProperty OuterStrokeProperty = Register(nameof(OuterStroke), 3.2);
    public static readonly DependencyProperty InnerStrokeProperty = Register(nameof(InnerStroke), 2.6);
    public static readonly DependencyProperty RingGapProperty = Register(nameof(RingGap), 1.6);
    public static readonly DependencyProperty OuterPercentProperty = Register(nameof(OuterPercent), 0.0);
    public static readonly DependencyProperty OuterBrushProperty = Register<Brush?>(nameof(OuterBrush), Brushes.Gray);
    public static readonly DependencyProperty HasInnerProperty = Register(nameof(HasInner), false);
    public static readonly DependencyProperty InnerPercentProperty = Register(nameof(InnerPercent), 0.0);
    public static readonly DependencyProperty InnerBrushProperty = Register<Brush?>(nameof(InnerBrush), Brushes.Gray);
    public static readonly DependencyProperty TrackBrushProperty = Register<Brush?>(nameof(TrackBrush), DefaultTrack);

    public double Diameter { get => (double)GetValue(DiameterProperty); set => SetValue(DiameterProperty, value); }
    public double OuterStroke { get => (double)GetValue(OuterStrokeProperty); set => SetValue(OuterStrokeProperty, value); }
    public double InnerStroke { get => (double)GetValue(InnerStrokeProperty); set => SetValue(InnerStrokeProperty, value); }
    public double RingGap { get => (double)GetValue(RingGapProperty); set => SetValue(RingGapProperty, value); }
    public double OuterPercent { get => (double)GetValue(OuterPercentProperty); set => SetValue(OuterPercentProperty, value); }
    public Brush? OuterBrush { get => (Brush?)GetValue(OuterBrushProperty); set => SetValue(OuterBrushProperty, value); }
    public bool HasInner { get => (bool)GetValue(HasInnerProperty); set => SetValue(HasInnerProperty, value); }
    public double InnerPercent { get => (double)GetValue(InnerPercentProperty); set => SetValue(InnerPercentProperty, value); }
    public Brush? InnerBrush { get => (Brush?)GetValue(InnerBrushProperty); set => SetValue(InnerBrushProperty, value); }
    public Brush? TrackBrush { get => (Brush?)GetValue(TrackBrushProperty); set => SetValue(TrackBrushProperty, value); }

    private static DependencyProperty Register<T>(string name, T fallback,
        FrameworkPropertyMetadataOptions options = FrameworkPropertyMetadataOptions.AffectsRender) =>
        DependencyProperty.Register(name, typeof(T), typeof(ConcentricUsageRing),
            new FrameworkPropertyMetadata(fallback, options | FrameworkPropertyMetadataOptions.AffectsRender));

    protected override Size MeasureOverride(Size availableSize) => new(Diameter, Diameter);

    protected override void OnRender(DrawingContext dc)
    {
        var centre = new Point(Diameter / 2, Diameter / 2);
        var outerRadius = (Diameter - OuterStroke) / 2;
        if (outerRadius <= 0)
            return;

        DrawRing(dc, centre, outerRadius, OuterStroke, OuterPercent, OuterBrush, TrackBrush);

        if (HasInner)
        {
            var innerRadius = outerRadius - OuterStroke / 2 - RingGap - InnerStroke / 2;
            if (innerRadius > 1.5)
                DrawRing(dc, centre, innerRadius, InnerStroke, InnerPercent, InnerBrush, TrackBrush);
        }
    }

    private static void DrawRing(DrawingContext dc, Point centre, double radius, double stroke, double percent, Brush? ringBrush, Brush? trackBrush)
    {
        dc.DrawEllipse(null, new Pen(trackBrush, stroke), centre, radius, radius);
        if (percent <= 0 || double.IsNaN(percent))
            return;

        var pen = new Pen(ringBrush, stroke) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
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
