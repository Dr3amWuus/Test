package com.novasound.app.ui.screens

import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.unit.TextUnit
import androidx.compose.ui.unit.TextUnitType
import androidx.compose.ui.unit.dp
import com.novasound.app.state.AppState
import com.novasound.app.state.UiState
import com.novasound.app.ui.components.*
import com.novasound.app.ui.theme.*

/** Playlist detail (§ Screens › Playlist detail). */
@Composable
fun PlaylistDetailScreen(state: AppState, ui: UiState) {
    val pl = state.playlist(ui.openPlaylistId) ?: return
    val tracks = state.songsIn(pl.id)
    val (top, _) = CoverPalette.colors(pl.coverKey)

    Column(
        Modifier.fillMaxSize().verticalScroll(rememberScrollState()),
        verticalArrangement = Arrangement.spacedBy(16.dp),
    ) {
        // Header with gradient fade
        Box(Modifier.fillMaxWidth().background(Brush.verticalGradient(listOf(top, Palette.Bg)))) {
            Column(Modifier.padding(horizontal = 14.dp, vertical = 12.dp), verticalArrangement = Arrangement.spacedBy(12.dp)) {
                Box(Modifier.size(40.dp).glass(10).clickable { state.back() }, contentAlignment = Alignment.Center) {
                    Text("‹", style = ps(16), color = Color.White)
                }
                Row(horizontalArrangement = Arrangement.spacedBy(14.dp), verticalAlignment = Alignment.CenterVertically) {
                    CoverArt(pl.coverKey, pl.initial, size = 104, corner = 16, showInitial = true)
                    Column(verticalArrangement = Arrangement.spacedBy(6.dp)) {
                        Text(pl.name.uppercase(), style = ps(14), color = Color.White)
                        Text("${tracks.size} Songs", style = vt(15), color = Color.White.copy(alpha = 0.85f))
                        SourceTag(pl.source)
                    }
                }
            }
        }

        // Actions
        Row(Modifier.padding(horizontal = 14.dp), horizontalArrangement = Arrangement.spacedBy(12.dp), verticalAlignment = Alignment.CenterVertically) {
            Box(Modifier.size(54.dp).clip(CircleShape).background(Palette.AccentGradient).clickable { tracks.firstOrNull()?.let { state.play(it) } }, contentAlignment = Alignment.Center) {
                Text("▶", color = Color.White, style = TextStyle(fontSize = TextUnit(20f, TextUnitType.Sp)))
            }
            Box(Modifier.size(54.dp).glass(27).clickable { tracks.firstOrNull()?.let { state.play(it); if (!ui.shuffle) state.toggleShuffle() } }, contentAlignment = Alignment.Center) {
                Text("⤨", color = Color.White, style = TextStyle(fontSize = TextUnit(20f, TextUnitType.Sp)))
            }
            Box(Modifier.size(54.dp).glass(27).clickable { state.downloadAll(pl.id) }, contentAlignment = Alignment.Center) {
                Text("⇩", color = Color.White, style = TextStyle(fontSize = TextUnit(20f, TextUnitType.Sp)))
            }
        }

        // Track list
        Column(Modifier.padding(horizontal = 14.dp), verticalArrangement = Arrangement.spacedBy(8.dp)) {
            tracks.forEach { t ->
                TrackRow(t, onTap = { state.play(t) }) {
                    Row(horizontalArrangement = Arrangement.spacedBy(10.dp), verticalAlignment = Alignment.CenterVertically) {
                        DownloadGlyph(state, t.title, ui.downloadPulse)
                        Text(t.duration, style = vt(14), color = Palette.TextMuted)
                    }
                }
            }
        }
        Spacer(Modifier.height(12.dp))
    }
}
