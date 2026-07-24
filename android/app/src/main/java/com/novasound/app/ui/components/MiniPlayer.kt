package com.novasound.app.ui.components

import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.*
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.TextUnit
import androidx.compose.ui.unit.TextUnitType
import androidx.compose.ui.unit.dp
import androidx.compose.runtime.collectAsState
import com.novasound.app.model.Track
import com.novasound.app.state.AppState
import com.novasound.app.ui.theme.*

/** Persistent mini-player above the bottom nav (§ Mini player). */
@Composable
fun MiniPlayer(state: AppState, track: Track) {
    val isPlaying by state.playback.isPlaying.collectAsState()
    val pos by state.playback.positionMs.collectAsState()
    val dur by state.playback.durationMs.collectAsState()
    val progress = if (dur > 0) pos.toFloat() / dur else 0f

    Column(
        Modifier
            .fillMaxWidth()
            .glass(14)
            .clickable { state.setShowNowPlaying(true) },
    ) {
        // thin progress line
        Box(Modifier.fillMaxWidth().height(2.dp).background(androidx.compose.ui.graphics.Color.White.copy(alpha = 0.12f))) {
            Box(Modifier.fillMaxWidth(progress).height(2.dp).background(Palette.AccentGradient))
        }
        Row(
            Modifier.padding(horizontal = 12.dp, vertical = 8.dp),
            verticalAlignment = Alignment.CenterVertically,
            horizontalArrangement = Arrangement.spacedBy(10.dp),
        ) {
            CoverArt(track.coverKey, size = 40, corner = 8)
            Column(Modifier.weight(1f)) {
                Text(track.title, style = px(13, FontWeight.SemiBold), color = Palette.TextBody, maxLines = 1, overflow = TextOverflow.Ellipsis)
                Row(horizontalArrangement = Arrangement.spacedBy(6.dp), verticalAlignment = Alignment.CenterVertically) {
                    Text(track.artist, style = vt(13), color = Palette.TextMuted, maxLines = 1)
                    SourceTag(track.source)
                }
            }
            GlyphButton("⏮", 16) { state.prev() }
            GlyphButton(if (isPlaying) "⏸" else "▶", 18) { state.togglePlayPause() }
            GlyphButton("⏭", 16) { state.next() }
        }
    }
}

@Composable
fun GlyphButton(glyph: String, size: Int, color: androidx.compose.ui.graphics.Color = androidx.compose.ui.graphics.Color.White, onClick: () -> Unit) {
    Text(
        glyph,
        style = TextStyle(fontSize = TextUnit(size.toFloat(), TextUnitType.Sp)),
        color = color,
        modifier = Modifier.clickable(onClick = onClick).padding(4.dp),
    )
}
