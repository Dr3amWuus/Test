package com.novasound.app.ui.theme

import androidx.compose.material3.Typography
import androidx.compose.runtime.Composable
import androidx.compose.ui.text.font.Font
import androidx.compose.ui.text.font.FontFamily
import com.novasound.app.R

/** The three pixel fonts (§ Visual Language › Fonts). */
val PressStart = FontFamily(Font(R.font.press_start_2p))
val VT323 = FontFamily(Font(R.font.vt323))
val Pixelify = FontFamily(Font(R.font.pixelify_sans))

@Composable
fun novaTypography(): Typography {
    // Screens use explicit TextStyle via the `ps/vt/px` helpers below; this base
    // just sets Pixelify as the default body family.
    return Typography(
        bodyLarge = androidx.compose.ui.text.TextStyle(fontFamily = Pixelify),
        bodyMedium = androidx.compose.ui.text.TextStyle(fontFamily = Pixelify),
    )
}
