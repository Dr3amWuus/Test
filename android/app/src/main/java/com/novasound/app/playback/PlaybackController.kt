package com.novasound.app.playback

import android.content.Context
import androidx.media3.common.MediaItem
import androidx.media3.common.Player
import androidx.media3.exoplayer.ExoPlayer
import com.novasound.app.model.Track
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.launch

/**
 * Thin ExoPlayer wrapper: owns the actual audio and exposes position / duration /
 * playing as flows. The queue/shuffle/repeat *logic* lives in AppState; this class
 * only plays a URL and reports progress. Using ExoPlayer (Media3) sets up the path
 * to a MediaSession → Android Auto later.
 */
class PlaybackController(context: Context, private val scope: CoroutineScope) {

    private val player: ExoPlayer = ExoPlayer.Builder(context).build()

    private val _isPlaying = MutableStateFlow(false)
    val isPlaying: StateFlow<Boolean> = _isPlaying

    private val _positionMs = MutableStateFlow(0L)
    val positionMs: StateFlow<Long> = _positionMs

    private val _durationMs = MutableStateFlow(0L)
    val durationMs: StateFlow<Long> = _durationMs

    /** Called when the current item finishes (AppState decides what's next). */
    var onEnded: (() -> Unit)? = null

    init {
        player.addListener(object : Player.Listener {
            override fun onIsPlayingChanged(playing: Boolean) { _isPlaying.value = playing }
            override fun onPlaybackStateChanged(state: Int) {
                if (state == Player.STATE_ENDED) onEnded?.invoke()
                if (state == Player.STATE_READY) _durationMs.value = player.duration.coerceAtLeast(0L)
            }
        })
        // Poll position ~4x/sec for the scrub bars.
        scope.launch(Dispatchers.Main) {
            while (true) {
                if (player.isPlaying) {
                    _positionMs.value = player.currentPosition
                    _durationMs.value = player.duration.coerceAtLeast(0L)
                }
                delay(250)
            }
        }
    }

    fun load(track: Track, autoplay: Boolean = true) {
        val url = track.audioUrl ?: return
        player.setMediaItem(MediaItem.fromUri(url))
        player.prepare()
        player.seekTo(0)
        player.playWhenReady = autoplay
        _positionMs.value = 0
    }

    fun play() { player.play() }
    fun pause() { player.pause() }
    fun toggle() { if (player.isPlaying) player.pause() else player.play() }

    /** Seek to a 0..1 fraction of the current item. */
    fun seekFraction(fraction: Float) {
        val d = player.duration
        if (d > 0) {
            val target = (d * fraction.coerceIn(0f, 1f)).toLong()
            player.seekTo(target)
            _positionMs.value = target
        }
    }

    fun release() { player.release() }
}
