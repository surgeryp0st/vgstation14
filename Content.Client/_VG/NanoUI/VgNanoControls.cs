using System.Numerics;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._VG.NanoUI;

/// <summary>vg13's window background: dark grey with uiBackground.png along the top.</summary>
public sealed class VgNanoBackground : Control
{
    private readonly Texture? _texture = VgNanoStyle.Texture(VgNanoStyle.BackgroundTexture);

    /// <summary>The window's theme and the height of its title bar.</summary>
    public VgNanoTheme Theme = VgNanoTheme.Default;
    public float TitleHeight;

    public VgNanoBackground()
    {
        MouseFilter = MouseFilterMode.Ignore;
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        handle.DrawRect(PixelSizeBox, Theme.Background);
        if (Theme.TitleBar is { } bar)
            handle.DrawRect(new UIBox2(0, 0, PixelSize.X, TitleHeight * UIScale), bar);
        if (_texture == null || !Theme.BackgroundArt)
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
public sealed class VgNanoButton : ContainerButton
{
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

    /// <summary>A square of colour (<c>swatch="#hex"</c>, framed in <c>border</c>): a paint colour to pick.</summary>
    public readonly PanelContainer Swatch = new() { Visible = false, MinSize = new Vector2(16, 16), VerticalAlignment = VAlignment.Center };
    public readonly Label Label = new() { VAlign = Label.VAlignMode.Center };

    /// <summary>The tag this button was drawn from (its action and arguments).</summary>
    public Content.Shared._VG.NanoUI.Templates.NanoNode? Node;

    public bool Selected;
    public bool Pending;
    public Color? Color;

    private VgNanoTheme _theme = VgNanoStyle.Current;

    /// <summary>The look it is drawn in: that of the window it was made for.</summary>
    public VgNanoTheme Theme
    {
        get => _theme;
        set
        {
            _theme = value;
            Label.FontOverride = VgNanoStyle.Font(theme: value);
            Label.FontColorOverride = value.FlatLinks ? value.Link : value.Text;
        }
    }

    public VgNanoButton()
    {
        StyleBoxOverride = _box;
        MinHeight = 20;
        Margin = new Thickness(0, 0, 2, 2);
        Icon.MinSize = new Vector2(18, 18);
        Icon.Margin = new Thickness(-2, 0, 2, 0);
        Theme = _theme;
        Content.AddChild(Swatch);
        Content.AddChild(Icon);
        Content.AddChild(Label);
        AddChild(Content);
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        var danger = Color == VgNanoStyle.Danger;
        if (_theme.FlatLinks && !danger)
        {
            // A browser's link: its text underlined; what is chosen or under the mouse gets a lighter patch.
            var hover = Pending || DrawMode is DrawModeEnum.Hover or DrawModeEnum.Pressed;
            _box.BackgroundColor = Selected ? _theme.Selected : hover && !Disabled ? _theme.LinkHover : Robust.Shared.Maths.Color.Transparent;
            _box.BorderColor = Robust.Shared.Maths.Color.Transparent;
            var text = Disabled && !Selected ? _theme.Disabled : Color ?? _theme.Link;
            Label.FontColorOverride = text;
            base.Draw(handle);
            if (Disabled && !Selected)
                return;
            var from = Label.GlobalPixelPosition - GlobalPixelPosition;
            var y = MathF.Round(from.Y + Label.PixelSize.Y - 2 * UIScale);
            handle.DrawRect(new UIBox2(from.X, y, from.X + Label.PixelSize.X, y + MathF.Max(1, MathF.Round(UIScale))), text);
            return;
        }

        Color bg;
        var border = _theme.LinkBorder;
        if (Disabled && !Selected)
        {
            bg = _theme.Disabled;
            border = _theme.DisabledBorder;
        }
        else if (Selected)
        {
            bg = _theme.Selected;
        }
        else if (Pending || DrawMode is DrawModeEnum.Hover or DrawModeEnum.Pressed)
        {
            bg = danger ? Color!.Value.WithAlpha(0.6f) : _theme.LinkHover;
        }
        else
        {
            bg = Color ?? _theme.Link;
            if (danger)
                border = VgNanoStyle.DangerBorder;
        }

        _box.BackgroundColor = bg;
        _box.BorderColor = border;
        base.Draw(handle);
    }
}

/// <summary>vg13's displayBar: a black box with a coloured fill and text over it.</summary>
public sealed class VgNanoBar : Control
{
    public float Fraction;
    public Color Fill = VgNanoStyle.Link;
    public readonly Label Label = new() { VAlign = Label.VAlignMode.Center, Margin = new Thickness(5, 0, 0, 0) };

    public VgNanoBar()
    {
        MinSize = new Vector2(236, 18);
        Margin = new Thickness(0, 0, 5, 2);
        Label.FontOverride = VgNanoStyle.Font();
        Label.FontColorOverride = VgNanoStyle.Text;
        AddChild(Label);
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        var box = PixelSizeBox;
        var border = MathF.Max(1, MathF.Round(UIScale));
        handle.DrawRect(box, VgNanoStyle.BarBorder);
        var inner = new UIBox2(box.Left + border, box.Top + border, box.Right - border, box.Bottom - border);
        handle.DrawRect(inner, Color.Black);
        var fill = new UIBox2(inner.Left, inner.Top, inner.Left + inner.Width * Math.Clamp(Fraction, 0, 1), inner.Bottom);
        if (fill.Width > 0)
            handle.DrawRect(fill, Fill);
    }
}

/// <summary>A horizontal line (vg13's hr).</summary>
public sealed class VgNanoDivider : Control
{
    private readonly Color _color = VgNanoStyle.Divider;

    public VgNanoDivider()
    {
        MinHeight = 1;
        Margin = new Thickness(0, 4);
        HorizontalExpand = true;
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        handle.DrawRect(PixelSizeBox, _color);
    }
}

/// <summary>
/// vg13's item: a label column and the content beside it. The label column is a fixed width in
/// pixels, or a fraction of the row.
/// </summary>
public sealed class VgNanoRow : Container
{
    /// <summary>Pixels if 1 or more, otherwise a fraction of the width.</summary>
    public float LabelWidth = 0.3f;

    public Control? LabelControl;
    public Control? ContentControl;

    public VgNanoRow()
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
public sealed class VgNanoWidth : Container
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

/// <summary>
/// The canvas tag: pictures at fixed places, as vg13's browser pages lay out their absolutely positioned images (the
/// PDA's games). <c>images</c> is a list of {src, x, y} in pixels from the top left, drawn in order; one with
/// <c>act</c> is a button that sends that action, with its <c>arg</c> if it has one. The pictures are the PNGs of
/// /Textures/_VG/pda_icons/&lt;dir&gt;/.
/// </summary>
public sealed class VgNanoCanvas : Control
{
    public readonly record struct Image(Texture Texture, Vector2 At, string? Act, string? Arg);

    public List<Image> Images = new();

    /// <summary>The img tag it stands for, if any.</summary>
    public Content.Shared._VG.NanoUI.Templates.NanoNode? Node;

    public event Action<string, string?>? OnAct;

    public VgNanoCanvas()
    {
        MouseFilter = MouseFilterMode.Stop;
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        foreach (var image in Images)
        {
            handle.DrawTextureRect(image.Texture, UIBox2.FromDimensions(image.At * UIScale, image.Texture.Size * UIScale));
        }
    }

    protected override void KeyBindDown(GUIBoundKeyEventArgs args)
    {
        base.KeyBindDown(args);
        if (args.Function != Robust.Shared.Input.EngineKeyFunctions.UIClick)
            return;

        // The topmost button under the pointer.
        for (var i = Images.Count - 1; i >= 0; i--)
        {
            var image = Images[i];
            if (image.Act == null || !UIBox2.FromDimensions(image.At, image.Texture.Size).Contains(args.RelativePosition))
                continue;
            OnAct?.Invoke(image.Act, image.Arg);
            args.Handle();
            return;
        }
    }
}
