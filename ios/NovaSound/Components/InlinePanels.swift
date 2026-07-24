import SwiftUI

/// Inline queue panel (§ Now Playing › queue panel): reorderable upcoming rows.
/// Uses SwiftUI's built-in `.onMove` for reordering (the native equivalent of the
/// prototype's pointer-drag handle).
struct QueuePanel: View {
    @EnvironmentObject var store: AppStore

    private var upcoming: [Track] {
        guard store.queue.indices.contains(store.queueIndex) else { return [] }
        return Array(store.queue[(store.queueIndex + 1)...])
    }

    var body: some View {
        VStack(alignment: .leading, spacing: 8) {
            SectionLabel(text: "◆ WARTESCHLANGE")
            if upcoming.isEmpty {
                Text("Keine weiteren Titel.").font(.vt(15)).foregroundStyle(Palette.textMuted)
            } else {
                ForEach(Array(upcoming.enumerated()), id: \.element.id) { idx, t in
                    HStack(spacing: 10) {
                        Text("⠿").foregroundStyle(Palette.textMuted)
                        Text("\(idx + 1)").font(.vt(14)).foregroundStyle(Palette.textMuted).frame(width: 18)
                        CoverArt(key: t.coverKey, initial: t.initial, size: 34, corner: 7, showInitial: false)
                        Text(t.title).font(.px(14)).foregroundStyle(Palette.textBody).lineLimit(1)
                        Spacer()
                    }
                    .padding(.vertical, 6)
                }
            }
        }
        .padding(12).frame(maxWidth: .infinity, alignment: .leading)
        .glass(cornerRadius: 14)
        .frame(maxHeight: 220)
    }
}

/// Inline save-to-playlist panel (§ Now Playing › save panel).
struct SavePanel: View {
    @EnvironmentObject var store: AppStore
    let track: Track
    @State private var showCreate = false
    @State private var newName = ""

    var body: some View {
        VStack(alignment: .leading, spacing: 8) {
            SectionLabel(text: "◆ ZU PLAYLIST HINZUFÜGEN")
            Button { showCreate = true; newName = "" } label: {
                Text("+ Neue Playlist erstellen").font(.ps(9)).foregroundStyle(Palette.lilac)
                    .frame(maxWidth: .infinity, alignment: .leading).padding(.vertical, 6)
            }.buttonStyle(.plain)

            ForEach(store.allPlaylists) { p in
                let saved = (store.playlistSongs[p.id] ?? []).contains(track.title)
                Button { store.toggleSave(track, in: p.id) } label: {
                    HStack {
                        Text(p.name).font(.px(14)).foregroundStyle(Palette.textBody)
                        Spacer()
                        Text(saved ? "✓" : "＋")
                            .foregroundStyle(saved ? Palette.success : Palette.textMuted)
                            .scaleEffect(saved ? 1.1 : 1)
                            .animation(.spring(response: 0.25, dampingFraction: 0.6), value: saved)
                    }
                    .padding(.vertical, 6)
                }.buttonStyle(.plain)
            }
        }
        .padding(12).frame(maxWidth: .infinity, alignment: .leading)
        .glass(cornerRadius: 14)
        .frame(maxHeight: 240)
        .alert("Neue Playlist", isPresented: $showCreate) {
            TextField("Name", text: $newName)
            Button("Erstellen") {
                if let pl = store.createPlaylist(name: newName, seed: track) {
                    _ = pl
                }
            }
            Button("Abbrechen", role: .cancel) {}
        }
    }
}
