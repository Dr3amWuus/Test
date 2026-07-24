package com.novasound.app.data

import com.novasound.app.model.Mix
import com.novasound.app.model.Playlist
import com.novasound.app.model.Source
import com.novasound.app.model.Track

/**
 * The prototype's fake catalog, verbatim. Behind [MusicLibraryService] so the
 * real Jellyfin client can replace it without touching the UI.
 */
object DemoCatalog {

    private fun url(n: Int) = "https://www.soundhelix.com/examples/mp3/SoundHelix-Song-$n.mp3"

    val tracks: List<Track> = listOf(
        Track("Neonlichter",    "Die Kassetten",   "Synth-Pop", 'g', "N", "3:42", Source.LOCAL,    url(1)),
        Track("Sommerregen",    "Astra Groove",    "Indie",     'c', "S", "4:05", Source.JELLYFIN, url(2)),
        Track("Goldene Stunde", "Velours",         "Soul",      'a', "G", "3:18", Source.JELLYFIN, url(3)),
        Track("Nachtbus",       "Lo-Fi Kollektiv", "Lo-Fi",     'h', "N", "2:57", Source.LOCAL,    url(4)),
        Track("Karminrot",      "Fauna & Flora",   "Folk",      'e', "K", "3:51", Source.JELLYFIN, url(5)),
        Track("Analog Träume",  "Kassettendeck",   "Synth-Pop", 'f', "A", "4:22", Source.LOCAL,    url(1)),
        Track("Bernstein",      "Velours",         "Soul",      'b', "B", "3:09", Source.JELLYFIN, url(2)),
        Track("Weite Felder",   "Astra Groove",    "Indie",     'd', "W", "5:01", Source.JELLYFIN, url(3)),
    )

    val radioPool: List<Track> = listOf(
        Track("Mondgrün",      "Neue Sonne", "Soul",      'a', "M", "3:33", Source.JELLYFIN, url(4)),
        Track("Kupferdraht",   "Feldnebel",  "Folk",      'e', "K", "2:48", Source.JELLYFIN, url(5)),
        Track("Streifzug",     "Nachtvogel", "Indie",     'c', "S", "4:11", Source.JELLYFIN, url(1)),
        Track("Rostrot",       "Synthwelle", "Synth-Pop", 'f', "R", "3:27", Source.LOCAL,    url(2)),
        Track("Weiche Wellen", "Staubkorn",  "Lo-Fi",     'h', "W", "3:56", Source.LOCAL,    url(3)),
    )

    val builtinPlaylists: List<Playlist> = listOf(
        Playlist("p1", "Late Night Tapes", "L", 'b', Source.LOCAL),
        Playlist("p2", "Sonntagskaffee",   "S", 'a', Source.JELLYFIN),
        Playlist("p3", "Fokus & Filter",   "F", 'h', Source.JELLYFIN),
        Playlist("p4", "Roadtrip 76",      "R", 'g', Source.LOCAL),
    )

    val playlistSongs: Map<String, List<String>> = mapOf(
        "p1" to listOf("Neonlichter", "Sommerregen", "Goldene Stunde", "Nachtbus", "Karminrot"),
        "p2" to listOf("Analog Träume", "Bernstein", "Weite Felder"),
        "p3" to listOf("Sommerregen", "Nachtbus", "Karminrot", "Bernstein", "Weite Felder"),
        "p4" to listOf("Neonlichter", "Analog Träume", "Goldene Stunde"),
    )

    val mixes: List<Mix> = listOf(
        Mix("Mein Supermix", "Alle Lieblinge",      listOf(0, 2, 4, 6)),
        Mix("Entdecker-Mix", "Neues für dich",      listOf(1, 3, 5, 7)),
        Mix("80er-Mix",      "Synths & Neon",       listOf(0, 5, 3, 1)),
        Mix("Chill-Mix",     "Runterkommen",        listOf(2, 7, 4, 6)),
        Mix("Aufwach-Mix",   "Guten Morgen",        listOf(3, 0, 6, 2)),
        Mix("Zeitkapsel",    "Vor 2 Jahren gehört", listOf(4, 1, 7, 5)),
    )

    val eqPresets: List<Pair<String, List<Int>>> = listOf(
        "Flat"    to listOf(0, 0, 0, 0, 0, 0, 0, 0),
        "Retro"   to listOf(5, 3, 0, -2, -1, 2, 4, 6),
        "Bass"    to listOf(10, 8, 5, 2, 0, 0, 0, 0),
        "Vokal"   to listOf(-2, -1, 2, 5, 5, 3, 0, -1),
        "Elektro" to listOf(6, 5, 0, -3, -2, 3, 6, 8),
        "Akustik" to listOf(3, 2, 1, 3, 4, 3, 2, 3),
    )

    val eqFrequencies = listOf("60", "150", "400", "1k", "2.5k", "6k", "10k", "16k")
    val qualityOptions = listOf("FLAC", "320", "256", "128")
}
