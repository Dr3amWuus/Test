package com.novasound.app.ui.theme

import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color

/**
 * 8-slot cover/avatar gradient palette (a–h), all two-stop gradients
 * (§ Design Tokens › Cover/avatar gradient palette). Placeholders until real
 * Jellyfin / local file art is available.
 */
object CoverPalette {
    private val stops: Map<Char, Pair<Color, Color>> = mapOf(
        'a' to (Color(0xFFB06BFF) to Color(0xFF6A2EC9)),
        'b' to (Color(0xFFE64BD4) to Color(0xFF8A2F9E)),
        'c' to (Color(0xFF38E0D8) to Color(0xFF1F6FB0)),
        'd' to (Color(0xFF7A5CFF) to Color(0xFF3A1E8F)),
        'e' to (Color(0xFFFF7AB0) to Color(0xFFB0308A)),
        'f' to (Color(0xFF5CC6FF) to Color(0xFF5A3CE0)),
        'g' to (Color(0xFFC79BFF) to Color(0xFFE64BD4)),
        'h' to (Color(0xFF38E0D8) to Color(0xFF7A5CFF)),
    )

    fun colors(key: Char): Pair<Color, Color> = stops[key] ?: stops['a']!!
    fun brush(key: Char): Brush {
        val (a, b) = colors(key)
        return Brush.linearGradient(listOf(a, b))
    }
}
