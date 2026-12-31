using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Jellyfin.Plugin.OpenCC.Services;

/// <summary>
/// Format-aware subtitle text converter that applies a character/phrase conversion delegate
/// only to human-readable dialogue while preserving timing lines, headers, and styling tags.
/// </summary>
public static partial class SubtitleFormatConverter
{
    private static readonly Regex SrtTimestampRegex = CreateSrtTimestampRegex();
    private static readonly Regex VttTimestampRegex = CreateVttTimestampRegex();
    private static readonly Regex InlineTagSplitRegex = CreateInlineTagSplitRegex();
    private static readonly Regex AssOverrideSplitRegex = CreateAssOverrideSplitRegex();
    private static readonly Regex AssDrawingTagRegex = CreateAssDrawingTagRegex();
    private static readonly Regex XmlSplitRegex = CreateXmlSplitRegex();
    private static readonly Regex PureDigitsRegex = CreatePureDigitsRegex();

    /// <summary>
    /// Converts subtitle content in the specified format while preserving structure and formatting tags.
    /// </summary>
    /// <param name="content">The raw subtitle text.</param>
    /// <param name="format">Subtitle format or extension (e.g. srt, vtt, ass, ssa, json, ttml).</param>
    /// <param name="convertSegment">Delegate that converts a plain text dialogue segment.</param>
    /// <returns>The converted subtitle content.</returns>
    public static string Convert(string content, string? format, Func<string, string> convertSegment)
    {
        ArgumentNullException.ThrowIfNull(convertSegment);

        if (string.IsNullOrEmpty(content))
        {
            return content;
        }

        var normalized = (format ?? string.Empty).Trim().TrimStart('.').ToLowerInvariant();
        return normalized switch
        {
            "srt" or "subrip" => ConvertSrt(content, convertSegment),
            "vtt" or "webvtt" => ConvertVtt(content, convertSegment),
            "ass" or "ssa" => ConvertAss(content, convertSegment),
            "json" or "js" => ConvertJellyfinJson(content, convertSegment),
            "ttml" or "xml" or "dfxp" => ConvertTtml(content, convertSegment),
            _ => ConvertInlineTaggedText(content, convertSegment)
        };
    }

    /// <summary>
    /// Converts SubRip (.srt) subtitles while preserving sequence indices, timestamps, and inline HTML/ASS tags.
    /// </summary>
    public static string ConvertSrt(string content, Func<string, string> convertSegment)
    {
        var (lines, newline) = SplitLines(content);
        var expectIndexOrTiming = true;

        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i];
            var trimmed = line.Trim();

            if (trimmed.Length == 0)
            {
                expectIndexOrTiming = true;
                continue;
            }

            if (SrtTimestampRegex.IsMatch(trimmed))
            {
                expectIndexOrTiming = false;
                continue;
            }

            if (expectIndexOrTiming && PureDigitsRegex.IsMatch(trimmed))
            {
                continue;
            }

