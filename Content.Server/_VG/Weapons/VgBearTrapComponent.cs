using Robust.Shared.Audio;

namespace Content.Server._VG.Weapons;

/// <summary>
///     vg13 /obj/item/weapon/beartrap (misc_weapons.dm): armed in hand, it's dropped and anchored; anyone running onto
///     it (or a bear) is caught by a leg until it's pried off. See <see cref="VgBearTrapSystem"/>.
/// </summary>
[RegisterComponent]
public sealed partial class VgBearTrapComponent : Component
{
    [DataField]
    public bool Armed;

    /// <summary>vg13 trappeduser / trappedbear.</summary>
    [ViewVariables]
    public EntityUid? Trapped;

    /// <summary>vg13 trappedorgan: the caught leg of a vg13 body.</summary>
    [ViewVariables]
    public string? TrappedLimb;

    [DataField]
    public SoundSpecifier SnapSound = new SoundPathSpecifier("/Audio/_VG/Effects/snap.ogg", AudioParams.Default.WithVolume(-4f));

    [DataField]
    public SoundSpecifier ArmSound = new SoundPathSpecifier("/Audio/_VG/weapons/handcuffs.ogg", AudioParams.Default.WithVolume(-10f));
}

/// <summary>On whoever a vg13 bear trap holds: they can't move, and being moved off it tears the leg.</summary>
[RegisterComponent]
public sealed partial class VgBearTrappedComponent : Component
{
    [ViewVariables]
    public EntityUid Trap;
}
