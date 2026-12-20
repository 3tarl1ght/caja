package app.caja.mobile

import android.os.Build
import androidx.compose.animation.animateColorAsState
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.interaction.MutableInteractionSource
import androidx.compose.foundation.interaction.collectIsFocusedAsState
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ColumnScope
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.navigationBarsPadding
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.selection.selectable
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.Add
import androidx.compose.material.icons.filled.Bookmark
import androidx.compose.material.icons.filled.Checklist
import androidx.compose.material.icons.filled.Description
import androidx.compose.material.icons.filled.Folder
import androidx.compose.material.icons.filled.Home
import androidx.compose.material.icons.filled.Inbox
import androidx.compose.material.icons.filled.MoreHoriz
import androidx.compose.material.icons.filled.Timer
import androidx.compose.material.icons.outlined.BookmarkBorder
import androidx.compose.material.icons.outlined.Description
import androidx.compose.material.icons.outlined.Folder
import androidx.compose.material.icons.outlined.Home
import androidx.compose.material.icons.outlined.Inbox
import androidx.compose.material.icons.outlined.Timer
import androidx.compose.material3.Icon
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Text
import androidx.compose.material3.TextField
import androidx.compose.material3.TextFieldDefaults
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.staticCompositionLocalOf
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.draw.dropShadow
import androidx.compose.ui.graphics.shadow.Shadow
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.layout.layout
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.DpOffset
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import app.caja.mobile.glass.LiquidBottomTab
import app.caja.mobile.glass.LiquidBottomTabs
import app.caja.mobile.glass.utils.InteractiveHighlight
import com.itos.coui.segmentbutton.SegmentedControl
import com.itos.coui.backdrop.CouiBackdrop
import com.itos.coui.button.Button as CouiButton
import com.itos.coui.button.CouiButtonStyle
import com.itos.coui.effect.CouiFloatingRenderer
import com.itos.coui.navigation.CouiNavigationBarAction
import com.itos.coui.navigation.CouiNavigationItem
import com.itos.coui.navigation.NavigationBar
import com.kyant.backdrop.backdrops.LayerBackdrop
import com.kyant.backdrop.drawBackdrop
import com.kyant.backdrop.effects.blur
import com.kyant.backdrop.effects.lens
import com.kyant.shapes.Capsule

internal data class GlassContext(val style: String, val dark: Boolean, val backdrop: LayerBackdrop, val couiBackdrop: CouiBackdrop?)
internal val LocalGlass = staticCompositionLocalOf<GlassContext> { error("Caja glass context is missing") }

private fun tabLabel(page: String) = when (page) {
    "calendar" -> "日历"
    "tasks" -> "待办"
    "focus" -> "专注"
    "reports" -> "周报"
    "favorites" -> "收藏"
    "transfer" -> "中转"
    "categories" -> "分类"
    else -> titleOf(page)
}

private fun tabIcon(page: String, active: Boolean): ImageVector = when (page) {
    "home" -> if (active) Icons.Filled.Home else Icons.Outlined.Home
    "calendar" -> Glyph.Calendar.vector
    "countdowns" -> Glyph.Hourglass.vector
    "tasks" -> Icons.Filled.Checklist
    "reports" -> if (active) Icons.Filled.Description else Icons.Outlined.Description
    "focus" -> if (active) Icons.Filled.Timer else Icons.Outlined.Timer
    "categories" -> if (active) Icons.Filled.Folder else Icons.Outlined.Folder
    "favorites" -> if (active) Icons.Filled.Bookmark else Icons.Outlined.BookmarkBorder
    "transfer" -> if (active) Icons.Filled.Inbox else Icons.Outlined.Inbox
    else -> Icons.Filled.MoreHoriz
}

