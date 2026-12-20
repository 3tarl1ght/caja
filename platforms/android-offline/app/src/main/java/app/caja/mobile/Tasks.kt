package app.caja.mobile

import androidx.compose.foundation.background
import androidx.compose.foundation.interaction.MutableInteractionSource
import androidx.compose.foundation.selection.toggleable
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.FlowRow
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.size
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.remember
import androidx.compose.ui.semantics.Role
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextDecoration
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import java.time.LocalDate

internal data class TaskDraft(val original: Task?, val title: String, val notes: String, val category: String?, val day: String?, val important: Boolean, val slot: TimeSlot? = null)
internal data class CategoryDraft(val original: Category?, val name: String, val parent: String?, val color: String)

internal fun Snapshot.saveTask(draft: TaskDraft): Snapshot {
    val title = draft.title.trim()
    require(title.isNotEmpty()) { "请输入待办内容" }
    val old = draft.original?.let { previous ->
        workspace.activeTasks.firstOrNull { it.id == previous.id } ?: error("待办已不存在")
    }
    require(old != null || workspace.tasks.size < MaxTasks) { "待办数量已达上限" }
    require(draft.slot == null || draft.day != null) { "请选择日期" }
    val now = nextTimestamp(old?.updatedAt ?: 0)
    val category = draft.category?.takeIf { key -> workspace.activeCategories.any { it.id == key } }
    val item = Task(old?.id ?: freshId("todo"), title.take(200), draft.notes.trim().take(4000), category,
        old?.done ?: false, old?.doneAt, draft.day, draft.important,
        old?.order ?: now, old?.createdAt ?: now, now, slot = draft.slot)
    return copy(workspace = workspace.copy(tasks = workspace.tasks.filterNot { it.id == item.id } + item))
}

internal fun Snapshot.toggleTask(task: Task): Snapshot {
    val latest = workspace.activeTasks.firstOrNull { it.id == task.id } ?: return this
    val now = nextTimestamp(latest.updatedAt)
    val done = !latest.done
    return copy(workspace = workspace.copy(tasks = workspace.tasks.map {
        if (it.id == task.id) it.copy(done = done, doneAt = if (done) now else null, updatedAt = now) else it
    }))
}

internal fun Snapshot.deleteTask(task: Task): Snapshot = copy(workspace = workspace.copy(tasks = workspace.tasks.map {
    if (it.id == task.id && it.deletedAt == null) {
        val now = nextTimestamp(it.updatedAt)
        it.copy(updatedAt = now, deletedAt = now)
    } else it
}))

internal fun Snapshot.saveCategory(draft: CategoryDraft): Snapshot {
    val name = draft.name.trim()
    require(name.isNotEmpty()) { "请输入分类名称" }
    val old = draft.original?.let { previous ->
        workspace.activeCategories.firstOrNull { it.id == previous.id } ?: error("分类已不存在")
    }
    require(old != null || workspace.categories.size < MaxCategories) { "分类数量已达上限" }
    val parent = draft.parent?.takeIf { key -> workspace.activeCategories.any { it.id == key } }
    require(old == null || workspace.parents(parent).none { it.id == old.id }) { "不能选用自己的子分类" }
    require(workspace.activeCategories.none { it.id != old?.id && it.parentId == parent && it.name == name }) { "同一级已有这个分类" }
    val now = nextTimestamp(old?.updatedAt ?: 0)
    val item = Category(old?.id ?: freshId("cat"), name.take(40), parent, draft.color,
        old?.order ?: now, old?.createdAt ?: now, now)
    return copy(workspace = workspace.copy(categories = workspace.categories.filterNot { it.id == item.id } + item))
}

internal fun Snapshot.deleteCategory(category: Category): Snapshot {
    val deleted = workspace.activeCategories.filter { workspace.parents(it.id).any { node -> node.id == category.id } }.map { it.id }.toSet()
    if (deleted.isEmpty()) return this
    val categories = workspace.categories.map {
        if (it.id in deleted) {
            val now = nextTimestamp(it.updatedAt)
            it.copy(updatedAt = now, deletedAt = now)
        } else it
    }
    val tasks = workspace.tasks.map {
        if (it.categoryId in deleted) it.copy(categoryId = null, updatedAt = nextTimestamp(it.updatedAt)) else it
    }
    return copy(workspace = workspace.copy(categories = categories, tasks = tasks,
        defaultCategoryId = workspace.defaultCategoryId?.takeUnless { it in deleted },
        settingsUpdatedAt = if (workspace.defaultCategoryId in deleted) nextTimestamp(workspace.settingsUpdatedAt) else workspace.settingsUpdatedAt))
}

