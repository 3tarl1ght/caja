package app.caja.mobile

import androidx.compose.foundation.*
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Text
import androidx.compose.runtime.*
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.draw.clipToBounds
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextDecoration
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import kotlinx.coroutines.delay
import java.time.LocalDate
import java.time.LocalTime
import java.time.format.DateTimeFormatter

private val shortDate = DateTimeFormatter.ofPattern("M/d")
private val weekday = "一二三四五六日"
private const val HourHeight = 84

private fun Workspace.tint(task: Task): Color = when (parents(task.categoryId).lastOrNull()?.color) {
    "orange" -> Color(0xffe37820)
    "green" -> Color(0xff209657)
    "red" -> Color(0xffd84848)
    "purple" -> Color(0xff8752d2)
    "pink" -> Color(0xffce4482)
    "teal" -> Color(0xff138b91)
    "graphite" -> Color(0xff626b77)
    else -> Color(0xff1676da)
}

@Composable
internal fun ColumnScope.CalendarPage(data: Workspace, open: (String) -> Unit, root: Boolean, onDate: (String) -> Unit, toggle: (Task) -> Unit) {
    val today = rememberToday()
    var anchor by rememberSaveable { mutableStateOf(today.toString()) }
    LaunchedEffect(anchor) { onDate(anchor) }
    var mode by rememberSaveable { mutableIntStateOf(3) }
    var pool by rememberSaveable { mutableStateOf(false) }
    val day = LocalDate.parse(anchor)
    val count = when (mode) { 0 -> 7; 3 -> 3; else -> 1 }
    val pending = remember(data) { data.activeTasks.filter { it.dueDate == null && !it.done } }
    val picker = dateChooser()
    val edit: (Task) -> Unit = { open("task/${it.id}") }
    fun move(step: Long) {
        anchor = (if (mode == 1) day.plusMonths(step) else day.plusDays(count * step)).toString()
    }
    Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.SpaceBetween, verticalAlignment = Alignment.CenterVertically) {
        if (root) Text("日历", fontWeight = FontWeight.Bold, fontSize = 22.sp)
        Action(if (pool) "返回日历" else "待安排 ${pending.size}", { pool = !pool }, if (pool) Glyph.Back else Glyph.Layout)
        if (!pool) Action("今天", { anchor = today.toString() })
        if (!root) ToolbarAction(Glyph.Add, "安排待办") { open("schedule/$day") }
    }
    if (pool) {
        LazyColumn(Modifier.fillMaxSize()) {
            if (pending.isEmpty()) item { Panel { Text("没有待安排的事项") } }
            items(pending, key = { it.id }) { task ->
                TaskRow(task, data, { edit(task) }) { toggle(task) }
            }
        }
        return
    }
    Options(listOf("列表", "月历", "单日", "三日"), mode) { mode = it }
    Row(Modifier.fillMaxWidth(), Arrangement.SpaceBetween, Alignment.CenterVertically) {
        ToolbarAction(Glyph.Back, "上一段日期") { move(-1) }
        val end = day.plusDays(count - 1L)
        val caption = when (mode) {
            1 -> "${day.year}年${day.monthValue}月"
            2 -> "${day.year}年${day.monthValue}月${day.dayOfMonth}日"
            else -> day.format(shortDate) + " 至 " + end.format(shortDate)
        }
        Text(caption, Modifier.pageClick { picker(day) { anchor = it.toString() } }.padding(10.dp),
            fontWeight = FontWeight.Bold, fontSize = 18.sp)
        ToolbarAction(Glyph.Next, "下一段日期") { move(1) }
    }
    PageSwitch(mode to day, Modifier.weight(1f).fillMaxWidth(), motion = { from, to ->
        if (to.first < from.first || (from.first == to.first && to.second < from.second)) PageMotion.Previous else PageMotion.Next
    }) { (view, first) ->
        val days = List(when (view) { 0 -> 7; 3 -> 3; else -> 1 }) { first.plusDays(it.toLong()) }
        val tasks = remember(data, days) { days.associateWith { data.onDate(it) } }
        if (view <= 1) {
            LazyColumn(Modifier.fillMaxSize(), verticalArrangement = Arrangement.spacedBy(8.dp)) {
                if (view == 1) item { MonthGrid(data, first, today) { anchor = it.toString() } }
                days.forEach { date ->
                    item {
                        Row(Modifier.fillMaxWidth(), Arrangement.SpaceBetween, Alignment.CenterVertically) {
                            Text(date.format(shortDate) + " 周" + weekday[date.dayOfWeek.value - 1],
                                fontWeight = FontWeight.Bold, color = if (date == today) MaterialTheme.colorScheme.primary else MaterialTheme.colorScheme.onSurface)
                            ToolbarAction(Glyph.Add, "安排 $date") { open("schedule/$date") }
                        }
                        if (tasks.getValue(date).isEmpty()) Text("暂无安排", color = MaterialTheme.colorScheme.onSurfaceVariant, fontSize = 13.sp)
                    }
                    items(tasks.getValue(date)) { task -> TaskRow(task, data, { edit(task) }) { toggle(task) } }
                }
            }
        } else {
            Column(Modifier.fillMaxSize()) {
                Row(Modifier.fillMaxWidth().padding(start = 39.dp)) {
                    days.forEach { date ->
                        val selected = today == date
                        Column(Modifier.weight(1f).clip(RoundedCornerShape(12.dp))
                            .background(if (selected) MaterialTheme.colorScheme.primary.copy(.11f) else Color.Transparent)
                            .pageClick { anchor = date.toString(); mode = 2 }.padding(vertical = 6.dp),
                            horizontalAlignment = Alignment.CenterHorizontally) {
                            Text("周" + weekday[date.dayOfWeek.value - 1], fontSize = 12.sp, color = MaterialTheme.colorScheme.onSurfaceVariant)
                            Text(date.format(shortDate), fontWeight = FontWeight.Bold)
                        }
                    }
                }
                Row(Modifier.fillMaxWidth().heightIn(max = 115.dp).verticalScroll(rememberScrollState()).padding(vertical = 5.dp)) {
                    Text("全天", Modifier.width(39.dp).padding(top = 8.dp), fontSize = 12.sp, color = MaterialTheme.colorScheme.onSurfaceVariant)
                    days.forEach { date ->
                        Column(Modifier.weight(1f).padding(horizontal = 1.dp), verticalArrangement = Arrangement.spacedBy(3.dp)) {
                            tasks.getValue(date).filter { it.slot == null }.forEach {
                                CalendarChip(it, data.tint(it), Modifier.fillMaxWidth().height(34.dp), edit, toggle)
                            }
                            Box(Modifier.fillMaxWidth().height(30.dp).pageClick { open("schedule/$date") }, contentAlignment = Alignment.Center) {
                                PageIcon(Glyph.Add, Modifier.size(15.dp), "添加全天待办", MaterialTheme.colorScheme.onSurfaceVariant)
                            }
                        }
                    }
                }
                TimeGrid(data, days, tasks, today, open, edit, toggle)
            }
        }
    }
}

