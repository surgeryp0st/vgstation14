using Content.Client.UserInterface.Controls;
using Content.Client.UserInterface.Systems.Inventory.Controls;

namespace Content.Client._VG.UserInterface.Hud;

/// <summary>
///     Takes one of SS14's inventory slot groups for vg13's HUD: SS14's controller makes and fills the slot buttons as
///     usual, and they're handed to <see cref="VgHudUIController"/> to put each at its vg13 screen_loc.
/// </summary>
public sealed class VgHudSlotContainer : ItemSlotButtonContainer
{
    public event Action<SlotControl>? ButtonAdded;

    public VgHudSlotContainer()
    {
        Visible = false;
    }

    protected override void AddButton(SlotControl newButton)
    {
        ButtonAdded?.Invoke(newButton);
    }

    protected override void RemoveButton(SlotControl button)
    {
        button.Orphan();
    }
}
