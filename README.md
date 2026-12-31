# Jellyfin OpenCC Subtitle Converter

English | [繁體中文](README.zh-Hant.md)

A self-contained Jellyfin 12.1.x server plugin that converts Chinese and CJK text subtitles on the fly using OpenCC (`OpenccNetLib`), without writing extra subtitle files into your media folders.

## How it works across clients

Whenever a video has an eligible source text subtitle matching your chosen conversion direction, the plugin exposes a paired virtual OpenCC track directly inside the player's built-in subtitle selector. No third-party UI plugins or client modifications are required.

| Client | Built-in subtitle picker (virtual OpenCC track) |
| --- | --- |
| Jellyfin for Android TV | Supported |
| Swiftfin (iOS / Apple TV) | Supported |
| Official Jellyfin Mobile (iOS / Android) | Supported |
| Jellyfin Web / Jellyfin Media Player | Supported |

## Supported conversion profiles

| Group | Profiles |
| --- | --- |
| **Simplified → Traditional** | `s2t` (Standard Traditional — neutral default), `s2tw` (Taiwan), `s2twp` (Taiwan + phrases), `s2hk` (Hong Kong), `s2hkp` (Hong Kong + phrases) |
| **Traditional → Simplified** | `t2s` (Standard Simplified), `tw2s` / `tw2sp` (Taiwan → Simplified), `hk2s` / `hk2sp` (Hong Kong → Simplified) |
| **Traditional ↔ Regional Traditional** | `t2tw` / `t2twp` (→ Taiwan), `t2hk` / `t2hkp` (→ Hong Kong), `tw2t` / `tw2tp`, `hk2t` / `hk2tp` |
| **Chinese ↔ Japanese Kanji** | `t2jp` (Traditional Kyujitai → Japanese Shinjitai), `jp2t` (Japanese Shinjitai → Traditional Kyujitai) |

## Features

- **Guided 3-step onboarding:** First-time setup walks you through picking your conversion direction and regional standard, previewing how the virtual track appears in players, and testing live conversion before enabling.
- **Direction-aware track detection:** Automatically matches Simplified, Traditional, regional (`zh-TW` / `zh-HK`), generic Chinese (`chi`/`zho`/`zh`), or Japanese (`ja`/`jpn`) tracks according to the active profile, with optional external-file script sampling (`ZhoCheck`) to skip files already in the target script.
- **Format-aware parsing:** Preserves timestamps, headers, cue settings, and styling tags in `.srt`, `.vtt`, `.ass`/`.ssa`, Jellyfin JSON (`TrackEvents`), and `.ttml` subtitles—both external files and embedded MKV/MP4 tracks.
- **Zero media-folder clutter:** Converted subtitles are cached under Jellyfin's cache directory (`<CachePath>/opencc-subtitles`) and invalidated automatically when the source file or conversion profile changes.

## Requirements

- **Jellyfin Server:** `12.1.x` (`.NET 10`)
- **Build SDK (optional):** `.NET 10 SDK` (only needed if building from source)

## Installation

### Option A: Jellyfin Plugin Repository (recommended, one-click updates)

1. In Jellyfin, open **Dashboard → Plugins → Manage Repositories** (or **Repositories**).
2. Add a new repository with the URL:

```text
https://raw.githubusercontent.com/kneadloaf/jellyfin-opencc/master/manifest.json
```

3. Open **Catalog**, find **OpenCC Subtitle Converter**, click **Install**, and restart Jellyfin.

### Option B: Install from GitHub Release ZIP

