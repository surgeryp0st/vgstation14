using System.Numerics;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._VG.VGUI;

/// <summary>The window background: the theme's colour, with Nano's uiBackground.png along the top.</summary>
public sealed class VgUiBackground : Control
{
    private readonly Texture? _texture = VgUiStyle.Texture(VgUiStyle.BackgroundTexture);

    public VgUiPalette Palette = VgUiPalette.Nano;

    public VgUiBackground()
    {
        MouseFilter = MouseFilterMode.Ignore;
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        handle.DrawRect(PixelSizeBox, Palette.Background);
        if (_texture == null || Palette.Theme != Content.Shared._VG.VGUI.VgUiTheme.Nano)
            return;

        // background: url(uiBackground.png) 50% 0 repeat-x
        var size = _texture.Size * UIScale;
        var x = PixelSize.X / 2f - size.X / 2f;
        while (x > 0)
        {
            x -= size.X;
        }
        for (; x < PixelSize.X; x += size.X)
        {
            handle.DrawTextureRect(_texture, UIBox2.FromDimensions(new Vector2(x, 0), size));
        }
    }
}

/// <summary>vg13's link: a flat blue button, green when selected, grey when disabled.</summary>
public sealed class VgUiButton : ContainerButton
{
    private VgUiPalette P => VgUiPalette.Of(this);

    private readonly StyleBoxFlat _box = new()
    {
        BorderThickness = new Thickness(1),
        ContentMarginLeftOverride = 4,
        ContentMarginRightOverride = 4,
        ContentMarginTopOverride = 0,
        ContentMarginBottomOverride = 1,
    };

    public readonly BoxContainer Content = new() { Orientation = BoxContainer.LayoutOrientation.Horizontal };
    public readonly TextureRect Icon = new() { Visible = false, Stretch = TextureRect.StretchMode.KeepCentered };
    public readonly Label Label = new() { VAlign = Label.VAlignMode.Center };

    /// <summary>The tag this button was drawn from (its action and arguments).</summary>
    public Content.Shared._VG.VGUI.Templates.VgUiNode? Node;

    public bool Selected;
    public bool Pending;
    public Color? Color;

    public VgUiButton()
    {
        StyleBoxOverride = _box;
        MinHeight = 20;
        Margin = new Thickness(0, 0, 2, 2);
        Icon.MinSize = new Vector2(18, 18);
        Icon.Margin = new Thickness(-2, 0, 2, 0);
        Label.FontOverride = VgUiStyle.Font();
        Content.AddChild(Icon);
        Content.AddChild(Label);
        AddChild(Content);
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        var p = P;
        Color bg;
        var border = p.LinkBorder;
        if (Disabled && !Selected)
        {
            bg = p.Disabled;
            border = p.DisabledBorder;
        }
        else if (Selected)
        {
            bg = p.Selected;
        }
        else if (Pending || DrawMode is DrawModeEnum.Hover or DrawModeEnum.Pressed)
        {
            bg = Color == p.Danger ? Color.Value.WithAlpha(0.6f) : p.LinkHover;
        }
        else
        {
            bg = Color ?? p.Link;
            if (Color == p.Danger)
                border = p.DangerBorder;
        }

        _box.BackgroundColor = bg;
        _box.BorderColor = border;
        // The browser page's hovered link is white with blue text.
        Label.FontColorOverride = bg == Robust.Shared.Maths.Color.White ? p.Link : p.Text;
        base.Draw(handle);
    }
}

/// <summary>vg13's displayBar: a black box with a coloured fill and text over it.</summary>
public sealed class VgUiBar : Control
{
    public float Fraction;
    public Color Fill = VgUiPalette.Nano.Link;
    public readonly Label Label = new() { VAlign = Label.VAlignMode.Center, Margin = new Thickness(5, 0, 0, 0) };

