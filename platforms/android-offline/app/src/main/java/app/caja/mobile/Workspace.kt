package app.caja.mobile

import android.content.Context
import android.util.AtomicFile
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.setValue
import org.json.JSONArray
import org.json.JSONObject
import java.io.File
import java.io.FileNotFoundException
import java.time.LocalDate
import java.util.UUID

internal const val MaxTasks = 5000
internal const val MaxCategories = 300
internal val CategoryColors = listOf("blue", "orange", "green", "red", "purple", "pink", "teal", "graphite")
internal val DefaultDock = listOf("home", "tasks", "reports")
internal val DockChoices = listOf("home", "tasks", "reports", "focus", "favorites", "transfer", "categories", "calendar", "countdowns")

internal data class Task(
    val id: String, val title: String, val notes: String, val categoryId: String?,
    val done: Boolean, val doneAt: Long?, val dueDate: String?, val important: Boolean,
    val order: Long, val createdAt: Long, val updatedAt: Long, val deletedAt: Long? = null, val slot: TimeSlot? = null,
)

internal data class Category(
    val id: String, val name: String, val parentId: String?, val color: String,
    val order: Long, val createdAt: Long, val updatedAt: Long, val deletedAt: Long? = null,
)

internal data class Workspace(
    val tasks: List<Task> = emptyList(),
    val categories: List<Category> = emptyList(),
    val defaultCategoryId: String? = null,
    val settingsUpdatedAt: Long = 0,
) {
    val activeTasks by lazy { tasks.filter { it.deletedAt == null } }
    val activeCategories by lazy { categories.filter { it.deletedAt == null }.sortedBy { it.order } }
    private val categoriesById by lazy { activeCategories.associateBy { it.id } }

    fun parents(id: String?): List<Category> {
        val path = mutableListOf<Category>()
        val visited = hashSetOf<String>()
        var alias = id
        while (alias != null && visited.add(alias)) {
            val node = categoriesById[alias] ?: break
            path.add(node)
            alias = node.parentId
        }
        return path.asReversed()
    }

    fun validLinks(): Workspace {
        val live = activeCategories.map { it.id }.toSet()
        return copy(
            categories = categories.map { item ->
                if (item.deletedAt != null || item.parentId == null) item
                else if (item.parentId !in live || parents(item.parentId).any { it.id == item.id }) item.copy(parentId = null)
                else item
            },
            tasks = tasks.map { if (it.categoryId != null && it.categoryId !in live) it.copy(categoryId = null) else it },
            defaultCategoryId = defaultCategoryId?.takeIf { it in live },
        )
    }

    fun settingsJson() = JSONObject().put("defaultCategoryId", defaultCategoryId ?: JSONObject.NULL).put("updatedAt", settingsUpdatedAt)

    fun toJson() = JSONObject()
        .put("schemaVersion", 1)
        .put("settings", settingsJson())
        .put("categories", JSONArray(categories.sortedBy { it.id }.map { it.toJson() }))
        .put("todos", JSONArray(tasks.sortedBy { it.id }.map { it.toJson() }))

    companion object {
        fun parse(value: JSONObject): Workspace {
            require(value.optInt("schemaVersion", -1) == 1) { "待办数据格式不兼容" }
            val settings = value.optJSONObject("settings") ?: JSONObject()
            val categories = value.getJSONArray("categories").items(MaxCategories).map(::readCategory)
            val tasks = value.getJSONArray("todos").items(MaxTasks).map(::readTask)
            require(categories.map { it.id }.toSet().size == categories.size && tasks.map { it.id }.toSet().size == tasks.size) {
                "资料中有重复的记录标识"
            }
            return Workspace(tasks, categories, settings.nullText("defaultCategoryId", 80),
                settings.optLong("updatedAt", 0).coerceAtLeast(0)).validLinks()
        }
    }
}

