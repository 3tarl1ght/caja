using System.Globalization;
using System.Text.Json.Serialization;

namespace Caja.Local;

// A completion captures the title and the calendar date at the time of the action.
// Keep the original offset so travelling never moves a past entry into another day.
public sealed record DailyRecord(string TaskId, string Title, DateTimeOffset Completed)
{
    public const string Bucket = "daily";
    [JsonIgnore] public DateOnly Date => DateOnly.FromDateTime(Completed.DateTime);
    [JsonIgnore] public string Id => Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + "/" + TaskId;
    internal Workspace.Edit Save() => Workspace.Edit.Save(Bucket, Id, this);

    // Old databases kept only the last completion time on a live task. Never infer
    // a date from its creation time, or replace a snapshot with a renamed title.
    internal static IEnumerable<Workspace.Edit> Missing(IEnumerable<TodoItem> tasks, IEnumerable<string> recorded)
    {
        var seen = recorded.ToHashSet(StringComparer.Ordinal);
        foreach (var task in tasks)
        {
            if (task is not { Done: true, Completed: { } at }) continue;
            var entry = new DailyRecord(task.Id, task.Title, at);
            if (seen.Add(entry.Id)) yield return entry.Save();
        }
    }
}

public sealed class DailyHistory
{
    readonly IWorkspace store;
    readonly TimeProvider clock;
    Dictionary<DateOnly, string[]>? days;

    public DailyHistory(IWorkspace store, TimeProvider? clock = null)
    {
        this.store = store;
        this.clock = clock ?? TimeProvider.System;
        var rows = store.List<DailyRecord>(DailyRecord.Bucket);
        var missing = DailyRecord.Missing(store.List<TodoItem>("tasks"), rows.Select(row => row.Id));
        store.Write(missing.ToArray());
        store.Committed += change =>
        {
            if (change.Collection == DailyRecord.Bucket) days = null;
        };
    }

    // One read for the entire 7/30-day chart. Restores invalidate the same cache.
    Dictionary<DateOnly, string[]> Days => days ??= store.List<DailyRecord>(DailyRecord.Bucket)
        .GroupBy(row => row.Date)
        .ToDictionary(g => g.Key, g => g.OrderBy(row => row.Completed).ThenBy(row => row.TaskId, StringComparer.Ordinal)
            .Select(row => row.Title).ToArray());

    public IReadOnlyList<string> Done(DateOnly date) => Days.GetValueOrDefault(date) ?? [];
    public IReadOnlyList<DateOnly> Dates => Days.Keys.OrderDescending().ToArray();

    public void SaveDetails(TodoItem task, string? categoryToKeep = null)
    {
        if (!Agenda.Valid(task)) throw new ArgumentException("待办时段无效");
        // A widget can complete a task while its edit dialog is still open.
        var current = store.Get<TodoItem>("tasks", task.Id);
        var edit = Workspace.Edit.Save("tasks", task.Id, task with { Done = current?.Done ?? false, Completed = current?.Completed });
        if (TaskCategory.IsValid(categoryToKeep) && store.Get<TaskCategory>(TaskCategory.Bucket, categoryToKeep!) == null)
            store.Write(new TaskCategory(categoryToKeep!).Save(), edit);
        else store.Write(edit);
    }

    public void Toggle(string id)
    {
        if (store.Get<TodoItem>("tasks", id) is not { } task) return;
        var now = clock.GetLocalNow();
        var entry = new DailyRecord(id, task.Title, now);
        List<Workspace.Edit> edits = [];
        if (!task.Done) edits.Add(entry.Save());
        else if (task.Completed is { } at && DateOnly.FromDateTime(at.DateTime) == entry.Date)
            edits.Add(new(DailyRecord.Bucket, entry.Id, null));
        // Reopening on a later day leaves the earlier completion in the diary.
        var updated = task with { Done = !task.Done, Completed = task.Done ? null : now };
        edits.Add(Workspace.Edit.Save("tasks", id, updated));
        store.Write(edits.ToArray());
    }
}
