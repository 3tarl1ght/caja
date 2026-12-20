package app.caja.mobile

import android.os.Build
import androidx.compose.animation.core.Animatable
import androidx.compose.animation.core.spring
import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.gestures.awaitEachGesture
import androidx.compose.foundation.gestures.awaitFirstDown
import androidx.compose.foundation.interaction.MutableInteractionSource
import androidx.compose.foundation.interaction.collectIsFocusedAsState
import androidx.compose.foundation.interaction.collectIsPressedAsState
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.remember
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.draw.scale
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.graphicsLayer
import androidx.compose.ui.input.pointer.PointerEventPass
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.itos.coui.effect.CouiFloatingRenderer
import com.itos.coui.effect.LocalCouiContourGlowEnabled
import com.itos.coui.effect.couiGlassPanel
import com.itos.coui.motion.rememberCouiPressMotion
import com.itos.coui.navigation.CouiNavigationBarDefaults
import com.itos.coui.topappbar.CouiTopAppBarButtonDefaults
import com.kyant.backdrop.drawBackdrop
import com.kyant.backdrop.effects.blur
import com.kyant.backdrop.effects.lens
import com.kyant.backdrop.effects.vibrancy
import com.kyant.shapes.Capsule
import kotlinx.coroutines.launch
import kotlin.math.tanh

@Composable
internal fun ToolbarAction(icon: Glyph, description: String, onClick: () -> Unit) {
    val coui = LocalGlass.current.style == "coui"
    Box(Modifier.size(48.dp), contentAlignment = Alignment.Center) {
        PageButton(Modifier.size(if (coui) 40.dp else 44.dp), onClick) {
            if (coui && icon == Glyph.Next) {
                PageIcon(Glyph.Back, Modifier.size(24.dp).scale(-1f, 1f), description)
            } else {
                PageIcon(icon, Modifier.size(if (coui) 24.dp else 23.dp), description)
            }
        }
    }
}

@Composable
internal fun Action(
    label: String, onClick: () -> Unit, icon: Glyph? = null, primary: Boolean = false,
    modifier: Modifier = Modifier, enabled: Boolean = true,
) {
    val colors = MaterialTheme.colorScheme
    val glass = LocalGlass.current
    val tint = when {
        !enabled -> colors.onSurface.copy(.45f)
        icon == Glyph.Delete -> colors.error
        primary && glass.style == "coui" -> Color.White
        primary -> if (glass.dark) Color(0xFF69B6FF) else Color(0xFF0063C7)
        else -> colors.onSurface
    }
    val height = if (glass.style == "coui") 44.dp else 48.dp
    PageButton(modifier.heightIn(min = height), onClick, enabled, primary) {
        Row(Modifier.padding(horizontal = 15.dp, vertical = 6.dp),
            verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(6.dp)) {
            if (icon != null) PageIcon(icon, Modifier.size(20.dp), tint = tint)
            Text(label, color = tint, fontSize = 15.sp,
                fontWeight = if (primary) FontWeight.SemiBold else FontWeight.Medium)
        }
    }
}

@Composable
private fun PageButton(
    modifier: Modifier, onClick: () -> Unit, enabled: Boolean = true, primary: Boolean = false,
    content: @Composable () -> Unit,
) {
    val glass = LocalGlass.current
    val source = remember { MutableInteractionSource() }
    val surface = when {
        !enabled -> Modifier.background(MaterialTheme.colorScheme.surfaceVariant, CircleShape)
        glass.style == "coui" -> Modifier.couiAction(primary)
        else -> Modifier.liquidAction(primary)
    }
    Box(modifier.clickable(source, indication = null, enabled = enabled, role = Role.Button, onClick = onClick)
        .pagePress(source, enabled).then(surface).clip(CircleShape),
        contentAlignment = Alignment.Center) { content() }
}

