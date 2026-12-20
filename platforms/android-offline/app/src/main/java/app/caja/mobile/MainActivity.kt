package app.caja.mobile

import android.os.Build
import android.os.Bundle
import androidx.activity.ComponentActivity
import androidx.activity.SystemBarStyle
import androidx.activity.compose.BackHandler
import androidx.activity.compose.setContent
import androidx.activity.enableEdgeToEdge
import androidx.compose.animation.core.MutableTransitionState
import androidx.compose.foundation.Image
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.imePadding
import androidx.compose.foundation.layout.navigationBarsPadding
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.statusBarsPadding
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.LocalContentColor
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.SnackbarHost
import androidx.compose.material3.SnackbarHostState
import androidx.compose.material3.Text
import androidx.compose.material3.darkColorScheme
import androidx.compose.material3.lightColorScheme
import androidx.compose.runtime.Composable
import androidx.compose.runtime.CompositionLocalProvider
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.saveable.rememberSaveableStateHolder
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.platform.LocalFocusManager
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.itos.coui.backdrop.couiBackdrop
import com.itos.coui.backdrop.rememberCouiBackdrop
import com.itos.coui.theme.CouiTheme
import com.kyant.backdrop.backdrops.layerBackdrop
import com.kyant.backdrop.backdrops.rememberLayerBackdrop
import kotlinx.coroutines.delay
import kotlinx.coroutines.launch

class MainActivity : ComponentActivity() {
    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        enableEdgeToEdge()
        val store = LocalStore(applicationContext)
        setContent {
            val dark = store.value.dark
            LaunchedEffect(dark) {
                val bars = SystemBarStyle.auto(0, 0) { dark }
                enableEdgeToEdge(statusBarStyle = bars, navigationBarStyle = bars)
            }
            Caja(store)
        }
    }
}

private val titles = mapOf(
    "home" to "工作台", "tasks" to "待办事项", "focus" to "专注计划", "reports" to "周报记录",
    "favorites" to "文本收藏", "transfer" to "临时中转", "categories" to "分类管理",
    "more" to "更多", "dock" to "自定义底栏", "appearance" to "外观",
    "dock-slot" to "选择底栏入口",
    "calendar" to "日历计划", "schedule" to "安排待办",
    "countdowns" to "倒计时", "countdown-edit" to "编辑倒计时", "summary" to "待办明细",
     "search" to "搜索待办", "task" to "编辑待办", "category" to "编辑分类",
    "favorite" to "编辑收藏", "transfer-edit" to "编辑临时内容",
)
internal fun titleOf(route: String) = when (route) {
    "countdown-edit" -> "新建倒计时"
    "task" -> "新建待办"
    "category" -> "新建分类"
    "favorite" -> "新建收藏"
    "transfer-edit" -> "新建临时内容"
    else -> titles[route.substringBefore('/')] ?: "Caja"
}

@Composable
private fun Caja(store: LocalStore) {
    val current = store.value
    val colors = if (current.dark) darkColorScheme(
        background = Color(0xff202022), surface = Color(0xff29292b), surfaceVariant = Color(0xff323237),
        onBackground = Color(0xfff5f5f7), onSurface = Color(0xfff5f5f7), onSurfaceVariant = Color(0xffbcbcc4),
        outlineVariant = Color(0xff45454c), primary = Color(0xffaecbff),
    ) else lightColorScheme(
        background = Color.White, surface = Color(0xfff8f9fa), surfaceVariant = Color(0xffeef0f2),
        onBackground = Color(0xff17191d), onSurface = Color(0xff17191d), onSurfaceVariant = Color(0xff626871),
        outlineVariant = Color(0xffe3e5e9), primary = Color(0xff235faa),
    )
    MaterialTheme(colorScheme = colors) {
        CouiTheme(darkTheme = current.dark) {
            if (store.openResult.isFailure) {
                Column(Modifier.fillMaxSize().background(colors.background).statusBarsPadding().padding(24.dp)) {
                    Text("资料读取失败", style = MaterialTheme.typography.headlineMedium)
                    Text("已保留原始资料。请检查设备存储后重新打开 Caja。")
                }
            } else {
                CajaWorkspace(store)
            }
        }
    }
}