@Composable
internal fun TaskRow(task: Task, workspace: Workspace, open: () -> Unit, toggle: () -> Unit) {
    Row(Modifier.fillMaxWidth().heightIn(min = 54.dp), verticalAlignment = Alignment.CenterVertically) {
        TaskCheck(task, toggle)
        Column(Modifier.weight(1f).pageClick(open)) {
            Text(task.title, fontWeight = FontWeight.Medium, textDecoration = if (task.done) TextDecoration.LineThrough else null)
            val path = workspace.parents(task.categoryId).joinToString(" / ") { it.name }
            val detail = listOfNotNull(task.dueDate, task.slot?.label, path.takeIf { it.isNotEmpty() }).joinToString("  ·  ")
            if (detail.isNotEmpty()) Text(detail, fontSize = 12.sp, color = MaterialTheme.colorScheme.onSurfaceVariant)
        }
        if (task.important) PageIcon(Glyph.Star, Modifier.size(19.dp), "重要", Color(0xFFE9A021))
    }
}

@Composable
internal fun TaskListPage(
    data: Workspace, search: Boolean, select: (String) -> Unit, manage: () -> Unit, toggle: (Task) -> Unit,
) {
    var status by rememberSaveable { mutableStateOf(0) }
    var query by rememberSaveable { mutableStateOf("") }
    var category by rememberSaveable { mutableStateOf<String?>(null) }
    val desired = query.trim()
    if (search) {
        Field(
            value = query, label = null, onChange = { query = it.take(200) },
            placeholder = { Text("搜索标题、备注或分类") },
            leadingIcon = { PageIcon(Glyph.Search, Modifier.size(20.dp), tint = MaterialTheme.colorScheme.onSurfaceVariant) },
            trailingIcon = if (query.isEmpty()) null else {
                {
                    Box(Modifier.size(48.dp).pageClick { query = "" }, contentAlignment = Alignment.Center) {
                        PageIcon(Glyph.Close, Modifier.size(19.dp), "清空搜索")
                    }
                }
            },
        )
    } else {
        Title("待办事项", "还有 ${data.activeTasks.count { !it.done }} 项待办")
        Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.SpaceBetween) {
            Action("新建待办", { select("") }, Glyph.Add, primary = true)
            Action("分类管理", manage, Glyph.Folder)
        }
        Options(listOf("全部", "待完成", "已完成", "重要"), status) { status = it }
        if (data.activeCategories.isNotEmpty()) {
            CategoryChoices(data, category, "全部分类") { category = it }
        }
    }
    PageSwitch(status to category, motion = { from, to ->
        if (to.first < from.first || (to.first == from.first && to.second == null))
            PageMotion.Previous else PageMotion.Next
    }) { (filterStatus, filterCategory) ->
        val shown = data.activeTasks.filter {
            (filterCategory == null || data.parents(it.categoryId).any { node -> node.id == filterCategory }) &&
                (desired.isEmpty() || listOf(it.title, it.notes, data.parents(it.categoryId).joinToString { node -> node.name }).any { s ->
                    s.contains(desired, ignoreCase = true)
                }) && when (filterStatus) {
                    1 -> !it.done
                    2 -> it.done
                    3 -> it.important
                    else -> true
                }
        }.sortedWith(compareBy<Task> { it.done }.thenByDescending { it.order })
        Panel {
            if (shown.isEmpty()) Text(if (search) "没有匹配的待办" else "当前没有待办")
            shown.take(100).forEach { task -> TaskRow(task, data, { select(task.id) }) { toggle(task) } }
            if (shown.size > 100) Text("已显示前 100 项，可按分类或搜索缩小范围。", fontSize = 12.sp)
        }
    }
}

@Composable
private fun ChoiceChip(label: String, selected: Boolean, star: Boolean = false, onClick: () -> Unit) {
    val source = remember { MutableInteractionSource() }
    val colors = MaterialTheme.colorScheme
    val coui = LocalGlass.current.style == "coui"
    val fill = if (selected) colors.primary.copy(if (coui) .16f else .12f) else colors.surfaceVariant.copy(.75f)
    val text = if (selected) colors.primary else colors.onSurfaceVariant
    Box(Modifier.heightIn(min = 48.dp).pagePress(source)
        .toggleable(selected, source, indication = null, role = Role.Checkbox) { onClick() },
        contentAlignment = Alignment.Center) {
        Row(Modifier.background(fill, CircleShape).padding(horizontal = 14.dp, vertical = 7.dp),
            horizontalArrangement = Arrangement.spacedBy(5.dp), verticalAlignment = Alignment.CenterVertically) {
            if (star) PageIcon(Glyph.Star, Modifier.size(17.dp), tint = if (selected) Color(0xFFE9A021) else text)
            Text(label, color = text, fontSize = 14.sp, fontWeight = FontWeight.Medium)
        }
    }
}

