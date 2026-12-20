package app.caja.mobile

import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.interaction.MutableInteractionSource
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.selection.toggleable
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.material3.Icon
import androidx.compose.material3.MaterialTheme
import androidx.compose.runtime.Composable
import androidx.compose.runtime.remember
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.SolidColor
import androidx.compose.ui.graphics.StrokeCap
import androidx.compose.ui.graphics.StrokeJoin
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.graphics.vector.PathParser
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.unit.dp
import com.itos.coui.checkbox.Checkbox as CouiCheckbox
import com.itos.coui.icon.Icon as CouiIcon
import com.itos.coui.icons.CouiIcons

// Page glyphs use a 24-unit grid. Dock icons are owned by DockBar.
internal enum class Glyph(path: String, solid: Boolean = false, directional: Boolean = false) {
    Search("M16 16L21 21 M17.5 10A7.5 7.5 0 1 1 2.5 10A7.5 7.5 0 1 1 17.5 10Z"),
    Sun("M16.5 12A4.5 4.5 0 1 1 7.5 12A4.5 4.5 0 1 1 16.5 12Z M12 2V4 M12 20V22 M2 12H4 M20 12H22 M5 5L6.4 6.4 M17.6 17.6L19 19 M5 19L6.4 17.6 M17.6 6.4L19 5"),
    Moon("M20.7 14.4A9 9 0 1 1 9.6 3.3A8.3 8.3 0 0 0 20.7 14.4Z"),
    Back("M15 4L7 12L15 20", directional = true),
    Next("M9 5L16 12L9 19", directional = true),
    Add("M12 4V20 M4 12H20"),
    Close("M5 5L19 19 M5 19L19 5"),
    Check("M4 12L9.5 17.5L20 6.5"),
    Play("M6 4.7Q6 2.6 8 3.7L20 10.9Q21.6 12 20 13.1L8 20.3Q6 21.4 6 19.3Z", solid = true),
    Pause("M5 4H10V20H5Z M14 4H19V20H14Z", solid = true),
    Stop("M6 4H18Q20 4 20 6V18Q20 20 18 20H6Q4 20 4 18V6Q4 4 6 4Z", solid = true),
    Delete("M3.5 6H20.5 M9 6V3H15V6 M5.5 6L6.5 19Q6.6 21 8.5 21H15.5Q17.4 21 17.5 19L18.5 6 M10 10V17 M14 10V17"),
    Star("M12 2L15 8.5L22 9.4L16.8 14.4L18.2 21.5L12 18L5.8 21.5L7.2 14.4L2 9.4L9 8.5Z", solid = true),
    Report("M7 3H17Q20 3 20 6V18Q20 21 17 21H7Q4 21 4 18V6Q4 3 7 3Z M8 8H16 M8 12H16 M8 16H13"),
    Calendar("M6 5H18Q21 5 21 8V18Q21 21 18 21H6Q3 21 3 18V8Q3 5 6 5Z M8 3V7 M16 3V7 M3 10H21 M8 14H9 M14 14H15 M8 17H9"),
    Hourglass("M5 3H19 M5 21H19 M7 3V6Q7 9 12 12Q17 15 17 18V21 M17 3V6Q17 9 12 12Q7 15 7 18V21"),
     Edit("M4 16L16 4Q17 3 18 4L20 6Q21 7 20 8L8 20L3 21Z M14 6L18 10"),
     Clock("M21 12A9 9 0 1 1 3 12A9 9 0 1 1 21 12Z M12 7V12L15 14"),
     Focus("M20 13.5A8 8 0 1 1 4 13.5A8 8 0 1 1 20 13.5Z M10 2H14 M12 2V5.5 M12 13.5L15 10 M18 7.5L20 5.5"),
    Favorite("M5 5Q5 3 7 3H17Q19 3 19 5V21L12 16.5L5 21Z"),
    Transfer("M3 8H20L15 3 M21 16H4L9 21"),
    Folder("M2 7Q2 5 4 5H9L12 8H20Q22 8 22 10V18Q22 20 20 20H4Q2 20 2 18Z M2 11H22"),
    Layout("M7 6H17A5 6 0 0 1 17 18H7A5 6 0 0 1 7 6Z M7 11V13 M12 11V13 M17 11V13");

