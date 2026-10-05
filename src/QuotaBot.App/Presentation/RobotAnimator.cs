using QuotaBot.Core.Tracking;
using QuotaBot.Core.Usage;

namespace QuotaBot.App.Presentation;

/// <param name="Variant">The Mood variant strip (<c>idle_sweat</c>, <c>idle_panic</c>), or null for the base strip.</param>
public sealed record RobotFrame(string Animation, string? Variant, int Frame);

/// <summary>
/// The Robot's animation state machine (spec §4.3), advanced by <see cref="Tick"/> at the manifest fps.
/// Priority: running one-shot &gt; <c>hover</c> while hovered &gt; <c>talk</c> while a Bubble is visible &gt;
/// the Mood loop. How each animation plays comes from the manifest: <c>loop</c> animations wrap while their
/// condition lasts; others play once, then either hold the last frame while the condition lasts
/// (<c>holdLast</c>) or give way to the next priority. One-shots (<see cref="Play"/>) always end after
/// their frames. Pure: no timers, no WPF.
/// </summary>
public sealed class RobotAnimator
{
    /// <summary>One-shots that may replace a running one-shot (spec: click never interrupts them).</summary>
    private static readonly HashSet<string> Interrupting = ["alert", "celebrate"];

    /// <summary>Progress of a conditional animation (hover, talk, the Mood loop).</summary>
    private sealed class Track
    {
        public string? Animation;
        public int Frame;
        public bool Done;
    }

    private readonly RobotManifest _manifest;
    private string? _oneShot;
    private int _oneShotFrame;
    private bool _hovered;
    private bool _bubbleVisible;
    private readonly Track _hover = new();
    private readonly Track _talk = new();
    private readonly Track _loop = new();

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
                Restart(_hover);
            _hovered = value;
        }
    }

    public bool BubbleVisible
    {
        get => _bubbleVisible;
        set
        {
            if (value && !_bubbleVisible)
                Restart(_talk);
            _bubbleVisible = value;
        }
    }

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

    /// <summary>
    /// The one-shot a batch of tracker events triggers for the shown Providers: <c>alert</c> beats <c>celebrate</c>.
    /// </summary>
    public static string? OneShotFor(IReadOnlyList<UsageEvent> events, IReadOnlyCollection<Provider> shown)
    {
        var relevant = events.Where(e => shown.Contains(e.Provider)).ToList();
        return relevant.Any(e => e is AlertCrossed) ? "alert"
            : relevant.Any(e => e is ResetOccurred) ? "celebrate"
            : null;
    }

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

        if (_hovered && TryAdvance(_hover, "hover"))
            return Show("hover", VariantFor("hover"), _hover.Frame);
        if (_bubbleVisible && TryAdvance(_talk, "talk"))
            return Show("talk", VariantFor("talk"), _talk.Frame);

        var loop = MoodLoop(Mood);
        if (_loop.Animation != loop || Current.Animation != loop)
        {
            _loop.Animation = loop;
            Restart(_loop);
        }
        _loop.Done = false; // the Mood loop is the fallback: it always shows
        TryAdvance(_loop, loop);
        return Show(loop, null, _loop.Frame);
    }

    /// <summary>Advances a conditional track by the manifest flags; false once it has finished and gives way.</summary>
    private bool TryAdvance(Track track, string animation)
    {
        if (!_manifest.Animations.TryGetValue(animation, out var spec) || track.Done)
            return false;
        track.Animation = animation;
        var frames = Math.Max(1, spec.Frames);
        var next = track.Frame + 1;
        if (next < frames)
        {
            track.Frame = next;
            return true;
        }
        if (spec.Loop)
        {
            track.Frame = 0;
            return true;
        }
        if (spec.HoldLast && track.Frame >= 0)
        {
            track.Frame = frames - 1;
            return true;
        }
        track.Done = true;
        return false;
    }

    private static void Restart(Track track)
    {
        track.Frame = -1;
        track.Done = false;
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
