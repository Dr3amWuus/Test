import SwiftUI

/// 4-tab bottom nav (§ Bottom nav). Active tab gets the accent gradient pill,
/// brighter icon/label and a thicker stroke.
struct BottomNav: View {
    @EnvironmentObject var store: AppStore

    private struct Item { let screen: Screen; let label: String; let icon: NavIcon }
    private let items: [Item] = [
        .init(screen: .home,     label: "START",     icon: .home),
        .init(screen: .search,   label: "SUCHE",     icon: .search),
        .init(screen: .library,  label: "MEDIATHEK", icon: .library),
        .init(screen: .settings, label: "MEHR",      icon: .menu),
    ]

    /// Which tab reads as active for nested screens.
    private var activeTab: Screen {
        switch store.screen {
        case .sources: return .library
        case .settings, .equalizer: return .settings
        default: return store.screen
        }
    }

    var body: some View {
        HStack(spacing: 8) {
            ForEach(items.indices, id: \.self) { i in
                let item = items[i]
                let active = activeTab == item.screen
                Button { store.go(item.screen) } label: {
                    VStack(spacing: 4) {
                        NavIconView(icon: item.icon,
                                    color: active ? .white : Palette.textMuted,
                                    lineWidth: active ? 2.6 : 1.8)
                            .frame(width: 20, height: 20)
                        Text(item.label)
                            .font(.ps(7)).tracking(1)
                            .foregroundStyle(active ? .white : Palette.textMuted)
                    }
                    .frame(maxWidth: .infinity)
                    .padding(.vertical, 9)
                    .background {
                        if active {
                            RoundedRectangle(cornerRadius: 12, style: .continuous)
                                .fill(LinearGradient(
                                    colors: [Palette.primary.opacity(0.4), Palette.magenta.opacity(0.35)],
                                    startPoint: .leading, endPoint: .trailing))
                        }
                    }
                }
                .buttonStyle(.plain)
            }
        }
        .padding(.horizontal, 8).padding(.vertical, 6)
        .glass(cornerRadius: 18)
    }
}

enum NavIcon { case home, search, library, menu }

/// Hand-drawn stroke nav glyphs (crisp, pixel-ish) matching the prototype paths.
struct NavIconView: View {
    let icon: NavIcon
    var color: Color = .white
    var lineWidth: CGFloat = 2

    var body: some View {
        GeometryReader { geo in
            let s = min(geo.size.width, geo.size.height) / 24
            Path { p in
                switch icon {
                case .home:
                    p.move(to: pt(4, 11, s)); p.addLine(to: pt(12, 4, s)); p.addLine(to: pt(20, 11, s))
                    p.move(to: pt(6, 10, s)); p.addLine(to: pt(6, 19, s)); p.addLine(to: pt(10, 19, s))
                    p.addLine(to: pt(10, 14, s)); p.addLine(to: pt(14, 14, s)); p.addLine(to: pt(14, 19, s))
                    p.addLine(to: pt(18, 19, s)); p.addLine(to: pt(18, 10, s))
                case .search:
                    p.addEllipse(in: CGRect(x: 4*s, y: 4*s, width: 14*s, height: 14*s))
                    p.move(to: pt(20, 20, s)); p.addLine(to: pt(16, 16, s))
                case .library:
                    p.move(to: pt(4, 19, s)); p.addLine(to: pt(4, 6, s)); p.addLine(to: pt(8, 5, s)); p.addLine(to: pt(8, 19, s))
                    p.move(to: pt(12, 19, s)); p.addLine(to: pt(12, 3, s)); p.addLine(to: pt(15, 3, s)); p.addLine(to: pt(15, 19, s))
                    p.move(to: pt(4, 19, s)); p.addLine(to: pt(20, 19, s))
                case .menu:
                    p.move(to: pt(4, 7, s)); p.addLine(to: pt(20, 7, s))
                    p.move(to: pt(4, 12, s)); p.addLine(to: pt(20, 12, s))
                    p.move(to: pt(4, 17, s)); p.addLine(to: pt(20, 17, s))
                }
            }
            .stroke(color, style: StrokeStyle(lineWidth: lineWidth, lineCap: .square, lineJoin: .miter))
        }
    }

    private func pt(_ x: CGFloat, _ y: CGFloat, _ s: CGFloat) -> CGPoint { CGPoint(x: x*s, y: y*s) }
}
