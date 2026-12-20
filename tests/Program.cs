using Caja.Local;
using Caja.Windows;
using System.Net;
using System.Net.Sockets;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

// Isolated files and clock. The model tests use only a loopback server and synthetic content.
HttpClient.DefaultProxy = new WebProxy();
var date = new DateOnly(2026, 12, 17);
var origin = new DateTimeOffset(date.ToDateTime(new TimeOnly(9, 0), DateTimeKind.Local));
var plan = Plan.Default(date) with
{
    Start = "09:00", Total = 11, Every = 5, Rest = 1,
    Tasks = [new("a", 1), new("b", 1)], Blocks = []
};
TodoItem[] tasks = [new("a", "阅读", false, true, "工作", "", origin),
                    new("b", "摘录", false, false, "学习", "", origin)];
var root = Directory.CreateTempSubdirectory("caja-tests-");
int passed = 0, failed = 0;

void Test(string name, Action<string, TestClock> check)
{
    try
    {
        check(Path.Combine(root.FullName, $"{name}.db"), new TestClock(origin));
        Console.WriteLine($"PASS  {name}");
        passed++;
    }
    catch (Exception error)
    {
        Console.Error.WriteLine($"FAIL  {name}\n{error}");
        failed++;
    }
}

static void Check(bool ok, string message)
{
    if (!ok) throw new Exception(message);
}

static void Throws<T>(Action action) where T : Exception
{
    try { action(); }
    catch (T) { return; }
    throw new Exception($"Expected {typeof(T).Name}.");
}

[SupportedOSPlatform("windows")]
static void CheckModelProfile(string path, TestClock _)
{
    var client = new ModelClient(path);
    var key = Guid.NewGuid().ToString("N");
    const string url = "http://127.0.0.1:8080/v1";
    Check(!client.Configured, "Unexpected profile on first run");
    try
    {
        client.GenerateAsync("", "", default).GetAwaiter().GetResult();
        throw new Exception("Unconfigured model unexpectedly returned a result");
    }
    catch (InvalidOperationException) { }
    try
    {
        client.Save(url + "?x=1", "demo", key);
        throw new Exception("Query string accepted in model endpoint");
    }
    catch (ArgumentException) { }
    client.Save(url, "demo", key);
    var encrypted = File.ReadAllBytes(path);
    Check(encrypted.AsSpan().IndexOf(Encoding.UTF8.GetBytes(key)) < 0, "Key stored in plaintext");
    using var clear = JsonDocument.Parse(ProtectedData.Unprotect(encrypted, null, DataProtectionScope.CurrentUser));
    Check(clear.RootElement.GetProperty("Token").GetString() == key, "DPAPI roundtrip failed");
    var reopened = new ModelClient(path);
    Check(reopened is { Configured: true, Endpoint: url, Name: "demo" }, "Profile not restored");
    reopened.Clear();
    Check(!File.Exists(path) && !reopened.Configured, "Profile removal failed");
}

[SupportedOSPlatform("windows")]
static async Task CheckModelRequest(string file, bool redirect)
{
    using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
    var token = deadline.Token;
    using var listener = new HttpListener();
    int port;
    using (var probe = new TcpListener(IPAddress.Loopback, 0))
    {
        probe.Start();
        port = ((IPEndPoint)probe.LocalEndpoint).Port;
    }
    string address = $"http://127.0.0.1:{port}/";
    listener.Prefixes.Add(address);
    listener.Start();
    var client = new ModelClient(file);
    var key = Guid.NewGuid().ToString("N");
    client.Save(address + (redirect ? "v1/chat/completions" : "v1/"), "demo", redirect ? "" : key);
    var pending = client.GenerateAsync("生成周报", "仅限测试数据", token);
    var context = await listener.GetContextAsync().WaitAsync(token);
    var request = context.Request;
    using (var response = context.Response)
    {
        Check(request.HttpMethod == "POST" && request.RawUrl == "/v1/chat/completions",
              "Unexpected completion URL or method");
        Check(request.Headers["Authorization"] == (redirect ? null : $"Bearer {key}"),
              "Unexpected authorization header");
        using var body = await JsonDocument.ParseAsync(request.InputStream, cancellationToken: token);
        var messages = body.RootElement.GetProperty("messages");
        Check(body.RootElement.GetProperty("model").GetString() == "demo" &&
              messages.GetArrayLength() == 2 &&
              messages[0].GetProperty("role").GetString() == "system" &&
              messages[0].GetProperty("content").GetString() == "生成周报" &&
              messages[1].GetProperty("role").GetString() == "user" &&
              messages[1].GetProperty("content").GetString() == "仅限测试数据",
              "Model request did not match supplied material");
        if (redirect)
        {
            response.StatusCode = 307;
            response.RedirectLocation = address + "unexpected";
        }
        else
        {
            var data = Encoding.UTF8.GetBytes("""{"choices":[{"message":{"content":"周报草稿"}}]}""");
            response.ContentType = "application/json";
            response.ContentLength64 = data.Length;
            await response.OutputStream.WriteAsync(data, token);
        }
    }
    if (!redirect)
    {
        Check(await pending == "周报草稿", "Unexpected model result");
        return;
    }
    // Following a redirect would hit the same loopback listener and time out instead of returning 307.
    try { await pending; }
    catch (InvalidOperationException e) when (e.Message.Contains("307")) { return; }
    throw new Exception("The model endpoint redirected without an error.");
}

