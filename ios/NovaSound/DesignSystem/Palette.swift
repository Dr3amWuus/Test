import SwiftUI

/// Color tokens from the design handoff (§ Design Tokens).
enum Palette {
    static let bg            = Color(hex: 0x0b0417)
    static let bgGradTop     = Color(hex: 0x3a1266)
    static let bgGradMid     = Color(hex: 0x1a0838)

    static let primary       = Color(hex: 0xb06bff)   // purple
    static let magenta       = Color(hex: 0xe64bd4)   // secondary
    static let teal          = Color(hex: 0x38e0d8)   // Jellyfin / online
    static let amber         = Color(hex: 0xe0a53f)   // local / device

    static let textMuted     = Color(hex: 0x9d8fb8)
    static let textBody      = Color(hex: 0xf1e9ff)
    static let lilac         = Color(hex: 0xc79bff)
    static let success       = Color(hex: 0x8fe36a)   // downloaded check

    static let glassFill     = Color.white.opacity(0.05)
    static let glassBorder   = Color(hex: 0xb06bff).opacity(0.24)

    /// Primary accent gradient (buttons, progress fill, glow).
    static let accentGradient = LinearGradient(
        colors: [primary, magenta],
        startPoint: .topLeading, endPoint: .bottomTrailing)

    static func sourceColor(_ source: Source) -> Color {
        source == .jellyfin ? teal : amber
    }
}

extension Color {
    init(hex: UInt32, alpha: Double = 1) {
        self.init(
            .sRGB,
            red:   Double((hex >> 16) & 0xff) / 255,
            green: Double((hex >> 8) & 0xff) / 255,
            blue:  Double(hex & 0xff) / 255,
            opacity: alpha)
    }
}
