import SwiftUI

/// Standard glass list row: cover, title, artist + source, optional trailing.
struct TrackRow<Trailing: View>: View {
    let track: Track
    var artSize: CGFloat = 48
    @ViewBuilder var trailing: () -> Trailing
    var onTap: () -> Void

    @State private var pressed = false

    var body: some View {
        Button(action: onTap) {
            HStack(spacing: 11) {
                CoverArt(key: track.coverKey, initial: track.initial, size: artSize, showInitial: false)
                VStack(alignment: .leading, spacing: 3) {
                    Text(track.title)
                        .font(.px(15)).fontWeight(.semibold)
                        .foregroundStyle(Palette.textBody)
                        .lineLimit(1)
                    HStack(spacing: 6) {
                        Text(track.artist).font(.vt(15)).foregroundStyle(Palette.textMuted)
                        SourceTag(source: track.source)
                    }
                    .lineLimit(1)
                }
                Spacer(minLength: 8)
                trailing()
            }
            .padding(.horizontal, 12).padding(.vertical, 9)
            .frame(maxWidth: .infinity, alignment: .leading)
            .glass(cornerRadius: 12)
            .rowPress(pressed)
        }
        .buttonStyle(.plain)
        .simultaneousGesture(DragGesture(minimumDistance: 0)
            .onChanged { _ in pressed = true }
            .onEnded { _ in pressed = false })
    }
}

extension TrackRow where Trailing == EmptyView {
    init(track: Track, artSize: CGFloat = 48, onTap: @escaping () -> Void) {
        self.init(track: track, artSize: artSize, trailing: { EmptyView() }, onTap: onTap)
    }
}
