import Foundation

/// The prototype's fake catalog, verbatim. Behind `MusicLibraryService` so the
/// real Jellyfin client can replace it without touching the UI.
enum DemoCatalog {

    private static func url(_ n: Int) -> URL? {
        URL(string: "https://www.soundhelix.com/examples/mp3/SoundHelix-Song-\(n).mp3")
    }

    /// Main catalog — the 8 tracks shown across Home/Search/Library.
    static let tracks: [Track] = [
        Track(title: "Neonlichter",    artist: "Die Kassetten",   genre: "Synth-Pop", coverKey: "g", initial: "N", duration: "3:42", source: .local,    audioURL: url(1)),
        Track(title: "Sommerregen",    artist: "Astra Groove",    genre: "Indie",     coverKey: "c", initial: "S", duration: "4:05", source: .jellyfin, audioURL: url(2)),
        Track(title: "Goldene Stunde", artist: "Velours",         genre: "Soul",      coverKey: "a", initial: "G", duration: "3:18", source: .jellyfin, audioURL: url(3)),
        Track(title: "Nachtbus",       artist: "Lo-Fi Kollektiv", genre: "Lo-Fi",     coverKey: "h", initial: "N", duration: "2:57", source: .local,    audioURL: url(4)),
        Track(title: "Karminrot",      artist: "Fauna & Flora",   genre: "Folk",      coverKey: "e", initial: "K", duration: "3:51", source: .jellyfin, audioURL: url(5)),
        Track(title: "Analog Träume",  artist: "Kassettendeck",   genre: "Synth-Pop", coverKey: "f", initial: "A", duration: "4:22", source: .local,    audioURL: url(1)),
        Track(title: "Bernstein",      artist: "Velours",         genre: "Soul",      coverKey: "b", initial: "B", duration: "3:09", source: .jellyfin, audioURL: url(2)),
        Track(title: "Weite Felder",   artist: "Astra Groove",    genre: "Indie",     coverKey: "d", initial: "W", duration: "5:01", source: .jellyfin, audioURL: url(3)),
    ]

    /// Extra tracks the Radio feature can pull from (no audio in the prototype).
    static let radioPool: [Track] = [
        Track(title: "Mondgrün",     artist: "Neue Sonne",  genre: "Soul",      coverKey: "a", initial: "M", duration: "3:33", source: .jellyfin, audioURL: url(4)),
        Track(title: "Kupferdraht",  artist: "Feldnebel",   genre: "Folk",      coverKey: "e", initial: "K", duration: "2:48", source: .jellyfin, audioURL: url(5)),
        Track(title: "Streifzug",    artist: "Nachtvogel",  genre: "Indie",     coverKey: "c", initial: "S", duration: "4:11", source: .jellyfin, audioURL: url(1)),
        Track(title: "Rostrot",      artist: "Synthwelle",  genre: "Synth-Pop", coverKey: "f", initial: "R", duration: "3:27", source: .local,    audioURL: url(2)),
        Track(title: "Weiche Wellen",artist: "Staubkorn",   genre: "Lo-Fi",     coverKey: "h", initial: "W", duration: "3:56", source: .local,    audioURL: url(3)),
    ]

    /// Built-in playlists (p1–p4).
    static let builtinPlaylists: [Playlist] = [
        Playlist(id: "p1", name: "Late Night Tapes", initial: "L", coverKey: "b", source: .local),
        Playlist(id: "p2", name: "Sonntagskaffee",   initial: "S", coverKey: "a", source: .jellyfin),
        Playlist(id: "p3", name: "Fokus & Filter",   initial: "F", coverKey: "h", source: .jellyfin),
        Playlist(id: "p4", name: "Roadtrip 76",      initial: "R", coverKey: "g", source: .local),
    ]

    /// Seed track membership per playlist (titles), from the prototype.
    static let playlistSongs: [String: [String]] = [
        "p1": ["Neonlichter", "Sommerregen", "Goldene Stunde", "Nachtbus", "Karminrot"],
        "p2": ["Analog Träume", "Bernstein", "Weite Felder"],
        "p3": ["Sommerregen", "Nachtbus", "Karminrot", "Bernstein", "Weite Felder"],
        "p4": ["Neonlichter", "Analog Träume", "Goldene Stunde"],
    ]

    /// Home "Deine Mixe" tiles.
    static let mixes: [Mix] = [
        Mix(name: "Mein Supermix", subtitle: "Alle Lieblinge",         pickIndexes: [0, 2, 4, 6]),
        Mix(name: "Entdecker-Mix", subtitle: "Neues für dich",         pickIndexes: [1, 3, 5, 7]),
        Mix(name: "80er-Mix",      subtitle: "Synths & Neon",          pickIndexes: [0, 5, 3, 1]),
        Mix(name: "Chill-Mix",     subtitle: "Runterkommen",           pickIndexes: [2, 7, 4, 6]),
        Mix(name: "Aufwach-Mix",   subtitle: "Guten Morgen",           pickIndexes: [3, 0, 6, 2]),
        Mix(name: "Zeitkapsel",    subtitle: "Vor 2 Jahren gehört",    pickIndexes: [4, 1, 7, 5]),
    ]

    /// 8 EQ presets (§ Equalizer).
    static let eqPresets: [(name: String, bands: [Int])] = [
        ("Flat",    [0, 0, 0, 0, 0, 0, 0, 0]),
        ("Retro",   [5, 3, 0, -2, -1, 2, 4, 6]),
        ("Bass",    [10, 8, 5, 2, 0, 0, 0, 0]),
        ("Vokal",   [-2, -1, 2, 5, 5, 3, 0, -1]),
        ("Elektro", [6, 5, 0, -3, -2, 3, 6, 8]),
        ("Akustik", [3, 2, 1, 3, 4, 3, 2, 3]),
    ]

    static let eqFrequencies = ["60", "150", "400", "1k", "2.5k", "6k", "10k", "16k"]

    static let qualityOptions = ["FLAC", "320", "256", "128"]
}
