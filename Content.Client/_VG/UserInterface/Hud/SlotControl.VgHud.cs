using System.Numerics;

namespace Content.Client.UserInterface.Controls;

public abstract partial class SlotControl
{
    private float _vgSize = DefaultButtonSize;

    /// <summary>
    ///     vg13's HUD: the slot is one screen tile across (<see cref="Content.Client._VG.UserInterface.Hud.VgHudLayout"/>),
    ///     its 32 px icons and the item in it scaled to fill it.
    /// </summary>
    public void VgSetSize(float size)
    {
        if (MathHelper.CloseTo(_vgSize, size))
            return;
        _vgSize = size;

        var box = new Vector2(size, size);
        var scale = new Vector2(size / 32f, size / 32f);
        MinSize = SetSize = box;
        ButtonRect.TextureScale = scale;
        HighlightRect.TextureScale = scale;
        BlockedRect.TextureScale = scale;
        SpriteView.Scale = scale;
        SpriteView.SetSize = box;
        ProtoView.Scale = scale;
        ProtoView.SetSize = box;
        HoverSpriteView.Scale = scale;
        HoverSpriteView.SetSize = box;
        StorageButton.Scale = new Vector2(0.75f * size / DefaultButtonSize, 0.75f * size / DefaultButtonSize);
    }
}