@Composable
private fun MonthGrid(data: Workspace, day: LocalDate, today: LocalDate, pick: (LocalDate) -> Unit) {
    val colors = MaterialTheme.colorScheme
    val first = day.withDayOfMonth(1)
    val origin = first.minusDays(first.dayOfWeek.value - 1L)
    val dates = remember(data, first) {
        data.activeTasks.flatMap { task ->
            val date = task.dueDate ?: return@flatMap emptyList()
            if ((task.slot?.end ?: 0) > 1440) listOf(date, LocalDate.parse(date).plusDays(1).toString()) else listOf(date)
        }.toSet()
    }
    Panel {
        Row { weekday.forEach { Box(Modifier.weight(1f), contentAlignment = Alignment.Center) { Text(it.toString(), color = colors.onSurfaceVariant, fontSize = 12.sp) } } }
        repeat((first.dayOfWeek.value - 1 + first.lengthOfMonth() + 6) / 7) { week ->
            Row {
                repeat(7) { index ->
                    val date = origin.plusDays(week * 7L + index)
                    val ink = when {
                        date == day -> colors.onPrimary
                        date == today -> colors.primary
                        date.month != day.month -> colors.onSurfaceVariant.copy(.6f)
                        else -> colors.onSurface
                    }
                    Column(Modifier.weight(1f).height(36.dp).clip(CircleShape)
                        .background(if (date == day) colors.primary else Color.Transparent).pageClick { pick(date) },
                        horizontalAlignment = Alignment.CenterHorizontally, verticalArrangement = Arrangement.Center) {
                        Text(date.dayOfMonth.toString(), color = ink, fontSize = 14.sp, fontWeight = if (date == today) FontWeight.Bold else FontWeight.Normal)
                        Box(Modifier.size(4.dp).background(if (date.toString() in dates) ink else Color.Transparent, CircleShape))
                    }
                }
            }
        }
    }
}

