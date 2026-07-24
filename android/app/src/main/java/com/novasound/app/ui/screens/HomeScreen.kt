package com.novasound.app.ui.screens

import androidx.compose.foundation.ExperimentalFoundationApi
import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.lazy.LazyRow
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import com.novasound.app.AppConfig
import com.novasound.app.data.DemoCatalog
import com.novasound.app.model.Mix
import com.novasound.app.model.QuickPick
import com.novasound.app.state.AppState
import com.novasound.app.state.UiState
import com.novasound.app.ui.components.*
import com.novasound.app.ui.theme.*

/** Home (§ Screens › Home). */
@Composable
fun HomeScreen(state: AppState, ui: UiState) {
    Column(
        Modifier
            .fillMaxSize()
            .verticalScroll(rememberScrollState())
            .padding(horizontal = 14.dp, vertical = 8.dp),
        verticalArrangement = Arrangement.spacedBy(18.dp),
    ) {
        // Header
        Column(verticalArrangement = Arrangement.spacedBy(6.dp)) {
            Text(AppConfig.WORDMARK, style = ps(9, 0.15), color = Palette.Lilac)
            Text(AppConfig.greeting, style = ps(17), color = Color.White)
            Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(7.dp)) {
                PulsingDot()
                Text("◆ Wohnzimmer-Server · ${if (ui.jfConnected) "verbunden" else "getrennt"}", style = vt(15), color = Palette.Teal)
            }
        }

        // Kurzwahl — 2-column grid
        Column(verticalArrangement = Arrangement.spacedBy(10.dp)) {
            SectionLabel("◆ KURZWAHL")
            val picks = state.quickPicks()
            picks.chunked(2).forEach { row ->
                Row(horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                    row.forEach { pick -> Box(Modifier.weight(1f)) { QuickPickTile(state, pick) } }
                    if (row.size == 1) Spacer(Modifier.weight(1f))
                }
            }
        }

        // Deine Mixe — horizontal carousel
        Column(verticalArrangement = Arrangement.spacedBy(10.dp)) {
            Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.SpaceBetween, verticalAlignment = Alignment.CenterVertically) {
                SectionLabel("DEINE MIXE", Color.White)
                Text("[ TÄGLICH ]", style = ps(8), color = Palette.Lilac)
            }
            LazyRow(horizontalArrangement = Arrangement.spacedBy(12.dp)) {
                items(DemoCatalog.mixes.size) { i -> MixTile(state, DemoCatalog.mixes[i]) }
            }
        }

        // Zuletzt gehört
        Column(verticalArrangement = Arrangement.spacedBy(10.dp)) {
            SectionLabel("◆ ZULETZT GEHÖRT")
            state.recent().forEach { t -> TrackRow(t, onTap = { state.play(t) }) }
        }
        Spacer(Modifier.height(12.dp))
    }
}

@Composable
private fun QuickPickTile(state: AppState, pick: QuickPick) {
    Row(
        Modifier
            .fillMaxWidth()
            .height(54.dp)
            .glass(12)
            .clickable {
                when (pick) {
                    is QuickPick.SongPick -> state.play(pick.track)
                    is QuickPick.PlaylistPick -> state.openPlaylist(pick.playlist.id)
                }
            }
            .padding(8.dp),
        verticalAlignment = Alignment.CenterVertically,
        horizontalArrangement = Arrangement.spacedBy(9.dp),
    ) {
        when (pick) {
            is QuickPick.SongPick -> CoverArt(pick.track.coverKey, size = 38, corner = 8)
            is QuickPick.PlaylistPick -> CollageArt(state.playlistCollageKeys(pick.playlist.id), size = 38, corner = 8)
        }
        Column(Modifier.weight(1f)) {
            val (label, color) = when (pick) {
                is QuickPick.SongPick -> "♪ SONG" to Palette.Magenta
                is QuickPick.PlaylistPick -> "▤ PLAYLIST" to Palette.Teal
            }
            Text(label, style = ps(7), color = color)
            val title = when (pick) {
                is QuickPick.SongPick -> pick.track.title
                is QuickPick.PlaylistPick -> pick.playlist.name
            }
            Text(title, style = px(13, FontWeight.SemiBold), color = Palette.TextBody, maxLines = 1, overflow = TextOverflow.Ellipsis)
        }
    }
}

@Composable
private fun MixTile(state: AppState, mix: Mix) {
    Column(
        Modifier.width(146.dp).clickable { state.play(state.mixSeed(mix)) },
        verticalArrangement = Arrangement.spacedBy(7.dp),
    ) {
        Box(contentAlignment = Alignment.BottomStart) {
            CollageArt(state.mixCollageKeys(mix), size = 146, corner = 14)
            Box(
                Modifier.padding(8.dp).clip(RoundedCornerShape(50)).background(Palette.AccentGradient)
                    .padding(horizontal = 7.dp, vertical = 4.dp)
            ) { Text("MIX", style = ps(8), color = Color.White) }
        }
        Text(mix.name, style = px(14, FontWeight.SemiBold), color = Palette.TextBody, maxLines = 1, overflow = TextOverflow.Ellipsis)
        Text(mix.subtitle, style = vt(14), color = Palette.TextMuted, maxLines = 1)
    }
}
