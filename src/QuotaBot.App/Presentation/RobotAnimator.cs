using QuotaBot.Core.Tracking;

namespace QuotaBot.App.Presentation;

/// <param name="Variant">The Mood variant strip (<c>idle_sweat</c>, <c>idle_panic</c>), or null for the base strip.</param>
public sealed record RobotFrame(string Animation, string? Variant, int Frame);

/// <summary>
/// The Robot's animation state machine (spec §4.3), advanced by <see cref="Tick"/> at the manifest fps.
/// Priority: running one-shot &gt; hover (plays once, holds its last frame while hovered) &gt;
/// <c>talk</c> while a Bubble is visible &gt; the Mood loop. Pure: no timers, no WPF.
/// </summary>
public sealed class RobotAnimator
{
    private static readonly HashSet<string> Interrupting = ["alert", "celebrate"];

    private readonly RobotManifest _manifest;
    private string? _oneShot;
    private int _oneShotFrame;
    private bool _hovered;
    private int _hoverFrame;
    private string? _loop;
    private int _loopFrame;

    public RobotAnimator(RobotManifest manifest)
    {
        _manifest = manifest;
        Current = new RobotFrame(MoodLoop(Mood.Chill), null, 0);
    }

    public TimeSpan TickInterval => TimeSpan.FromSeconds(1.0 / Math.Max(1, _manifest.Fps));

    public Mood Mood { get; set; } = Mood.Chill;

    public bool Hovered
    {
        get => _hovered;
        set
        {
            if (value && !_hovered)
                _hoverFrame = -1;
            _hovered = value;
        }
    }

    public bool BubbleVisible { get; set; }

    public RobotFrame Current { get; private set; }

    /// <summary>Starts a one-shot. Only <c>alert</c> and <c>celebrate</c> replace one that is already running.</summary>
    public void Play(string animation)
    {
        if (!_manifest.Animations.ContainsKey(animation))
            return;
        if (_oneShot is not null && !Interrupting.Contains(animation))
            return;
        _oneShot = animation;
        _oneShotFrame = -1;
    }

    /// <summary>The one-shot a batch of tracker events triggers: <c>alert</c> beats <c>celebrate</c>.</summary>
    public static string? OneShotFor(IReadOnlyList<UsageEvent> events) =>
        events.Any(e => e is AlertCrossed) ? "alert"
        : events.Any(e => e is ResetOccurred) ? "celebrate"
        : null;

    /// <summary>Advances one frame and returns what to draw.</summary>
    public RobotFrame Tick()
    {
        if (_oneShot is { } shot)
        {
            _oneShotFrame++;
            if (_oneShotFrame < Frames(shot))
                return Show(shot, null, _oneShotFrame);
            _oneShot = null;
        }

        if (_hovered && _manifest.Animations.ContainsKey("hover"))
        {
            _hoverFrame = Math.Min(_hoverFrame + 1, Frames("hover") - 1);
            return Show("hover", VariantFor("hover"), _hoverFrame);
        }

        var loop = BubbleVisible && _manifest.Animations.ContainsKey("talk") ? "talk" : MoodLoop(Mood);
        if (loop != _loop || Current.Animation != loop)
        {
            _loop = loop;
            _loopFrame = 0;
        }
        else
        {
            _loopFrame = (_loopFrame + 1) % Frames(loop);
        }
        return Show(loop, loop == "talk" ? VariantFor("talk") : null, _loopFrame);
    }

    private RobotFrame Show(string animation, string? variant, int frame) => Current = new RobotFrame(animation, variant, frame);

    private int Frames(string animation) =>
        _manifest.Animations.TryGetValue(animation, out var a) ? Math.Max(1, a.Frames) : 1;

    private string? VariantFor(string animation)
    {
        var variant = Mood switch
        {
            Mood.Sweat => "idle_sweat",
            Mood.Panic => "idle_panic",
            _ => null,
        };
        return variant is not null && _manifest.Animations.TryGetValue(animation, out var a) && a.MoodVariants.Contains(variant)
            ? variant
            : null;
    }

    private static string MoodLoop(Mood mood) => mood switch
    {
        Mood.Sweat => "idle_sweat",
        Mood.Panic => "idle_panic",
        Mood.Sleep => "sleep",
        _ => "idle_chill",
    };
}