private fun Task.toJson() = JSONObject()
    .put("id", id).put("title", title).put("notes", notes).put("categoryId", categoryId ?: JSONObject.NULL)
    .put("done", done).put("doneAt", doneAt ?: JSONObject.NULL).put("dueDate", dueDate ?: JSONObject.NULL)
    .put("important", important).put("order", order).put("createdAt", createdAt).put("updatedAt", updatedAt)
    .put("deletedAt", deletedAt ?: JSONObject.NULL)

private fun Category.toJson() = JSONObject()
    .put("id", id).put("name", name).put("parentId", parentId ?: JSONObject.NULL)
    .put("color", color).put("order", order).put("createdAt", createdAt).put("updatedAt", updatedAt)
    .put("deletedAt", deletedAt ?: JSONObject.NULL)

private fun JSONObject.nullText(key: String, limit: Int): String? {
    val value = opt(key)
    if (value == null || value == JSONObject.NULL) return null
    require(value is String && value.length <= limit && '\u0000' !in value) { "字段格式无效" }
    return value
}

private fun JSONObject.requiredText(key: String, limit: Int) =
    requireNotNull(nullText(key, limit)?.takeIf { it.isNotBlank() }) { "缺少必要字段" }

private fun JSONObject.nullStamp(key: String): Long? {
    val value = opt(key)
    if (value == null || value == JSONObject.NULL) return null
    require(value is Number && value.toDouble() in 1.0..9_007_199_254_740_991.0) { "时间字段无效" }
    return value.toLong()
}

private fun readTask(o: JSONObject): Task {
    val created = requireNotNull(o.nullStamp("createdAt"))
    val changed = requireNotNull(o.nullStamp("updatedAt"))
    val done = o.getBoolean("done")
    val due = o.nullText("dueDate", 10)
    if (due != null) LocalDate.parse(due)
    return Task(o.requiredText("id", 80), o.requiredText("title", 200), o.nullText("notes", 4000).orEmpty(),
        o.nullText("categoryId", 80), done, if (done) o.nullStamp("doneAt") ?: changed else null, due,
        o.optBoolean("important"), o.optLong("order"), created, maxOf(changed, created), o.nullStamp("deletedAt"))
}

private fun readCategory(o: JSONObject): Category {
    val created = requireNotNull(o.nullStamp("createdAt"))
    val changed = requireNotNull(o.nullStamp("updatedAt"))
    return Category(o.requiredText("id", 80), o.requiredText("name", 40), o.nullText("parentId", 80),
        o.optString("color").takeIf { it in CategoryColors } ?: "blue", o.optLong("order"), created,
        maxOf(changed, created), o.nullStamp("deletedAt"))
}

private fun JSONArray.items(limit: Int): List<JSONObject> {
    require(length() <= limit) { "记录数量超过上限" }
    return List(length(), ::getJSONObject)
}

internal data class Note(val id: String, val text: String, val expiresAt: Long? = null)
internal data class FocusTimer(val deadline: Long?, val remaining: Int, val planned: Int)
internal data class Snapshot(
    val workspace: Workspace = Workspace(), val reports: Map<String, String> = emptyMap(),
    val favorites: List<Note> = emptyList(), val transfer: List<Note> = emptyList(),
    val focusMinutes: Int = 30, val focusLog: Map<String, Int> = emptyMap(), val timer: FocusTimer? = null,
    val countdowns: List<Countdown> = emptyList(),
    val dark: Boolean = false, val style: String = "liquid", val dock: List<String> = DefaultDock,
)

