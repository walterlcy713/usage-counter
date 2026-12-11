using UsageCounter.App.Services;
using UsageCounter.Core.Settings;
using UsageCounter.Core.Tracking;
using UsageCounter.Core.Usage;

namespace UsageCounter.App.Tests;

public sealed class AlertServiceTests
{
    private sealed class FakeToasts : IToastSink
    {
        public List<string> Shown { get; } = [];
        public bool Show(string body)
        {
            Shown.Add(body);
            return true;
        }
    }

    private static readonly UsageEvent Alert = new AlertCrossed(Provider.ClaudeCode, "five_hour", 90);
    private static readonly UsageEvent Reset = new ResetOccurred(Provider.Codex, "five_hour");

    private static (AlertService, FakeToasts) New(AlertSettings settings)
    {
        var toasts = new FakeToasts();
        return (new AlertService(() => settings, toasts, e => $"line:{e.GetType().Name}"), toasts);
    }

    [Fact]
    public void Alert_toasts_when_enabled()
    {
        var (service, toasts) = New(new AlertSettings());
        service.Handle([Alert, new UsageStep(Provider.ClaudeCode, "five_hour", 90)]);
        Assert.Equal(["line:AlertCrossed"], toasts.Shown);
    }

    [Fact]
    public void Alert_does_not_toast_when_disabled()
    {
        var (service, toasts) = New(new AlertSettings { Toast = false });
        service.Handle([Alert]);
        Assert.Empty(toasts.Shown);
    }

    [Fact]
    public void Reset_toast_is_off_by_default_and_follows_its_setting()
    {
        var (service, toasts) = New(new AlertSettings());
        service.Handle([Reset]);
        Assert.Empty(toasts.Shown);

        var (on, onToasts) = New(new AlertSettings { ResetToast = true, Toast = false });
        on.Handle([Reset]);
        Assert.Equal(["line:ResetOccurred"], onToasts.Shown);
    }

    [Fact]
    public void A_failing_sink_never_throws()
    {
        var service = new AlertService(() => new AlertSettings(), new ThrowingSink(), _ => "x");
        service.Handle([Alert]);
    }

    [Fact]
    public void Alerts_toast_for_any_connected_provider_even_if_hidden_in_the_widget()
    {
        var (service, toasts) = New(new AlertSettings());
        service.Handle([new AlertCrossed(Provider.Codex, "seven_day", 90)]);
        Assert.Single(toasts.Shown);
    }

    private sealed class ThrowingSink : IToastSink
    {
        public bool Show(string body) => throw new InvalidOperationException("boom");
    }
}
