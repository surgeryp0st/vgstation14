using System.Globalization;
using Robust.Shared.Configuration;
using Robust.Shared.Utility;

namespace Content.Client._VG.Chat;

/// <summary>
///     Makes room for big text (vg13's h1, big, font size=5) in a chat line.
/// </summary>
/// <remarks>
///     The engine's rich text lays each line out at the height of whatever font its line break happens in, and starts
///     the first line at the normal font's height, so big text overlaps the lines above it. This puts each line break
///     that comes before a line with bigger text inside a span of that line's size, which makes the break as tall as
///     the line, and gives a first line with big text a small spacer line above it for the extra height.
/// </remarks>
public static class VgChatLayout
{
    // How much of a font's line height is above the baseline (Noto Sans: 1.069 of 1.362 em).
    private const float AscentShare = 0.785f;
    private const float Threshold = 1.05f;

    public static FormattedMessage Fix(FormattedMessage message, IConfigurationManager cfg)
    {
        var classes = VgChatStyles.Classes(cfg);

        // First pass: the biggest text scale on each line.
        var lineScale = new List<float> { 1f };
        var scales = new Stack<float>();
        var any = false;
        foreach (var node in message)
        {
            var scale = scales.TryPeek(out var s) ? s : 1f;
            if (node.Name != null)
            {
                Track(node, scales, scale, classes);
                continue;
            }

            var parts = (node.Value.StringValue ?? "").Split('\n');
            for (var i = 0; i < parts.Length; i++)
            {
                if (i > 0)
                    lineScale.Add(1f);

                if (parts[i].Length > 0 && scale > lineScale[^1])
                {
                    lineScale[^1] = scale;
                    any |= scale > Threshold;
                }
            }
        }

        if (!any)
            return message;

        // Second pass: copy, moving line breaks into spans as big as the line after them.
        var result = new FormattedMessage(message.Count + 8);
        if (lineScale[0] > Threshold)
            AddBreak(result, (lineScale[0] - 1f) * AscentShare);

        var line = 0;
        scales.Clear();
        foreach (var node in message)
        {
            var scale = scales.TryPeek(out var s) ? s : 1f;
            if (node.Name != null)
            {
                Track(node, scales, scale, classes);
                if (node.Closing)
                    result.Pop();
                else
                    result.PushTag(node);
                continue;
            }

            var parts = (node.Value.StringValue ?? "").Split('\n');
            for (var i = 0; i < parts.Length; i++)
            {
                if (i > 0)
                {
                    line++;
                    var next = line < lineScale.Count ? lineScale[line] : 1f;
                    if (next > scale * Threshold)
                        AddBreak(result, next / scale);
                    else
                        result.AddText("\n");
                }

                if (parts[i].Length > 0)
                    result.AddText(parts[i]);
            }
        }

        return result;
    }

    /// <summary>
    ///     SS14's own [bold], [italic] and [bolditalic] as vgspans, so they're drawn in the chat's font (goonchat's
    ///     Verdana) rather than the default font.
    /// </summary>
    public static FormattedMessage Restyle(FormattedMessage message)
    {
        var any = false;
        foreach (var node in message)
        {
            if (node.Name is "bold" or "italic" or "bolditalic")
            {
                any = true;
                break;
            }
        }

        if (!any)
            return message;

        var result = new FormattedMessage(message.Count);
        foreach (var node in message)
        {
            if (node.Name == null)
            {
                result.AddText(node.Value.StringValue ?? "");
                continue;
            }

            if (node.Closing)
            {
                result.Pop();
                continue;
            }

            var style = node.Name switch
            {
                "bold" => "+b",
                "italic" => "+i",
                "bolditalic" => "+b +i",
                _ => null,
            };
            result.PushTag(style == null ? node : new MarkupNode("vgspan", new MarkupParameter(style), null));
        }

        return result;
    }

    private static void Track(MarkupNode node, Stack<float> scales, float scale, Dictionary<string, VgChatStyle> classes)
    {
        if (node.Name != "vgspan")
            return;

        if (node.Closing)
            scales.TryPop(out _);
        else
            scales.Push(scale * VgSpanTag.Parse(node.Value.StringValue ?? "", classes).Scale);
    }

    private static void AddBreak(FormattedMessage message, float scale)
    {
        message.PushTag(new MarkupNode("vgspan", new MarkupParameter("x" + scale.ToString(CultureInfo.InvariantCulture)), null));
        message.AddText("\n");
        message.Pop();
    }
}
