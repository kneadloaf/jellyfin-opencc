using System.Collections.Concurrent;
using System.Text;
using System.Text.RegularExpressions;
using Jellyfin.Plugin.OpenCC.Configuration;
using MediaBrowser.Model.Entities;

namespace Jellyfin.Plugin.OpenCC.Services;

/// <summary>
/// Represents a deterministic pairing between a virtual OpenCC stream index
/// and its underlying source subtitle stream.
/// </summary>
/// <param name="VirtualIndex">The deterministic virtual stream index.</param>
/// <param name="SourceStream">The source subtitle stream to convert.</param>
public sealed record VirtualSubtitleMapping(int VirtualIndex, MediaStream SourceStream);

/// <summary>
/// Classifies Chinese/CJK subtitle tracks and computes deterministic virtual stream indices
/// for any supported OpenCC conversion direction.
/// </summary>
public partial class SubtitleTrackDetector
{
    private const int SiblingPluginVirtualIndexThreshold = 10000;

    private static readonly HashSet<string> TextSubtitleCodecs = new(StringComparer.OrdinalIgnoreCase)
    {
        "subrip", "srt", "ass", "ssa", "vtt", "webvtt", "sub", "smi", "sami", "ttml", "dfxp", "mov_text", "tx3g", "text", "utf8"
    };

    private static readonly HashSet<string> ImageSubtitleCodecs = new(StringComparer.OrdinalIgnoreCase)
    {
        "pgssub", "pgs", "hdmv_pgs_subtitle", "dvdsub", "dvd_subtitle", "dvbsub", "dvb_subtitle", "vobsub", "xsub", "dvb_teletext"
    };

    private static readonly HashSet<string> ExplicitSimplifiedLanguages = new(StringComparer.OrdinalIgnoreCase)
    {
        "zh-cn", "zh-sg", "zh-my", "zh-hans", "zh-hans-cn", "zh-hans-sg", "zh-hans-my",
        "chs", "zhs", "sc", "gb", "gbk", "gb2312", "chi-cn"
    };

    private static readonly HashSet<string> ExplicitTaiwanLanguages = new(StringComparer.OrdinalIgnoreCase)
    {
        "zh-tw", "zh-hant-tw", "chi-tw"
    };

    private static readonly HashSet<string> ExplicitHongKongLanguages = new(StringComparer.OrdinalIgnoreCase)
    {
        "zh-hk", "zh-mo", "zh-hant-hk", "zh-hant-mo", "yue", "yue-hk", "chi-hk"
    };

    private static readonly HashSet<string> ExplicitTraditionalLanguages = new(StringComparer.OrdinalIgnoreCase)
    {
        "zh-hant", "cht", "zht", "tc", "big5"
    };

    private static readonly HashSet<string> GenericChineseLanguages = new(StringComparer.OrdinalIgnoreCase)
    {
        "chi", "zho", "zh", "cmn", "chinese"
    };

    private static readonly HashSet<string> JapaneseLanguages = new(StringComparer.OrdinalIgnoreCase)
    {
        "ja", "jpn", "ja-jp", "japanese"
    };

    private static readonly string[] TaiwanSubstrings =
    [
        "台灣", "台湾", "臺版", "台版", "台繁", "臺繁", "正體", "正体", "taiwan"
    ];

    private static readonly string[] HongKongSubstrings =
    [
        "香港", "港版", "港繁", "粵語", "粤语", "粵文", "粤文", "hong kong", "hongkong", "cantonese"
    ];

    private static readonly string[] TraditionalSubstrings =
    [
        "繁体", "繁體", "繁中", "繁英", "中繁", "繁日", "繁双", "繁雙", "traditional", "big5"
    ];

    private static readonly string[] SimplifiedSubstrings =
    [
        "简体", "簡體", "简中", "簡中", "简英", "簡英", "中简", "中簡", "简日", "簡日",
        "国语", "國語", "大陆", "大陸", "simplified"
    ];

    private static readonly string[] JapaneseSubstrings =
    [
        "日本語", "日文", "日语", "日語", "japanese"
    ];

    private static readonly Regex TaiwanTokenRegex = CreateTaiwanTokenRegex();
    private static readonly Regex HongKongTokenRegex = CreateHongKongTokenRegex();
    private static readonly Regex TraditionalTokenRegex = CreateTraditionalTokenRegex();
    private static readonly Regex SimplifiedTokenRegex = CreateSimplifiedTokenRegex();
    private static readonly Regex JapaneseTokenRegex = CreateJapaneseTokenRegex();

