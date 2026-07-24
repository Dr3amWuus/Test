import Foundation

/// Where a track / playlist comes from.
enum Source: String, Codable, Hashable {
    case jellyfin = "JELLYFIN"
    case local    = "LOKAL"

    /// Prototype used "Jellyfin" / "Lokal" as the raw seed values.
    init(seed: String) { self = (seed == "Jellyfin") ? .jellyfin : .local }
    var label: String { rawValue }
}

/// A playable track. `coverKey` selects a gradient from `CoverPalette`.
struct Track: Identifiable, Hashable {
    let id = UUID()
    let title: String
    let artist: String
    let genre: String
    let coverKey: Character
    let initial: String
    let duration: String          // display string, e.g. "3:42"
    let source: Source
    let audioURL: URL?            // demo stream; nil for radio-pool filler

    static func == (l: Track, r: Track) -> Bool { l.title == r.title }
    func hash(into h: inout Hasher) { h.combine(title) }
}

/// A playlist (built-in or user-created). Tracks are referenced by title,
/// matching the prototype's `playlistSongs` map.
struct Playlist: Identifiable, Hashable {
    let id: String
    var name: String
    var initial: String
    var coverKey: Character
    var source: Source

    static func == (l: Playlist, r: Playlist) -> Bool { l.id == r.id }
    func hash(into h: inout Hasher) { h.combine(id) }
}

/// Algorithmic "mix" tile on Home.
struct Mix: Identifiable {
    let id = UUID()
    let name: String
    let subtitle: String
    let pickIndexes: [Int]        // indexes into the catalog for collage + seed
}

enum RepeatMode { case off, all, one }

/// Which visualization the Now Playing screen shows (design-time prop).
enum PlayerConcept: String, CaseIterable {
    case vinyl = "Vinyl"
    case cassette = "Kassette"
    case card = "Albumkarte"
}

/// Equalizer state (§ Equalizer).
struct EQState {
    var enabled: Bool = true
    var preset: String = "Retro"
    var bands: [Int] = [5, 3, 0, -2, -1, 2, 4, 6]   // 8 bands, -12…+12 dB
}

/// Library health card counters (§ Sources).
struct LibraryHealth {
    var dupes: Int = 14
    var missingMeta: Int = 37
    var lowBitrate: Int = 8
    var scanning: Bool = false
    var status: String = "Zuletzt gescannt vor 3 Tagen"
}

/// Top-level navigation destinations (single stack, see AppStore).
enum Screen: Hashable {
    case home, search, radio, library
    case sources, playlist, settings, equalizer
}

enum LibraryTab: String, CaseIterable {
    case playlists = "PLAYLISTS"
    case songs = "SONGS"
    case verlauf = "VERLAUF"
    case downloads = "DOWNLOADS"
}
