package com.novasound.app.ui.screens

import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.lazy.LazyRow
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.Text
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.draw.drawBehind
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.PathEffect
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.unit.dp
import com.novasound.app.model.LibraryTab
import com.novasound.app.model.Screen
import com.novasound.app.state.AppState
import com.novasound.app.state.UiState
import com.novasound.app.ui.components.*
import com.novasound.app.ui.theme.*

/** Mediathek (§ Screens › Mediathek): Playlists / Songs / Verlauf / Downloads. */
@Composable
fun LibraryScreen(state: AppState, ui: UiState) {
    var showCreate by remember { mutableStateOf(false) }
    var newName by remember { mutableStateOf("") }

    Column(Modifier.fillMaxSize(), verticalArrangement = Arrangement.spacedBy(14.dp)) {
        Text("MEDIATHEK", style = ps(17), color = Color.White, modifier = Modifier.padding(start = 14.dp, top = 10.dp))

        LazyRow(
            contentPadding = PaddingValues(horizontal = 14.dp),
            horizontalArrangement = Arrangement.spacedBy(8.dp),
        ) {
            items(LibraryTab.entries.size) { i ->
                val tab = LibraryTab.entries[i]
                Box(Modifier.clickable { state.setLibTab(tab) }) { Chip(tab.label, ui.libTab == tab) }
            }
        }

        Column(
            Modifier.fillMaxSize().verticalScroll(rememberScrollState()).padding(horizontal = 14.dp),
            verticalArrangement = Arrangement.spacedBy(10.dp),
        ) {
            when (ui.libTab) {
                LibraryTab.PLAYLISTS -> {
                    Row(
                        Modifier.fillMaxWidth().glass(12).clickable { state.push(Screen.SOURCES) }.padding(12.dp),
                        verticalAlignment = Alignment.CenterVertically,
                    ) {
                        Column(Modifier.weight(1f)) {
                            SectionLabel("◆ QUELLEN")
                            Text("Jellyfin & lokale Dateien verwalten", style = vt(14), color = Palette.TextMuted)
                        }
                        Text("›", style = ps(14), color = Palette.Lilac)
                    }
                    Box(
                        Modifier.fillMaxWidth().clip(RoundedCornerShape(12.dp))
                            .drawBehind {
                                drawRoundRect(
                                    color = Palette.Primary.copy(alpha = 0.5f),
                                    style = Stroke(width = 2f, pathEffect = PathEffect.dashPathEffect(floatArrayOf(14f, 10f))),
                                    cornerRadius = androidx.compose.ui.geometry.CornerRadius(24f, 24f),
                                )
                            }
                            .clickable { newName = ""; showCreate = true }
                            .padding(vertical = 14.dp),
                        contentAlignment = Alignment.Center,
                    ) { Text("+ Neue Playlist erstellen", style = ps(9), color = Palette.Lilac) }

                    state.allPlaylists.forEach { p -> PlaylistRow(state, p.id, onTap = { state.openPlaylist(p.id) }) }
                }
                LibraryTab.SONGS -> state.catalog.forEach { t ->
                    TrackRow(t, onTap = { state.play(t) }) { DownloadGlyph(state, t.title, ui.downloadPulse) }
                }
                LibraryTab.VERLAUF -> {
                    if (ui.history.isEmpty()) EmptyState("◷", "Noch nichts gehört.")
                    else ui.history.mapNotNull { title -> state.catalog.firstOrNull { it.title == title } }
                        .forEach { t -> TrackRow(t, onTap = { state.play(t) }) }
                }
                LibraryTab.DOWNLOADS -> {
                    val dl = state.downloadedTracks()
                    if (dl.isEmpty()) EmptyState("⇩", "Keine Downloads.")
                    else {
                        Text("${dl.size} Titel · ${state.downloadsSizeLabel()}", style = vt(15), color = Palette.TextMuted)
                        dl.forEach { t -> TrackRow(t, onTap = { state.play(t) }) { DownloadGlyph(state, t.title, ui.downloadPulse) } }
                    }
                }
            }
            Spacer(Modifier.height(10.dp))
        }
    }

    if (showCreate) {
        SimpleTextDialog(
            title = "NEUE PLAYLIST",
            value = newName,
            onValue = { newName = it },
            confirmLabel = "Erstellen",
            onConfirm = { state.createPlaylist(newName); showCreate = false },
            onDismiss = { showCreate = false },
        )
    }
}
