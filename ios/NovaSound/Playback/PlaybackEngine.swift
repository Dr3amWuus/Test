import Foundation
import AVFoundation
import MediaPlayer
import Combine

/// Thin AVPlayer wrapper: owns the actual audio, publishes time/duration/rate,
/// and mirrors Now Playing info to the system (lock screen / Control Center /
/// — later — CarPlay). The queue/shuffle/repeat *logic* lives in `AppStore`;
/// this class only plays a URL and reports progress.
final class PlaybackEngine: ObservableObject {
    @Published var currentTime: Double = 0
    @Published var duration: Double = 0
    @Published var isPlaying: Bool = false

    private let player = AVPlayer()
    private var timeObserver: Any?
    private var itemObserver: AnyCancellable?

    /// Called when the current item plays to the end (AppStore decides next).
    var onEnded: (() -> Void)?

    init() {
        configureAudioSession()
        addPeriodicObserver()
        NotificationCenter.default.addObserver(
            self, selector: #selector(itemDidEnd),
            name: .AVPlayerItemDidPlayToEndTime, object: nil)
    }

    private func configureAudioSession() {
        let session = AVAudioSession.sharedInstance()
        try? session.setCategory(.playback, mode: .default)
        try? session.setActive(true)
    }

    private func addPeriodicObserver() {
        let interval = CMTime(seconds: 0.25, preferredTimescale: 600)
        timeObserver = player.addPeriodicTimeObserver(forInterval: interval, queue: .main) { [weak self] t in
            guard let self else { return }
            self.currentTime = t.seconds.isFinite ? t.seconds : 0
            if let d = self.player.currentItem?.duration.seconds, d.isFinite {
                self.duration = d
            }
            self.updateNowPlayingElapsed()
        }
    }

    /// Load a track's URL and start playing from 0.
    func load(_ track: Track, autoplay: Bool = true) {
        guard let url = track.audioURL else { return }
        let item = AVPlayerItem(url: url)
        player.replaceCurrentItem(with: item)
        player.seek(to: .zero)
        currentTime = 0
        duration = 0
        if autoplay { play() } else { pause() }
        updateNowPlayingInfo(track)
    }

    func play() {
        player.play()
        isPlaying = true
    }

    func pause() {
        player.pause()
        isPlaying = false
    }

    func toggle() { isPlaying ? pause() : play() }

    /// Seek to a 0…1 fraction of the current item.
    func seek(fraction: Double) {
        guard duration.isFinite, duration > 0 else { return }
        let target = CMTime(seconds: duration * fraction, preferredTimescale: 600)
        player.seek(to: target)
        currentTime = duration * fraction
    }

    @objc private func itemDidEnd() {
        DispatchQueue.main.async { [weak self] in self?.onEnded?() }
    }

    // MARK: - Now Playing (system + CarPlay-ready)

    private func updateNowPlayingInfo(_ track: Track) {
        var info: [String: Any] = [
            MPMediaItemPropertyTitle: track.title,
            MPMediaItemPropertyArtist: track.artist,
        ]
        info[MPNowPlayingInfoPropertyPlaybackRate] = isPlaying ? 1.0 : 0.0
        MPNowPlayingInfoCenter.default().nowPlayingInfo = info
    }

    private func updateNowPlayingElapsed() {
        var info = MPNowPlayingInfoCenter.default().nowPlayingInfo ?? [:]
        info[MPNowPlayingInfoPropertyElapsedPlaybackTime] = currentTime
        info[MPMediaItemPropertyPlaybackDuration] = duration
        info[MPNowPlayingInfoPropertyPlaybackRate] = isPlaying ? 1.0 : 0.0
        MPNowPlayingInfoCenter.default().nowPlayingInfo = info
    }

    deinit {
        if let timeObserver { player.removeTimeObserver(timeObserver) }
    }
}
