package app.caja.mobile

import android.app.TimePickerDialog
import androidx.compose.foundation.layout.*
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.LinearProgressIndicator
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Text
import androidx.compose.runtime.*
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import kotlinx.coroutines.delay
import java.time.*
import java.time.format.DateTimeFormatter
import java.util.Locale

internal const val MaxCountdowns = 100
internal data class Countdown(val id: String, val title: String, val created: Long, val target: Long) {
    init { require(target > created) }
    fun seconds(now: Long) = ((target - now).coerceAtLeast(0) + 999) / 1000
    fun elapsed(now: Long) = ((now - created).toDouble() / (target - created)).coerceIn(0.0, 1.0)
}

internal fun Snapshot.saveCountdown(id: String, title: String, target: Long, now: Long): Snapshot {
    require(title.isNotBlank() && title.length <= 80 && '\u0000' !in title) { "请填写倒计时名称" }
    val old = countdowns.find { it.id == id }
    require(id.isEmpty() || old != null) { "该倒计时已删除" }
    require(old != null || countdowns.size < MaxCountdowns) { "请先清理已到期的倒计时" }
    require(target > now || old?.target == target) { "请选择未来的时间" }
    val item = Countdown(old?.id ?: freshId("countdown"), title.trim(), old?.created ?: now, target)
    return copy(countdowns = countdowns.filterNot { it.id == id } + item)
}

private val dateFormat = DateTimeFormatter.ofPattern("yyyy年M月d日 EEE", Locale.CHINA)
private val timeFormat = DateTimeFormatter.ofPattern("HH:mm")
private fun local(stamp: Long) = Instant.ofEpochMilli(stamp).atZone(ZoneId.systemDefault())

@Composable
internal fun CountdownPage(items: List<Countdown>, open: (String) -> Unit, delete: (Countdown) -> Unit) {
    var now by remember { mutableLongStateOf(System.currentTimeMillis()) }
    LaunchedEffect(items) {
        do {
            now = System.currentTimeMillis()
            delay(1000 - now % 1000)
        } while (items.any { it.target > now })
        now = System.currentTimeMillis()
    }
    val sorted = remember(items) { items.sortedBy { it.target } }
    val (upcoming, past) = sorted.partition { it.target > now }
    Row(Modifier.fillMaxWidth(), Arrangement.SpaceBetween, Alignment.CenterVertically) {
        Title("倒计时", "进行中 ${upcoming.size} 项")
        ToolbarAction(Glyph.Add, "新建倒计时") { open("countdown-edit") }
    }
    if (items.isEmpty()) Panel {
        Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(12.dp)) {
            RowIcon(Glyph.Hourglass, "orange")
            Text("还没有倒计时", fontWeight = FontWeight.SemiBold)
        }
        Text("添加纪念日、假期或项目截止时间。", color = MaterialTheme.colorScheme.onSurfaceVariant)
        Action("新建倒计时", { open("countdown-edit") }, Glyph.Add, primary = true)
    }
    if (past.isNotEmpty() && upcoming.isEmpty()) Text("已到期", fontWeight = FontWeight.SemiBold)
    (upcoming + past.asReversed()).forEach { item ->
        if (upcoming.isNotEmpty() && item == past.lastOrNull()) Text("已到期", fontWeight = FontWeight.SemiBold)
        key(item.id) { CountdownCard(item, now, { open("countdown-edit/${item.id}") }, { delete(item) }) }
    }
}

