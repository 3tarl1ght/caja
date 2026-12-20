using System.Runtime.InteropServices;
using System.Text.Json;

namespace Caja.Local;

public record TodoItem(string Id, string Title, bool Done, bool Star, string Category, string Note, DateTimeOffset Created, DateTimeOffset? Completed = null,
    DateOnly? DueDate = null, TimeSlot? Slot = null);
public record Allocation(string Id, int Weight)
{
    public string? Color { get; init; }
}
public record Plan(DateOnly Date, string Start, int Total, int Every, int Rest, bool Day, string[][] Blocks, string[][] Periods, Allocation[] Tasks)
{
    public string? FreeFocusColor { get; init; }
    public string? RestColor { get; init; }

    public static Plan Default(DateOnly date) => new(date, DateTime.Now.ToString("HH:mm"), 120, 30, 5, false,
        [], [["09:00", "11:30"], ["13:30", "17:00"]], []);
    public string Key => Date.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
}
public record Segment(string Type, int Start, int End);
public record Phase(string Type, string Id, int Seconds);
public record Schedule(int Start, int End, int Focus, int Rest, int Gap, int Skip, Segment[] Segments, int[] Minutes)
{
    public IEnumerable<Phase> Phases(Plan plan)
    {
        int index = 0, allocated = 0;
        foreach (var block in Segments)
        {
            int length = block.End - block.Start;
            if (block.Type != "work" || plan.Tasks.Length == 0) { yield return new(block.Type, "", length * 60); continue; }
            while (length > 0)
            {
                int work = Math.Min(length, Minutes[index] - allocated);
                if (work > 0) yield return new("work", plan.Tasks[index].Id, work * 60);
                length -= work;
                allocated += work;
                if (allocated == Minutes[index]) { index++; allocated = 0; }
            }
        }
    }
}

public static class Planner
{
    [DllImport("caja_core", CallingConvention = CallingConvention.Cdecl)]
    static extern IntPtr caja_schedule([MarshalAs(UnmanagedType.LPUTF8Str)] string input);
    [DllImport("caja_core", CallingConvention = CallingConvention.Cdecl)]
    static extern void caja_free(IntPtr value);
    [DllImport("caja_core", CallingConvention = CallingConvention.Cdecl)]
    static extern uint caja_abi_version();
    static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);
    public static Schedule Compute(Plan plan)
    {
        if (caja_abi_version() != 1) throw new InvalidOperationException("排程核心版本不匹配。");
        var json = JsonSerializer.Serialize(new { plan.Start, plan.Total, plan.Every, plan.Rest, plan.Blocks, plan.Day, plan.Periods, Weights = plan.Tasks.Select(t => t.Weight) }, Options);
        var ptr = caja_schedule(json);
        try
        {
            using var doc = JsonDocument.Parse(Marshal.PtrToStringUTF8(ptr) ?? "{}");
            if (doc.RootElement.TryGetProperty("error", out var error)) throw new ArgumentException(error.GetString());
            return doc.Deserialize<Schedule>(Options) ?? throw new InvalidDataException("排程结果无效。");
        }
        finally { caja_free(ptr); }
    }
    // Redistribute the other rows proportionally while keeping exact integer minutes.
    public static Plan Assign(Plan plan, int index, int minutes)
    {
        var current = Compute(plan);
        var next = plan.Tasks.ToArray();
        if (next.Length < 2 || minutes < 1 || minutes > current.Focus - next.Length + 1)
            throw new ArgumentException($"请保留每项至少 1 分钟，共可分配 {current.Focus} 分钟。");
        int left = current.Focus - minutes, old = current.Focus - current.Minutes[index], count = next.Length - 1;
        for (int i = 0; i < next.Length; i++)
        {
            int n = minutes;
            if (i != index)
            {
                n = Math.Clamp((int)Math.Round((double)left * current.Minutes[i] / old), 1, left - count + 1);
                old -= current.Minutes[i]; left -= n; count--;
            }
            next[i] = next[i] with { Weight = n };
        }
        return plan with { Tasks = next };
    }
}

public record WorkLog(DateTimeOffset Began, int Seconds, string TaskId);
public record Session(Plan Plan, Phase[] Queue, int Offset, DateTimeOffset? Since);
public record ClockInfo(bool Running, bool Started, int Remaining, string Phase, string Title, double Fraction);

