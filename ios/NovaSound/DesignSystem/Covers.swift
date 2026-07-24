import SwiftUI

/// 8-slot cover/avatar gradient palette (a–h), all 135° two-stop gradients
/// (§ Design Tokens › Cover/avatar gradient palette). Used where there is no
/// real artwork — production replaces these with Jellyfin / local file art.
enum CoverPalette {
    static let stops: [Character: (UInt32, UInt32)] = [
        "a": (0xb06bff, 0x6a2ec9),
        "b": (0xe64bd4, 0x8a2f9e),
        "c": (0x38e0d8, 0x1f6fb0),
        "d": (0x7a5cff, 0x3a1e8f),
        "e": (0xff7ab0, 0xb0308a),
        "f": (0x5cc6ff, 0x5a3ce0),
        "g": (0xc79bff, 0xe64bd4),
        "h": (0x38e0d8, 0x7a5cff),
    ]

    static func gradient(_ key: Character) -> LinearGradient {
        let (a, b) = stops[key] ?? stops["a"]!
        return LinearGradient(
            colors: [Color(hex: a), Color(hex: b)],
            startPoint: .topLeading, endPoint: .bottomTrailing)
    }
}

/// Square cover art tile: gradient fill + centered initial. Rounded.
struct CoverArt: View {
    let key: Character
    var initial: String = ""
    var size: CGFloat = 48
    var corner: CGFloat = 10
    var showInitial: Bool = true

    var body: some View {
        RoundedRectangle(cornerRadius: corner, style: .continuous)
            .fill(CoverPalette.gradient(key))
            .frame(width: size, height: size)
            .overlay {
                if showInitial && !initial.isEmpty {
                    Text(initial)
                        .font(.ps(size * 0.28))
                        .foregroundStyle(.white.opacity(0.9))
                }
            }
            .overlay(
                RoundedRectangle(cornerRadius: corner, style: .continuous)
                    .stroke(.white.opacity(0.12), lineWidth: 1)
            )
    }
}

/// 2×2 collage tile built from four cover keys (playlists / mixes).
struct CollageArt: View {
    let keys: [Character]   // expects 4
    var size: CGFloat = 48
    var corner: CGFloat = 10

    var body: some View {
        let k = (keys + ["a", "b", "c", "d"]).prefix(4).map { $0 }
        return VStack(spacing: 1) {
            HStack(spacing: 1) { cell(k[0]); cell(k[1]) }
            HStack(spacing: 1) { cell(k[2]); cell(k[3]) }
        }
        .frame(width: size, height: size)
        .clipShape(RoundedRectangle(cornerRadius: corner, style: .continuous))
        .overlay(
            RoundedRectangle(cornerRadius: corner, style: .continuous)
                .stroke(.white.opacity(0.12), lineWidth: 1)
        )
    }

    private func cell(_ key: Character) -> some View {
        Rectangle().fill(CoverPalette.gradient(key))
    }
}
