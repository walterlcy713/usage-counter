using System.Text;
using System.Text.Json;

namespace UsageCounter.Core.Tests;

/// <summary>A throwaway CODEX_HOME with helpers that write rollout lines.</summary>
public sealed class RolloutFixture : IDisposable
{
    public string Home { get; } = Path.Combine(Path.GetTempPath(), "usagecounter-tests", Guid.NewGuid().ToString("N"));

    public RolloutFixture() => Directory.CreateDirectory(Path.Combine(Home, "sessions"));

    public string SessionFile(string relative)
    {
        var path = Path.Combine(Home, "sessions", relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        return path;
    }

    public string ArchivedFile(string name)
    {
        var dir = Path.Combine(Home, "archived_sessions");
        Directory.CreateDirectory(dir);
        return Path.Combine(dir, name);
    }

    public static string Slot(double used, int minutes, long? resetsAt) =>
        JsonSerializer.Serialize(new { used_percent = used, window_minutes = minutes, resets_at = resetsAt });

    /// <summary>A token_count line; pass raw JSON for <paramref name="primary"/>/<paramref name="secondary"/> or "null".</summary>
    public static string TokenCount(DateTimeOffset at, string primary, string secondary = "null", string limitId = "\"codex\"") =>
        "{\"timestamp\":\"" + (at.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", System.Globalization.CultureInfo.InvariantCulture)) + "\",\"type\":\"event_msg\",\"payload\":{\"type\":\"token_count\",\"info\":{\"total_token_usage\":{\"input_tokens\":1}},\"rate_limits\":{\"limit_id\":" + (limitId) + ",\"limit_name\":null,\"primary\":" + (primary) + ",\"secondary\":" + (secondary) + ",\"credits\":{\"has_credits\":false},\"plan_type\":\"plus\"}}}";

    public static string NullRateLimits(DateTimeOffset at) =>
        "{\"timestamp\":\"" + (at.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", System.Globalization.CultureInfo.InvariantCulture)) + "\",\"type\":\"event_msg\",\"payload\":{\"type\":\"token_count\",\"info\":null,\"rate_limits\":null}}";

    public static string Other(DateTimeOffset at) =>
        "{\"timestamp\":\"" + (at.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", System.Globalization.CultureInfo.InvariantCulture)) + "\",\"type\":\"response_item\",\"payload\":{\"type\":\"message\",\"content\":\"" + (new string('x', 200)) + "\"}}";

    public static void Write(string path, params string[] lines) =>
        File.WriteAllText(path, string.Concat(lines.Select(l => l + "\n")), new UTF8Encoding(false));

    public static void Append(string path, string text) => File.AppendAllText(path, text, new UTF8Encoding(false));

    public void Dispose()
    {
        try { Directory.Delete(Home, recursive: true); } catch (IOException) { }
    }
}
