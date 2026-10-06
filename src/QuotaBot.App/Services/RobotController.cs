using System.Windows.Threading;
using QuotaBot.App.Presentation;
using QuotaBot.App.Views;
using QuotaBot.Core.Tracking;
using QuotaBot.Core.Usage;

namespace QuotaBot.App.Services;

/// <summary>
/// Drives the <see cref="RobotView"/>: a 125 ms <see cref="DispatcherTimer"/> (running only while the Robot View
/// is current and the widget visible) ticks the <see cref="RobotAnimator"/>, and Bubbles come from the
/// <see cref="BubbleEngine"/>. Mood follows every hub update even while hidden; one-shots and Bubbles are
/// only produced while the Robot is showing. UI thread only.
/// </summary>
public sealed class RobotController : IDisposable
{
    private static readonly TimeSpan StatusLogEvery = TimeSpan.FromSeconds(5);

    private readonly RobotView _view;
    private readonly RobotSprites _sprites;
    private readonly RobotAnimator _animator;
    private readonly BubbleEngine _bubbles;
    private readonly Func<Mood> _mood;
    private readonly Func<IReadOnlyList<ProviderView>> _views;
    private readonly Func<IReadOnlyCollection<Provider>> _shown;
    private readonly Func<DateTimeOffset> _clock;
    private readonly bool _verbose;
    /// <summary>The Claude polling reminder Bubble when due (and then marked taken); null otherwise.</summary>
    private readonly Func<Bubble?> _reminder;
    private readonly DispatcherTimer _timer;
    private DateTimeOffset? _bubbleUntil;
    private DateTimeOffset _nextStatusLog;
    private bool _active;

    /// <param name="shown">The shown Providers (Connected and visible): the one set Mood, Bubbles and one-shots use.</param>
    /// <param name="verbose">Log the animator status every 5 s at INFO (smoke runs); otherwise at DEBUG.</param>
    public RobotController(RobotView view, RobotSprites sprites, BubbleEngine bubbles, Func<Mood> mood,
        Func<IReadOnlyList<ProviderView>> views, Func<IReadOnlyCollection<Provider>> shown, Func<DateTimeOffset> clock, bool verbose,
        Func<Bubble?>? reminder = null)
    {
        _reminder = reminder ?? (() => null);
        _view = view;
        _sprites = sprites;
        _animator = new RobotAnimator(sprites.Manifest);
        _bubbles = bubbles;
        _mood = mood;
        _views = views;
        _shown = shown;
        _clock = clock;
        _verbose = verbose;
        _timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = _animator.TickInterval };
        _timer.Tick += (_, _) => Tick();
        _view.RobotHoverChanged += OnHover;
        _animator.Mood = mood();
        _view.SetFrame(_sprites.Get(_animator.Current));
    }

    /// <summary>Runs the timer only while the Robot View is current and the widget is visible.</summary>
    public void SetActive(bool active)
    {
        if (active == _active)
            return;
        _active = active;
        if (active)
        {
            _animator.Mood = _mood();
            _nextStatusLog = _clock();
            _timer.Start();
            Log.Info($"robot animator started (tick {_animator.TickInterval.TotalMilliseconds:0} ms)");
        }
        else
        {
            _timer.Stop();
            HideBubble();
            _animator.Hovered = false;
            Log.Info("robot animator paused");
        }
    }

    /// <summary>Hub update: refresh Mood.</summary>
    public void OnUpdated() => _animator.Mood = _mood();

    public void OnEvents(IReadOnlyList<UsageEvent> events)
    {
        _animator.Mood = _mood();
        if (!_active)
            return;
        var shown = _shown();
        if (RobotAnimator.OneShotFor(events, shown) is { } shot)
            _animator.Play(shot);
        if (_bubbles.ForEvents(events, _views(), shown) is { } bubble)
            ShowBubble(bubble);
    }

    /// <summary>A click (press and release without a drag) on the widget.</summary>
    public void OnClicked()
    {
        if (_active && _view.IsPointerOverRobot)
            _animator.Play("click");
    }

    private void OnHover(bool hovered)
    {
        _animator.Hovered = hovered;
        if (hovered && _active)
            ShowBubble(_bubbles.Hover(_views()));
    }

    private void Tick()
    {
        var now = _clock();
        if (_bubbleUntil is { } until && now >= until)
            HideBubble();
        // The polling reminder ranks below events: it only speaks when no other Bubble is showing.
        if (_bubbleUntil is null && _reminder() is { } reminder)
            ShowBubble(reminder);
        else if (_bubbles.IdleIfDue(_mood(), _views(), _bubbleUntil) is { } idle)
            ShowBubble(idle);

        var frame = _animator.Tick();
        _view.SetFrame(_sprites.Get(frame));

        if (now >= _nextStatusLog)
        {
            _nextStatusLog = now + StatusLogEvery;
            var status = $"robot: mood={_animator.Mood} anim={frame.Animation}{(frame.Variant is null ? "" : "@" + frame.Variant)} frame={frame.Frame} bubble={_animator.BubbleVisible}";
            if (_verbose)
                Log.Info(status);
            else
                Log.Debug(status);
        }
    }

    private void ShowBubble(Bubble bubble)
    {
        _view.ShowBubble(bubble.Text);
        _bubbleUntil = _clock() + bubble.Duration;
        _animator.BubbleVisible = true;
        Log.Info($"bubble: {bubble.Text.Replace("\n", " | ", StringComparison.Ordinal)}");
    }

    private void HideBubble()
    {
        _view.HideBubble();
        _bubbleUntil = null;
        _animator.BubbleVisible = false;
    }

    public void Dispose()
    {
        _timer.Stop();
        _view.RobotHoverChanged -= OnHover;
    }
}
