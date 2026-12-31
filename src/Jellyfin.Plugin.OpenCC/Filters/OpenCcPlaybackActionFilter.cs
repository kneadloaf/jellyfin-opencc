using System.Globalization;
using System.Text.RegularExpressions;
using Jellyfin.Plugin.OpenCC.Services;
using MediaBrowser.Model.Dlna;
using MediaBrowser.Model.Dto;
using MediaBrowser.Model.MediaInfo;
using MediaBrowser.Model.Querying;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.OpenCC.Filters;

/// <summary>
/// Global MVC action filter that injects virtual OpenCC subtitle tracks into
/// Jellyfin playback/item responses and fulfills virtual subtitle stream requests on the fly.
/// Runs at <see cref="Order"/> = 50 so downstream plugins (such as LLM translators at Order = 100) compose cleanly.
/// </summary>
public partial class OpenCcPlaybackActionFilter : IAsyncActionFilter, IOrderedFilter
{
    private static readonly Regex AuthTokenRegex = CreateAuthTokenRegex();

    private readonly VirtualSubtitleService _virtualSubtitleService;
    private readonly ILogger<OpenCcPlaybackActionFilter> _logger;

    /// <inheritdoc />
    public int Order => 50;

    /// <summary>
    /// Initializes a new instance of the <see cref="OpenCcPlaybackActionFilter"/> class.
    /// </summary>
    public OpenCcPlaybackActionFilter(
        VirtualSubtitleService virtualSubtitleService,
        ILogger<OpenCcPlaybackActionFilter> logger)
    {
        _virtualSubtitleService = virtualSubtitleService;
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        if (!_virtualSubtitleService.Configuration.Enabled)
        {
            await next().ConfigureAwait(false);
            return;
        }

        var descriptor = context.ActionDescriptor as ControllerActionDescriptor;
        var controllerName = descriptor?.ControllerName ?? string.Empty;
        var actionName = descriptor?.ActionName ?? string.Empty;

        // 1. Intercept SubtitleController.GetSubtitle / GetSubtitleWithTicks for virtual stream indices.
        if (string.Equals(controllerName, "Subtitle", StringComparison.OrdinalIgnoreCase)
            && (string.Equals(actionName, "GetSubtitle", StringComparison.OrdinalIgnoreCase)
                || string.Equals(actionName, "GetSubtitleWithTicks", StringComparison.OrdinalIgnoreCase)))
        {
            if (await TryHandleVirtualSubtitleRequestAsync(context).ConfigureAwait(false))
            {
                return;
            }

            await next().ConfigureAwait(false);
            return;
        }

        // 2. Intercept MediaInfoController PlaybackInfo requests to handle virtual SubtitleStreamIndex selection.
        int? requestedVirtualIndex = null;
        Guid playbackItemId = Guid.Empty;
        DeviceProfile? deviceProfile = null;
        long startPositionTicks = 0;

        var isPlaybackInfo = string.Equals(controllerName, "MediaInfo", StringComparison.OrdinalIgnoreCase)
            && (string.Equals(actionName, "GetPostedPlaybackInfo", StringComparison.OrdinalIgnoreCase)
                || string.Equals(actionName, "GetPlaybackInfo", StringComparison.OrdinalIgnoreCase));

        if (isPlaybackInfo)
        {
            playbackItemId = GetGuidArg(context, "itemId");
            var mediaSourceId = GetStringArg(context, "mediaSourceId");
            var playbackInfoDto = context.ActionArguments.TryGetValue("playbackInfoDto", out var dtoObj) ? dtoObj : null;
            mediaSourceId ??= GetDtoProperty<string>(playbackInfoDto, "MediaSourceId");
            deviceProfile = GetDtoProperty<DeviceProfile>(playbackInfoDto, "DeviceProfile");
            startPositionTicks = GetLongArg(context, "startTimeTicks")
                ?? GetDtoNullableLong(playbackInfoDto, "StartTimeTicks")
                ?? 0;

            var subtitleStreamIndex = GetIntArg(context, "subtitleStreamIndex")
                ?? GetDtoNullableInt(playbackInfoDto, "SubtitleStreamIndex");
            if (playbackItemId != Guid.Empty
                && subtitleStreamIndex.HasValue
                && _virtualSubtitleService.IsVirtualIndexForItem(playbackItemId, mediaSourceId, subtitleStreamIndex.Value))
            {
                requestedVirtualIndex = subtitleStreamIndex.Value;
                _logger.LogDebug(
                    "Intercepted PlaybackInfo requesting virtual OpenCC subtitle index {Index} for item {ItemId}",
                    requestedVirtualIndex.Value,
                    playbackItemId);

                // Prevent StreamBuilder from failing to find the virtual index or burning in a Simplified track.
                if (context.ActionArguments.ContainsKey("subtitleStreamIndex"))
                {
                    context.ActionArguments["subtitleStreamIndex"] = -1;
                }

                SetDtoProperty(playbackInfoDto, "SubtitleStreamIndex", -1);
            }
        }

        var executed = await next().ConfigureAwait(false);

        if (executed.Exception is not null && !executed.ExceptionHandled)
        {
            return;
        }

        if (executed.Result is not ObjectResult { Value: not null } objectResult)
        {
            return;
        }

        try
        {
            switch (objectResult.Value)
            {
                case PlaybackInfoResponse playbackInfo when playbackInfo.MediaSources is not null:
                    var accessToken = ExtractAccessToken(context.HttpContext);
                    foreach (var mediaSource in playbackInfo.MediaSources)
                    {
                        var effectiveItemId = playbackItemId != Guid.Empty
                            ? playbackItemId
                            : (Guid.TryParse(mediaSource.Id, out var parsed) ? parsed : Guid.Empty);

                        _virtualSubtitleService.InjectIntoMediaSource(
                            mediaSource,
                            effectiveItemId,
                            deviceProfile,
                            accessToken,
                            requestedVirtualIndex,
                            startPositionTicks);
                    }

                    break;

                case BaseItemDto itemDto:
                    _virtualSubtitleService.InjectIntoItemDto(itemDto);
                    break;

                case QueryResult<BaseItemDto> queryResult when queryResult.Items is not null:
                    foreach (var item in queryResult.Items)
                    {
                        if (item.MediaSources is { Length: > 0 } || item.MediaStreams is { Length: > 0 })
                        {
                            _virtualSubtitleService.InjectIntoItemDto(item);
                        }
                    }

                    break;

                case IEnumerable<BaseItemDto> itemList:
                    foreach (var item in itemList)
                    {
                        if (item.MediaSources is { Length: > 0 } || item.MediaStreams is { Length: > 0 })
                        {
                            _virtualSubtitleService.InjectIntoItemDto(item);
                        }
                    }

                    break;
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "OpenCC virtual subtitle injection skipped due to unexpected error on {Controller}.{Action}", controllerName, actionName);
        }
    }