@Composable
internal fun DockBar(
    pages: List<String>, page: String, liquid: LayerBackdrop, coui: CouiBackdrop, modifier: Modifier,
    onPage: (String) -> Unit, onAdd: () -> Unit,
) {
    val style = LocalGlass.current
    val colors = MaterialTheme.colorScheme
    val selected = pages.indexOf(page).takeIf { it >= 0 } ?: pages.lastIndex
    val renderer = if (style.style == "coui" && Build.VERSION.SDK_INT >= 34) {
        remember { runCatching { CouiFloatingRenderer() }.getOrNull() }
    } else null
    if (Build.VERSION.SDK_INT >= 34 && renderer != null) {
        NavigationBar(
            modifier = modifier.fillMaxWidth().singleActionDock(), backdrop = coui, renderer = renderer,
            items = pages.map { CouiNavigationItem(title = tabLabel(it), icon = tabIcon(it, false), selectedIcon = tabIcon(it, true)) },
            selectedIndex = selected, dark = style.dark,
            rightAction = CouiNavigationBarAction(icon = Icons.Filled.Add, contentDescription = "新建待办", onClick = onAdd),
            onSelection = { onPage(pages[it]) },
        )
        return
    }
    Row(
        modifier.fillMaxWidth().navigationBarsPadding().padding(horizontal = 14.dp, vertical = 7.dp),
        horizontalArrangement = Arrangement.spacedBy(8.dp), verticalAlignment = Alignment.CenterVertically,
    ) {
        if (style.style == "liquid" && Build.VERSION.SDK_INT >= 33) {
            LiquidBottomTabs(
                selectedTabIndex = selected, onTabSelected = { onPage(pages[it]) }, backdrop = liquid,
                tabsCount = pages.size, dark = style.dark, modifier = Modifier.weight(1f),
            ) {
                pages.forEachIndexed { index, key ->
                    val active = selected == index
                    LiquidBottomTab(selected = active, onClick = { onPage(key) }) {
                        DockLabel(key, active)
                    }
                }
            }
        } else {
            Row(Modifier.weight(1f).clip(CircleShape).background(colors.surface).border(1.dp, colors.outlineVariant, CircleShape)) {
                pages.forEachIndexed { index, key ->
                    Column(
                        Modifier.weight(1f).heightIn(min = 56.dp).selectable(selected == index, role = Role.Tab) { onPage(key) },
                        horizontalAlignment = Alignment.CenterHorizontally, verticalArrangement = Arrangement.Center,
                    ) { DockLabel(key, selected == index) }
                }
            }
        }
        DockAdd(onAdd)
    }
}

// COUI 17 reserves a 56 dp button and a 12 dp gap at each end, even without a start action.
// Measure the original bar with that empty slot outside the viewport so tab hit boxes grow too.
private fun Modifier.singleActionDock() = layout { measurable, constraints ->
    val startSlot = 56.dp.roundToPx() + 12.dp.roundToPx()
    val width = constraints.maxWidth
    val bar = measurable.measure(constraints.copy(minWidth = width + startSlot, maxWidth = width + startSlot))
    layout(width, bar.height) { bar.placeRelative(-startSlot, 0) }
}

@Composable
private fun DockLabel(page: String, active: Boolean) {
    val color = if (active) MaterialTheme.colorScheme.primary else MaterialTheme.colorScheme.onSurfaceVariant
    Icon(tabIcon(page, active), null, Modifier.size(22.dp), tint = color)
    Text(tabLabel(page), color = color, fontSize = 11.sp, maxLines = 1)
}

@Composable
private fun DockAdd(onClick: () -> Unit) {
    val glass = LocalGlass.current
    val colors = MaterialTheme.colorScheme
    val modifier = Modifier.size(57.dp)
    if (glass.style == "coui") {
        CouiButton(onClick = onClick, modifier = modifier, style = CouiButtonStyle.Secondary, dark = glass.dark) {
            Icon(Icons.Filled.Add, "新建待办", Modifier.size(19.dp), tint = colors.onSurface)
        }
    } else {
        val scope = rememberCoroutineScope()
        val highlight = remember(scope) { InteractiveHighlight(scope) }
        val fill = colors.surfaceVariant.copy(alpha = .62f)
        val visual = if (Build.VERSION.SDK_INT >= 33) Modifier.drawBackdrop(
            backdrop = glass.backdrop, shape = { Capsule() },
            effects = { blur(5.dp.toPx()); lens(9.dp.toPx(), 8.dp.toPx()) },
            onDrawSurface = { drawRect(fill) },
        ).then(highlight.modifier).then(highlight.gestureModifier)
        else Modifier.background(fill, CircleShape)
        Box(
            modifier.clip(CircleShape).then(visual).border(1.dp, colors.outlineVariant, CircleShape)
                .clickable(interactionSource = remember { MutableInteractionSource() }, indication = null,
                    role = Role.Button, onClick = onClick),
            contentAlignment = Alignment.Center,
        ) {
            Icon(Icons.Filled.Add, "新建待办", Modifier.size(20.dp), tint = colors.onSurface)
        }
    }
}

@Composable
internal fun Title(label: String, detail: String? = null) {
    Column(verticalArrangement = Arrangement.spacedBy(4.dp)) {
        if (detail != null) Text(detail, color = MaterialTheme.colorScheme.onSurfaceVariant, fontSize = 13.sp)
        Text(label, fontSize = 34.sp, fontWeight = FontWeight.Bold, letterSpacing = (-1.4).sp)
    }
}

@Composable
internal fun Panel(modifier: Modifier = Modifier, content: @Composable ColumnScope.() -> Unit) {
    val colors = MaterialTheme.colorScheme
    val shape = RoundedCornerShape(22.dp)
    Column(modifier.fillMaxWidth().clip(shape).background(colors.surface).border(1.dp, colors.outlineVariant, shape)
        .padding(horizontal = 14.dp, vertical = 12.dp), verticalArrangement = Arrangement.spacedBy(8.dp), content = content)
}

