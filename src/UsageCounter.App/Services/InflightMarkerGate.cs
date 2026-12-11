using UsageCounter.App.Localization;
using UsageCounter.Core.Claude;
using UsageCounter.Core.Settings;

namespace UsageCounter.App.Services;

/// <summary>
/// Resolves a leftover <c>claude-spawn-inflight</c> marker before the first poll of a session. It is only
/// asked once polling is allowed, so with polling off no <c>claude auth status</c> ever runs and the marker
/// simply stays. UI thread.
/// </summary>
public sealed class InflightMarkerGate(
    string? markerPath,
    Func<CancellationToken, Task<AuthState>> checkAuth,
    Action<Action<AppSettings>> update,
    IToastSink toast,
    Loc loc,
    Action<string> logError,
    Action<string> logWarn)
{
    private bool _resolved;

    /// <summary>The running (or finished) check, or null when none was needed.</summary>
    public Task? Pending { get; private set; }

    /// <summary>The check could not confirm the sign-in: no polling this session.</summary>
    public bool Blocked { get; private set; }

    /// <summary>The Card notice the check left: auto-disabled, paused, or null.</summary>
    public string? NoticeKey { get; private set; }

    /// <summary>
    /// True when polling may start now. Otherwise a check is running, or the check blocked polling;
    /// <paramref name="onResolved"/> is called when a check started by this call finishes.
    /// </summary>
    public bool ReadyToPoll(Action onResolved)
    {
        if (Blocked || Pending is { IsCompleted: false })
            return false;
        if (_resolved || !ClaudeSpawnMarker.Exists(markerPath))
        {
            _resolved = true;
            return true;
        }
        Pending = CheckAsync(onResolved);
        return false;
    }

    private async Task CheckAsync(Action onResolved)
    {
        var signedOut = false;
        var allowed = await ClaudePollingSafety.CheckInflightMarkerAsync(markerPath!, checkAuth, update, toast, loc,
            message => { signedOut = true; logError(message); }, logWarn);
        Blocked = !allowed;
        _resolved = allowed;
        NoticeKey = signedOut ? "ClaudePollingAutoDisabled" : Blocked ? "ClaudePollingPausedNotice" : null;
        onResolved();
    }
}
