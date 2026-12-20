package app.caja.mobile

import androidx.compose.foundation.Canvas
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.size
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.LinearProgressIndicator
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import java.time.LocalDate
import java.time.format.DateTimeFormatter
import java.time.temporal.TemporalAdjusters
import java.time.DayOfWeek
import java.util.Locale
import kotlin.math.ceil

private val DateCaption = DateTimeFormatter.ofPattern("M月d日 EEEE", Locale.SIMPLIFIED_CHINESE)

internal fun timerLeft(timer: FocusTimer, now: Long) =
    timer.deadline?.let { ceil((it - now) / 1000.0).toInt().coerceIn(0, timer.planned) } ?: timer.remaining

private fun at(seconds: Int) = "${seconds / 60}:${(seconds % 60).toString().padStart(2, '0')}"

@Composable
internal fun HomePage(snapshot: Snapshot, clock: Long, open: (String) -> Unit, tasks: () -> Unit, toggle: (Task) -> Unit) {
    val day = rememberToday()
    Title("工作台", day.format(DateCaption))
     SummaryCards(snapshot, day, clock, open)
     val todayTasks = snapshot.workspace.activeTasks.filter { it.dueDate == day.toString() }
    val done = todayTasks.count { it.done }
    Panel {
        Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.SpaceBetween, verticalAlignment = Alignment.CenterVertically) {
            Text("今日待办", fontWeight = FontWeight.Bold)
            Action("全部待办", tasks)
        }
        LinearProgressIndicator(progress = { if (todayTasks.isEmpty()) 0f else done.toFloat() / todayTasks.size },
            modifier = Modifier.fillMaxWidth(), color = Color(0xff268568), trackColor = MaterialTheme.colorScheme.outlineVariant)
        Text("已完成 $done / ${todayTasks.size}", fontSize = 12.sp)
        val remaining = todayTasks.filterNot { it.done }
        if (remaining.isEmpty()) Text(if (done == 0) "今天还没有待办" else "今天的待办已完成")
        remaining.take(2).forEach { task -> TaskRow(task, snapshot.workspace, { open("task/${task.id}") }) { toggle(task) } }
    }
    Panel {
        Text("专注计划", fontWeight = FontWeight.Bold)
        Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(14.dp), verticalAlignment = Alignment.CenterVertically) {
            FocusDial(snapshot.timer?.let { at(timerLeft(it, clock)) } ?: snapshot.focusMinutes.toString(),
                if (snapshot.timer == null) "计划分钟" else "剩余时间", Modifier.size(106.dp))
            Column(Modifier.weight(1f), verticalArrangement = Arrangement.spacedBy(8.dp)) {
                Text(if (snapshot.timer == null) "今日安排" else "本轮专注", fontWeight = FontWeight.SemiBold)
                Action(if (snapshot.timer == null) "打开专注" else "查看计时", { open("focus") }, Glyph.Focus, primary = true)
            }
        }
    }
    Panel {
        Text("近 7 天专注", fontWeight = FontWeight.Bold)
        val entries = (6 downTo 0).map { snapshot.focusLog[LocalDate.now().minusDays(it.toLong()).toString()] ?: 0 }
        Text("${entries.sum() / 60} 分钟", fontSize = 23.sp, fontWeight = FontWeight.SemiBold)
        val guide = MaterialTheme.colorScheme.outlineVariant
        Canvas(Modifier.fillMaxWidth().height(60.dp)) {
            for (line in 0..2) {
                val y = size.height * (line + 1) / 3
                drawLine(guide, Offset(0f, y), Offset(size.width, y), strokeWidth = 1.dp.toPx())
            }
            val max = (entries.maxOrNull() ?: 0).coerceAtLeast(1)
            val points = entries.mapIndexed { i, value -> Offset(size.width * i / 6, size.height * (1 - .90f * value / max)) }
            points.zipWithNext().forEach { (from, to) -> drawLine(Color(0xff268568), from, to, strokeWidth = 2.dp.toPx()) }
        }
    }
}

@Composable
private fun FocusDial(value: String, label: String, modifier: Modifier = Modifier) {
    val track = MaterialTheme.colorScheme.outlineVariant
    Box(modifier, contentAlignment = Alignment.Center) {
        Canvas(Modifier.matchParentSize()) {
            val stroke = Stroke(width = 8.dp.toPx())
            val inset = stroke.width
            val arc = androidx.compose.ui.geometry.Size(size.width - 2 * inset, size.height - 2 * inset)
            drawCircle(track, radius = (size.minDimension - 2 * inset) / 2, style = stroke)
            drawArc(Color(0xffab94ee), -90f, 187f, false, Offset(inset, inset), arc, style = stroke)
            drawArc(Color(0xff72a4df), 103f, 103f, false, Offset(inset, inset), arc, style = stroke)
            drawArc(Color(0xff79b9a9), 211f, 53f, false, Offset(inset, inset), arc, style = stroke)
        }
        Column(horizontalAlignment = Alignment.CenterHorizontally) {
            Text(value, fontSize = 30.sp, fontWeight = FontWeight.Bold)
            Text(label, fontSize = 12.sp, color = MaterialTheme.colorScheme.onSurfaceVariant)
        }
    }
}

