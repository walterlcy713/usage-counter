using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using UsageCounter.App.Presentation;

namespace UsageCounter.App.Views;

/// <summary>The widget's compact panel; also rendered off-screen by <c>--render-snapshots</c>.</summary>
public partial class PanelView : UserControl
{
    public PanelView() => InitializeComponent();

    /// <summary>Evaluates whether the detail bar should expand upward based on current screen position.</summary>
    public Func<bool>? ResolveExpandUp { get; set; }

    /// <summary>Height of the collapsed strip row (including the 1 px top and bottom panel border), in DIPs.</summary>
    public double CollapsedHeightDip => StripRow.ActualHeight > 0 ? StripRow.ActualHeight + 2 : ActualHeight;

    private void OnPillMouseEnter(object sender, MouseEventArgs e)
    {
        if (DataContext is not WidgetVm vm || sender is not FrameworkElement { DataContext: ProviderVm pill })
            return;
        if (vm.HoveredProvider is null && ResolveExpandUp is { } resolve)
            vm.SetExpandUp(resolve());
        vm.SetHovered(pill);
    }

    private void OnPanelMouseLeave(object sender, MouseEventArgs e)
    {
        if (DataContext is WidgetVm vm)
            vm.SetHovered(null);
    }
}
