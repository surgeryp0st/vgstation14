using Content.Client.UserInterface.Systems.Chat.Widgets;
using Content.Shared._VG.CCVar;
using Content.Shared.Chat;
using Robust.Client.Graphics;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Configuration;

namespace Content.Client._VG.Chat;

/// <summary>
///     goonchat's look on SS14's chat box: the theme's background, and its text colour for lines SS14 would draw in
///     its default grey. Called from <c>// VG</c> hooks in <see cref="ChatBox"/>.
/// </summary>
public static class VgChatTheme
{
    private static readonly List<(WeakReference<ChatBox> Box, WeakReference<OutputPanel> Log)> Boxes = new();
    private static bool _subscribed;

    public static void Apply(ChatBox box, OutputPanel log)
    {
        var cfg = IoCManager.Resolve<IConfigurationManager>();
        SetBackground(box, cfg);
        SetSize(log, cfg);
        log.Margin = new Thickness(3); // goonchat: #messages {padding: 3px}

        // goonchat's options menu and ping readout, on the input bar beside the channel filter.
        if (box.ChatInput.FilterButton.Parent is { } bar)
        {
            bar.AddChild(new VgPingLabel());
            bar.AddChild(new VgChatOptionsButton(box, log));
        }

        Boxes.RemoveAll(b => !b.Box.TryGetTarget(out _));
        Boxes.Add((new WeakReference<ChatBox>(box), new WeakReference<OutputPanel>(log)));

        if (_subscribed)
            return;

        _subscribed = true;
        cfg.OnValueChanged(VgCCVars.ChatTheme, _ =>
        {
            foreach (var (weak, _) in Boxes)
            {
                if (!weak.TryGetTarget(out var target))
                    continue;

                SetBackground(target, cfg);
                target.Repopulate();
            }
        });
        cfg.OnValueChanged(VgCCVars.ChatFontSize, _ =>
        {
            foreach (var (weak, weakLog) in Boxes)
            {
                if (!weak.TryGetTarget(out var target) || !weakLog.TryGetTarget(out var targetLog))
                    continue;

                SetSize(targetLog, cfg);
                target.Repopulate();
            }
        });
    }

    private static void SetSize(OutputPanel log, IConfigurationManager cfg)
    {
        foreach (var size in VgChatSheetlet.Sizes())
        {
            log.RemoveStyleClass(VgChatSheetlet.StyleClass(size));
        }

        log.AddStyleClass(VgChatSheetlet.StyleClass(VgChatFonts.PixelSize(cfg)));
    }

    /// <summary>
    ///     The colour a chat line starts in: SS14's default grey becomes the theme's text colour.
    /// </summary>
    public static Color LineColor(ChatChannel channel, Color color)
    {
        // SS14's default grey, and its orange for server lines (vg13's to_chat() lines are plain text).
        if (color != channel.TextColor() || color != Color.LightGray && channel != ChatChannel.Server)
            return color;

        return VgChatStyles.Text(IoCManager.Resolve<IConfigurationManager>());
    }

    private static void SetBackground(ChatBox box, IConfigurationManager cfg)
    {
        box.ChatWindowPanel.PanelOverride = new StyleBoxFlat(VgChatStyles.Background(cfg));
    }
}
