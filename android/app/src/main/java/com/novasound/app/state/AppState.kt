package com.novasound.app.state

import android.app.Application
import androidx.lifecycle.AndroidViewModel
import androidx.lifecycle.viewModelScope
import com.novasound.app.data.DemoCatalog
import com.novasound.app.data.DemoLibraryService
import com.novasound.app.data.MusicLibraryService
import com.novasound.app.model.*
import com.novasound.app.playback.PlaybackController
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.launch

/**
 * The whole app's state + logic, mirroring the prototype's state shape and
 * behaviour (§ Interactions & Behavior, § State Management). Compose observes the
 * [ui] StateFlow; playback progress is observed from [playback] directly.
 */
class AppState(app: Application) : AndroidViewModel(app) {

    private val library: MusicLibraryService = DemoLibraryService()
    val playback = PlaybackController(app.applicationContext, viewModelScope)

    private val _ui = MutableStateFlow(UiState())
    val ui: StateFlow<UiState> = _ui
    private fun update(block: (UiState) -> UiState) { _ui.value = block(_ui.value) }

    val catalog: List<Track> get() = library.tracks

    init {
        playback.onEnded = { handleTrackEnded() }
    }

    // ---- Navigation (single-slot back pointer) ----
    fun go(target: Screen) = update { it.copy(screen = target, prevScreen = Screen.HOME) }
    fun push(target: Screen) = update { it.copy(prevScreen = it.screen, screen = target) }
    fun openPlaylist(id: String) = update {
        it.copy(
            prevScreen = it.screen, screen = Screen.PLAYLIST, openPlaylistId = id,
            plPlayCounts = it.plPlayCounts + (id to (it.plPlayCounts[id] ?: 0) + 1),
        )
    }
    /** Restore prevScreen then reset it to HOME — the "reset after use" rule. */
    fun back() = update { it.copy(screen = it.prevScreen, prevScreen = Screen.HOME) }
    fun setShowNowPlaying(show: Boolean) = update { it.copy(showNowPlaying = show) }

    // ---- Playback ----
    fun play(track: Track) {
        val all = catalog
        val idx = all.indexOfFirst { it.title == track.title }
        val rotated = if (idx >= 0) all.drop(idx) + all.take(idx) else listOf(track) + all
        playQueue(rotated, 0)
    }

    private fun playQueue(list: List<Track>, index: Int) {
        if (list.isEmpty() || index !in list.indices) return
        val t = list[index]
        update {
            it.copy(
                queue = list, queueIndex = index, current = t,
                history = (listOf(t.title) + it.history.filter { h -> h != t.title }).take(20),
                playCounts = it.playCounts + (t.title to (it.playCounts[t.title] ?: 0) + 1),
            )
        }
        playback.load(t, autoplay = true)
    }

    fun togglePlayPause() = playback.toggle()
    fun next() = step(1)
    fun prev() = step(-1)

    private fun step(dir: Int) {
        val s = _ui.value
        if (s.queue.isEmpty()) return
        val idx = ((s.queueIndex + dir) % s.queue.size + s.queue.size) % s.queue.size
        playQueue(s.queue, idx)
    }

    private fun handleTrackEnded() {
        val s = _ui.value
        when (s.repeatMode) {
            RepeatMode.ONE -> playQueue(s.queue, s.queueIndex)
            RepeatMode.ALL -> step(1)
            RepeatMode.OFF -> if (s.queueIndex < s.queue.size - 1) step(1) else playback.pause()
        }
    }

    /** Shuffle randomises everything after the current item; unshuffle restores. */
    fun toggleShuffle() = update { s ->
        if (s.shuffle) {
            val cur = s.queue.getOrNull(s.queueIndex)
            val orig = s.origQueue.ifEmpty { s.queue }
            val idx = orig.indexOfFirst { it.title == cur?.title }.coerceAtLeast(0)
            s.copy(shuffle = false, queue = orig, queueIndex = idx)
        } else {
            val before = s.queue.take(s.queueIndex + 1)
            val after = s.queue.drop(s.queueIndex + 1).shuffled()
            s.copy(shuffle = true, origQueue = s.queue, queue = before + after)
        }
    }

    fun cycleRepeat() = update {
        it.copy(repeatMode = when (it.repeatMode) {
            RepeatMode.OFF -> RepeatMode.ALL
            RepeatMode.ALL -> RepeatMode.ONE
            RepeatMode.ONE -> RepeatMode.OFF
        })
    }

