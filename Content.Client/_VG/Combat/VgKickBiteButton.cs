using Content.Shared._VG.Combat;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Shared.Input;

namespace Content.Client._VG.Combat;

/// <summary>
///     vg13's kick and bite buttons (hud/human.dm kick_icon, bite_icon): the bottom half of one 32 px square at 2x (the
///     icons only use that half), bite on the left and kick on the right, each lit while toggled on.
/// </summary>
public sealed class VgKickBiteButton : Control
{
    private const float Width = 64;
    private const float Height = 32;

    /// <summary>
    ///     The part of the 32 px icons with anything in it.
    /// </summary>
    private static readonly UIBox2 Region = new(0, 16, 32, 32);

    public event Action<VgAttackType>? OnPressed;

    private readonly Func<string, Texture> _texture;
    private VgAttackType _type;

    public VgKickBiteButton(Func<string, Texture> texture)
    {
        _texture = texture;
        MinSize = SetSize = new System.Numerics.Vector2(Width, Height);
        Margin = new Thickness(4, 0, 0, 0);
        MouseFilter = MouseFilterMode.Stop;
    }

    public void Update(VgAttackType type)
    {
        _type = type;
        ToolTip = Loc.GetString("vg-kick-bite-button");
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);
        handle.DrawTextureRectRegion(_texture(_type == VgAttackType.Bite ? "act_bite_on" : "act_bite"), PixelSizeBox, Region);
        handle.DrawTextureRectRegion(_texture(_type == VgAttackType.Kick ? "act_kick_on" : "act_kick"), PixelSizeBox, Region);
    }

    protected override void KeyBindDown(GUIBoundKeyEventArgs args)
    {
        base.KeyBindDown(args);
        if (args.Function != EngineKeyFunctions.UIClick)
            return;

        OnPressed?.Invoke(args.RelativePosition.X < Width / 2 ? VgAttackType.Bite : VgAttackType.Kick);
        args.Handle();
    }
}
