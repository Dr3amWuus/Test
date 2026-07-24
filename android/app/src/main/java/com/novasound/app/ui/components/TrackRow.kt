package com.novasound.app.ui.components

import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.*
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.graphicsLayer
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import com.novasound.app.model.Track
import com.novasound.app.state.AppState
import com.novasound.app.ui.theme.*

/** Standard glass list row: cover, title, artist + source, optional trailing. */
@Composable
fun TrackRow(
    track: Track,
    artSize: Int = 48,
    onTap: () -> Unit,
    trailing: (@Composable () -> Unit)? = null,
) {
    Row(
        Modifier
            .fillMaxWidth()
            .glass(12)
            .clickable(onClick = onTap)
            .padding(horizontal = 12.dp, vertical = 9.dp),
        verticalAlignment = Alignment.CenterVertically,
        horizontalArrangement = Arrangement.spacedBy(11.dp),
    ) {
        CoverArt(track.coverKey, size = artSize)
        Column(Modifier.weight(1f)) {
            Text(track.title, style = px(15, FontWeight.SemiBold), color = Palette.TextBody, maxLines = 1, overflow = TextOverflow.Ellipsis)
            Row(horizontalArrangement = Arrangement.spacedBy(6.dp), verticalAlignment = Alignment.CenterVertically) {
                Text(track.artist, style = vt(15), color = Palette.TextMuted, maxLines = 1)
                SourceTag(track.source)
            }
        }
        trailing?.invoke()
    }
}

/** Playlist list row (collage + name + count + source). */
@Composable
fun PlaylistRow(state: AppState, playlistId: String, onTap: () -> Unit) {
    val pl = state.playlist(playlistId) ?: return
    Row(
        Modifier
            .fillMaxWidth()
            .glass(12)
            .clickable(onClick = onTap)
            .padding(horizontal = 12.dp, vertical = 9.dp),
        verticalAlignment = Alignment.CenterVertically,
        horizontalArrangement = Arrangement.spacedBy(11.dp),
    ) {
        CollageArt(state.playlistCollageKeys(pl.id), size = 48)
        Column(Modifier.weight(1f)) {
            Text(pl.name, style = px(15, FontWeight.SemiBold), color = Palette.TextBody, maxLines = 1, overflow = TextOverflow.Ellipsis)
            Row(horizontalArrangement = Arrangement.spacedBy(6.dp), verticalAlignment = Alignment.CenterVertically) {
                Text("${state.songsIn(pl.id).size} Songs", style = vt(14), color = Palette.TextMuted)
                SourceTag(pl.source)
            }
        }
    }
}

/** Download toggle glyph: ⇩ → ✓ with a brief scale pulse. */
@Composable
fun DownloadGlyph(state: AppState, title: String, pulse: String?) {
    val downloaded = state.isDownloaded(title)
    val scale by androidx.compose.animation.core.animateFloatAsState(
        if (pulse == title) 1.35f else 1f, label = "dlpulse",
    )
    Text(
        if (downloaded) "✓" else "⇩",
        style = androidx.compose.ui.text.TextStyle(
            fontSize = androidx.compose.ui.unit.TextUnit(16f, androidx.compose.ui.unit.TextUnitType.Sp)
        ),
        color = if (downloaded) Palette.Success else Palette.TextMuted,
        modifier = Modifier
            .graphicsLayer { scaleX = scale; scaleY = scale }
            .clickable { state.toggleDownload(title) },
    )
}
