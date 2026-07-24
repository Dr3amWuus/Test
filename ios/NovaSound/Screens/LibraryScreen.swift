import SwiftUI

/// Mediathek (§ Screens › Mediathek): scope-chip tabs Playlists / Songs /
/// Verlauf / Downloads.
struct LibraryScreen: View {
    @EnvironmentObject var store: AppStore
    @State private var showCreate = false
    @State private var newName = ""

    var body: some View {
        VStack(alignment: .leading, spacing: 14) {
            Text("MEDIATHEK").font(.ps(17)).foregroundStyle(.white)
                .padding(.horizontal, 14).padding(.top, 10)

            ScrollView(.horizontal, showsIndicators: false) {
                HStack(spacing: 8) {
                    ForEach(LibraryTab.allCases, id: \.self) { tab in
                        Button { store.libTab = tab } label: {
                            Chip(label: tab.rawValue, active: store.libTab == tab)
                        }.buttonStyle(.plain)
                    }
                }.padding(.horizontal, 14)
            }

            ScrollView {
                VStack(alignment: .leading, spacing: 10) {
                    switch store.libTab {
                    case .playlists: playlistsTab
                    case .songs:     songsTab
                    case .verlauf:   verlaufTab
                    case .downloads: downloadsTab
                    }
                    Color.clear.frame(height: 10)
                }
                .padding(.horizontal, 14)
            }
        }
        .sheet(isPresented: $showCreate) { createPlaylistSheet }
    }

    // MARK: Playlists
    private var playlistsTab: some View {
        VStack(alignment: .leading, spacing: 10) {
            Button { store.push(.sources) } label: {
                HStack {
                    VStack(alignment: .leading, spacing: 3) {
                        SectionLabel(text: "◆ QUELLEN")
                        Text("Jellyfin & lokale Dateien verwalten")
                            .font(.vt(14)).foregroundStyle(Palette.textMuted)
                    }
                    Spacer()
                    Text("›").font(.ps(14)).foregroundStyle(Palette.lilac)
                }
                .padding(12).frame(maxWidth: .infinity).glass(cornerRadius: 12)
            }.buttonStyle(.plain)

            Button { showCreate = true; newName = "" } label: {
                Text("+ Neue Playlist erstellen")
                    .font(.ps(9)).foregroundStyle(Palette.lilac)
                    .frame(maxWidth: .infinity).padding(.vertical, 14)
                    .background(RoundedRectangle(cornerRadius: 12)
                        .strokeBorder(style: StrokeStyle(lineWidth: 1, dash: [5, 4]))
                        .foregroundStyle(Palette.primary.opacity(0.5)))
            }.buttonStyle(.plain)

            ForEach(store.allPlaylists) { p in
                PlaylistRow(playlist: p) { store.openPlaylist(p.id) }
            }
        }
    }

    // MARK: Songs (with download toggle)
    private var songsTab: some View {
        VStack(spacing: 8) {
            ForEach(store.catalog) { t in
                TrackRow(track: t) {
                    DownloadGlyph(title: t.title)
                } onTap: { store.play(t) }
            }
        }
    }

    // MARK: Verlauf
    private var verlaufTab: some View {
        Group {
            if store.history.isEmpty {
                EmptyStateView(glyph: "◷", text: "Noch nichts gehört.")
            } else {
                VStack(spacing: 8) {
                    ForEach(store.history.compactMap { title in store.catalog.first { $0.title == title } }) { t in
                        TrackRow(track: t) { store.play(t) }
                    }
                }
            }
        }
    }

    // MARK: Downloads
    private var downloadsTab: some View {
        Group {
            if store.downloadedTracks.isEmpty {
                EmptyStateView(glyph: "⇩", text: "Keine Downloads.")
            } else {
                VStack(alignment: .leading, spacing: 8) {
                    Text("\(store.downloadedTracks.count) Titel · \(store.downloadsSizeLabel)")
                        .font(.vt(15)).foregroundStyle(Palette.textMuted)
                    ForEach(store.downloadedTracks) { t in
                        TrackRow(track: t) { DownloadGlyph(title: t.title) } onTap: { store.play(t) }
                    }
                }
            }
        }
    }

    // MARK: Create playlist sheet
    private var createPlaylistSheet: some View {
        VStack(spacing: 16) {
            Capsule().fill(.white.opacity(0.2)).frame(width: 40, height: 4).padding(.top, 8)
            Text("NEUE PLAYLIST").font(.ps(12)).foregroundStyle(.white)
            TextField("Name", text: $newName)
                .font(.vt(18)).foregroundStyle(.white)
                .padding(12).glass(cornerRadius: 10)
            Button {
                store.createPlaylist(name: newName)
                showCreate = false
            } label: {
                Text("Erstellen").font(.ps(10)).foregroundStyle(.white)
                    .frame(maxWidth: .infinity).padding(.vertical, 13)
                    .background(AccentPill())
            }.buttonStyle(.plain)
            Spacer()
        }
        .padding(20)
        .background(AppBackground())
        .presentationDetents([.height(260)])
    }
}

/// Download toggle glyph: ⇩ → ✓ with a brief scale pulse.
struct DownloadGlyph: View {
    @EnvironmentObject var store: AppStore
    let title: String
    var body: some View {
        let downloaded = store.downloads[title] == true
        Button { store.toggleDownload(title) } label: {
            Text(downloaded ? "✓" : "⇩")
                .font(.system(size: 16))
                .foregroundStyle(downloaded ? Palette.success : Palette.textMuted)
                .scaleEffect(store.downloadPulse == title ? 1.35 : 1)
                .animation(.spring(response: 0.25, dampingFraction: 0.5), value: store.downloadPulse)
        }.buttonStyle(.plain)
    }
}

struct EmptyStateView: View {
    let glyph: String
    let text: String
    var body: some View {
        VStack(spacing: 8) {
            Text(glyph).font(.system(size: 40)).foregroundStyle(Palette.textMuted)
            Text(text).font(.vt(17)).foregroundStyle(Palette.textMuted)
        }
        .frame(maxWidth: .infinity).padding(.top, 40)
    }
}