@Composable
private fun Modifier.couiAction(primary: Boolean): Modifier {
    val backdrop = LocalGlass.current.couiBackdrop
    if (Build.VERSION.SDK_INT >= 34 && backdrop != null) {
        val renderer = remember { runCatching { CouiFloatingRenderer.standalone() }.getOrNull() }
        if (renderer != null) {
            val style = if (primary) CouiNavigationBarDefaults.coloredActionStyle()
                else CouiNavigationBarDefaults.transparentActionStyle()
            val shadow = if (primary) style.shadow else CouiTopAppBarButtonDefaults.shadow(
                dark = LocalGlass.current.dark, capsule = true,
                density = LocalDensity.current.density, contour = LocalCouiContourGlowEnabled.current,
            )
            return couiGlassPanel(
                backdrop = backdrop, renderer = renderer, shape = style.shape,
                material = style.material, shadow = shadow,
            )
        }
    }
    return background(if (primary) Color(0xFF0077EE) else MaterialTheme.colorScheme.surfaceVariant, CircleShape)
}

// Keep the liquid lens and finger tracking. The additive white overlay washes out small capsules.
@Composable
private fun Modifier.liquidAction(primary: Boolean): Modifier {
    val glass = LocalGlass.current
    val surface = if (glass.dark) Color(0xFF121212) else Color(0xFFFAFAFA)
    val normal = if (primary) MaterialTheme.colorScheme.primary.copy(.10f) else Color.Transparent
    if (Build.VERSION.SDK_INT < 33) {
        return background(MaterialTheme.colorScheme.surfaceVariant, CircleShape).background(normal, CircleShape)
    }
    return drawBackdrop(
        backdrop = glass.backdrop, shape = { Capsule() },
        effects = {
            vibrancy()
            blur(8.dp.toPx())
            lens(16.dp.toPx(), 20.dp.toPx())
        },
        onDrawSurface = {
            drawRect(surface.copy(.4f))
            drawRect(normal)
        },
    )
}

@Composable
internal fun Modifier.pagePress(source: MutableInteractionSource, enabled: Boolean = true): Modifier {
    if (!enabled) return this
    val focused by source.collectIsFocusedAsState()
    val pressed by source.collectIsPressedAsState()
    val focus = if (focused) Modifier.background(MaterialTheme.colorScheme.primary.copy(.12f), CircleShape) else Modifier
    val coui = if (LocalGlass.current.style == "coui") rememberCouiPressMotion() else null
    val liquid = remember { Animatable(0f) }
    val scope = rememberCoroutineScope()
    var drag by remember { mutableStateOf(Offset.Zero) }

    // Observe down before scrollable parents delay click feedback. Click handling stays with Compose.
    return pointerInput(coui) {
        awaitEachGesture {
            val down = awaitFirstDown(requireUnconsumed = false, pass = PointerEventPass.Initial)
            drag = Offset.Zero
            if (coui != null) coui.press(size)
            else scope.launch { liquid.animateTo(1f, spring(.72f, 850f)) }
            try {
                while (true) {
                    val event = awaitPointerEvent(PointerEventPass.Final)
                    val change = event.changes.firstOrNull { it.id == down.id } ?: break
                    if (!change.pressed || event.changes.size > 1) break
                    if (!change.previousPressed) continue
                    val p = change.position
                    if (change.isConsumed || p.x !in 0f..size.width.toFloat() || p.y !in 0f..size.height.toFloat()) break
                    drag = p - down.position
                }
            } finally {
                if (coui != null) coui.release()
                else scope.launch { liquid.animateTo(0f, spring(.55f, 480f)) }
            }
        }
    }.graphicsLayer {
        val depth = when {
            focused && pressed -> 1f
            coui != null -> (1f - coui.scale.value) / .065f
            else -> liquid.value
        }.coerceIn(-.12f, 1.1f)
        // Cap the travel on wide rows. The original hit target and layout stay fixed.
        val travel = if (coui != null) .085f else .075f
        scaleX = 1f - depth * minOf(travel, 10.dp.toPx() / size.width.coerceAtLeast(1f))
        scaleY = 1f - depth * travel
        val limit = 2.dp.toPx()
        translationX = depth * limit * tanh(.05f * drag.x / limit)
        translationY = depth * (1.5.dp.toPx() + limit * tanh(.05f * drag.y / limit))
    }.then(focus)
}

@Composable
internal fun Modifier.pageClick(onClick: () -> Unit): Modifier {
    val source = remember { MutableInteractionSource() }
    return pagePress(source).clickable(source, indication = null, role = Role.Button, onClick = onClick)
}
