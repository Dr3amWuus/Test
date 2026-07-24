import SwiftUI

/// Vinyl concept: rotating disc with cover art as the label + spindle + tonearm
/// (§ Now Playing › Vinyl). Rotation runs while playing.
struct VinylView: View {
    let track: Track
    let spinning: Bool
    @State private var angle: Double = 0

    var body: some View {
        ZStack {
            // Disc
            Circle().fill(RadialGradient(
                colors: [Color(hex: 0x1a1030), .black],
                center: .center, startRadius: 10, endRadius: 150))
                .overlay(Circle().stroke(Palette.primary.opacity(0.5), lineWidth: 6))
                .overlay(grooves)
                .overlay(
                    CoverArt(key: track.coverKey, initial: track.initial, size: 150, corner: 75)
                )
                .overlay(Circle().fill(.black).frame(width: 12, height: 12)) // spindle
                .frame(width: 260, height: 260)
                .rotationEffect(.degrees(angle))
                .shadow(color: Palette.primary.opacity(0.4), radius: 30)

            // Tonearm — parked off the record when stopped, dropped onto the groove when playing.
            Rectangle().fill(Palette.lilac)
                .frame(width: 4, height: 110)
                .overlay(alignment: .bottom, content: {
                    RoundedRectangle(cornerRadius: 3).stroke(Palette.lilac, lineWidth: 2)
                        .frame(width: 14, height: 14)
                })
                .rotationEffect(.degrees(spinning ? 38 : -28), anchor: .top)
                .offset(x: 120, y: -70)
                .animation(.easeInOut(duration: 0.5), value: spinning)
        }
        .frame(height: 300)
        .onAppear { startSpin() }
        .onChange(of: spinning) { _ in startSpin() }
    }

    private var grooves: some View {
        ForEach(1..<6) { i in
            Circle().stroke(.white.opacity(0.04), lineWidth: 1)
                .padding(CGFloat(i) * 18)
        }
    }

    private func startSpin() {
        if spinning {
            withAnimation(.linear(duration: 4).repeatForever(autoreverses: false)) {
                angle += 360
            }
        } else {
            // Interrupts the repeating animation and eases to a stop instead of
            // snapping back — a plain state flip leaves the disc spinning forever
            // since `repeatForever` never gets cancelled otherwise.
            withAnimation(.easeOut(duration: 0.6)) {
                angle += 20
            }
        }
    }
}

/// Cassette concept: tape shell with two spinning reels + SIDE A readout.
struct CassetteView: View {
    let track: Track
    let spinning: Bool
    @State private var angle: Double = 0

    var body: some View {
        VStack(spacing: 10) {
            RoundedRectangle(cornerRadius: 16, style: .continuous)
                .fill(CoverPalette.gradient(track.coverKey))
                .frame(width: 280, height: 180)
                .overlay(
                    VStack(spacing: 14) {
                        Text("SIDE A").font(.ps(9)).foregroundStyle(.white.opacity(0.85))
                        HStack(spacing: 60) {
                            reel; reel
                        }
                    }
                )
                .overlay(RoundedRectangle(cornerRadius: 16).stroke(.white.opacity(0.2), lineWidth: 1))
                .shadow(color: Palette.primary.opacity(0.4), radius: 24)
        }
        .frame(height: 300)
        .onAppear { startSpin() }
        .onChange(of: spinning) { _ in startSpin() }
    }

    private var reel: some View {
        ZStack {
            Circle().fill(.black.opacity(0.6)).frame(width: 58, height: 58)
            ForEach(0..<6) { i in
                Rectangle().fill(.white.opacity(0.5)).frame(width: 3, height: 22)
                    .offset(y: -12).rotationEffect(.degrees(Double(i) * 60))
            }
        }
        .rotationEffect(.degrees(angle))
    }

    private func startSpin() {
        if spinning {
            withAnimation(.linear(duration: 3).repeatForever(autoreverses: false)) { angle += 360 }
        } else {
            withAnimation(.easeOut(duration: 0.6)) { angle += 20 }
        }
    }
}

/// Album-card concept: large square cover with a duration badge.
struct AlbumCardView: View {
    let track: Track
    var body: some View {
        CoverArt(key: track.coverKey, initial: track.initial, size: 260, corner: 18)
            .overlay(alignment: .bottomTrailing) {
                Text(track.duration).font(.vt(15)).foregroundStyle(.white)
                    .padding(.horizontal, 8).padding(.vertical, 4)
                    .background(Capsule().fill(.black.opacity(0.5)))
                    .padding(12)
            }
            .frame(height: 300)
            .shadow(color: Palette.primary.opacity(0.4), radius: 24)
    }
}
