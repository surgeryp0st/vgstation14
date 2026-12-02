using Content.Shared._VG.Combat;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Shared.Input;

namespace Content.Client._VG.Combat;

/// <summary>
///     vg13's kick and bite buttons (hud/human.dm kick_icon, bite_icon): one 32 px square at 2x, bite on the left half
///     and kick on the right, each lit while toggled on.
/// </summary>
public sealed class VgKickBiteButton : Control
{
    private const float Size = 64;

    public event Action<VgAttackType>? OnPressed;

    private readonly Func<string, Texture> _texture;
    private VgAttackType _type;

    public VgKickBiteButton(Func<string, Texture> texture)
    {
        _texture = texture;
        MinSize = SetSize = new System.Numerics.Vector2(Size, Size);
        VerticalAlignment = VAlignment.Bottom;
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
        handle.DrawTextureRect(_texture(_type == VgAttackType.Bite ? "act_bite_on" : "act_bite"), PixelSizeBox);
        handle.DrawTextureRect(_texture(_type == VgAttackType.Kick ? "act_kick_on" : "act_kick"), PixelSizeBox);
    }

    protected override void KeyBindDown(GUIBoundKeyEventArgs args)
    {
        base.KeyBindDown(args);
        if (args.Function != EngineKeyFunctions.UIClick)
            return;

        // Only the top half has icons in it.
        if (args.RelativePosition.Y > Size / 2)
            return;

        OnPressed?.Invoke(args.RelativePosition.X < Size / 2 ? VgAttackType.Bite : VgAttackType.Kick);
        args.Handle();
    }
}
