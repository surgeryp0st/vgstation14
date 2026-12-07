// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Numerics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;

namespace Content.Client._VG.NanoUI;

/// <summary>
///     vg13's /datum/browser window: NanoUI's frame (the dark page, the title bar with its fluff and close link)
///     around controls made in code instead of a template.
/// </summary>
public sealed class VgBrowserWindow : BaseWindow
{
    private const float TitleHeight = 30;
    private const float ResizeMargin = 6;

    /// <summary>The page. It scrolls when it is taller than the window.</summary>
    public readonly BoxContainer Contents = new()
    {
        Orientation = BoxContainer.LayoutOrientation.Vertical,
        Margin = new Thickness(10, 8, 10, 10),
    };

    private readonly Label _title = new()
    {
        HorizontalExpand = true,
        ClipText = true,
        Align = Label.AlignMode.Center,
        VAlign = Label.VAlignMode.Center,
    };

    private readonly VgNanoButton _close = new()
    {
        VerticalAlignment = VAlignment.Center,
        Margin = new Thickness(4, 0, 6, 0),
    };

    public string Title
    {
        get => _title.Text ?? string.Empty;
        set => _title.Text = value;
    }

    public VgBrowserWindow()
    {
        MinSize = new Vector2(200, 120);
        SetSize = new Vector2(480, 400);
        MouseFilter = MouseFilterMode.Stop;
        RectClipContent = true;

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
            // The title is centred on the window, not on what the fluff and the close link leave.
            Children = { new Control { MinSize = new Vector2(70, 0) }, _title, fluff, _close },
        };

        var scroll = new ScrollContainer
        {
            HScrollEnabled = false,
            VerticalExpand = true,
            Children = { Contents },
        };

        AddChild(new VgNanoBackground { TitleHeight = TitleHeight });
        AddChild(new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            Margin = new Thickness(ResizeMargin - 2, 0, ResizeMargin - 2, ResizeMargin - 2),
            Children = { titleBar, scroll },
        });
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
