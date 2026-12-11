using System.Globalization;
using System.Text.RegularExpressions;
using UsageCounter.Core.Usage;

namespace UsageCounter.Core.Claude;

/// <summary>
/// Parses the quota rows of <c>claude -p "/usage"</c>, e.g.
/// <c>Current session: 7% used · resets Oct 5, 5:19am (Asia/Hong_Kong)</c>.
/// </summary>
public static partial class UsageTextParser
{
    private static readonly string[] ResetFormats =
    [
        "MMM d, h:mmtt", "MMM d, htt",
        "MMM d, yyyy, h:mmtt", "MMM d, yyyy, htt",
    ];

    [GeneratedRegex(@"^(?<title>Current session|Current week \((?<scope>[^)]+)\)): (?<pct>\d+)% used(?: · resets (?<reset>.+?) \((?<zone>[^)]+)\))?\s*$", RegexOptions.Multiline)]
    private static partial Regex QuotaRow();

    public static IReadOnlyList<Window> Parse(string text, DateTimeOffset now)
    {
        var windows = new List<Window>();
        foreach (Match row in QuotaRow().Matches(text))
        {
            var id = WindowId(row.Groups["title"].Value, row.Groups["scope"].Value);
            var used = double.Parse(row.Groups["pct"].Value, CultureInfo.InvariantCulture);
            var resetsAt = row.Groups["reset"].Success
                ? ParseReset(row.Groups["reset"].Value, row.Groups["zone"].Value, now)
                : null;
            windows.Add(new Window(id, used, resetsAt, Window.KnownLength(id)));
        }
        return windows;
    }

    private static string WindowId(string title, string scope) => (title, scope) switch
    {
        ("Current session", _) => "five_hour",
        (_, "all models") => "seven_day",
        _ => "seven_day_" + scope.ToLowerInvariant().Replace(" only", "").Replace(' ', '_'),
    };

    /// <summary>
    /// The text truncates the Reset to the minute (…:59.5s prints as the minute before), so the
    /// parsed time is rounded up by one minute. No year means the next occurrence from now.
    /// </summary>
    private static DateTimeOffset? ParseReset(string text, string zoneId, DateTimeOffset now)
    {
        if (!DateTime.TryParseExact(text.ToUpperInvariant(), ResetFormats, CultureInfo.InvariantCulture,
                DateTimeStyles.AllowWhiteSpaces, out var local))
            return null;

        TimeZoneInfo zone;
        try { zone = TimeZoneInfo.FindSystemTimeZoneById(zoneId); }
        catch (TimeZoneNotFoundException) { zone = TimeZoneInfo.Local; }

        var hasYear = text.Count(c => c == ',') == 2;
        if (!hasYear)
        {
            local = new DateTime(TimeZoneInfo.ConvertTime(now, zone).Year, local.Month, local.Day, local.Hour, local.Minute, 0);
            if (local < TimeZoneInfo.ConvertTime(now, zone).DateTime.AddDays(-1))
                local = local.AddYears(1);
        }

        var offset = zone.GetUtcOffset(local);
        return new DateTimeOffset(local, offset).AddMinutes(1);
    }
}
