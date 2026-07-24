# NOVA · SOUND — iOS / iPadOS

SwiftUI app. Targets iOS 16+. Phone UI with demo data is implemented; CarPlay and
the iPad master‑detail layout are on the [roadmap](../docs/ROADMAP.md).

## Build

The Xcode project is generated from [`project.yml`](project.yml) with
[XcodeGen](https://github.com/yonaskolb/XcodeGen) (keeps the repo free of a
merge‑hostile `.xcodeproj`):

```bash
brew install xcodegen        # once
cd ios
xcodegen generate            # → NovaSound.xcodeproj
open NovaSound.xcodeproj
```

Then set your **Development Team** (Signing & Capabilities, or `DEVELOPMENT_TEAM`
in `project.yml`) and run on a simulator or device.

Demo audio streams from SoundHelix over the network, so run with connectivity.
`NSAllowsArbitraryLoads` is enabled for the demo — tighten it before shipping.

## Layout

```
NovaSound/
├── App/            NovaSoundApp, RootView, AppConfig (← app name lives here)
├── DesignSystem/   Palette, Typography, Theme (glass/background), Covers
├── Models/         Track, Playlist, Mix, EQState, Screen, …
├── Data/           DemoCatalog (prototype's fake data, verbatim)
├── Services/       MusicLibraryService (Demo now, Jellyfin later)
├── Playback/       PlaybackEngine (AVPlayer + MPNowPlayingInfoCenter)
├── State/          AppStore (the whole state machine)
├── Components/     BottomNav, MiniPlayer, TrackRow, PlayerConcepts, panels…
├── Screens/        Home, Search, Library, NowPlaying, Radio, Sources,
│                   Settings, Equalizer, PlaylistDetail
└── Resources/      Info.plist + bundled OFL fonts
```

## Notes

- **App name** is `AppConfig.displayName` / `AppConfig.wordmark`. Product/bundle
  name is in `project.yml`.
- **CarPlay**: `PlaybackEngine` already publishes to `MPNowPlayingInfoCenter`, so
  the lock‑screen / Control Center transport works today. A `CPTemplateApplication
  SceneDelegate` + the CarPlay entitlement are the next step (see ROADMAP).
- **Equalizer** is visual‑only; wiring it to `AVAudioEngine` + `AVAudioUnitEQ` is
  tracked in the roadmap.
- Not compiled in the generation environment (no macOS/Xcode there) — the first
  local `xcodegen && build` is the real check.
