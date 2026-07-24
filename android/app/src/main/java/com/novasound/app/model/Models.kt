package com.novasound.app.model

/** Where a track / playlist comes from. */
enum class Source(val label: String) {
    JELLYFIN("JELLYFIN"),
    LOCAL("LOKAL");

    companion object {
        fun fromSeed(seed: String) = if (seed == "Jellyfin") JELLYFIN else LOCAL
    }
}

/** A playable track. [coverKey] selects a gradient from CoverPalette (a–h). */
data class Track(
    val title: String,
    val artist: String,
    val genre: String,
    val coverKey: Char,
    val initial: String,
    val duration: String,          // display string e.g. "3:42"
    val source: Source,
    val audioUrl: String?,
)

/** A playlist (built-in or user-created). Membership is by track title. */
data class Playlist(
    val id: String,
    val name: String,
    val initial: String,
    val coverKey: Char,
    val source: Source,
)

/** Algorithmic "mix" tile on Home. */
data class Mix(
    val name: String,
    val subtitle: String,
    val pickIndexes: List<Int>,
)

enum class RepeatMode { OFF, ALL, ONE }

/** Which visualization the Now Playing screen shows (design-time prop). */
enum class PlayerConcept { VINYL, CASSETTE, CARD }

data class EqState(
    val enabled: Boolean = true,
    val preset: String = "Retro",
    val bands: List<Int> = listOf(5, 3, 0, -2, -1, 2, 4, 6),
)

data class LibraryHealth(
    val dupes: Int = 14,
    val missingMeta: Int = 37,
    val lowBitrate: Int = 8,
    val scanning: Boolean = false,
    val status: String = "Zuletzt gescannt vor 3 Tagen",
)

/** Top-level navigation destinations (single-slot back pointer in AppState). */
enum class Screen { HOME, SEARCH, RADIO, LIBRARY, SOURCES, PLAYLIST, SETTINGS, EQUALIZER }

enum class LibraryTab(val label: String) {
    PLAYLISTS("PLAYLISTS"), SONGS("SONGS"), VERLAUF("VERLAUF"), DOWNLOADS("DOWNLOADS")
}

/** A Home Quick-Pick tile is either a song or a playlist. */
sealed interface QuickPick {
    data class SongPick(val track: Track) : QuickPick
    data class PlaylistPick(val playlist: Playlist) : QuickPick
}
