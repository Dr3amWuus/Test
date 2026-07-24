package com.novasound.app.ui.screens

import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.BasicTextField
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.LinearProgressIndicator
import androidx.compose.material3.Text
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.SolidColor
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.TextUnit
import androidx.compose.ui.unit.TextUnitType
import androidx.compose.ui.unit.dp
import androidx.compose.ui.window.Dialog
import com.novasound.app.model.Source
import com.novasound.app.state.AppState
import com.novasound.app.state.UiState
import com.novasound.app.ui.components.*
import com.novasound.app.ui.theme.*

/** Quellen (§ Screens › Sources). Jellyfin connect is still the fake 1.2s success. */
@Composable
fun SourcesScreen(state: AppState, ui: UiState) {
    var showConnect by remember { mutableStateOf(false) }
    LaunchedEffect(ui.jfConnecting) { if (!ui.jfConnecting && ui.jfConnected) showConnect = false }

    Column(Modifier.fillMaxSize()) {
        SubScreenHeader(state, "QUELLEN")
        Column(
            Modifier.fillMaxSize().verticalScroll(rememberScrollState()).padding(horizontal = 14.dp, vertical = 12.dp),
            verticalArrangement = Arrangement.spacedBy(14.dp),
        ) {
            // Jellyfin card
            Column(Modifier.fillMaxWidth().glass().padding(14.dp), verticalArrangement = Arrangement.spacedBy(10.dp)) {
                Row(Modifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically) {
                    Text("Wohnzimmer-Server", style = px(16, FontWeight.SemiBold), color = Color.White, modifier = Modifier.weight(1f))
                    Text("HAUPT-ANBIETER", style = ps(7), color = Palette.Teal,
                        modifier = Modifier.border(1.dp, Palette.Teal.copy(alpha = 0.5f), CircleShape).padding(horizontal = 7.dp, vertical = 4.dp))
                }
                Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(7.dp)) {
                    PulsingDot(); Text(ui.jfUrl, style = vt(15), color = Palette.TextMuted)
                }
                Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                    StatChip("8.412", "Songs", Modifier.weight(1f)); StatChip("642", "Alben", Modifier.weight(1f)); StatChip("FLAC", "Qualität", Modifier.weight(1f))
                }
                Row(horizontalArrangement = Arrangement.spacedBy(10.dp), verticalAlignment = Alignment.CenterVertically) {
                    Box(Modifier.accentPill().clickable {}.padding(horizontal = 12.dp, vertical = 10.dp)) {
                        Text("BIBLIOTHEK SCANNEN", style = ps(8), color = Color.White)
                    }
                    Box(Modifier.size(width = 40.dp, height = 38.dp).glass(10).clickable { showConnect = true }, contentAlignment = Alignment.Center) {
                        Text("⚙", color = Color.White, style = TextStyle(fontSize = TextUnit(16f, TextUnitType.Sp)))
                    }
                }
                Text("Zuletzt synchronisiert: vor 12 Min", style = vt(13), color = Palette.TextMuted)
            }

            // Local card
            Column(Modifier.fillMaxWidth().glass().padding(14.dp), verticalArrangement = Arrangement.spacedBy(10.dp)) {
                Row(Modifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically) {
                    Text("📱 Dieses Gerät", style = px(16, FontWeight.SemiBold), color = Color.White, modifier = Modifier.weight(1f))
                    SourceTag(Source.LOCAL)
                }
                Text("18,2 GB von 64 GB belegt", style = vt(15), color = Palette.TextMuted)
                LinearProgressIndicator(progress = { 18.2f / 64f }, color = Palette.Amber, modifier = Modifier.fillMaxWidth())
            }

            // Health card
            Column(Modifier.fillMaxWidth().glass().padding(14.dp), verticalArrangement = Arrangement.spacedBy(10.dp)) {
                SectionLabel("◆ BIBLIOTHEKS-GESUNDHEIT")
                Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                    StatChip("${ui.health.dupes}", "Duplikate", Modifier.weight(1f))
                    StatChip("${ui.health.missingMeta}", "Fehlende Tags", Modifier.weight(1f))
                    StatChip("${ui.health.lowBitrate}", "Niedrige Bitrate", Modifier.weight(1f))
                }
                Box(Modifier.fillMaxWidth().accentPill().clickable { state.startHealthScan() }.padding(vertical = 12.dp), contentAlignment = Alignment.Center) {
                    Text(if (ui.health.scanning) "SCANNE…" else "SCAN STARTEN", style = ps(9), color = Color.White)
                }
                Text(ui.health.status, style = vt(13), color = Palette.TextMuted)
            }
            Spacer(Modifier.height(12.dp))
        }
    }

    if (showConnect) {
        Dialog(onDismissRequest = { showConnect = false }) {
            Column(Modifier.fillMaxWidth().glass(16).padding(20.dp), verticalArrangement = Arrangement.spacedBy(12.dp)) {
                Text("JELLYFIN VERBINDEN", style = ps(11), color = Color.White)
                ConnectField("Server-URL", ui.jfUrl) { state.setJfField(url = it) }
                ConnectField("Benutzername", ui.jfUser) { state.setJfField(user = it) }
                ConnectField("Passwort", ui.jfPass) { state.setJfField(pass = it) }
                Box(Modifier.fillMaxWidth().accentPill().clickable { state.connectJellyfin() }.padding(vertical = 13.dp), contentAlignment = Alignment.Center) {
                    Text(if (ui.jfConnecting) "Verbinde…" else "Verbinden", style = ps(10), color = Color.White)
                }
                Text("Demo: verbindet immer nach 1,2 s. Echte Jellyfin-Auth folgt.", style = vt(12), color = Palette.TextMuted)
            }
        }
    }
}

@Composable
private fun StatChip(value: String, label: String, modifier: Modifier = Modifier) {
    Column(
        modifier.clip(RoundedCornerShape(10.dp)).background(Palette.GlassFill).padding(vertical = 10.dp),
        horizontalAlignment = Alignment.CenterHorizontally, verticalArrangement = Arrangement.spacedBy(3.dp),
    ) {
        Text(value, style = ps(11), color = Color.White)
        Text(label, style = vt(12), color = Palette.TextMuted)
    }
}

@Composable
private fun ConnectField(hint: String, value: String, onChange: (String) -> Unit) {
    Box(Modifier.fillMaxWidth().glass(10).padding(12.dp)) {
        if (value.isEmpty()) Text(hint, style = vt(17), color = Palette.TextMuted)
        BasicTextField(
            value = value, onValueChange = onChange, singleLine = true,
            textStyle = TextStyle(fontFamily = VT323, fontSize = TextUnit(17f, TextUnitType.Sp), color = Color.White),
            cursorBrush = SolidColor(Palette.Primary), modifier = Modifier.fillMaxWidth(),
        )
    }
}
