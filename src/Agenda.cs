using System.Globalization;
using System.Text.Json.Serialization;

namespace Caja.Local;

// Minutes are local wall time. An end past midnight belongs to the same task.
public sealed record TimeSlot(int Start, int End)
{
    [JsonIgnore] public string Label => $"{Format(Start)} 至 {(End >= 1440 ? "次日 " : "")}{Format(End)}";
    public static string Format(int minute) => $"{minute / 60 % 24:D2}:{minute % 60:D2}";
    public static TimeSlot? Parse(string from, string until)
    {
        static bool Read(string value, out TimeOnly time) =>
            TimeOnly.TryParseExact(value.Trim(), "H:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out time);
        if (!Read(from, out var a) || !Read(until, out var b) || a == b) return null;
        int start = a.Hour * 60 + a.Minute, end = b.Hour * 60 + b.Minute;
        return new(start, end < start ? end + 1440 : end);
    }
}

public static class Agenda
{
    public sealed record Block(TodoItem Task, int Start, int End, int Lane, int Lanes);
    public static bool Valid(TodoItem task) => task.Slot is not { } slot ||
        task.DueDate != null && slot.Start is >= 0 and < 1440 && slot.End > slot.Start && slot.End < slot.Start + 1440;

    public static TodoItem[] OnDate(IEnumerable<TodoItem> tasks, DateOnly date) =>
        tasks.Where(t => t.DueDate == date || (t.Slot?.End > 1440 && t.DueDate?.DayNumber == date.DayNumber - 1))
            .OrderBy(t => t.DueDate != date ? 0 : t.Slot?.Start ?? -1).ToArray();

    public static TodoItem Move(TodoItem task, DateOnly day, int? minute)
    {
        int duration = task.Slot is { } old ? old.End - old.Start : 30;
        return task with { DueDate = day, Slot = minute is { } start ? new(start, start + duration) : null };
    }

    public static List<Block> Layout(IEnumerable<TodoItem> tasks, DateOnly date)
    {
        List<Block> result = [], group = [];
        List<int> ends = [];
        void Flush()
        {
            result.AddRange(group.Select(b => b with { Lanes = ends.Count }));
            group.Clear();
            ends.Clear();
        }
        foreach (var task in OnDate(tasks, date))
        {
            if (task.Slot is not { } slot) continue;
            int offset = task.DueDate == date ? 0 : 1440;
            int start = Math.Max(0, slot.Start - offset), end = Math.Min(1440, slot.End - offset);
            if (ends.All(x => x <= start)) Flush();
            int lane = ends.FindIndex(x => x <= start);
            if (lane < 0) { lane = ends.Count; ends.Add(0); }
            ends[lane] = Math.Max(start + 24, end);
            group.Add(new(task, start, end, lane, 1));
        }
        Flush();
        return result;
    }
}