1. Download the latest `jellyfin-opencc_<version>.zip` archive from the [GitHub Releases](https://github.com/kneadloaf/jellyfin-opencc/releases/latest) page.
2. Create a plugin folder inside your Jellyfin data directory, e.g. `<JellyfinData>/plugins/OpenCC Subtitle Converter_<version>/`, and extract the files from the ZIP into it:
   - `Jellyfin.Plugin.OpenCC.dll`
   - `OpenccNetLib.dll`
   - `ZstdSharp.dll`
   - `THIRD_PARTY_NOTICES.md`
3. Restart Jellyfin and verify **OpenCC Subtitle Converter** shows as **Active** under **Dashboard → Plugins**.

### Option C: Build from source

```bash
dotnet restore Jellyfin.Plugin.OpenCC.sln
dotnet build Jellyfin.Plugin.OpenCC.sln -c Release
dotnet test Jellyfin.Plugin.OpenCC.sln -c Release
```

Copy `Jellyfin.Plugin.OpenCC.dll`, `OpenccNetLib.dll`, and `ZstdSharp.dll` from `src/Jellyfin.Plugin.OpenCC/bin/Release/net10.0/` (plus `THIRD_PARTY_NOTICES.md` from the repository root) into `<JellyfinData>/plugins/OpenCC Subtitle Converter_<version>/` and restart Jellyfin.

## How to set up (first-time onboarding)

1. Open **Jellyfin Dashboard → Plugins → My Plugins → OpenCC Subtitle Converter**.
2. On first run, the **Quick setup** guide opens automatically (you can reopen it anytime with **Run setup guide**):
   - **Step 1 — Dialect & direction:** Pick your conversion direction chip (`Simplified → Traditional`, `Traditional → Simplified`, `Traditional ↔ Regional Traditional`, or `Chinese ↔ Japanese Kanji`), choose a specific regional profile (for example `s2t`, `s2twp`, `s2hkp`, `t2s`, or `tw2sp`), and optionally enable quotation/punctuation conversion (`“ ”` ↔ `「 」`).
   - **Step 2 — Track & detection:** Check the live subtitle-picker preview, optionally customize the virtual track label or language code (leave blank to auto-follow the chosen profile), and configure generic `chi`/`zho`/`zh` handling.
   - **Step 3 — Test & activate:** Review the automatic live OpenCC conversion preview for your selected dialect (or paste your own text to test), then tap **Save & enable**.

## How to use during playback

1. Start any movie or episode that has a text subtitle matching your configured source script (`.srt`, `.ass`/`.ssa`, `.vtt`, external or embedded).
2. Open the player's built-in **Subtitles** menu on **Android TV**, **Swiftfin (iOS / Apple TV)**, **Official Jellyfin Mobile**, or **Web**.
3. Pick the paired OpenCC virtual track (for example `Traditional (OpenCC)`, `繁體中文 (台灣, OpenCC)`, `繁體中文 (香港, OpenCC)`, or `简体中文 (OpenCC)`). Conversion runs on the fly and caches automatically so seeks and replays are instant.
4. To switch back to the original track, select the original subtitle track in the same menu.

## How to tweak dialects, labels, and cache later

- **Switch dialect or regional phrases:** Open **Dashboard → Plugins → OpenCC Subtitle Converter**, choose a new profile from the grouped **Conversion profile** dropdown, tap **Use profile default language & label** if you want the track label and language code to update automatically, then tap **Save settings**.
- **Test a profile before saving:** Tap **Load profile sample** in the **Live conversion test** card (or paste any subtitle snippet) and tap **Test conversion**.
- **Avoid duplicate tracks:** Turn on **Skip video if a track in the target script/region already exists** if you only want OpenCC tracks when a video lacks a native track in your target script/region.
- **Clear cached subtitles:** Tap **Clear converted cache** (converted files are also automatically invalidated whenever you change conversion profile or when the source subtitle file changes).

## Troubleshooting & limits

- **No virtual track appears on a video:**
  - Confirm the source subtitle is **text-based** (`.srt`, `.ass`/`.ssa`, `.vtt`, `.ttml`). Image-based Blu-ray/DVD subtitles (`PGS`, `VobSub`) cannot be text-converted.
  - If the track is labeled generically as `chi`/`zho`/`zh`, make sure **Include generic Chinese tracks** is enabled.
  - If **Skip video if a track in the target script/region already exists** is on, turn it off to offer OpenCC alongside existing target-script tracks.
- **Client burn-in transcoding:** Virtual external tracks work whenever a client supports `External` or `Hls` subtitle delivery (all official Web, Mobile, Android TV, and Swiftfin clients do). Forced server-side video burn-in (`SubtitleDeliveryMethod.Encode`) is not supported for virtual streams.

## Project documentation

- [DESIGN.md](DESIGN.md) — Onboarding wizard, dialect settings UI, and virtual track naming.
- [ARCHITECTURE.md](ARCHITECTURE.md) — System components, direction-aware track detection, playback/subtitle request flow, and code map.
- [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md) — Bundled third-party library licenses (`OpenccNetLib`, OpenCC dictionaries, `ZstdSharp.Port`).
- [AGENTS.md](AGENTS.md) — Build/test commands and contributor rules for coding agents.

## License

MIT License — see [LICENSE](LICENSE). Bundled third-party library licenses are listed in [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).