@Composable
internal fun FocusPage(snapshot: Snapshot, clock: Long, changeMinutes: (Int) -> Unit, onStartPause: () -> Unit, onStop: () -> Unit) {
    Title("专注计划", LocalDate.now().format(DateCaption))
    val timer = snapshot.timer
    Panel {
        Box(Modifier.fillMaxWidth(), contentAlignment = Alignment.Center) {
            FocusDial(timer?.let { at(timerLeft(it, clock)) } ?: snapshot.focusMinutes.toString(),
                if (timer == null) "计划分钟" else if (timer.deadline == null) "已暂停" else "专注计时",
                Modifier.size(218.dp))
        }
        Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(9.dp, Alignment.CenterHorizontally)) {
            Action(if (timer == null) "开始专注" else if (timer.deadline == null) "继续" else "暂停", onStartPause,
                if (timer?.deadline == null) Glyph.Play else Glyph.Pause, primary = true)
            if (timer != null) Action("结束", onStop, Glyph.Stop)
        }
    }
    if (timer == null) {
        val durations = listOf(15, 25, 30, 45, 60)
        Panel {
            Text("专注时长", fontWeight = FontWeight.Bold)
            Options(durations.map { "${it}分" }, durations.indexOf(snapshot.focusMinutes)) { changeMinutes(durations[it]) }
        }
    }
}

@Composable
internal fun ReportsPage(snapshot: Snapshot, save: (String, String) -> Unit) {
    var tab by rememberSaveable { mutableStateOf(0) }
    var day by rememberSaveable { mutableStateOf(today()) }
    val chosen = LocalDate.parse(day)
    val draft = rememberSaveable(day) { mutableStateOf(snapshot.reports[day].orEmpty()) }
    Title("周报记录", chosen.format(DateCaption))
    Options(listOf("日报", "周报"), tab) { tab = it }
    Row(horizontalArrangement = Arrangement.spacedBy(8.dp), verticalAlignment = Alignment.CenterVertically) {
        ToolbarAction(Glyph.Back, "前一天") { day = chosen.minusDays(1).toString() }
        Action("今天", { day = today() })
        ToolbarAction(Glyph.Next, "后一天") { day = chosen.plusDays(1).toString() }
    }
    PageSwitch(day to tab, motion = { from, to ->
        if (to.first < from.first || (to.first == from.first && to.second < from.second))
            PageMotion.Previous else PageMotion.Next
    }) { (date, selected) ->
        if (selected == 0) {
            val text = remember(date) { draft }
            Panel {
                Text("日报内容", fontWeight = FontWeight.Bold)
                Field(text.value, "记录今天完成的工作", { text.value = it.take(5000) }, lines = 5)
                Action("保存日报", { save(date, text.value.trim()) }, Glyph.Check, primary = true)
            }
        } else {
            val start = LocalDate.parse(date).with(TemporalAdjusters.previousOrSame(DayOfWeek.MONDAY))
            val end = start.plusDays(6)
            val entries = snapshot.reports.filterKeys { it >= start.toString() && it <= end.toString() }.toSortedMap()
            Panel {
                Text("$start 至 $end", fontWeight = FontWeight.Bold)
                if (entries.isEmpty()) Text("本周还没有保存的日报")
                entries.forEach { (date, content) ->
                    HorizontalDivider()
                    Text(date, fontWeight = FontWeight.SemiBold)
                    Text(content)
                }
            }
        }
    }
}

@Composable
internal fun MorePage(snapshot: Snapshot, open: (String) -> Unit) {
    Title("更多")
    Panel {
        ItemRow("周报记录", "日报与周报", Glyph.Report) { open("reports") }
        ItemRow("日历计划", "查看和安排待办", Glyph.Calendar, "blue") { open("calendar") }
        ItemRow("专注计划", "时长与计时", Glyph.Focus) { open("focus") }
        ItemRow("倒计时", "查看重要日期", Glyph.Hourglass, "orange") { open("countdowns") }
        ItemRow("文本收藏", "常用片段和笔记", Glyph.Favorite) { open("favorites") }
        ItemRow("临时中转", "按保留时间清理的文字", Glyph.Transfer) { open("transfer") }
    }
    Panel {
        ItemRow("分类管理", "${snapshot.workspace.activeCategories.size} 个分类", Glyph.Folder) { open("categories") }
        ItemRow("自定义底栏", "调整前三个入口", Glyph.Layout) { open("dock") }
        ItemRow("外观", if (snapshot.style == "liquid") "AndroidLiquidGlass" else "COUI-Kit", Glyph.Sun) { open("appearance") }
    }
}

