import Foundation
import SwiftUI
import Combine

/// The whole app's observable state + logic, mirroring the prototype's state
/// shape and behaviour (§ Interactions & Behavior, § State Management). One store,
/// injected as an `@EnvironmentObject`.
@MainActor
final class AppStore: ObservableObject {

    // MARK: Services / engine
    let library: MusicLibraryService
    let engine = PlaybackEngine()

    // MARK: Navigation (single-slot back pointer, per the handoff)
    @Published var screen: Screen = .home
    @Published var prevScreen: Screen = .home
    @Published var openPlaylistID: String = "p1"
    @Published var showNowPlaying: Bool = false     // full-screen sheet

    // MARK: Playback
    @Published var current: Track?
    @Published var queue: [Track] = []
    @Published var queueIndex: Int = 0
    @Published var origQueue: [Track] = []
    @Published var shuffle: Bool = false
    @Published var repeatMode: RepeatMode = .off
    @Published var playerConcept: PlayerConcept = .vinyl

    // MARK: Library / history
    @Published var history: [String] = []            // titles, most-recent first
    @Published var playCounts: [String: Int] = [:]
    @Published var plPlayCounts: [String: Int] = [:]
    @Published var libTab: LibraryTab = .playlists

    // MARK: Playlists
    @Published var customPlaylists: [Playlist] = []
    @Published var playlistSongs: [String: [String]] = DemoCatalog.playlistSongs

    // MARK: Search
    @Published var searchQuery: String = ""
    @Published var searchHistory: [String] = []

    // MARK: Downloads (in-memory flag map, no real I/O yet)
    @Published var downloads: [String: Bool] = [:]
    @Published var downloadPulse: String?

    // MARK: EQ / settings
    @Published var eq = EQState()
    @Published var customEq: [Int]?
    @Published var quality: String = "FLAC"
    @Published var crossfade: Bool = true
    @Published var gapless: Bool = true

    // MARK: Sources / health / Jellyfin
    @Published var health = LibraryHealth()
    @Published var jfConnected: Bool = true
    @Published var jfConnecting: Bool = false
    @Published var jfURL: String = "jellyfin.local:8096"
    @Published var jfUser: String = ""
    @Published var jfPass: String = ""

    private var bag = Set<AnyCancellable>()
    private let customEqKey = "rm_customEq"

    // MARK: Init
    init(library: MusicLibraryService = DemoLibraryService()) {
        self.library = library
        self.customEq = loadCustomEqFromDisk()

        // When the engine finishes a track, advance per repeat mode.
        engine.onEnded = { [weak self] in self?.handleTrackEnded() }
        // Keep our published isPlaying mirror in sync for the UI.
        engine.$isPlaying.receive(on: RunLoop.main)
            .sink { [weak self] _ in self?.objectWillChange.send() }
            .store(in: &bag)
    }

    var isPlaying: Bool { engine.isPlaying }
    var catalog: [Track] { library.tracks }

    // MARK: - Navigation

    func go(_ target: Screen) { screen = target; prevScreen = .home }
    func push(_ target: Screen) { prevScreen = screen; screen = target }
    func openPlaylist(_ id: String) {
        bumpPlaylistCount(id)
        prevScreen = screen
        openPlaylistID = id
        screen = .playlist
    }
    /// Restores prevScreen then resets it to home — the "reset after use" rule
    /// that prevents a back-loop with a single-slot pointer.
    func back() { screen = prevScreen; prevScreen = .home }

    // MARK: - Playback

    /// Build a queue by rotating the catalog to start at `track`, then play.
    func play(_ track: Track) {
        let all = catalog
        let idx = all.firstIndex(of: track) ?? -1
        let rotated: [Track] = idx >= 0
            ? Array(all[idx...] + all[..<idx])
            : [track] + all
        playQueue(rotated, index: 0)
    }

    func playQueue(_ list: [Track], index: Int) {
        guard !list.isEmpty, list.indices.contains(index) else { return }
        queue = list
        queueIndex = index
        let t = list[index]
        current = t
        engine.load(t, autoplay: true)
        pushHistory(t)
    }

    func togglePlayPause() { engine.toggle() }

    func next() { step(1) }
    func prev() { step(-1) }

