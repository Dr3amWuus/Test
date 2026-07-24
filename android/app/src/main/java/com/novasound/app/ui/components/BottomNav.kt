package com.novasound.app.ui.components

import androidx.compose.foundation.Canvas
import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.Path
import androidx.compose.ui.graphics.StrokeCap
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.unit.dp
import com.novasound.app.model.Screen
import com.novasound.app.state.AppState
import com.novasound.app.ui.theme.Palette
import com.novasound.app.ui.theme.ps

enum class NavIcon { HOME, SEARCH, LIBRARY, MENU }

private data class NavItem(val screen: Screen, val label: String, val icon: NavIcon)

/** 4-tab bottom nav (§ Bottom nav). Active tab gets the accent gradient pill. */
@Composable
fun BottomNav(state: AppState, current: Screen) {
    val items = listOf(
        NavItem(Screen.HOME, "START", NavIcon.HOME),
        NavItem(Screen.SEARCH, "SUCHE", NavIcon.SEARCH),
        NavItem(Screen.LIBRARY, "MEDIATHEK", NavIcon.LIBRARY),
        NavItem(Screen.SETTINGS, "MEHR", NavIcon.MENU),
    )
    val activeTab = when (current) {
        Screen.SOURCES -> Screen.LIBRARY
        Screen.SETTINGS, Screen.EQUALIZER -> Screen.SETTINGS
        else -> current
    }
    Row(
        Modifier
            .fillMaxWidth()
            .glass(18)
            .padding(horizontal = 8.dp, vertical = 6.dp),
        horizontalArrangement = Arrangement.spacedBy(8.dp),
    ) {
        items.forEach { item ->
            val active = activeTab == item.screen
            Column(
                Modifier
                    .weight(1f)
                    .clip(RoundedCornerShape(12.dp))
                    .then(
                        if (active) Modifier.background(
                            Brush.horizontalGradient(listOf(Palette.Primary.copy(alpha = 0.4f), Palette.Magenta.copy(alpha = 0.35f)))
                        ) else Modifier
                    )
                    .clickable { state.go(item.screen) }
                    .padding(vertical = 9.dp),
                horizontalAlignment = Alignment.CenterHorizontally,
                verticalArrangement = Arrangement.spacedBy(4.dp),
            ) {
                NavGlyph(item.icon, if (active) Color.White else Palette.TextMuted, if (active) 2.6f else 1.8f)
                Text(item.label, style = ps(7, 0.1), color = if (active) Color.White else Palette.TextMuted)
            }
        }
    }
}

@Composable
private fun NavGlyph(icon: NavIcon, color: Color, stroke: Float) {
    Canvas(Modifier.size(20.dp)) {
        val s = size.minDimension / 24f
        fun p(x: Float, y: Float) = Offset(x * s, y * s)
        val path = Path()
        when (icon) {
            NavIcon.HOME -> {
                path.moveTo(4 * s, 11 * s); path.lineTo(12 * s, 4 * s); path.lineTo(20 * s, 11 * s)
                path.moveTo(6 * s, 10 * s); path.lineTo(6 * s, 19 * s); path.lineTo(10 * s, 19 * s)
                path.lineTo(10 * s, 14 * s); path.lineTo(14 * s, 14 * s); path.lineTo(14 * s, 19 * s)
                path.lineTo(18 * s, 19 * s); path.lineTo(18 * s, 10 * s)
            }
            NavIcon.SEARCH -> {
                drawCircle(color, radius = 7 * s, center = p(11f, 11f), style = Stroke(stroke))
                path.moveTo(20 * s, 20 * s); path.lineTo(16 * s, 16 * s)
            }
            NavIcon.LIBRARY -> {
                path.moveTo(4 * s, 19 * s); path.lineTo(4 * s, 6 * s); path.lineTo(8 * s, 5 * s); path.lineTo(8 * s, 19 * s)
                path.moveTo(12 * s, 19 * s); path.lineTo(12 * s, 3 * s); path.lineTo(15 * s, 3 * s); path.lineTo(15 * s, 19 * s)
                path.moveTo(4 * s, 19 * s); path.lineTo(20 * s, 19 * s)
            }
            NavIcon.MENU -> {
                path.moveTo(4 * s, 7 * s); path.lineTo(20 * s, 7 * s)
                path.moveTo(4 * s, 12 * s); path.lineTo(20 * s, 12 * s)
                path.moveTo(4 * s, 17 * s); path.lineTo(20 * s, 17 * s)
            }
        }
        drawPath(path, color, style = Stroke(width = stroke, cap = StrokeCap.Square))
    }
}
