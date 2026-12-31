using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Jellyfin.Plugin.OpenCC.Configuration;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.MediaEncoding;
using MediaBrowser.Model.Dlna;
using MediaBrowser.Model.Dto;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.Net;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.OpenCC.Services;

/// <summary>
/// Result of an on-the-fly OpenCC subtitle conversion request.
/// </summary>
/// <param name="Content">UTF-8 encoded converted subtitle bytes.</param>
/// <param name="ContentType">HTTP Content-Type header value.</param>
public sealed record ConvertedSubtitleResult(byte[] Content, string ContentType);

/// <summary>
/// Injects virtual Traditional Chinese subtitle streams into Jellyfin responses and
/// fulfills virtual subtitle download / HLS segment requests on the fly.
/// </summary>
public partial class VirtualSubtitleService
{
    private static readonly HashSet<string> GenericSourceTitles = new(StringComparer.OrdinalIgnoreCase)
    {
        "chinese",
        "chinese (simplified)",
        "chinese (traditional)",
        "chinese (taiwan)",
        "chinese (hong kong)",
        "simplified",
        "simplified chinese",
        "traditional",
        "traditional chinese",
        "japanese",
        "简体",
        "簡體",
        "简体中文",
        "簡體中文",
        "繁体",
        "繁體",
        "繁体中文",
        "繁體中文",
        "正體中文",
        "中文",
        "日本語",
        "日文"
    };

    private static readonly Regex DeliveryUrlDetailsRegex = CreateDeliveryUrlDetailsRegex();
    private static readonly string[] PreferredExternalTextFormats = ["vtt", "srt", "ass", "ssa", "ttml", "js"];

    private readonly ILibraryManager _libraryManager;
    private readonly IMediaSourceManager _mediaSourceManager;
    private readonly ISubtitleEncoder _subtitleEncoder;
    private readonly SubtitleTrackDetector _detector;
    private readonly OpenCcConversionService _conversionService;
    private readonly ConvertedSubtitleCache _cache;
    private readonly ILogger<VirtualSubtitleService> _logger;
    private readonly Func<PluginConfiguration> _configProvider;

    /// <summary>
    /// Initializes a new instance of the <see cref="VirtualSubtitleService"/> class.
    /// </summary>
    public VirtualSubtitleService(
        ILibraryManager libraryManager,
        IMediaSourceManager mediaSourceManager,
        ISubtitleEncoder subtitleEncoder,
        SubtitleTrackDetector detector,
        OpenCcConversionService conversionService,
        ConvertedSubtitleCache cache,
        ILogger<VirtualSubtitleService> logger,
        Func<PluginConfiguration>? configProvider = null)
    {
        _libraryManager = libraryManager;
        _mediaSourceManager = mediaSourceManager;
        _subtitleEncoder = subtitleEncoder;
        _detector = detector;
        _conversionService = conversionService;
        _cache = cache;
        _logger = logger;
        _configProvider = configProvider ?? (() => Plugin.Instance?.Configuration ?? new PluginConfiguration());
    }

    /// <summary>
    /// Gets the active plugin configuration.
    /// </summary>
    public PluginConfiguration Configuration => _configProvider();

