import SwiftUI

/// Full-screen Now Playing sheet (§ Now Playing). Concept visual (vinyl/cassette/
/// card), title/artist, scrubber, transport row, and inline LISTE/SAVE panels.
struct NowPlayingScreen: View {
    @EnvironmentObject var store: AppStore
    @ObservedObject private var engine: PlaybackEngine
    @Environment(\.dismiss) private var dismiss

    @State private var showQueue = false
    @State private var showSave = false

    init(engine: PlaybackEngine) {
        self._engine = ObservedObject(wrappedValue: engine)
    }

    var body: some View {
        ZStack {
            AppBackground()
            if let t = store.current {
                // Matches the original design handoff exactly (Retro Music -
                // Phone prototype): only the artwork sits in a flexible,
                // centered region — everything below it (title through
                // LISTE/SAVE) uses small fixed margins and hugs the bottom
                // with just a little clearance, it isn't centered as a group.
                VStack(spacing: 0) {
                    topBar(t)
                        .padding(.top, 16)

                    concept(t)
                        .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .center)

                    titleBlock(t)
                        .padding(.top, 10)
                    scrubber
                        .padding(.top, 18)
                    transport
                        .padding(.top, 14)
                    secondaryRow
                        .padding(.top, 20)
                    if showQueue { QueuePanel().padding(.top, 16) }
                    if showSave { SavePanel(track: t).padding(.top, 16) }
                }
                .padding(.horizontal, 22).padding(.bottom, 16)
                .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .top)
            }
        }
    }

    // MARK: Top bar
    private func topBar(_ t: Track) -> some View {
        HStack {
            Button { dismiss() } label: {
                Image(systemName: "chevron.down").font(.system(size: 18, weight: .semibold)).foregroundStyle(.white)
                    .frame(width: 44, height: 44).glass(cornerRadius: 12)
            }
            Spacer()
            VStack(spacing: 3) {
                Text("LÄUFT · \(t.source.label)").font(.ps(7)).tracking(1).foregroundStyle(Palette.textMuted)
                Text("SUPERMIX").font(.ps(11)).foregroundStyle(.white)
            }
            Spacer()
            Button { store.addRadioToQueue(); showQueue = true } label: {
                Image(systemName: "antenna.radiowaves.left.and.right").font(.system(size: 16, weight: .semibold)).foregroundStyle(.white)
                    .frame(width: 44, height: 44).glass(cornerRadius: 12)
            }
        }
        .buttonStyle(.plain)
    }

    // MARK: Concept visuals
    @ViewBuilder private func concept(_ t: Track) -> some View {
        switch store.playerConcept {
        case .vinyl:    VinylView(track: t, spinning: engine.isPlaying)
        case .cassette: CassetteView(track: t, spinning: engine.isPlaying)
        case .card:     AlbumCardView(track: t)
        }
    }

    private func titleBlock(_ t: Track) -> some View {
        VStack(spacing: 6) {
            Text(t.title).font(.ps(16)).foregroundStyle(.white)
                .multilineTextAlignment(.center).lineLimit(2)
            Text(t.artist).font(.vt(18)).foregroundStyle(Palette.lilac)
        }
    }

    // MARK: Scrubber
    private var scrubber: some View {
        VStack(spacing: 6) {
            Scrubber(engine: engine)
            HStack {
                Text(fmt(engine.currentTime)).font(.vt(14)).foregroundStyle(Palette.textMuted)
                Spacer()
                Text(fmt(engine.duration)).font(.vt(14)).foregroundStyle(Palette.textMuted)
            }
        }
    }

    // MARK: Transport
    private var transport: some View {
        HStack(spacing: 20) {
            TransportButton(symbol: "shuffle", active: store.shuffle, size: 20) { store.toggleShuffle() }
            TransportButton(symbol: "backward.end.fill", active: false, size: 24) { store.prev() }
            Button { store.togglePlayPause() } label: {
                Image(systemName: engine.isPlaying ? "pause.fill" : "play.fill")
                    .font(.system(size: 28, weight: .bold)).foregroundStyle(.white)
                    .frame(width: 76, height: 76)
                    .background(Circle().fill(Palette.accentGradient)
                        .shadow(color: Palette.primary.opacity(0.6), radius: 16))
            }.buttonStyle(.plain)
            TransportButton(symbol: "forward.end.fill", active: false, size: 24) { store.next() }
            RepeatButton()
        }
    }

    private var secondaryRow: some View {
        HStack(spacing: 12) {
            Button { withAnimation { showQueue.toggle(); if showQueue { showSave = false } } } label: {
                Text("LISTE").font(.ps(9)).foregroundStyle(showQueue ? .white : Palette.lilac)
                    .frame(maxWidth: .infinity).padding(.vertical, 12)
                    .background(showQueue ? AnyView(AccentPill()) : AnyView(RoundedRectangle(cornerRadius: 12).fill(Palette.glassFill)))
            }
            Button { withAnimation { showSave.toggle(); if showSave { showQueue = false } } } label: {
                Text("SAVE").font(.ps(9)).foregroundStyle(showSave ? .white : Palette.lilac)
                    .frame(maxWidth: .infinity).padding(.vertical, 12)
                    .background(showSave ? AnyView(AccentPill()) : AnyView(RoundedRectangle(cornerRadius: 12).fill(Palette.glassFill)))
            }
        }
        .buttonStyle(.plain)
    }

    private func fmt(_ s: Double) -> String {
        guard s.isFinite else { return "0:00" }
        return String(format: "%d:%02d", Int(s) / 60, Int(s) % 60)
    }
}

/// Circular transport icon button; tints magenta + full opacity when active.
struct TransportButton: View {
    let symbol: String
    var active: Bool
    var size: CGFloat
    var action: () -> Void
    var body: some View {
        Button(action: action) {
            Image(systemName: symbol).font(.system(size: size, weight: .semibold))
                .foregroundStyle(active ? Palette.magenta : .white)
                .opacity(active ? 1 : 0.75)
        }.buttonStyle(.plain)
    }
}

/// Repeat cycle button — swaps to the dedicated "repeat.1" symbol in repeat-one mode.
struct RepeatButton: View {
    @EnvironmentObject var store: AppStore
    var body: some View {
        Button { store.cycleRepeat() } label: {
            Image(systemName: store.repeatMode == .one ? "repeat.1" : "repeat")
                .font(.system(size: 20, weight: .semibold))
                .foregroundStyle(store.repeatMode == .off ? .white.opacity(0.75) : Palette.magenta)
        }.buttonStyle(.plain)
    }
}

/// Scrubbable progress bar with a draggable thumb.
struct Scrubber: View {
    @ObservedObject var engine: PlaybackEngine
    var body: some View {
        GeometryReader { geo in
            let frac = engine.duration > 0 ? engine.currentTime / engine.duration : 0
            ZStack(alignment: .leading) {
                Capsule().fill(.white.opacity(0.14)).frame(height: 5)
                Capsule().fill(Palette.accentGradient)
                    .frame(width: max(0, geo.size.width * frac), height: 5)
                Circle().fill(.white).frame(width: 14, height: 14)
                    .shadow(color: Palette.primary, radius: 6)
                    .offset(x: max(0, geo.size.width * frac - 7))
            }
            .contentShape(Rectangle())
            .gesture(DragGesture(minimumDistance: 0).onChanged { v in
                engine.seek(fraction: min(1, max(0, v.location.x / geo.size.width)))
            })
        }
        .frame(height: 16)
    }
}
