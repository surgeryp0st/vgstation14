using System.Diagnostics.CodeAnalysis;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.RichText;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client._VG.Chat;

/// <summary>
///     <c>[vgrepeat=3/]</c>: goonchat's "repeated" badge on a stacked chat line, white "x3" on crimson. Like goonchat's,
///     it bounces (0.7em up to 0.9em and back) each time the line repeats; like Goobstation's, it grows as the count
///     climbs, a size every three repeats, so a spammed line stands out.
/// </summary>
public sealed partial class VgRepeatTag : IMarkupTagHandler
{
    [Dependency] private IResourceCache _resourceCache = default!;

    public string Name => "vgrepeat";

    public bool TryCreateControl(MarkupNode node, [NotNullWhen(true)] out Control? control)
    {
        control = null;
        if (node.Value.LongValue is not { } count)
            return false;

        control = new VgRepeatBadge(_resourceCache, count);
        return true;
    }
}

public sealed class VgRepeatBadge : PanelContainer
{
    private const float BounceTime = 0.2f; // goonchat: 100 ms up, 100 ms down
    private const float BounceScale = 0.9f / 0.7f;
    private static readonly Color Crimson = Color.FromHex("#dc143c");
    private static readonly Dictionary<int, Font> FallbackFonts = new();

    private readonly IResourceCache _resourceCache;
    private readonly Label _label;
    private readonly int _size;
    private float _time;
    private int _shownSize;

    public VgRepeatBadge(IResourceCache resourceCache, long count)
    {
        _resourceCache = resourceCache;

        // The body text's size (goonchat's 0.7em read too small here), up a size every three repeats, three at most.
        _size = VgChatFonts.BodySize + (int) Math.Min((count - 2) / 3, 3);

        // The box is one chat line tall whatever the text inside does: the engine doesn't count a control's height
        // in its line's, so a taller badge would overlap the next line. The growing and bouncing text may spill out of
        // it a little, which is the point.
        SetHeight = VgChatFonts.LineHeight();
        RectClipContent = false;

        PanelOverride = new StyleBoxFlat
        {
            BackgroundColor = Crimson,
            ContentMarginLeftOverride = 4,
            ContentMarginRightOverride = 4,
        };
        MouseFilter = MouseFilterMode.Ignore;
        Margin = new Thickness(4, 0, 0, 0);

        _label = new Label
        {
            Text = $"x{count}",
            FontColorOverride = Color.White,
            VerticalAlignment = VAlignment.Center,
            HorizontalAlignment = HAlignment.Center,
        };
        AddChild(_label);
        SetFontSize(_size);
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        if (_time >= BounceTime)
            return;

        _time = Math.Min(_time + args.DeltaSeconds, BounceTime);
        var up = MathF.Sin(MathF.PI * _time / BounceTime);
        SetFontSize((int) MathF.Round(_size * (1 + (BounceScale - 1) * up)));
    }

    private void SetFontSize(int size)
    {
        if (size == _shownSize)
            return;

        _shownSize = size;
        _label.FontOverride = VgChatFonts.Get("body", false, false, size) ?? Fallback(size);
    }

    private Font Fallback(int size)
    {
        if (!FallbackFonts.TryGetValue(size, out var font))
        {
            font = new VectorFont(_resourceCache.GetResource<FontResource>(VgChatFonts.FallbackFont), size);
            FallbackFonts[size] = font;
        }

        return font;
    }
}
