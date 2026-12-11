using System.Numerics;
using Content.Shared._VG.VGUI;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;

namespace Content.Client._VG.VGUI;

/// <summary>
/// A VGUI window, its chrome in the template's theme: NanoUI's title bar with its status light and NT
/// logo over the dark background art, the /datum/browser page's grey title strip, or tgui's title bar
/// with its status eye. The template is drawn below it.
/// </summary>
public sealed class VgUiWindow : BaseWindow
{
    private const float ResizeMargin = 6;

    public readonly VgUiView View = new() { Margin = new Thickness(10, 8, 10, 10) };

    private readonly TextureRect _status = new()
    {
        MinSize = new Vector2(24, 24),
        Stretch = TextureRect.StretchMode.KeepCentered,
        Margin = new Thickness(12, 3, 0, 0),
        VerticalAlignment = VAlignment.Top,
    };

    private readonly Label _title = new()
    {
        HorizontalExpand = true,
        ClipText = true,
        Margin = new Thickness(8, 0, 0, 0),
        VAlign = Label.VAlignMode.Center,
    };

    /// <summary>tgui's status icon: a dot in the status colour.</summary>
    private readonly Label _statusDot = new()
    {
        Text = "\u25CF",
        Visible = false,
        VAlign = Label.VAlignMode.Center,
        Margin = new Thickness(10, 0, 0, 0),
    };

    private readonly VgUiButton _close = new()
    {
        VerticalAlignment = VAlignment.Center,
        Margin = new Thickness(4, 0, 6, 0),
    };

    private readonly TextureRect _fluff = new()
    {
        Texture = VgUiStyle.Texture(VgUiStyle.FluffTexture),
        MinSize = new Vector2(42, 24),
        Stretch = TextureRect.StretchMode.KeepCentered,
        VerticalAlignment = VAlignment.Center,
    };

    private readonly StyleBoxFlat _titleBox = new();
    private readonly PanelContainer _titleBar = new();
    private readonly VgUiBackground _background = new();
    private VgUiPalette _palette = VgUiPalette.Nano;
    private VgUiStatus _statusValue = VgUiStatus.Interactive;

    private bool _sized;

    public VgUiWindow()
    {
        MinSize = new Vector2(200, 120);
        SetSize = new Vector2(480, 400);
        MouseFilter = MouseFilterMode.Stop; // BaseWindow leaves it at Ignore: no dragging, and clicks fell through
        RectClipContent = true; // the background art is wider than most windows

        _close.Label.Text = "X";
        _close.OnPressed += _ => Close();

        _titleBar.PanelOverride = _titleBox;
        _titleBar.AddChild(new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            Children = { _status, _statusDot, _title, _fluff, _close },
        });

        var scroll = new ScrollContainer
        {
            HScrollEnabled = false,
            VerticalExpand = true,
            Children = { View },
        };

        AddChild(_background);
        AddChild(new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            Children = { _titleBar, scroll },
        });

        View.ThemeChanged += ApplyTheme;
        View.CloseRequested += Close;
        ApplyTheme(VgUiPalette.Nano);
    }

    private void ApplyTheme(VgUiPalette palette)
    {
        _palette = palette;
        _background.Palette = palette;
        _titleBar.MinHeight = palette.TitleHeight;
        _titleBox.BackgroundColor = palette.TitleBar;
        _titleBox.BorderColor = palette.TitleBarBorder;
        _titleBox.BorderThickness = new Thickness(0, 0, 0, palette.TitleBarBorder.A > 0 ? 2 : 0);
        _title.FontOverride = VgUiStyle.Font(palette.TitlePx, mono: palette.TitleMono);
        _title.FontColorOverride = palette.Title;

        var nano = palette.Theme == VgUiTheme.Nano;
        _status.Visible = nano;
        _fluff.Visible = nano;
        _statusDot.Visible = palette.Theme == VgUiTheme.Tgui;
        _statusDot.FontOverride = VgUiStyle.Font(18);
        // The browser page has no status light: it's a BYOND popup, closed by its own window.
        View.Margin = palette.Theme == VgUiTheme.Browser ? new Thickness(8) : new Thickness(10, 8, 10, 10);
        SetStatus(_statusValue);
    }

    public void SetStatus(VgUiStatus status)
    {
        _statusValue = status;
        _status.Texture = VgUiStyle.RsiState(VgUiStyle.StatusRsi, status switch
        {
            VgUiStatus.Interactive => "good",
            VgUiStatus.Update => "average",
            _ => "bad",
        });
        _statusDot.FontColorOverride = status switch
        {
            VgUiStatus.Interactive => _palette.Good,
            VgUiStatus.Update => _palette.Average,
            _ => _palette.Bad,
        };
    }

    /// <summary>Shows a server update. The size is only taken from the first one, so resizing sticks.</summary>
    public void Apply(VgUiUpdateMessage msg, VgUiValue data)
    {
        if (!_sized && msg.Width > 0 && msg.Height > 0)
        {
            SetSize = new Vector2(msg.Width, msg.Height);
            _sized = true;
        }

        _title.Text = msg.Title;
        View.Template = msg.Template;
        View.Title = msg.Title;
        View.User = msg.User;
        SetStatus(msg.Status);
        View.Update(data, msg.Status);
    }

    /// <summary>
    /// Shows a template with data the client already has, with no machine behind it: vg13's one-off browse() popups
    /// (a scanner's report, a sticker). Its inputs go to <paramref name="onAction"/>, if any.
    /// </summary>
    public void ShowLocal(string template, string title, VgUiValue data, Vector2 size,
        Action<string, Dictionary<string, string>>? onAction = null)
    {
        SetSize = size;
        _sized = true;
        _title.Text = title;
        View.Template = template;
        View.Title = title;
        if (onAction != null)
            View.OnAction += onAction;
        SetStatus(VgUiStatus.Interactive);
        View.Update(data, onAction != null ? VgUiStatus.Interactive : VgUiStatus.Update);
    }

    /// <summary>Shows a template without a server, for previews.</summary>
    public void ShowPreview(string template, VgUiValue data)
    {
        _title.Text = $"{template} (preview)";
        View.Preview = true;
        View.Template = template;
        View.Title = template;
        SetStatus(VgUiStatus.Update);
        View.Update(data, VgUiStatus.Update);
    }

    protected override DragMode GetDragModeFor(Vector2 relativeMousePos)
    {
        var mode = DragMode.None;
        if (Resizable)
        {
            if (relativeMousePos.Y < ResizeMargin)
                mode |= DragMode.Top;
            else if (relativeMousePos.Y > Size.Y - ResizeMargin)
                mode |= DragMode.Bottom;
            if (relativeMousePos.X < ResizeMargin)
                mode |= DragMode.Left;
            else if (relativeMousePos.X > Size.X - ResizeMargin)
                mode |= DragMode.Right;
        }

        if (mode == DragMode.None && relativeMousePos.Y < _palette.TitleHeight
            && !_close.SizeBox.Translated(_close.Position + _close.Parent!.Position).Contains(relativeMousePos))
        {
            mode = DragMode.Move;
        }

        return mode;
    }
}