@Composable
private fun CajaWorkspace(store: LocalStore) {
    val snapshot = store.value
    val scope = rememberCoroutineScope()
    val messages = remember { SnackbarHostState() }
    var stack by rememberSaveable { mutableStateOf(arrayListOf(snapshot.dock.first())) }
    var calendarAnchor by rememberSaveable { mutableStateOf(today()) }
    var clock by remember { mutableStateOf(System.currentTimeMillis()) }
    val root = stack.size == 1
    val focus = LocalFocusManager.current
    val pageStates = rememberSaveableStateHolder()
    var slots by rememberSaveable { mutableStateOf(ArrayList(snapshot.dock)) }
    val dockVisibility = remember { MutableTransitionState(root) }
    dockVisibility.targetState = root
    val palette = MaterialTheme.colorScheme
    val liquid = rememberLayerBackdrop()
    val dockLiquid = rememberLayerBackdrop()
    val dockCoui = rememberCouiBackdrop()
    val pageCoui = if (snapshot.style == "coui" && Build.VERSION.SDK_INT >= 34) rememberCouiBackdrop() else null
    val currentDock = snapshot.dock + "more"

    fun open(destination: String) {
        if (destination == stack.last()) return
        focus.clearFocus()
        if (destination == "dock") slots = ArrayList(store.value.dock)
        stack = ArrayList(stack + destination)
    }
    fun go(destination: String) {
        if (stack.size != 1 || stack.first() == destination) return
        focus.clearFocus()
        stack = arrayListOf(destination)
    }
    fun back() {
        if (stack.size <= 1) return
        focus.clearFocus()
        pageStates.removeState(stack.joinToString("|"))
        stack = ArrayList(stack.dropLast(1))
    }
    fun motion(from: List<String>, to: List<String>) = pageMotion(from, to, currentDock)
    fun message(text: String) { scope.launch { messages.showSnackbar(text) } }
    fun change(transform: (Snapshot) -> Snapshot): Boolean = try {
        store.update(transform)
        true
    } catch (error: IllegalArgumentException) {
        message(error.message ?: "输入无效")
        false
    } catch (_: Exception) {
        message("保存失败，已保留原资料")
        false
    }

    fun finishTimer() = change { prefs ->
        val timer = prefs.timer ?: return@change prefs
        val seconds = (timer.planned - timerLeft(timer, System.currentTimeMillis())).coerceAtLeast(0)
        val date = today()
        prefs.copy(timer = null, focusLog = if (seconds == 0) prefs.focusLog else
            prefs.focusLog + (date to ((prefs.focusLog[date] ?: 0) + seconds)))
    }

    LaunchedEffect(snapshot.timer?.deadline) {
        val deadline = snapshot.timer?.deadline ?: return@LaunchedEffect
        while (true) {
            clock = System.currentTimeMillis()
            if (clock >= deadline) {
                if (store.value.timer?.deadline == deadline && finishTimer()) message("本轮专注已完成")
                break
            }
            delay(250)
        }
    }
    LaunchedEffect(Unit) {
        change { current -> current.copy(transfer = current.transfer.filter { it.expiresAt == null || it.expiresAt > System.currentTimeMillis() }) }
    }
    BackHandler(enabled = !root) { back() }

    CompositionLocalProvider(
        LocalGlass provides GlassContext(snapshot.style, snapshot.dark, liquid, pageCoui),
        LocalContentColor provides palette.onBackground,
    ) {
        Box(Modifier.fillMaxSize().imePadding()) {
            val background = if (snapshot.dark) listOf(Color(0xff24262d), palette.background, Color(0xff26272d))
                else listOf(Color(0xfff1f4f7), palette.background, Color(0xffedf1f4))
            val dockSource = if (snapshot.style == "liquid") Modifier.layerBackdrop(dockLiquid)
                else Modifier.couiBackdrop(dockCoui)
            Box(Modifier.fillMaxSize().then(if (root || dockVisibility.currentState) dockSource else Modifier)) {
                // A control can sample the gradient, while the dock can also sample the page behind it.
                val buttonSource = when {
                    snapshot.style == "liquid" -> Modifier.layerBackdrop(liquid)
                    pageCoui != null -> Modifier.couiBackdrop(pageCoui)
                    else -> Modifier
                }
                Box(Modifier.fillMaxSize().then(buttonSource).background(Brush.linearGradient(background)))
                Column(Modifier.fillMaxSize().statusBarsPadding()) {
                    PageSwitch(if (root) listOf("root") else stack, motion = ::motion) { header ->
                        Row(
                            Modifier.fillMaxWidth().padding(horizontal = 15.dp, vertical = 5.dp),
                            verticalAlignment = Alignment.CenterVertically,
                        ) {
                            if (header.size == 1) {
                                Image(painterResource(R.drawable.caja), null, Modifier.size(32.dp))
                                Text("Caja", Modifier.weight(1f).padding(start = 8.dp), fontWeight = FontWeight.Bold, fontSize = 21.sp)
                                ToolbarAction(Glyph.Search, "搜索待办") { open("search") }
                                ToolbarAction(if (snapshot.dark && snapshot.style == "liquid") Glyph.Sun else Glyph.Moon,
                                    if (snapshot.dark) "切换到浅色模式" else "切换到深色模式") {
                                    change { it.copy(dark = !it.dark) }
                                }
                            } else {
                                ToolbarAction(Glyph.Back, "返回", ::back)
                                Text(titleOf(header.last()), Modifier.padding(start = 10.dp), fontSize = 23.sp, fontWeight = FontWeight.SemiBold)
                            }
                        }
                    }
                    PageSwitch(stack, Modifier.weight(1f).fillMaxWidth(), ::motion) { shown ->
                        val route = shown.last()
                        val page = route.substringBefore('/')
                        val id = route.substringAfter('/', "")
                        pageStates.SaveableStateProvider(shown.joinToString("|")) {
                            Column(
                                Modifier.fillMaxSize().then(if (page == "calendar") Modifier else Modifier.verticalScroll(rememberScrollState()))
                                    .padding(start = 20.dp, end = 20.dp, top = 10.dp, bottom = if (shown.size == 1) 112.dp else 24.dp)
                                    .then(if (shown.size == 1) Modifier else Modifier.navigationBarsPadding()),
                                verticalArrangement = Arrangement.spacedBy(13.dp),
                            ) {
                                when (page) {
                                    "home" -> HomePage(snapshot, clock, ::open, { go("tasks") }) { task ->
                                        change { it.toggleTask(task) }
                                    }
                                    "tasks", "search" -> TaskListPage(snapshot.workspace, page == "search",
                                        { open(if (it.isEmpty()) "task" else "task/$it") }, { open("categories") }) { task ->
                                        change { it.toggleTask(task) }
                                    }
                                    "task" -> TaskEditor(snapshot.workspace, id, onSave = { draft ->
                                        if (change { it.saveTask(draft) }) back()
                                    }, onDelete = { task ->
                                        if (change { it.deleteTask(task) }) back()
                                    })
                                    "categories" -> CategoryPage(snapshot.workspace) { open(if (it.isEmpty()) "category" else "category/$it") }
                                    "category" -> CategoryEditor(snapshot.workspace, id, onSave = { draft ->
                                        if (change { it.saveCategory(draft) }) back()
                                    }, onDelete = { category ->
                                        if (change { it.deleteCategory(category) }) back()
                                    })
                                    "calendar" -> CalendarPage(snapshot.workspace, ::open, shown.size == 1, { calendarAnchor = it }) { task ->
                                        change { it.toggleTask(task) }
                                    }
                                    "schedule" -> ScheduleEditor(snapshot.workspace, id) { draft ->
                                        if (change { it.saveTask(draft) }) back()
                                    }
                                    "summary" -> SummaryPage(snapshot, id, ::open) { task -> change { it.toggleTask(task) } }
                                    "countdowns" -> CountdownPage(snapshot.countdowns, ::open) { item ->
                                        change { it.copy(countdowns = it.countdowns - item) }
                                    }
                                    "countdown-edit" -> CountdownEditor(snapshot.countdowns.find { it.id == id }) { title, target ->
                                        if (change { it.saveCountdown(id, title, target, System.currentTimeMillis()) }) back()
                                    }
                                    "focus" -> FocusPage(snapshot, clock, { minutes -> change { it.copy(focusMinutes = minutes) } },
                                        onStartPause = {
                                            val now = System.currentTimeMillis()
                                            clock = now
                                            change { prefs ->
                                                val timer = prefs.timer
                                                prefs.copy(timer = when {
                                                    timer == null -> FocusTimer(now + prefs.focusMinutes * 60000L, prefs.focusMinutes * 60, prefs.focusMinutes * 60)
                                                    timer.deadline == null -> timer.copy(deadline = now + timer.remaining * 1000L)
                                                    else -> timer.copy(deadline = null, remaining = timerLeft(timer, now))
                                                })
                                            }
                                        }, onStop = { finishTimer() })
                                    "reports" -> ReportsPage(snapshot) { day, text ->
                                        if (change { it.copy(reports = if (text.isBlank()) it.reports - day else it.reports + (day to text)) }) {
                                            message("已保存日报")
                                        }
                                    }
                                    "favorites", "transfer" -> NotesPage(page == "transfer", snapshot) { note ->
                                        val editor = if (page == "transfer") "transfer-edit" else "favorite"
                                        open(if (note.isEmpty()) editor else "$editor/$note")
                                    }
                                    "favorite", "transfer-edit" -> NoteEditor(page == "transfer-edit", id, snapshot, onSave = { note ->
                                        if (change { it.saveNote(note, page == "transfer-edit") }) back()
                                    }, onDelete = { note ->
                                        if (change { data ->
                                            if (page == "transfer-edit") data.copy(transfer = data.transfer.filterNot { it.id == note.id })
                                            else data.copy(favorites = data.favorites.filterNot { it.id == note.id })
                                        }) back()
                                    })
                                    "more" -> MorePage(snapshot, ::open)
                                    "dock" -> DockPage(slots, { open("dock-slot/$it") }, { slots = ArrayList(DefaultDock) }) {
                                        if (change { it.copy(dock = slots.toList()) }) back()
                                    }
                                    "dock-slot" -> DockSlotPage(slots, id.toInt(), ::back) {
                                        slots = it
                                        back()
                                    }
                                    "appearance" -> AppearancePage(snapshot) { dark, style -> change { it.copy(dark = dark, style = style) } }
                                }
                            }
                        }
                    }
                }
            }
            DockTransition(dockVisibility, Modifier.align(Alignment.BottomCenter)) {
                DockBar(currentDock, stack.first(), dockLiquid, dockCoui, Modifier, ::go) {
                    if (stack.size == 1) open(when (stack.first()) {
                        "calendar" -> "schedule/$calendarAnchor"
                        "countdowns" -> "countdown-edit"
                        else -> "task"
                    })
                }
            }
            SnackbarHost(messages, Modifier.align(Alignment.BottomCenter).navigationBarsPadding().padding(bottom = if (root) 76.dp else 8.dp))
        }
    }
}
