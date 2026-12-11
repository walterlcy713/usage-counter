using System.Globalization;
using System.Text.Json;
using UsageCounter.Core.Usage;

namespace UsageCounter.Core.Antigravity;

/// <summary>Parses <c>agy usage --json</c> output into separate Snapshots for Gemini and Claude pools.</summary>
public static class AntigravityUsageParser
{
    public static IReadOnlyList<Snapshot> Parse(string json, DateTimeOffset observedAt)
    {
        if (string.IsNullOrWhiteSpace(json))
            return [];

        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
            return [];

        if (root.TryGetProperty("status", out var statusProp)
            && statusProp.ValueKind == JsonValueKind.String
            && !string.Equals(statusProp.GetString(), "SUCCESS", StringComparison.OrdinalIgnoreCase))
        {
            return [];
        }

        if (!root.TryGetProperty("command", out var command)
            || !command.TryGetProperty("data", out var data)
            || !data.TryGetProperty("groups", out var groups)
            || groups.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        var snapshots = new List<Snapshot>();
        foreach (var group in groups.EnumerateArray())
        {
            if (group.ValueKind != JsonValueKind.Object)
                continue;
            var groupName = group.TryGetProperty("name", out var n) && n.ValueKind == JsonValueKind.String ? n.GetString() : null;
            if (!group.TryGetProperty("buckets", out var buckets) || buckets.ValueKind != JsonValueKind.Array)
                continue;

            var windows = new List<Window>();
            var bucketIds = new List<string>();
            foreach (var bucket in buckets.EnumerateArray())
            {
                if (bucket.ValueKind != JsonValueKind.Object)
                    continue;
                if (!bucket.TryGetProperty("remaining_fraction", out var remProp) || remProp.ValueKind != JsonValueKind.Number)
                    continue;

                var remaining = remProp.GetDouble();
                if (double.IsNaN(remaining) || double.IsInfinity(remaining))
                    continue;
                var usedPercent = Math.Clamp((1.0 - remaining) * 100.0, 0.0, 100.0);

                var bucketId = bucket.TryGetProperty("id", out var idProp) && idProp.ValueKind == JsonValueKind.String
                    ? idProp.GetString() ?? ""
                    : "";
                if (bucketId.Length > 0)
                    bucketIds.Add(bucketId);

                var windowName = bucket.TryGetProperty("window", out var winProp) && winProp.ValueKind == JsonValueKind.String
                    ? winProp.GetString()
                    : null;
                var (id, lengthMinutes) = MapWindow(windowName, bucketId);

                DateTimeOffset? resetsAt = null;
                if (bucket.TryGetProperty("reset_time", out var resetProp)
                    && resetProp.ValueKind == JsonValueKind.String
                    && DateTimeOffset.TryParse(resetProp.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var parsedReset))
                {
                    resetsAt = parsedReset;
                }

                windows.Add(new Window(id, usedPercent, resetsAt, lengthMinutes));
            }

            if (windows.Count == 0)
                continue;

            var provider = ClassifyProvider(groupName, bucketIds);
            if (provider is null)
                continue;

            var ordered = windows
                .OrderBy(w => w.LengthMinutes ?? int.MaxValue)
                .ThenBy(w => w.Id, StringComparer.Ordinal)
                .ToList();
            snapshots.Add(new Snapshot(provider.Value, observedAt, SnapshotSource.AntigravityUsageCommand, ordered));
        }

        return snapshots;
    }

    private static (string Id, int? LengthMinutes) MapWindow(string? windowName, string bucketId) =>
        windowName switch
        {
            "5h" => ("five_hour", 300),
            "weekly" => ("seven_day", 10080),
            _ when bucketId.EndsWith("-5h", StringComparison.OrdinalIgnoreCase) => ("five_hour", 300),
            _ when bucketId.EndsWith("-weekly", StringComparison.OrdinalIgnoreCase) => ("seven_day", 10080),
            _ => (string.IsNullOrEmpty(bucketId) ? "unknown" : bucketId, null),
        };

    private static Provider? ClassifyProvider(string? groupName, IReadOnlyList<string> bucketIds)
    {
        if (string.Equals(groupName, "Gemini Models", StringComparison.OrdinalIgnoreCase)
            || bucketIds.Any(id => id.StartsWith("gemini-", StringComparison.OrdinalIgnoreCase)))
        {
            return Provider.AntigravityGemini;
        }

        if (string.Equals(groupName, "Claude and GPT models", StringComparison.OrdinalIgnoreCase)
            || bucketIds.Any(id => id.StartsWith("3p-", StringComparison.OrdinalIgnoreCase)))
        {
            return Provider.AntigravityClaude;
        }

        return null;
    }
}
