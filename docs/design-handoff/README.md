# Handoff: NOVA · SOUND — Retro Hybrid Music Player

## Overview

NOVA · SOUND is a music player app concept that blends the core interaction patterns of Spotify / YouTube Music / SoundCloud with a self-hosted Jellyfin media server as its main backend, plus local on-device files as a secondary source. It supports full playback (play/pause/next/prev/shuffle/repeat), a draggable play queue, playlists (user-created and built-in), algorithmic "mixes," a song-based radio feature, search with history, a media library (playlists/songs/history/downloads), a visual (non-functional) EQ, and offline downloads (UI only — no real file storage).

The app is designed across **three form factors**, each its own file:
1. **Phone** (`Retro Music - Phone.dc.html`) — the primary, full-featured experience, framed in an iOS device shell.
2. **Tablet** (`Retro Music - Tablet.dc.html`) — a landscape master-detail layout (browsing content on the left, a persistent Now-Playing dock on the right), no device frame.
3. **Car** (`Retro Music - Auto.dc.html`) — a simplified widescreen dashboard for CarPlay/Android Auto style use, wrapped in a generic head-unit bezel, with large touch targets, a Now Playing tab, a Browse tab, and a Split/dashboard view (map placeholder + stacked widgets including a compact media control card).

## About the Design Files

**The files in this bundle are design references built in HTML/CSS/JS — they are prototypes demonstrating exact visual design and intended interaction behavior. They are NOT production code to copy/paste.**

Your task is to **recreate these designs pixel-for-pixel in your target codebase's existing environment** (React Native, Flutter, native iOS/Android/SwiftUI/Kotlin, etc.), following that environment's established conventions, component libraries, and state-management patterns. If no environment/stack exists yet for this project, choose the framework best suited to a cross-platform music app with CarPlay/Android Auto support and implement the designs there.

Everything described below (colors, spacing, type, states, behavior) should be treated as the spec.

## Fidelity

**High-fidelity (hifi).** All three files are pixel-perfect mockups with final colors, typography, spacing, iconography, and interaction logic already wired up in the prototype (using fake/demo data and placeholder audio). Recreate the UI and behavior precisely.

