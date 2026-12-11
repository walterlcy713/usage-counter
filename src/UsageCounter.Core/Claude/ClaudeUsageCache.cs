using System.Text.Json;
using UsageCounter.Core.Usage;

namespace UsageCounter.Core.Claude;

/// <summary>What the global state file says about the login and its cached Usage.</summary>
/// <param name="AccountUuid">The logged-in claude.ai account, or null when there is no OAuth login.</param>
/// <param name="Cached">The cached Usage, or null when absent or written for a different account.</param>
public sealed record ClaudeUsageCacheState(string? AccountUuid, Snapshot? Cached);

/// <summary>
/// Reads <c>cachedUsageUtilization</c>, which Claude Code writes to its global state file
/// after each successful usage fetch. Undocumented internal field — every read is defensive.
/// </summary>
public static class ClaudeUsageCache
{
    // Only Windows whose meaning is known; the payload also carries codenamed keys.
    private static readonly string[] KnownWindows = ["five_hour", "seven_day", "seven_day_sonnet", "seven_day_opus"];

    // The fetchedAtMs range DateTimeOffset can represent; anything outside is treated as no Snapshot.
    private static readonly long MinUnixMs = DateTimeOffset.MinValue.ToUnixTimeMilliseconds();
    private static readonly long MaxUnixMs = DateTimeOffset.MaxValue.ToUnixTimeMilliseconds();

    /// <summary>
    /// The cache-only source (decision 020): the cached Usage at any age, no age filter. Null when the file
    /// is unreadable right now (locked, or half-written by Claude Code); the caller tries again later.
    /// </summary>
    public static ClaudeUsageCacheState? TryRead(string stateFile)
    {
        try
        {
            return Read(stateFile);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException or ArgumentException)
        {
            return null;
        }
    }

    public static ClaudeUsageCacheState Read(string stateFile)
    {
        if (!File.Exists(stateFile))
            return new ClaudeUsageCacheState(null, null);

        using var stream = new FileStream(stateFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var doc = JsonDocument.Parse(stream);
        var root = doc.RootElement;

        var accountUuid = root.TryGetProperty("oauthAccount", out var account)
            && account.TryGetProperty("accountUuid", out var uuid)
            ? uuid.GetString()
            : null;

        return new ClaudeUsageCacheState(accountUuid, ReadCached(root, accountUuid));
    }

    private static Snapshot? ReadCached(JsonElement root, string? accountUuid)
    {
        if (accountUuid is null)
            return null;
        if (!root.TryGetProperty("cachedUsageUtilization", out var cache) || cache.ValueKind != JsonValueKind.Object)
            return null;
        if (!cache.TryGetProperty("accountUuid", out var cachedFor) || cachedFor.GetString() != accountUuid)
            return null;
        if (!cache.TryGetProperty("fetchedAtMs", out var fetchedAtMs) || !fetchedAtMs.TryGetInt64(out var ms))
            return null;
        if (ms < MinUnixMs || ms > MaxUnixMs)
            return null;
        if (!cache.TryGetProperty("utilization", out var utilization) || utilization.ValueKind != JsonValueKind.Object)
            return null;

        var windows = new List<Window>();
        foreach (var id in KnownWindows)
        {
            if (!utilization.TryGetProperty(id, out var window) || window.ValueKind != JsonValueKind.Object)
                continue;
            if (!window.TryGetProperty("utilization", out var used) || used.ValueKind != JsonValueKind.Number)
                continue;

            DateTimeOffset? resetsAt = window.TryGetProperty("resets_at", out var reset)
                && reset.ValueKind == JsonValueKind.String
                && DateTimeOffset.TryParse(reset.GetString(), out var parsed)
                ? parsed
                : null;

            windows.Add(new Window(id, used.GetDouble(), resetsAt, Window.KnownLength(id)));
        }

        return new Snapshot(
            Provider.ClaudeCode,
            DateTimeOffset.FromUnixTimeMilliseconds(ms),
            SnapshotSource.ClaudeUsageCache,
            windows);
    }
}
