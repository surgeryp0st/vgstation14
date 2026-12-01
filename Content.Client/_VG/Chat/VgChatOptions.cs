using System.IO;
using System.Numerics;
using Content.Client.Resources;
using Content.Client.UserInterface.Systems.Chat;
using Content.Client.UserInterface.Systems.Chat.Controls;
using Content.Client.UserInterface.Systems.Chat.Widgets;
using Content.Shared._VG.CCVar;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Configuration;
using Robust.Shared.Network;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client._VG.Chat;

/// <summary>
///     goonchat's options menu, on the chat's input bar: text size, theme, combining repeats, showing popups,
///     clearing the chat and saving the log. Beside it, goonchat's ping readout.
/// </summary>
public sealed class VgChatOptionsButton : ChatPopupButton<VgChatOptionsPopup>
{
    public VgChatOptionsButton(ChatBox box, OutputPanel log)
    {
        var texture = IoCManager.Resolve<IResourceCache>().GetTexture("/Textures/Interface/Nano/gear.svg.192dpi.png");
        AddChild(new TextureRect
        {
            Texture = texture,
            TextureScale = new Vector2(0.4f, 0.4f),
            HorizontalAlignment = HAlignment.Center,
            VerticalAlignment = VAlignment.Center,
        });
        StyleClasses.Add(ChatInputBox.StyleClassChatFilterOptionButton);
        ToolTip = Loc.GetString("vg-chat-options");
        Popup.Bind(box, log);
    }

    protected override UIBox2 GetPopupPosition()
    {
        // Above the button, right-aligned with it: the input bar is at the bottom of the screen.
        Popup.Measure(Vector2Helpers.Infinity);
        var size = Popup.DesiredSize;
        return UIBox2.FromDimensions(GlobalPosition + new Vector2(Width - size.X, -size.Y), size);
    }
}

public sealed class VgChatOptionsPopup : Popup
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IFileDialogManager _files = default!;

    private ChatBox? _box;
    private OutputPanel? _log;
    private readonly Label _size;
    private readonly Button _theme;

    public VgChatOptionsPopup()
    {
        IoCManager.InjectDependencies(this);

        _size = new Label { MinWidth = 44, Align = Label.AlignMode.Center };
        var smaller = new Button { Text = "-", MinWidth = 26 };
        var bigger = new Button { Text = "+", MinWidth = 26 };
        smaller.OnPressed += _ => ChangeSize(-1);
        bigger.OnPressed += _ => ChangeSize(1);

        _theme = new Button { HorizontalExpand = true };
        _theme.OnPressed += _ =>
            _cfg.SetCVar(VgCCVars.ChatTheme, VgChatStyles.IsLight(_cfg) ? "dark" : "light");

        var combine = new CheckBox { Text = Loc.GetString("vg-chat-options-combine"), Pressed = _cfg.GetCVar(VgCCVars.ChatCombine) };
        combine.OnToggled += args => _cfg.SetCVar(VgCCVars.ChatCombine, args.Pressed);
        var popups = new CheckBox { Text = Loc.GetString("vg-ui-options-show-popups"), Pressed = _cfg.GetCVar(VgCCVars.ShowPopups) };
        popups.OnToggled += args => _cfg.SetCVar(VgCCVars.ShowPopups, args.Pressed);

        var clear = new Button { Text = Loc.GetString("vg-chat-options-clear"), HorizontalExpand = true };
        clear.OnPressed += _ => _log?.Clear();
        var save = new Button { Text = Loc.GetString("vg-chat-options-save"), HorizontalExpand = true };
        save.OnPressed += _ => SaveLog();

        AddChild(new PanelContainer
        {
            PanelOverride = new StyleBoxFlat
            {
                BackgroundColor = Color.FromHex("#1A1A1A"),
                BorderColor = Color.FromHex("#333333"),
                BorderThickness = new Thickness(1),
            },
            Children =
            {
                new BoxContainer
                {
                    Orientation = BoxContainer.LayoutOrientation.Vertical,
                    Margin = new Thickness(6),
                    SeparationOverride = 4,
                    MinWidth = 200,
                    Children =
                    {
                        new BoxContainer
                        {
                            Orientation = BoxContainer.LayoutOrientation.Horizontal,
                            Children =
                            {
                                new Label { Text = Loc.GetString("vg-ui-options-chat-font-size"), HorizontalExpand = true },
                                smaller, _size, bigger,
                            },
                        },
                        _theme,
                        combine,
                        popups,
                        new BoxContainer
                        {
                            Orientation = BoxContainer.LayoutOrientation.Horizontal,
                            SeparationOverride = 4,
                            Children = { clear, save },
                        },
                    },
                },
            },
        });

        _cfg.OnValueChanged(VgCCVars.ChatFontSize, _ => Refresh());
        _cfg.OnValueChanged(VgCCVars.ChatTheme, _ => Refresh());
        Refresh();
    }

    public void Bind(ChatBox box, OutputPanel log)
    {
        _box = box;
        _log = log;
    }

    private void Refresh()
    {
        _size.Text = $"{VgChatFonts.PixelSize(_cfg)}px";
        _theme.Text = Loc.GetString(VgChatStyles.IsLight(_cfg) ? "vg-chat-options-theme-dark" : "vg-chat-options-theme-light");
    }

    private void ChangeSize(int by)
    {
        _cfg.SetCVar(VgCCVars.ChatFontSize,
            Math.Clamp(VgChatFonts.PixelSize(_cfg) + by, VgChatSheetlet.MinSize, VgChatSheetlet.MaxSize));
    }

    /// <summary>
    ///     goonchat's "Save chat log": everything in the chat, as text.
    /// </summary>
    private async void SaveLog()
    {
        var file = await _files.SaveFile(new FileDialogFilters(new FileDialogFilters.Group("txt")));
        if (file == null)
            return;

        await using var writer = new StreamWriter(file.Value.fileStream);
        foreach (var (_, msg) in UserInterfaceManager.GetUIController<ChatUIController>().History)
        {
            await writer.WriteLineAsync(FormattedMessage.RemoveMarkupPermissive(msg.WrappedMessage));
        }
    }
}

/// <summary>
///     goonchat's ping readout: the round trip to the server, updated every second.
/// </summary>
public sealed class VgPingLabel : Label
{
    [Dependency] private IClientNetManager _net = default!;

    private float _sinceUpdate = 1f;

    public VgPingLabel()
    {
        IoCManager.InjectDependencies(this);
        VerticalAlignment = VAlignment.Center;
        FontColorOverride = Color.FromHex("#8a8a8a");
        MinWidth = 44;
        Align = AlignMode.Right;
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        _sinceUpdate += args.DeltaSeconds;
        if (_sinceUpdate < 1f)
            return;

        _sinceUpdate = 0;
        Text = _net.ServerChannel is { } channel ? Loc.GetString("vg-chat-ping", ("ms", channel.Ping)) : "";
    }
}
