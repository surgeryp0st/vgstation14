using System.Numerics;
using Content.Shared._VG.NanoUI;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;

namespace Content.Client._VG.NanoUI;

/// <summary>
/// A NanoUI window in vg13's look: the title bar with its status light and NT logo over the dark
/// background, and the template below it.
/// </summary>
public sealed class VgNanoWindow : BaseWindow
{
    private const float TitleHeight = 30;
    private const float ResizeMargin = 6;

    public readonly VgNanoView View = new() { Margin = new Thickness(10, 8, 10, 10) };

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

    private readonly VgNanoButton _close = new()
    {
        VerticalAlignment = VAlignment.Center,
        Margin = new Thickness(4, 0, 6, 0),
    };

    private readonly VgNanoBackground _background = new() { TitleHeight = TitleHeight };

    private bool _sized;

    public VgNanoWindow()
    {
        MinSize = new Vector2(200, 120);
        SetSize = new Vector2(480, 400);
        MouseFilter = MouseFilterMode.Stop; // BaseWindow leaves it at Ignore: no dragging, and clicks fell through
        RectClipContent = true; // the background art is wider than most windows

        _title.FontOverride = VgNanoStyle.Font(16);
        _title.FontColorOverride = VgNanoStyle.Title;
        _close.Label.Text = "X";
        _close.OnPressed += _ => Close();

        var fluff = new TextureRect
        {
            Texture = VgNanoStyle.Texture(VgNanoStyle.FluffTexture),
            MinSize = new Vector2(42, 24),
            Stretch = TextureRect.StretchMode.KeepCentered,
            VerticalAlignment = VAlignment.Center,
        };

        var titleBar = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            MinHeight = TitleHeight,
            Children = { _status, _title, fluff, _close },
        };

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
            // The mask covers the template's area without scrolling with it.
            // The edges stay the window's own, so it can be resized by them.
            Margin = new Thickness(ResizeMargin - 2, 0, ResizeMargin - 2, ResizeMargin - 2),
            Children = { titleBar, new Control { VerticalExpand = true, Children = { scroll, View.MaskLayer } } },
        });

        SetStatus(VgNanoStatus.Interactive);
    }

    public void SetStatus(VgNanoStatus status)
    {
        _status.Texture = VgNanoStyle.RsiState(VgNanoStyle.StatusRsi, status switch
        {
            VgNanoStatus.Interactive => "good",
            VgNanoStatus.Update => "average",
            _ => "bad",
        });
    }

    /// <summary>Shows a server update. The size is only taken from the first one, so resizing sticks.</summary>
    public void Apply(VgNanoUpdateMessage msg, VgNanoValue data)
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
        ApplyTheme();
    }

    private void ApplyTheme()
    {
        var theme = View.Theme;
        if (_background.Theme == theme)
            return;
        _background.Theme = theme;
        _title.FontColorOverride = theme.Title;
        // The close button keeps NanoUI's look on its own bar, and takes a page's where the bar is the page's.
        _close.Theme = theme.TitleBar != null ? VgNanoTheme.Default : theme;
    }

    /// <summary>Shows a template without a server, for previews.</summary>
    public void ShowPreview(string template, VgNanoValue data)
    {
        _title.Text = $"{template} (preview)";
        View.Preview = true;
        View.Template = template;
        View.Title = template;
        SetStatus(VgNanoStatus.Update);
        View.Update(data, VgNanoStatus.Update);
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

        if (mode == DragMode.None && relativeMousePos.Y < TitleHeight
            && !_close.SizeBox.Translated(_close.Position + _close.Parent!.Position).Contains(relativeMousePos))
        {
            mode = DragMode.Move;
        }

        return mode;
    }
}
