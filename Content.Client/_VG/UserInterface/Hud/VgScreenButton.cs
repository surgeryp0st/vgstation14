using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Shared.Input;

namespace Content.Client._VG.UserInterface.Hud;

/// <summary>
///     One vg13 screen object: its 32 px icon (or a part of it, <see cref="Region"/>) stretched over the control, with
///     clicks reported in DM icon pixels (1-32 from the bottom left), as BYOND's Click(params) gives them.
/// </summary>
public sealed class VgScreenButton : Control
{
    private const int IconSize = 32;

    public event Action<Vector2i>? OnClicked;

    /// <summary>Textures drawn over each other, bottom first.</summary>
    public Texture?[] Layers = Array.Empty<Texture?>();

    /// <summary>The part of the icon drawn, in its pixels from the top left; null for all of it.</summary>
    public UIBox2? Region;

    private bool _shown = true;

    /// <summary>Hidden, it keeps its place but draws nothing and lets clicks through.</summary>
    public bool Shown
    {
        get => _shown;
        set
        {
            _shown = value;
            MouseFilter = value ? MouseFilterMode.Stop : MouseFilterMode.Ignore;
        }
    }

    public VgScreenButton()
    {
        MouseFilter = MouseFilterMode.Stop;
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);
        if (!_shown)
            return;
        foreach (var layer in Layers)
        {
            if (layer == null)
                continue;
            if (Region is { } region)
                handle.DrawTextureRectRegion(layer, PixelSizeBox, region);
            else
                handle.DrawTextureRect(layer, PixelSizeBox);
        }
    }

    protected override void KeyBindDown(GUIBoundKeyEventArgs args)
    {
        base.KeyBindDown(args);
        if (!_shown || args.Function != EngineKeyFunctions.UIClick)
            return;

        var region = Region ?? new UIBox2(0, 0, IconSize, IconSize);
        var x = region.Left + args.RelativePosition.X / Size.X * region.Width;
        var y = region.Top + args.RelativePosition.Y / Size.Y * region.Height;
        var pos = new Vector2i(
            Math.Clamp((int) MathF.Floor(x) + 1, 1, IconSize),
            Math.Clamp(IconSize - (int) MathF.Floor(y), 1, IconSize));
        OnClicked?.Invoke(pos);
        args.Handle();
    }
}
