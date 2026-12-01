using Content.Client.UserInterface.Systems.Chat.Widgets;
using Content.Shared._VG.CCVar;
using Content.Shared.Chat;
using Robust.Client.Graphics;
using Robust.Shared.Configuration;

namespace Content.Client._VG.Chat;

/// <summary>
///     goonchat's look on SS14's chat box: the theme's background, and its text colour for lines SS14 would draw in
///     its default grey. Called from <c>// VG</c> hooks in <see cref="ChatBox"/>.
/// </summary>
public static class VgChatTheme
{
    private static readonly List<WeakReference<ChatBox>> Boxes = new();
    private static bool _subscribed;

    public static void Apply(ChatBox box, Robust.Client.UserInterface.Controls.OutputPanel log)
    {
        var cfg = IoCManager.Resolve<IConfigurationManager>();
        SetBackground(box, cfg);
        log.AddStyleClass(VgChatSheetlet.StyleClassChatLog);

        Boxes.RemoveAll(b => !b.TryGetTarget(out _));
        Boxes.Add(new WeakReference<ChatBox>(box));

        if (_subscribed)
            return;

        _subscribed = true;
        cfg.OnValueChanged(VgCCVars.ChatTheme, _ =>
        {
            foreach (var weak in Boxes)
            {
                if (!weak.TryGetTarget(out var target))
                    continue;

                SetBackground(target, cfg);
                target.Repopulate();
            }
        });
    }

    /// <summary>
    ///     The colour a chat line starts in: SS14's default grey becomes the theme's text colour.
    /// </summary>
    public static Color LineColor(ChatChannel channel, Color color)
    {
        if (color != channel.TextColor() || color != Color.LightGray)
            return color;

        return VgChatStyles.Text(IoCManager.Resolve<IConfigurationManager>());
    }

    private static void SetBackground(ChatBox box, IConfigurationManager cfg)
    {
        box.ChatWindowPanel.PanelOverride = new StyleBoxFlat(VgChatStyles.Background(cfg));
    }
}