@Composable
internal fun ItemRow(label: String, detail: String? = null, icon: Glyph? = null, categoryColor: String? = null, onClick: () -> Unit) {
    Row(Modifier.fillMaxWidth().heightIn(min = 58.dp).clip(RoundedCornerShape(14.dp)).pageClick(onClick),
        verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(10.dp)) {
        if (icon != null) RowIcon(icon, categoryColor)
        Column(Modifier.weight(1f)) {
            Text(label, fontWeight = FontWeight.Medium)
            if (detail != null) Text(detail, color = MaterialTheme.colorScheme.onSurfaceVariant, fontSize = 12.sp)
        }
        val glass = LocalGlass.current
        if (glass.style == "coui") {
            PageIcon(Glyph.Next, Modifier.size(12.dp, 24.dp), tint = Color(if (glass.dark) 0x4DFFFFFF else 0x42000000))
        } else {
            PageIcon(Glyph.Next, Modifier.size(17.dp), tint = MaterialTheme.colorScheme.onSurfaceVariant.copy(.7f))
        }
    }
}

@Composable
internal fun Field(
    value: String, label: String?, onChange: (String) -> Unit, lines: Int = 1,
    placeholder: (@Composable () -> Unit)? = null,
    leadingIcon: (@Composable () -> Unit)? = null, trailingIcon: (@Composable () -> Unit)? = null,
) {
    val colors = MaterialTheme.colorScheme
    val glass = LocalGlass.current
    val source = remember { MutableInteractionSource() }
    val focused by source.collectIsFocusedAsState()
    val shape = if (leadingIcon != null) CircleShape
        else RoundedCornerShape(if (glass.style == "coui") 17.dp else 20.dp)
    val fill = if (glass.dark) colors.surfaceVariant else Color.White
    val edge by animateColorAsState(
        if (focused) colors.primary.copy(alpha = .72f)
        else colors.onSurface.copy(alpha = if (glass.dark) .09f else .055f),
        label = "fieldEdge",
    )
    TextField(
        value = value, onValueChange = onChange, singleLine = lines == 1, minLines = lines,
        interactionSource = source, shape = shape,
        label = if (label == null) null else { { Text(label) } },
        placeholder = placeholder, leadingIcon = leadingIcon, trailingIcon = trailingIcon,
        modifier = Modifier.fillMaxWidth().heightIn(min = 56.dp)
            .dropShadow(shape, Shadow(
                radius = 6.dp, offset = DpOffset(0.dp, 2.dp),
                color = Color.Black.copy(alpha = if (glass.dark) .13f else .04f),
            ))
            .border(1.dp, edge, shape),
        colors = TextFieldDefaults.colors(
            focusedContainerColor = fill, unfocusedContainerColor = fill,
            focusedIndicatorColor = Color.Transparent, unfocusedIndicatorColor = Color.Transparent,
            unfocusedLabelColor = colors.onSurfaceVariant, focusedLabelColor = colors.primary,
        ),
    )
}

@Composable
internal fun Options(labels: List<String>, selected: Int, onSelect: (Int) -> Unit) {
    val glass = LocalGlass.current
    val colors = MaterialTheme.colorScheme
    val hasSelection = selected in labels.indices
    if (hasSelection && glass.style == "coui") {
        val renderer = if (Build.VERSION.SDK_INT >= 34 && glass.couiBackdrop != null) {
            remember { runCatching { CouiFloatingRenderer.standalone() }.getOrNull() }
        } else null
        SegmentedControl(
            modifier = Modifier.fillMaxWidth().heightIn(min = 46.dp),
            labels = labels, selectedIndex = selected, onSelected = onSelect,
            backdrop = if (renderer == null) null else glass.couiBackdrop,
            renderer = renderer, commitOnRelease = true,
            textStyle = MaterialTheme.typography.labelLarge.copy(fontSize = 13.sp),
        )
    } else if (hasSelection && glass.style == "liquid" && Build.VERSION.SDK_INT >= 33) {
        LiquidBottomTabs(
            selectedTabIndex = selected, onTabSelected = onSelect, backdrop = glass.backdrop,
            tabsCount = labels.size, dark = glass.dark, compact = true, modifier = Modifier.fillMaxWidth(),
        ) {
            labels.forEachIndexed { index, label ->
                LiquidBottomTab(selected == index, { onSelect(index) }) {
                    Text(label, fontSize = 13.sp, maxLines = 1, fontWeight = FontWeight.Medium)
                }
            }
        }
    } else {
        // A saved date or duration may have no matching preset.
        Row(Modifier.fillMaxWidth().clip(CircleShape).background(colors.surfaceVariant).padding(3.dp)) {
            labels.forEachIndexed { index, label ->
                val source = remember { MutableInteractionSource() }
                Box(Modifier.weight(1f).heightIn(min = 42.dp).pagePress(source)
                    .background(if (selected == index) colors.background else Color.Transparent, CircleShape)
                    .selectable(selected == index, source, indication = null, role = Role.Tab) { onSelect(index) },
                    contentAlignment = Alignment.Center) {
                    Text(label, fontSize = 13.sp, fontWeight = if (selected == index) FontWeight.SemiBold else FontWeight.Normal)
                }
            }
        }
    }
}
