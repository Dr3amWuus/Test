import SwiftUI

/// Radio (§ Screens › Radio): hero seed card, generated queue, quick-radio chips.
/// Reachable in this build via the Now Playing "Radio" action; a dedicated nav
/// entry can be added later.
struct RadioScreen: View {
    @EnvironmentObject var store: AppStore
    private let seed = DemoCatalog.tracks[2]   // Goldene Stunde
    private let chips = ["♥ Meine Favoriten", "⚡ Energie-Boost", "☾ Einschlafen", "◉ Nur Server", "⟳ Ähnlich zu heute"]

    var body: some View {
        ScrollView {
            VStack(alignment: .leading, spacing: 16) {
                Text("RADIO").font(.ps(17)).foregroundStyle(.white).padding(.top, 10)

                // Hero card
                ZStack(alignment: .bottomLeading) {
                    RoundedRectangle(cornerRadius: 18)
                        .fill(CoverPalette.gradient(seed.coverKey))
                        .frame(height: 180)
                    HStack(alignment: .bottom) {
                        VStack(alignment: .leading, spacing: 6) {
                            Text("SEED-TRACK").font(.ps(8)).foregroundStyle(.white.opacity(0.8))
                            Text(seed.title.uppercased()).font(.ps(14)).foregroundStyle(.white)
                            Text(seed.artist).font(.vt(16)).foregroundStyle(.white.opacity(0.9))
                        }
                        Spacer()
                        EQBars()
                    }.padding(16)
                }

                Button { store.play(seed) } label: {
                    Text("RADIO STARTEN").font(.ps(10)).foregroundStyle(.white)
                        .frame(maxWidth: .infinity).padding(.vertical, 14).background(AccentPill())
                }.buttonStyle(.plain)

                SectionLabel(text: "◆ GENERIERTE QUEUE")
                VStack(spacing: 8) {
                    ForEach(Array(store.catalog[1..<6].enumerated()), id: \.element.id) { i, t in
                        HStack(spacing: 11) {
                            Text("\(i + 1)").font(.vt(15)).foregroundStyle(Palette.textMuted).frame(width: 20)
                            TrackRow(track: t) { store.play(t) }
                        }
                    }
                }

                SectionLabel(text: "◆ SCHNELL-RADIOS")
                FlowChips(labels: chips)
                Color.clear.frame(height: 12)
            }
            .padding(.horizontal, 14)
        }
    }
}

/// Animated 4-bar EQ visualization (§ Motion › rmeq).
struct EQBars: View {
    @State private var animate = false
    var body: some View {
        HStack(alignment: .bottom, spacing: 3) {
            ForEach(0..<4) { i in
                Capsule().fill(.white)
                    .frame(width: 4, height: animate ? CGFloat(10 + i * 6) : CGFloat(24 - i * 4))
                    .animation(.easeInOut(duration: 0.4 + Double(i) * 0.1).repeatForever(autoreverses: true), value: animate)
            }
        }
        .frame(height: 30)
        .onAppear { animate = true }
    }
}

/// Wrapped row of decorative mood chips.
struct FlowChips: View {
    let labels: [String]
    var body: some View {
        // Simple wrapping via a lazy grid.
        LazyVGrid(columns: [GridItem(.adaptive(minimum: 130), spacing: 8)], alignment: .leading, spacing: 8) {
            ForEach(labels, id: \.self) { l in Chip(label: l) }
        }
    }
}
