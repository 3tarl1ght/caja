package app.caja.mobile

import androidx.compose.animation.AnimatedContent
import androidx.compose.animation.AnimatedVisibility
import androidx.compose.animation.core.FastOutSlowInEasing
import androidx.compose.animation.core.LinearOutSlowInEasing
import androidx.compose.animation.core.MutableTransitionState
import androidx.compose.animation.core.tween
import androidx.compose.animation.fadeIn
import androidx.compose.animation.fadeOut
import androidx.compose.animation.slideInHorizontally
import androidx.compose.animation.slideInVertically
import androidx.compose.animation.slideOutHorizontally
import androidx.compose.animation.slideOutVertically
import androidx.compose.animation.togetherWith
import androidx.compose.foundation.layout.Box
import androidx.compose.runtime.Composable
import androidx.compose.ui.Modifier
import androidx.compose.ui.input.pointer.PointerEventPass
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.semantics.clearAndSetSemantics

internal enum class PageMotion { Open, Back, Next, Previous }

internal fun pageMotion(from: List<String>, to: List<String>, dock: List<String>): PageMotion = when {
    to.size > from.size -> PageMotion.Open
    to.size < from.size -> PageMotion.Back
    dock.indexOf(to.last()) < dock.indexOf(from.last()) -> PageMotion.Previous
    else -> PageMotion.Next
}

// Exiting controls can still be composed during a transition. Only the destination accepts input.
private fun Modifier.exiting(inactive: Boolean) = if (!inactive) this else
    clearAndSetSemantics { }.pointerInput(Unit) {
        awaitPointerEventScope {
            while (true) awaitPointerEvent(PointerEventPass.Initial).changes.forEach { it.consume() }
        }
    }

@Composable
internal fun <T> PageSwitch(
    target: T,
    modifier: Modifier = Modifier,
    motion: (T, T) -> PageMotion,
    content: @Composable (T) -> Unit,
) {
    AnimatedContent(
        targetState = target,
        modifier = modifier,
        transitionSpec = {
            val move = motion(initialState, targetState)
            val direction = if (move == PageMotion.Back || move == PageMotion.Previous) -1 else 1
            val nested = move == PageMotion.Open || move == PageMotion.Back
            val duration = if (nested) 300 else 260
            val easing = if (move == PageMotion.Back) LinearOutSlowInEasing else FastOutSlowInEasing
            // Matching travel keeps the two pages adjacent, including during a back gesture.
            val enter = slideInHorizontally(tween(duration, easing = easing)) { direction * it } +
                fadeIn(tween(duration), initialAlpha = .8f)
            val exit = slideOutHorizontally(tween(duration, easing = easing)) { -direction * it } +
                fadeOut(tween(duration), targetAlpha = .72f)
            enter togetherWith exit
        },
        label = "Caja page",
    ) { shown ->
        Box(Modifier.exiting(shown != target)) { content(shown) }
    }
}

@Composable
internal fun DockTransition(
    visibility: MutableTransitionState<Boolean>, modifier: Modifier, content: @Composable () -> Unit,
) {
    AnimatedVisibility(
        visibleState = visibility,
        modifier = modifier,
        enter = slideInVertically(tween(260, easing = LinearOutSlowInEasing)) { it / 2 } + fadeIn(tween(180)),
        exit = slideOutVertically(tween(170)) { it / 2 } + fadeOut(tween(140)),
    ) {
        Box(Modifier.exiting(!visibility.targetState)) { content() }
    }
}
