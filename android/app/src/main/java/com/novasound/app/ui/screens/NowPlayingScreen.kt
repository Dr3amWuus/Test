package com.novasound.app.ui.screens

import androidx.compose.animation.core.*
import androidx.compose.foundation.Canvas
import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.gestures.detectHorizontalDragGestures
import androidx.compose.foundation.gestures.detectTapGestures
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.Text
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.draw.rotate
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.StrokeCap
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.TextUnit
import androidx.compose.ui.unit.TextUnitType
import androidx.compose.ui.unit.dp
import com.novasound.app.model.PlayerConcept
import com.novasound.app.model.RepeatMode
import com.novasound.app.model.Track
import com.novasound.app.state.AppState
import com.novasound.app.state.UiState
import com.novasound.app.ui.components.*
import com.novasound.app.ui.theme.*

/** Full-screen Now Playing (§ Now Playing). */
@Composable
fun NowPlayingScreen(state: AppState, ui: UiState) {
    val track = ui.current ?: return
    val isPlaying by state.playback.isPlaying.collectAsState()
    val pos by state.playback.positionMs.collectAsState()
    val dur by state.playback.durationMs.collectAsState()
    var showQueue by remember { mutableStateOf(false) }
    var showSave by remember { mutableStateOf(false) }

    Box(Modifier.fillMaxSize()) {
        AppBackground()
        Column(
            Modifier.fillMaxSize().padding(horizontal = 22.dp, vertical = 16.dp),
            horizontalAlignment = Alignment.CenterHorizontally,
            verticalArrangement = Arrangement.spacedBy(18.dp),
        ) {
            // Top bar
            Row(Modifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically) {
                Box(Modifier.size(44.dp).glass(12).clickable { state.setShowNowPlaying(false) }, contentAlignment = Alignment.Center) {
                    Text("▼", color = Color.White, style = TextStyle(fontSize = TextUnit(18f, TextUnitType.Sp)))
                }
                Column(Modifier.weight(1f), horizontalAlignment = Alignment.CenterHorizontally) {
                    Text("LÄUFT · ${track.source.label}", style = ps(7, 0.1), color = Palette.TextMuted)
                    Text("SUPERMIX", style = ps(11), color = Color.White)
                }
                Box(Modifier.size(44.dp).glass(12).clickable { state.addRadioToQueue(); showQueue = true }, contentAlignment = Alignment.Center) {
                    Text("📻", style = TextStyle(fontSize = TextUnit(16f, TextUnitType.Sp)))
                }
            }

            Spacer(Modifier.weight(1f))

            when (ui.playerConcept) {
                PlayerConcept.VINYL -> VinylConcept(track, isPlaying)
                PlayerConcept.CASSETTE -> CassetteConcept(track, isPlaying)
                PlayerConcept.CARD -> CardConcept(track)
            }

            Column(horizontalAlignment = Alignment.CenterHorizontally, verticalArrangement = Arrangement.spacedBy(6.dp)) {
                Text(track.title, style = ps(16), color = Color.White, textAlign = TextAlign.Center, maxLines = 2, overflow = TextOverflow.Ellipsis)
                Text(track.artist, style = vt(18), color = Palette.Lilac)
            }

            // Scrubber
            val progress = if (dur > 0) pos.toFloat() / dur else 0f
            Scrubber(progress) { frac -> state.playback.seekFraction(frac) }
            Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.SpaceBetween) {
                Text(fmt(pos), style = vt(14), color = Palette.TextMuted)
                Text(fmt(dur), style = vt(14), color = Palette.TextMuted)
            }

            // Transport
            Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(20.dp)) {
                GlyphButton("⤨", 20, if (ui.shuffle) Palette.Magenta else Color.White.copy(alpha = 0.75f)) { state.toggleShuffle() }
                GlyphButton("⏮", 24) { state.prev() }
                Box(
                    Modifier.size(76.dp).clip(CircleShape).background(Palette.AccentGradient).clickable { state.togglePlayPause() },
                    contentAlignment = Alignment.Center,
                ) { Text(if (isPlaying) "⏸" else "▶", color = Color.White, style = TextStyle(fontSize = TextUnit(30f, TextUnitType.Sp))) }
                GlyphButton("⏭", 24) { state.next() }
                RepeatButton(ui.repeatMode) { state.cycleRepeat() }
            }

            // Secondary row
            Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(12.dp)) {
                ToggleTile("LISTE", showQueue, Modifier.weight(1f)) { showQueue = !showQueue; if (showQueue) showSave = false }
                ToggleTile("SAVE", showSave, Modifier.weight(1f)) { showSave = !showSave; if (showSave) showQueue = false }
            }

            if (showQueue) QueuePanel(state, ui)
            if (showSave) SavePanel(state, ui, track)
            Spacer(Modifier.weight(1f))
        }
    }
}

@Composable
private fun ToggleTile(label: String, active: Boolean, modifier: Modifier, onClick: () -> Unit) {
    Box(
        modifier
            .clip(RoundedCornerShape(12.dp))
            .then(if (active) Modifier.background(Palette.AccentGradient) else Modifier.background(Palette.GlassFill))
            .clickable(onClick = onClick)
            .padding(vertical = 12.dp),
        contentAlignment = Alignment.Center,
    ) { Text(label, style = ps(9), color = if (active) Color.White else Palette.Lilac) }
}

