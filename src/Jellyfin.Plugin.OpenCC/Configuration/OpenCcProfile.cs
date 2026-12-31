namespace Jellyfin.Plugin.OpenCC.Configuration;

/// <summary>
/// Supported OpenCC conversion profiles across Simplified Chinese, Traditional Chinese
/// (Standard, Taiwan, Hong Kong), regional variants, and Japanese Kanji.
/// </summary>
public enum OpenCcProfile
{
    /// <summary>
    /// Simplified Chinese to Hong Kong Traditional Chinese (s2hk).
    /// </summary>
    S2Hk = 0,

    /// <summary>
    /// Simplified Chinese to Hong Kong Traditional Chinese with Hong Kong phrases (s2hkp).
    /// </summary>
    S2Hkp = 1,

    /// <summary>
    /// Simplified Chinese to Taiwan Traditional Chinese with Taiwan phrases (s2twp).
    /// </summary>
    S2Twp = 2,

    /// <summary>
    /// Simplified Chinese to Taiwan Traditional Chinese standard (s2tw).
    /// </summary>
    S2Tw = 3,

    /// <summary>
    /// Simplified Chinese to OpenCC Standard Traditional Chinese (s2t).
    /// </summary>
    S2T = 4,

    /// <summary>
    /// Traditional Chinese to Simplified Chinese standard (t2s).
    /// </summary>
    T2S = 5,

    /// <summary>
    /// Taiwan Traditional Chinese to Simplified Chinese (tw2s).
    /// </summary>
    Tw2S = 6,

    /// <summary>
    /// Taiwan Traditional Chinese with regional phrases to Simplified Chinese (tw2sp).
    /// </summary>
    Tw2Sp = 7,

    /// <summary>
    /// Hong Kong Traditional Chinese to Simplified Chinese (hk2s).
    /// </summary>
    Hk2S = 8,

    /// <summary>
    /// Hong Kong Traditional Chinese with regional phrases to Simplified Chinese (hk2sp).
    /// </summary>
    Hk2Sp = 9,

    /// <summary>
    /// Traditional Chinese to Taiwan Traditional Chinese (t2tw).
    /// </summary>
    T2Tw = 10,

    /// <summary>
    /// Traditional Chinese to Taiwan Traditional Chinese with Taiwan phrases (t2twp).
    /// </summary>
    T2Twp = 11,

    /// <summary>
    /// Traditional Chinese to Hong Kong Traditional Chinese (t2hk).
    /// </summary>
    T2Hk = 12,

    /// <summary>
    /// Traditional Chinese to Hong Kong Traditional Chinese with Hong Kong phrases (t2hkp).
    /// </summary>
    T2Hkp = 13,

    /// <summary>
    /// Taiwan Traditional Chinese to Standard Traditional Chinese (tw2t).
    /// </summary>
    Tw2T = 14,

    /// <summary>
    /// Taiwan Traditional Chinese with phrases to Standard Traditional Chinese (tw2tp).
    /// </summary>
    Tw2Tp = 15,

    /// <summary>
    /// Hong Kong Traditional Chinese to Standard Traditional Chinese (hk2t).
    /// </summary>
    Hk2T = 16,

    /// <summary>
    /// Hong Kong Traditional Chinese with phrases to Standard Traditional Chinese (hk2tp).
    /// </summary>
    Hk2Tp = 17,

    /// <summary>
    /// Traditional Chinese (Kyujitai) to Japanese Shinjitai Kanji (t2jp).
    /// </summary>
    T2Jp = 18,

    /// <summary>
    /// Japanese Shinjitai Kanji to Traditional Chinese (Kyujitai) (jp2t).
    /// </summary>
    Jp2T = 19
}

/// <summary>
/// High-level script conversion direction used by track detection and UI grouping.
/// </summary>
public enum ConversionDirection
{
    /// <summary>
    /// Simplified Chinese source to Traditional Chinese target.
    /// </summary>
    SimplifiedToTraditional = 0,

    /// <summary>
    /// Traditional Chinese source to Simplified Chinese target.
    /// </summary>
    TraditionalToSimplified = 1,

    /// <summary>
    /// Traditional Chinese source to a different regional Traditional Chinese target.
    /// </summary>
    TraditionalToTraditional = 2,

    /// <summary>
    /// Traditional Chinese (Kyujitai) source to Japanese Shinjitai target.
    /// </summary>
    TraditionalToJapanese = 3,

