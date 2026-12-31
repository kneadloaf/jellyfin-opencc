using System.Net.Mime;
using System.Text.Json.Serialization;
using Jellyfin.Plugin.OpenCC.Configuration;
using Jellyfin.Plugin.OpenCC.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.OpenCC.Api;

/// <summary>
/// Request payload for live OpenCC conversion tests from the Dashboard config page.
/// </summary>
public sealed class ConvertTextRequest
{
    /// <summary>
    /// Gets or sets the input text to convert.
    /// </summary>
    public string Text { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the OpenCC profile to apply.
    /// </summary>
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public OpenCcProfile Profile { get; set; } = OpenCcProfile.S2T;

    /// <summary>
    /// Gets or sets a value indicating whether punctuation should also be converted.
    /// </summary>
    public bool ConvertPunctuation { get; set; }
}

/// <summary>
/// HTTP endpoints for the OpenCC Dashboard configuration page: profile catalog, diagnostics, cache clearing, and live testing.
/// </summary>
[ApiController]
[Route("Plugins/OpenCC")]
public class OpenCcController : ControllerBase
{
    private readonly OpenCcConversionService _conversionService;
    private readonly ConvertedSubtitleCache _cache;

    /// <summary>
    /// Initializes a new instance of the <see cref="OpenCcController"/> class.
    /// </summary>
    public OpenCcController(
        OpenCcConversionService conversionService,
        ConvertedSubtitleCache cache)
    {
        _conversionService = conversionService;
        _cache = cache;
    }

    /// <summary>
    /// Returns all supported OpenCC profiles with grouping, recommended language codes, labels, and sample texts.
    /// </summary>
    [HttpGet("profiles")]
    [Authorize(Policy = "RequiresElevation")]
    [Produces(MediaTypeNames.Application.Json)]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public IActionResult GetProfiles()
    {
        var profiles = OpenCcProfileCatalog.All.Select(p => new
        {
            id = p.Id,
            code = p.Code,
            name = p.Name,
            group = p.Group,
            description = p.Description,
            direction = p.Direction.ToString(),
            defaultTargetLanguage = p.DefaultTargetLanguage,
            defaultTrackLabel = p.DefaultTrackLabel,
            sampleInput = p.SampleInput
        });

        return Ok(profiles);
    }

    /// <summary>
    /// Returns live plugin and cache status for the Dashboard configuration page.
    /// </summary>
    [HttpGet("status")]
    [Authorize(Policy = "RequiresElevation")]
    [Produces(MediaTypeNames.Application.Json)]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public IActionResult GetStatus()
    {
        var config = Plugin.Instance?.Configuration ?? new PluginConfiguration();
        var descriptor = OpenCcProfileCatalog.Get(config.Profile);
        var (memoryCount, diskCount) = _cache.GetStats();

        return Ok(new
        {
            enabled = config.Enabled,
            onboardingCompleted = config.OnboardingCompleted,
            profile = descriptor.Id,
            profileCode = descriptor.Code,
            profileName = descriptor.Name,
            targetLanguage = config.ResolveTargetLanguage(),
            virtualTrackLabel = config.ResolveVirtualTrackLabel(),
            memoryCacheEntries = memoryCount,
            diskCacheEntries = diskCount
        });
    }

    /// <summary>
    /// Clears all in-memory and on-disk converted subtitle cache entries.
    /// </summary>
    [HttpPost("cache/clear")]
    [Authorize(Policy = "RequiresElevation")]
    [Produces(MediaTypeNames.Application.Json)]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public IActionResult ClearCache()
    {
        var cleared = _cache.Clear();
        return Ok(new { cleared });
    }

    /// <summary>
    /// Converts sample text using the selected OpenCC profile.
    /// </summary>
    [HttpPost("convert")]
    [Authorize(Policy = "RequiresElevation")]
    [Produces(MediaTypeNames.Application.Json)]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public IActionResult ConvertSample([FromBody] ConvertTextRequest request)
    {
        var input = request?.Text ?? string.Empty;
        var profile = request?.Profile ?? OpenCcProfile.S2T;
        var convertPunctuation = request?.ConvertPunctuation ?? false;

        var converted = _conversionService.ConvertText(input, profile, convertPunctuation);
        var variant = _conversionService.DetectChineseVariant(input);

        return Ok(new
        {
            converted,
            detectedVariant = variant switch
            {
                1 => "traditional",
                2 => "simplified",
                _ => "neutral"
            }
        });
    }
}
