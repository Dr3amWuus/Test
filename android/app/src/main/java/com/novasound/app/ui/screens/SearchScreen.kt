package com.novasound.app.ui.screens

import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.BasicTextField
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.SolidColor
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.text.font.FontFamily
import androidx.compose.ui.unit.TextUnit
import androidx.compose.ui.unit.TextUnitType
import androidx.compose.ui.unit.dp
import com.novasound.app.state.AppState
import com.novasound.app.state.UiState
import com.novasound.app.ui.components.*
import com.novasound.app.ui.theme.*

/** Search (§ Screens › Search). */
@Composable
fun SearchScreen(state: AppState, ui: UiState) {
    val q = ui.searchQuery.trim().lowercase()
    val songHits = if (q.isEmpty()) emptyList() else state.catalog.filter {
        it.title.lowercase().contains(q) || it.artist.lowercase().contains(q)
    }
    val plHits = if (q.isEmpty()) emptyList() else state.allPlaylists.filter { it.name.lowercase().contains(q) }
    val hasResults = songHits.isNotEmpty() || plHits.isNotEmpty()

    Column(Modifier.fillMaxSize().padding(top = 14.dp), verticalArrangement = Arrangement.spacedBy(14.dp)) {
        // Search pill
        Row(
            Modifier.padding(horizontal = 14.dp).fillMaxWidth().glass(24).padding(horizontal = 14.dp, vertical = 11.dp),
            verticalAlignment = Alignment.CenterVertically,
            horizontalArrangement = Arrangement.spacedBy(10.dp),
        ) {
            Text("⚲", style = TextStyle(fontSize = TextUnit(16f, TextUnitType.Sp)), color = Palette.Lilac,
                modifier = Modifier.clickable { state.recordSearch() })
            BasicTextField(
                value = ui.searchQuery,
                onValueChange = { state.setSearchQuery(it) },
                singleLine = true,
                textStyle = TextStyle(fontFamily = VT323, fontSize = TextUnit(18f, TextUnitType.Sp), color = androidx.compose.ui.graphics.Color.White),
                cursorBrush = SolidColor(Palette.Primary),
                modifier = Modifier.weight(1f),
            )
            if (ui.searchQuery.isNotEmpty()) {
                Text("✕", color = Palette.TextMuted, modifier = Modifier.clickable { state.clearSearch() })
            }
        }

        Column(
            Modifier.fillMaxSize().verticalScroll(rememberScrollState()).padding(horizontal = 14.dp),
            verticalArrangement = Arrangement.spacedBy(8.dp),
        ) {
            when {
                q.isEmpty() -> {
                    if (ui.searchHistory.isEmpty()) {
                        Text("Noch keine Suchen.", style = vt(16), color = Palette.TextMuted, modifier = Modifier.padding(top = 20.dp))
                    } else {
                        SectionLabel("◷ VERLAUF")
                        ui.searchHistory.forEach { term ->
                            Row(
                                Modifier.fillMaxWidth().glass(12).clickable { state.setSearchQuery(term) }
                                    .padding(horizontal = 12.dp, vertical = 11.dp),
                                verticalAlignment = Alignment.CenterVertically,
                            ) {
                                Text("◷ ", color = Palette.TextMuted)
                                Text(term, style = vt(17), color = Palette.TextBody, modifier = Modifier.weight(1f))
                                Text("✕", color = Palette.TextMuted, modifier = Modifier.clickable { state.removeSearchHistory(term) })
                            }
                        }
                    }
                }
                hasResults -> {
                    songHits.forEach { t -> TrackRow(t, onTap = { state.recordSearch(); state.play(t) }) }
                    plHits.forEach { p -> PlaylistRow(state, p.id, onTap = { state.recordSearch(); state.openPlaylist(p.id) }) }
                }
                else -> EmptyState("◈", "Keine Treffer für „${ui.searchQuery}“")
            }
            Spacer(Modifier.height(12.dp))
        }
    }
}
