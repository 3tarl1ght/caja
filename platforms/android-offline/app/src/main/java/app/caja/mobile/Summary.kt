package app.caja.mobile

import androidx.compose.foundation.layout.*
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Text
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import kotlinx.coroutines.delay
import java.time.LocalDate
import java.time.ZoneId

@Composable
internal fun rememberToday(): LocalDate {
    var day by remember { mutableStateOf(LocalDate.now()) }
    LaunchedEffect(Unit) {
        while (true) {
            day = LocalDate.now()
            delay(60000 - System.currentTimeMillis() % 60000)
        }
    }
    return day
}

internal fun summaryTasks(tasks: List<Task>, day: LocalDate, filter: String): List<Task> {
    val zone = ZoneId.systemDefault()
    val start = day.atStartOfDay(zone).toInstant().toEpochMilli()
    val end = day.plusDays(1).atStartOfDay(zone).toInstant().toEpochMilli()
    val date = day.toString()
    return tasks.filter {
        when (filter) {
            "today" -> !it.done && it.dueDate == date
            "done" -> it.done && it.doneAt != null && it.doneAt in start until end
            "overdue" -> !it.done && it.dueDate != null && it.dueDate < date
            else -> false
        }
    }
}

private val labels = mapOf("today" to "今日待办", "done" to "今日完成", "overdue" to "已逾期", "focus" to "今日专注")

@Composable
internal fun SummaryCards(snapshot: Snapshot, day: LocalDate, clock: Long, open: (String) -> Unit) {
    val tasks = snapshot.workspace.activeTasks
    val counts = remember(tasks, day) {
        labels.keys.filterNot { it == "focus" }.associateWith { summaryTasks(tasks, day, it).size }
    }
    val seconds = (snapshot.focusLog[day.toString()] ?: 0) +
        (snapshot.timer?.let { it.planned - timerLeft(it, clock) } ?: 0)

    @Composable
    fun RowScope.metric(key: String, icon: Glyph, color: Color) {
        Panel(Modifier.weight(1f).pageClick { open(if (key == "focus") key else "summary/$key") }) {
            Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(6.dp)) {
                PageIcon(icon, Modifier.size(17.dp), tint = color)
                Text(labels.getValue(key), fontSize = 13.sp, color = MaterialTheme.colorScheme.onSurfaceVariant)
            }
            Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(5.dp)) {
                Text((counts[key] ?: (seconds / 60)).toString(), fontSize = 24.sp, fontWeight = FontWeight.Bold)
                Text(if (key == "focus") "分钟" else "项", fontSize = 12.sp, color = MaterialTheme.colorScheme.onSurfaceVariant)
            }
        }
    }
    Row(horizontalArrangement = Arrangement.spacedBy(10.dp)) {
        metric("today", Glyph.Report, MaterialTheme.colorScheme.primary)
        metric("done", Glyph.Check, Color(0xff259974))
    }
    Row(horizontalArrangement = Arrangement.spacedBy(10.dp)) {
        metric("overdue", Glyph.Clock, Color(0xffe08536))
        metric("focus", Glyph.Focus, Color(0xff9974e3))
    }
}

@Composable
internal fun SummaryPage(snapshot: Snapshot, key: String, open: (String) -> Unit, toggle: (Task) -> Unit) {
    val day = rememberToday()
    val data = snapshot.workspace
    val items = remember(data, day, key) {
        val selected = summaryTasks(data.activeTasks, day, key)
        if (key == "done") selected.sortedByDescending { it.doneAt } else selected.sortedBy { it.dueDate }
    }
    Title(labels.getValue(key), "共 ${items.size} 项")
    var limit by remember { mutableIntStateOf(50) }
    Panel {
        if (items.isEmpty()) Text("暂无记录", color = MaterialTheme.colorScheme.onSurfaceVariant)
        items.take(limit).forEach { task -> TaskRow(task, data, { open("task/${task.id}") }) { toggle(task) } }
        if (items.size > limit) Action("显示更多", { limit += 50 })
    }
}