    /// <summary>
    /// Japanese Shinjitai source to Traditional Chinese (Kyujitai) target.
    /// </summary>
    JapaneseToTraditional = 4
}

/// <summary>
/// Regional target specialization used to avoid duplicating tracks already in the destination regional variant.
/// </summary>
public enum TargetRegion
{
    None = 0,
    Taiwan = 1,
    HongKong = 2,
    Mainland = 3,
    Japan = 4
}

/// <summary>
/// Descriptive metadata for a supported OpenCC conversion profile.
/// </summary>
public sealed record OpenCcProfileDescriptor(
    OpenCcProfile Profile,
    string Id,
    string Code,
    string Name,
    string Group,
    string Description,
    ConversionDirection Direction,
    TargetRegion TargetRegion,
    string DefaultTargetLanguage,
    string DefaultTrackLabel,
    string SampleInput);

/// <summary>
/// Authoritative catalog of all supported OpenCC profiles with neutral defaults and dialect metadata.
/// </summary>
public static class OpenCcProfileCatalog
{
    private static readonly IReadOnlyList<OpenCcProfileDescriptor> AllDescriptors =
    [
        // Simplified -> Traditional
        new(
            OpenCcProfile.S2T,
            nameof(OpenCcProfile.S2T),
            "s2t",
            "Standard Traditional (s2t)",
            "Simplified → Traditional",
            "Neutral OpenCC Traditional Chinese character conversion without regional idiom rewrites.",
            ConversionDirection.SimplifiedToTraditional,
            TargetRegion.None,
            "zh-Hant",
            "Traditional (OpenCC)",
            "欢迎使用字幕转换插件，可以在播放器中随时切换简体和繁体字幕。"),
        new(
            OpenCcProfile.S2Twp,
            nameof(OpenCcProfile.S2Twp),
            "s2twp",
            "Taiwan Traditional + phrases (s2twp)",
            "Simplified → Traditional",
            "Traditional Chinese with Taiwan character forms and regional vocabulary (e.g. 软件 → 軟體, 内存 → 記憶體).",
            ConversionDirection.SimplifiedToTraditional,
            TargetRegion.Taiwan,
            "zh-TW",
            "繁體中文 (台灣, OpenCC)",
            "这个软件在电脑里运行很快，鼠标和内存都没有问题。"),
        new(
            OpenCcProfile.S2Tw,
            nameof(OpenCcProfile.S2Tw),
            "s2tw",
            "Taiwan Traditional standard (s2tw)",
            "Simplified → Traditional",
            "Traditional Chinese with Taiwan character forms, keeping original mainland wording.",
            ConversionDirection.SimplifiedToTraditional,
            TargetRegion.Taiwan,
            "zh-TW",
            "繁體中文 (台灣, OpenCC)",
            "欢迎来到这里，这个软件的字幕显示非常清晰。"),
        new(
            OpenCcProfile.S2Hkp,
            nameof(OpenCcProfile.S2Hkp),
            "s2hkp",
            "Hong Kong Traditional + phrases (s2hkp)",
            "Simplified → Traditional",
            "Traditional Chinese with Hong Kong character forms and regional phrases (e.g. 隐私权 → 私隱權).",
            ConversionDirection.SimplifiedToTraditional,
            TargetRegion.HongKong,
            "zh-HK",
            "繁體中文 (香港, OpenCC)",
            "别随便录影侵犯个人隐私权，这里的软件和电脑都能正常使用。"),
        new(
            OpenCcProfile.S2Hk,
            nameof(OpenCcProfile.S2Hk),
            "s2hk",
            "Hong Kong Traditional standard (s2hk)",
            "Simplified → Traditional",
            "Traditional Chinese with Hong Kong character forms, keeping original wording.",
            ConversionDirection.SimplifiedToTraditional,
            TargetRegion.HongKong,
            "zh-HK",
            "繁體中文 (香港, OpenCC)",
            "欢迎使用字幕转换插件，这里有很多电脑和软件。"),

        // Traditional -> Simplified
        new(
            OpenCcProfile.T2S,
            nameof(OpenCcProfile.T2S),
            "t2s",
            "Standard Simplified (t2s)",
            "Traditional → Simplified",
            "Neutral Traditional Chinese to Simplified Chinese conversion.",
            ConversionDirection.TraditionalToSimplified,
            TargetRegion.Mainland,
            "zh-Hans",
            "简体中文 (OpenCC)",
            "歡迎使用字幕轉換插件，可以在播放器中隨時切換繁體和簡體字幕。"),
        new(
            OpenCcProfile.Tw2Sp,
            nameof(OpenCcProfile.Tw2Sp),
            "tw2sp",
            "Taiwan Traditional → Simplified + phrases (tw2sp)",
            "Traditional → Simplified",
            "Converts Taiwan Traditional characters and regional vocabulary to Mainland Simplified (e.g. 軟體 → 软件).",
            ConversionDirection.TraditionalToSimplified,
            TargetRegion.Mainland,
            "zh-Hans",
            "简体中文 (OpenCC)",
            "這個軟體在電腦裡執行很快，滑鼠和記憶體都沒有問題。"),
        new(
            OpenCcProfile.Tw2S,
            nameof(OpenCcProfile.Tw2S),
            "tw2s",
            "Taiwan Traditional → Simplified (tw2s)",
            "Traditional → Simplified",
            "Converts Taiwan Traditional character forms to Simplified Chinese without phrase substitution.",
            ConversionDirection.TraditionalToSimplified,
            TargetRegion.Mainland,
            "zh-Hans",
            "简体中文 (OpenCC)",
            "歡迎來到這裡，這個軟體的字幕顯示非常清晰。"),
        new(
            OpenCcProfile.Hk2Sp,
            nameof(OpenCcProfile.Hk2Sp),
            "hk2sp",
            "Hong Kong Traditional → Simplified + phrases (hk2sp)",
            "Traditional → Simplified",
            "Converts Hong Kong Traditional characters and regional phrases to Mainland Simplified (e.g. 私隱權 → 隐私权).",
            ConversionDirection.TraditionalToSimplified,
            TargetRegion.Mainland,
            "zh-Hans",
            "简体中文 (OpenCC)",
            "別隨便錄影侵犯個人私隱權，這裡的軟件和電腦都能正常使用。"),
        new(
            OpenCcProfile.Hk2S,
            nameof(OpenCcProfile.Hk2S),
            "hk2s",
            "Hong Kong Traditional → Simplified (hk2s)",
            "Traditional → Simplified",
            "Converts Hong Kong Traditional character forms to Simplified Chinese without phrase substitution.",
            ConversionDirection.TraditionalToSimplified,
            TargetRegion.Mainland,
            "zh-Hans",
            "简体中文 (OpenCC)",
            "歡迎使用字幕轉換插件，這裡有很多電腦和軟件。"),

        // Traditional <-> Regional Traditional
        new(
            OpenCcProfile.T2Twp,
            nameof(OpenCcProfile.T2Twp),
            "t2twp",
            "Traditional → Taiwan Traditional + phrases (t2twp)",
            "Traditional ↔ Regional Traditional",
            "Adapts general or Hong Kong Traditional subtitles into Taiwan character forms and vocabulary.",
            ConversionDirection.TraditionalToTraditional,
            TargetRegion.Taiwan,
            "zh-TW",
            "繁體中文 (台灣, OpenCC)",
            "這個軟件在電腦裡運行很快，別隨便錄影侵犯個人隱私權。"),
        new(
            OpenCcProfile.T2Tw,
            nameof(OpenCcProfile.T2Tw),
            "t2tw",
            "Traditional → Taiwan Traditional (t2tw)",
            "Traditional ↔ Regional Traditional",
            "Normalizes Traditional Chinese character variants to Taiwan standard forms.",
            ConversionDirection.TraditionalToTraditional,
            TargetRegion.Taiwan,
            "zh-TW",
            "繁體中文 (台灣, OpenCC)",
            "臺灣與香港的傳統字形在部分異體字上略有不同。"),
        new(
            OpenCcProfile.T2Hkp,
            nameof(OpenCcProfile.T2Hkp),
            "t2hkp",
            "Traditional → Hong Kong Traditional + phrases (t2hkp)",
            "Traditional ↔ Regional Traditional",
            "Adapts general or Taiwan Traditional subtitles into Hong Kong character forms and phrases.",
            ConversionDirection.TraditionalToTraditional,
            TargetRegion.HongKong,
            "zh-HK",
            "繁體中文 (香港, OpenCC)",
            "別隨便錄影侵犯個人隱私權，這個軟體的功能非常齊全。"),
        new(
            OpenCcProfile.T2Hk,
            nameof(OpenCcProfile.T2Hk),
            "t2hk",
            "Traditional → Hong Kong Traditional (t2hk)",
            "Traditional ↔ Regional Traditional",
            "Normalizes Traditional Chinese character variants to Hong Kong standard forms.",
            ConversionDirection.TraditionalToTraditional,
            TargetRegion.HongKong,
            "zh-HK",
            "繁體中文 (香港, OpenCC)",
            "臺灣與香港的傳統字形在部分異體字上略有不同。"),
        new(
            OpenCcProfile.Tw2Tp,
            nameof(OpenCcProfile.Tw2Tp),
            "tw2tp",
            "Taiwan Traditional → Standard Traditional + phrases (tw2tp)",
            "Traditional ↔ Regional Traditional",
            "Reverses Taiwan regional phrases and character forms back to OpenCC Standard Traditional.",
            ConversionDirection.TraditionalToTraditional,
            TargetRegion.None,
            "zh-Hant",
            "Traditional (OpenCC)",
            "這個軟體在電腦裡執行很快，滑鼠和記憶體都沒有問題。"),
        new(
            OpenCcProfile.Tw2T,
            nameof(OpenCcProfile.Tw2T),
            "tw2t",
            "Taiwan Traditional → Standard Traditional (tw2t)",
            "Traditional ↔ Regional Traditional",
            "Normalizes Taiwan Traditional character forms to OpenCC Standard Traditional.",
            ConversionDirection.TraditionalToTraditional,
            TargetRegion.None,
            "zh-Hant",
            "Traditional (OpenCC)",
            "這裡的字幕顯示非常清晰。"),
        new(
            OpenCcProfile.Hk2Tp,
            nameof(OpenCcProfile.Hk2Tp),
            "hk2tp",
            "Hong Kong Traditional → Standard Traditional + phrases (hk2tp)",
            "Traditional ↔ Regional Traditional",
            "Reverses Hong Kong regional phrases and character forms back to OpenCC Standard Traditional.",
            ConversionDirection.TraditionalToTraditional,
            TargetRegion.None,
            "zh-Hant",
            "Traditional (OpenCC)",
            "別隨便錄影侵犯個人私隱權。"),
        new(
            OpenCcProfile.Hk2T,
            nameof(OpenCcProfile.Hk2T),
            "hk2t",
            "Hong Kong Traditional → Standard Traditional (hk2t)",
            "Traditional ↔ Regional Traditional",
            "Normalizes Hong Kong Traditional character forms to OpenCC Standard Traditional.",
            ConversionDirection.TraditionalToTraditional,
            TargetRegion.None,
            "zh-Hant",
            "Traditional (OpenCC)",
            "這裡的字幕顯示非常清晰。"),

        // Chinese <-> Japanese Kanji
        new(
            OpenCcProfile.T2Jp,
            nameof(OpenCcProfile.T2Jp),
            "t2jp",
            "Traditional Kyujitai → Japanese Shinjitai (t2jp)",
            "Chinese ↔ Japanese Kanji",
            "Maps Traditional Chinese (Kyujitai) characters to modern Japanese Shinjitai Kanji forms.",
            ConversionDirection.TraditionalToJapanese,
            TargetRegion.Japan,
            "ja",
            "日本語漢字 (OpenCC)",
            "舊字體與新字體的漢字轉換測試。"),
        new(
            OpenCcProfile.Jp2T,
            nameof(OpenCcProfile.Jp2T),
            "jp2t",
            "Japanese Shinjitai → Traditional Kyujitai (jp2t)",
            "Chinese ↔ Japanese Kanji",
            "Maps modern Japanese Shinjitai Kanji characters to Traditional (Kyujitai) forms.",
            ConversionDirection.JapaneseToTraditional,
            TargetRegion.None,
            "zh-Hant",
            "Traditional (OpenCC)",
            "旧字体と新字体の漢字変換テスト。")
    ];

    private static readonly Dictionary<OpenCcProfile, OpenCcProfileDescriptor> ByProfile =
        AllDescriptors.ToDictionary(d => d.Profile);

    /// <summary>
    /// Gets all supported OpenCC profile descriptors in UI display order.
    /// </summary>
    public static IReadOnlyList<OpenCcProfileDescriptor> All => AllDescriptors;

    /// <summary>
    /// Gets the descriptor for a profile, falling back to <see cref="OpenCcProfile.S2T"/>.
    /// </summary>
    public static OpenCcProfileDescriptor Get(OpenCcProfile profile)
    {
        return ByProfile.TryGetValue(profile, out var descriptor)
            ? descriptor
            : ByProfile[OpenCcProfile.S2T];
    }
}
