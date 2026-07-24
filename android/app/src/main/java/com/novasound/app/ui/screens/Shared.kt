package com.novasound.app.ui.screens

import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.BasicTextField
import androidx.compose.ui.draw.clip
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.SolidColor
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.unit.TextUnit
import androidx.compose.ui.unit.TextUnitType
import androidx.compose.ui.unit.dp
import androidx.compose.ui.window.Dialog
import com.novasound.app.state.AppState
import com.novasound.app.ui.components.accentPill
import com.novasound.app.ui.components.glass
import com.novasound.app.ui.theme.*

/** Back button + pixel title, used by nested screens (§ back stack). */
@Composable
fun SubScreenHeader(state: AppState, title: String) {
    Row(
        Modifier.fillMaxWidth().padding(horizontal = 14.dp, vertical = 10.dp),
        verticalAlignment = Alignment.CenterVertically,
        horizontalArrangement = Arrangement.spacedBy(12.dp),
    ) {
        Box(
            Modifier.size(40.dp).glass(10).clickable { state.back() },
            contentAlignment = Alignment.Center,
        ) { Text("‹", style = ps(16), color = Color.White) }
        Text(title, style = ps(15), color = Color.White)
    }
}

/** Simple centered text-input dialog (Create Playlist / rename). */
@Composable
fun SimpleTextDialog(
    title: String,
    value: String,
    onValue: (String) -> Unit,
    confirmLabel: String,
    onConfirm: () -> Unit,
    onDismiss: () -> Unit,
) {
    Dialog(onDismissRequest = onDismiss) {
        Column(
            Modifier.fillMaxWidth().glass(16).padding(20.dp),
            verticalArrangement = Arrangement.spacedBy(16.dp),
        ) {
            Text(title, style = ps(12), color = Color.White)
            Box(Modifier.fillMaxWidth().glass(10).padding(12.dp)) {
                BasicTextField(
                    value = value, onValueChange = onValue, singleLine = true,
                    textStyle = TextStyle(fontFamily = VT323, fontSize = TextUnit(18f, TextUnitType.Sp), color = Color.White),
                    cursorBrush = SolidColor(Palette.Primary),
                    modifier = Modifier.fillMaxWidth(),
                )
            }
            Box(
                Modifier.fillMaxWidth().accentPill().clickable(onClick = onConfirm).padding(vertical = 13.dp),
                contentAlignment = Alignment.Center,
            ) { Text(confirmLabel, style = ps(10), color = Color.White) }
        }
    }
}

/** iOS-style pill toggle. */
@Composable
fun PillToggle(checked: Boolean, onToggle: () -> Unit) {
    val trackBrush = if (checked) Palette.AccentGradient
        else SolidColor(Color.White.copy(alpha = 0.12f))
    Box(
        Modifier
            .size(width = 46.dp, height = 26.dp)
            .clip(RoundedCornerShape(50))
            .background(trackBrush)
            .clickable(onClick = onToggle)
            .padding(3.dp),
        contentAlignment = if (checked) Alignment.CenterEnd else Alignment.CenterStart,
    ) {
        Box(Modifier.size(20.dp).clip(RoundedCornerShape(50)).background(Color.White))
    }
}