Important caveat: **this is a UI prototype only.** There is no real backend. Playback uses public demo MP3s (SoundHelix) as stand-ins, "Jellyfin connect" is a fake 1.2s delayed success with no real auth/streaming, downloads only toggle a flag in memory, and the EQ is visual-only (its sliders don't touch real audio — seek `initAudioGraph` comments in the phone file's logic for why: Web Audio + cross-origin demo audio didn't work reliably in the prototyping sandbox). All of this needs real implementation:
- Real Jellyfin API integration (auth, library browsing, transcoded/direct-play streaming)
- Real local file storage for downloads
- Real Web Audio / native audio EQ pipeline
- Real CarPlay (MPNowPlayingInfoCenter / CarPlay framework) and Android Auto (MediaBrowserService) integration for the car view — the "Auto" file is a visual reference for that UI, not an implementation of either SDK

## Visual Language (applies to all three screens)

- **Aesthetic**: dark "retro-futurist / synthwave" — a pixel-art-adjacent, neon-on-void look (think old CRT/game-console branding), NOT a 70s earth-tone look. Deep space-purple background, neon purple/magenta/teal accents, translucent glass panels, soft neon glows.
- **Background**: `radial-gradient(130% 90% at 50% -15%, #3a1266 0%, #1a0838 42%, #0b0417 100%)` on a `#0b0417` body. Two soft blurred radial-gradient blobs are layered on top for atmosphere (magenta top-right, teal mid-left, both `filter: blur(6px)`, low opacity, `pointer-events: none`).
- **Fonts** (Google Fonts, loaded via `<link>` in `<helmet>`):
  - `Press Start 2P` (class `.ps`) — pixel headers, section labels, badges, buttons. Always used at small sizes (8–24px) with generous `letter-spacing` on section labels.
  - `VT323` (class `.vt`) — secondary/meta text: artist names, durations, timestamps, counts, body copy that should feel "terminal-like."
  - `Pixelify Sans` (weights 400/500/600/700) — the base body font for titles/track names (`font-weight: 600` for track/playlist titles).
- **Color tokens**:
  - Background base: `#0b0417`
  - Background gradient stops: `#3a1266`, `#1a0838`, `#0b0417`
  - Primary accent (purple): `#b06bff`
  - Secondary accent (magenta): `#e64bd4`
  - Accent gradient (primary buttons, progress fill, glow): `linear-gradient(120deg, #b06bff, #e64bd4)`
  - Teal accent (Jellyfin/online/success): `#38e0d8`
  - Amber accent (local/device source): `#e0a53f`
  - Muted text/secondary: `#9d8fb8`
  - Body text: `#f1e9ff` / `#fff`
  - Source tag colors: Jellyfin = `#38e0d8`, Lokal (local) = `#e0a53f`
  - Track/album cover placeholder gradients (8-color palette used for avatars/covers without real art): see `covers` getter in the logic class of any file — `a` through `h`, each a 135deg two-stop gradient (purple, magenta, teal, indigo, pink, blue, lilac, teal-violet).
- **Glass panel** (`.rmglass` class, used everywhere for cards/rows/nav/modals):
  ```css
  background: rgba(255,255,255,.05);
  backdrop-filter: blur(14px) saturate(140%);
  border: 1px solid rgba(176,107,255,.24);
  box-shadow: 0 6px 26px rgba(0,0,0,.45), inset 0 1px 0 rgba(255,255,255,.12);
  ```
- **Interactive press feedback**:
  - `.rmrow` (list rows): `transform: scale(.985)` + tinted background on `:active`, transition `.12s ease`.
  - `.rmtile` (buttons/tiles): `transform: translateY(2px) scale(.97)` on `:active`, transition `.18s cubic-bezier(.2,.8,.2,1)`.
- **Radii**: small chips/badges 4–7px, rows/cards 9–16px, big buttons/art 12–18px, circular play buttons 50%.
- **Motion**: fade-in-up on screen mount (`rmfade`, .4s ease, `translateY(10px)→0` + opacity), slide-up for the Now Playing sheet and bottom modals (`rmslideup`/`rmpopin`), a pulsing dot for "connected" status (`rmpulse`), an EQ bar bounce loop (`rmeq`), disc/reel spin (`rmspin`).
- **Iconography**: no icon font/library — icons are hand-drawn inline SVG paths (nav icons: home/search/library/settings, stroke-based, `stroke-linecap: square`, `shape-rendering: crispEdges` for a pixel look) or Unicode glyphs (▶ ⏮ ⏭ ↻ ⤨ ☰ ✕ ◈ ▤ etc.) sized via `font-size`.

## Screens / Views — Phone (primary file)

The phone file is an iOS-framed (402×874) single-page app with a persistent bottom nav and a full-screen Now Playing sheet. Screens (all inside one scrollable region, switched via state, not routing):

### 1. Home
- Header: small "▶ NOVA · SOUND" wordmark label, big "GUTEN ABEND" (Press Start 2P, 15px→ +2 in some variants), a "connected to server" status line with pulsing teal dot.
- **Kurzwahl** (Quick Picks): 2-column grid of 6 tiles (glass rows, 54px tall), each either a song (cover image) or a playlist (2×2 image collage). Populated from the user's most-played songs/playlists (ranked by play count), not hardcoded.
- **Deine Mixe**: horizontally-scrolling row of 6 algorithmic "mix" tiles (146×146px 2×2 collage art + MIX badge, title, subtitle).
- **Zuletzt gehört**: vertical list of the 4 most recently played tracks (glass rows with cover, title, artist, source tag).

### 2. Search
- Search field in a glass pill (magnifying-glass icon button that submits, text input, clear "✕" when non-empty).
- Live-filtered results (songs matched by title/artist substring, playlists matched by name) shown as a list with type badge (♪ SONG / ▤ PLAYLIST), or a "no results" empty state.
- When the field is empty: recent search history list (tap to re-search, "✕" to remove one).

### 3. Radio
- Hero card (colored gradient cover) showing the seed track, an animated 4-bar EQ visualization in the corner, and a "RADIO STARTEN" pill button.
- "Generierte Queue" list (numbered rows) of generated follow-up tracks.
- "Schnell-Radios" — a wrapped row of quick radio-mood chips (favorites, energy boost, sleep, server-only, similar-to-today) — decorative in the prototype.

### 4. Mediathek (Library)
- Scope-chip tab row: Playlists / Songs / Verlauf (history) / Downloads.
- **Playlists tab**: a "Quellen" (Sources) teaser card linking to the Sources screen, a dashed "+ Neue Playlist erstellen" button, then the full playlist list (4 built-in + any user-created ones).
- **Songs tab**: full track list with an inline download-toggle glyph (⇩ → ✓, with a brief scale-pulse animation) per row.
- **Verlauf tab**: chronological play history, or an empty state.
- **Downloads tab**: only-downloaded tracks with a total-size label, or an empty state.

### 5. Sources
- Back button, "QUELLEN" header.
- Jellyfin server card: name, "HAUPT-ANBIETER" badge, URL, online status dot, song/album/quality stat chips, "BIBLIOTHEK SCANNEN" button, a "⚙" button that opens the Jellyfin Connect modal, last-sync line.
- Local storage card: device icon, storage-used/free stats with a progress bar.
- "+ Quelle hinzufügen" dashed button (decorative).
- "Bibliotheks-Gesundheit" (library health) card: duplicate/missing-tag/low-bitrate stat tiles, a scan button that runs a ~1.8s fake scan and reduces the counts, a status line.

### 6. Playlist detail
- Full-bleed colored header (playlist cover color, gradient fade to background) with back button, large initial-letter art tile, playlist name, track count.
- Play (filled triangle), Shuffle-play (⤨), and Download-all buttons.
- Track list (cover, title, artist, per-track download toggle, duration).

### 7. Settings
- Back button, "EINSTELLUNGEN" header.
- Audio section (glass card, divided rows): Equalizer link (shows current preset name, opens Equalizer screen), Audio-quality chip picker (FLAC/320/256/128), Crossfade toggle, Gapless-Wiedergabe toggle (iOS-style pill switches).
- App section: version label.

### 8. Equalizer
- Back button, "EQUALIZER" header, master on/off pill switch, subtitle.
- Preset chips (Flat/Retro/Bass/Vokal/Elektro/Akustik) + a "★ EIGENER EQ" chip that only appears once a custom EQ has been saved.
- 8-band vertical slider rack (60Hz–16kHz), each band draggable (`pointerdown`+`pointermove`) from -12dB to +12dB, with a live gain readout above each band and a scale label below. Disabled/dimmed (`opacity`) when master switch is off.
- "★ Als eigenen EQ speichern" button — persists the current band values to `localStorage` under key `rm_customEq`.

### 9. Mini player (persistent, shown above the bottom nav whenever a track is loaded and the full player isn't open)
- Thin scrubbable progress bar, cover, title/artist/source, prev, play/pause, next.
- Tapping the row (not the buttons) opens the full Now Playing sheet.

### 10. Bottom nav
- 4 tabs: Start (home icon), Suche (search icon), Mediathek (library icon), Mehr (hamburger-lines icon → Settings). Active tab gets a purple/magenta gradient pill background, brighter icon/label color, and a thicker icon stroke.

### 11. Now Playing (full-screen sheet, slides up over everything)
- Top bar: close (▼) button, centered "LÄUFT · <source>" + context label (radio/playlist/supermix), a "Radio" button (adds similar-genre tracks to the queue, with a press-scale pulse animation).
- Center: one of 3 **swappable "concept" visualizations** (a `playerConcept` design-time prop, not user-facing):
  - **Vinyl** (default): a rotating record disc (rotation driven by `audioElement.currentTime * 90deg`, synced via `requestAnimationFrame`) with the cover art inset as the label, a spindle hole, and an animated tonearm that lifts/lowers with play state.
  - **Kassette**: a cassette-tape shape with two spinning reels (CSS `rmspin` animation, paused when not playing) and a "SIDE A" readout.
  - **Albumkarte**: a simple large square cover-art card with a duration badge.
- Title/artist (Press Start 2P / VT323).
- Scrubbable progress bar with a draggable thumb, current/total time labels.
- Transport row: shuffle toggle, prev, big gradient play/pause circle (76px), next, repeat cycle (off → all → one, with a small "1" badge in "repeat one" mode). All icon buttons tint to magenta and full opacity when active, otherwise white/reduced opacity.
- Secondary row: "LISTE" (toggle inline queue panel) and "SAVE" (toggle inline save-to-playlist panel).
- Inline **queue panel** (glass card, expands below controls): drag-handle (⠿) reorderable rows (`pointerdown`+`pointermove`, reprojected via `elementFromPoint`), track index, cover swatch, title.
- Inline **save-to-playlist panel**: "+ Neue Playlist erstellen" row, then a checklist of playlists with an animated checkmark toggle per playlist.

### 12. Modals (overlay the whole screen, including Now Playing, via a dark backdrop + bottom sheet)
- **Create Playlist**: name input, "Erstellen" button. If triggered from the Save panel, the new playlist is auto-seeded with the current track and the Save panel reopens afterward.
- **Jellyfin Connect**: server URL / username / password inputs, a "Verbinden" button that shows a ~1.2s "Verbinde…" loading state before closing.

## Screens / Views — Tablet

Landscape (1280×800), no device frame, split into:
- **Left pane** (flexible width, scrollable): the same screens as phone (Home/Search/Radio/Mediathek/Sources/Playlist/Settings/Equalizer), reflowed for width — quick picks become a 3-column grid, songs/playlists/history become 2-column grids, everything sized up slightly for touch (see Design Tokens below for the tablet-specific size bump).
- **Right pane** (fixed 400px, persistent, glass panel): a permanent Now-Playing dock — same visual concept (vinyl/tape/card), title/artist, scrub bar, transport controls, Radio/Liste/Save buttons, and the same inline queue/save panels as the phone's Now Playing sheet — always visible, no "open/close" step. Shows an empty state ("KEIN TITEL AUSGEWÄHLT") when nothing is playing.
- **Bottom nav**: same 4 tabs, centered pill group instead of edge-to-edge.
- Modals (Create Playlist, Jellyfin Connect) are centered dialogs (not bottom sheets) at this size.

### Tablet-specific size tokens (vs. phone)
All font-sizes are uniformly ~2px larger than the phone file at every step (e.g. phone 15px → tablet 17px; phone 8px → tablet 10px; the one 34px value → 38px). Touch targets are enlarged: quick-pick row height 58→66px, quick-pick art 52×58→58×66px, mix tiles 156→174px, track-row art 48→54px (and 50→56, 44→50, 42→48 for the other row-art sizes used across screens), right-dock transport buttons 46→52px, main play circle 76→86px, playlist header art 104→116px, playlist play/shuffle buttons 54→60px, bottom-nav icons 20→24px with more generous padding (9px 22px → 13px 26px) and gap (8→12px).

## Screens / Views — Car (CarPlay / Android Auto)

Widescreen (1040×560 outer bezel containing a 960×480 screen), wrapped in a **generic** dark head-unit bezel — intentionally not a recreation of Apple's or Google's actual system chrome/branding, since that's proprietary. A top status row (clock, "▶ NOVA · SOUND" wordmark, "Verbunden mit Auto" + pulsing dot) sits above a 2-tab strip:

### Tab 1: Wiedergabe (Now Playing)
- Large art (vinyl or card concept) on the left (224×224px), transport info on the right: source/status label, title, artist (large type, single-line ellipsis), scrub bar, and an oversized transport row (shuffle 56px, prev/next 64px, play/pause circle 86px, repeat 56px) — all touch targets far larger than the phone for driving-safety.
- On load with nothing selected, a random track from the catalog is picked and shown (visible, not auto-playing) instead of an empty "no track" state — since a car dashboard should never look empty at a glance.

### Tab 2: Bibliothek (Browse)
- A horizontally-scrolling playlist row (150×150px tiles) and a 2-column song grid, both large-hit-area rows. Tapping any item plays it and jumps to the Wiedergabe tab.

### Tab 3: Geteilte Ansicht (Split dashboard)
- Demonstrates the "split view" pattern common to both CarPlay and Android Auto (multiple live widgets side-by-side with a map/nav app): a generic map placeholder (grid pattern + drawn route line + pin + ETA strip — not a real map, not any real map provider's styling) on the left, and a stacked widget column on the right: a generic turn-by-turn instruction card, a compact media-control widget (small cover swatch, title/artist, prev/play/next), and a generic calendar/event card. This tab is a **layout reference for how the media widget should look/behave inside a real split-view dashboard** — it is not wired to any real navigation or calendar data.
- All three cards/tiles in this tab share one `cardRadius` token (16px) — keep nav/media/event cards visually consistent as a family, distinct from the fully-circular transport buttons.

## Interactions & Behavior (state machine, applies conceptually to all three files — implementation is duplicated per file for prototyping simplicity, but should be shared in the real app)

- **Playback**: `play(track)` builds a queue by rotating the full catalog starting at the tapped track, then calls `playQueue(list, index)`, which sets `<audio>.src`, seeks to 0, calls `.play()`, and updates `current`/`isPlaying`/`queue`/`queueIndex`. Every play is pushed to `history` (also incrementing a `playCounts` map used to rank Home's Quick Picks) and, if a car concept visual needs it, starts the disc-spin RAF loop.
- **Pause/resume**: toggles `isPlaying`, calls `.play()`/`.pause()` on the underlying `<audio>`, starts/stops the spin loop.
- **Next/Prev**: `stepQueue(±1)` wraps around the queue length and re-plays via `playQueue`.
- **Shuffle**: toggling shuffle randomizes everything **after** the currently-playing item (Fisher–Yates on `queue.slice(queueIndex+1)`), storing the original order in `origQueue` so un-shuffling restores it while keeping the current track in place.
- **Repeat**: cycles `off → all → one`. `one` restarts the same track on `ended`; `all` advances to the next track and wraps at the end; `off` advances until the last track, then stops and resets the disc rotation.
- **Scrubbing**: `pointerdown` on the progress bar computes a percentage from `clientX` vs. the bar's bounding rect and sets `audio.currentTime`; a `pointermove`/`pointerup` pair on `window` lets the user drag.
- **Queue reorder** (Now Playing / tablet dock): `pointerdown` on a drag handle starts tracking `pointermove`, using `document.elementFromPoint` to find which row is currently under the cursor (`data-qoffset` attribute) and splicing the dragged item to that position live; opacity-dims the dragged row.
- **Radio**: "Radio" button in Now Playing adds up to 3 not-already-queued tracks to the end of the queue, preferring same-genre tracks over the general catalog/radio pool, and opens the queue panel; has a brief press-scale animation.
- **Search**: filters the in-memory catalog by substring match on title/artist (songs) or name (playlists) on every keystroke; submitting (via the search-icon button, or picking a result) records the query into a capped (6-item) `searchHistory` array, de-duplicated case-insensitively, most-recent-first.
- **Playlists**: built-in playlists are hardcoded data; user playlists are created via a name-only modal, assigned the next color in an 8-color rotation, and can be seeded with a track if creation was triggered from the Now Playing "Save" flow. Save/unsave a track from a playlist is a simple array include/exclude toggle per playlist ID.
- **Downloads**: a `title → true` map toggled per track; playlist-level "download all" bulk-sets every track title in that playlist. No real file I/O — implement real download/caching in the production app.
- **Jellyfin connect**: fully fake — sets a `jfConnecting` flag, waits 1.2s via `setTimeout`, then flips to `jfConnected: true` and closes the modal. **Must be replaced with real Jellyfin authentication (`/Users/AuthenticateByName`) and persisted, refreshable credentials.**
- **Library health scan**: fake — sets a "scanning…" status, waits 1.8s, then decrements the duplicate/missing-tag counters and shows a "just now" status.
- **Navigation / back stack**: a single `screen` state string plus one `prevScreen` value. Entering a sub-screen (Sources, Playlist, Settings, Equalizer) captures the *current* screen into `prevScreen`; the back button restores `prevScreen` **and immediately resets `prevScreen` to `'home'`**, and tapping a bottom-nav tab also resets `prevScreen` to `'home'` — both exist specifically to prevent a bug where pressing "back" twice in a row from a nested screen (e.g. Settings → Equalizer → back → back) could loop back to itself instead of continuing outward. Recreate this "reset after use" rule if you keep a single-slot back pointer; a proper navigation stack (as most native frameworks provide) sidesteps the issue entirely and is preferable.
- **Equalizer bands**: `pointerdown` on a band track computes gain from vertical position (-12..+12 dB) and updates that band live (label switches to "Manuell" preset); presets replace all 8 band values at once; "save as custom EQ" persists the 8 values to `localStorage`.

## State Management

Minimum state shape needed per the phone file (tablet/car are subsets):
- `screen: string`, `prevScreen: string` — current view + single-slot back target (replace with a real nav stack).
- `current: Track | null`, `isPlaying: boolean`, `queue: Track[]`, `queueIndex: number`, `shuffle: boolean`, `origQueue: Track[]`, `repeat: 'off'|'all'|'one'`, `dragIndex: number`, `curTime`, `durTime`.
- `history: string[]` (track titles, most-recent-first, capped at 20), `playCounts: {[title]: number}`, `plPlayCounts: {[playlistId]: number}`.
- `libTab: 'playlists'|'songs'|'verlauf'|'downloads'`.
- `customPlaylists: {id,name,initial,cover,src,srcColor}[]`, `playlistSongs: {[playlistId]: string[]}` (track titles).
- `searchQuery: string`, `searchHistory: string[]`.
- `downloads: {[title]: boolean}`, `downloadPulse: string|null` (transient, for the toggle animation).
- `eq: {enabled: boolean, preset: string, bands: number[8]}`, `customEq: number[8]|null` (persisted).
- `quality: string`, `crossfade: boolean`, `gapless: boolean`.
- `health: {dupes, missingMeta, lowBitrate, scanning, status}`.
- `showJellyfinConnect/showCreatePlaylist/showSavePicker/showQueue: boolean` (panel visibility), `jfUrl/jfUser/jfPass/jfConnecting/jfConnected`, `newPlaylistName`, `pendingSaveTrack`.
- `plId: string` (which playlist detail is open).

Data fetching to implement for real: Jellyfin auth + library browse + streaming URLs; local file system access for downloads; persistence for playlists/history/EQ/settings beyond the single `localStorage` EQ key already used in the prototype.

## Design Tokens

**Colors**
| Token | Hex |
|---|---|
| App background | `#0b0417` |
| Background gradient mid | `#1a0838` |
| Background gradient top | `#3a1266` |
| Primary accent (purple) | `#b06bff` |
| Secondary accent (magenta) | `#e64bd4` |
| Teal accent (Jellyfin/online) | `#38e0d8` |
| Amber accent (local/device) | `#e0a53f` |
| Muted/secondary text | `#9d8fb8` |
| Body text | `#f1e9ff` / `#ffffff` |
| Success (downloaded check) | `#8fe36a` |
| Glass panel fill | `rgba(255,255,255,.05)` |
| Glass panel border | `rgba(176,107,255,.24)` |

**Cover/avatar gradient palette** (8 slots `a`–`h`, all `135deg` two-stop linear gradients):
`a` `#b06bff → #6a2ec9`, `b` `#e64bd4 → #8a2f9e`, `c` `#38e0d8 → #1f6fb0`, `d` `#7a5cff → #3a1e8f`, `e` `#ff7ab0 → #b0308a`, `f` `#5cc6ff → #5a3ce0`, `g` `#c79bff → #e64bd4`, `h` `#38e0d8 → #7a5cff`.

**Typography**
| Role | Font | Notes |
|---|---|---|
| Pixel headers / labels / buttons | Press Start 2P | 6–24px, wide letter-spacing on section labels |
| Meta / secondary / numeric | VT323 | 14–24px |
| Titles / body | Pixelify Sans | weight 600 for track/playlist titles, 400 elsewhere |

**Spacing / radius**: 4px badge radius, 6–9px small chip/icon radius, 10–16px card/row radius, 50% for circular buttons/discs. Base spacing unit is roughly 4px increments (4/6/7/8/9/11/12/14/16px paddings and gaps throughout).

**Shadows / glow**: cards use `box-shadow: 0 6–12px 22–34px rgba(0,0,0,.45–.55), inset 0 0 0 1px rgba(255,255,255,.12–.18)`; accent glows use the accent color at `rgba(…,.3–.7)` in a soft blurred `box-shadow` or `text-shadow`.

## Assets

- **Fonts**: Google Fonts — `Press Start 2P`, `Pixelify Sans` (400/500/600/700), `VT323`. Loaded via standard `<link>` tags; no self-hosted font files.
- **Cover art**: no real artwork — placeholder photos are pulled live from `https://picsum.photos/seed/<slug>/300/300` (deterministic per track via a slug) and gradient tiles (see palette above) are used where a photo isn't appropriate (search result icons, radio queue icons, etc.). **Replace with real Jellyfin-provided artwork and/or user-uploaded local file art in production**; do not ship a dependency on picsum.photos.
- **Icons**: none from an icon font/library — hand-authored inline SVG paths for the 3 nav glyphs (home/search/library) plus Unicode symbol glyphs sized via CSS `font-size` for everything else (▶ ⏮ ⏭ ↻ ⤨ ☰ ✕ ◈ ▤ ♪ ◷ ⠿, etc.). A production app should use a proper icon set/library instead of relying on Unicode glyph rendering across platforms.
- `ios-frame.jsx` is only a device-mockup bezel used to preview the phone design in a browser — it has no bearing on the real iOS app's chrome and should not be ported.

## Screenshots

`screenshots/` contains reference captures of the live prototypes for quick visual context (the `.dc.html` files themselves remain the source of truth for exact pixels/behavior):
- `01-01/02-01/03-01-phone-home.png` — phone: Home screen → mini player after selecting a track → full Now Playing sheet.
- `04-tablet-home-dock.png` — tablet: Home (left pane) with the persistent Now-Playing dock (right pane).
- `01-05/02-05/03-05-auto-nowplaying.png` — car: Wiedergabe (Now Playing) tab → Bibliothek (Browse) tab → Geteilte Ansicht (split dashboard) tab.

## Files

- `design-files/Retro Music - Phone.dc.html` — primary phone UI + all interaction logic (the most complete reference; tablet/car reuse its patterns).
- `design-files/Retro Music - Tablet.dc.html` — landscape tablet master-detail layout.
- `design-files/Retro Music - Auto.dc.html` — CarPlay/Android Auto dashboard reference (Now Playing / Browse / Split tabs).
- `design-files/support.js` — shared runtime helper used by the prototyping tool that renders these `.dc.html` files (template binding, `sc-if`/`sc-for` control flow, etc.). **Not something to port** — it's an artifact of how these prototypes render in the design tool, not a library to include in the real app.
- `design-files/ios-frame.jsx` — the iOS device bezel used only for previewing the phone file; not part of the real app.

Each `.dc.html` file is self-contained: open it directly in a browser to see and click through the live prototype. The `<script>` block near the bottom of each file (the `class Component extends DCLogic { ... }` section) contains all the interaction logic described above and is the most precise reference for exact behavior — read it alongside this README.
