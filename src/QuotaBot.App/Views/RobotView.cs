using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace QuotaBot.App.Views;

/// <summary>
/// The Robot View: a fixed area (width max(Robot, 280) DIP, a 104 DIP Bubble band plus the Robot) so the
/// window never resizes when a Bubble appears. The root is transparent, so empty pixels take no clicks.
/// </summary>
public sealed class RobotView : UserControl
{
    public const double BubbleBand = 104;
    public const double MinViewWidth = 280;
    public const double BubbleMaxWidth = 260;

    private static readonly Brush BubbleFill = Frozen(Color.FromRgb(0xFF, 0xFD, 0xF5));
    private static readonly Brush BubbleStroke = Frozen(Color.FromRgb(0x22, 0x22, 0x22));

    public static readonly DependencyProperty RobotSizeProperty = DependencyProperty.Register(
        nameof(RobotSize), typeof(double), typeof(RobotView),
        new PropertyMetadata(96.0, (d, _) => ((RobotView)d).Resize()));

    private readonly Grid _root;
    private readonly Image _image;
    private readonly StackPanel _bubble;
    private readonly TextBlock _text;

    public RobotView()
    {
        _image = new Image
        {
            Stretch = Stretch.Fill,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Bottom,
            Cursor = System.Windows.Input.Cursors.Hand,
        };
        RenderOptions.SetBitmapScalingMode(_image, BitmapScalingMode.NearestNeighbor);
        Grid.SetRow(_image, 1);
        _image.MouseEnter += (_, _) => RobotHoverChanged?.Invoke(true);
        _image.MouseLeave += (_, _) => RobotHoverChanged?.Invoke(false);

        _text = new TextBlock
        {
            FontSize = 12,
            TextWrapping = TextWrapping.Wrap,
            Foreground = BubbleStroke,
            MaxWidth = BubbleMaxWidth - 20,
        };
        var balloon = new Border
        {
            Background = BubbleFill,
            BorderBrush = BubbleStroke,
            BorderThickness = new Thickness(1.5),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(9, 5, 9, 5),
            MaxWidth = BubbleMaxWidth,
            Child = _text,
        };
        // The tail: a small downward triangle that overlaps the balloon's bottom border.
        var tail = new System.Windows.Shapes.Path
        {
            Data = Geometry.Parse("M 0,0 L 7,8 L 14,0"),
            Fill = BubbleFill,
            Stroke = BubbleStroke,
            StrokeThickness = 1.5,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, -1.5, 0, 0),
        };
        _bubble = new StackPanel
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Bottom,
            Visibility = Visibility.Collapsed,
            IsHitTestVisible = false,
        };
        _bubble.Children.Add(balloon);
        _bubble.Children.Add(tail);

        _root = new Grid { Background = null, ClipToBounds = false };
        _root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(BubbleBand) });
        _root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        _root.Children.Add(_bubble);
        _root.Children.Add(_image);
        Content = _root;
        Resize();
    }

    /// <summary>The Robot's side in DIPs (from <c>Placement.RobotDip</c>).</summary>
    public double RobotSize
    {
        get => (double)GetValue(RobotSizeProperty);
        set => SetValue(RobotSizeProperty, value);
    }

    public bool IsPointerOverRobot => _image.IsMouseOver;

    /// <summary>The balloon plus tail, anchored to the bottom of the Bubble band (for layout tests).</summary>
    internal FrameworkElement BubbleElement => _bubble;

    public event Action<bool>? RobotHoverChanged;

    public void SetFrame(ImageSource? frame) => _image.Source = frame;

    public void ShowBubble(string text)
    {
        _text.Text = text;
        _bubble.Visibility = Visibility.Visible;
    }

    public void HideBubble() => _bubble.Visibility = Visibility.Collapsed;

    private void Resize()
    {
        var size = RobotSize;
        _image.Width = size;
        _image.Height = size;
        Width = Math.Max(size, MinViewWidth);
        Height = BubbleBand + size;
    }

    private static Brush Frozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}
