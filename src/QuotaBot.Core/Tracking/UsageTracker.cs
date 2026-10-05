using QuotaBot.Core.Usage;

namespace QuotaBot.Core.Tracking;

public enum Mood { Chill, Sweat, Panic, Sleep }

public enum WindowKind { FiveHour, Week, Other }

/// <param name="Model">Per-model weekly scope, e.g. "Sonnet"; null for general Windows.</param>
/// <param name="IsReset">The Reset time has passed, so the view shows 0%.</param>
public sealed record WindowView(string Id, WindowKind Kind, int? LengthMinutes, string? Model, double UsedPercent, DateTimeOffset? ResetsAt, bool IsReset);

public sealed record ProviderView(Provider Provider, DateTimeOffset ObservedAt, IReadOnlyList<WindowView> Windows, WindowView? StripWindow, bool ShowStaleMarker, bool LoggedOut);

public abstract record UsageEvent(Provider Provider);
public sealed record Connected(Provider Provider) : UsageEvent(Provider);
public sealed record LoggedOut(Provider Provider) : UsageEvent(Provider);
public sealed record UsageStep(Provider Provider, string WindowId, int StepPercent) : UsageEvent(Provider);
public sealed record AlertCrossed(Provider Provider, string WindowId, int ThresholdPercent) : UsageEvent(Provider);
public sealed record ResetOccurred(Provider Provider, string WindowId) : UsageEvent(Provider);

/// <summary>
/// Turns Snapshots into views, Mood and deduplicated events. A Window instance is
/// (provider, Window id, ResetsAt); steps and alerts fire once per instance.
/// </summary>
public sealed class UsageTracker(int alertThresholdPercent)
{
    private static readonly TimeSpan ResetJitter = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan StaleAfter = TimeSpan.FromMinutes(60);

    private sealed class InstanceState(DateTimeOffset? resetsAt)
    {
        public DateTimeOffset? ResetsAt { get; set; } = resetsAt;
        public int Step { get; set; }
        /// <summary>The threshold that last fired for this instance; null when armed.</summary>
        public int? AlertedAt { get; set; }
        public bool ResetReported { get; set; }
    }

    private sealed class ProviderState(Snapshot snapshot)
    {
        public Snapshot Snapshot { get; set; } = snapshot;
        public Dictionary<string, InstanceState> Windows { get; } = [];
    }

    private readonly Dictionary<Provider, ProviderState> _providers = [];
    private readonly HashSet<Provider> _loggedOut = [];

    public int AlertThresholdPercent { get; set; } = alertThresholdPercent;

    public IReadOnlyList<UsageEvent> Apply(Snapshot snapshot, DateTimeOffset now)
    {
        var events = new List<UsageEvent>();
        var provider = snapshot.Provider;
        _loggedOut.Remove(provider);

        var first = !_providers.TryGetValue(provider, out var state);
        if (first)
            events.Add(new Connected(provider));
        else if (provider == Provider.Codex)
            snapshot = KeepMaxWithinWindow(state!.Snapshot, snapshot);

        state ??= new ProviderState(snapshot);
        state.Snapshot = snapshot;
        _providers[provider] = state;

        foreach (var window in snapshot.Windows)
        {
            var used = EffectiveUsed(window, now);
            if (!state.Windows.TryGetValue(window.Id, out var instance))
            {
                state.Windows[window.Id] = new InstanceState(window.ResetsAt)
                {
                    Step = StepOf(used),
                    AlertedAt = used >= AlertThresholdPercent ? AlertThresholdPercent : null,
                };
                continue;
            }

            // A Window first seen without a Reset time adopts the first one reported.
            if (instance.ResetsAt is null && window.ResetsAt is not null)
                instance.ResetsAt = window.ResetsAt;
            else if (window.ResetsAt - instance.ResetsAt > ResetJitter)
            {
                if (!instance.ResetReported)
                    events.Add(new ResetOccurred(provider, window.Id));
                instance = state.Windows[window.Id] = new InstanceState(window.ResetsAt);
            }

            var step = StepOf(used);
            if (step >= 10 && step > instance.Step)
            {
                instance.Step = step;
                events.Add(new UsageStep(provider, window.Id, step));
            }
            if (used >= AlertThresholdPercent && (instance.AlertedAt is null || AlertThresholdPercent > instance.AlertedAt))
            {
                instance.AlertedAt = AlertThresholdPercent;
                events.Add(new AlertCrossed(provider, window.Id, AlertThresholdPercent));
            }
        }
        return events;
    }

