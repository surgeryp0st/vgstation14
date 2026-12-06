using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._VG.Storage;

/// <summary>vg13 /obj/item/weapon/storage/bag/plants: a plant bag whose colour can be changed.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class VgPlantBagComponent : Component
{
    /// <summary>vg13 plantbag_colour_choices: the icon states in hydro_tools.rsi.</summary>
    public static readonly string[] Colours =
    [
        "plantbag", "green red stripe", "green blue stripe", "green yellow stripe", "green purple stripe",
        "green lime stripe", "green black stripe", "green white stripe", "cyan", "cyan red stripe", "cyan blue stripe",
        "cyan yellow stripe", "cyan purple stripe", "cyan lime stripe", "cyan black stripe", "cyan white stripe",
    ];
}

[Serializable, NetSerializable]
public enum VgPlantBagVisuals : byte
{
    State,
}