    val vector = ImageVector.Builder(name, 24.dp, 24.dp, 24f, 24f, autoMirror = directional).apply {
        addPath(
            pathData = PathParser().parsePathString(path).toNodes(),
            fill = if (solid) SolidColor(Color.Black) else null,
            stroke = SolidColor(Color.Black), strokeLineWidth = if (solid) 1f else 2f,
            strokeLineCap = StrokeCap.Round, strokeLineJoin = StrokeJoin.Round,
        )
    }.build()

    @Composable
    fun couiVector(): ImageVector = when (this) {
        Search -> CouiIcons.Outlined.Search
        Sun -> CouiIcons.Filled.Sun
        Moon -> CouiIcons.Filled.DarkLight
        Back -> CouiIcons.Filled.Back
        Next -> CouiIcons.Filled.Next
        Add -> CouiIcons.Filled.Add
        Close -> CouiIcons.Filled.Close
        Delete -> CouiIcons.Outlined.Delete
        Report -> CouiIcons.Filled.BookOpen
        Favorite -> CouiIcons.Filled.Favorite
        Transfer -> CouiIcons.Filled.Transfer
        Folder -> CouiIcons.Filled.Grid
        Layout -> CouiIcons.Filled.GridSliders
        Calendar, Hourglass, Edit, Clock, Focus, Star, Play, Stop, Pause, Check -> vector
    }
}

@Composable
internal fun PageIcon(glyph: Glyph, modifier: Modifier, description: String? = null,
                      tint: Color = MaterialTheme.colorScheme.onSurface) {
    if (LocalGlass.current.style == "coui") {
        CouiIcon(modifier, imageVector = glyph.couiVector(), contentDescription = description, tint = tint)
    } else {
        Icon(glyph.vector, description, modifier, tint)
    }
}

@Composable
internal fun RowIcon(glyph: Glyph, categoryColor: String? = null) {
    val color = when (categoryColor) {
        "orange" -> Color(0xFFE37820)
        "green" -> Color(0xFF209657)
        "red" -> Color(0xFFD84848)
        "purple" -> Color(0xFF8752D2)
        "pink" -> Color(0xFFCE4482)
        "teal" -> Color(0xFF138B91)
        "graphite" -> Color(0xFF626B77)
        "blue" -> Color(0xFF1676DA)
        else -> null
    }
    if (LocalGlass.current.style == "coui") {
        val tint = color ?: when (glyph) {
            Glyph.Focus -> Color(0xFF0085FF)
            Glyph.Favorite -> Color(0xFFFF4557)
            else -> Color.Unspecified
        }
        PageIcon(glyph, Modifier.size(24.dp), tint = tint)
    } else {
        Box(Modifier.size(34.dp).background(color ?: Color(0xFF087DE7), CircleShape),
            contentAlignment = Alignment.Center) {
            Icon(glyph.vector, null, Modifier.size(21.dp), tint = Color.White)
        }
    }
}

@Composable
internal fun TaskCheck(task: Task, toggle: () -> Unit) {
    val source = remember { MutableInteractionSource() }
    Box(Modifier.size(48.dp).pagePress(source).semantics { contentDescription = "完成待办：${task.title}" }
        .toggleable(task.done, source, indication = null, role = Role.Checkbox, onValueChange = { toggle() }),
        contentAlignment = Alignment.Center) {
        if (LocalGlass.current.style == "coui") {
            CouiCheckbox(Modifier.size(24.dp), checked = task.done)
        } else if (task.done) {
            Box(Modifier.size(24.dp).background(Color(0xFF087DE7), CircleShape), contentAlignment = Alignment.Center) {
                Icon(Glyph.Check.vector, null, Modifier.size(17.dp), tint = Color.White)
            }
        } else {
            Box(Modifier.size(24.dp).border(1.8.dp, MaterialTheme.colorScheme.onSurfaceVariant.copy(.65f), CircleShape))
        }
    }
}
