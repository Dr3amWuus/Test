package com.novasound.app.data

import com.novasound.app.model.Playlist
import com.novasound.app.model.Track
import kotlinx.coroutines.delay

/**
 * Abstraction over "where the music comes from". The demo implementation returns
 * the in-memory [DemoCatalog]; the production app swaps in a Jellyfin-backed
 * implementation (auth via /Users/AuthenticateByName, library browse, stream
 * URLs) without touching the screens.
 */
interface MusicLibraryService {
    val tracks: List<Track>
    val radioPool: List<Track>
    val builtinPlaylists: List<Playlist>
    fun seedSongs(playlistId: String): List<String>

    /** Fake in the demo (1.2s delayed success). Real impl performs Jellyfin auth. */
    suspend fun connect(url: String, user: String, password: String)
    val isConnected: Boolean
}

/** Prototype-parity implementation: static demo data, fake connect. */
class DemoLibraryService : MusicLibraryService {
    override var isConnected: Boolean = true
        private set

    override val tracks get() = DemoCatalog.tracks
    override val radioPool get() = DemoCatalog.radioPool
    override val builtinPlaylists get() = DemoCatalog.builtinPlaylists
    override fun seedSongs(playlistId: String) = DemoCatalog.playlistSongs[playlistId] ?: emptyList()

    override suspend fun connect(url: String, user: String, password: String) {
        delay(1200)   // fake success — no real auth (see handoff § Jellyfin connect)
        isConnected = true
    }
}

// TODO(jellyfin): add JellyfinLibraryService : MusicLibraryService that talks to
// a real server. Keep the interface identical so AppState is unchanged.