    private func step(_ dir: Int) {
        guard !queue.isEmpty else { return }
        let idx = ((queueIndex + dir) % queue.count + queue.count) % queue.count
        playQueue(queue, index: idx)
    }

    private func handleTrackEnded() {
        switch repeatMode {
        case .one:
            playQueue(queue, index: queueIndex)
        case .all:
            step(1)
        case .off:
            if queueIndex < queue.count - 1 {
                step(1)
            } else {
                engine.pause()
            }
        }
    }

    /// Shuffle randomises everything *after* the current item; unshuffle restores.
    func toggleShuffle() {
        if shuffle {
            let cur = queue.indices.contains(queueIndex) ? queue[queueIndex] : nil
            let orig = origQueue.isEmpty ? queue : origQueue
            let idx = max(0, orig.firstIndex(where: { $0 == cur }) ?? 0)
            queue = orig
            queueIndex = idx
            shuffle = false
        } else {
            origQueue = queue
            let before = Array(queue[...queueIndex])
            var after = Array(queue[(queueIndex + 1)...])
            after.shuffle()
            queue = before + after
            shuffle = true
        }
    }

    func cycleRepeat() {
        repeatMode = repeatMode == .off ? .all : repeatMode == .all ? .one : .off
    }

    /// Move a queued item (after the current index) to a new position.
    func moveQueueItem(from: Int, to: Int) {
        let base = queueIndex + 1
        let src = base + from, dst = base + to
        guard queue.indices.contains(src), dst >= base, dst <= queue.count else { return }
        let item = queue.remove(at: src)
        queue.insert(item, at: min(dst, queue.count))
    }

    // MARK: - Radio

    func addRadioToQueue() {
        let have = Set(queue.map { $0.title })
        let pool = (library.radioPool + catalog).filter { !have.contains($0.title) }
        let sameGenre = pool.filter { $0.genre == current?.genre }
        let rest = pool.filter { !sameGenre.contains($0) }
        let extra = Array((sameGenre + rest).prefix(3))
        guard !extra.isEmpty else { return }
        queue.append(contentsOf: extra)
    }

    // MARK: - History / counts

    private func pushHistory(_ t: Track) {
        history.removeAll { $0 == t.title }
        history.insert(t.title, at: 0)
        history = Array(history.prefix(20))
        playCounts[t.title, default: 0] += 1
    }

    private func bumpPlaylistCount(_ id: String) {
        plPlayCounts[id, default: 0] += 1
    }

    // MARK: - Search

    func recordSearch(_ raw: String? = nil) {
        let q = (raw ?? searchQuery).trimmingCharacters(in: .whitespaces)
        guard !q.isEmpty else { return }
        searchHistory.removeAll { $0.lowercased() == q.lowercased() }
        searchHistory.insert(q, at: 0)
        searchHistory = Array(searchHistory.prefix(6))
    }

    func removeSearchHistory(_ q: String) { searchHistory.removeAll { $0 == q } }
    func clearSearch() { searchQuery = "" }

    // MARK: - Playlists

    var allPlaylists: [Playlist] { customPlaylists + library.builtinPlaylists }

    func playlist(_ id: String) -> Playlist? { allPlaylists.first { $0.id == id } }

    func songs(in playlistID: String) -> [Track] {
        (playlistSongs[playlistID] ?? []).compactMap { title in
            catalog.first { $0.title == title }
        }
    }

    private let colorRotation: [Character] = ["a", "b", "c", "d", "e", "f", "g", "h"]

    @discardableResult
    func createPlaylist(name: String, seed: Track? = nil) -> Playlist? {
        let trimmed = name.trimmingCharacters(in: .whitespaces)
        guard !trimmed.isEmpty else { return nil }
        let key = colorRotation[customPlaylists.count % colorRotation.count]
        let id = "u\(UUID().uuidString.prefix(6))"
        let pl = Playlist(id: id, name: trimmed,
                          initial: String(trimmed.prefix(1)).uppercased(),
                          coverKey: key, source: .local)
        customPlaylists.insert(pl, at: 0)
        playlistSongs[id] = seed.map { [$0.title] } ?? []
        return pl
    }

    func isSaved(_ track: Track) -> Bool {
        playlistSongs.values.contains { $0.contains(track.title) }
    }

    func toggleSave(_ track: Track, in playlistID: String) {
        var list = playlistSongs[playlistID] ?? []
        if list.contains(track.title) { list.removeAll { $0 == track.title } }
        else { list.append(track.title) }
        playlistSongs[playlistID] = list
    }

