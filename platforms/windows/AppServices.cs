using Caja.Local;
namespace Caja.Windows;

internal record Preferences(bool Dark, string[] Order, string[] Hidden, string[] Cards, string Background = "mist")
{
    public WorkspaceGradient? CustomGradient { get; init; }
    private static readonly string[] LegacyOrder = ["focus", "star", "tasks", "favorites", "reports", "transfer"];
    public static Preferences Default => new(false, ["tasks", "calendar", "focus", "star", "countdowns", "favorites", "reports", "transfer"], [], ["chart", "focus", "tasks"]);

    public Preferences UpdateDefaults()
    {
        var order = Order.ToList();
        if (!order.Contains("calendar")) order.Insert(order.IndexOf("tasks") + 1, "calendar");
        if (!order.Contains("countdowns")) order.Insert(order.IndexOf("star") + 1, "countdowns");
        var cards = Cards.Where(key => key != "recent").ToArray();
        var custom = CustomGradient?.Normalize();
        return this with
        {
            Order = Order.SequenceEqual(LegacyOrder) ? Default.Order : order.ToArray(),
            Cards = cards.Length == 0 ? Default.Cards : cards,
            Background = Background == WorkspaceGradient.Key && custom != null ? WorkspaceGradient.Key : WorkspacePalette.Find(Background).Key,
            CustomGradient = custom
        };
    }
}

internal sealed class AppServices
{
    public IWorkspace Store { get; }
    public IReportModel Model { get; }
    public string Folder { get; }
    public FocusTimer Timer { get; }
    public Preferences Preferences { get; private set; }
    public bool Dark => Preferences.Dark;
    public Action<string> Navigate { get; set; } = delegate { };
    public Action<string> Toast { get; set; } = delegate { };
    public Action CreateTask { get; set; } = delegate { };
    public Action CreateTaskFromSticker { get; set; } = delegate { };
    public Action Refresh { get; set; } = delegate { };
    public void Settings() => Open("settings");
    public void Notify(string message) => Toast(message);
    public void NewTask() => CreateTask();
    public void Open(string key) => Navigate(key);
    public static DateOnly Today => DateOnly.FromDateTime(DateTime.Now);
    public DateOnly Date { get; private set; }
    public Plan Plan { get; private set; }
    public Schedule Schedule { get; private set; }
    public IReadOnlyList<TodoItem> Tasks { get; private set; }
    readonly DailyHistory daily;
    readonly TaskCategories taskCategories;
    bool editingCategories;
    public string[] Categories => taskCategories.Names(Tasks);
    List<WorkLog>? history;
    public AppServices(string folder, IWorkspace store, IReportModel model)
    {
        Folder = folder; Store = store; Model = model;
        Timer = new(Store);
        daily = new(Store);
        taskCategories = new(Store);
        Tasks = Store.List<TodoItem>("tasks");
        var saved = Store.Get<Preferences>("ui", "desktop");
        Preferences = saved?.UpdateDefaults() ?? Preferences.Default;
        if (saved != null && (!saved.Order.SequenceEqual(Preferences.Order) || !saved.Cards.SequenceEqual(Preferences.Cards)
            || saved.Background != Preferences.Background || saved.CustomGradient != Preferences.CustomGradient))
            Store.Put("ui", "desktop", Preferences);
        Date = Timer.Active?.Plan.Date ?? Today;
        Plan = Load(Date); Schedule = Planner.Compute(Plan);
        Store.Committed += c =>
        {
            if (c.Collection == "tasks" && !editingCategories) Tasks = Store.List<TodoItem>("tasks");
            if (c.Collection == "work") history = null;
        };
        Timer.Reminder += s => Notify(s);
        Timer.Changed += () => Refresh();
    }
    public void Configure(Preferences prefs, bool refresh = true)
    {
        Store.Put("ui", "desktop", prefs);
        Preferences = prefs;
        if (refresh) Refresh();
    }
    public IReadOnlyList<string> Done(DateOnly date) => daily.Done(date);
    public IReadOnlyList<DateOnly> DoneDates => daily.Dates;
    public int Focused(DateOnly date) => Timer.Seconds(date, history ??= Store.List<WorkLog>("work")) / 60;
    public string ResolveCategory(string name) => taskCategories.Resolve(name, Tasks);
    public void Save(TodoItem item)
    {
        daily.SaveDetails(item, item.Category);
        Refresh();
    }
    public void ChangeCategory(string? original, string? replacement)
    {
        editingCategories = true;
        try { taskCategories.Change(original, replacement); }
        finally { editingCategories = false; }
        Tasks = Store.List<TodoItem>("tasks");
        Refresh();
    }
    public void Toggle(string id) { daily.Toggle(id); Refresh(); }
    public void Remove(TodoItem task)
    {
        if (Timer.Active?.Queue.Any(p => p.Id == task.Id) == true) { Notify("计时中仍有此事项，请先结束或重新分配。"); return; }
        List<Workspace.Edit> edits = [new("tasks", task.Id, null)];
        foreach (var plan in Store.List<Plan>("plans").Where(p => p.Tasks.Any(t => t.Id == task.Id)))
            edits.Add(Workspace.Edit.Save("plans", plan.Key, plan with { Tasks = plan.Tasks.Where(a => a.Id != task.Id).ToArray() }));
        Store.Write(edits.ToArray()); SelectDate(Date);
    }
    Plan Load(DateOnly date)
    {
        var initial = Plan.Default(date);
        return Store.Get<Plan>("plans", initial.Key) ?? initial;
    }
    public void SelectDate(DateOnly date)
    {
        Plan = Load(date); Date = date; Schedule = Planner.Compute(Plan); Refresh();
    }
    public void Update(Plan plan)
    {
        try
        {
            var schedule = Planner.Compute(plan);
            Store.Put("plans", plan.Key, plan);
            Date = plan.Date; Plan = plan; Schedule = schedule; Refresh();
        }
        catch (ArgumentException ex) { Notify(ex.Message); }
    }
    public void Add(string id)
    {
        if (Plan.Tasks.Any(t => t.Id == id)) { Notify("这项待办已在计划内"); return; }
        if (!Tasks.Any(t => t.Id == id && !t.Done)) { Notify("请添加未完成的待办"); return; }
        int weight = Plan.Tasks.Length == 0 ? 100 : Math.Max(1, (int)Plan.Tasks.Average(t => t.Weight));
        Update(Plan with { Tasks = [.. Plan.Tasks, new(id, weight)] });
    }
    public ClockInfo Clock => Timer.Read(Plan, Schedule, Tasks);
    public void Play()
    {
        if (Timer.Active == null)
        {
            if (Date != Today) { Notify("请先选择今天的计划"); Open("focus"); return; }
            if (Store.Get<Plan>("plans", Plan.Key) == null)
            {
                Plan = Plan with { Start = DateTime.Now.ToString("HH:mm") };
                Schedule = Planner.Compute(Plan);
                Store.Put("plans", Plan.Key, Plan);
            }
        }
        Timer.Play(Plan, Schedule);
    }
    public void Stop() => Timer.Stop();
    public void Skip() => Timer.Skip();
}

