import Foundation

/// Abstraction over "where the music comes from". The demo implementation returns
/// the in-memory `DemoCatalog`; the production app swaps in a Jellyfin-backed
/// implementation (auth via `/Users/AuthenticateByName`, library browse,
/// transcoded/direct-play stream URLs) without touching the screens.
protocol MusicLibraryService {
    var tracks: [Track] { get }
    var radioPool: [Track] { get }
    var builtinPlaylists: [Playlist] { get }
    func seedSongs(for playlistID: String) -> [String]

    /// Fake in the demo (1.2s delayed success). Real impl performs Jellyfin auth.
    func connect(url: String, user: String, password: String) async throws
    var isConnected: Bool { get }
}

/// Prototype-parity implementation: static demo data, fake connect.
final class DemoLibraryService: MusicLibraryService {
    private(set) var isConnected: Bool = true   // prototype starts "connected"

    var tracks: [Track] { DemoCatalog.tracks }
    var radioPool: [Track] { DemoCatalog.radioPool }
    var builtinPlaylists: [Playlist] { DemoCatalog.builtinPlaylists }
    func seedSongs(for playlistID: String) -> [String] {
        DemoCatalog.playlistSongs[playlistID] ?? []
    }

    func connect(url: String, user: String, password: String) async throws {
        // Fake 1.2s success — no real auth (see handoff § Jellyfin connect).
        try? await Task.sleep(nanoseconds: 1_200_000_000)
        isConnected = true
    }
}

// TODO(jellyfin): add `JellyfinLibraryService: MusicLibraryService` that talks to
// a real server. Keep the protocol surface identical so AppStore is unchanged.
