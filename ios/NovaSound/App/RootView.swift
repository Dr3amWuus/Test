import SwiftUI

/// App shell: background + active screen + persistent mini-player + bottom nav,
/// with the full-screen Now Playing sheet layered over everything.
struct RootView: View {
    @EnvironmentObject var store: AppStore

    var body: some View {
        ZStack {
            AppBackground()

            VStack(spacing: 0) {
                activeScreen
                    .frame(maxWidth: .infinity, maxHeight: .infinity)
                    .transition(.opacity.combined(with: .move(edge: .bottom)))

                VStack(spacing: 8) {
                    if store.current != nil {
                        MiniPlayer(engine: store.engine)
                    }
                    BottomNav()
                }
                .padding(.horizontal, 12)
                .padding(.bottom, 6)
            }
            .animation(.easeOut(duration: 0.28), value: store.screen)
            .animation(.easeOut(duration: 0.25), value: store.current?.title)
        }
        .fullScreenCover(isPresented: $store.showNowPlaying) {
            NowPlayingScreen(engine: store.engine)
                .environmentObject(store)
        }
    }

    @ViewBuilder private var activeScreen: some View {
        switch store.screen {
        case .home:      HomeScreen()
        case .search:    SearchScreen()
        case .radio:     RadioScreen()
        case .library:   LibraryScreen()
        case .sources:   SourcesScreen()
        case .playlist:  PlaylistDetailScreen()
        case .settings:  SettingsScreen()
        case .equalizer: EqualizerScreen()
        }
    }
}
