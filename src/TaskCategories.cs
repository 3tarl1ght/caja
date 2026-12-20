namespace Caja.Local;

public sealed record TaskCategory(string Name)
{
    public const string Bucket = "task-categories";
    public const int MaxLength = 30;

    internal static bool IsValid(string? name) =>
        name is { Length: > 0 and <= MaxLength } && name == name.Trim() &&
        !name.Any(char.IsControl) && name is not ("全部分类" or "未分类");

    internal Workspace.Edit Save() => Workspace.Edit.Save(Bucket, Name, this);
}

// Older tasks use their category name as the reference. Keep those names
// visible while letting explicit category records exist without any tasks.
public sealed class TaskCategories(IWorkspace store)
{
    public string[] Names(IEnumerable<TodoItem> tasks) => store.List<TaskCategory>(TaskCategory.Bucket)
        .Select(entry => entry.Name).Concat(tasks.Select(task => task.Category))
        .Where(name => name.Length != 0).Distinct(StringComparer.Ordinal)
        .Order(StringComparer.CurrentCulture).ToArray();

    public string Resolve(string text, IEnumerable<TodoItem> tasks)
    {
        var name = text.Trim();
        if (name.Length == 0) return name;
        var names = Names(tasks);
        if (names.Contains(name, StringComparer.Ordinal)) return name;
        return names.FirstOrDefault(existing => Matches(existing, name)) ?? Validate(name);
    }

    public void Change(string? original, string? edited)
    {
        var tasks = store.List<TodoItem>("tasks");
        var names = Names(tasks);
        if (original != null && !names.Contains(original, StringComparer.Ordinal))
            throw new ArgumentException("这个分类已不存在。");
        var replacement = edited == null ? "" : Validate(edited.Trim());
        if (original == replacement) return;
        if (edited != null && names.Any(name => name != original && Matches(name, replacement)))
            throw new ArgumentException("已有同名分类。");

        List<Workspace.Edit> edits = [];
        if (replacement != "") edits.Add(new TaskCategory(replacement).Save());
        if (original != null)
        {
            foreach (var task in tasks.Where(task => task.Category == original))
                edits.Add(Workspace.Edit.Save("tasks", task.Id, task with { Category = replacement }));
            edits.Add(new(TaskCategory.Bucket, original, null));
        }
        store.Write(edits.ToArray());
    }

    static bool Matches(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    static string Validate(string name)
    {
        if (!TaskCategory.IsValid(name))
            throw new ArgumentException("请输入 1 至 30 个字符的分类名称，避免使用「全部分类」或「未分类」。");
        return name;
    }
}