    // MARK: - Downloads

    func toggleDownload(_ title: String) {
        if downloads[title] == true { downloads[title] = nil } else { downloads[title] = true }
        downloadPulse = title
        Task { try? await Task.sleep(nanoseconds: 400_000_000); downloadPulse = nil }
    }

    func downloadAll(in playlistID: String) {
        for t in playlistSongs[playlistID] ?? [] { downloads[t] = true }
    }

    var downloadedTracks: [Track] { catalog.filter { downloads[$0.title] == true } }
    var downloadsSizeLabel: String {
        String(format: "%.1f MB", Double(downloads.count) * 4.2)
    }

    // MARK: - EQ / settings

    func setPreset(_ name: String) {
        guard let p = DemoCatalog.eqPresets.first(where: { $0.name == name }) else { return }
        eq.preset = name
        eq.bands = p.bands
        // TODO(eq): wire to a real AVAudioUnitEQ node once native audio graph lands.
    }

    func setBand(_ index: Int, gain: Int) {
        guard eq.enabled, eq.bands.indices.contains(index) else { return }
        eq.bands[index] = max(-12, min(12, gain))
        eq.preset = "Manuell"
    }

    func toggleEQ() { eq.enabled.toggle() }

    func saveCustomEq() {
        customEq = eq.bands
        eq.preset = "Eigener EQ"
        UserDefaults.standard.set(eq.bands, forKey: customEqKey)
    }

    func loadCustomEq() {
        guard let c = customEq else { return }
        eq.preset = "Eigener EQ"
        eq.bands = c
    }

    private func loadCustomEqFromDisk() -> [Int]? {
        UserDefaults.standard.array(forKey: customEqKey) as? [Int]
    }

    // MARK: - Sources / Jellyfin / health

    func connectJellyfin() {
        guard !jfConnecting else { return }
        jfConnecting = true
        Task {
            try? await library.connect(url: jfURL, user: jfUser, password: jfPass)
            jfConnecting = false
            jfConnected = true
        }
    }

    func startHealthScan() {
        guard !health.scanning else { return }
        health.scanning = true
        health.status = "Analysiere 8.412 Songs…"
        Task {
            try? await Task.sleep(nanoseconds: 1_800_000_000)
            health.scanning = false
            health.dupes = max(0, health.dupes - 9)
            health.missingMeta = max(0, health.missingMeta - 14)
            health.status = "Scan abgeschlossen · gerade eben"
        }
    }

    // MARK: - Home derived data

    /// Quick Picks: 2 top songs (by play count) + 4 top playlists (by play count).
    var quickPicks: [QuickPick] {
        let songs = catalog.sorted { (playCounts[$0.title] ?? 0) > (playCounts[$1.title] ?? 0) }
        let pls = allPlaylists.sorted { (plPlayCounts[$0.id] ?? 0) > (plPlayCounts[$1.id] ?? 0) }
        var out: [QuickPick] = songs.prefix(2).map { .song($0) }
        out += pls.prefix(4).map { .playlist($0) }
        return out
    }

    /// Recently played (or the catalog head before anything has played).
    var recent: [Track] {
        let mapped = history.compactMap { title in catalog.first { $0.title == title } }
        return Array((mapped.isEmpty ? catalog : mapped).prefix(4))
    }

    func mixCollageKeys(_ mix: Mix) -> [Character] {
        mix.pickIndexes.map { catalog[$0 % catalog.count].coverKey }
    }
    func mixSeed(_ mix: Mix) -> Track { catalog[mix.pickIndexes[0] % catalog.count] }

    /// Collage keys for a playlist (first 4 member covers, padded).
    func playlistCollageKeys(_ id: String) -> [Character] {
        let keys = songs(in: id).prefix(4).map { $0.coverKey }
        let pad = catalog.map { $0.coverKey }
        return Array((keys + pad).prefix(4))
    }
}

/// A Home Quick-Pick tile is either a song or a playlist.
enum QuickPick: Identifiable {
    case song(Track)
    case playlist(Playlist)
    var id: String {
        switch self {
        case .song(let t): return "s-\(t.title)"
        case .playlist(let p): return "p-\(p.id)"
        }
    }
}