@Composable
private fun CountdownCard(item: Countdown, now: Long, edit: () -> Unit, delete: () -> Unit) {
    var confirm by rememberSaveable { mutableStateOf(false) }
    var expanded by rememberSaveable { mutableStateOf(false) }
    val colors = MaterialTheme.colorScheme
    val target = local(item.target)
    val seconds = item.seconds(now)
    val days = seconds / 86400
    val fraction = item.elapsed(now)
    Panel {
        Row(verticalAlignment = Alignment.CenterVertically) {
            RowIcon(Glyph.Hourglass, if (seconds > 0) "orange" else "graphite")
            Column(Modifier.weight(1f).padding(horizontal = 8.dp).pageClick(edit)) {
                Text(item.title, fontSize = 18.sp, fontWeight = FontWeight.Bold, maxLines = 2, overflow = TextOverflow.Ellipsis)
                Text(target.format(dateFormat) + " " + target.format(timeFormat), fontSize = 12.sp, color = colors.onSurfaceVariant)
            }
            ToolbarAction(Glyph.Edit, "编辑倒计时", edit)
            ToolbarAction(Glyph.Delete, "删除倒计时") { confirm = true }
        }
        if (seconds > 0) {
            Row(Modifier.fillMaxWidth().pageClick { expanded = !expanded }) {
                val values = listOf(days, seconds / 3600 % 24, seconds / 60 % 60, seconds % 60)
                listOf("天", "时", "分", "秒").forEachIndexed { i, unit ->
                    Column(Modifier.weight(if (i == 0 && days > 999) 1.6f else 1f), horizontalAlignment = Alignment.CenterHorizontally) {
                        Text(values[i].toString().padStart(2, '0'), fontWeight = FontWeight.SemiBold,
                            fontSize = if (i == 0 && days > 999) 22.sp else 27.sp, style = TextStyle(fontFeatureSettings = "tnum"))
                        Text(unit, fontSize = 12.sp, color = colors.onSurfaceVariant)
                    }
                }
            }
            LinearProgressIndicator(progress = { fraction.toFloat() }, modifier = Modifier.fillMaxWidth(),
                color = colors.primary, trackColor = colors.outlineVariant)
            Row(Modifier.fillMaxWidth().pageClick { expanded = !expanded }.padding(vertical = 6.dp), Arrangement.SpaceBetween) {
                Text("已过 ${(fraction * 100).toInt()}%", fontSize = 12.sp, color = colors.onSurfaceVariant)
                Text(if (expanded) "收起" else "查看详情", fontSize = 12.sp, color = colors.primary)
            }
            if (expanded) {
                val remaining = when {
                    days >= 7 -> "剩余 ${days / 7} 周零 ${days % 7} 天，约 ${(seconds + 3599) / 3600} 小时"
                    seconds >= 3600 -> "剩余约 ${(seconds + 3599) / 3600} 小时"
                    else -> "剩余约 ${(seconds + 59) / 60} 分钟"
                }
                Text(remaining, fontSize = 13.sp, color = colors.onSurfaceVariant)
            }
        }
    }
    if (confirm) AlertDialog(containerColor = colors.surface, onDismissRequest = { confirm = false }, title = { Text("删除倒计时？") },
        text = { Text(item.title) }, confirmButton = { Action("删除", { confirm = false; delete() }, Glyph.Delete) },
        dismissButton = { Action("取消", { confirm = false }) })
}

@Composable
internal fun CountdownEditor(old: Countdown?, save: (String, Long) -> Unit) {
    var title by rememberSaveable { mutableStateOf(old?.title.orEmpty()) }
    var date by rememberSaveable { mutableStateOf((old?.let { local(it.target).toLocalDate() } ?: LocalDate.now().plusDays(1)).toString()) }
    var time by rememberSaveable { mutableStateOf(old?.let { local(it.target).format(timeFormat) } ?: "09:00") }
    val day = LocalDate.parse(date)
    val hour = LocalTime.parse(time)
    val context = LocalContext.current
    val theme = pickerTheme()
    val choose = dateChooser()
    Field(title, "倒计时名称", { title = it.take(80) })
    Panel {
        ItemRow("目标日期", day.format(dateFormat), Glyph.Hourglass, "orange") {
            choose(day) { date = it.toString() }
        }
        ItemRow("目标时间", time, Glyph.Clock, "blue") {
            TimePickerDialog(context, theme, { _, h, m -> time = LocalTime.of(h, m).format(timeFormat) },
                hour.hour, hour.minute, true).show()
        }
    }
    Action("保存倒计时", {
        val value = day.atTime(hour)
        val target = value.atZone(ZoneId.systemDefault())
        save(title, if (target.toLocalDateTime() == value) target.toInstant().toEpochMilli() else 0)
    }, Glyph.Check, primary = true, enabled = title.isNotBlank(), modifier = Modifier.fillMaxWidth())
}