    /// <summary>
    /// Checks whether the requested subtitle stream index corresponds to a virtual OpenCC track for the given item.
    /// </summary>
    public bool IsVirtualIndexForItem(Guid itemId, string? mediaSourceId, int subtitleStreamIndex)
    {
        var config = Configuration;
        if (!config.Enabled || subtitleStreamIndex < 0)
        {
            return false;
        }

        var item = _libraryManager.GetItemById(itemId);
        if (item is null)
        {
            return false;
        }

        var sources = _mediaSourceManager.GetStaticMediaSources(item, false);
        foreach (var source in sources)
        {
            if (!string.IsNullOrEmpty(mediaSourceId)
                && !string.Equals(source.Id, mediaSourceId, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (_detector.ResolveSourceStream(source.MediaStreams, subtitleStreamIndex, config) is not null)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Injects virtual OpenCC subtitle tracks into a <see cref="MediaSourceInfo"/> using contiguous
    /// array-aligned indices and mirroring Jellyfin's real external subtitle DeliveryUrl ticks/format.
    /// </summary>
    public void InjectIntoMediaSource(
        MediaSourceInfo mediaSource,
        Guid itemId,
        DeviceProfile? deviceProfile = null,
        string? accessToken = null,
        int? requestedVirtualSubtitleIndex = null)
    {
        var config = Configuration;
        if (!config.Enabled || mediaSource.MediaStreams is null || mediaSource.MediaStreams.Count == 0)
        {
            return;
        }

        var existingVirtualIndices = mediaSource.MediaStreams
            .Where(s => SubtitleTrackDetector.IsVirtualOpenCcStream(s, config))
            .Select(s => s.Index)
            .ToHashSet();

        var mappings = _detector.GetVirtualMappings(mediaSource.MediaStreams, config);
        if (mappings.Count == 0)
        {
            return;
        }

        var hasRequestedVirtual = false;
        var updatedStreams = new List<MediaStream>(mediaSource.MediaStreams);

        foreach (var mapping in mappings)
        {
            if (requestedVirtualSubtitleIndex.HasValue && mapping.VirtualIndex == requestedVirtualSubtitleIndex.Value)
            {
                hasRequestedVirtual = true;
            }

            if (existingVirtualIndices.Contains(mapping.VirtualIndex))
            {
                continue;
            }

            var virtualStream = CreateVirtualMediaStream(
                mapping.SourceStream,
                mapping.VirtualIndex,
                itemId,
                mediaSource.Id,
                mediaSource.MediaStreams,
                deviceProfile,
                accessToken,
                config);

            updatedStreams.Add(virtualStream);
        }

        mediaSource.MediaStreams = updatedStreams;

        if (hasRequestedVirtual && requestedVirtualSubtitleIndex.HasValue)
        {
            mediaSource.DefaultSubtitleStreamIndex = requestedVirtualSubtitleIndex.Value;
        }
    }

    /// <summary>
    /// Injects virtual Traditional Chinese subtitle tracks into a <see cref="BaseItemDto"/> (both MediaSources and MediaStreams).
    /// </summary>
    public void InjectIntoItemDto(BaseItemDto dto)
    {
        var config = Configuration;
        if (!config.Enabled)
        {
            return;
        }

        if (dto.MediaSources is { Length: > 0 })
        {
            foreach (var source in dto.MediaSources)
            {
                InjectIntoMediaSource(source, dto.Id);
            }
        }

        if (dto.MediaStreams is { Length: > 0 })
        {
            var existingVirtualIndices = dto.MediaStreams
                .Where(s => SubtitleTrackDetector.IsVirtualOpenCcStream(s, config))
                .Select(s => s.Index)
                .ToHashSet();

            var mappings = _detector.GetVirtualMappings(dto.MediaStreams, config);
            if (mappings.Count > 0)
            {
                var mediaSourceId = dto.MediaSources is { Length: > 0 }
                    ? dto.MediaSources[0].Id
                    : dto.Id.ToString("N", CultureInfo.InvariantCulture);

                var updated = new List<MediaStream>(dto.MediaStreams);
                foreach (var mapping in mappings)
                {
                    if (existingVirtualIndices.Contains(mapping.VirtualIndex))
                    {
                        continue;
                    }

                    updated.Add(CreateVirtualMediaStream(
                        mapping.SourceStream,
                        mapping.VirtualIndex,
                        dto.Id,
                        mediaSourceId,
                        dto.MediaStreams,
                        deviceProfile: null,
                        accessToken: null,
                        config));
                }

                dto.MediaStreams = updated.ToArray();
            }
        }
    }

    /// <summary>
    /// Attempts to fulfill a subtitle request if <paramref name="requestedIndex"/> is a virtual OpenCC track.
    /// Returns null if the index belongs to a real subtitle stream and should be handled by Jellyfin normally.
    /// </summary>
    public async Task<ConvertedSubtitleResult?> TryGetConvertedSubtitleAsync(
        Guid itemId,
        string? mediaSourceId,
        int requestedIndex,
        string? requestedFormat,
        long startPositionTicks,
        long? endPositionTicks,
        bool copyTimestamps,
        bool addVttTimeMap,
        CancellationToken cancellationToken)
    {
        var config = Configuration;
        if (!config.Enabled)
        {
            return null;
        }

        var item = _libraryManager.GetItemById(itemId);
        if (item is null)
        {
            return null;
        }

        var idString = itemId.ToString("N", CultureInfo.InvariantCulture);
        var effectiveMediaSourceId = string.IsNullOrWhiteSpace(mediaSourceId) ? idString : mediaSourceId;
        var mediaSources = _mediaSourceManager.GetStaticMediaSources(item, false);
        var mediaSource = mediaSources.FirstOrDefault(s => string.Equals(s.Id, effectiveMediaSourceId, StringComparison.OrdinalIgnoreCase))
            ?? mediaSources.FirstOrDefault();

        if (mediaSource is null)
        {
            return null;
        }

        var sourceStream = _detector.ResolveSourceStream(mediaSource.MediaStreams, requestedIndex, config);
        if (sourceStream is null)
        {
            return null;
        }

        var format = NormalizeRequestedFormat(requestedFormat, sourceStream.Codec);
        var encoderFormat = string.Equals(format, "js", StringComparison.OrdinalIgnoreCase) ? "json" : format;
        var effectiveEndTicks = endPositionTicks ?? 0;

        var sourceStamp = BuildSourceStamp(item, mediaSource, sourceStream);
        var cacheKey = ConvertedSubtitleCache.BuildKey(
            itemId,
            mediaSource.Id ?? effectiveMediaSourceId,
            sourceStream.Index,
            encoderFormat,
            startPositionTicks,
            effectiveEndTicks,
            copyTimestamps,
            config.Profile.ToString(),
            config.ConvertPunctuation,
            sourceStamp);

        var bytes = await _cache.TryGetAsync(cacheKey, config.EnableDiskCache, cancellationToken).ConfigureAwait(false);
        if (bytes is null)
        {
            _logger.LogDebug(
                "Converting subtitle on the fly: Item={ItemId}, MediaSource={MediaSourceId}, SourceIndex={SourceIndex}, VirtualIndex={VirtualIndex}, Format={Format}, Profile={Profile}",
                itemId,
                mediaSource.Id,
                sourceStream.Index,
                requestedIndex,
                encoderFormat,
                config.Profile);

            await using var rawStream = await _subtitleEncoder.GetSubtitles(
                item,
                mediaSource.Id ?? effectiveMediaSourceId,
                sourceStream.Index,
                encoderFormat,
                startPositionTicks,
                effectiveEndTicks,
                copyTimestamps,
                cancellationToken).ConfigureAwait(false);

            using var reader = new StreamReader(rawStream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
            var rawText = await reader.ReadToEndAsync(cancellationToken).ConfigureAwait(false);
            var convertedText = _conversionService.ConvertSubtitle(rawText, encoderFormat, config.Profile, config.ConvertPunctuation);
            bytes = Encoding.UTF8.GetBytes(convertedText);

            await _cache.SetAsync(cacheKey, bytes, config.EnableDiskCache, cancellationToken).ConfigureAwait(false);
        }

        if (string.Equals(encoderFormat, "vtt", StringComparison.OrdinalIgnoreCase) && addVttTimeMap)
        {
            var vttText = Encoding.UTF8.GetString(bytes);
            if (!vttText.Contains("X-TIMESTAMP-MAP=", StringComparison.OrdinalIgnoreCase))
            {
                vttText = vttText.Replace(
                    "WEBVTT",
                    "WEBVTT\nX-TIMESTAMP-MAP=MPEGTS:900000,LOCAL:00:00:00.000",
                    StringComparison.Ordinal);
                bytes = Encoding.UTF8.GetBytes(vttText);
            }
        }

        var contentType = MimeTypes.GetMimeType("file." + encoderFormat);
        return new ConvertedSubtitleResult(bytes, contentType);
    }

    internal static MediaStream CreateVirtualMediaStream(
        MediaStream source,
        int virtualIndex,
        Guid itemId,
        string? mediaSourceId,
        IReadOnlyList<MediaStream>? allStreams,
        DeviceProfile? deviceProfile,
        string? accessToken,
        PluginConfiguration config)
    {
        var (deliveryMethod, deliveryFormat, codec, deliveryStartTicks) = ResolveDeliveryFormat(source, allStreams, deviceProfile, config);
        var effectiveMediaSourceId = string.IsNullOrWhiteSpace(mediaSourceId)
            ? itemId.ToString("N", CultureInfo.InvariantCulture)
            : mediaSourceId;

        string? deliveryUrl = null;
        if (deliveryMethod == SubtitleDeliveryMethod.External)
        {
            deliveryUrl = string.Format(
                CultureInfo.InvariantCulture,
                "/Videos/{0}/{1}/Subtitles/{2}/{3}/Stream.{4}",
                itemId.ToString("N", CultureInfo.InvariantCulture),
                effectiveMediaSourceId,
                virtualIndex.ToString(CultureInfo.InvariantCulture),
                deliveryStartTicks.ToString(CultureInfo.InvariantCulture),
                deliveryFormat);

            if (!string.IsNullOrEmpty(accessToken))
            {
                deliveryUrl += "?ApiKey=" + Uri.EscapeDataString(accessToken);
            }
        }

        return new MediaStream
        {
            Type = MediaStreamType.Subtitle,
            Index = virtualIndex,
            Codec = codec,
            Language = config.ResolveTargetLanguage(),
            Title = BuildVirtualTitle(source, config),
            IsExternal = true,
            SupportsExternalStream = true,
            IsDefault = false,
            IsForced = source.IsForced,
            IsHearingImpaired = source.IsHearingImpaired,
            DeliveryMethod = deliveryMethod,
            DeliveryUrl = deliveryUrl,
            IsExternalUrl = deliveryMethod == SubtitleDeliveryMethod.External ? false : null,
            LocalizedDefault = source.LocalizedDefault,
            LocalizedExternal = source.LocalizedExternal,
            LocalizedForced = source.LocalizedForced,
            LocalizedHearingImpaired = source.LocalizedHearingImpaired,
            LocalizedUndefined = source.LocalizedUndefined
        };
    }

    public static string BuildVirtualTitle(MediaStream source, PluginConfiguration config)
    {
        var label = config.ResolveVirtualTrackLabel();
        var rawTitle = (source.Title ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(rawTitle) || GenericSourceTitles.Contains(rawTitle))
        {
            return label;
        }

        return $"{rawTitle} ({label})";
    }

    public static (SubtitleDeliveryMethod Method, string DeliveryFormat, string Codec, long DeliveryStartTicks) ResolveDeliveryFormat(
        MediaStream source,
        IReadOnlyList<MediaStream>? allStreams,
        DeviceProfile? deviceProfile,
        PluginConfiguration config)
    {
        var sourceFormat = MapCodecToFormat(source.Codec);

        // 1. If Jellyfin already computed an External DeliveryUrl for the source track, mirror BOTH its
        // format (vtt/srt/ass/js) and startPositionTicks (0 for DirectPlay/HLS VOD).
        if (source.DeliveryMethod == SubtitleDeliveryMethod.External && !string.IsNullOrWhiteSpace(source.DeliveryUrl))
        {
            var match = DeliveryUrlDetailsRegex.Match(source.DeliveryUrl);
            if (match.Success)
            {
                var mirroredTicks = long.TryParse(match.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed)
                    ? parsed
                    : 0;
                var mirroredFormat = match.Groups[2].Value.ToLowerInvariant();
                return (SubtitleDeliveryMethod.External, mirroredFormat, MapFormatToCodec(mirroredFormat, source.Codec), mirroredTicks);
            }
        }

        // Check any other real (non-virtual) external subtitle stream so we mirror Jellyfin's DeliveryUrl ticks
        // (and format for non-styled subtitles) consistently on resumed playback.
        long fallbackTicks = 0;
        string? siblingExternalFormat = null;
        if (allStreams is not null)
        {
            var realExternal = allStreams.FirstOrDefault(s =>
                s.Type == MediaStreamType.Subtitle
                && s.DeliveryMethod == SubtitleDeliveryMethod.External
                && !string.IsNullOrWhiteSpace(s.DeliveryUrl)
                && !SubtitleTrackDetector.IsVirtualOpenCcStream(s, config));

            if (realExternal is not null)
            {
                var match = DeliveryUrlDetailsRegex.Match(realExternal.DeliveryUrl!);
                if (match.Success)
                {
                    if (long.TryParse(match.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed))
                    {
                        fallbackTicks = parsed;
                    }

                    var fmt = match.Groups[2].Value.ToLowerInvariant();
                    if (fmt is "vtt" or "srt" or "ass" or "ssa" or "ttml" or "js")
                    {
                        siblingExternalFormat = fmt;
                    }
                }
            }
        }

        // 2. Check DeviceProfile for External delivery BEFORE falling back to HLS, because virtual tracks
        // are delivered via SubtitleController URLs rather than master.m3u8 media playlists.
        if (deviceProfile?.SubtitleProfiles is { Length: > 0 } profiles)
        {
            var externalFormats = profiles
                .Where(p => p.Method == SubtitleDeliveryMethod.External && !string.IsNullOrWhiteSpace(p.Format))
                .Select(p => p.Format.Trim().ToLowerInvariant())
                .ToList();

            // Keep ASS/SSA styling when the client supports external ASS/SSA.
            if (sourceFormat is "ass" or "ssa")
            {
                if (externalFormats.Contains(sourceFormat, StringComparer.OrdinalIgnoreCase))
                {
                    return (SubtitleDeliveryMethod.External, sourceFormat, MapFormatToCodec(sourceFormat, source.Codec), fallbackTicks);
                }

                if (sourceFormat == "ssa" && externalFormats.Contains("ass", StringComparer.OrdinalIgnoreCase))
                {
                    return (SubtitleDeliveryMethod.External, "ass", "ass", fallbackTicks);
                }
            }

            // Mirror Jellyfin's chosen external format from a real sibling subtitle when supported (e.g. vtt on iOS/Web).
            if (siblingExternalFormat is not null
                && externalFormats.Contains(siblingExternalFormat, StringComparer.OrdinalIgnoreCase))
            {
                return (SubtitleDeliveryMethod.External, siblingExternalFormat, MapFormatToCodec(siblingExternalFormat, source.Codec), fallbackTicks);
            }

            // Otherwise prefer vtt -> srt -> ass -> ssa -> ttml -> js so jellyfin-web / Jellyfin iOS render reliably.
            foreach (var candidate in PreferredExternalTextFormats)
            {
                if (externalFormats.Contains(candidate, StringComparer.OrdinalIgnoreCase))
                {
                    return (SubtitleDeliveryMethod.External, candidate, MapFormatToCodec(candidate, source.Codec), fallbackTicks);
                }
            }

            if (profiles.Any(p => p.Method == SubtitleDeliveryMethod.Hls))
            {
                return (SubtitleDeliveryMethod.Hls, "vtt", "vtt", 0);
            }
        }

        // 3. If no DeviceProfile was provided, mirror sibling external format or source HLS if present.
        if (siblingExternalFormat is not null && sourceFormat is not ("ass" or "ssa"))
        {
            return (SubtitleDeliveryMethod.External, siblingExternalFormat, MapFormatToCodec(siblingExternalFormat, source.Codec), fallbackTicks);
        }

        if (source.DeliveryMethod == SubtitleDeliveryMethod.Hls)
        {
            return (SubtitleDeliveryMethod.Hls, "vtt", "vtt", 0);
        }

        // 4. Fallback: External with the source's text format (defaulting to srt) at 0 ticks.
        return (SubtitleDeliveryMethod.External, sourceFormat, MapFormatToCodec(sourceFormat, source.Codec), fallbackTicks);
    }

    internal static string MapCodecToFormat(string? codec)
    {
        return (codec ?? string.Empty).Trim().ToLowerInvariant() switch
        {
            "ass" => "ass",
            "ssa" => "ssa",
            "vtt" or "webvtt" => "vtt",
            "ttml" or "dfxp" => "ttml",
            "smi" or "sami" => "smi",
            _ => "srt"
        };
    }

    private static string MapFormatToCodec(string format, string? fallbackCodec)
    {
        return format.ToLowerInvariant() switch
        {
            "srt" => "subrip",
            "ass" => "ass",
            "ssa" => "ssa",
            "vtt" => "vtt",
            "ttml" => "ttml",
            "js" or "json" => string.IsNullOrWhiteSpace(fallbackCodec) ? "subrip" : fallbackCodec,
            _ => string.IsNullOrWhiteSpace(fallbackCodec) ? "subrip" : fallbackCodec
        };
    }

    private static string NormalizeRequestedFormat(string? requestedFormat, string? sourceCodec)
    {
        if (string.IsNullOrWhiteSpace(requestedFormat))
        {
            return MapCodecToFormat(sourceCodec);
        }

        var trimmed = requestedFormat.Trim().TrimStart('.').ToLowerInvariant();
        return trimmed == "subrip" ? "srt" : trimmed;
    }

    private static string BuildSourceStamp(BaseItem item, MediaSourceInfo mediaSource, MediaStream sourceStream)
    {
        if (sourceStream.IsExternal && !string.IsNullOrWhiteSpace(sourceStream.Path))
        {
            try
            {
                var fi = new FileInfo(sourceStream.Path);
                if (fi.Exists)
                {
                    return $"ext:{fi.LastWriteTimeUtc.Ticks}:{fi.Length}";
                }
            }
            catch (IOException)
            {
                // Fall back to item metadata stamp.
            }
        }

        return $"emb:{item.DateModified.Ticks}:{mediaSource.ETag ?? string.Empty}";
    }

    [GeneratedRegex(@"/Subtitles/\d+/(\d+)/Stream\.([a-zA-Z0-9]+)(?:\?|$)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CreateDeliveryUrlDetailsRegex();
}
