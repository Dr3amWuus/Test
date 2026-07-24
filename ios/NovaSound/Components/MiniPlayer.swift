import SwiftUI

/// Persistent mini-player above the bottom nav (§ Mini player). Thin progress
/// bar, cover, title/artist/source, prev / play-pause / next. Tapping the row
/// (not the buttons) opens the full Now Playing sheet.
///
/// Observes the engine directly (passed in) so the progress line updates live
/// without invalidating the whole view tree on every tick.
struct MiniPlayer: View {
    @EnvironmentObject var store: AppStore
    @ObservedObject var engine: PlaybackEngine

    private var progress: Double {
        engine.duration > 0 ? engine.currentTime / engine.duration : 0
    }

    var body: some View {
        if let t = store.current {
            VStack(spacing: 0) {
                ProgressLine(progress: progress)
                HStack(spacing: 10) {
                    CoverArt(key: t.coverKey, initial: t.initial, size: 40, corner: 8, showInitial: false)
                    VStack(alignment: .leading, spacing: 2) {
                        Text(t.title).font(.px(13)).fontWeight(.semibold)
                            .foregroundStyle(Palette.textBody).lineLimit(1)
                        HStack(spacing: 6) {
                            Text(t.artist).font(.vt(13)).foregroundStyle(Palette.textMuted)
                            SourceTag(source: t.source)
                        }.lineLimit(1)
                    }
                    Spacer(minLength: 6)
                    Button { store.prev() } label: { Image(systemName: "backward.end.fill").font(.system(size: 15, weight: .semibold)) }
                    Button { store.togglePlayPause() } label: {
                        Image(systemName: engine.isPlaying ? "pause.fill" : "play.fill").font(.system(size: 17, weight: .semibold))
                    }
                    Button { store.next() } label: { Image(systemName: "forward.end.fill").font(.system(size: 15, weight: .semibold)) }
                }
                .foregroundStyle(.white)
                .buttonStyle(.plain)
                .padding(.horizontal, 12).padding(.vertical, 8)
            }
            .glass(cornerRadius: 14)
            .contentShape(Rectangle())
            .onTapGesture { store.showNowPlaying = true }
        }
    }
}

/// Thin gradient progress line.
struct ProgressLine: View {
    let progress: Double
    var body: some View {
        GeometryReader { geo in
            ZStack(alignment: .leading) {
                Rectangle().fill(.white.opacity(0.12))
                Rectangle().fill(Palette.accentGradient)
                    .frame(width: max(0, geo.size.width * progress))
            }
        }
        .frame(height: 2)
    }
}
