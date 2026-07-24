package com.novasound.app.ui.screens

import androidx.compose.animation.core.*
import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.Text
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.unit.dp
import com.novasound.app.data.DemoCatalog
import com.novasound.app.state.AppState
import com.novasound.app.state.UiState
import com.novasound.app.ui.components.*
import com.novasound.app.ui.theme.*

/** Radio (§ Screens › Radio). Reachable via the Now Playing "Radio" action. */
@OptIn(androidx.compose.foundation.layout.ExperimentalLayoutApi::class)
@Composable
fun RadioScreen(state: AppState, ui: UiState) {
    val seed = DemoCatalog.tracks[2]
    val chips = listOf("♥ Meine Favoriten", "⚡ Energie-Boost", "☾ Einschlafen", "◉ Nur Server", "⟳ Ähnlich zu heute")

    Column(
        Modifier.fillMaxSize().verticalScroll(rememberScrollState()).padding(horizontal = 14.dp),
        verticalArrangement = Arrangement.spacedBy(16.dp),
    ) {
        Text("RADIO", style = ps(17), color = Color.White, modifier = Modifier.padding(top = 10.dp))

        Box(
            Modifier.fillMaxWidth().height(180.dp).clip(RoundedCornerShape(18.dp)).background(CoverPalette.brush(seed.coverKey)),
            contentAlignment = Alignment.BottomStart,
        ) {
            Row(Modifier.fillMaxWidth().padding(16.dp), verticalAlignment = Alignment.Bottom) {
                Column(Modifier.weight(1f), verticalArrangement = Arrangement.spacedBy(6.dp)) {
                    Text("SEED-TRACK", style = ps(8), color = Color.White.copy(alpha = 0.8f))
                    Text(seed.title.uppercase(), style = ps(14), color = Color.White)
                    Text(seed.artist, style = vt(16), color = Color.White.copy(alpha = 0.9f))
                }
                EqBars()
            }
        }

        Box(Modifier.fillMaxWidth().accentPill().clickable { state.play(seed) }.padding(vertical = 14.dp), contentAlignment = Alignment.Center) {
            Text("RADIO STARTEN", style = ps(10), color = Color.White)
        }

        SectionLabel("◆ GENERIERTE QUEUE")
        state.catalog.subList(1, 6).forEachIndexed { i, t ->
            Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(11.dp)) {
                Text("${i + 1}", style = vt(15), color = Palette.TextMuted, modifier = Modifier.width(20.dp))
                Box(Modifier.weight(1f)) { TrackRow(t, onTap = { state.play(t) }) }
            }
        }

        SectionLabel("◆ SCHNELL-RADIOS")
        FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp), verticalArrangement = Arrangement.spacedBy(8.dp)) {
            chips.forEach { Chip(it) }
        }
        Spacer(Modifier.height(12.dp))
    }
}

/** Animated 4-bar EQ visualization (§ Motion › rmeq). */
@Composable
fun EqBars() {
    val t = rememberInfiniteTransition(label = "eq")
    Row(verticalAlignment = Alignment.Bottom, horizontalArrangement = Arrangement.spacedBy(3.dp), modifier = Modifier.height(30.dp)) {
        repeat(4) { i ->
            val h by t.animateFloat(
                10f + i * 6, 26f - i * 4,
                infiniteRepeatable(tween(400 + i * 100), RepeatMode.Reverse), label = "b$i",
            )
            Box(Modifier.width(4.dp).height(h.dp).clip(RoundedCornerShape(50)).background(Color.White))
        }
    }
}
