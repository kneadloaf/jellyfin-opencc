using Jellyfin.Plugin.OpenCC.Configuration;
using Jellyfin.Plugin.OpenCC.Services;
using MediaBrowser.Model.Entities;
using Xunit;

namespace Jellyfin.Plugin.OpenCC.Tests;

public class SubtitleTrackDetectorTests
{
    private readonly OpenCcConversionService _conversionService = new();
    private readonly SubtitleTrackDetector _detector;

    public SubtitleTrackDetectorTests()
    {
        _detector = new SubtitleTrackDetector(_conversionService);
    }

    [Fact]
    public void GetVirtualMappings_CreatesSequentialIndicesForSimplifiedAndGenericChineseOnly()
    {
        var config = new PluginConfiguration
        {
            Enabled = true,
            IncludeGenericChineseTracks = true,
            SkipWhenTraditionalExists = false
        };

        var streams = new List<MediaStream>
        {
            new() { Index = 0, Type = MediaStreamType.Video, Codec = "h264" },
            new() { Index = 1, Type = MediaStreamType.Audio, Codec = "aac", Language = "chi" },
            new() { Index = 2, Type = MediaStreamType.Subtitle, Codec = "subrip", Language = "eng", Title = "English" },
            new() { Index = 3, Type = MediaStreamType.Subtitle, Codec = "ass", Language = "zh-CN", Title = "简中特效" },
            new() { Index = 4, Type = MediaStreamType.Subtitle, Codec = "subrip", Language = "zh-HK", Title = "繁體中文" },
            new() { Index = 5, Type = MediaStreamType.Subtitle, Codec = "pgssub", Language = "zh-CN", Title = "简体 PGS" },
            new() { Index = 6, Type = MediaStreamType.Subtitle, Codec = "subrip", Language = "chi" }
        };

        var mappings = _detector.GetVirtualMappings(streams, config);

        Assert.Equal(2, mappings.Count);
        Assert.Equal(7, mappings[0].VirtualIndex);
        Assert.Equal(3, mappings[0].SourceStream.Index);
        Assert.Equal(8, mappings[1].VirtualIndex);
        Assert.Equal(6, mappings[1].SourceStream.Index);
    }

    [Fact]
    public void GetVirtualMappings_SkipsWhenTraditionalExistsAndSettingEnabled()
    {
        var config = new PluginConfiguration
        {
            Enabled = true,
            SkipWhenTraditionalExists = true
        };

        var streams = new List<MediaStream>
        {
            new() { Index = 0, Type = MediaStreamType.Video, Codec = "hevc" },
            new() { Index = 1, Type = MediaStreamType.Subtitle, Codec = "subrip", Language = "zh-CN" },
            new() { Index = 2, Type = MediaStreamType.Subtitle, Codec = "subrip", Language = "zh-TW" }
        };

        var mappings = _detector.GetVirtualMappings(streams, config);
        Assert.Empty(mappings);
    }