// Wall-clock deltas survive sleep and process restart. Never auto-credit future intervals.
public sealed class FocusTimer(IWorkspace store, TimeProvider? provider = null)
{
    readonly TimeProvider time = provider ?? TimeProvider.System;
    public Session? Active { get; private set; } = store.Get<Session>("session", "active");
    public event Action? Changed;
    public event Action<string>? Reminder;
    DateTimeOffset Now => time.GetUtcNow();
    int Used(Session s) => Math.Clamp(s.Since is { } since ? (int)Math.Clamp((Now - since).TotalSeconds, 0, s.Queue[0].Seconds - s.Offset) : 0, 0, s.Queue[0].Seconds - s.Offset);
    public ClockInfo Read(Plan plan, Schedule schedule, IReadOnlyList<TodoItem> tasks)
    {
        var active = Active;
        var head = active?.Queue[0] ?? schedule.Phases(plan).First();
        int remaining = head.Seconds - (active == null ? 0 : active.Offset + Used(active));
        string phase = head.Type switch { "work" => "专注", "break" => "短休", "gap" => "间歇", _ => "休息" };
        string title = head.Type != "work" ? "休息一下" : tasks.FirstOrDefault(x => x.Id == head.Id)?.Title ?? "自由专注";
        return new(active?.Since != null, active != null, remaining, phase, title, (double)remaining / head.Seconds);
    }
    public void Play(Plan plan, Schedule schedule)
    {
        if (Active == null) Commit(new(plan, schedule.Phases(plan).ToArray(), 0, Now));
        else if (Active.Since == null) Commit(Active with { Since = Now });
        else Advance(false, false);
    }
    public void Skip() => Advance(true, false);
    public void Stop() => Advance(true, true);
    public void Tick()
    {
        if (Active is { Since: not null } s && Used(s) + s.Offset >= s.Queue[0].Seconds)
        {
            Advance(true, false);
            Reminder?.Invoke(Active == null ? "本次计划已完成" : Active.Queue[0].Type == "work" ? "可以开始下一段专注了" : "专注结束，可以休息一下了");
        }
    }
    void Advance(bool skip, bool stop)
    {
        if (Active is not { } state) return;
        int used = Used(state);
        var head = state.Queue[0];
        WorkLog? log = head.Type == "work" && used > 0 ? new(state.Since!.Value, used, head.Id) : null;
        Session? next = state with { Since = null, Offset = state.Offset + used };
        if (skip || next.Offset == head.Seconds) next = stop || state.Queue.Length == 1 ? null : new(state.Plan, state.Queue[1..], 0, null);
        Commit(next, log);
    }
    // A paused plan can change ownership of the remaining work. Rest intervals stay in place.
    public void Reassign(Allocation[] tasks)
    {
        if (Active is not { Since: null } state) throw new InvalidOperationException("请先暂停计时。");
        int total = state.Queue.Where(p => p.Type == "work").Sum(p => p.Seconds) - (state.Queue[0].Type == "work" ? state.Offset : 0);
        if (total <= 0) throw new InvalidOperationException("没有剩余的专注时间。");
        if (tasks.Length == 0) tasks = [new("", 1)];
        if (tasks.Length > total || tasks.Any(x => x.Weight < 1)) throw new ArgumentException("请检查任务比例。");
        List<Phase> queue = [];
        var left = tasks.Sum(t => (double)t.Weight);
        int i = 0, quota = 0;
        for (int j = 0; j < state.Queue.Length; j++)
        {
            var p = state.Queue[j];
            int seconds = p.Seconds - (j == 0 ? state.Offset : 0);
            if (p.Type != "work") { queue.Add(p with { Seconds = seconds }); continue; }
            while (seconds > 0)
            {
                if (quota == 0)
                {
                    quota = Math.Clamp((int)Math.Round((double)total * tasks[i].Weight / left), 1, total - tasks.Length + i + 1);
                    left -= tasks[i].Weight; total -= quota;
                }
                int part = Math.Min(seconds, quota);
                queue.Add(new("work", tasks[i].Id, part)); seconds -= part; quota -= part;
                if (quota == 0) i++;
            }
        }
        Commit(new(state.Plan with { Tasks = tasks.Where(a => a.Id.Length > 0).ToArray() }, queue.ToArray(), 0, null));
    }
    void Commit(Session? next, WorkLog? log = null)
    {
        List<Workspace.Edit> edits = [next == null ? new("session", "active", null) : Workspace.Edit.Save("session", "active", next)];
        if (log != null) edits.Add(Workspace.Edit.Save("work", Guid.NewGuid().ToString("N"), log));
        store.Write(edits.ToArray()); Active = next; Changed?.Invoke();
    }
    public int Seconds(DateOnly date, IEnumerable<WorkLog> history)
    {
        var start = new DateTimeOffset(date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Local));
        var end = new DateTimeOffset(date.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Local));
        int Overlap(WorkLog log) => (int)Math.Max(0, Math.Min((end - log.Began).TotalSeconds, log.Seconds) - Math.Max((start - log.Began).TotalSeconds, 0));
        int total = history.Sum(Overlap);
        if (Active is { Since: { } since } s && s.Queue[0].Type == "work") total += Overlap(new(since, Used(s), ""));
        return total;
    }
}


