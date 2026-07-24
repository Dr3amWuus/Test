# NOVA · SOUND — Cross‑Platform Music Player

> **Working title.** The final app name is not decided yet. Everywhere the UI shows
> a name it reads from **one** config value per platform — change it there and it
> updates across the whole app. See [Renaming the app](#renaming-the-app).

A retro / synthwave self‑hosted music player. Primary backend is a **Jellyfin**
media server, with on‑device local files as a secondary source. Built as **two
native apps** sharing one design language:

| Platform | Stack | Folder |
|---|---|---|
| iOS / iPadOS (+ CarPlay) | Swift · SwiftUI · AVFoundation | [`ios/`](ios/) |
| Android / Tablet (+ Android Auto) | Kotlin · Jetpack Compose · Media3 | [`android/`](android/) |

The visual + interaction spec lives in [`docs/design-handoff/`](docs/design-handoff/)
(the original Claude Design handoff, screenshots, and prototype HTML). That handoff
is the source of truth for pixels and behaviour.

## Status — first pass

This first pass delivers the **foundation + phone UI with demo data**, on both
platforms, from the same spec:

- ✅ Design system — colors, three pixel fonts, glass panels, gradients, cover palette
- ✅ Data model + demo catalog (identical songs/playlists/mixes on both platforms)
- ✅ Playback engine (AVPlayer / Media3 ExoPlayer) with the prototype's queue /
  shuffle / repeat / scrub state machine, wired to the SoundHelix demo MP3s
- ✅ App state store mirroring the prototype's state shape
- ✅ Phone screens: **Home, Suche, Mediathek** (Playlists/Songs/Verlauf/Downloads),
  **Now Playing** (vinyl / cassette / album‑card concepts), **Mini‑Player**, bottom nav
- 🚧 Scaffolded & navigable, to flesh out next: Radio, Quellen, Einstellungen,
  Equalizer, Playlist‑Detail
- ⏭️ Not yet started (see [`docs/ROADMAP.md`](docs/ROADMAP.md)): CarPlay & Android
  Auto integration, tablet master‑detail layout, **real Jellyfin API**, real
  downloads, native audio EQ pipeline

Demo data and the fake "Jellyfin connect" come straight from the prototype and sit
behind a `MusicLibraryService` abstraction, so swapping in the real Jellyfin client
later touches one layer, not the screens.

## Repository layout

```
.
├── ios/                 # SwiftUI app (XcodeGen project.yml → NovaSound.xcodeproj)
├── android/             # Gradle + Compose app
├── assets/fonts/        # Press Start 2P, VT323, Pixelify Sans (OFL) — shared source
├── docs/
│   ├── design-handoff/  # original design spec, screenshots, prototype HTML
│   └── ROADMAP.md       # what's next: CarPlay/Auto, tablet, Jellyfin, EQ
└── README.md
```

## Building

- **iOS** — needs macOS + Xcode. See [`ios/README.md`](ios/README.md).
  (Uses [XcodeGen](https://github.com/yonaskolb/XcodeGen): `cd ios && xcodegen && open NovaSound.xcodeproj`.)
- **Android** — `cd android && ./gradlew assembleDebug` (or open in Android Studio).
  See [`android/README.md`](android/README.md).

Neither app was compiled in the environment where this scaffold was generated
(Linux, no Xcode / Android SDK), so treat the first local build as the real
compile check.

## Renaming the app

The display name is centralised so a rename is a one‑line change per platform:

- iOS — `ios/NovaSound/App/AppConfig.swift` → `AppConfig.displayName` (and the
  `wordmark`). Bundle/product renaming is done in `ios/project.yml`.
- Android — `android/app/src/main/java/com/novasound/app/AppConfig.kt` →
  `AppConfig.DISPLAY_NAME` / `WORDMARK`, plus `app_name` in `res/values/strings.xml`.

## Fonts & licensing

The three pixel fonts are Google Fonts under the **SIL Open Font License 1.1**
(Press Start 2P, VT323, Pixelify Sans) and are bundled per‑platform. Cover art in
the demo uses gradient placeholders; the prototype's `picsum.photos` photos are
**not** shipped — real artwork comes from Jellyfin / local file tags.
