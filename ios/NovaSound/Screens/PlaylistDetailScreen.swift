import SwiftUI

/// Playlist detail (§ Screens › Playlist detail): full-bleed colored header,
/// play / shuffle / download-all, then the track list with per-track download.
struct PlaylistDetailScreen: View {
    @EnvironmentObject var store: AppStore

    private var playlist: Playlist? { store.playlist(store.openPlaylistID) }
    private var tracks: [Track] { store.songs(in: store.openPlaylistID) }

    var body: some View {
        ScrollView {
            VStack(alignment: .leading, spacing: 16) {
                header
                actions
                VStack(spacing: 8) {
                    ForEach(tracks) { t in
                        TrackRow(track: t) {
                            HStack(spacing: 10) {
                                DownloadGlyph(title: t.title)
                                Text(t.duration).font(.vt(14)).foregroundStyle(Palette.textMuted)
                            }
                        } onTap: { store.play(t) }
                    }
                }
                .padding(.horizontal, 14)
                Color.clear.frame(height: 12)
            }
        }
    }

    private var header: some View {
        ZStack(alignment: .topLeading) {
            if let pl = playlist {
                LinearGradient(colors: [CoverPalette.stops[pl.coverKey].map { Color(hex: $0.0) } ?? Palette.primary, Palette.bg],
                               startPoint: .top, endPoint: .bottom)
                    .frame(height: 230).ignoresSafeArea(edges: .top)
            }
            VStack(alignment: .leading, spacing: 12) {
                Button { store.back() } label: {
                    Text("‹").font(.ps(16)).foregroundStyle(.white)
                        .frame(width: 40, height: 40).glass(cornerRadius: 10)
                }.buttonStyle(.plain)
                if let pl = playlist {
                    HStack(spacing: 14) {
                        CoverArt(key: pl.coverKey, initial: pl.initial, size: 104, corner: 16)
                        VStack(alignment: .leading, spacing: 6) {
                            Text(pl.name.uppercased()).font(.ps(14)).foregroundStyle(.white)
                            Text("\(tracks.count) Songs").font(.vt(15)).foregroundStyle(.white.opacity(0.85))
                            SourceTag(source: pl.source)
                        }
                    }
                }
            }
            .padding(.horizontal, 14).padding(.top, 10)
        }
    }

    private var actions: some View {
        HStack(spacing: 12) {
            Button { if let f = tracks.first { store.play(f) } } label: {
                Image(systemName: "play.fill").font(.system(size: 20, weight: .semibold)).foregroundStyle(.white)
                    .frame(width: 54, height: 54).background(Circle().fill(Palette.accentGradient))
            }.buttonStyle(.plain)
            Button {
                if let f = tracks.first { store.play(f); if !store.shuffle { store.toggleShuffle() } }
            } label: {
                Image(systemName: "shuffle").font(.system(size: 20, weight: .semibold)).foregroundStyle(.white)
                    .frame(width: 54, height: 54).glass(cornerRadius: 27)
            }.buttonStyle(.plain)
            Button { store.downloadAll(in: store.openPlaylistID) } label: {
                Image(systemName: "arrow.down.circle").font(.system(size: 20, weight: .semibold)).foregroundStyle(.white)
                    .frame(width: 54, height: 54).glass(cornerRadius: 27)
            }.buttonStyle(.plain)
            Spacer()
        }
        .padding(.horizontal, 14)
    }
}