    fun setConcept(c: PlayerConcept) = update { it.copy(playerConcept = c) }

    // ---- Radio ----
    fun addRadioToQueue() = update { s ->
        val have = s.queue.map { it.title }.toSet()
        val pool = (library.radioPool + catalog).filter { it.title !in have }
        val sameGenre = pool.filter { it.genre == s.current?.genre }
        val rest = pool.filter { it !in sameGenre }
        val extra = (sameGenre + rest).take(3)
        if (extra.isEmpty()) s else s.copy(queue = s.queue + extra)
    }

    // ---- Search ----
    fun setSearchQuery(q: String) = update { it.copy(searchQuery = q) }
    fun recordSearch(raw: String? = null) = update { s ->
        val q = (raw ?: s.searchQuery).trim()
        if (q.isEmpty()) s
        else s.copy(searchHistory = (listOf(q) + s.searchHistory.filter { it.lowercase() != q.lowercase() }).take(6))
    }
    fun removeSearchHistory(q: String) = update { it.copy(searchHistory = it.searchHistory.filter { h -> h != q }) }
    fun clearSearch() = update { it.copy(searchQuery = "") }

    // ---- Playlists ----
    val allPlaylists: List<Playlist> get() = _ui.value.customPlaylists + library.builtinPlaylists
    fun playlist(id: String): Playlist? = allPlaylists.firstOrNull { it.id == id }
    fun songsIn(playlistId: String): List<Track> =
        (_ui.value.playlistSongs[playlistId] ?: emptyList()).mapNotNull { title -> catalog.firstOrNull { it.title == title } }

    private val colorRotation = listOf('a', 'b', 'c', 'd', 'e', 'f', 'g', 'h')

    fun createPlaylist(name: String, seed: Track? = null): Playlist? {
        val trimmed = name.trim()
        if (trimmed.isEmpty()) return null
        val s = _ui.value
        val key = colorRotation[s.customPlaylists.size % colorRotation.size]
        val id = "u" + System.currentTimeMillis().toString().takeLast(6)
        val pl = Playlist(id, trimmed, trimmed.take(1).uppercase(), key, Source.LOCAL)
        update {
            it.copy(
                customPlaylists = listOf(pl) + it.customPlaylists,
                playlistSongs = it.playlistSongs + (id to (seed?.let { t -> listOf(t.title) } ?: emptyList())),
            )
        }
        return pl
    }

    fun toggleSave(track: Track, playlistId: String) = update { s ->
        val list = s.playlistSongs[playlistId] ?: emptyList()
        val newList = if (track.title in list) list - track.title else list + track.title
        s.copy(playlistSongs = s.playlistSongs + (playlistId to newList))
    }

    // ---- Downloads ----
    fun toggleDownload(title: String) {
        update { s ->
            val d = s.downloads.toMutableMap()
            if (d[title] == true) d.remove(title) else d[title] = true
            s.copy(downloads = d, downloadPulse = title)
        }
        viewModelScope.launch {
            kotlinx.coroutines.delay(400)
            update { it.copy(downloadPulse = null) }
        }
    }
    fun downloadAll(playlistId: String) = update { s ->
        val d = s.downloads.toMutableMap()
        (s.playlistSongs[playlistId] ?: emptyList()).forEach { d[it] = true }
        s.copy(downloads = d)
    }
    fun downloadedTracks(): List<Track> = catalog.filter { _ui.value.downloads[it.title] == true }

    // ---- EQ / settings ----
    fun setPreset(name: String) = update { s ->
        val bands = DemoCatalog.eqPresets.firstOrNull { it.first == name }?.second ?: s.eq.bands
        s.copy(eq = s.eq.copy(preset = name, bands = bands))
    }
    fun setBand(index: Int, gain: Int) = update { s ->
        if (!s.eq.enabled) return@update s
        val bands = s.eq.bands.toMutableList().also { it[index] = gain.coerceIn(-12, 12) }
        s.copy(eq = s.eq.copy(bands = bands, preset = "Manuell"))
    }
    fun toggleEq() = update { it.copy(eq = it.eq.copy(enabled = !it.eq.enabled)) }
    fun saveCustomEq() = update { it.copy(customEq = it.eq.bands, eq = it.eq.copy(preset = "Eigener EQ")) }
    fun loadCustomEq() = update { s -> s.customEq?.let { s.copy(eq = s.eq.copy(preset = "Eigener EQ", bands = it)) } ?: s }
    fun setQuality(q: String) = update { it.copy(quality = q) }
    fun toggleCrossfade() = update { it.copy(crossfade = !it.crossfade) }
    fun toggleGapless() = update { it.copy(gapless = !it.gapless) }
    fun setLibTab(tab: LibraryTab) = update { it.copy(libTab = tab) }

