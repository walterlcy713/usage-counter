using UsageCounter.Core.Codex;
using UsageCounter.Core.Usage;
using static UsageCounter.Core.Tests.RolloutFixture;

namespace UsageCounter.Core.Tests;

public sealed class CodexRolloutReaderTests : IDisposable
{
    private static readonly DateTimeOffset T0 = new(2026, 10, 1, 9, 0, 0, TimeSpan.Zero);
    private const long Reset5h = 1791061360;
    private const long Reset7d = 1791612780;

    private readonly RolloutFixture _fx = new();

    public void Dispose() => _fx.Dispose();

    [Fact]
    public void Reads_both_slots_with_ids_lengths_and_resets()
    {
        Write(_fx.SessionFile("2026/10/01/rollout-a.jsonl"),
            Other(T0), TokenCount(T0.AddSeconds(5), Slot(13, 300, Reset5h), Slot(4, 10080, Reset7d)), Other(T0.AddSeconds(6)));

        var s = new CodexRolloutReader(_fx.Home).Refresh();

        Assert.NotNull(s);
        Assert.Equal(Provider.Codex, s.Provider);
        Assert.Equal(SnapshotSource.CodexRollout, s.Source);
        Assert.Equal(T0.AddSeconds(5), s.ObservedAt);
        Assert.Equal(
            [
                new Window("five_hour", 13, DateTimeOffset.FromUnixTimeSeconds(Reset5h), 300),
                new Window("seven_day", 4, DateTimeOffset.FromUnixTimeSeconds(Reset7d), 10080),
            ],
            s.Windows);
    }

    [Fact]
    public void Slot_swap_weekly_in_primary_with_null_secondary()
    {
        Write(_fx.SessionFile("2026/10/01/rollout-a.jsonl"), TokenCount(T0, Slot(40, 10080, Reset7d), "null"));

        var s = new CodexRolloutReader(_fx.Home).Refresh();

        Assert.Equal([new Window("seven_day", 40, DateTimeOffset.FromUnixTimeSeconds(Reset7d), 10080)], s!.Windows);
    }

    [Theory]
    [InlineData(290, "five_hour")]
    [InlineData(315, "five_hour")]
    [InlineData(316, "window_316")]
    [InlineData(10500, "seven_day")]
    [InlineData(9576, "seven_day")]
    [InlineData(9575, "window_9575")]
    [InlineData(1440, "window_1440")]
    public void Window_id_from_minutes_within_five_percent(int minutes, string id)
    {
        Write(_fx.SessionFile("rollout-a.jsonl"), TokenCount(T0, Slot(1, minutes, null)));

        var w = Assert.Single(new CodexRolloutReader(_fx.Home).Refresh()!.Windows);

        Assert.Equal(id, w.Id);
        Assert.Equal(minutes, w.LengthMinutes);
        Assert.Null(w.ResetsAt);
    }

    [Fact]
    public void Limit_id_filter_accepts_null_absent_and_codex_only()
    {
        var path = _fx.SessionFile("rollout-a.jsonl");
        Write(path,
            TokenCount(T0, Slot(1, 300, null), limitId: "null"),
            TokenCount(T0.AddMinutes(1), Slot(2, 300, null), limitId: "\"codex_other\""));
        Assert.Equal(1, new CodexRolloutReader(_fx.Home).Refresh()!.Windows[0].UsedPercent);

        Write(path,
            TokenCount(T0, Slot(1, 300, null), limitId: "null"),
            TokenCount(T0.AddMinutes(2), Slot(3, 300, null), limitId: "\"codex\""),
            TokenCount(T0.AddMinutes(3), Slot(9, 300, null), limitId: "\"gpt-5-mini\""));
        Assert.Equal(3, new CodexRolloutReader(_fx.Home).Refresh()!.Windows[0].UsedPercent);

        var absent = TokenCount(T0.AddMinutes(4), Slot(5, 300, null)).Replace("\"limit_id\":\"codex\",", "");
        Write(path, absent);
        Assert.Equal(5, new CodexRolloutReader(_fx.Home).Refresh()!.Windows[0].UsedPercent);
    }