            expectIndexOrTiming = false;
            lines[i] = ConvertInlineTaggedText(line, convertSegment);
        }

        return string.Join(newline, lines);
    }

    /// <summary>
    /// Converts WebVTT (.vtt) subtitles while preserving WEBVTT headers, STYLE/REGION/NOTE blocks,
    /// cue identifiers, timestamps, and inline WebVTT tags.
    /// </summary>
    public static string ConvertVtt(string content, Func<string, string> convertSegment)
    {
        var (lines, newline) = SplitLines(content);
        var inHeader = true;
        var inSkippedBlock = false;
        var inCueBody = false;

        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i];
            var trimmed = line.Trim();

            if (i == 0 && trimmed.StartsWith("WEBVTT", StringComparison.OrdinalIgnoreCase))
            {
                inHeader = true;
                continue;
            }

            if (trimmed.Length == 0)
            {
                inHeader = false;
                inSkippedBlock = false;
                inCueBody = false;
                continue;
            }

            if (inHeader || inSkippedBlock)
            {
                continue;
            }

            if (!inCueBody)
            {
                if (trimmed.StartsWith("NOTE", StringComparison.Ordinal)
                    || trimmed.StartsWith("STYLE", StringComparison.Ordinal)
                    || trimmed.StartsWith("REGION", StringComparison.Ordinal))
                {
                    inSkippedBlock = true;
                    continue;
                }

                if (VttTimestampRegex.IsMatch(trimmed))
                {
                    inCueBody = true;
                    continue;
                }

                // Look ahead: if the next line is a cue timestamp, this line is a cue identifier.
                if (i + 1 < lines.Length && VttTimestampRegex.IsMatch(lines[i + 1].Trim()))
                {
                    continue;
                }
            }

            if (inCueBody)
            {
                lines[i] = ConvertInlineTaggedText(line, convertSegment);
            }
        }

        return string.Join(newline, lines);
    }

    /// <summary>
    /// Converts ASS/SSA subtitles while preserving [Script Info], [V4+ Styles], non-Text columns,
    /// {override tags}, \N/\n/\h escapes, and vector drawing blocks (\p1..\p0).
    /// </summary>
    public static string ConvertAss(string content, Func<string, string> convertSegment)
    {
        var (lines, newline) = SplitLines(content);
        var inEventsSection = false;
        var textFieldIndex = 9; // Standard ASS/SSA Events Format has 10 fields; Text is index 9.

        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i];
            var trimmed = line.Trim();

            if (trimmed.StartsWith('[') && trimmed.EndsWith(']'))
            {
                inEventsSection = trimmed.Equals("[Events]", StringComparison.OrdinalIgnoreCase);
                continue;
            }

            if (!inEventsSection)
            {
                continue;
            }

            if (trimmed.StartsWith("Format:", StringComparison.OrdinalIgnoreCase))
            {
                var fields = trimmed["Format:".Length..].Split(',');
                for (var f = 0; f < fields.Length; f++)
                {
                    if (fields[f].Trim().Equals("Text", StringComparison.OrdinalIgnoreCase))
                    {
                        textFieldIndex = f;
                        break;
                    }
                }

                continue;
            }

            if (!trimmed.StartsWith("Dialogue:", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var colonIndex = line.IndexOf(':');
            if (colonIndex < 0)
            {
                continue;
            }

            var splitPos = FindNthCommaIndex(line, colonIndex + 1, textFieldIndex);
            if (splitPos < 0)
            {
                continue;
            }

            var prefix = line[..(splitPos + 1)];
            var dialogueText = line[(splitPos + 1)..];
            lines[i] = prefix + ConvertAssDialogueText(dialogueText, convertSegment);
        }

        return string.Join(newline, lines);
    }

    /// <summary>
    /// Converts Jellyfin JSON subtitle payloads (TrackEvents[].Text).
    /// </summary>
    public static string ConvertJellyfinJson(string content, Func<string, string> convertSegment)
    {
        try
        {
            var root = JsonNode.Parse(content);
            if (root is JsonObject obj && obj["TrackEvents"] is JsonArray events)
            {
                foreach (var entry in events)
                {
                    if (entry is JsonObject ev && ev["Text"] is JsonValue textVal && textVal.TryGetValue<string>(out var text))
                    {
                        ev["Text"] = ConvertAssDialogueText(text, segment => ConvertInlineTaggedText(segment, convertSegment));
                    }
                }

                return root.ToJsonString(new JsonSerializerOptions
                {
                    Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
                });
            }
        }
        catch (JsonException)
        {
            // Fall through to returning unmodified content if payload is not valid JSON.
        }

        return content;
    }

    /// <summary>
    /// Converts TTML/XML subtitles while leaving XML tags and &lt;head&gt; metadata untouched.
    /// </summary>
    public static string ConvertTtml(string content, Func<string, string> convertSegment)
    {
        var tokens = XmlSplitRegex.Split(content);
        var sb = new StringBuilder(content.Length);
        var insideHead = false;

        foreach (var token in tokens)
        {
            if (token.Length == 0)
            {
                continue;
            }

            if (token[0] == '<')
            {
                if (token.StartsWith("<head", StringComparison.OrdinalIgnoreCase))
                {
                    insideHead = !token.EndsWith("/>", StringComparison.Ordinal);
                }
                else if (token.StartsWith("</head", StringComparison.OrdinalIgnoreCase))
                {
                    insideHead = false;
                }

                sb.Append(token);
            }
            else if (insideHead || string.IsNullOrWhiteSpace(token))
            {
                sb.Append(token);
            }
            else
            {
                sb.Append(convertSegment(token));
            }
        }

        return sb.ToString();
    }

    /// <summary>
    /// Converts text containing inline HTML (&lt;i&gt;, &lt;font&gt;) or ASS override ({...}) tags.
    /// </summary>
    public static string ConvertInlineTaggedText(string text, Func<string, string> convertSegment)
    {
        if (string.IsNullOrEmpty(text))
        {
            return text;
        }

        var parts = InlineTagSplitRegex.Split(text);
        if (parts.Length == 1)
        {
            return convertSegment(text);
        }

        var sb = new StringBuilder(text.Length);
        foreach (var part in parts)
        {
            if (part.Length == 0)
            {
                continue;
            }

            if ((part[0] == '<' && part[^1] == '>') || (part[0] == '{' && part[^1] == '}'))
            {
                sb.Append(part);
            }
            else
            {
                sb.Append(convertSegment(part));
            }
        }

        return sb.ToString();
    }

    /// <summary>
    /// Converts ASS dialogue text, preserving {override tags}, \N/\n/\h line breaks, and \p vector drawings.
    /// </summary>
    public static string ConvertAssDialogueText(string text, Func<string, string> convertSegment)
    {
        if (string.IsNullOrEmpty(text))
        {
            return text;
        }

        var tokens = AssOverrideSplitRegex.Split(text);
        var sb = new StringBuilder(text.Length);
        var drawingMode = false;

        foreach (var token in tokens)
        {
            if (token.Length == 0)
            {
                continue;
            }

            if (token[0] == '{' && token[^1] == '}')
            {
                var matches = AssDrawingTagRegex.Matches(token);
                if (matches.Count > 0)
                {
                    var lastScale = matches[^1].Groups[1].Value;
                    drawingMode = lastScale != "0";
                }

                sb.Append(token);
            }
            else if (token is "\\N" or "\\n" or "\\h")
            {
                sb.Append(token);
            }
            else if (drawingMode)
            {
                sb.Append(token);
            }
            else
            {
                sb.Append(convertSegment(token));
            }
        }

        return sb.ToString();
    }

    private static (string[] Lines, string Newline) SplitLines(string content)
    {
        var newline = content.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        var normalized = content.Replace("\r\n", "\n", StringComparison.Ordinal);
        return (normalized.Split('\n'), newline);
    }

    private static int FindNthCommaIndex(string text, int startIndex, int commaCount)
    {
        var found = 0;
        for (var i = startIndex; i < text.Length; i++)
        {
            if (text[i] == ',')
            {
                found++;
                if (found == commaCount)
                {
                    return i;
                }
            }
        }

        return -1;
    }

    [GeneratedRegex(@"^\d{1,2}:\d{2}:\d{2}[,\.]\d{3}\s*-->\s*\d{1,2}:\d{2}:\d{2}[,\.]\d{3}", RegexOptions.CultureInvariant)]
    private static partial Regex CreateSrtTimestampRegex();

    [GeneratedRegex(@"^(?:\d{1,2}:)?\d{2}:\d{2}\.\d{3}\s*-->\s*(?:\d{1,2}:)?\d{2}:\d{2}\.\d{3}", RegexOptions.CultureInvariant)]
    private static partial Regex CreateVttTimestampRegex();

    [GeneratedRegex(@"(<[^>]+>|\{[^}]*\})", RegexOptions.CultureInvariant)]
    private static partial Regex CreateInlineTagSplitRegex();

    [GeneratedRegex(@"(\{[^}]*\}|\\N|\\n|\\h)", RegexOptions.CultureInvariant)]
    private static partial Regex CreateAssOverrideSplitRegex();

    [GeneratedRegex(@"\\p(\d+)", RegexOptions.CultureInvariant)]
    private static partial Regex CreateAssDrawingTagRegex();

    [GeneratedRegex(@"(<[^>]+>)", RegexOptions.CultureInvariant)]
    private static partial Regex CreateXmlSplitRegex();

    [GeneratedRegex(@"^\d+$", RegexOptions.CultureInvariant)]
    private static partial Regex CreatePureDigitsRegex();
}
