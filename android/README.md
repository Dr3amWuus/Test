# NOVA · SOUND — Android

Jetpack Compose app. `minSdk 24`, `targetSdk 34`. Phone UI with demo data is
implemented; Android Auto and the tablet master‑detail layout are on the
[roadmap](../docs/ROADMAP.md).

## Build

```bash
cd android
./gradlew assembleDebug          # → app/build/outputs/apk/debug/app-debug.apk
# or: ./gradlew installDebug      # build + install on a connected device
```

Or open the `android/` folder in **Android Studio** (Koala or newer) and Run.
First sync downloads AGP 8.5, Kotlin 2.0, Compose BOM and Media3.

Demo audio streams from SoundHelix over the network; `usesCleartextTraffic` is on
for the demo — tighten before shipping.

## Layout

```
app/src/main/java/com/novasound/app/
├── AppConfig.kt         ← app name lives here (also res/values/strings.xml)
├── MainActivity.kt
├── model/               Track, Playlist, Mix, EqState, Screen, UiState pieces
├── data/                DemoCatalog, MusicLibraryService (Demo now, Jellyfin later)
├── playback/            PlaybackController (Media3 ExoPlayer)
├── state/               AppState (ViewModel + UiState — the state machine)
└── ui/
    ├── theme/           Palette, Type, TextStyles, Covers, background + glass
    ├── components/      BottomNav, MiniPlayer, TrackRow, CoverArt, common bits
    ├── screens/         Home, Search, Library, NowPlaying (+concepts), Radio,
    │                    Sources, Settings, Equalizer, PlaylistDetail, panels
    └── RootScreen.kt    app shell
```

## Notes

- **App name**: `AppConfig.DISPLAY_NAME` / `WORDMARK` + `res/values/strings.xml`
  (`app_name`, the launcher label).
- **Android Auto**: playback runs on **Media3 ExoPlayer**, the right foundation.
  The next step is a `MediaLibraryService` + `MediaSession` and the automotive
  manifest metadata (see ROADMAP). The `FOREGROUND_SERVICE_MEDIA_PLAYBACK`
  permission is already declared.
- **Equalizer** is visual‑only; wiring it to `android.media.audiofx.Equalizer` on
  the ExoPlayer audio session id is tracked in the roadmap.
- **Fonts** are lowercase‑named copies under `res/font/` (Android resource naming).
- Not compiled in the generation environment (no Android SDK there) — the first
  local `./gradlew assembleDebug` is the real check.