    [Fact]
    public void Null_rate_limits_are_skipped()
    {
        Write(_fx.SessionFile("rollout-a.jsonl"),
            TokenCount(T0, Slot(7, 300, null)), NullRateLimits(T0.AddMinutes(1)), Other(T0.AddMinutes(2)));

        var s = new CodexRolloutReader(_fx.Home).Refresh();

        Assert.Equal(T0, s!.ObservedAt);
        Assert.Equal(7, s.Windows[0].UsedPercent);
    }

    [Fact]
    public void No_qualifying_line_gives_null()
    {
        Write(_fx.SessionFile("rollout-a.jsonl"), NullRateLimits(T0), Other(T0));
        Assert.Null(new CodexRolloutReader(_fx.Home).Refresh());
        Assert.Null(new CodexRolloutReader(Path.Combine(_fx.Home, "missing")).Refresh());
    }

    [Fact]
    public void Newest_by_line_timestamp_across_sessions_and_archive_not_folder_or_mtime()
    {
        // The "latest" folder and the newest mtime hold the oldest data.
        var newestInArchive = _fx.ArchivedFile("rollout-old-name.jsonl");
        Write(newestInArchive, TokenCount(T0.AddHours(3), Slot(30, 300, null)));
        File.SetLastWriteTimeUtc(newestInArchive, new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc));

        var middle = _fx.SessionFile("2026/09/01/rollout-b.jsonl");
        Write(middle, TokenCount(T0.AddHours(2), Slot(20, 300, null)));
        File.SetLastWriteTimeUtc(middle, new DateTime(2021, 1, 1, 0, 0, 0, DateTimeKind.Utc));

        var oldestButLatestFolder = _fx.SessionFile("2026/12/31/rollout-z.jsonl");
        Write(oldestButLatestFolder, TokenCount(T0.AddHours(1), Slot(10, 300, null)));

        // Archived subfolders and compressed files are out of scope.
        var nested = Path.Combine(_fx.Home, "archived_sessions", "sub");
        Directory.CreateDirectory(nested);
        Write(Path.Combine(nested, "rollout-n.jsonl"), TokenCount(T0.AddHours(9), Slot(90, 300, null)));
        Write(_fx.SessionFile("rollout-c.jsonl.zst"), TokenCount(T0.AddHours(9), Slot(90, 300, null)));

        var s = new CodexRolloutReader(_fx.Home).Refresh();