    [Fact]
    public void ClassifyTrack_SamplesExternalGenericChineseFileToSkipAlreadyTraditional()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "opencc-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        try
        {
            var tradPath = Path.Combine(tempDir, "movie.chi.srt");
            var simpPath = Path.Combine(tempDir, "movie2.chi.srt");

            File.WriteAllText(tradPath, "1\n00:00:01,000 --> 00:00:03,000\n歡迎來到香港，這是繁體中文測試字幕，畫面清晰流暢。\n");
            File.WriteAllText(simpPath, "1\n00:00:01,000 --> 00:00:03,000\n欢迎来到香港，这是简体中文测试字幕，画面清晰流畅。\n");

            var config = new PluginConfiguration
            {
                IncludeGenericChineseTracks = true,
                DetectExternalFileScript = true
            };

            var tradStream = new MediaStream
            {
                Index = 1,
                Type = MediaStreamType.Subtitle,
                Codec = "subrip",
                Language = "chi",
                IsExternal = true,
                Path = tradPath
            };

            var simpStream = new MediaStream
            {
                Index = 2,
                Type = MediaStreamType.Subtitle,
                Codec = "subrip",
                Language = "chi",
                IsExternal = true,
                Path = simpPath
            };

            Assert.Equal(ChineseTrackKind.Traditional, _detector.ClassifyTrack(tradStream, config));
            Assert.Equal(ChineseTrackKind.Simplified, _detector.ClassifyTrack(simpStream, config));
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public void GetVirtualMappings_IsIdempotentWhenVirtualTrackAlreadyInjected()
    {
        var config = new PluginConfiguration { Enabled = true };
        var streams = new List<MediaStream>
        {
            new() { Index = 0, Type = MediaStreamType.Video, Codec = "h264" },
            new() { Index = 1, Type = MediaStreamType.Subtitle, Codec = "subrip", Language = "zh-CN", Title = "简体" },
            new() { Index = 2, Type = MediaStreamType.Subtitle, Codec = "subrip", Language = "zh-Hant", Title = "简体 (繁體 OpenCC)", IsExternal = true }
        };

        var mappings = _detector.GetVirtualMappings(streams, config);

        Assert.Single(mappings);
        Assert.Equal(2, mappings[0].VirtualIndex);
        Assert.Equal(1, mappings[0].SourceStream.Index);
    }

    [Fact]
    public void GetVirtualMappings_TraditionalToSimplified_MatchesTraditionalAndSkipsSimplified()
    {
        var config = new PluginConfiguration
        {
            Enabled = true,
            Profile = OpenCcProfile.Tw2Sp,
            IncludeGenericChineseTracks = true
        };

        var streams = new List<MediaStream>
        {
            new() { Index = 0, Type = MediaStreamType.Video, Codec = "h264" },
            new() { Index = 1, Type = MediaStreamType.Subtitle, Codec = "subrip", Language = "zh-CN", Title = "简体中文" },
            new() { Index = 2, Type = MediaStreamType.Subtitle, Codec = "subrip", Language = "zh-TW", Title = "繁體中文" },
            new() { Index = 3, Type = MediaStreamType.Subtitle, Codec = "subrip", Language = "zh-HK", Title = "香港繁體" }
        };

        var mappings = _detector.GetVirtualMappings(streams, config);

        Assert.Equal(2, mappings.Count);
        Assert.Equal(4, mappings[0].VirtualIndex);
        Assert.Equal(2, mappings[0].SourceStream.Index);
        Assert.Equal(5, mappings[1].VirtualIndex);
        Assert.Equal(3, mappings[1].SourceStream.Index);
    }

    [Fact]
    public void GetVirtualMappings_RegionalTraditional_SkipsAlreadyTargetRegion()
    {
        var config = new PluginConfiguration
        {
            Enabled = true,
            Profile = OpenCcProfile.T2Twp,
            IncludeGenericChineseTracks = false
        };

        var streams = new List<MediaStream>
        {
            new() { Index = 0, Type = MediaStreamType.Video, Codec = "hevc" },
            new() { Index = 1, Type = MediaStreamType.Subtitle, Codec = "subrip", Language = "zh-TW", Title = "台灣繁體" },
            new() { Index = 2, Type = MediaStreamType.Subtitle, Codec = "subrip", Language = "zh-HK", Title = "香港繁體" },
            new() { Index = 3, Type = MediaStreamType.Subtitle, Codec = "subrip", Language = "zh-CN", Title = "简体中文" }
        };

        var mappings = _detector.GetVirtualMappings(streams, config);

        var only = Assert.Single(mappings);
        Assert.Equal(4, only.VirtualIndex);
        Assert.Equal(2, only.SourceStream.Index);
    }

    [Fact]
    public void GetVirtualMappings_JapaneseToTraditional_MatchesJapaneseOnly()
    {
        var config = new PluginConfiguration
        {
            Enabled = true,
            Profile = OpenCcProfile.Jp2T
        };

        var streams = new List<MediaStream>
        {
            new() { Index = 0, Type = MediaStreamType.Video, Codec = "hevc" },
            new() { Index = 1, Type = MediaStreamType.Subtitle, Codec = "subrip", Language = "eng" },
            new() { Index = 2, Type = MediaStreamType.Subtitle, Codec = "ass", Language = "jpn", Title = "日本語" }
        };

        var mappings = _detector.GetVirtualMappings(streams, config);

        var only = Assert.Single(mappings);
        Assert.Equal(3, only.VirtualIndex);
        Assert.Equal(2, only.SourceStream.Index);
    }

    [Fact]
    public void GetVirtualMappings_IgnoresSiblingLlmVirtualStreamsAtHighIndices()
    {
        var config = new PluginConfiguration
        {
            Enabled = true,
            Profile = OpenCcProfile.S2T
        };

        var streams = new List<MediaStream>
        {
            new() { Index = 0, Type = MediaStreamType.Video, Codec = "hevc" },
            new() { Index = 1, Type = MediaStreamType.Subtitle, Codec = "subrip", Language = "zh-CN" },
            new() { Index = 2, Type = MediaStreamType.Subtitle, Codec = "subrip", Language = "zh-HK", Title = "External (LLM)", IsExternal = true },
            new() { Index = 10000, Type = MediaStreamType.Subtitle, Codec = "subrip", Language = "zh-HK", Title = "External Virtual Track", IsExternal = true }
        };

        var mappings = _detector.GetVirtualMappings(streams, config);

        var only = Assert.Single(mappings);
        Assert.Equal(2, only.VirtualIndex);
        Assert.Equal(1, only.SourceStream.Index);
    }
}
