namespace UsageCounter.App.Tests;

public sealed class StartupGuardTests
{
    [Fact]
    public void Success_runs_body_and_skips_failure()
    {
        var ran = false;
        Exception? failure = null;

        Assert.True(StartupGuard.Run(() => ran = true, e => failure = e));

        Assert.True(ran);
        Assert.Null(failure);
    }

    [Fact]
    public void Exception_is_handed_to_failure()
    {
        Exception? failure = null;

        Assert.False(StartupGuard.Run(() => throw new IOException("locked"), e => failure = e));

        Assert.IsType<IOException>(failure);
    }

    [Fact]
    public void Fallback_log_appends_the_error()
    {
        var path = Path.Combine(Path.GetTempPath(), "qb-fallback-" + Guid.NewGuid().ToString("N") + ".log");
        try
        {
            StartupGuard.WriteFallback(path, new InvalidOperationException("boom"));
            Assert.Contains("boom", File.ReadAllText(path));
        }
        finally
        {
            File.Delete(path);
        }
    }
}
