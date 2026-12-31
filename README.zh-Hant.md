# Jellyfin OpenCC 字幕轉換器

[English](README.md) | 繁體中文

專為 Jellyfin 12.1.x 打造的獨立伺服器外掛，透過 OpenCC（`OpenccNetLib`）即時轉換中文與 CJK 文字字幕，完全不會在你的媒體資料夾中寫入額外的字幕檔案。

## 跨用戶端運作方式

只要影片包含符合所選轉換方向的來源文字字幕，外掛就會直接在播放器的內建字幕選單中提供對應的 OpenCC 虛擬字幕軌。無需安裝第三方介面外掛，也不用修改任何用戶端。

| 用戶端 | 內建字幕選單（OpenCC 虛擬字幕軌） |
| --- | --- |
| Jellyfin for Android TV | 支援 |
| Swiftfin（iOS / Apple TV） | 支援 |
| 官方 Jellyfin Mobile（iOS / Android） | 支援 |
| Jellyfin Web / Jellyfin Media Player | 支援 |

## 支援的轉換設定檔

| 群組 | 設定檔 |
| --- | --- |
| **簡體 → 繁體** | `s2t`（標準繁體 — 預設值）、`s2tw`（台灣繁體）、`s2twp`（台灣繁體＋慣用詞）、`s2hk`（香港繁體）、`s2hkp`（香港繁體＋慣用詞） |
| **繁體 → 簡體** | `t2s`（標準簡體）、`tw2s` / `tw2sp`（台灣繁體 → 簡體）、`hk2s` / `hk2sp`（香港繁體 → 簡體） |
| **繁體 ↔ 地區繁體** | `t2tw` / `t2twp`（→ 台灣繁體）、`t2hk` / `t2hkp`（→ 香港繁體）、`tw2t` / `tw2tp`、`hk2t` / `hk2tp` |
| **中文 ↔ 日文漢字** | `t2jp`（繁體舊字體 → 日文新字體）、`jp2t`（日文新字體 → 繁體舊字體） |

## 功能特色

- **3 步驟引導設定：** 初次使用時會引導你選擇轉換方向與地區用字標準、預覽虛擬字幕軌在播放器中的顯示名稱，並在啟用前進行即時轉換測試。
- **方向感知字幕軌偵測：** 依目前設定檔自動比對簡體、繁體、地區標籤（`zh-TW` / `zh-HK`）、通用中文（`chi`/`zho`/`zh`）或日文（`ja`/`jpn`）字幕軌，並可選用外掛檔案字體抽樣（`ZhoCheck`），自動略過已是目標字體的檔案。
- **保留格式的字幕解析：** 完整保留 `.srt`、`.vtt`、`.ass`/`.ssa`、Jellyfin JSON（`TrackEvents`）及 `.ttml` 字幕的時間軸、標頭、定位設定與樣式標籤，同時支援外掛檔案與內嵌於 MKV/MP4 的字幕軌。
- **不弄亂媒體資料夾：** 轉換後的字幕會快取於 Jellyfin 的快取目錄（`<CachePath>/opencc-subtitles`），當來源檔案或轉換設定檔變更時自動失效更新。

## 系統需求

- **Jellyfin 伺服器：** `12.1.x`（`.NET 10`）
- **建置 SDK（選用）：** `.NET 10 SDK`（僅從原始碼建置時需要）

## 安裝方式

### 方式 A：透過 Jellyfin 外掛存放庫（建議，支援一鍵更新）

1. 在 Jellyfin 中開啟 **控制台 → 外掛 → 管理存放庫**（**Dashboard → Plugins → Manage Repositories** 或 **Repositories**）。
2. 新增存放庫，填入以下網址：

```text
https://raw.githubusercontent.com/kneadloaf/jellyfin-opencc/master/manifest.json
```

3. 開啟 **目錄（Catalog）**，找到 **OpenCC Subtitle Converter**，點擊 **安裝（Install）**，然後重新啟動 Jellyfin。

### 方式 B：從 GitHub Release ZIP 安裝

