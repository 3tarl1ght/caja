package app.caja.mobile

import android.app.DatePickerDialog
import android.app.TimePickerDialog
import androidx.compose.foundation.layout.*
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Text
import androidx.compose.runtime.*
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import java.time.LocalDate

internal fun hm(minute: Int) = "%02d:%02d".format(java.util.Locale.ROOT, minute / 60 % 24, minute % 60)

internal data class TimeSlot(val start: Int, val end: Int) {
    init { require(start in 0..1439 && end > start && end - start < 1440) }
    val label get() = hm(start) + " 至 " + (if (end >= 1440) "次日 " else "") + hm(end)
}

internal data class Segment(val task: Task, val start: Int, val end: Int, val lane: Int, val lanes: Int = 1)

internal fun Workspace.onDate(day: LocalDate): List<Task> {
    val current = day.toString()
    val previous = day.minusDays(1).toString()
    return activeTasks.filter { it.dueDate == current || it.dueDate == previous && (it.slot?.end ?: 0) > 1440 }
        .sortedBy { if (it.dueDate == previous) 0 else it.slot?.start ?: -1 }
}

// Split at midnight. Independent groups of overlapping events regain the full column width.
internal fun segments(day: LocalDate, items: List<Task>): List<Segment> {
    val result = mutableListOf<Segment>()
    val group = mutableListOf<Segment>()
    val ends = mutableListOf<Int>()
    fun flush() {
        group.mapTo(result) { it.copy(lanes = ends.size) }
        group.clear()
        ends.clear()
    }
    for (task in items) {
        val slot = task.slot ?: continue
        val offset = if (task.dueDate == day.toString()) 0 else 1440
        val start = maxOf(slot.start - offset, 0)
        val end = minOf(slot.end - offset, 1440)
        if (ends.all { it <= start }) flush()
        val lane = ends.indexOfFirst { it <= start }.let { if (it < 0) ends.size else it }
        val visualEnd = maxOf(end, start + 24)
        if (lane == ends.size) ends.add(visualEnd) else ends[lane] = visualEnd
        group.add(Segment(task, start, end, lane))
    }
    flush()
    return result
}

@Composable
internal fun dateChooser(): (LocalDate, (LocalDate) -> Unit) -> Unit {
    val context = LocalContext.current
    val theme = pickerTheme()
    return { day, picked ->
        DatePickerDialog(context, theme, { _, y, m, d -> picked(LocalDate.of(y, m + 1, d)) },
            day.year, day.monthValue - 1, day.dayOfMonth).show()
    }
}

@Composable
internal fun pickerTheme() = if (LocalGlass.current.dark) android.R.style.Theme_Material_Dialog_Alert
    else android.R.style.Theme_Material_Light_Dialog_Alert

@Composable
internal fun TaskScheduleFields(date: String?, start: Int?, end: Int, setDate: (String) -> Unit,
                                setStart: (Int?) -> Unit, setEnd: (Int) -> Unit) {
    val picker = dateChooser()
    val context = LocalContext.current
    val theme = pickerTheme()
    fun pick(minute: Int, picked: (Int) -> Unit) {
        TimePickerDialog(context, theme, { _, h, m -> picked(h * 60 + m) }, minute / 60, minute % 60, true).show()
    }
    Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.SpaceBetween) {
        Action(date ?: "选择日期", {
            picker(date?.let { LocalDate.parse(it) } ?: LocalDate.now()) { setDate(it.toString()) }
        }, Glyph.Calendar)
        if (date != null) Action(if (start == null) "设置时段" else "改为全天", {
            if (start == null) pick(540) { setStart(it); setEnd((it + 30) % 1440) } else setStart(null)
        }, Glyph.Clock)
    }
    if (date != null && start != null) {
        Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.SpaceBetween) {
            Action("开始 " + hm(start), { pick(start) { setStart(it); setEnd((it + end - start + 1440) % 1440) } })
            Action((if (end < start) "次日结束 " else "结束 ") + hm(end), { pick(end, setEnd) })
        }
        if (end == start) Text("结束时间不能与开始时间相同", color = MaterialTheme.colorScheme.error)
    }
}

@Composable
internal fun ScheduleEditor(data: Workspace, seed: String, save: (TaskDraft) -> Unit) {
    var existing by rememberSaveable { mutableStateOf(false) }
    var selected by rememberSaveable { mutableStateOf("") }
    Options(listOf("新建待办", "安排已有待办"), if (existing) 1 else 0) { existing = it == 1 }
    if (existing && selected.isEmpty()) {
        val choices = data.activeTasks.filterNot { it.done }.sortedBy { it.dueDate }
        var query by rememberSaveable { mutableStateOf("") }
        var limit by rememberSaveable { mutableIntStateOf(40) }
        Field(query, "搜索待办", { query = it.take(200) })
        val matches = choices.filter { it.title.contains(query.trim(), ignoreCase = true) }
        Panel {
            if (matches.isEmpty()) Text("没有可安排的待办")
            matches.take(limit).forEach { task ->
                ItemRow(task.title, task.dueDate ?: "待安排") { selected = task.id }
            }
            if (matches.size > limit) Action("显示更多", { limit += 40 })
        }
    } else {
        if (existing) Action("重选待办", { selected = "" }, Glyph.Back)
        val id = if (existing) selected else ""
        key(id) {
            if (existing && data.activeTasks.none { it.id == id }) Text("待办已移除", fontSize = 14.sp)
            else TaskEditor(data, id, save, {}, seed)
        }
    }
}