    private readonly OpenCcConversionService _conversionService;
    private readonly ConcurrentDictionary<string, (long Ticks, int Variant)> _fileScriptCache = new(StringComparer.Ordinal);

    /// <summary>
    /// Initializes a new instance of the <see cref="SubtitleTrackDetector"/> class.
    /// </summary>
    public SubtitleTrackDetector(OpenCcConversionService conversionService)
    {
        _conversionService = conversionService;
    }

    /// <summary>
    /// Returns true if the stream is a text-based subtitle stream that OpenCC can convert.
    /// </summary>
    public static bool IsConvertibleTextSubtitle(MediaStream stream)
    {
        if (stream.Type != MediaStreamType.Subtitle)
        {
            return false;
        }

        if (!string.IsNullOrWhiteSpace(stream.Codec))
        {
            if (ImageSubtitleCodecs.Contains(stream.Codec))
            {
                return false;
            }

            if (TextSubtitleCodecs.Contains(stream.Codec))
            {
                return true;
            }
        }

        return stream.IsTextSubtitleStream;
    }

    /// <summary>
    /// Returns true if the stream was injected by this plugin or another virtual subtitle plugin.
    /// </summary>
    public static bool IsVirtualOpenCcStream(MediaStream stream, PluginConfiguration config)
    {
        if (stream.Type != MediaStreamType.Subtitle)
        {
            return false;
        }

        if (stream.Index >= SiblingPluginVirtualIndexThreshold && stream.IsExternal)
        {
            return true;
        }

        if (!string.IsNullOrEmpty(stream.Title))
        {
            if (stream.Title.Contains("OpenCC", StringComparison.OrdinalIgnoreCase)
                || stream.Title.Contains("(LLM)", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            var resolvedLabel = config.ResolveVirtualTrackLabel();
            if (!string.IsNullOrWhiteSpace(resolvedLabel)
                && stream.Title.Contains(resolvedLabel, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Computes deterministic virtual subtitle track mappings for a media source's streams.
    /// </summary>
    public IReadOnlyList<VirtualSubtitleMapping> GetVirtualMappings(
        IEnumerable<MediaStream>? streams,
        PluginConfiguration config)
    {
        if (!config.Enabled || streams is null)
        {
            return [];
        }

        var realStreams = streams
            .Where(s => !IsVirtualOpenCcStream(s, config))
            .ToList();

        if (realStreams.Count == 0)
        {
            return [];
        }

        var descriptor = OpenCcProfileCatalog.Get(config.Profile);

        if (config.SkipWhenTraditionalExists
            && realStreams.Any(s => IsConvertibleTextSubtitle(s) && IsTargetTrack(ClassifyTrack(s, config), descriptor)))
        {
            return [];
        }

        var candidates = realStreams
            .Where(s => IsConvertibleTextSubtitle(s) && ShouldOfferVirtualTrack(s, config, descriptor))
            .OrderBy(s => s.Index)
            .ToList();

        if (candidates.Count == 0)
        {
            return [];
        }

        var baseIndex = Math.Max(realStreams.Count, realStreams.Max(s => s.Index) + 1);
        var mappings = new List<VirtualSubtitleMapping>(candidates.Count);
        for (var i = 0; i < candidates.Count; i++)
        {
            mappings.Add(new VirtualSubtitleMapping(baseIndex + i, candidates[i]));
        }

        return mappings;
    }

    /// <summary>
    /// Resolves a virtual stream index back to its source subtitle stream, or null if not virtual.
    /// </summary>
    public MediaStream? ResolveSourceStream(
        IEnumerable<MediaStream>? streams,
        int requestedIndex,
        PluginConfiguration config)
    {
        var mappings = GetVirtualMappings(streams, config);
        foreach (var mapping in mappings)
        {
            if (mapping.VirtualIndex == requestedIndex)
            {
                return mapping.SourceStream;
            }
        }

        return null;
    }

    /// <summary>
    /// Classifies a subtitle stream based on language metadata, title, file path, and optional file sampling.
    /// </summary>
    public ChineseTrackKind ClassifyTrack(MediaStream stream, PluginConfiguration config)
    {
        var lang = (stream.Language ?? string.Empty).Trim().Replace('_', '-');
        var title = stream.Title ?? string.Empty;
        var fileName = string.IsNullOrEmpty(stream.Path) ? string.Empty : Path.GetFileName(stream.Path);
        var metadata = $"{title} {fileName}";

        var isTaiwan = ExplicitTaiwanLanguages.Contains(lang)
            || ContainsAny(metadata, TaiwanSubstrings)
            || TaiwanTokenRegex.IsMatch(metadata);

        var isHongKong = ExplicitHongKongLanguages.Contains(lang)
            || ContainsAny(metadata, HongKongSubstrings)
            || HongKongTokenRegex.IsMatch(metadata);

        var hasTraditionalHint = isTaiwan
            || isHongKong
            || ExplicitTraditionalLanguages.Contains(lang)
            || ContainsAny(metadata, TraditionalSubstrings)
            || TraditionalTokenRegex.IsMatch(metadata);

        var hasSimplifiedHint = ExplicitSimplifiedLanguages.Contains(lang)
            || ContainsAny(metadata, SimplifiedSubstrings)
            || SimplifiedTokenRegex.IsMatch(metadata);

        var isJapanese = JapaneseLanguages.Contains(lang)
            || (!hasTraditionalHint && !hasSimplifiedHint && !GenericChineseLanguages.Contains(lang)
                && (ContainsAny(metadata, JapaneseSubstrings) || JapaneseTokenRegex.IsMatch(metadata)));

        if (isTaiwan)
        {
            return ChineseTrackKind.TraditionalTaiwan;
        }

        if (isHongKong)
        {
            return ChineseTrackKind.TraditionalHongKong;
        }

        if (hasTraditionalHint)
        {
            return ChineseTrackKind.Traditional;
        }

        if (hasSimplifiedHint)
        {
            return ChineseTrackKind.Simplified;
        }

        if (isJapanese)
        {
            return ChineseTrackKind.Japanese;
        }

        if (GenericChineseLanguages.Contains(lang))
        {
            if (config.DetectExternalFileScript
                && stream.IsExternal
                && !string.IsNullOrWhiteSpace(stream.Path))
            {
                var detected = DetectFileVariantCached(stream.Path);
                if (detected == 1)
                {
                    return ChineseTrackKind.Traditional;
                }

                if (detected == 2)
                {
                    return ChineseTrackKind.Simplified;
                }
            }

            return ChineseTrackKind.GenericChinese;
        }

        return ChineseTrackKind.Other;
    }

    private static bool IsAnyTraditional(ChineseTrackKind kind)
    {
        return kind is ChineseTrackKind.Traditional
            or ChineseTrackKind.TraditionalTaiwan
            or ChineseTrackKind.TraditionalHongKong;
    }

    private static bool IsTargetTrack(ChineseTrackKind kind, OpenCcProfileDescriptor descriptor)
    {
        return descriptor.Direction switch
        {
            ConversionDirection.SimplifiedToTraditional => IsAnyTraditional(kind),
            ConversionDirection.TraditionalToSimplified => kind == ChineseTrackKind.Simplified,
            ConversionDirection.TraditionalToTraditional => descriptor.TargetRegion switch
            {
                TargetRegion.Taiwan => kind == ChineseTrackKind.TraditionalTaiwan,
                TargetRegion.HongKong => kind == ChineseTrackKind.TraditionalHongKong,
                _ => kind == ChineseTrackKind.Traditional
            },
            ConversionDirection.TraditionalToJapanese => kind == ChineseTrackKind.Japanese,
            ConversionDirection.JapaneseToTraditional => IsAnyTraditional(kind),
            _ => false
        };
    }

    private bool ShouldOfferVirtualTrack(MediaStream stream, PluginConfiguration config, OpenCcProfileDescriptor descriptor)
    {
        var kind = ClassifyTrack(stream, config);

        return descriptor.Direction switch
        {
            ConversionDirection.SimplifiedToTraditional => kind switch
            {
                ChineseTrackKind.Simplified => true,
                ChineseTrackKind.GenericChinese => config.IncludeGenericChineseTracks,
                _ => false
            },

            ConversionDirection.TraditionalToSimplified => kind switch
            {
                ChineseTrackKind.Traditional
                    or ChineseTrackKind.TraditionalTaiwan
                    or ChineseTrackKind.TraditionalHongKong => true,
                ChineseTrackKind.GenericChinese => config.IncludeGenericChineseTracks,
                _ => false
            },

            ConversionDirection.TraditionalToTraditional => descriptor.TargetRegion switch
            {
                TargetRegion.Taiwan => kind is ChineseTrackKind.Traditional or ChineseTrackKind.TraditionalHongKong
                    || (kind == ChineseTrackKind.GenericChinese && config.IncludeGenericChineseTracks),
                TargetRegion.HongKong => kind is ChineseTrackKind.Traditional or ChineseTrackKind.TraditionalTaiwan
                    || (kind == ChineseTrackKind.GenericChinese && config.IncludeGenericChineseTracks),
                _ => kind is ChineseTrackKind.TraditionalTaiwan or ChineseTrackKind.TraditionalHongKong
                    || (kind == ChineseTrackKind.GenericChinese && config.IncludeGenericChineseTracks)
            },

            ConversionDirection.TraditionalToJapanese => IsAnyTraditional(kind)
                || (kind == ChineseTrackKind.GenericChinese && config.IncludeGenericChineseTracks),

            ConversionDirection.JapaneseToTraditional => kind == ChineseTrackKind.Japanese,

            _ => false
        };
    }

    private int DetectFileVariantCached(string path)
    {
        try
        {
            if (!File.Exists(path))
            {
                return 0;
            }

            var ticks = File.GetLastWriteTimeUtc(path).Ticks;
            if (_fileScriptCache.TryGetValue(path, out var cached) && cached.Ticks == ticks)
            {
                return cached.Variant;
            }

            var sample = ReadSampleText(path);
            var variant = _conversionService.DetectChineseVariant(sample);

            if (_fileScriptCache.Count > 1024)
            {
                _fileScriptCache.Clear();
            }

            _fileScriptCache[path] = (ticks, variant);
            return variant;
        }
        catch (IOException)
        {
            return 0;
        }
        catch (UnauthorizedAccessException)
        {
            return 0;
        }
    }

    private static string ReadSampleText(string path)
    {
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        var buffer = new byte[Math.Min(16384, fs.Length)];
        var read = fs.Read(buffer, 0, buffer.Length);
        if (read <= 0)
        {
            return string.Empty;
        }

        var text = Encoding.UTF8.GetString(buffer, 0, read);
        // Extract only CJK characters so timestamps, ASS headers, and tags do not dilute the 500-char ZhoCheck window.
        var sb = new StringBuilder(512);
        foreach (var ch in text)
        {
            if (ch >= 0x4E00 && ch <= 0x9FFF)
            {
                sb.Append(ch);
                if (sb.Length >= 400)
                {
                    break;
                }
            }
        }

        return sb.ToString();
    }

    private static bool ContainsAny(string text, string[] patterns)
    {
        foreach (var p in patterns)
        {
            if (text.Contains(p, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    [GeneratedRegex(@"(?:^|[\s._\-\[\]()/])(zh-tw|zh-hant-tw|tw)(?:$|[\s._\-\[\]()/])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CreateTaiwanTokenRegex();

    [GeneratedRegex(@"(?:^|[\s._\-\[\]()/])(zh-hk|zh-mo|zh-hant-hk|hk|yue)(?:$|[\s._\-\[\]()/])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CreateHongKongTokenRegex();

    [GeneratedRegex(@"(?:^|[\s._\-\[\]()/])(cht|zht|tc|zh-hant)(?:$|[\s._\-\[\]()/])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CreateTraditionalTokenRegex();

    [GeneratedRegex(@"(?:^|[\s._\-\[\]()/])(chs|zhs|sc|gb|gbk|zh-cn|zh-sg|zh-my|zh-hans)(?:$|[\s._\-\[\]()/])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CreateSimplifiedTokenRegex();

    [GeneratedRegex(@"(?:^|[\s._\-\[\]()/])(jpn|ja-jp|jp)(?:$|[\s._\-\[\]()/])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CreateJapaneseTokenRegex();
}

/// <summary>
/// Subtitle script and regional variant classification.
/// </summary>
public enum ChineseTrackKind
{
    Other = 0,
    Simplified = 1,
    Traditional = 2,
    GenericChinese = 3,
    TraditionalTaiwan = 4,
    TraditionalHongKong = 5,
    Japanese = 6
}
