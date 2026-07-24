package com.novasound.app.ui.screens

import androidx.compose.animation.core.animateFloatAsState
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.Text
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.graphicsLayer
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import com.novasound.app.model.Track
import com.novasound.app.state.AppState
import com.novasound.app.state.UiState
import com.novasound.app.ui.components.*
import com.novasound.app.ui.theme.*

/** Inline queue panel (§ Now Playing › queue panel). Reorder is deferred to the
 *  roadmap; this shows the upcoming items live. */
@Composable
fun QueuePanel(state: AppState, ui: UiState) {
    val upcoming = if (ui.queueIndex + 1 <= ui.queue.lastIndex) ui.queue.drop(ui.queueIndex + 1) else emptyList()
    Column(
        Modifier.fillMaxWidth().glass(14).heightIn(max = 220.dp).padding(12.dp),
        verticalArrangement = Arrangement.spacedBy(8.dp),
    ) {
        SectionLabel("◆ WARTESCHLANGE")
        if (upcoming.isEmpty()) {
            Text("Keine weiteren Titel.", style = vt(15), color = Palette.TextMuted)
        } else {
            Column(Modifier.verticalScroll(rememberScrollState()), verticalArrangement = Arrangement.spacedBy(6.dp)) {
                upcoming.forEachIndexed { i, t ->
                    Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                        Text("⠿", color = Palette.TextMuted)
                        Text("${i + 1}", style = vt(14), color = Palette.TextMuted)
                        CoverArt(t.coverKey, size = 34, corner = 7)
                        Text(t.title, style = px(14), color = Palette.TextBody, maxLines = 1, overflow = TextOverflow.Ellipsis)
                    }
                }
            }
        }
    }
}

/** Inline save-to-playlist panel (§ Now Playing › save panel). */
@Composable
fun SavePanel(state: AppState, ui: UiState, track: Track) {
    var showCreate by remember { mutableStateOf(false) }
    var newName by remember { mutableStateOf("") }

    Column(
        Modifier.fillMaxWidth().glass(14).heightIn(max = 240.dp).padding(12.dp),
        verticalArrangement = Arrangement.spacedBy(8.dp),
    ) {
        SectionLabel("◆ ZU PLAYLIST HINZUFÜGEN")
        Text("+ Neue Playlist erstellen", style = ps(9), color = Palette.Lilac,
            modifier = Modifier.clickable { newName = ""; showCreate = true })
        Column(Modifier.verticalScroll(rememberScrollState()), verticalArrangement = Arrangement.spacedBy(6.dp)) {
            state.allPlaylists.forEach { p ->
                val saved = (ui.playlistSongs[p.id] ?: emptyList()).contains(track.title)
                val scale by animateFloatAsState(if (saved) 1.1f else 1f, label = "save")
                Row(
                    Modifier.fillMaxWidth().clickable { state.toggleSave(track, p.id) },
                    verticalAlignment = Alignment.CenterVertically,
                ) {
                    Text(p.name, style = px(14, FontWeight.Normal), color = Palette.TextBody, modifier = Modifier.weight(1f))
                    Text(if (saved) "✓" else "＋", color = if (saved) Palette.Success else Palette.TextMuted,
                        modifier = Modifier.graphicsLayer { scaleX = scale; scaleY = scale })
                }
            }
        }
    }

    if (showCreate) {
        SimpleTextDialog(
            title = "NEUE PLAYLIST", value = newName, onValue = { newName = it },
            confirmLabel = "Erstellen",
            onConfirm = { state.createPlaylist(newName, seed = track); showCreate = false },
            onDismiss = { showCreate = false },
        )
    }
}
