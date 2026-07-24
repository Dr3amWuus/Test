package com.novasound.app

import java.util.Calendar

/**
 * Central brand strings. The app name is **not final** — change it here (and
 * `res/values/strings.xml` for the launcher label) to rename everywhere.
 */
object AppConfig {
    const val DISPLAY_NAME = "NOVA · SOUND"
    const val WORDMARK = "▶ NOVA · SOUND"

    /** Time-of-day greeting shown on Home. */
    val greeting: String
        get() = when (Calendar.getInstance().get(Calendar.HOUR_OF_DAY)) {
            in 5..10 -> "GUTEN MORGEN"
            in 11..16 -> "GUTEN TAG"
            in 17..22 -> "GUTEN ABEND"
            else -> "GUTE NACHT"
        }
}