    private async Task<bool> TryHandleVirtualSubtitleRequestAsync(ActionExecutingContext context)
    {
        var itemId = GetGuidArg(context, "itemId");
        if (itemId == Guid.Empty)
        {
            itemId = GetGuidArg(context, "routeItemId");
        }

        var index = GetIntArg(context, "index") ?? GetIntArg(context, "routeIndex");
        if (itemId == Guid.Empty || !index.HasValue)
        {
            return false;
        }

        var mediaSourceId = GetStringArg(context, "mediaSourceId") ?? GetStringArg(context, "routeMediaSourceId");
        var format = GetStringArg(context, "format") ?? GetStringArg(context, "routeFormat");
        var startPositionTicks = GetLongArg(context, "startPositionTicks") ?? GetLongArg(context, "routeStartPositionTicks") ?? 0;
        var endPositionTicks = GetLongArg(context, "endPositionTicks");
        var copyTimestamps = GetBoolArg(context, "copyTimestamps") ?? false;
        var addVttTimeMap = GetBoolArg(context, "addVttTimeMap") ?? false;

        var result = await _virtualSubtitleService.TryGetConvertedSubtitleAsync(
            itemId,
            mediaSourceId,
            index.Value,
            format,
            startPositionTicks,
            endPositionTicks,
            copyTimestamps,
            addVttTimeMap,
            context.HttpContext.RequestAborted).ConfigureAwait(false);

        if (result is null)
        {
            return false;
        }

        context.Result = new FileContentResult(result.Content, result.ContentType);
        return true;
    }

