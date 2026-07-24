package com.novasound.app.ui.screens

import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.gestures.detectVerticalDragGestures
import androidx.compose.foundation.gestures.detectTapGestures
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.alpha
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import com.novasound.app.data.DemoCatalog
import com.novasound.app.state.AppState
import com.novasound.app.state.UiState
import com.novasound.app.ui.components.*
import com.novasound.app.ui.theme.*

/** Equalizer (§ Screens › Equalizer). Visual-only for now — see ROADMAP for the
 *  real audio graph (Android Equalizer / AudioEffect on the ExoPlayer session). */
@OptIn(androidx.compose.foundation.layout.ExperimentalLayoutApi::class)
@Composable
fun EqualizerScreen(state: AppState, ui: UiState) {
    Column(Modifier.fillMaxSize()) {
        SubScreenHeader(state, "EQUALIZER")
        Column(
            Modifier.fillMaxSize().verticalScroll(rememberScrollState()).padding(horizontal = 14.dp, vertical = 12.dp),
            verticalArrangement = Arrangement.spacedBy(16.dp),
        ) {
            Row(Modifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically) {
                Text("Equalizer", style = px(16, FontWeight.SemiBold), color = Color.White, modifier = Modifier.weight(1f))
                PillToggle(ui.eq.enabled) { state.toggleEq() }
            }
            Text("Visuell in dieser Demo — echte DSP folgt.", style = vt(14), color = Palette.TextMuted)

            FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp), verticalArrangement = Arrangement.spacedBy(8.dp)) {
                DemoCatalog.eqPresets.forEach { (name, _) ->
                    Box(Modifier.clickable { state.setPreset(name) }) { Chip(name.uppercase(), ui.eq.preset == name) }
                }
                if (ui.customEq != null) {
                    Box(Modifier.clickable { state.loadCustomEq() }) { Chip("★ EIGENER EQ", ui.eq.preset == "Eigener EQ") }
                }
            }

            // 8-band slider rack
            Row(
                Modifier.fillMaxWidth().alpha(if (ui.eq.enabled) 1f else 0.4f).padding(vertical = 8.dp),
                horizontalArrangement = Arrangement.spacedBy(10.dp),
            ) {
                ui.eq.bands.forEachIndexed { i, gain ->
                    BandSlider(gain, DemoCatalog.eqFrequencies[i], enabled = ui.eq.enabled) { g -> state.setBand(i, g) }
                }
            }

            Box(Modifier.fillMaxWidth().accentPill().clickable { state.saveCustomEq() }.padding(vertical = 13.dp), contentAlignment = Alignment.Center) {
                Text("★ Als eigenen EQ speichern", style = ps(9), color = Color.White)
            }
        }
    }
}

@Composable
private fun RowScope.BandSlider(gain: Int, freq: String, enabled: Boolean, onGain: (Int) -> Unit) {
    Column(Modifier.weight(1f), horizontalAlignment = Alignment.CenterHorizontally, verticalArrangement = Arrangement.spacedBy(6.dp)) {
        Text("${if (gain > 0) "+" else ""}$gain", style = vt(13), color = Palette.Lilac)
        val trackHeight = 160.dp
        Box(
            Modifier
                .width(26.dp)
                .height(trackHeight)
                .clip(RoundedCornerShape(50))
                .background(Color.White.copy(alpha = 0.12f))
                .pointerInput(enabled) {
                    if (!enabled) return@pointerInput
                    detectVerticalDragGestures { change, _ ->
                        val pct = 1f - (change.position.y / size.height).coerceIn(0f, 1f)
                        onGain((pct * 24 - 12).toInt())
                    }
                }
                .pointerInput(enabled) {
                    if (!enabled) return@pointerInput
                    detectTapGestures { offset ->
                        val pct = 1f - (offset.y / size.height).coerceIn(0f, 1f)
                        onGain((pct * 24 - 12).toInt())
                    }
                },
            contentAlignment = Alignment.BottomCenter,
        ) {
            val frac = (gain + 12) / 24f
            Box(Modifier.fillMaxWidth().fillMaxHeight(frac).clip(RoundedCornerShape(50)).background(Palette.AccentGradient))
        }
        Text(freq, style = vt(12), color = Palette.TextMuted)
    }
}