    public IReadOnlyList<UsageEvent> Tick(DateTimeOffset now)
    {
        var events = new List<UsageEvent>();
        foreach (var (provider, state) in _providers)
        {
            foreach (var (id, instance) in state.Windows)
            {
                if (instance.ResetReported || instance.ResetsAt is not { } resetsAt || resetsAt > now)
                    continue;
                instance.ResetReported = true;
                instance.Step = 0;
                instance.AlertedAt = null;
                events.Add(new ResetOccurred(provider, id));
            }
        }
        return events;
    }

    public IReadOnlyList<UsageEvent> ReportLoggedOut(Provider provider) =>
        _loggedOut.Add(provider) ? [new LoggedOut(provider)] : [];

    public void Forget(Provider provider)
    {
        _providers.Remove(provider);
        _loggedOut.Remove(provider);
    }

    public IReadOnlyList<ProviderView> Views(DateTimeOffset now, IEnumerable<Provider> providers)
    {
        var views = new List<ProviderView>();
        foreach (var provider in providers)
        {
            if (!_providers.TryGetValue(provider, out var state))
                continue;
            var snapshot = state.Snapshot;
            var windows = snapshot.Windows.Select(w => ToView(w, now)).ToList();
            views.Add(new ProviderView(
                provider,
                snapshot.ObservedAt,
                windows,
                StripWindow(windows),
                provider == Provider.Codex && now - snapshot.ObservedAt > StaleAfter,
                _loggedOut.Contains(provider)));
        }
        return views;
    }

    public Mood Mood(DateTimeOffset now, IEnumerable<Provider> connected)
    {
        var views = Views(now, connected.Distinct());
        if (views.Count == 0)
            return Tracking.Mood.Sleep;

        var fiveHour = views.SelectMany(v => v.Windows)
            .Where(w => w.Kind == WindowKind.FiveHour && w.Model is null)
            .Select(w => w.UsedPercent)
            .ToList();
        if (fiveHour.Count == 0)
            return Tracking.Mood.Chill;

        var max = fiveHour.Max();
        return max < 50 ? Tracking.Mood.Chill : max < 80 ? Tracking.Mood.Sweat : Tracking.Mood.Panic;
    }

    private static WindowView? StripWindow(IReadOnlyList<WindowView> windows)
    {
        var general = windows.Where(w => w.Model is null).ToList();
        return general.FirstOrDefault(w => w.Kind == WindowKind.FiveHour)
            ?? general.OrderBy(w => w.LengthMinutes ?? int.MaxValue).FirstOrDefault();
    }

    private static WindowView ToView(Window window, DateTimeOffset now)
    {
        var (kind, model) = Classify(window.Id);
        var isReset = window.ResetsAt <= now;
        return new WindowView(window.Id, kind, window.LengthMinutes, model, isReset ? 0 : window.UsedPercent, window.ResetsAt, isReset);
    }

    private static (WindowKind Kind, string? Model) Classify(string id)
    {
        if (id == "five_hour")
            return (WindowKind.FiveHour, null);
        if (id == "seven_day")
            return (WindowKind.Week, null);
        if (id.StartsWith("seven_day_", StringComparison.Ordinal) && id.Length > "seven_day_".Length)
        {
            var model = id["seven_day_".Length..];
            return (WindowKind.Week, char.ToUpperInvariant(model[0]) + model[1..]);
        }
        return (WindowKind.Other, null);
    }

    private static double EffectiveUsed(Window window, DateTimeOffset now) =>
        window.ResetsAt <= now ? 0 : window.UsedPercent;

    private static int StepOf(double used) => (int)Math.Floor(used / 10) * 10;

    /// <summary>Codex can report a point lower within the same Window; keep the higher value.</summary>
    private static Snapshot KeepMaxWithinWindow(Snapshot previous, Snapshot next)
    {
        var windows = next.Windows.Select(w =>
        {
            var before = previous.Windows.FirstOrDefault(p => p.Id == w.Id);
            if (before is null || before.ResetsAt is not { } a || w.ResetsAt is not { } b || (a - b).Duration() > ResetJitter)
                return w;
            return w with { UsedPercent = Math.Max(before.UsedPercent, w.UsedPercent) };
        }).ToList();
        return next with { Windows = windows };
    }
}