    internal static string? ExtractAccessToken(HttpContext httpContext)
    {
        if (httpContext.Request.Headers.TryGetValue("X-Emby-Token", out var embyToken) && !string.IsNullOrWhiteSpace(embyToken))
        {
            return embyToken.ToString();
        }

        if (httpContext.Request.Headers.TryGetValue("X-MediaBrowser-Token", out var mbToken) && !string.IsNullOrWhiteSpace(mbToken))
        {
            return mbToken.ToString();
        }

        foreach (var headerName in new[] { "Authorization", "X-Emby-Authorization" })
        {
            if (httpContext.Request.Headers.TryGetValue(headerName, out var authHeader))
            {
                var match = AuthTokenRegex.Match(authHeader.ToString());
                if (match.Success)
                {
                    return match.Groups[1].Value;
                }
            }
        }

        if (httpContext.Request.Query.TryGetValue("api_key", out var apiKey) && !string.IsNullOrWhiteSpace(apiKey))
        {
            return apiKey.ToString();
        }

        if (httpContext.Request.Query.TryGetValue("ApiKey", out var apiKeyPascal) && !string.IsNullOrWhiteSpace(apiKeyPascal))
        {
            return apiKeyPascal.ToString();
        }

        return null;
    }

    private static T? GetDtoProperty<T>(object? dto, string propertyName) where T : class
    {
        return dto?.GetType().GetProperty(propertyName)?.GetValue(dto) as T;
    }

    private static int? GetDtoNullableInt(object? dto, string propertyName)
    {
        var val = dto?.GetType().GetProperty(propertyName)?.GetValue(dto);
        return val is int i ? i : null;
    }

    private static long? GetDtoNullableLong(object? dto, string propertyName)
    {
        var val = dto?.GetType().GetProperty(propertyName)?.GetValue(dto);
        return val is long l ? l : null;
    }

    private static void SetDtoProperty(object? dto, string propertyName, object? value)
    {
        var prop = dto?.GetType().GetProperty(propertyName);
        if (prop is not null && prop.CanWrite)
        {
            prop.SetValue(dto, value);
        }
    }

    private static Guid GetGuidArg(ActionExecutingContext context, string key)
    {
        if (!context.ActionArguments.TryGetValue(key, out var value) || value is null)
        {
            return Guid.Empty;
        }

        if (value is Guid g)
        {
            return g;
        }

        return Guid.TryParse(value.ToString(), out var parsed) ? parsed : Guid.Empty;
    }

    private static int? GetIntArg(ActionExecutingContext context, string key)
    {
        if (!context.ActionArguments.TryGetValue(key, out var value) || value is null)
        {
            return null;
        }

        if (value is int i)
        {
            return i;
        }

        return int.TryParse(value.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed)
            ? parsed
            : null;
    }

    private static long? GetLongArg(ActionExecutingContext context, string key)
    {
        if (!context.ActionArguments.TryGetValue(key, out var value) || value is null)
        {
            return null;
        }

        if (value is long l)
        {
            return l;
        }

        return long.TryParse(value.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed)
            ? parsed
            : null;
    }

    private static bool? GetBoolArg(ActionExecutingContext context, string key)
    {
        if (!context.ActionArguments.TryGetValue(key, out var value) || value is null)
        {
            return null;
        }

        if (value is bool b)
        {
            return b;
        }

        return bool.TryParse(value.ToString(), out var parsed) ? parsed : null;
    }

    private static string? GetStringArg(ActionExecutingContext context, string key)
    {
        if (!context.ActionArguments.TryGetValue(key, out var value) || value is null)
        {
            return null;
        }

        var str = value.ToString();
        return string.IsNullOrWhiteSpace(str) ? null : str;
    }

    [GeneratedRegex(@"Token=""([^""]+)""", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CreateAuthTokenRegex();
}