internal fun Snapshot.toJson() = JSONObject()
    .put("version", 1).put("workspace", workspace.toJson())
    .put("reports", JSONObject(reports)).put("favorites", noteList(favorites)).put("transfer", noteList(transfer))
    .put("focusMinutes", focusMinutes).put("focusLog", JSONObject(focusLog))
    .put("timer", timer?.let { JSONObject().put("deadline", it.deadline ?: JSONObject.NULL).put("remaining", it.remaining).put("planned", it.planned) } ?: JSONObject.NULL)
    .put("slots", JSONObject().also { slots ->
        workspace.activeTasks.forEach { task -> task.slot?.let {
            slots.put(task.id, JSONObject().put("start", it.start).put("end", it.end))
        } }
    })
    .put("countdowns", JSONArray(countdowns.map {
        JSONObject().put("id", it.id).put("title", it.title).put("created", it.created).put("target", it.target)
    }))
    .put("dark", dark).put("style", style).put("dock", JSONArray(dock))

private fun noteList(list: List<Note>) = JSONArray(list.map {
    JSONObject().put("id", it.id).put("text", it.text).put("expiresAt", it.expiresAt ?: JSONObject.NULL)
})

internal fun readSnapshot(o: JSONObject): Snapshot {
    require(o.getInt("version") == 1) { "此资料版本需要新版 Caja" }
    val dock = o.optJSONArray("dock")?.let { list -> List(list.length(), list::getString) }
    val reports = o.getJSONObject("reports")
    val logs = o.getJSONObject("focusLog")
    val timer = o.optJSONObject("timer")?.let { FocusTimer(it.nullStamp("deadline"), it.getInt("remaining"), it.getInt("planned")) }
    fun notes(key: String) = o.getJSONArray(key).items(500).map { Note(it.getString("id"), it.getString("text"), it.nullStamp("expiresAt")) }
    val workspace = Workspace.parse(o.getJSONObject("workspace"))
    val slots = o.optJSONObject("slots")
    val tasks = workspace.tasks.map { task ->
        val slot = slots?.optJSONObject(task.id)
        if (slot == null || task.dueDate == null) task
        else task.copy(slot = TimeSlot(slot.getInt("start"), slot.getInt("end")))
    }
    return Snapshot(
        workspace.copy(tasks = tasks), reports.keys().asSequence().associateWith(reports::getString),
        notes("favorites"), notes("transfer"), o.optInt("focusMinutes", 30).coerceIn(5, 180),
        logs.keys().asSequence().associateWith(logs::getInt), timer,
        o.optJSONArray("countdowns")?.items(MaxCountdowns)?.map {
            Countdown(it.requiredText("id", 80), it.requiredText("title", 80),
                requireNotNull(it.nullStamp("created")), requireNotNull(it.nullStamp("target")))
        }.orEmpty(), o.optBoolean("dark"),
        if (o.optString("style") == "coui") "coui" else "liquid",
        dock?.takeIf { it.size == 3 && it.toSet().size == 3 && it.all(DockChoices::contains) } ?: DefaultDock,
    )
}

internal class LocalStore(context: Context) {
    private val file = AtomicFile(File(context.filesDir, "workspace.json"))
    val openResult = runCatching {
        val saved = try { file.readFully() } catch (error: FileNotFoundException) {
            if (file.baseFile.exists()) throw error
            null
        }
        saved?.let { readSnapshot(JSONObject(it.toString(Charsets.UTF_8))) } ?: Snapshot()
    }
    var value by mutableStateOf(openResult.getOrElse { Snapshot() })
        private set

    fun update(change: (Snapshot) -> Snapshot) {
        check(openResult.isSuccess) { "资料读取失败，已保留原文件" }
        val next = change(value)
        if (next == value) return
        val bytes = next.toJson().toString().toByteArray(Charsets.UTF_8)
        val output = file.startWrite()
        try {
            output.write(bytes)
            file.finishWrite(output)
        } catch (error: Exception) {
            file.failWrite(output)
            throw error
        }
        value = next
    }
}

internal fun freshId(prefix: String) = "${prefix}_${UUID.randomUUID()}"
internal fun nextTimestamp(old: Long = 0) = maxOf(System.currentTimeMillis(), old + 1)
internal fun today() = LocalDate.now().toString()