@Composable
internal fun DockPage(slots: List<String>, edit: (Int) -> Unit, reset: () -> Unit, save: () -> Unit) {
    Text("前三个入口可调整，最后一个固定为「更多」", color = MaterialTheme.colorScheme.onSurfaceVariant)
    Panel {
        slots.forEachIndexed { index, key -> ItemRow("第 ${index + 1} 个入口", titleOf(key)) { edit(index) } }
        Text("第 4 个入口 · 更多")
    }
    Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
        Action("恢复默认", reset)
        Action("保存底栏", save, Glyph.Check, primary = true)
    }
}

@Composable
internal fun DockSlotPage(slots: List<String>, editing: Int, back: () -> Unit, select: (ArrayList<String>) -> Unit) {
    Panel {
        Text("第 ${editing + 1} 个入口", fontWeight = FontWeight.Bold)
        DockChoices.forEach { key ->
            ItemRow(titleOf(key), if (slots[editing] == key) "当前入口" else null) {
                val next = ArrayList(slots)
                val duplicate = next.indexOf(key)
                if (duplicate >= 0) next[duplicate] = next[editing]
                next[editing] = key
                select(next)
            }
        }
    }
    Action("返回设置", back, Glyph.Back)
}

@Composable
internal fun AppearancePage(current: Snapshot, save: (Boolean, String) -> Unit) {
    Panel {
        Text("显示模式", fontWeight = FontWeight.Bold)
        Options(listOf("浅色", "深色"), if (current.dark) 1 else 0) { save(it == 1, current.style) }
        Text("组件风格", fontWeight = FontWeight.Bold)
        Options(listOf("AndroidLiquidGlass", "COUI-Kit"), if (current.style == "coui") 1 else 0) {
            save(current.dark, if (it == 1) "coui" else "liquid")
        }
    }
}

internal fun Snapshot.saveNote(note: Note, temporary: Boolean): Snapshot {
    val current = if (temporary) transfer else favorites
    require(current.size < 500 || current.any { it.id == note.id }) { "记录数量已达上限" }
    val updated = listOf(note) + current.filterNot { it.id == note.id }
    return if (temporary) copy(transfer = updated) else copy(favorites = updated)
}

@Composable
internal fun NotesPage(temporary: Boolean, snapshot: Snapshot, select: (String) -> Unit) {
    Title(if (temporary) "临时中转" else "文本收藏")
    Action(if (temporary) "暂存文字" else "新建收藏", { select("") }, Glyph.Add, primary = true)
    val now = System.currentTimeMillis()
    val notes = if (temporary) snapshot.transfer.filter { (it.expiresAt ?: Long.MAX_VALUE) > now } else snapshot.favorites
    Panel {
        if (notes.isEmpty()) Text("暂无记录")
        notes.forEach { note -> ItemRow(note.text.lineSequence().first().take(55)) { select(note.id) } }
    }
}

@Composable
internal fun NoteEditor(temporary: Boolean, id: String, snapshot: Snapshot, onSave: (Note) -> Unit, onDelete: (Note) -> Unit) {
    val old = (if (temporary) snapshot.transfer else snapshot.favorites).firstOrNull { it.id == id }
    var text by rememberSaveable { mutableStateOf(old?.text.orEmpty()) }
    var index by rememberSaveable { mutableStateOf(if (old == null) 2 else -1) }
    val hours = listOf(1, 6, 24, 168)
    Field(text, "文字内容", { text = it.take(10000) }, lines = 6)
    if (temporary) {
        Text("保留时长", fontWeight = FontWeight.Bold)
        Options(listOf("1 小时", "6 小时", "24 小时", "7 天"), index) { index = it }
        if (index < 0) Text("保留原到期时间", fontSize = 12.sp)
    }
    Action("保存", {
        val expires = if (!temporary) null else if (index < 0) old?.expiresAt
            else System.currentTimeMillis() + hours[index] * 3600000L
        onSave(Note(old?.id ?: freshId("note"), text.trim(), expires))
    }, Glyph.Check, primary = true, enabled = text.isNotBlank())
    if (old != null) Action("删除此条记录", { onDelete(old) }, Glyph.Delete)
}
