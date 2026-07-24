import SwiftUI

/// Equalizer (§ Screens › Equalizer): master switch, preset chips, 8-band slider
/// rack, save-as-custom. Visual-only for now — see ROADMAP for the real audio
/// graph (AVAudioUnitEQ).
struct EqualizerScreen: View {
    @EnvironmentObject var store: AppStore

    var body: some View {
        VStack(spacing: 0) {
            SubScreenHeader(title: "EQUALIZER")
            ScrollView {
                VStack(alignment: .leading, spacing: 16) {
                    HStack {
                        Text("Equalizer").font(.px(16)).fontWeight(.semibold).foregroundStyle(.white)
                        Spacer()
                        Toggle("", isOn: Binding(get: { store.eq.enabled }, set: { _ in store.toggleEQ() }))
                            .labelsHidden().tint(Palette.primary)
                    }
                    Text("Visuell in dieser Demo — echte DSP folgt.")
                        .font(.vt(14)).foregroundStyle(Palette.textMuted)

                    // Preset chips
                    LazyVGrid(columns: [GridItem(.adaptive(minimum: 90), spacing: 8)], alignment: .leading, spacing: 8) {
                        ForEach(DemoCatalog.eqPresets, id: \.name) { p in
                            Button { store.setPreset(p.name) } label: {
                                Chip(label: p.name.uppercased(), active: store.eq.preset == p.name)
                            }.buttonStyle(.plain)
                        }
                        if store.customEq != nil {
                            Button { store.loadCustomEq() } label: {
                                Chip(label: "★ EIGENER EQ", active: store.eq.preset == "Eigener EQ")
                            }.buttonStyle(.plain)
                        }
                    }

                    // 8-band slider rack
                    HStack(alignment: .bottom, spacing: 10) {
                        ForEach(0..<8, id: \.self) { i in
                            BandSlider(index: i)
                        }
                    }
                    .opacity(store.eq.enabled ? 1 : 0.4)
                    .padding(.vertical, 8)

                    Button { store.saveCustomEq() } label: {
                        Text("★ Als eigenen EQ speichern").font(.ps(9)).foregroundStyle(.white)
                            .frame(maxWidth: .infinity).padding(.vertical, 13).background(AccentPill())
                    }.buttonStyle(.plain)
                }
                .padding(.horizontal, 14).padding(.top, 12)
            }
        }
    }
}

/// A single draggable EQ band (-12…+12 dB).
struct BandSlider: View {
    @EnvironmentObject var store: AppStore
    let index: Int
    private let trackHeight: CGFloat = 160

    var body: some View {
        let gain = store.eq.bands[index]
        VStack(spacing: 6) {
            Text("\(gain > 0 ? "+" : "")\(gain)").font(.vt(13)).foregroundStyle(Palette.lilac)
            GeometryReader { geo in
                let frac = Double(gain + 12) / 24.0
                ZStack(alignment: .bottom) {
                    Capsule().fill(.white.opacity(0.12))
                    Capsule().fill(Palette.accentGradient)
                        .frame(height: geo.size.height * frac)
                }
                .frame(maxWidth: .infinity)
                .contentShape(Rectangle())
                .gesture(DragGesture(minimumDistance: 0).onChanged { v in
                    guard store.eq.enabled else { return }
                    let pct = 1 - min(1, max(0, v.location.y / geo.size.height))
                    store.setBand(index, gain: Int((pct * 24 - 12).rounded()))
                })
            }
            .frame(width: 26, height: trackHeight)
            Text(DemoCatalog.eqFrequencies[index]).font(.vt(12)).foregroundStyle(Palette.textMuted)
        }
    }
}
