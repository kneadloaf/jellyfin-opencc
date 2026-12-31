using Jellyfin.Plugin.OpenCC.Configuration;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Common.Plugins;
using MediaBrowser.Model.Plugins;
using MediaBrowser.Model.Serialization;

namespace Jellyfin.Plugin.OpenCC;

/// <summary>
/// Jellyfin plugin entry point for OpenCC Subtitle Converter.
/// </summary>
public class Plugin : BasePlugin<PluginConfiguration>, IHasWebPages
{
    /// <summary>
    /// Initializes a new instance of the <see cref="Plugin"/> class.
    /// </summary>
    public Plugin(IApplicationPaths applicationPaths, IXmlSerializer xmlSerializer)
        : base(applicationPaths, xmlSerializer)
    {
        Instance = this;
    }

    /// <summary>
    /// Gets the current active plugin instance.
    /// </summary>
    public static Plugin? Instance { get; private set; }

    /// <inheritdoc />
    public override string Name => "OpenCC Subtitle Converter";

    /// <inheritdoc />
    public override Guid Id => Guid.Parse("8c4b6f3a-5d2e-4e91-a7b0-1f8c3d9e4a2b");

    /// <inheritdoc />
    public override string Description =>
        "Converts Chinese and CJK text subtitles on the fly using OpenCC across Simplified, Traditional (Standard, Taiwan, Hong Kong), regional variants, and Japanese Kanji via virtual subtitle tracks in every Jellyfin client.";

    /// <inheritdoc />
    public IEnumerable<PluginPageInfo> GetPages()
    {
        return
        [
            new PluginPageInfo
            {
                Name = Name,
                EmbeddedResourcePath = $"{GetType().Namespace}.Configuration.configPage.html"
            }
        ];
    }
}
