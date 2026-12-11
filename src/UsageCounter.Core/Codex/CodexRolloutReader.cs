using System.Globalization;
using System.Text.Json;
using UsageCounter.Core.Usage;

namespace UsageCounter.Core.Codex;

/// <summary>
/// Finds the newest Codex rate-limit Snapshot in the rollout files under <c>sessions/**</c> and
/// <c>archived_sessions/</c>. Newest means the greatest line <c>timestamp</c>; folder names and
/// mtimes are never trusted. Files are read backwards once, then only their appended bytes.
/// </summary>
public sealed class CodexRolloutReader(string home)
{
    private const int ChunkSize = 64 * 1024;
    private static readonly long MinUnixSeconds = DateTimeOffset.MinValue.ToUnixTimeSeconds();
    private static readonly long MaxUnixSeconds = DateTimeOffset.MaxValue.ToUnixTimeSeconds();
    private static readonly byte[] TokenCountMarker = "\"token_count\""u8.ToArray();

    private sealed record FileState(long Offset, Snapshot? Latest);

    private readonly Dictionary<string, FileState> _files = new(StringComparer.OrdinalIgnoreCase);

    public Snapshot? Refresh()
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var path in RolloutFiles())
        {
            seen.Add(path);
            try
            {
                _files[path] = Update(path, _files.GetValueOrDefault(path));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // Keep whatever was read before; the next Refresh retries.
            }
        }

        foreach (var gone in _files.Keys.Where(k => !seen.Contains(k)).ToList())
            _files.Remove(gone);

        return Newest(_files.Values.Select(f => f.Latest));
    }

    private IEnumerable<string> RolloutFiles()
    {
        var sessions = Path.Combine(home, "sessions");
        var archived = Path.Combine(home, "archived_sessions");
        var found = Enumerable.Empty<string>();
        if (Directory.Exists(sessions))
            found = found.Concat(Enumerate(sessions, SearchOption.AllDirectories));
        if (Directory.Exists(archived))
            found = found.Concat(Enumerate(archived, SearchOption.TopDirectoryOnly));
        return found.Where(p => p.EndsWith(".jsonl", StringComparison.OrdinalIgnoreCase)).ToList();
    }

    private static IEnumerable<string> Enumerate(string dir, SearchOption option)
    {
        try
        {
            return Directory.EnumerateFiles(dir, "rollout-*.jsonl", new EnumerationOptions
            {
                RecurseSubdirectories = option == SearchOption.AllDirectories,
                IgnoreInaccessible = true,
            }).ToList();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    private static FileState Update(string path, FileState? state)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        var length = stream.Length;
        if (state is null || length < state.Offset)
            return FirstSight(stream, length);
        if (length == state.Offset)
            return state;
        return ReadAppended(stream, state, length);
    }

    private static FileState FirstSight(FileStream stream, long length)
    {
        var end = EndOfLastLine(stream, length);

        // Walk [0, end - 1) backwards; every '\n' in it separates two whole lines. A line that spans
        // chunks is kept as a list of pieces (latest first) and joined once, so long lines stay linear.
        var pieces = new List<byte[]>();
        var pos = end - 1;
        while (pos > 0)
        {
            var start = Math.Max(0, pos - ChunkSize);
            var chunk = new byte[(int)(pos - start)];
            ReadAt(stream, start, chunk);

            var segmentEnd = chunk.Length;
            while (true)
            {
                var nl = chunk.AsSpan(0, segmentEnd).LastIndexOf((byte)'\n');
                if (nl < 0)
                {
                    pieces.Add(chunk[..segmentEnd]);
                    break;
                }
                pieces.Add(chunk[(nl + 1)..segmentEnd]);
                if (Parse(Join(pieces)) is { } found)
                    return new FileState(end, found);
                pieces.Clear();
                segmentEnd = nl;
            }
            pos = start;
        }

        return new FileState(end, pieces.Count > 0 ? Parse(Join(pieces)) : null);
    }

    /// <summary>Joins pieces collected latest-first back into file order.</summary>
    private static byte[] Join(List<byte[]> latestFirst)
    {
        if (latestFirst.Count == 1)
            return latestFirst[0];
        var joined = new byte[latestFirst.Sum(p => p.Length)];
        var offset = 0;
        for (var i = latestFirst.Count - 1; i >= 0; i--)
        {
            latestFirst[i].CopyTo(joined, offset);
            offset += latestFirst[i].Length;
        }
        return joined;
    }

    private static FileState ReadAppended(FileStream stream, FileState state, long length)
    {
        var buffer = new byte[length - state.Offset];
        ReadAt(stream, state.Offset, buffer);
        var span = buffer.AsSpan();
        var complete = span.LastIndexOf((byte)'\n') + 1;
        if (complete == 0)
            return state;

        var latest = state.Latest;
        foreach (var range in SplitLines(span[..complete].ToArray()))
            latest = Newest([latest, Parse(buffer.AsSpan(range))]);
        return new FileState(state.Offset + complete, latest);
    }

    private static IEnumerable<Range> SplitLines(byte[] bytes)
    {
        var start = 0;
        while (start < bytes.Length)
        {
            var nl = Array.IndexOf(bytes, (byte)'\n', start);
            var end = nl < 0 ? bytes.Length : nl;
            yield return start..end;
            start = end + 1;
        }
    }

    /// <summary>Offset just past the last '\n', or 0 when the file holds no complete line.</summary>
    private static long EndOfLastLine(FileStream stream, long length)
    {
        var pos = length;
        var buffer = new byte[ChunkSize];
        while (pos > 0)
        {
            var start = Math.Max(0, pos - ChunkSize);
            var chunk = buffer.AsSpan(0, (int)(pos - start));
            ReadAt(stream, start, chunk);
            var nl = chunk.LastIndexOf((byte)'\n');
            if (nl >= 0)
                return start + nl + 1;
            pos = start;
        }
        return 0;
    }

    private static void ReadAt(FileStream stream, long offset, Span<byte> into)
    {
        stream.Position = offset;
        stream.ReadExactly(into);
    }

    private static Snapshot? Newest(IEnumerable<Snapshot?> snapshots) =>
        snapshots.Where(s => s is not null).MaxBy(s => s!.ObservedAt);

    private static Snapshot? Parse(ReadOnlySpan<byte> line)
    {
        if (line.IndexOf(TokenCountMarker) < 0)
            return null;
        try
        {
            var reader = new Utf8JsonReader(line);
            using var doc = JsonDocument.ParseValue(ref reader);
            return FromEvent(doc.RootElement);
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or FormatException or ArgumentException)
        {
            return null; // A malformed or out-of-range line is skipped.
        }
    }

    private static Snapshot? FromEvent(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object)
            return null;
        if (!root.TryGetProperty("payload", out var payload) || payload.ValueKind != JsonValueKind.Object)
            return null;
        if (!payload.TryGetProperty("type", out var type) || type.ValueKind != JsonValueKind.String || type.GetString() != "token_count")
            return null;
        if (!payload.TryGetProperty("rate_limits", out var limits) || limits.ValueKind != JsonValueKind.Object)
            return null;
        if (limits.TryGetProperty("limit_id", out var limitId)
            && limitId.ValueKind != JsonValueKind.Null
            && !(limitId.ValueKind == JsonValueKind.String && limitId.GetString() == "codex"))
            return null;
        if (!root.TryGetProperty("timestamp", out var ts) || ts.ValueKind != JsonValueKind.String
            || !DateTimeOffset.TryParse(ts.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var observedAt))
            return null;

        var windows = new List<Window>();
        foreach (var slot in (string[])["primary", "secondary"])
        {
            if (limits.TryGetProperty(slot, out var w) && ToWindow(w) is { } window)
                windows.Add(window);
        }
        return new Snapshot(Provider.Codex, observedAt, SnapshotSource.CodexRollout, windows);
    }

    private static Window? ToWindow(JsonElement slot)
    {
        if (slot.ValueKind != JsonValueKind.Object)
            return null;
        if (!slot.TryGetProperty("window_minutes", out var minutes) || !minutes.TryGetInt32(out var m))
            return null;
        if (!slot.TryGetProperty("used_percent", out var used) || used.ValueKind != JsonValueKind.Number)
            return null;
        DateTimeOffset? resetsAt = slot.TryGetProperty("resets_at", out var reset) && reset.TryGetInt64Safe(out var seconds)
            && seconds >= MinUnixSeconds && seconds <= MaxUnixSeconds
            ? DateTimeOffset.FromUnixTimeSeconds(seconds)
            : null;
        return new Window(WindowId(m), used.GetDouble(), resetsAt, m);
    }

    /// <summary>Maps a length to a stable id, tolerating ±5% drift.</summary>
    public static string WindowId(int minutes) =>
        Math.Abs(minutes - 300) <= 15 ? "five_hour"
        : Math.Abs(minutes - 10080) <= 504 ? "seven_day"
        : $"window_{minutes}";
}

internal static class JsonElementExtensions
{
    public static bool TryGetInt64Safe(this JsonElement e, out long value)
    {
        value = 0;
        return e.ValueKind == JsonValueKind.Number && e.TryGetInt64(out value);
    }
}
