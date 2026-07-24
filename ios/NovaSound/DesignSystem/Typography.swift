import SwiftUI

/// The three pixel fonts (§ Visual Language › Fonts). Names are the PostScript
/// family names of the bundled TTFs. If a font fails to register, SwiftUI falls
/// back to the system font — `Font.pixel` centralises that so screens don't care.
enum PixelFont {
    static let pressStart = "PressStart2P-Regular"
    static let vt323      = "VT323-Regular"
    static let pixelify   = "PixelifySans-Regular"
}

extension Font {
    /// Press Start 2P — pixel headers / section labels / badges / buttons.
    static func ps(_ size: CGFloat) -> Font { .custom(PixelFont.pressStart, size: size) }
    /// VT323 — meta / numeric / terminal-like body.
    static func vt(_ size: CGFloat) -> Font { .custom(PixelFont.vt323, size: size) }
    /// Pixelify Sans — titles / track names (weight 600 look).
    static func px(_ size: CGFloat) -> Font { .custom(PixelFont.pixelify, size: size) }
}

/// Wide-tracked section label, e.g. "◆ KURZWAHL".
struct SectionLabel: View {
    let text: String
    var color: Color = Palette.lilac
    var body: some View {
        Text(text)
            .font(.ps(9))
            .tracking(2)
            .foregroundStyle(color)
    }
}