@Composable
private fun RepeatButton(mode: RepeatMode, onClick: () -> Unit) {
    Box(contentAlignment = Alignment.TopEnd) {
        GlyphButton("↻", 20, if (mode == RepeatMode.OFF) Color.White.copy(alpha = 0.75f) else Palette.Magenta, onClick)
        if (mode == RepeatMode.ONE) Text("1", style = ps(7), color = Palette.Magenta)
    }
}

/** Scrubbable progress bar with a draggable thumb. */
@Composable
fun Scrubber(progress: Float, onSeek: (Float) -> Unit) {
    var width by remember { mutableStateOf(1f) }
    Box(
        Modifier
            .fillMaxWidth()
            .height(16.dp)
            .pointerInput(Unit) {
                detectHorizontalDragGestures { change, _ -> onSeek((change.position.x / size.width).coerceIn(0f, 1f)) }
            }
            .pointerInput(Unit) {
                detectTapGestures { offset -> onSeek((offset.x / size.width).coerceIn(0f, 1f)) }
            },
        contentAlignment = Alignment.CenterStart,
    ) {
        Box(Modifier.fillMaxWidth().height(5.dp).clip(RoundedCornerShape(50)).background(Color.White.copy(alpha = 0.14f)))
        Box(Modifier.fillMaxWidth(progress).height(5.dp).clip(RoundedCornerShape(50)).background(Palette.AccentGradient))
    }
}

// ---- Concept visuals ----

@Composable
private fun VinylConcept(track: Track, spinning: Boolean) {
    val rotation = rememberInfiniteTransition(label = "vinyl")
    val spin by rotation.animateFloat(
        0f, 360f, infiniteRepeatable(tween(4000, easing = LinearEasing), androidx.compose.animation.core.RepeatMode.Restart), label = "a",
    )
    val angle = if (spinning) spin else 0f

    Box(contentAlignment = Alignment.Center, modifier = Modifier.height(300.dp)) {
        Box(
            Modifier.size(260.dp).clip(CircleShape)
                .background(Brush.radialGradient(listOf(Color(0xFF1A1030), Color.Black)))
                .rotate(angle),
            contentAlignment = Alignment.Center,
        ) {
            Canvas(Modifier.size(240.dp)) {
                for (i in 1..5) drawCircle(Color.White.copy(alpha = 0.04f), radius = size.minDimension / 2 - i * 18, style = Stroke(1f))
            }
            CoverArt(track.coverKey, size = 120, corner = 60)
            Box(Modifier.size(12.dp).clip(CircleShape).background(Color.Black))
        }
    }
}

@Composable
private fun CassetteConcept(track: Track, spinning: Boolean) {
    val rot = rememberInfiniteTransition(label = "tape")
    val spin by rot.animateFloat(
        0f, 360f, infiniteRepeatable(tween(3000, easing = LinearEasing), androidx.compose.animation.core.RepeatMode.Restart), label = "t",
    )
    val angle = if (spinning) spin else 0f

    Box(Modifier.height(300.dp), contentAlignment = Alignment.Center) {
        Column(
            Modifier.size(width = 280.dp, height = 180.dp).clip(RoundedCornerShape(16.dp)).background(CoverPalette.brush(track.coverKey)),
            horizontalAlignment = Alignment.CenterHorizontally,
            verticalArrangement = Arrangement.Center,
        ) {
            Text("SIDE A", style = ps(9), color = Color.White.copy(alpha = 0.85f))
            Spacer(Modifier.height(14.dp))
            Row(horizontalArrangement = Arrangement.spacedBy(60.dp)) { Reel(angle); Reel(angle) }
        }
    }
}

@Composable
private fun Reel(angle: Float) {
    Box(Modifier.size(58.dp).clip(CircleShape).background(Color.Black.copy(alpha = 0.6f)).rotate(angle), contentAlignment = Alignment.Center) {
        Canvas(Modifier.size(44.dp)) {
            for (i in 0 until 6) {
                val a = Math.toRadians((i * 60).toDouble())
                val cx = size.width / 2; val cy = size.height / 2
                drawLine(
                    Color.White.copy(alpha = 0.5f),
                    Offset(cx, cy),
                    Offset(cx + (cx * 0.8f * Math.cos(a)).toFloat(), cy + (cy * 0.8f * Math.sin(a)).toFloat()),
                    strokeWidth = 3f, cap = StrokeCap.Round,
                )
            }
        }
    }
}

@Composable
private fun CardConcept(track: Track) {
    Box(Modifier.height(300.dp), contentAlignment = Alignment.Center) {
        Box(contentAlignment = Alignment.BottomEnd) {
            CoverArt(track.coverKey, size = 260, corner = 18)
            Box(Modifier.padding(12.dp).clip(RoundedCornerShape(50)).background(Color.Black.copy(alpha = 0.5f)).padding(horizontal = 8.dp, vertical = 4.dp)) {
                Text(track.duration, style = vt(15), color = Color.White)
            }
        }
    }
}

private fun fmt(ms: Long): String {
    if (ms <= 0) return "0:00"
    val s = ms / 1000
    return "${s / 60}:${(s % 60).toString().padStart(2, '0')}"
}
