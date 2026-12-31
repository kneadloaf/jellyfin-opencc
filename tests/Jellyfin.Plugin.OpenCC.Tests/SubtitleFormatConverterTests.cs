using Jellyfin.Plugin.OpenCC.Configuration;
using Jellyfin.Plugin.OpenCC.Services;
using Xunit;

namespace Jellyfin.Plugin.OpenCC.Tests;

public class SubtitleFormatConverterTests
{
    private readonly OpenCcConversionService _service = new();

    [Fact]
    public void ConvertSrt_PreservesTimestampsSequenceNumbersAndInlineTags()
    {
        const string srt = """
            1
            00:00:01,000 --> 00:00:03,500
            <i>欢迎来到香港</i>

            2
            00:00:04,000 --> 00:00:06,200
            {\an8}<font color="#FFFFFF">这里有很多电脑和软件</font>
            """;

        var converted = _service.ConvertSubtitle(srt, "srt", OpenCcProfile.S2Hk);

        Assert.Contains("1\n00:00:01,000 --> 00:00:03,500", converted);
        Assert.Contains("<i>歡迎來到香港</i>", converted);
        Assert.Contains("{\\an8}<font color=\"#FFFFFF\">這", converted);
        Assert.Contains("有很多電腦和軟件</font>", converted);
    }

    [Fact]
    public void ConvertVtt_PreservesHeaderStyleNoteCueIdAndTimestamps()
    {
        const string vtt = """
            WEBVTT
            Kind: captions
            Language: zh-CN

            STYLE
            ::cue { color: white; }

            NOTE 简体备注不应改变

            cue-1
            00:00:01.000 --> 00:00:03.000 align:center
            <v 旁白>简体中文测试字幕
            """;

        var converted = _service.ConvertSubtitle(vtt, "vtt", OpenCcProfile.S2Hk);

        Assert.StartsWith("WEBVTT\nKind: captions\nLanguage: zh-CN", converted);
        Assert.Contains("NOTE 简体备注不应改变", converted);
        Assert.Contains("00:00:01.000 --> 00:00:03.000 align:center", converted);
        Assert.Contains("<v 旁白>簡體中文測試字幕", converted);
    }

    [Fact]
    public void ConvertAss_PreservesHeadersOverrideTagsLineBreaksAndVectorDrawings()
    {
        const string ass = """
            [Script Info]
            Title: 简体标题保持原样
            ScriptType: v4.00+

            [V4+ Styles]
            Format: Name, Fontname, Fontsize
            Style: Default,黑体,20

            [Events]
            Format: Layer, Start, End, Style, Name, MarginL, MarginR, MarginV, Effect, Text
            Dialogue: 0,0:00:01.00,0:00:04.00,Default,,0,0,0,,{\pos(640,600)\fn黑体}简体字幕\N第二行简体{\p1}m 0 0 l 100 0{\p0}转换完成
            """;

        var converted = _service.ConvertSubtitle(ass, "ass", OpenCcProfile.S2Hk);

        Assert.Contains("Title: 简体标题保持原样", converted);
        Assert.Contains("Style: Default,黑体,20", converted);
        Assert.Contains(@"{\pos(640,600)\fn黑体}簡體字幕\N第二行簡體{\p1}m 0 0 l 100 0{\p0}轉換完成", converted);
    }

    [Fact]
    public void ConvertJellyfinJson_ConvertsTrackEventsTextOnly()
    {
        const string json = """{"TrackEvents":[{"Id":"1","Text":"{\\an8}简体中文字幕","StartPositionTicks":1000,"EndPositionTicks":2000}]}""";

        var converted = _service.ConvertSubtitle(json, "json", OpenCcProfile.S2Hk);
        var parsed = System.Text.Json.Nodes.JsonNode.Parse(converted);
        Assert.Equal("{\\an8}簡體中文字幕", parsed?["TrackEvents"]?[0]?["Text"]?.GetValue<string>());
        Assert.Equal(1000, parsed?["TrackEvents"]?[0]?["StartPositionTicks"]?.GetValue<int>());
    }

    [Fact]
    public void ConvertTtml_ConvertsBodyTextAndPreservesHeadAndXmlTags()
    {
        const string ttml = """
            <tt xml:lang="zh-CN">
              <head><metadata>简体元数据</metadata></head>
              <body><div><p begin="00:00:01.000" end="00:00:03.000"><span>欢迎观看电影</span></p></div></body>
            </tt>
            """;

        var converted = _service.ConvertSubtitle(ttml, "ttml", OpenCcProfile.S2Hk);

        Assert.Contains("<metadata>简体元数据</metadata>", converted);
        Assert.Contains("<span>歡迎觀看電影</span>", converted);
    }

    [Theory]
    [InlineData(OpenCcProfile.S2T, "汉字转换", "漢字轉換")]
    [InlineData(OpenCcProfile.S2Hk, "里", "裡")]
    [InlineData(OpenCcProfile.S2Hkp, "隐私权", "私隱權")]
    [InlineData(OpenCcProfile.S2Twp, "软件", "軟體")]
    [InlineData(OpenCcProfile.T2S, "漢字轉換", "汉字转换")]
    [InlineData(OpenCcProfile.Tw2Sp, "軟體", "软件")]
    [InlineData(OpenCcProfile.Hk2Sp, "私隱權", "隐私权")]
    [InlineData(OpenCcProfile.T2Twp, "軟件", "軟體")]
    [InlineData(OpenCcProfile.T2Hkp, "隱私權", "私隱權")]
    [InlineData(OpenCcProfile.T2Jp, "舊字體", "旧字体")]
    [InlineData(OpenCcProfile.Jp2T, "旧字体", "舊字體")]
    public void ConvertText_AppliesExpectedRegionalProfile(OpenCcProfile profile, string input, string expected)
    {
        var actual = _service.ConvertText(input, profile);
        Assert.Equal(expected, actual);
    }

    [Fact]
    public void CatalogAndDefaults_AreNeutralAndComplete()
    {
        var defaults = new PluginConfiguration();
        Assert.Equal(OpenCcProfile.S2T, defaults.Profile);
        Assert.False(defaults.OnboardingCompleted);
        Assert.Equal("zh-Hant", defaults.ResolveTargetLanguage());
        Assert.Equal("Traditional (OpenCC)", defaults.ResolveVirtualTrackLabel());

        foreach (var profile in Enum.GetValues<OpenCcProfile>())
        {
            var desc = OpenCcProfileCatalog.Get(profile);
            Assert.Equal(profile, desc.Profile);
            Assert.False(string.IsNullOrWhiteSpace(desc.DefaultTargetLanguage));
            Assert.False(string.IsNullOrWhiteSpace(desc.DefaultTrackLabel));
            Assert.False(string.IsNullOrWhiteSpace(desc.SampleInput));
        }
    }

    [Fact]
    public void ConvertText_ConvertsPunctuationWhenEnabled()
    {
        var actual = _service.ConvertText("“汉字”转换", OpenCcProfile.S2Hk, convertPunctuation: true);
        Assert.Equal("「漢字」轉換", actual);
    }
}
