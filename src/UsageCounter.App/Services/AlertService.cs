using UsageCounter.Core.Settings;
using UsageCounter.Core.Tracking;

namespace UsageCounter.App.Services;

/// <summary>
/// Turns tracker events into toasts (spec §4.4): <see cref="AlertCrossed"/> when <c>alerts.toast</c> is on,
/// <see cref="ResetOccurred"/> only when <c>alerts.resetToast</c> is on. The tracker already fires each
/// once per Window instance. Never throws.
/// </summary>
public sealed class AlertService(Func<AlertSettings> settings, IToastSink toasts, Func<UsageEvent, string?> line)
{
    public void Handle(IReadOnlyList<UsageEvent> events)
    {
        var s = settings();
        foreach (var e in events)
        {
            var wanted = e switch
            {
                AlertCrossed => s.Toast,
                ResetOccurred => s.ResetToast,
                _ => false,
            };
            if (!wanted)
                continue;
            try
            {
                if (line(e) is { } body)
                    toasts.Show(body);
            }
            catch (Exception ex)
            {
                Log.Warn($"alert toast failed: {ex.GetType().Name}: {ex.Message}");
            }
        }
    }
}
