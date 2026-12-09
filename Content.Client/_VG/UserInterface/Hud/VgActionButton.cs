using System.Numerics;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Input;

namespace Content.Client._VG.UserInterface.Hud;

/// <summary>
///     A vg13 spell or action button (/obj/abstract/screen/spell, /obj/abstract/screen/movable/action_button): its
///     background, part of a "ready" background drawn from the bottom up as the spell recharges, and the action's own
///     icon (an entity's sprite) over them.
/// </summary>
public sealed class VgActionButton : Control
{
    public event Action? OnPressed;

    /// <summary>Drawn whole, under everything.</summary>
    public Texture? Background;

    /// <summary>Drawn over the background from the bottom, <see cref="Charge"/> of its height.</summary>
    public Texture? Charged;

    /// <summary>How much of <see cref="Charged"/> shows, 0 to 1.</summary>
    public float Charge;

    public readonly SpriteView Icon;

    /// <summary>Drawn over the icon (a spell master's open or closed overlay).</summary>
    public readonly TextureRect Overlay;

    public VgActionButton()
    {
        MouseFilter = MouseFilterMode.Stop;
        Icon = new SpriteView
        {
            Stretch = SpriteView.StretchMode.Fill,
            MouseFilter = MouseFilterMode.Ignore,
            HorizontalExpand = true,
            VerticalExpand = true,
        };
        AddChild(Icon);
        Overlay = new TextureRect
        {
            Stretch = TextureRect.StretchMode.Scale,
            MouseFilter = MouseFilterMode.Ignore,
        };
        AddChild(Overlay);
    }

    protected override Vector2 ArrangeOverride(Vector2 finalSize)
    {
        Icon.Arrange(UIBox2.FromDimensions(Vector2.Zero, finalSize));
        Overlay.Arrange(UIBox2.FromDimensions(Vector2.Zero, finalSize));
        return finalSize;
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);
        if (Background != null)
            handle.DrawTextureRect(Background, PixelSizeBox);

        if (Charged != null && Charge > 0)
        {
            var charge = Math.Clamp(Charge, 0, 1);
            var box = PixelSizeBox;
            var size = Charged.Size;
            // vg13 Crop(1, 1, width, height * charge): the bottom part of the icon.
            var rows = MathF.Round(size.Y * charge);
            var region = new UIBox2(0, size.Y - rows, size.X, size.Y);
            var target = new UIBox2(box.Left, box.Bottom - box.Height * rows / size.Y, box.Right, box.Bottom);
            handle.DrawTextureRectRegion(Charged, target, region);
        }
    }

    protected override void KeyBindDown(GUIBoundKeyEventArgs args)
    {
        base.KeyBindDown(args);
        if (args.Function != EngineKeyFunctions.UIClick)
            return;

        OnPressed?.Invoke();
        args.Handle();
    }
}
