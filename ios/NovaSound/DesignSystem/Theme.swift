import SwiftUI

/// Shared surfaces: the app background and the reusable glass panel.

/// Deep space-purple background with two soft neon blobs (§ Visual Language).
struct AppBackground: View {
    var body: some View {
        ZStack {
            Palette.bg
            RadialGradient(
                colors: [Palette.bgGradTop, Palette.bgGradMid, Palette.bg],
                center: UnitPoint(x: 0.5, y: -0.15),
                startRadius: 0, endRadius: 620)
            // magenta blob top-right
            Circle()
                .fill(Palette.magenta.opacity(0.22))
                .frame(width: 320, height: 320)
                .blur(radius: 90)
                .offset(x: 150, y: -260)
            // teal blob mid-left
            Circle()
                .fill(Palette.teal.opacity(0.14))
                .frame(width: 300, height: 300)
                .blur(radius: 100)
                .offset(x: -160, y: 120)
        }
        .ignoresSafeArea()
        .allowsHitTesting(false)
    }
}

/// `.rmglass` — translucent glass card used for rows / cards / nav / modals.
struct GlassBackground: ViewModifier {
    var cornerRadius: CGFloat = 14
    var strokeOpacity: Double = 0.24
    func body(content: Content) -> some View {
        content
            .background(.ultraThinMaterial.opacity(0.6), in: RoundedRectangle(cornerRadius: cornerRadius, style: .continuous))
            .background(Palette.glassFill, in: RoundedRectangle(cornerRadius: cornerRadius, style: .continuous))
            .overlay(
                RoundedRectangle(cornerRadius: cornerRadius, style: .continuous)
                    .stroke(Palette.primary.opacity(strokeOpacity), lineWidth: 1)
            )
            .shadow(color: .black.opacity(0.45), radius: 13, x: 0, y: 6)
    }
}

extension View {
    /// Apply the retro glass panel treatment.
    func glass(cornerRadius: CGFloat = 14, strokeOpacity: Double = 0.24) -> some View {
        modifier(GlassBackground(cornerRadius: cornerRadius, strokeOpacity: strokeOpacity))
    }

    /// Press feedback for list rows: scale .985 + tint on touch-down.
    func rowPress(_ pressed: Bool) -> some View {
        scaleEffect(pressed ? 0.985 : 1)
            .animation(.easeOut(duration: 0.12), value: pressed)
    }
}

/// A neon pill/gradient "tile" background used by active nav + primary buttons.
struct AccentPill: View {
    var cornerRadius: CGFloat = 12
    var body: some View {
        RoundedRectangle(cornerRadius: cornerRadius, style: .continuous)
            .fill(Palette.accentGradient)
            .shadow(color: Palette.primary.opacity(0.5), radius: 12)
    }
}
