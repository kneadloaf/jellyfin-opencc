using System.Collections.Concurrent;
using Jellyfin.Plugin.OpenCC.Configuration;
using OpenccNetLib;

namespace Jellyfin.Plugin.OpenCC.Services;

/// <summary>
/// Thread-safe OpenCC conversion service backed by OpenccNetLib's embedded dictionaries.
/// </summary>
public class OpenCcConversionService
{
    private readonly ConcurrentDictionary<OpenccConfig, Opencc> _converters = new();

    /// <summary>
    /// Converts plain text using the requested OpenCC profile.
    /// </summary>
    public string ConvertText(string text, OpenCcProfile profile, bool convertPunctuation = false)
    {
        if (string.IsNullOrEmpty(text))
        {
            return text;
        }

        var converter = GetConverter(profile);
        return converter.Convert(text, convertPunctuation);
    }

    /// <summary>
    /// Converts subtitle content in a format-aware manner (SRT, VTT, ASS/SSA, JSON, TTML).
    /// </summary>
    public string ConvertSubtitle(string content, string? format, OpenCcProfile profile, bool convertPunctuation = false)
    {
        if (string.IsNullOrEmpty(content))
        {
            return content;
        }

        var converter = GetConverter(profile);
        return SubtitleFormatConverter.Convert(content, format, segment => converter.Convert(segment, convertPunctuation));
    }

    /// <summary>
    /// Detects whether a text sample is Traditional Chinese (1), Simplified Chinese (2), or neither/neutral (0).
    /// </summary>
    public int DetectChineseVariant(string sample)
    {
        if (string.IsNullOrWhiteSpace(sample))
        {
            return 0;
        }

        return Opencc.ZhoCheck(sample);
    }

    /// <summary>
    /// Maps a plugin profile enum to the underlying OpenccNetLib configuration.
    /// </summary>
    public static OpenccConfig ToOpenccConfig(OpenCcProfile profile)
    {
        return profile switch
        {
            OpenCcProfile.S2Hk => OpenccConfig.S2Hk,
            OpenCcProfile.S2Hkp => OpenccConfig.S2Hkp,
            OpenCcProfile.S2Twp => OpenccConfig.S2Twp,
            OpenCcProfile.S2Tw => OpenccConfig.S2Tw,
            OpenCcProfile.S2T => OpenccConfig.S2T,
            OpenCcProfile.T2S => OpenccConfig.T2S,
            OpenCcProfile.Tw2S => OpenccConfig.Tw2S,
            OpenCcProfile.Tw2Sp => OpenccConfig.Tw2Sp,
            OpenCcProfile.Hk2S => OpenccConfig.Hk2S,
            OpenCcProfile.Hk2Sp => OpenccConfig.Hk2Sp,
            OpenCcProfile.T2Tw => OpenccConfig.T2Tw,
            OpenCcProfile.T2Twp => OpenccConfig.T2Twp,
            OpenCcProfile.T2Hk => OpenccConfig.T2Hk,
            OpenCcProfile.T2Hkp => OpenccConfig.T2Hkp,
            OpenCcProfile.Tw2T => OpenccConfig.Tw2T,
            OpenCcProfile.Tw2Tp => OpenccConfig.Tw2Tp,
            OpenCcProfile.Hk2T => OpenccConfig.Hk2T,
            OpenCcProfile.Hk2Tp => OpenccConfig.Hk2Tp,
            OpenCcProfile.T2Jp => OpenccConfig.T2Jp,
            OpenCcProfile.Jp2T => OpenccConfig.Jp2T,
            _ => OpenccConfig.S2T
        };
    }

    private Opencc GetConverter(OpenCcProfile profile)
    {
        var config = ToOpenccConfig(profile);
        return _converters.GetOrAdd(config, static c => new Opencc(c));
    }
}
