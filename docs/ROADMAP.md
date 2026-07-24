# Roadmap

Status of the build and what's next, in rough priority order. The first pass
delivered the **foundation + phone UI with demo data** on both platforms; below is
everything still to do to reach a shippable self‑hosted player with CarPlay,
Android Auto and tablet support.

## Legend
✅ done · 🚧 partial / scaffolded · ⏭️ not started

---

## 1. Phone UI polish (🚧)
The primary screens are implemented on both platforms. Remaining fidelity work:
- Queue **drag‑to‑reorder** in Now Playing / dock (iOS: `.onMove`; Android: a
  reorderable modifier). Currently the queue panel is read‑only.
- Tonearm / reel micro‑animations and the fade‑in‑up mount transitions can be
  taken closer to the prototype's `rmfade` / `rmslideup` timings.
- Real cover art wiring (see §4) — today all art is gradient placeholders.

## 2. CarPlay (iOS) & Android Auto (Android) (⏭️)
The playback layer is already the right one on both sides, which is the hard part:
iOS publishes to `MPNowPlayingInfoCenter`; Android plays through Media3 ExoPlayer.

**CarPlay**
- Add the CarPlay entitlement (`com.apple.developer.carplay-audio`) and request it
  from Apple.
- Add a `CPTemplateApplicationSceneDelegate`; build the UI from CarPlay templates
  (`CPListTemplate` for Browse, `CPNowPlayingTemplate` for playback). CarPlay does
  **not** render SwiftUI — it's a fixed template set, so the "Auto" design file is
  a visual reference, not a literal layout.
- Wire `MPRemoteCommandCenter` (play/pause/next/prev/seek) to `AppStore`.
- The split‑view/dashboard tab in the design maps to CarPlay's dashboard/instrument
  cluster surfaces — treat the design's media widget as the spec for that card.

**Android Auto**
- Convert playback into a `MediaLibraryService` (Media3) backed by a `MediaSession`.
- Provide a browse tree via `onGetLibraryRoot` / `onGetChildren` (Playlists, Songs,
  Mixes) and declare `automotiveApp` metadata + `<service>` in the manifest.
- Validate with the **Desktop Head Unit** (DHU).
- Both platforms then reuse the same `AppState`/`AppStore` queue logic.

## 3. Tablet layout (iPad / Android tablets) (⏭️)
The design is a landscape master‑detail: scrollable content on the left, a
persistent Now‑Playing dock (fixed ~400px) on the right, centered bottom‑nav,
centered dialogs.
- iOS: switch on horizontal size class / `UIDevice.userInterfaceIdiom`; reuse the
  same screens with a two‑column `HStack` and hoist Now Playing out of the sheet
  into a permanent right pane. `TARGETED_DEVICE_FAMILY` already includes iPad.
- Android: use `WindowSizeClass`; `Expanded` width → two‑pane Row with the dock.
- Grid reflows: quick‑picks 2→3 col, songs/playlists 1→2 col; +~2px type bump and
  the enlarged touch targets listed in the handoff (§ Tablet‑specific size tokens).

## 4. Real Jellyfin backend (⏭️)
Replace `DemoLibraryService` with a real client behind the **same interface**
(`MusicLibraryService`), so screens don't change.
- Auth: `POST /Users/AuthenticateByName`; persist + refresh the access token
  (Keychain on iOS, EncryptedSharedPreferences on Android).
- Library browse: `/Items` with `IncludeItemTypes=Audio,MusicAlbum,Playlist`.
- Streaming URLs: `/Audio/{id}/universal` (transcode) or `/stream` (direct play),
  respecting the quality setting (FLAC/320/256/128).
- Real artwork: `/Items/{id}/Images/Primary` → replaces gradient placeholders and
  the prototype's picsum photos (which are intentionally **not** shipped).

## 5. Downloads (⏭️)
Today `downloads` is an in‑memory flag map. Implement real caching:
- iOS: `AVAssetDownloadURLSession` (or file download for progressive) into app
  support; play offline copies when present.
- Android: Media3 `DownloadManager` + a `Cache`, or a plain file cache.
- Reflect real sizes in the Downloads tab total.

## 6. Native audio EQ (⏭️)
The Equalizer is visual‑only (the prototype couldn't run Web Audio on cross‑origin
demo audio).
- iOS: route playback through `AVAudioEngine` + `AVAudioUnitEQ` (8 bands matching
  60Hz–16kHz) instead of a bare `AVPlayer`; map the −12…+12 dB band values.
- Android: attach `android.media.audiofx.Equalizer` to the ExoPlayer audio session
  id. Persist the custom EQ (already stored per‑platform).

## 7. Persistence (🚧)
- iOS persists only the custom EQ (`UserDefaults`); Android persists nothing yet.
- Persist playlists, history, play counts, downloads, settings — Core Data /
  SwiftData on iOS, Room / DataStore on Android.

## 8. Shared concerns (⏭️)
- App name: still the **NOVA · SOUND** placeholder — final name is a one‑line change
  per platform (see top‑level README › Renaming the app).
- App icons: placeholder neon play‑mark on Android; iOS `AppIcon` is empty.
- Testing, CI (per‑platform build + lint), crash reporting, analytics.