1. 前往 [GitHub Releases](https://github.com/kneadloaf/jellyfin-opencc/releases/latest) 下載最新的 `jellyfin-opencc_<version>.zip` 壓縮檔。
2. 在 Jellyfin 資料目錄下建立外掛資料夾，例如 `<JellyfinData>/plugins/OpenCC Subtitle Converter_<version>/`，並將 ZIP 內的檔案解壓縮至該資料夾：
   - `Jellyfin.Plugin.OpenCC.dll`
   - `OpenccNetLib.dll`
   - `ZstdSharp.dll`
   - `THIRD_PARTY_NOTICES.md`
3. 重新啟動 Jellyfin，並於 **控制台 → 外掛（Dashboard → Plugins）** 確認 **OpenCC Subtitle Converter** 狀態為 **使用中（Active）**。

### 方式 C：從原始碼建置

```bash
dotnet restore Jellyfin.Plugin.OpenCC.sln
dotnet build Jellyfin.Plugin.OpenCC.sln -c Release
dotnet test Jellyfin.Plugin.OpenCC.sln -c Release
```

將 `src/Jellyfin.Plugin.OpenCC/bin/Release/net10.0/` 內的 `Jellyfin.Plugin.OpenCC.dll`、`OpenccNetLib.dll`、`ZstdSharp.dll`（連同專案根目錄的 `THIRD_PARTY_NOTICES.md`）複製到 `<JellyfinData>/plugins/OpenCC Subtitle Converter_<version>/`，然後重新啟動 Jellyfin。

## 初次設定指南

1. 開啟 **Jellyfin 控制台 → 外掛 → 我的外掛 → OpenCC Subtitle Converter**（**Dashboard → Plugins → My Plugins → OpenCC Subtitle Converter**）。
2. 初次使用時會自動顯示 **Quick setup** 快速設定精靈（日後也可隨時點擊 **Run setup guide** 重新開啟）：
   - **步驟 1 — 地區用字與方向（Dialect & direction）：** 選擇轉換方向（`Simplified → Traditional`、`Traditional → Simplified`、`Traditional ↔ Regional Traditional` 或 `Chinese ↔ Japanese Kanji`），挑選具體地區設定檔（例如 `s2t`、`s2twp`、`s2hkp`、`t2s` 或 `tw2sp`），並可決定是否一併轉換引號與標點符號（`“ ”` ↔ `「 」`）。
   - **步驟 2 — 字幕軌與偵測規則（Track & detection）：** 檢視字幕選單的即時名稱預覽，依需要自訂虛擬字幕軌標籤或語言代碼（留空則自動套用所選設定檔的預設值），並設定是否納入通用中文 `chi`/`zho`/`zh` 字幕軌。
   - **步驟 3 — 測試並啟用（Test & activate）：** 檢視目前所選地區用字的即時 OpenCC 轉換預覽（或貼上自己的文字測試），確認無誤後點擊 **Save & enable**。

## 播放時如何使用

1. 播放任何包含符合來源字體文字字幕的電影或影集（`.srt`、`.ass`/`.ssa`、`.vtt`，外掛或內嵌皆可）。
2. 在 **Android TV**、**Swiftfin（iOS / Apple TV）**、**官方 Jellyfin Mobile** 或 **Web** 播放器中開啟內建的 **字幕（Subtitles）** 選單。
3. 選擇對應的 OpenCC 虛擬字幕軌（例如 `Traditional (OpenCC)`、`繁體中文 (台灣, OpenCC)`、`繁體中文 (香港, OpenCC)` 或 `简体中文 (OpenCC)`）。字幕會即時轉換並自動快取，拖曳時間軸或重播都能立即顯示。
4. 若想切回原始字幕，在同一選單中改選原本的字幕軌即可。

## 後續調整方言、標籤與快取

- **切換地區用字或慣用詞：** 開啟 **控制台 → 外掛 → OpenCC Subtitle Converter**，在分組的 **Conversion profile** 下拉選單挑選新設定檔；若想讓字幕軌標籤與語言代碼自動跟隨新設定檔更新，點擊 **Use profile default language & label**，再點擊 **Save settings**。
- **儲存前先測試轉換效果：** 在 **Live conversion test** 區塊點擊 **Load profile sample**（或貼上任意字幕片段），再點擊 **Test conversion**。
- **避免出現重複字幕軌：** 若只希望在影片缺少目標字體/地區的原生字幕時才顯示 OpenCC 字幕軌，可開啟 **Skip video if a track in the target script/region already exists**。
- **清除已轉換的快取：** 點擊 **Clear converted cache**（切換轉換設定檔或來源字幕檔案有變動時，快取亦會自動失效）。

## 疑難排解與限制

- **影片中沒有出現虛擬字幕軌：**
  - 請確認來源字幕為**文字格式**（`.srt`、`.ass`/`.ssa`、`.vtt`、`.ttml`）。藍光或 DVD 的圖片字幕（`PGS`、`VobSub`）無法進行文字轉換。
  - 若字幕軌僅標示為通用語言 `chi`/`zho`/`zh`，請確認已啟用 **Include generic Chinese tracks**。
  - 若已開啟 **Skip video if a track in the target script/region already exists**，請先關閉該選項，即可在已有目標字體字幕時依然同時顯示 OpenCC 虛擬字幕軌。
- **用戶端燒錄轉碼限制：** 只要用戶端支援 `External` 或 `Hls` 字幕傳送方式（所有官方 Web、Mobile、Android TV 與 Swiftfin 用戶端皆支援），虛擬外掛字幕軌都能正常運作。不支援伺服器端強制燒錄進視訊畫面（`SubtitleDeliveryMethod.Encode`）的模式。

## 專案文件

- [DESIGN.md](DESIGN.md) — 引導設定精靈、方言設定介面與虛擬字幕軌命名設計。
- [ARCHITECTURE.md](ARCHITECTURE.md) — 系統元件、方向感知字幕軌偵測、播放與字幕請求流程及程式碼結構。
- [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md) — 內含第三方函式庫授權聲明（`OpenccNetLib`、OpenCC 詞典、`ZstdSharp.Port`）。
- [AGENTS.md](AGENTS.md) — 建置與測試指令及開發規範。

## 授權條款

採用 MIT 授權條款 — 詳見 [LICENSE](LICENSE)。內含第三方函式庫之授權資訊請參閱 [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md)。
