# Jellyfin OpenCC Subtitle Converter

A Jellyfin 12.1.x server plugin that converts Chinese and CJK text subtitles on the fly using OpenCC (`OpenccNetLib`), exposing virtual subtitle tracks directly in every client's built-in subtitle picker.

## Project documents

- [README.md](README.md): installation, supported conversion profiles, client compatibility, and usage.
- [ARCHITECTURE.md](ARCHITECTURE.md): components, direction-aware track detection, playback/subtitle request flow, and code map.
- [DESIGN.md](DESIGN.md): Dashboard onboarding wizard, dialect settings UI, and virtual track naming.
- [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md): third-party component credits and license notices (`OpenccNetLib`, OpenCC dictionaries, `ZstdSharp`).
- [LICENSE](LICENSE): MIT license for this project.

## Build and test

Requires the .NET 10 SDK.

```bash
dotnet restore Jellyfin.Plugin.OpenCC.sln
dotnet build Jellyfin.Plugin.OpenCC.sln -c Release
dotnet test Jellyfin.Plugin.OpenCC.sln -c Release
```

## Rules for changes

- Keep `Jellyfin.Controller` and `Jellyfin.Model` with `<ExcludeAssets>runtime</ExcludeAssets>` in `src/Jellyfin.Plugin.OpenCC/Jellyfin.Plugin.OpenCC.csproj` so server host assemblies are never bundled into the plugin folder.
- Keep the plugin self-contained with zero third-party plugin dependencies or `jellyfin-web` DOM injection hacks.
- Keep defaults neutral and locale-agnostic (`s2t` default, auto-derived target language and label from `OpenCcProfileCatalog`, guided onboarding on first run).
- Do not write converted subtitle files into media folders; keep all cache files under Jellyfin's plugin cache directory (`IApplicationPaths.CachePath`).
- Update `ARCHITECTURE.md`, `DESIGN.md`, or `README.md` in the same change whenever behavior or structure changes.
