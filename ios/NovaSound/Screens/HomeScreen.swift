import SwiftUI

/// Home (§ Screens › Home): wordmark, greeting, connection status, Kurzwahl grid,
/// Deine Mixe carousel, Zuletzt gehört list.
struct HomeScreen: View {
    @EnvironmentObject var store: AppStore

    private let cols = [GridItem(.flexible(), spacing: 10), GridItem(.flexible(), spacing: 10)]

    var body: some View {
        ScrollView {
            VStack(alignment: .leading, spacing: 18) {
                header
                kurzwahl
                mixe
                zuletzt
                Color.clear.frame(height: 12)
            }
            .padding(.horizontal, 14)
            .padding(.top, 8)
        }
    }

    // MARK: Header
    private var header: some View {
        VStack(alignment: .leading, spacing: 6) {
            Text(AppConfig.wordmark)
                .font(.ps(9)).tracking(2).foregroundStyle(Palette.lilac)
            Text(AppConfig.greeting)
                .font(.ps(17)).foregroundStyle(.white)
            HStack(spacing: 7) {
                PulsingDot()
                Text("◆ Wohnzimmer-Server · \(store.jfConnected ? "verbunden" : "getrennt")")
                    .font(.vt(15)).foregroundStyle(Palette.teal)
            }
        }
        .padding(.top, 6)
    }

    // MARK: Kurzwahl (Quick Picks)
    private var kurzwahl: some View {
        VStack(alignment: .leading, spacing: 10) {
            SectionLabel(text: "◆ KURZWAHL")
            LazyVGrid(columns: cols, spacing: 10) {
                ForEach(store.quickPicks) { pick in
                    QuickPickTile(pick: pick)
                }
            }
        }
    }

    // MARK: Deine Mixe
    private var mixe: some View {
        VStack(alignment: .leading, spacing: 10) {
            HStack {
                SectionLabel(text: "DEINE MIXE", color: .white)
                Spacer()
                Text("[ TÄGLICH ]").font(.ps(8)).foregroundStyle(Palette.lilac)
            }
            ScrollView(.horizontal, showsIndicators: false) {
                HStack(spacing: 12) {
                    ForEach(DemoCatalog.mixes) { mix in
                        MixTile(mix: mix)
                    }
                }
            }
        }
    }

    // MARK: Zuletzt gehört
    private var zuletzt: some View {
        VStack(alignment: .leading, spacing: 10) {
            SectionLabel(text: "◆ ZULETZT GEHÖRT")
            VStack(spacing: 8) {
                ForEach(store.recent) { t in
                    TrackRow(track: t) { store.play(t) }
                }
            }
        }
    }
}

/// A single Quick-Pick tile (54px glass row).
private struct QuickPickTile: View {
    @EnvironmentObject var store: AppStore
    let pick: QuickPick

    var body: some View {
        Button(action: action) {
            HStack(spacing: 9) {
                art
                VStack(alignment: .leading, spacing: 3) {
                    Text(typeLabel).font(.ps(7)).foregroundStyle(typeColor)
                    Text(title).font(.px(13)).fontWeight(.semibold)
                        .foregroundStyle(Palette.textBody).lineLimit(1)
                }
                Spacer(minLength: 0)
            }
            .padding(8)
            .frame(height: 54)
            .frame(maxWidth: .infinity)
            .glass(cornerRadius: 12)
        }
        .buttonStyle(.plain)
    }

    @ViewBuilder private var art: some View {
        switch pick {
        case .song(let t): CoverArt(key: t.coverKey, initial: t.initial, size: 38, corner: 8, showInitial: false)
        case .playlist(let p): CollageArt(keys: store.playlistCollageKeys(p.id), size: 38, corner: 8)
        }
    }
    private var title: String { switch pick { case .song(let t): t.title; case .playlist(let p): p.name } }
    private var typeLabel: String { switch pick { case .song: "♪ SONG"; case .playlist: "▤ PLAYLIST" } }
    private var typeColor: Color { switch pick { case .song: Palette.magenta; case .playlist: Palette.teal } }
    private func action() {
        switch pick {
        case .song(let t): store.play(t)
        case .playlist(let p): store.openPlaylist(p.id)
        }
    }
}

/// Horizontal 146px mix tile: 2×2 collage + MIX badge, title, subtitle.
private struct MixTile: View {
    @EnvironmentObject var store: AppStore
    let mix: Mix
    var body: some View {
        Button { store.play(store.mixSeed(mix)) } label: {
            VStack(alignment: .leading, spacing: 7) {
                ZStack(alignment: .bottomLeading) {
                    CollageArt(keys: store.mixCollageKeys(mix), size: 146, corner: 14)
                    Text("MIX").font(.ps(8)).foregroundStyle(.white)
                        .padding(.horizontal, 7).padding(.vertical, 4)
                        .background(Capsule().fill(Palette.accentGradient))
                        .padding(8)
                }
                Text(mix.name).font(.px(14)).fontWeight(.semibold)
                    .foregroundStyle(Palette.textBody).lineLimit(1)
                Text(mix.subtitle).font(.vt(14)).foregroundStyle(Palette.textMuted).lineLimit(1)
            }
            .frame(width: 146)
        }
        .buttonStyle(.plain)
    }
}

/// Pulsing teal "connected" dot (§ Motion › rmpulse).
struct PulsingDot: View {
    @State private var on = false
    var color: Color = Palette.teal
    var body: some View {
        Circle().fill(color)
            .frame(width: 8, height: 8)
            .shadow(color: color, radius: on ? 6 : 1)
            .opacity(on ? 1 : 0.5)
            .animation(.easeInOut(duration: 1).repeatForever(autoreverses: true), value: on)
            .onAppear { on = true }
    }
}
