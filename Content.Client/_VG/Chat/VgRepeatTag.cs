using System.Diagnostics.CodeAnalysis;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.RichText;
using Robust.Shared.Utility;

namespace Content.Client._VG.Chat;

/// <summary>
///     <c>[vgrepeat=3/]</c>: goonchat's "repeated" badge on a stacked chat line, white "x3" on crimson. As in
///     Goobstation, the badge grows a step every six repeats (up to three steps) so a spammed line stands out.
/// </summary>
public sealed partial class VgRepeatTag : IMarkupTagHandler
{
    [Dependency] private IResourceCache _resourceCache = default!;

    private const string FontPath = "/Fonts/NotoSans/NotoSans-Bold.ttf";
    private static readonly Color Crimson = Color.FromHex("#dc143c");

    public string Name => "vgrepeat";

    public static int FontSize(long count)
    {
        // goonchat's badge is 0.7em of the 12 px body text; one size up every six repeats, three at most.
        return 9 + (int) Math.Min((count - 2) / 6, 3);
    }

    public bool TryCreateControl(MarkupNode node, [NotNullWhen(true)] out Control? control)
    {
        control = null;
        if (node.Value.LongValue is not { } count)
            return false;

        var label = new Label
        {
            Text = $"x{count}",
            FontOverride = new VectorFont(_resourceCache.GetResource<FontResource>(FontPath), FontSize(count)),
            FontColorOverride = Color.White,
            VerticalAlignment = Control.VAlignment.Center,
        };
        var badge = new PanelContainer
        {
            PanelOverride = new StyleBoxFlat
            {
                BackgroundColor = Crimson,
                ContentMarginLeftOverride = 3,
                ContentMarginRightOverride = 3,
            },
            MouseFilter = Control.MouseFilterMode.Ignore,
            Margin = new Thickness(4, 0, 0, 0),
        };
        badge.AddChild(label);
        control = badge;
        return true;
    }
}
