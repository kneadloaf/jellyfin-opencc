using Jellyfin.Plugin.OpenCC.Filters;
using Jellyfin.Plugin.OpenCC.Services;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Plugins;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.OpenCC;

/// <summary>
/// Registers OpenCC conversion services, virtual subtitle interception filter, and optional File Transformation hook.
/// </summary>
public class PluginServiceRegistrator : IPluginServiceRegistrator
{
    /// <inheritdoc />
    public void RegisterServices(IServiceCollection serviceCollection, IServerApplicationHost applicationHost)
    {
        serviceCollection.AddSingleton<OpenCcConversionService>();
        serviceCollection.AddSingleton<SubtitleTrackDetector>();
        serviceCollection.AddSingleton(sp =>
        {
            var appPaths = sp.GetRequiredService<IApplicationPaths>();
            var logger = sp.GetRequiredService<ILogger<ConvertedSubtitleCache>>();
            return new ConvertedSubtitleCache(appPaths.CachePath, logger);
        });
        serviceCollection.AddSingleton<VirtualSubtitleService>();
        serviceCollection.AddScoped<OpenCcPlaybackActionFilter>();

        serviceCollection.Configure<MvcOptions>(options =>
        {
            options.Filters.AddService<OpenCcPlaybackActionFilter>(order: 50);
        });
    }
}