        Assert.Equal(T0.AddHours(3), s!.ObservedAt);
        Assert.Equal(30, s.Windows[0].UsedPercent);
    }

    [Fact]
    public void Newest_line_within_a_file_wins_even_across_a_large_tail()
    {
        var lines = new List<string> { TokenCount(T0, Slot(1, 300, null)), TokenCount(T0.AddMinutes(1), Slot(2, 300, null)) };
        lines.AddRange(Enumerable.Range(0, 2000).Select(i => Other(T0.AddMinutes(2))));
        Write(_fx.SessionFile("rollout-a.jsonl"), [.. lines]);

        var s = new CodexRolloutReader(_fx.Home).Refresh();

        Assert.Equal(2, s!.Windows[0].UsedPercent);
    }

    [Fact]
    public void Append_reads_new_lines_and_completes_a_partial_trailing_line_later()
    {
        var path = _fx.SessionFile("rollout-a.jsonl");
        Write(path, TokenCount(T0, Slot(10, 300, null)));
        var reader = new CodexRolloutReader(_fx.Home);
        Assert.Equal(10, reader.Refresh()!.Windows[0].UsedPercent);

        var next = TokenCount(T0.AddMinutes(1), Slot(20, 300, null));
        Append(path, next[..40]);
        Assert.Equal(10, reader.Refresh()!.Windows[0].UsedPercent);

        Append(path, next[40..] + "\n" + Other(T0.AddMinutes(2)));
        var s = reader.Refresh();
        Assert.Equal(20, s!.Windows[0].UsedPercent);
        Assert.Equal(T0.AddMinutes(1), s.ObservedAt);
    }

    [Fact]
    public void Partial_trailing_line_on_first_sight_is_completed_later()
    {
        var path = _fx.SessionFile("rollout-a.jsonl");
        var line = TokenCount(T0.AddMinutes(1), Slot(20, 300, null));
        File.WriteAllText(path, TokenCount(T0, Slot(10, 300, null)) + "\n" + line[..30]);
        var reader = new CodexRolloutReader(_fx.Home);
        Assert.Equal(10, reader.Refresh()!.Windows[0].UsedPercent);

        Append(path, line[30..] + "\n");
        Assert.Equal(20, reader.Refresh()!.Windows[0].UsedPercent);
    }

    [Fact]
    public void Truncated_file_is_reread_and_removed_file_drops_out()
    {
        var a = _fx.SessionFile("rollout-a.jsonl");
        var b = _fx.SessionFile("rollout-b.jsonl");
        Write(a, TokenCount(T0, Slot(10, 300, null)), Other(T0), Other(T0), TokenCount(T0.AddMinutes(5), Slot(50, 300, null)));
        Write(b, TokenCount(T0.AddMinutes(1), Slot(11, 300, null)));
        var reader = new CodexRolloutReader(_fx.Home);
        Assert.Equal(50, reader.Refresh()!.Windows[0].UsedPercent);

        Write(a, TokenCount(T0.AddMinutes(3), Slot(33, 300, null)));
        Assert.Equal(33, reader.Refresh()!.Windows[0].UsedPercent);

        File.Delete(a);
        Assert.Equal(11, reader.Refresh()!.Windows[0].UsedPercent);
    }

    [Fact]
    public void Reads_a_file_that_is_open_for_writing()
    {
        var path = _fx.SessionFile("rollout-a.jsonl");
        using var writer = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
        var bytes = System.Text.Encoding.UTF8.GetBytes(TokenCount(T0, Slot(12, 300, null)) + "\n");
        writer.Write(bytes);
        writer.Flush();

        Assert.Equal(12, new CodexRolloutReader(_fx.Home).Refresh()!.Windows[0].UsedPercent);
    }

    [Fact]
    public void Millisecond_resets_at_gives_null_reset_without_throwing()
    {
        Write(_fx.SessionFile("rollout-a.jsonl"), TokenCount(T0, Slot(13, 300, 1791061360000)));

        var w = Assert.Single(new CodexRolloutReader(_fx.Home).Refresh()!.Windows);

        Assert.Null(w.ResetsAt);
        Assert.Equal(13, w.UsedPercent);
    }

    [Fact]
    public void Huge_line_without_qualifying_content_is_scanned_backwards()
    {
        var huge = "{\"timestamp\":\"2026-10-01T09:05:00Z\",\"type\":\"response_item\",\"payload\":{\"content\":\""
            + new string('x', 1024 * 1024) + "\"}}";
        Write(_fx.SessionFile("rollout-a.jsonl"), Other(T0), TokenCount(T0.AddMinutes(1), Slot(21, 300, null)), huge);

        var s = new CodexRolloutReader(_fx.Home).Refresh();

        Assert.Equal(21, s!.Windows[0].UsedPercent);
    }

    [Fact]
    public void Home_prefers_override_then_env()
    {
        Assert.Equal(@"C:\x", CodexPaths.Home(@"C:\x"));
        var before = Environment.GetEnvironmentVariable("CODEX_HOME");
        try
        {
            Environment.SetEnvironmentVariable("CODEX_HOME", @"D:\codex-env");
            Assert.Equal(@"D:\codex-env", CodexPaths.Home(null));
            Assert.Equal(@"C:\x", CodexPaths.Home(@"C:\x"));
            Environment.SetEnvironmentVariable("CODEX_HOME", null);
            Assert.Equal(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".codex"), CodexPaths.Home(null));
        }
        finally
        {
            Environment.SetEnvironmentVariable("CODEX_HOME", before);
        }
        Assert.True(CodexPaths.IsConnected(_fx.Home));
        Assert.False(CodexPaths.IsConnected(Path.Combine(_fx.Home, "nope")));
    }
}
