package com.novasound.app.ui.components

import androidx.compose.animation.core.animateFloat
import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.Text
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.Shadow
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.unit.dp
import com.novasound.app.model.Source
import com.novasound.app.ui.theme.*

/** `.rmglass` glass panel modifier. */
fun Modifier.glass(corner: Int = 14, strokeOpacity: Float = 0.24f): Modifier =
    this
        .clip(RoundedCornerShape(corner.dp))
        .background(Palette.GlassFill)
        .border(BorderStroke(1.dp, Palette.Primary.copy(alpha = strokeOpacity)), RoundedCornerShape(corner.dp))

/** Wide-tracked section label, e.g. "◆ KURZWAHL". */
@Composable
fun SectionLabel(text: String, color: Color = Palette.Lilac) {
    Text(text, style = ps(9, 0.15), color = color)
}

/** Small source chip: "◆ JELLYFIN" (teal) / "◆ LOKAL" (amber). */
@Composable
fun SourceTag(source: Source) {
    Row(verticalAlignment = Alignment.CenterVertically) {
        Text("◆ ${source.label}", style = ps(7, 0.1), color = Palette.sourceColor(source))
    }
}

/** Pill chip (scope tabs, quality, radio moods). */
@Composable
fun Chip(label: String, active: Boolean = false, modifier: Modifier = Modifier) {
    val bg: Modifier = if (active) {
        Modifier.background(Palette.AccentGradient, CircleShape)
    } else {
        Modifier
            .background(Palette.GlassFill, CircleShape)
            .border(1.dp, Palette.Primary.copy(alpha = 0.28f), CircleShape)
    }
    Box(modifier.then(bg).padding(horizontal = 12.dp, vertical = 8.dp)) {
        Text(label, style = ps(8, 0.1), color = if (active) Color.White else Palette.Lilac)
    }
}

/** Primary accent gradient pill background. */
fun Modifier.accentPill(corner: Int = 12): Modifier =
    this.clip(RoundedCornerShape(corner.dp)).background(Palette.AccentGradient)

/** Pulsing teal "connected" dot (§ Motion › rmpulse). */
@Composable
fun PulsingDot(color: Color = Palette.Teal, size: Int = 8) {
    val transition = androidx.compose.animation.core.rememberInfiniteTransition(label = "dot")
    val alpha by transition.animateFloat(
        initialValue = 0.4f, targetValue = 1f,
        animationSpec = androidx.compose.animation.core.infiniteRepeatable(
            androidx.compose.animation.core.tween(1000),
            androidx.compose.animation.core.RepeatMode.Reverse,
        ), label = "alpha",
    )
    Box(
        Modifier
            .size(size.dp)
            .clip(CircleShape)
            .background(color.copy(alpha = alpha))
    )
}

/** Simple empty-state block. */
@Composable
fun EmptyState(glyph: String, text: String) {
    Column(
        Modifier.fillMaxWidth().padding(top = 40.dp),
        horizontalAlignment = Alignment.CenterHorizontally,
        verticalArrangement = Arrangement.spacedBy(8.dp),
    ) {
        Text(glyph, style = TextStyle(fontSize = androidx.compose.ui.unit.TextUnit(40f, androidx.compose.ui.unit.TextUnitType.Sp)), color = Palette.TextMuted)
        Text(text, style = vt(17), color = Palette.TextMuted)
    }
}