    public VgUiBar()
    {
        MinSize = new Vector2(236, 18);
        Margin = new Thickness(0, 0, 5, 2);
        Label.FontOverride = VgUiStyle.Font();
        Label.FontColorOverride = Color.White;
        AddChild(Label);
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        var box = PixelSizeBox;
        var border = MathF.Max(1, MathF.Round(UIScale));
        var p = VgUiPalette.Of(this);
        handle.DrawRect(box, p.BarBorder);
        var inner = new UIBox2(box.Left + border, box.Top + border, box.Right - border, box.Bottom - border);
        handle.DrawRect(inner, p.BarBackground);
        var fill = new UIBox2(inner.Left, inner.Top, inner.Left + inner.Width * Math.Clamp(Fraction, 0, 1), inner.Bottom);
        if (fill.Width > 0)
            handle.DrawRect(fill, Fill);
    }
}

/// <summary>A horizontal line (vg13's hr).</summary>
public sealed class VgUiDivider : Control
{
    public VgUiDivider()
    {
        MinHeight = 1;
        Margin = new Thickness(0, 4);
        HorizontalExpand = true;
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        // At a UI scale under 1 the 1px box rounds to no pixels at all: always draw at least one.
        var height = MathF.Max(1, MathF.Round(UIScale));
        handle.DrawRect(new UIBox2(0, 0, PixelSize.X, height), VgUiPalette.Of(this).Divider);
    }
}

/// <summary>
/// vg13's item: a label column and the content beside it. The label column is a fixed width in
/// pixels, or a fraction of the row.
/// </summary>
public sealed class VgUiRow : Container
{
    /// <summary>Pixels if 1 or more, otherwise a fraction of the width.</summary>
    public float LabelWidth = 0.3f;

    public Control? LabelControl;
    public Control? ContentControl;

    public VgUiRow()
    {
        HorizontalExpand = true;
        Margin = new Thickness(0, 4, 0, 0);
    }

    private float LabelPixels(float width)
    {
        if (LabelControl == null)
            return 0;
        return LabelWidth >= 1 ? MathF.Min(LabelWidth, width) : width * LabelWidth;
    }

    protected override Vector2 MeasureOverride(Vector2 availableSize)
    {
        var width = float.IsFinite(availableSize.X) ? availableSize.X : 480;
        var labelWidth = LabelPixels(width);
        var height = 0f;
        if (LabelControl != null)
        {
            LabelControl.Measure(new Vector2(labelWidth, availableSize.Y));
            height = LabelControl.DesiredSize.Y;
        }
        if (ContentControl != null)
        {
            ContentControl.Measure(new Vector2(MathF.Max(0, width - labelWidth), availableSize.Y));
            height = MathF.Max(height, ContentControl.DesiredSize.Y);
        }
        return new Vector2(float.IsFinite(availableSize.X) ? availableSize.X : width, height);
    }

    protected override Vector2 ArrangeOverride(Vector2 finalSize)
    {
        var labelWidth = LabelPixels(finalSize.X);
        LabelControl?.Arrange(UIBox2.FromDimensions(Vector2.Zero, new Vector2(labelWidth, finalSize.Y)));
        ContentControl?.Arrange(UIBox2.FromDimensions(new Vector2(labelWidth, 0),
            new Vector2(MathF.Max(0, finalSize.X - labelWidth), finalSize.Y)));
        return finalSize;
    }
}

/// <summary>Gives its child a width in pixels or a fraction of the space it's offered.</summary>
public sealed class VgUiWidth : Container
{
    public new float Width;

    protected override Vector2 MeasureOverride(Vector2 availableSize)
    {
        float? width = Width >= 1 ? Width : float.IsFinite(availableSize.X) ? availableSize.X * Width : null;
        var size = Vector2.Zero;
        foreach (var child in Children)
        {
            child.Measure(new Vector2(width ?? availableSize.X, availableSize.Y));
            size = Vector2.Max(size, child.DesiredSize);
        }
        return new Vector2(width ?? size.X, size.Y);
    }

    protected override Vector2 ArrangeOverride(Vector2 finalSize)
    {
        foreach (var child in Children)
        {
            child.Arrange(UIBox2.FromDimensions(Vector2.Zero, finalSize));
        }
        return finalSize;
    }
}
