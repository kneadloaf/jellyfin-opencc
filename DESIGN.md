# Design

## Core principles

- **Universal native-picker switching:** Switching happens through Jellyfin's built-in subtitle picker using paired virtual tracks, working uniformly across Official Jellyfin Mobile (iOS / Android), Jellyfin for Android TV, Swiftfin (iOS / Apple TV), and Jellyfin Web without DOM injection or third-party UI plugins.
- **Neutral, locale-agnostic defaults:** Fresh installs default to neutral Standard Traditional (`s2t`) with auto-derived target language and track labels from `OpenCcProfileCatalog`, rather than privileging any single regional variant.
- **Guided first-time setup:** A 3-step onboarding wizard helps new users choose their conversion direction and regional standard, preview track labels, and test live output before activating.
- **Transparent licensing:** Include a compact open-source attribution footer in the Dashboard UI alongside `THIRD_PARTY_NOTICES.md`.

## Virtual track naming

- When `TargetLanguage` or `VirtualTrackLabel` is left blank, both resolve automatically from `OpenCcProfileCatalog` for the selected profile (for example, `zh-Hant` / `Traditional (OpenCC)` for `s2t`, `zh-TW` / `繁體中文 (台灣, OpenCC)` for `s2tw`/`s2twp`, `zh-HK` / `繁體中文 (香港, OpenCC)` for `s2hk`/`s2hkp`, `zh-Hans` / `简体中文 (OpenCC)` for `t2s`/`tw2sp`/`hk2sp`, `ja` / `日本語漢字 (OpenCC)` for `t2jp`).
- Generic source track titles such as `Chinese (Simplified)` or `简体中文` are replaced cleanly by the virtual label instead of stacking conflicting script names, while distinguishing titles (such as `简中特效` or `Director's Commentary`) are preserved as `<source title> (<virtual label>)`.

## Dashboard configuration page & onboarding (`configPage.html`)

- Uses Jellyfin's native Dashboard form controls (`emby-select`, `emby-input`, `emby-checkbox`, `emby-button`) so light and dark themes inherit Jellyfin's theme variables automatically.
- Mobile-first responsive layout: single-column flow, `16px` minimum input font size to prevent mobile auto-zoom, `>= 44 px` tap targets, single-line horizontally scrollable direction chip strip with right-edge fade, `prefers-reduced-motion` support, and zero horizontal scrolling on narrow viewports (`320 px` / `390 px`).
- **3-step guided onboarding wizard** (shown automatically until `OnboardingCompleted` is true, with "Skip to all settings" and a permanent "Run setup guide" button):
  1. **Dialect & direction:** Group filter chips (`Simplified → Traditional`, `Traditional → Simplified`, `Traditional ↔ Regional Traditional`, `Chinese ↔ Japanese Kanji`), descriptive dialect cards, and punctuation toggle.
  2. **Track & detection:** Live subtitle-picker preview, optional custom language/label overrides, and plain-language track matching toggles.
  3. **Test & activate:** Automatic live OpenCC conversion preview using the selected dialect's sample text, settings summary, and one-tap "Save & enable".
- Full settings view includes a grouped profile selector backed by `/Plugins/OpenCC/profiles`, one-tap reset to profile defaults, Clear cache with immediate feedback, a live conversion test box with profile sample loader, and the open-source attribution footer.
