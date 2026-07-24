import SwiftUI

/// Small source chip: "◆ JELLYFIN" (teal) or "◆ LOKAL" (amber).
struct SourceTag: View {
    let source: Source
    var body: some View {
        HStack(spacing: 3) {
            Text("◆").font(.system(size: 7))
            Text(source.label).font(.ps(7)).tracking(1)
        }
        .foregroundStyle(Palette.sourceColor(source))
    }
}

/// A generic pill chip (used for scope tabs, quality, radio moods).
struct Chip: View {
    let label: String
    var active: Bool = false
    var body: some View {
        Text(label)
            .font(.ps(8))
            .tracking(1)
            .foregroundStyle(active ? .white : Palette.lilac)
            .padding(.horizontal, 12).padding(.vertical, 8)
            .background {
                if active {
                    Capsule().fill(Palette.accentGradient)
                        .shadow(color: Palette.primary.opacity(0.5), radius: 10)
                } else {
                    Capsule().fill(Palette.glassFill)
                        .overlay(Capsule().stroke(Palette.primary.opacity(0.28), lineWidth: 1))
                }
            }
    }
}