try
{
    Test("storage-roundtrip", (path, clock) =>
    {
        using (var db = new Workspace(path, clock))
        {
            List<Change> changes = [];
            db.Committed += changes.Add;
            db.Put("tasks", "a", tasks[0]);
            db.Put("tasks", "b", tasks[1]);
            db.Put("tasks", "a", tasks[0] with { Done = true });
            db.Delete("tasks", "b");
            Check(changes.SequenceEqual(db.Since(0)), "Journal and commit notifications diverged");
            Check(db.Since(changes[0].Revision, 1).Single() == changes[1], "Incorrect cursor paging");
            Check(changes[^1].Deleted && changes[^1].Revision > changes[2].Revision, "Missing deletion");
        }
        using var reopened = new Workspace(path, clock);
        Check(reopened.List<TodoItem>("tasks").Single() == (tasks[0] with { Done = true }),
              "Expected updated task after restart");
        Check(reopened.Get<TodoItem>("tasks", "b") is null, "Deleted task resurfaced");
    });

    Test("migrate-legacy-documents-profile", (path, clock) =>
    {
        var documents = Path.ChangeExtension(path, ".documents");
        var old = Path.Combine(documents, "legacy-copy", "Caja");
        var invalid = Path.Combine(documents, "unrelated", "Caja");
        var destination = Directory.CreateDirectory(Path.Combine(documents, "Caja")).FullName;
        var local = Path.ChangeExtension(path, ".local");
        var portable = Path.ChangeExtension(path, ".portable");
        Directory.CreateDirectory(invalid);
        File.WriteAllText(Path.Combine(invalid, "caja.db"), "Unrelated file");
        using (var source = new Workspace(Path.Combine(old, "caja.db"), clock))
        {
            source.Put("tasks", "a", tasks[0]);
            Directory.CreateDirectory(Path.Combine(old, "Backups"));
            source.Backup(Path.Combine(old, "Backups", "Caja-sample.db"));
        }
        File.WriteAllBytes(Path.Combine(old, "model.bin"), [8, 13, 21]);
        Check(ProfileFolder.FindNestedProfiles(documents, destination).SequenceEqual([old]),
            "Unrelated or destination directories were treated as legacy profiles");
        Check(ProfileFolder.Migrate(destination, documents, local, "", portable), "Legacy profile did not migrate");
        using var migrated = new Workspace(Path.Combine(destination, "caja.db"), clock);
        Check(migrated.Get<TodoItem>("tasks", "a") == tasks[0] &&
            File.ReadAllBytes(Path.Combine(destination, "model.bin")).SequenceEqual(new byte[] { 8, 13, 21 }) &&
            File.Exists(Path.Combine(destination, "Backups", "Caja-sample.db")) &&
            File.Exists(Path.Combine(old, "caja.db")), "Migration did not preserve data and the legacy profile");
        migrated.Put("tasks", "a", tasks[0] with { Title = "已修改" });
        Check(ProfileFolder.Migrate(destination, documents, local, "", portable) &&
            migrated.Get<TodoItem>("tasks", "a")?.Title == "已修改", "A repeat migration overwrote an existing profile");

        var duplicate = Path.Combine(documents, "second-copy", "Caja");
        using (var copy = new Workspace(Path.Combine(duplicate, "caja.db"), clock)) { }
        Check(ProfileFolder.FindNestedProfiles(documents, destination).Length == 2, "Migration did not detect competing profiles");
    });

    Test("atomic-write-rollback", (path, clock) =>
    {
        using var db = new Workspace(path, clock);
        int notifications = 0;
        db.Committed += _ => notifications++;
        Throws<ArgumentException>(() => db.Write(
            Workspace.Edit.Save("tasks", "a", tasks[0]),
            Workspace.Edit.Save("tasks", "", tasks[1])));
        Check(db.Since(0).Count == 0 && notifications == 0 && db.List<TodoItem>("tasks").Count == 0,
              "Transaction rollback left partial state");
    });

    Test("expiry", (path, clock) =>
    {
        using var db = new Workspace(path, clock);
        db.Put("transfer", "tmp", "收件箱", clock.GetUtcNow().AddSeconds(15));
        Check(db.Get<string>("transfer", "tmp") == "收件箱", "Message missing before expiry");
        clock.Advance(15);
        Check(db.Get<string>("transfer", "tmp") is null && db.List<string>("transfer").Count == 0,
              "Expired item is still readable");
        Check(db.Sweep() == 1 && db.Sweep() == 0 && db.Since(0).Last().Deleted,
              "Expiry removal is not idempotent");
    });

    Test("category-lifecycle-and-backup", (path, clock) =>
    {
        using var db = new Workspace(path, clock);
        var groups = new TaskCategories(db);
        var diary = new DailyHistory(db, clock);
        db.Put("tasks", tasks[0].Id, tasks[0] with { Category = "旧分类" });
        groups.Change(null, "待安排");
        Check(groups.Names(db.List<TodoItem>("tasks")).ToHashSet().SetEquals(["旧分类", "待安排"]),
            "Missing legacy or empty category");
        Throws<ArgumentException>(() => groups.Change(null, "  待安排  "));
        Throws<ArgumentException>(() => groups.Change(null, "全部分类"));
        diary.SaveDetails(tasks[1] with { Category = "Work" }, "Work");
        Check(groups.Resolve("work", db.List<TodoItem>("tasks")) == "Work", "Case variant created a second category");
        diary.Toggle(tasks[0].Id);
        groups.Change("旧分类", "已改名");
        var done = db.Get<TodoItem>("tasks", tasks[0].Id)!;
        Check(done.Done && done.Category == "已改名" && diary.Done(DateOnly.FromDateTime(clock.GetLocalNow().DateTime)).Count == 1,
            "Renaming a category changed completion or failed to migrate the task");
        var backup = path + ".categories-backup";
        db.Backup(backup);
        groups.Change("已改名", null);
        Check(db.Get<TodoItem>("tasks", tasks[0].Id) == done with { Category = "" },
            "Deleting a category lost task data");
        groups.Change("待安排", null);
        db.Restore(backup);
        Check(db.Get<TodoItem>("tasks", tasks[0].Id) == done &&
              groups.Names(db.List<TodoItem>("tasks")).Contains("待安排"),
            "Backup did not preserve category assignment or an empty category");
    });

    Test("backup-reopen", (path, clock) =>
    {
        using var db = new Workspace(path, clock);
        db.Put("tasks", "a", tasks[0]);
        db.Put("reports", "week", "手写周报");
        db.Put("transfer", "tmp", "不写入备份");
        db.Put("session", "active", "计时中");
        db.Put("cache", "ttl", "临时内容", clock.GetUtcNow().AddHours(1));
        var copy = path + ".backup";
        db.Backup(copy);
        Throws<IOException>(() => db.Backup(copy));
        db.Delete("tasks", "a");
        using var snapshot = new Workspace(copy, clock);
        Check(snapshot.Get<TodoItem>("tasks", "a") == tasks[0] &&
              snapshot.Get<string>("reports", "week") == "手写周报", "Backup lost persistent data");
        Check(snapshot.Get<string>("transfer", "tmp") is null &&
              snapshot.Get<string>("session", "active") is null &&
              snapshot.Get<string>("cache", "ttl") is null, "Transient items leaked to backup");
        Check(db.Get<string>("transfer", "tmp") is not null, "Backup changed live workspace");
    });

    Test("calendar-layout-and-reschedule", (path, clock) =>
    {
        var overnight = tasks[0] with { DueDate = date, Slot = TimeSlot.Parse("23:45", "00:30") };
        Check(overnight.Slot == new TimeSlot(1425, 1470), "Midnight duration lost");
        Check(Agenda.Layout([overnight], date).Single() is { Start: 1425, End: 1440 }, "First day");
        Check(Agenda.Layout([overnight], date.AddDays(1)).Single() is { Start: 0, End: 30 }, "Next day");
        var moved = Agenda.Move(overnight, date, 540);
        var next = Agenda.Move(tasks[1], date, 570);
        var blocks = Agenda.Layout([moved, next, Agenda.Move(tasks[1], date, 600)], date);
        Check(moved.Slot == new TimeSlot(540, 585) && moved.Id == overnight.Id, "Move must preserve duration and identity");
        Check(blocks[0].Lanes == 2 && blocks[1].Lane == 1 && blocks[2].Lanes == 1, "Overlaps");
        Check(Agenda.Move(moved, date, null).Slot == null && TimeSlot.Parse("08:30", "08:30") == null, "All-day or invalid time");
        Check(!Agenda.Valid(tasks[0] with { Slot = next.Slot }), "Accepted a time without a date");
        using var db = new Workspace(path, clock);
        db.Put("tasks", moved.Id, moved);
        db.Backup(path + ".copy");
        db.Delete("tasks", moved.Id);
        db.Restore(path + ".copy");
        Check(db.Get<TodoItem>("tasks", moved.Id) == moved, "Restored task lost time");
    });

    Test("countdown-boundaries-and-restore", (path, clock) =>
    {
        using var db = new Workspace(path, clock);
        var item = new Countdown("a", "假期", origin, origin.AddDays(1));
        Check(item.Valid && item.Remaining(origin).TotalSeconds == 86400, "Wrong initial duration");
        Check(item.Elapsed(origin.AddHours(12)) == .5 && item.Elapsed(origin.AddDays(-1)) == 0, "Progress incorrect");
        Check(item.Remaining(item.Target.AddMilliseconds(-1)).Seconds == 1, "Early expiration");
        Check(item.Remaining(item.Target.AddHours(2)) == TimeSpan.Zero && item.Elapsed(item.Target) == 1, "Expired timer");
        db.Put(Countdown.Bucket, item.Id, item);
        db.Backup(path + ".copy");
        db.Delete(Countdown.Bucket, item.Id);
        Check(db.Inspect(path + ".copy").Countdowns == 1, "Countdown missing in preview");
        db.Restore(path + ".copy");
        Check(db.Get<Countdown>(Countdown.Bucket, item.Id) == item, "Countdown lost on restore");
        db.Put(Countdown.Bucket, item.Id, item with { Target = origin });
        db.Backup(path + ".invalid");
        Throws<InvalidDataException>(() => db.Restore(path + ".invalid"));
    });

    Test("restore-replaces-documents-only", (path, clock) =>
    {
        using var db = new Workspace(path, clock);
        var work = new WorkLog(origin, 180, "a");
        db.Put("tasks", "a", tasks[0]);
        db.Put("plans", plan.Key, plan);
        db.Put("work", "log", work);
        db.Put("favorites", "one", new FavoriteEntry("one", "收藏", "保留收藏", "", "", origin, origin));
        db.Put("reports", "one", new ReportEntry("one", "day", date, date, 1, "保留报告", true, origin, "UTC", "手写", []));
        db.Put("settings", "layout", "old");
        var copy = path + ".backup";
        db.Backup(copy);
        db.Delete("tasks", "a");
        db.Put("tasks", "b", tasks[1]);
        db.Delete("plans", plan.Key);
        db.Delete("work", "log");
        db.Delete("favorites", "one");
        db.Delete("reports", "one");
        db.Put("settings", "layout", "new");
        db.Put("transfer", "live", "正在传输");
        db.Put("session", "active", "计时中");
        long cursor = db.Since(0).Last().Revision;
        List<Change> events = [];
        db.Committed += events.Add;
        db.Restore(copy);
        Check(db.List<TodoItem>("tasks").Single() == tasks[0] &&
              db.Get<Plan>("plans", plan.Key)!.Tasks.SequenceEqual(plan.Tasks) &&
              db.Get<WorkLog>("work", "log") == work &&
              db.Get<FavoriteEntry>("favorites", "one")!.Body == "保留收藏" &&
              db.Get<ReportEntry>("reports", "one")!.Body == "保留报告",
              "Restore failed to replace the five document collections");
        Check(db.Get<string>("settings", "layout") == "new" &&
              db.Get<string>("transfer", "live") == "正在传输" &&
              db.Get<string>("session", "active") == "计时中", "Restore changed local state");
        Check(events.SequenceEqual(db.Since(cursor)) &&
              events.Any(c => c is { Collection: "tasks", Id: "b", Deleted: true }),
              "Restore lost revision history or deletion notifications");
    });

    Test("restore-invalid-document", (path, clock) =>
    {
        using var db = new Workspace(path, clock);
        db.Put("tasks", "a", tasks[0]);
        var copy = path + ".backup";
        using (var invalid = new Workspace(copy, clock))
        {
            invalid.Put("tasks", "b", tasks[1]);
            invalid.Put("reports", "invalid", "not an object");
        }
        Throws<InvalidDataException>(() => db.Restore(copy));
        Check(db.List<TodoItem>("tasks").Single() == tasks[0] && db.Since(0).Count == 1,
              "Failed restore changed the workspace");
    });

    Test("daily-completion-and-undo", (path, clock) =>
    {
        using var db = new Workspace(path, clock);
        var daily = new DailyHistory(db, clock);
        var note = new DailyReportNote(date, "手写内容", true, origin);
        db.Put(DailyReportNote.Bucket, note.Id, note);
        daily.SaveDetails(tasks[0]);
        db.Committed += change =>
        {
            if (change.Collection == DailyRecord.Bucket && change.Id.EndsWith("/a"))
                Check(db.Get<TodoItem>("tasks", "a")!.Done == !change.Deleted, "Partial completion commit");
        };
        daily.Toggle("a");
        // Simulate an edit dialog opened before the widget completed the task.
        daily.SaveDetails(tasks[0] with { Title = "修改标题" });
        Check(daily.Done(date).SequenceEqual(["阅读"]) && db.Get<TodoItem>("tasks", "a")!.Done,
              "An edit changed the completed task snapshot or cleared completion");
        daily.Toggle("a");
        Check(daily.Done(date).Count == 0 && daily.Dates.Count == 0, "Same-day undo left a record");
        clock.Advance(1);
        daily.Toggle("a");
        daily.SaveDetails(tasks[1] with { Title = "修改标题" });
        daily.Toggle("b");
        Check(daily.Done(date).SequenceEqual(["修改标题", "修改标题"]) && daily.Dates.SequenceEqual([date]),
              "Different tasks with the same title were merged or a completion duplicated");
        Check(db.Get<DailyReportNote>(DailyReportNote.Bucket, note.Id) == note &&
              db.List<ReportEntry>("reports").Count == 0, "Completion changed handwritten text or created a report version");
    });

    Test("daily-reopen-next-day", (path, clock) =>
    {
        var next = date.AddDays(1);
        using (var db = new Workspace(path, clock))
        {
            var daily = new DailyHistory(db, clock);
            daily.SaveDetails(tasks[0]);
            daily.Toggle("a");
            clock.Advance(24 * 3600);
            daily.Toggle("a");
            Check(daily.Done(date).Single() == "阅读" && daily.Done(next).Count == 0,
                  "Reopening a task erased yesterday's completion");
            daily.SaveDetails(tasks[0] with { Title = "继续阅读" });
            daily.Toggle("a");
            db.Delete("tasks", "a");
        }
        using var reopened = new Workspace(path, clock);
        var after = new DailyHistory(reopened, clock);
        Check(after.Dates.SequenceEqual([next, date]) && after.Done(date).Single() == "阅读" &&
              after.Done(next).Single() == "继续阅读", "Delete or restart lost historical task titles");
    });

    Test("daily-legacy-and-old-backup", (path, clock) =>
    {
        var at = new DateTimeOffset(2026, 12, 17, 0, 15, 0, TimeSpan.FromHours(14));
        var backup = path + ".legacy";
        long cursor;
        using (var db = new Workspace(path, clock))
        {
            db.Put("tasks", "a", tasks[0] with { Done = true, Completed = at });
            db.Put("tasks", "b", tasks[1] with { Done = true });
            db.Backup(backup);
            var daily = new DailyHistory(db, clock);
            Check(daily.Dates.SequenceEqual([date]) && daily.Done(date).SequenceEqual(["阅读"]),
                  "Migration moved a date across time zones or invented a completion time");
            daily.SaveDetails(tasks[0] with { Title = "新标题" });
            cursor = db.Since(0).Last().Revision;
        }
        using var reopened = new Workspace(path, clock);
        var history = new DailyHistory(reopened, clock);
        Check(reopened.Since(cursor).Count == 0 && history.Done(date).Single() == "阅读",
              "Repeated migration rewrote a snapshot");
        Check(reopened.Inspect(backup).DailyCompletions == 1, "Legacy preview did not include recoverable rows");
        reopened.Restore(backup);
        Check(history.Done(date).Single() == "阅读" && reopened.List<DailyRecord>(DailyRecord.Bucket).Count == 1,
              "Legacy restore did not regenerate a single completion");
    });

    Test("daily-snapshot-restore", (path, clock) =>
    {
        using var db = new Workspace(path, clock);
        var daily = new DailyHistory(db, clock);
        var note = new DailyReportNote(date, "回顾", true, origin);
        db.Put(DailyReportNote.Bucket, note.Id, note);
        daily.SaveDetails(tasks[0]);
        daily.Toggle("a");
        db.Delete("tasks", "a");
        var copy = path + ".backup";
        db.Backup(copy);
        Check(db.Inspect(copy) is { Tasks: 0, DailyCompletions: 1, DailyNotes: 1 }, "Daily preview is wrong");
        db.Put(DailyReportNote.Bucket, note.Id, note with { Body = "随后修改" });
        daily.SaveDetails(tasks[1]);
        daily.Toggle("b");
        Check(daily.Done(date).Count == 2, "New entry invisible before restore");
        db.Restore(copy);
        Check(daily.Done(date).SequenceEqual(["阅读"]) && db.Get<DailyReportNote>(DailyReportNote.Bucket, note.Id) == note,
              "Restore did not replace cached completions and independent notes");
        var invalid = path + ".invalid";
        using (var broken = new Workspace(invalid, clock))
            broken.Put(DailyRecord.Bucket, "wrong-date", new DailyRecord("a", "错位", origin));
        Throws<InvalidDataException>(() => db.Restore(invalid));
        Check(daily.Done(date).Single() == "阅读", "Damaged daily backup changed the workspace");
    });

    Test("daily-report-body-retention", (path, clock) =>
    {
        const string body = "完成 1 项待办  ·  实际专注 15 分钟\n•  阅读\n\n手写心得";
        var report = new ReportEntry("one", "day", date, date, 1, body, true, origin, "UTC", "手写", []);
        var restored = DailyReportNote.FromReport(report, ["阅读"], 15);
        Check(restored.Body == "手写心得" && restored.Compose(["阅读"], 15) == body,
              "Old activity was included twice");
        var incomplete = DailyReportNote.FromReport(report, [], 0);
        Check(incomplete.Body == body && incomplete.Compose(["其他内容"], 15) == body,
              "A legacy report lost an activity that is no longer recoverable");
        Check((restored with { IncludeActivity = false }).Compose(["阅读"], 15) == "手写心得",
              "Hiding the generated summary altered the handwritten note");
    });

    Test("daily-weekly-monthly-sources", (path, clock) =>
    {
        var week = ReportPeriod.At("week", date);
        var days = week.ExpectedSources().ToArray();
        Check(days.Length == 7 && days[0].Start.DayOfWeek == DayOfWeek.Monday && days[^1].Start == week.End,
              "Expected a Monday-to-Sunday week");
        var day = days.Single(p => p.Start == date);
        var live = new DailyReportNote(date, "", true, origin).Compose(["阅读"], 0);
        var source = day.Options([], live).Single();
        Check(source is { Kind: "day", Version: 0 } && source.Body == live, "Unarchived activity was not selectable");
        var duplicate = new ReportEntry("one", "day", date, date, 1, live, true, origin, "UTC", "手写", []);
        Check(day.Options([duplicate], live).Single().Id == "one", "Identical daily sources were repeated");
        var weekly = new ReportEntry("two", "week", week.Start, week.End, 1, "周报", true, origin, "UTC", "AI", [source]);
        var period = ReportPeriod.At("month", date).ExpectedSources().Single(p => p == week);
        var options = period.Options([weekly, weekly with { Archived = false, Version = 2 }]);
        Check(options.Single().Body == "周报" && options.Single().Version == 1,
              "Archived AI weekly report missing, or a draft leaked into the source picker");
    });

    if (OperatingSystem.IsWindows())
    {
        Test("model-dpapi", CheckModelProfile);
        Test("model-loopback", (path, _) => CheckModelRequest(path, false).GetAwaiter().GetResult());
        Test("model-rejects-redirect", (path, _) => CheckModelRequest(path, true).GetAwaiter().GetResult());
    }

    Test("continuous-schedule", (path, clock) =>
    {
        var input = Plan.Default(date) with
        {
            Start = "11:30", Blocks = [["12:00", "13:00"]], Tasks = [new("a", 60), new("b", 40)]
        };
        var schedule = Planner.Compute(input);
        Check(schedule is { Start: 690, End: 870, Focus: 110, Rest: 10, Skip: 60, Gap: 0 } &&
              schedule.Minutes.SequenceEqual([66, 44]), "Lunch or weighted allocation incorrect");
        var phases = schedule.Phases(input).ToArray();
        Check(phases.Sum(p => p.Seconds) == 180 * 60 &&
              phases.Where(p => p.Id == "a").Sum(p => p.Seconds) == 66 * 60 &&
              phases.Where(p => p.Id == "b").Sum(p => p.Seconds) == 44 * 60,
              "Task boundaries changed total work");
        var free = plan with { Tasks = [], Rest = 0 };
        Check(Planner.Compute(free).Phases(free).Single() == new Phase("work", "", 660),
              "Free focus should not require a task");
    });

    Test("day-and-validation", (path, clock) =>
    {
        var input = Plan.Default(date) with { Day = true };
        Check(Planner.Compute(input) is { Start: 540, End: 1020, Focus: 315, Rest: 45, Gap: 120, Skip: 0 },
              "Day periods not applied");
        Throws<ArgumentException>(() => Planner.Compute(input with
            { Periods = [["9:00", "11:00"], ["10:30", "11:30"]] }));
        Throws<ArgumentException>(() => Planner.Compute(plan with { Total = 1 }));
        Throws<ArgumentException>(() => Planner.Compute(plan with { Blocks = [["0:00", "24:00"]] }));
        Throws<ArgumentException>(() => Planner.Compute(plan with { Every = 0 }));
    });

    Test("fixed-minutes", (path, clock) =>
    {
        var input = plan with { Tasks = [new("a", 3), new("b", 4), new("c", 3)] };
        var assigned = Planner.Assign(input, 1, 6);
        Check(Planner.Compute(assigned).Minutes.SequenceEqual([2, 6, 2]), "Minute redistribution mismatch");
        Check(input.Tasks[1].Weight == 4, "Old plan mutated");
        Throws<ArgumentException>(() => Planner.Assign(input, 1, 9));
    });

    Test("focus-colors-persist-with-plan", (path, clock) =>
    {
        var colored = plan with
        {
            RestColor = "mint", FreeFocusColor = "#10324B",
            Tasks = [plan.Tasks[0] with { Color = "#FFEEDD" }, plan.Tasks[1] with { Color = "#A56EF0" }]
        };
        Check(Planner.Compute(colored).Phases(colored).SequenceEqual(Planner.Compute(plan).Phases(plan)),
            "Color settings changed the schedule");
        var updated = Planner.Assign(colored, 1, 6);
        using (var db = new Workspace(path, clock))
        {
            db.Put("plans", plan.Key, updated);
            var legacy = new
            {
                Date = date.AddDays(1), plan.Start, plan.Total, plan.Every, plan.Rest, plan.Day, plan.Blocks, plan.Periods,
                Tasks = plan.Tasks.Select(t => new { t.Id, t.Weight }).ToArray()
            };
            db.Put("plans", Plan.Default(legacy.Date).Key, legacy);
        }
        using var reopened = new Workspace(path, clock);
        var saved = reopened.Get<Plan>("plans", plan.Key);
        var previous = reopened.Get<Plan>("plans", Plan.Default(date.AddDays(1)).Key);
        Check(saved is { RestColor: "mint", FreeFocusColor: "#10324B" } && saved.Tasks.SequenceEqual(new[]
        {
            new Allocation("a", 4) { Color = "#FFEEDD" }, new Allocation("b", 6) { Color = "#A56EF0" }
        }), "Plan colors or durations were lost on reopen");
        Check(previous is { RestColor: null, FreeFocusColor: null } && previous.Tasks.SequenceEqual(plan.Tasks),
            "Existing plans do not load with automatic colors");
    });

    Test("pause-and-restart", (path, clock) =>
    {
        var schedule = Planner.Compute(plan);
        using (var db = new Workspace(path, clock))
        {
            var timer = new FocusTimer(db, clock);
            Check(timer.Read(plan, schedule, tasks) is { Remaining: 300, Started: false, Title: "阅读" },
                  "Expected remaining phase time before starting");
            timer.Play(plan, schedule);
            clock.Advance(90);
            Throws<InvalidOperationException>(() => timer.Reassign([new("b", 1)]));
            Check(timer.Seconds(date, db.List<WorkLog>("work")) == 90, "Live work missing");
            timer.Play(plan, schedule);
            Check(timer.Read(plan, schedule, tasks) is { Remaining: 210, Running: false, Started: true },
                  "Pause failed");
        }
        clock.Advance(600);
        using var reopened = new Workspace(path, clock);
        var resumed = new FocusTimer(reopened, clock);
        Check(resumed.Read(plan, schedule, tasks).Remaining == 210, "Pause was charged as work");
        resumed.Play(plan, schedule);
        clock.Advance(30);
        resumed.Stop();
        Check(resumed.Active is null && resumed.Seconds(date, reopened.List<WorkLog>("work")) == 120,
              "Work history doubled or was lost");
    });

    Test("reassign-remaining", (path, clock) =>
    {
        using var db = new Workspace(path, clock);
        var schedule = Planner.Compute(plan);
        var timer = new FocusTimer(db, clock);
        timer.Play(plan, schedule);
        clock.Advance(90);
        timer.Play(plan, schedule);
        timer.Reassign([new("b", 2), new("a", 1)]);
        var queue = timer.Active!.Queue;
        Check(queue.SequenceEqual([new Phase("work", "b", 210), new Phase("break", "", 60),
                                   new Phase("work", "b", 130), new Phase("work", "a", 170)]),
              "Reassignment changed rest or used time");
        Check(db.List<WorkLog>("work").Single() is { Seconds: 90, TaskId: "a" },
              "Reassignment changed the credited owner");
    });

    Test("phase-transition", (path, clock) =>
    {
        using var db = new Workspace(path, clock);
        var schedule = Planner.Compute(plan);
        var timer = new FocusTimer(db, clock);
        List<string> reminders = [];
        timer.Reminder += reminders.Add;
        timer.Play(plan, schedule);
        clock.Advance(3600);
        timer.Tick();
        timer.Tick();
        Check(reminders.Count == 1 && timer.Read(plan, schedule, tasks) is
              { Running: false, Phase: "短休", Remaining: 60 }, "Break or reminder incorrect after sleep");
        timer.Play(plan, schedule);
        clock.Advance(17);
        timer.Skip();
        Check(timer.Read(plan, schedule, tasks) is { Title: "摘录", Remaining: 300 }, "Skip failed");
        timer.Play(plan, schedule);
        clock.Advance(300);
        timer.Tick();
        Check(timer.Active is null && reminders.Count == 2, "Final completion missing");
        Check(timer.Seconds(date, db.List<WorkLog>("work")) == 600, "Sleep or break counted as work");
    });

    Test("history-local-midnight", (path, clock) =>
    {
        using var db = new Workspace(path, clock);
        var timer = new FocusTimer(db, clock);
        var midnight = new DateTimeOffset(date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Local));
        WorkLog[] history = [new(midnight.AddSeconds(-40), 100, "a"), new(origin, 120, "b")];
        Check(timer.Seconds(date.AddDays(-1), history) == 40 && timer.Seconds(date, history) == 180 &&
              timer.Seconds(date.AddDays(1), history) == 0, "Midnight overlap is incorrect");
    });
}
finally
{
    // Remove this invocation's unique test directory and its fixture profiles.
    root.Delete(recursive: true);
}

Console.WriteLine($"{passed} passed, {failed} failed.");
return failed == 0 ? 0 : 1;

sealed class TestClock(DateTimeOffset start) : TimeProvider
{
    private DateTimeOffset current = start.ToUniversalTime();
    public override DateTimeOffset GetUtcNow() => current;
    public void Advance(int seconds) => current = current.AddSeconds(seconds);
}
