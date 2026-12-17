using System.Globalization;
using System.Text.Json.Serialization;

namespace Caja.Local;

// Only the user's text and display choice are mutable. Activity comes from the daily log.
public sealed record DailyReportNote(DateOnly Date, string Body, bool IncludeActivity, DateTimeOffset Updated)
{
    public const string Bucket = "report-notes";

    [JsonIgnore]
    public string Id => Key(Date);

    public static string Key(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    public string Compose(IReadOnlyList<string> completed, int minutes)
    {
        var text = Body.Trim();
        if (!IncludeActivity || completed.Count == 0 && minutes == 0) return text;
        var lines = new List<string> { $"完成 {completed.Count} 项待办  ·  实际专注 {minutes} 分钟" };
        lines.AddRange(completed.Select(title => $"•  {title.ReplaceLineEndings(" ")}"));
        if (text.Length > 0) lines.AddRange(["", text]);
        return string.Join("\n", lines);
    }

    // Previously published day reports stored both the statistics and note in one field.
    // Remove only a complete, recognised block. The original report remains unchanged.
    public static DailyReportNote FromReport(ReportEntry item, IReadOnlyList<string> completed, int minutes)
    {
        var lines = item.Body.ReplaceLineEndings("\n").Split('\n');
        const string separator = " 项待办  ·  实际专注 ";
        var header = lines[0].Split(separator);
        if (header.Length == 2 && header[0].StartsWith("完成 ", StringComparison.Ordinal) &&
            int.TryParse(header[0][3..], out var count) && count >= 0 && count < lines.Length &&
            header[1].EndsWith(" 分钟", StringComparison.Ordinal) && int.TryParse(header[1][..^3], out _) &&
            lines.Skip(1).Take(count).All(line => line.StartsWith("•  ", StringComparison.Ordinal)))
        {
            var restored = new DailyReportNote(item.Start, string.Join("\n", lines.Skip(count + 1)).TrimStart('\n'),
                true, item.Saved);
            if (restored.Compose(completed, minutes) == item.Body.ReplaceLineEndings("\n").Trim()) return restored;
            return new(item.Start, item.Body, false, item.Saved);
        }
        return new(item.Start, item.Body, true, item.Saved);
    }
}

public readonly record struct ReportPeriod(string Kind, DateOnly Start, DateOnly End)
{
    public static ReportPeriod At(string kind, DateOnly date)
    {
        var from = kind switch
        {
            "day" => date,
            "week" => date.AddDays(-((int)date.DayOfWeek + 6) % 7),
            "month" => new DateOnly(date.Year, date.Month, 1),
            "year" => new DateOnly(date.Year, 1, 1),
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };
        var to = kind switch
        {
            "week" => from.AddDays(Math.Min(6, DateOnly.MaxValue.DayNumber - from.DayNumber)),
            "month" => new DateOnly(from.Year, from.Month, DateTime.DaysInMonth(from.Year, from.Month)),
            "year" => new DateOnly(from.Year, 12, 31),
            _ => from
        };
        return new(kind, from, to);
    }

    public string Range => Kind switch
    {
        "year" => $"{Start:yyyy} 年",
        "month" => $"{Start:yyyy} 年 {Start.Month} 月",
        "week" when Start.Year == End.Year => $"{Start:yyyy.MM.dd} – {End:MM.dd}",
        "week" => $"{Start:yyyy.MM.dd} – {End:yyyy.MM.dd}",
        _ => $"{Start:yyyy.MM.dd}"
    };

    public DateOnly Step(int direction) => Kind switch
    {
        "year" => Start.AddYears(direction),
        "month" => Start.AddMonths(direction),
        "week" => Start.AddDays(direction * 7),
        _ => Start.AddDays(direction)
    };

    public IEnumerable<ReportPeriod> ExpectedSources()
    {
        var sourceKind = Kind switch { "week" => "day", "month" => "week", "year" => "month", _ => null };
        if (sourceKind == null) yield break;
        var next = At(sourceKind, Start);
        while (true)
        {
            yield return next;
            if (next.End >= End) yield break;
            next = At(sourceKind, next.End.AddDays(1));
        }
    }

    // A zero version identifies the live day record. The selected text is copied into
    // the parent report so later edits cannot alter its source snapshot.
    public ReportSource[] Options(IEnumerable<ReportEntry> reports, string? dayBody = null)
    {
        var period = this;
        var versions = reports.Where(x => x.Archived && x.Kind == period.Kind && x.Start == period.Start &&
                x.End == period.End && !string.IsNullOrWhiteSpace(x.Body))
            .OrderByDescending(x => x.Version)
            .Select(x => new ReportSource(x.Id, x.Kind, x.Start, x.End, x.Version, x.Body))
            .ToList();
        if (Kind == "day" && !string.IsNullOrWhiteSpace(dayBody) &&
            versions.FirstOrDefault()?.Body.ReplaceLineEndings("\n") != dayBody.ReplaceLineEndings("\n"))
        {
            versions.Insert(0, new($"day:{DailyReportNote.Key(Start)}", Kind, Start, End, 0, dayBody));
        }
        return versions.ToArray();
    }
}
