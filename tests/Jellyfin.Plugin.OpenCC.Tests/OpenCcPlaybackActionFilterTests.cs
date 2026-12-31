using System.Text;
using Jellyfin.Plugin.OpenCC.Configuration;
using Jellyfin.Plugin.OpenCC.Filters;
using Jellyfin.Plugin.OpenCC.Services;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.MediaEncoding;
using MediaBrowser.Model.Dlna;
using MediaBrowser.Model.Dto;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.MediaInfo;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace Jellyfin.Plugin.OpenCC.Tests;

public class OpenCcPlaybackActionFilterTests
{
    private sealed class FakePlaybackInfoDto
    {
        public string? MediaSourceId { get; set; }

        public int? SubtitleStreamIndex { get; set; }

        public long? StartTimeTicks { get; set; }

        public DeviceProfile? DeviceProfile { get; set; }
    }

    private sealed class TestVideoItem : Video
    {
    }

    [Fact]
    public async Task PlaybackInfo_InjectsVirtualTrackAndPreservesVirtualSelection()
    {
        var itemId = Guid.NewGuid();
        var mediaSourceId = itemId.ToString("N");

        var realStreams = new List<MediaStream>
        {
            new() { Index = 0, Type = MediaStreamType.Video, Codec = "h264" },
            new() { Index = 1, Type = MediaStreamType.Audio, Codec = "aac", Language = "chi" },
            new() { Index = 2, Type = MediaStreamType.Subtitle, Codec = "ass", Language = "zh-CN", Title = "简中特效", DeliveryMethod = SubtitleDeliveryMethod.Embed }
        };

        var (filter, _, _, _) = CreateHarness(itemId, mediaSourceId, realStreams, rawSubtitleContent: string.Empty);

        var deviceProfile = new DeviceProfile
        {
            SubtitleProfiles =
            [
                new SubtitleProfile { Format = "ass", Method = SubtitleDeliveryMethod.External },
                new SubtitleProfile { Format = "srt", Method = SubtitleDeliveryMethod.External }
            ]
        };

        var dto = new FakePlaybackInfoDto
        {
            MediaSourceId = mediaSourceId,
            SubtitleStreamIndex = 3, // Virtual index for stream 2
            DeviceProfile = deviceProfile
        };

        var httpContext = new DefaultHttpContext();
        httpContext.Request.Headers["X-Emby-Token"] = "secret-token";

        var actionArgs = new Dictionary<string, object?>
        {
            ["itemId"] = itemId,
            ["subtitleStreamIndex"] = 3,
            ["playbackInfoDto"] = dto
        };

        var executingContext = CreateExecutingContext(httpContext, "MediaInfo", "GetPostedPlaybackInfo", actionArgs);

        var response = new PlaybackInfoResponse
        {
            MediaSources =
            [
                new MediaSourceInfo
                {
                    Id = mediaSourceId,
                    MediaStreams = realStreams.ToList()
                }
            ]
        };

        int? seenSubtitleIndexByController = null;

        await filter.OnActionExecutionAsync(executingContext, () =>
        {
            seenSubtitleIndexByController = dto.SubtitleStreamIndex;
            var executed = new ActionExecutedContext(executingContext, [], new object())
            {
                Result = new ObjectResult(response)
            };
            return Task.FromResult(executed);
        });

        // Controller should have seen -1 so StreamBuilder does not reject or burn in the Simplified track.
        Assert.Equal(-1, seenSubtitleIndexByController);

        var source = Assert.Single(response.MediaSources);
        Assert.Equal(4, source.MediaStreams.Count);
        Assert.Equal(3, source.DefaultSubtitleStreamIndex);

        var virtualStream = source.MediaStreams.Single(s => s.Index == 3);
        Assert.Equal("zh-Hant", virtualStream.Language);
        Assert.Equal("简中特效 (Traditional (OpenCC))", virtualStream.Title);
        Assert.Equal("ass", virtualStream.Codec);
        Assert.True(virtualStream.IsExternal);
        Assert.Equal(SubtitleDeliveryMethod.External, virtualStream.DeliveryMethod);
        Assert.Equal($"/Videos/{itemId:N}/{mediaSourceId}/Subtitles/3/0/Stream.ass?ApiKey=secret-token", virtualStream.DeliveryUrl);
        Assert.False(virtualStream.IsExternalUrl);
        Assert.Equal(50, filter.Order);
    }

