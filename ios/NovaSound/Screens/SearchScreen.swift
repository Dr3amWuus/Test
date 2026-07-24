import SwiftUI

/// Search (§ Screens › Search): glass search pill, live-filtered results, or
/// recent search history when the field is empty.
struct SearchScreen: View {
    @EnvironmentObject var store: AppStore
    @FocusState private var focused: Bool

    private var q: String { store.searchQuery.trimmingCharacters(in: .whitespaces).lowercased() }

    private var songHits: [Track] {
        guard !q.isEmpty else { return [] }
        return store.catalog.filter {
            $0.title.lowercased().contains(q) || $0.artist.lowercased().contains(q)
        }
    }
    private var playlistHits: [Playlist] {
        guard !q.isEmpty else { return [] }
        return store.allPlaylists.filter { $0.name.lowercased().contains(q) }
    }
    private var hasResults: Bool { !songHits.isEmpty || !playlistHits.isEmpty }

    var body: some View {
        VStack(spacing: 14) {
            searchField
            ScrollView {
                VStack(alignment: .leading, spacing: 8) {
                    if q.isEmpty {
                        historyList
                    } else if hasResults {
                        results
                    } else {
                        emptyState
                    }
                }
                .padding(.horizontal, 14)
            }
        }
        .padding(.top, 14)
    }

    private var searchField: some View {
        HStack(spacing: 10) {
            Button { store.recordSearch() } label: {
                NavIconView(icon: .search, color: Palette.lilac, lineWidth: 2).frame(width: 18, height: 18)
            }
            TextField("Suchen…", text: $store.searchQuery)
                .font(.vt(18)).foregroundStyle(.white)
                .focused($focused)
                .submitLabel(.search)
                .onSubmit { store.recordSearch() }
            if !store.searchQuery.isEmpty {
                Button { store.clearSearch() } label: {
                    Text("✕").foregroundStyle(Palette.textMuted)
                }
            }
        }
        .padding(.horizontal, 14).padding(.vertical, 11)
        .glass(cornerRadius: 24)
        .padding(.horizontal, 14)
    }

    private var results: some View {
        VStack(spacing: 8) {
            ForEach(songHits) { t in
                TrackRow(track: t) { store.recordSearch(); store.play(t) }
            }
            ForEach(playlistHits) { p in
                PlaylistRow(playlist: p) { store.recordSearch(); store.openPlaylist(p.id) }
            }
        }
    }

    private var historyList: some View {
        VStack(alignment: .leading, spacing: 10) {
            if store.searchHistory.isEmpty {
                Text("Noch keine Suchen.").font(.vt(16)).foregroundStyle(Palette.textMuted)
                    .padding(.top, 20)
            } else {
                SectionLabel(text: "◷ VERLAUF")
                ForEach(store.searchHistory, id: \.self) { term in
                    Button { store.searchQuery = term } label: {
                        HStack {
                            Text("◷").foregroundStyle(Palette.textMuted)
                            Text(term).font(.vt(17)).foregroundStyle(Palette.textBody)
                            Spacer()
                            Button { store.removeSearchHistory(term) } label: {
                                Text("✕").foregroundStyle(Palette.textMuted)
                            }.buttonStyle(.plain)
                        }
                        .padding(.horizontal, 12).padding(.vertical, 11)
                        .glass(cornerRadius: 12)
                    }
                    .buttonStyle(.plain)
                }
            }
        }
    }

    private var emptyState: some View {
        VStack(spacing: 8) {
            Text("◈").font(.system(size: 40)).foregroundStyle(Palette.textMuted)
            Text("Keine Treffer für „\(store.searchQuery)"")
                .font(.vt(17)).foregroundStyle(Palette.textMuted)
        }
        .frame(maxWidth: .infinity).padding(.top, 40)
    }
}

/// Playlist list row (collage + name + meta).
struct PlaylistRow: View {
    @EnvironmentObject var store: AppStore
    let playlist: Playlist
    var onTap: () -> Void
    var body: some View {
        Button(action: onTap) {
            HStack(spacing: 11) {
                CollageArt(keys: store.playlistCollageKeys(playlist.id), size: 48, corner: 10)
                VStack(alignment: .leading, spacing: 3) {
                    Text(playlist.name).font(.px(15)).fontWeight(.semibold)
                        .foregroundStyle(Palette.textBody).lineLimit(1)
                    HStack(spacing: 6) {
                        Text("\(store.songs(in: playlist.id).count) Songs")
                            .font(.vt(14)).foregroundStyle(Palette.textMuted)
                        SourceTag(source: playlist.source)
                    }
                }
                Spacer(minLength: 0)
            }
            .padding(.horizontal, 12).padding(.vertical, 9)
            .frame(maxWidth: .infinity, alignment: .leading)
            .glass(cornerRadius: 12)
        }
        .buttonStyle(.plain)
    }
}