    // ---- Sources / Jellyfin / health ----
    fun setJfField(url: String? = null, user: String? = null, pass: String? = null) = update {
        it.copy(jfUrl = url ?: it.jfUrl, jfUser = user ?: it.jfUser, jfPass = pass ?: it.jfPass)
    }
    fun connectJellyfin() {
        if (_ui.value.jfConnecting) return
        update { it.copy(jfConnecting = true) }
        viewModelScope.launch {
            val s = _ui.value
            library.connect(s.jfUrl, s.jfUser, s.jfPass)
            update { it.copy(jfConnecting = false, jfConnected = true) }
        }
    }
    fun startHealthScan() {
        if (_ui.value.health.scanning) return
        update { it.copy(health = it.health.copy(scanning = true, status = "Analysiere 8.412 Songs…")) }
        viewModelScope.launch {
            kotlinx.coroutines.delay(1800)
            update {
                it.copy(health = it.health.copy(
                    scanning = false,
                    dupes = (it.health.dupes - 9).coerceAtLeast(0),
                    missingMeta = (it.health.missingMeta - 14).coerceAtLeast(0),
                    status = "Scan abgeschlossen · gerade eben",
                ))
            }
        }
    }

    // ---- Home derived data ----
    fun quickPicks(): List<QuickPick> {
        val s = _ui.value
        val songs = catalog.sortedByDescending { s.playCounts[it.title] ?: 0 }
        val pls = allPlaylists.sortedByDescending { s.plPlayCounts[it.id] ?: 0 }
        return songs.take(2).map { QuickPick.SongPick(it) } + pls.take(4).map { QuickPick.PlaylistPick(it) }
    }
    fun recent(): List<Track> {
        val mapped = _ui.value.history.mapNotNull { title -> catalog.firstOrNull { it.title == title } }
        return (mapped.ifEmpty { catalog }).take(4)
    }
    fun mixCollageKeys(mix: Mix): List<Char> = mix.pickIndexes.map { catalog[it % catalog.size].coverKey }
    fun mixSeed(mix: Mix): Track = catalog[mix.pickIndexes[0] % catalog.size]
    fun playlistCollageKeys(id: String): List<Char> {
        val keys = songsIn(id).take(4).map { it.coverKey }
        return (keys + catalog.map { it.coverKey }).take(4)
    }
    fun isDownloaded(title: String) = _ui.value.downloads[title] == true
    fun downloadsSizeLabel() = String.format("%.1f MB", _ui.value.downloads.size * 4.2)

    override fun onCleared() { playback.release() }
}

/** Immutable UI state snapshot (§ State Management). */
data class UiState(
    val screen: Screen = Screen.HOME,
    val prevScreen: Screen = Screen.HOME,
    val openPlaylistId: String = "p1",
    val showNowPlaying: Boolean = false,

    val current: Track? = null,
    val queue: List<Track> = emptyList(),
    val queueIndex: Int = 0,
    val origQueue: List<Track> = emptyList(),
    val shuffle: Boolean = false,
    val repeatMode: RepeatMode = RepeatMode.OFF,
    val playerConcept: PlayerConcept = PlayerConcept.VINYL,

    val history: List<String> = emptyList(),
    val playCounts: Map<String, Int> = emptyMap(),
    val plPlayCounts: Map<String, Int> = emptyMap(),
    val libTab: LibraryTab = LibraryTab.PLAYLISTS,

    val customPlaylists: List<Playlist> = emptyList(),
    val playlistSongs: Map<String, List<String>> = DemoCatalog.playlistSongs,

    val searchQuery: String = "",
    val searchHistory: List<String> = emptyList(),

    val downloads: Map<String, Boolean> = emptyMap(),
    val downloadPulse: String? = null,

    val eq: EqState = EqState(),
    val customEq: List<Int>? = null,
    val quality: String = "FLAC",
    val crossfade: Boolean = true,
    val gapless: Boolean = true,

    val health: LibraryHealth = LibraryHealth(),
    val jfConnected: Boolean = true,
    val jfConnecting: Boolean = false,
    val jfUrl: String = "jellyfin.local:8096",
    val jfUser: String = "",
    val jfPass: String = "",
)