@Composable
private fun CategoryChoices(data: Workspace, current: String?, first: String, exclude: String? = null, onPick: (String?) -> Unit) {
    FlowRow(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(7.dp)) {
        ChoiceChip(first, current == null) { onPick(null) }
        data.activeCategories.filter { candidate -> exclude == null || data.parents(candidate.id).none { it.id == exclude } }.forEach { cat ->
            ChoiceChip(data.parents(cat.id).joinToString(" / ") { it.name }, current == cat.id) { onPick(cat.id) }
        }
    }
}

@Composable
internal fun TaskEditor(data: Workspace, id: String, onSave: (TaskDraft) -> Unit, onDelete: (Task) -> Unit, seed: String? = null) {
    val old = data.activeTasks.firstOrNull { it.id == id }
    var title by rememberSaveable { mutableStateOf(old?.title.orEmpty()) }
    var notes by rememberSaveable { mutableStateOf(old?.notes.orEmpty()) }
    var category by rememberSaveable { mutableStateOf(old?.categoryId ?: data.defaultCategoryId) }
    var date by rememberSaveable { mutableStateOf(if (seed != null) seed.substringBefore(',') else if (old == null) today() else old.dueDate) }
    val minute = seed?.substringAfter(',', "")?.toIntOrNull()
    var start by rememberSaveable { mutableStateOf(if (seed != null) minute else old?.slot?.start) }
    var end by rememberSaveable { mutableStateOf(if (seed != null) ((minute ?: 540) + 30) % 1440 else (old?.slot?.end ?: 570) % 1440) }
    var important by rememberSaveable { mutableStateOf(old?.important ?: false) }
    Field(title, "事项", { title = it.take(200) })
    Text("分类", fontWeight = FontWeight.SemiBold)
    CategoryChoices(data, category, "未分类") { category = it }
    Text("日期", fontWeight = FontWeight.SemiBold)
    val dates = listOf<String?>(today(), LocalDate.now().plusDays(1).toString(), null)
    Options(listOf("今天", "明天", "无日期"), dates.indexOf(date)) { date = dates[it] }
    TaskScheduleFields(date, start, end, { date = it }, { start = it }, { end = it })
    Field(notes, "备注", { notes = it.take(4000) }, lines = 4)
    ChoiceChip("重要事项", important, star = true) { important = !important }
    Action(if (old == null) "添加待办" else "保存待办", { onSave(TaskDraft(old, title, notes, category, date, important,
        if (date == null) null else start?.let { TimeSlot(it, if (end < it) end + 1440 else end) })) },
        icon = if (old == null) Glyph.Add else Glyph.Check, primary = true, enabled = title.isNotBlank() && (date == null || start != end), modifier = Modifier.fillMaxWidth())
    if (old != null && seed == null) Action("删除待办", { onDelete(old) }, Glyph.Delete)
}

@Composable
internal fun CategoryPage(data: Workspace, select: (String) -> Unit) {
    Title("分类管理")
    Action("新建分类", { select("") }, Glyph.Add, primary = true)
    Panel {
        if (data.activeCategories.isEmpty()) Text("还没有分类")
        data.activeCategories.forEach { item ->
            val path = data.parents(item.id).joinToString(" / ") { it.name }
            ItemRow(path, "${data.activeTasks.count { it.categoryId == item.id }} 项待办", Glyph.Folder, item.color) { select(item.id) }
        }
    }
}

@Composable
internal fun CategoryEditor(data: Workspace, id: String, onSave: (CategoryDraft) -> Unit, onDelete: (Category) -> Unit) {
    val old = data.activeCategories.firstOrNull { it.id == id }
    var name by rememberSaveable { mutableStateOf(old?.name.orEmpty()) }
    var parent by rememberSaveable { mutableStateOf(old?.parentId) }
    var color by rememberSaveable { mutableStateOf(old?.color ?: "blue") }
    var confirm by rememberSaveable { mutableStateOf(false) }
    Field(name, "分类名称", { name = it.take(40) })
    Text("上级分类", fontWeight = FontWeight.SemiBold)
    CategoryChoices(data, parent, "无", old?.id) { parent = it }
    val colorNames = listOf("蓝", "橙", "绿", "红", "紫", "粉", "青", "灰")
    Text("分类颜色", fontWeight = FontWeight.SemiBold)
    FlowRow(horizontalArrangement = Arrangement.spacedBy(7.dp)) {
        CategoryColors.forEachIndexed { i, key -> ChoiceChip(colorNames[i], color == key) { color = key } }
    }
    Action("保存分类", { onSave(CategoryDraft(old, name, parent, color)) }, Glyph.Check, primary = true, enabled = name.isNotBlank())
    if (old != null) {
        if (confirm) {
            Text("删除此分类及其子分类，其中的待办会移到未分类。")
            Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                Action("确认删除分类", { onDelete(old) }, Glyph.Delete)
                Action("取消", { confirm = false })
            }
        } else Action("删除分类", { confirm = true }, Glyph.Delete)
    }
}
