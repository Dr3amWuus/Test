package com.novasound.app.ui.components

import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.unit.dp
import com.novasound.app.ui.theme.CoverPalette
import com.novasound.app.ui.theme.ps

/** Square gradient cover tile + optional initial. */
@Composable
fun CoverArt(key: Char, initial: String = "", size: Int = 48, corner: Int = 10, showInitial: Boolean = false) {
    Box(
        Modifier
            .size(size.dp)
            .clip(RoundedCornerShape(corner.dp))
            .background(CoverPalette.brush(key))
            .border(1.dp, Color.White.copy(alpha = 0.12f), RoundedCornerShape(corner.dp)),
        contentAlignment = Alignment.Center,
    ) {
        if (showInitial && initial.isNotEmpty()) {
            Text(initial, style = ps((size * 0.28).toInt().coerceAtLeast(6)), color = Color.White.copy(alpha = 0.9f))
        }
    }
}

/** 2×2 collage tile from four cover keys (playlists / mixes). */
@Composable
fun CollageArt(keys: List<Char>, size: Int = 48, corner: Int = 10) {
    val k = (keys + listOf('a', 'b', 'c', 'd')).take(4)
    Column(
        Modifier
            .size(size.dp)
            .clip(RoundedCornerShape(corner.dp))
            .border(1.dp, Color.White.copy(alpha = 0.12f), RoundedCornerShape(corner.dp)),
        verticalArrangement = Arrangement.spacedBy(1.dp),
    ) {
        Row(Modifier.weight(1f), horizontalArrangement = Arrangement.spacedBy(1.dp)) {
            cell(k[0]); cell(k[1])
        }
        Row(Modifier.weight(1f), horizontalArrangement = Arrangement.spacedBy(1.dp)) {
            cell(k[2]); cell(k[3])
        }
    }
}

@Composable
private fun RowScope.cell(key: Char) {
    Box(Modifier.weight(1f).fillMaxHeight().background(CoverPalette.brush(key)))
}
