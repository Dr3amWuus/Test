package com.novasound.app.ui.theme

import androidx.compose.foundation.background
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.darkColorScheme
import androidx.compose.runtime.Composable
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.blur
import androidx.compose.ui.draw.clip
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.unit.dp

/** Color tokens (§ Design Tokens). */
object Palette {
    val Bg = Color(0xFF0B0417)
    val BgGradTop = Color(0xFF3A1266)
    val BgGradMid = Color(0xFF1A0838)

    val Primary = Color(0xFFB06BFF)
    val Magenta = Color(0xFFE64BD4)
    val Teal = Color(0xFF38E0D8)
    val Amber = Color(0xFFE0A53F)

    val TextMuted = Color(0xFF9D8FB8)
    val TextBody = Color(0xFFF1E9FF)
    val Lilac = Color(0xFFC79BFF)
    val Success = Color(0xFF8FE36A)

    val GlassFill = Color(0x0DFFFFFF)          // white @ 5%
    val GlassBorder = Color(0x3DB06BFF)        // primary @ 24%

    val AccentGradient = Brush.linearGradient(listOf(Primary, Magenta))

    fun sourceColor(source: com.novasound.app.model.Source) =
        if (source == com.novasound.app.model.Source.JELLYFIN) Teal else Amber
}

private val DarkColors = darkColorScheme(
    primary = Palette.Primary,
    secondary = Palette.Magenta,
    background = Palette.Bg,
    surface = Palette.BgGradMid,
    onPrimary = Color.White,
    onBackground = Palette.TextBody,
    onSurface = Palette.TextBody,
)

@Composable
fun NovaSoundTheme(content: @Composable () -> Unit) {
    MaterialTheme(
        colorScheme = DarkColors,
        typography = novaTypography(),
        content = content,
    )
}

/** Deep space-purple background with two soft neon blobs (§ Visual Language). */
@Composable
fun AppBackground(modifier: Modifier = Modifier) {
    androidx.compose.foundation.Canvas(modifier.fillMaxSize()) {
        // base
        drawRect(Palette.Bg)
        // top radial glow
        drawRect(
            Brush.radialGradient(
                colors = listOf(Palette.BgGradTop, Palette.BgGradMid, Palette.Bg),
                center = Offset(size.width * 0.5f, -size.height * 0.15f),
                radius = size.height * 0.9f,
            )
        )
        // magenta blob top-right
        drawCircle(
            Brush.radialGradient(
                colors = listOf(Palette.Magenta.copy(alpha = 0.22f), Color.Transparent),
                center = Offset(size.width * 0.9f, size.height * 0.08f),
                radius = size.width * 0.5f,
            ),
            center = Offset(size.width * 0.9f, size.height * 0.08f),
            radius = size.width * 0.5f,
        )
        // teal blob mid-left
        drawCircle(
            Brush.radialGradient(
                colors = listOf(Palette.Teal.copy(alpha = 0.14f), Color.Transparent),
                center = Offset(size.width * 0.05f, size.height * 0.45f),
                radius = size.width * 0.5f,
            ),
            center = Offset(size.width * 0.05f, size.height * 0.45f),
            radius = size.width * 0.5f,
        )
    }
}
