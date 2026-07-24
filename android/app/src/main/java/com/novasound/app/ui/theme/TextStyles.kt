package com.novasound.app.ui.theme

import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.TextUnit
import androidx.compose.ui.unit.em
import androidx.compose.ui.unit.sp

/** Press Start 2P — pixel headers / labels / badges / buttons. */
fun ps(size: Int, tracking: Double = 0.0) = TextStyle(
    fontFamily = PressStart, fontSize = size.sp, letterSpacing = tracking.em
)

/** VT323 — meta / numeric / terminal-like body. */
fun vt(size: Int) = TextStyle(fontFamily = VT323, fontSize = size.sp)

/** Pixelify Sans — titles / track names. */
fun px(size: Int, weight: FontWeight = FontWeight.Normal) = TextStyle(
    fontFamily = Pixelify, fontSize = size.sp, fontWeight = weight
)