    [Fact]
    public async Task GetSubtitle_ShortCircuitsVirtualIndexAndReturnsOpenCcConvertedVttWithTimeMap()
    {
        var itemId = Guid.NewGuid();
        var mediaSourceId = itemId.ToString("N");

        var realStreams = new List<MediaStream>
        {
            new() { Index = 0, Type = MediaStreamType.Video, Codec = "h264" },
            new() { Index = 1, Type = MediaStreamType.Subtitle, Codec = "subrip", Language = "zh-CN", Title = "简体中文" }
        };

        const string rawVtt = """
            WEBVTT

            00:00:01.000 --> 00:00:03.000
            欢迎使用简体转繁体字幕
            """;

        var (filter, encoderMock, _, _) = CreateHarness(itemId, mediaSourceId, realStreams, rawVtt);

        var actionArgs = new Dictionary<string, object?>
        {
            ["routeItemId"] = itemId,
            ["routeMediaSourceId"] = mediaSourceId,
            ["routeIndex"] = 2, // Virtual index mapped to source index 1
            ["routeFormat"] = "vtt",
            ["addVttTimeMap"] = true
        };

        var executingContext = CreateExecutingContext(new DefaultHttpContext(), "Subtitle", "GetSubtitle", actionArgs);
        var nextCalled = false;

        await filter.OnActionExecutionAsync(executingContext, () =>
        {
            nextCalled = true;
            return Task.FromResult(new ActionExecutedContext(executingContext, [], new object()));
        });

        Assert.False(nextCalled);
        var fileResult = Assert.IsType<FileContentResult>(executingContext.Result);
        var text = Encoding.UTF8.GetString(fileResult.FileContents);

        Assert.Contains("X-TIMESTAMP-MAP=MPEGTS:900000,LOCAL:00:00:00.000", text);
        Assert.Contains("歡迎使用簡體轉繁體字幕", text);

        encoderMock.Verify(
            e => e.GetSubtitles(
                It.IsAny<BaseItem>(),
                mediaSourceId,
                1, // Source index, NOT virtual index 2!
                "vtt",
                0,
                0,
                false,
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task GetSubtitle_PassesRealSubtitleIndexThroughToController()
    {
        var itemId = Guid.NewGuid();
        var mediaSourceId = itemId.ToString("N");

        var realStreams = new List<MediaStream>
        {
            new() { Index = 0, Type = MediaStreamType.Video, Codec = "h264" },
            new() { Index = 1, Type = MediaStreamType.Subtitle, Codec = "subrip", Language = "zh-CN" }
        };

        var (filter, encoderMock, _, _) = CreateHarness(itemId, mediaSourceId, realStreams, string.Empty);

        var actionArgs = new Dictionary<string, object?>
        {
            ["routeItemId"] = itemId,
            ["routeMediaSourceId"] = mediaSourceId,
            ["routeIndex"] = 1, // Real index
            ["routeFormat"] = "srt"
        };

        var executingContext = CreateExecutingContext(new DefaultHttpContext(), "Subtitle", "GetSubtitle", actionArgs);
        var nextCalled = false;

        await filter.OnActionExecutionAsync(executingContext, () =>
        {
            nextCalled = true;
            return Task.FromResult(new ActionExecutedContext(executingContext, [], new object()));
        });

        Assert.True(nextCalled);
        encoderMock.Verify(
            e => e.GetSubtitles(
                It.IsAny<BaseItem>(),
                It.IsAny<string>(),
                It.IsAny<int>(),
                It.IsAny<string>(),
                It.IsAny<long>(),
                It.IsAny<long>(),
                It.IsAny<bool>(),
                It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task ItemDtoEndpoint_InjectsVirtualTracksIntoMediaSourcesAndMediaStreams()
    {
        var itemId = Guid.NewGuid();
        var mediaSourceId = itemId.ToString("N");
        var realStreams = new List<MediaStream>
        {
            new() { Index = 0, Type = MediaStreamType.Video, Codec = "hevc" },
            new() { Index = 1, Type = MediaStreamType.Subtitle, Codec = "subrip", Language = "chi" }
        };

        var (filter, _, _, _) = CreateHarness(itemId, mediaSourceId, realStreams, string.Empty);

        var itemDto = new BaseItemDto
        {
            Id = itemId,
            MediaSources =
            [
                new MediaSourceInfo { Id = mediaSourceId, MediaStreams = realStreams.ToList() }
            ],
            MediaStreams = realStreams.ToArray()
        };

        var executingContext = CreateExecutingContext(new DefaultHttpContext(), "UserLibrary", "GetItem", new Dictionary<string, object?>());

        await filter.OnActionExecutionAsync(executingContext, () =>
        {
            var executed = new ActionExecutedContext(executingContext, [], new object())
            {
                Result = new ObjectResult(itemDto)
            };
            return Task.FromResult(executed);
        });

        Assert.Equal(3, itemDto.MediaStreams.Length);
        Assert.Contains(itemDto.MediaStreams, s => s.Index == 2 && s.Language == "zh-Hant" && s.Title == "Traditional (OpenCC)");
        Assert.Equal(3, itemDto.MediaSources[0].MediaStreams.Count);
    }

    [Fact]
    public void BuildVirtualTitle_StripsRedundantGenericSourceTitle()
    {
        var config = new PluginConfiguration { Profile = OpenCcProfile.S2Twp };
        var genericSource = new MediaStream { Type = MediaStreamType.Subtitle, Title = "Chinese (Simplified)" };
        var customSource = new MediaStream { Type = MediaStreamType.Subtitle, Title = "双语特效" };

        Assert.Equal("繁體中文 (台灣, OpenCC)", VirtualSubtitleService.BuildVirtualTitle(genericSource, config));
        Assert.Equal("双语特效 (繁體中文 (台灣, OpenCC))", VirtualSubtitleService.BuildVirtualTitle(customSource, config));
    }

    [Fact]
    public async Task PlaybackInfo_ResumedPlayback_MirrorsRealExternalDeliveryUrlTicksInsteadOfStartTimeTicks()
    {
        var itemId = Guid.NewGuid();
        var mediaSourceId = itemId.ToString("N");

        var realStreams = new List<MediaStream>
        {
            new() { Index = 0, Type = MediaStreamType.Video, Codec = "h264" },
            new() { Index = 1, Type = MediaStreamType.Audio, Codec = "aac", Language = "eng" },
            new()
            {
                Index = 2,
                Type = MediaStreamType.Subtitle,
                Codec = "subrip",
                Language = "zh-CN",
                DeliveryMethod = SubtitleDeliveryMethod.External,
                DeliveryUrl = $"/Videos/{mediaSourceId}/{mediaSourceId}/Subtitles/2/0/Stream.vtt?ApiKey=tok"
            }
        };

        var (filter, _, _, _) = CreateHarness(itemId, mediaSourceId, realStreams, rawSubtitleContent: string.Empty);

        var dto = new FakePlaybackInfoDto
        {
            MediaSourceId = mediaSourceId,
            StartTimeTicks = 20_689_000_000L, // Resumed at ~34m 28s
            SubtitleStreamIndex = 3,
            DeviceProfile = new DeviceProfile
            {
                SubtitleProfiles =
                [
                    new SubtitleProfile { Format = "srt", Method = SubtitleDeliveryMethod.External },
                    new SubtitleProfile { Format = "vtt", Method = SubtitleDeliveryMethod.External },
                    new SubtitleProfile { Format = "vtt", Method = SubtitleDeliveryMethod.Hls }
                ]
            }
        };

        var httpContext = new DefaultHttpContext();
        httpContext.Request.Headers["X-Emby-Token"] = "tok";

        var executingContext = CreateExecutingContext(
            httpContext,
            "MediaInfo",
            "GetPostedPlaybackInfo",
            new Dictionary<string, object?>
            {
                ["itemId"] = itemId,
                ["startTimeTicks"] = 20_689_000_000L,
                ["subtitleStreamIndex"] = 3,
                ["playbackInfoDto"] = dto
            });

        var response = new PlaybackInfoResponse
        {
            MediaSources = [new MediaSourceInfo { Id = mediaSourceId, MediaStreams = realStreams.ToList() }]
        };

        await filter.OnActionExecutionAsync(executingContext, () =>
            Task.FromResult(new ActionExecutedContext(executingContext, [], new object()) { Result = new ObjectResult(response) }));

        var source = Assert.Single(response.MediaSources);
        Assert.Equal(4, source.MediaStreams.Count);
        var virtualStream = source.MediaStreams[3];
        Assert.Equal(3, virtualStream.Index);
        Assert.Equal(3, source.DefaultSubtitleStreamIndex);
        // Must mirror real stream's /0/Stream.vtt, NOT StartTimeTicks (20689000000)!
        Assert.Equal($"/Videos/{mediaSourceId}/{mediaSourceId}/Subtitles/3/0/Stream.vtt?ApiKey=tok", virtualStream.DeliveryUrl);
    }

    [Fact]
    public void ResolveDeliveryFormat_PrefersExternalVttOverSrtAndHlsWhenDeviceProfileSupportsExternal()
    {
        var config = new PluginConfiguration();
        var source = new MediaStream
        {
            Index = 1,
            Type = MediaStreamType.Subtitle,
            Codec = "subrip",
            Language = "zh-CN",
            DeliveryMethod = SubtitleDeliveryMethod.Hls
        };
        var deviceProfile = new DeviceProfile
        {
            SubtitleProfiles =
            [
                new SubtitleProfile { Format = "srt", Method = SubtitleDeliveryMethod.External },
                new SubtitleProfile { Format = "vtt", Method = SubtitleDeliveryMethod.External },
                new SubtitleProfile { Format = "vtt", Method = SubtitleDeliveryMethod.Hls }
            ]
        };

        var (method, format, codec, ticks) = VirtualSubtitleService.ResolveDeliveryFormat(source, [source], deviceProfile, config);

        Assert.Equal(SubtitleDeliveryMethod.External, method);
        Assert.Equal("vtt", format);
        Assert.Equal("vtt", codec);
        Assert.Equal(0, ticks);
    }

    private static (OpenCcPlaybackActionFilter Filter, Mock<ISubtitleEncoder> EncoderMock, ConvertedSubtitleCache Cache, string TempDir)
        CreateHarness(Guid itemId, string mediaSourceId, List<MediaStream> realStreams, string rawSubtitleContent)
    {
        var item = new TestVideoItem { Id = itemId, DateModified = DateTime.UtcNow };

        var libraryMock = new Mock<ILibraryManager>();
        libraryMock.Setup(l => l.GetItemById(itemId)).Returns(item);

        var mediaSourceMock = new Mock<IMediaSourceManager>();
        mediaSourceMock
            .Setup(m => m.GetStaticMediaSources(item, false, It.IsAny<Jellyfin.Database.Implementations.Entities.User?>()))
            .Returns([new MediaSourceInfo { Id = mediaSourceId, MediaStreams = realStreams.ToList() }]);

        var encoderMock = new Mock<ISubtitleEncoder>();
        encoderMock
            .Setup(e => e.GetSubtitles(
                It.IsAny<BaseItem>(),
                It.IsAny<string>(),
                It.IsAny<int>(),
                It.IsAny<string>(),
                It.IsAny<long>(),
                It.IsAny<long>(),
                It.IsAny<bool>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => new MemoryStream(Encoding.UTF8.GetBytes(rawSubtitleContent)));

        var tempDir = Path.Combine(Path.GetTempPath(), "opencc-filter-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);

        var conversionService = new OpenCcConversionService();
        var detector = new SubtitleTrackDetector(conversionService);
        var cache = new ConvertedSubtitleCache(tempDir, NullLogger<ConvertedSubtitleCache>.Instance);
        var config = new PluginConfiguration
        {
            Enabled = true,
            Profile = OpenCcProfile.S2T,
            EnableDiskCache = false
        };

        var virtualService = new VirtualSubtitleService(
            libraryMock.Object,
            mediaSourceMock.Object,
            encoderMock.Object,
            detector,
            conversionService,
            cache,
            NullLogger<VirtualSubtitleService>.Instance,
            () => config);

        var filter = new OpenCcPlaybackActionFilter(virtualService, NullLogger<OpenCcPlaybackActionFilter>.Instance);
        return (filter, encoderMock, cache, tempDir);
    }

    private static ActionExecutingContext CreateExecutingContext(
        HttpContext httpContext,
        string controllerName,
        string actionName,
        IDictionary<string, object?> actionArguments)
    {
        var descriptor = new ControllerActionDescriptor
        {
            ControllerName = controllerName,
            ActionName = actionName
        };

        var actionContext = new ActionContext(httpContext, new RouteData(), descriptor);
        return new ActionExecutingContext(actionContext, [], actionArguments, new object());
    }
}
