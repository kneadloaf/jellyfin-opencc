using MediaBrowser.Model.Plugins;

namespace Jellyfin.Plugin.OpenCC.Configuration;

/// <summary>
/// Persistent settings for the OpenCC Subtitle Converter plugin.
/// Neutral defaults avoid forcing any single regional dialect out of the box.
/// </summary>
public class PluginConfiguration : BasePluginConfiguration
{
    /// <summary>
    /// Gets or sets a value indicating whether virtual OpenCC subtitle tracks are injected.
    /// </summary>
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether the user has completed the initial Dashboard setup guide.
    /// </summary>
    public bool OnboardingCompleted { get; set; }

    /// <summary>
    /// Gets or sets the OpenCC conversion profile. Defaults to neutral Standard Traditional (s2t).
    /// </summary>
    public OpenCcProfile Profile { get; set; } = OpenCcProfile.S2T;

    /// <summary>
    /// Gets or sets a value indicating whether quotation marks and punctuation are converted to target-script forms.
    /// </summary>
    public bool ConvertPunctuation { get; set; }

    /// <summary>
    /// Gets or sets the language code assigned to virtual tracks.
    /// When left blank, uses the selected profile's recommended BCP-47 language code.
    /// </summary>
    public string TargetLanguage { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the label applied to virtual track titles in the player subtitle picker.
    /// When left blank, uses the selected profile's recommended label.
    /// </summary>
    public string VirtualTrackLabel { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets a value indicating whether generic Chinese tracks ("chi", "zho", "zh", "cmn")
    /// without an explicit Simplified/Traditional label are eligible for conversion.
    /// </summary>
    public bool IncludeGenericChineseTracks { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether external generic Chinese subtitle files are briefly sampled
    /// to skip files that are already in the target script.
    /// </summary>
    public bool DetectExternalFileScript { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether to skip injecting virtual tracks on a media source
    /// that already contains a text subtitle track matching the target script/region.
    /// Kept with its original XML element name for backward compatibility with existing configs.
    /// </summary>
    public bool SkipWhenTraditionalExists { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether converted subtitles are cached on disk under Jellyfin's cache directory.
    /// </summary>
    public bool EnableDiskCache { get; set; } = true;

    /// <summary>
    /// Resolves the effective target language code (user override or active profile default).
    /// </summary>
    public string ResolveTargetLanguage()
    {
        return string.IsNullOrWhiteSpace(TargetLanguage)
            ? OpenCcProfileCatalog.Get(Profile).DefaultTargetLanguage
            : TargetLanguage.Trim();
    }

    /// <summary>
    /// Resolves the effective virtual track label (user override or active profile default).
    /// </summary>
    public string ResolveVirtualTrackLabel()
    {
        return string.IsNullOrWhiteSpace(VirtualTrackLabel)
            ? OpenCcProfileCatalog.Get(Profile).DefaultTrackLabel
            : VirtualTrackLabel.Trim();
    }
}