@Composable
private fun CalendarChip(task: Task, tint: Color, modifier: Modifier, edit: (Task) -> Unit, toggle: (Task) -> Unit) {
    val ink = if (task.done) MaterialTheme.colorScheme.onSurfaceVariant else MaterialTheme.colorScheme.onSurface
    BoxWithConstraints(modifier.clip(RoundedCornerShape(6.dp)).background(tint.copy(if (task.done) .08f else .2f))) {
        Row(Modifier.fillMaxSize(), verticalAlignment = Alignment.CenterVertically) {
            if (this@BoxWithConstraints.maxWidth >= 63.dp) {
                Box(Modifier.width(29.dp).fillMaxHeight().pageClick { toggle(task) }, contentAlignment = Alignment.Center) {
                    Box(Modifier.size(15.dp).border(1.dp, ink, RoundedCornerShape(4.dp)), contentAlignment = Alignment.Center) {
                        if (task.done) PageIcon(Glyph.Check, Modifier.size(13.dp), "已完成")
                    }
                }
            }
            Column(Modifier.weight(1f).fillMaxHeight().pageClick { edit(task) }.padding(horizontal = 3.dp), verticalArrangement = Arrangement.Center) {
                if (this@BoxWithConstraints.maxHeight >= 50.dp && task.slot != null) Text(hm(task.slot.start), fontSize = 11.sp, color = ink, maxLines = 1)
                Text(task.title, color = ink, fontSize = 12.sp, lineHeight = 15.sp, maxLines = if (this@BoxWithConstraints.maxHeight >= 65.dp) 2 else 1,
                    overflow = TextOverflow.Ellipsis, textDecoration = if (task.done) TextDecoration.LineThrough else null)
            }
        }
    }
}

@Composable
private fun TimeGrid(data: Workspace, days: List<LocalDate>, tasks: Map<LocalDate,List<Task>>, today: LocalDate,
                     open: (String) -> Unit, edit: (Task) -> Unit, toggle: (Task) -> Unit) {
    var now by remember { mutableStateOf(LocalTime.now()) }
    LaunchedEffect(Unit) {
        while (true) {
            now = LocalTime.now()
            delay(60000 - System.currentTimeMillis() % 60000)
        }
    }
    val initial = if (today in days) (now.hour - 1).coerceAtLeast(0) else 8
    val scroll = rememberScrollState(with(LocalDensity.current) { (initial * HourHeight).dp.roundToPx() })
    val colors = MaterialTheme.colorScheme
    Row(Modifier.fillMaxSize().verticalScroll(scroll)) {
        Column(Modifier.width(39.dp)) {
            repeat(24) { hour ->
                Text(hm(hour * 60), Modifier.height(HourHeight.dp), fontSize = 10.sp, color = colors.onSurfaceVariant)
            }
        }
        days.forEach { date ->
            BoxWithConstraints(Modifier.weight(1f).height((24 * HourHeight).dp).clipToBounds()) {
                Column(Modifier.fillMaxSize().border(.5.dp, colors.outlineVariant)) {
                    repeat(48) { slot ->
                        Box(Modifier.fillMaxWidth().height((HourHeight / 2).dp).pageClick {
                            open("schedule/$date,${slot * 30}")
                        }) {
                            Box(Modifier.fillMaxWidth().height(1.dp).background(colors.outlineVariant.copy(if (slot % 2 == 0) .9f else .32f)))
                        }
                    }
                }
                val blocks = remember(date, tasks) { segments(date, tasks.getValue(date)) }
                blocks.forEach { block ->
                    val width = maxWidth / block.lanes
                    val h = maxOf(32f, (block.end - block.start) * HourHeight / 60f - 2)
                    val y = minOf(block.start * HourHeight / 60f, 24 * HourHeight - h)
                    CalendarChip(block.task, data.tint(block.task), Modifier.offset(width * block.lane, y.dp)
                        .width(width).height(h.dp).padding(horizontal = 1.dp), edit, toggle)
                }
                if (date == today) Box(Modifier.offset(y = ((now.hour + now.minute / 60f) * HourHeight).dp)
                    .fillMaxWidth().height(2.dp).background(Color(0xffed5757)))
            }
        }
    }
}
