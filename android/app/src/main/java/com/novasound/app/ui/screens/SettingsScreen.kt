package com.novasound.app.ui.screens

import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import com.novasound.app.data.DemoCatalog
import com.novasound.app.model.Screen
import com.novasound.app.state.AppState
import com.novasound.app.state.UiState
import com.novasound.app.ui.components.*
import com.novasound.app.ui.theme.*

/** Einstellungen (§ Screens › Settings). */
@Composable
fun SettingsScreen(state: AppState, ui: UiState) {
    Column(Modifier.fillMaxSize()) {
        SubScreenHeader(state, "EINSTELLUNGEN")
        Column(
            Modifier.fillMaxSize().verticalScroll(rememberScrollState()).padding(horizontal = 14.dp, vertical = 12.dp),
            verticalArrangement = Arrangement.spacedBy(16.dp),
        ) {
            SectionLabel("◆ AUDIO")
            Column(Modifier.fillMaxWidth().glass()) {
                Row(
                    Modifier.fillMaxWidth().clickable { state.push(Screen.EQUALIZER) }.padding(14.dp),
                    verticalAlignment = Alignment.CenterVertically,
                ) {
                    Text("Equalizer", style = px(15, FontWeight.SemiBold), color = Palette.TextBody, modifier = Modifier.weight(1f))
                    Text("${ui.eq.preset} ›", style = vt(15), color = Palette.Lilac)
                }
                HorizontalDivider(color = Palette.GlassBorder)
                Row(Modifier.fillMaxWidth().padding(14.dp), verticalAlignment = Alignment.CenterVertically) {
                    Text("Audio-Qualität", style = px(15, FontWeight.SemiBold), color = Palette.TextBody, modifier = Modifier.weight(1f))
                    Row(horizontalArrangement = Arrangement.spacedBy(6.dp)) {
                        DemoCatalog.qualityOptions.forEach { q ->
                            Box(Modifier.clickable { state.setQuality(q) }) { Chip(q, ui.quality == q) }
                        }
                    }
                }
                HorizontalDivider(color = Palette.GlassBorder)
                ToggleRow("Crossfade", ui.crossfade) { state.toggleCrossfade() }
                HorizontalDivider(color = Palette.GlassBorder)
                ToggleRow("Gapless-Wiedergabe", ui.gapless) { state.toggleGapless() }
            }

            SectionLabel("◆ APP")
            Row(Modifier.fillMaxWidth().glass().padding(14.dp), verticalAlignment = Alignment.CenterVertically) {
                Text("Version", style = px(15, FontWeight.SemiBold), color = Palette.TextBody, modifier = Modifier.weight(1f))
                Text("0.1.0 (Demo)", style = vt(15), color = Palette.TextMuted)
            }
        }
    }
}

@Composable
private fun ToggleRow(label: String, checked: Boolean, onToggle: () -> Unit) {
    Row(Modifier.fillMaxWidth().padding(14.dp), verticalAlignment = Alignment.CenterVertically) {
        Text(label, style = px(15, FontWeight.SemiBold), color = Palette.TextBody, modifier = Modifier.weight(1f))
        PillToggle(checked, onToggle)
    }
}
