using Content.Shared.FixedPoint;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._VG.Cleaning;

/// <summary>
///     vg13 mop_act() on a container: a mop used on it is wetted from its solution, up to <see cref="FillTo"/> (the mop
///     bucket) or by <see cref="Amount"/> a time (the janicart).
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class VgMopRefillComponent : Component
{
    [DataField]
    public string Solution = "tank";

    /// <summary>
    ///     vg13 mop bucket: the mop is topped up to this much; a mop holding as much or more takes nothing.
    /// </summary>
    [DataField]
    public FixedPoint2? FillTo;

    /// <summary>
    ///     vg13 janicart: this much a time.
    /// </summary>
    [DataField]
    public FixedPoint2 Amount = FixedPoint2.New(3);

    /// <summary>
    ///     What it needs to hold to wet a mop at all (vg13: 1 for the bucket, 2 for the janicart).
    /// </summary>
    [DataField]
    public FixedPoint2 MinVolume = FixedPoint2.New(1);

    [DataField]
    public SoundSpecifier? Sound;

    /// <summary>
    ///     vg13 mop bucket lastsound: the sound at most this often.
    /// </summary>
    [DataField]
    public TimeSpan SoundCooldown;

    [DataField]
    public LocId WetMessage = "vg-mop-wet";

    [DataField]
    public LocId EmptyMessage = "vg-mop-bucket-empty";

    /// <summary>
    ///     vg13 janicart: says it's out of water once it's below a unit, even right after wetting the mop.
    /// </summary>
    [DataField]
    public bool WarnWhenLow;

    [ViewVariables]
    public TimeSpan LastSound;
}

/// <summary>
///     vg13 mop bucket attack_hand(): a hand on it locks or unlocks its wheels (anchors it).
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class VgWheelLockComponent : Component
{
    [DataField]
    public LocId LockMessage = "vg-wheels-lock";

    [DataField]
    public LocId UnlockMessage = "vg-wheels-unlock";
}

[Serializable, NetSerializable]
public enum VgWheelLockVisuals : byte
{
    Locked,
}

public enum VgJanicleanMode : byte
{
    None,
    NoGraffiti,
    All,
}

[Serializable, NetSerializable]
public enum VgJanicartVisuals : byte
{
    Look,
}

[Serializable, NetSerializable]
public enum VgJanicartLook : byte
{
    Plain,
    Upgraded,
    UpgradedOff,
}

/// <summary>
///     vg13 /obj/structure/bed/chair/vehicle/janicart: water for the mop, a trash bag hooked on it, and with the cleaner
///     upgrade it cleans the floor it drives over.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class VgJanicartComponent : Component
{
    public const string BagContainer = "vg_trash_bag";

    /// <summary>
    ///     vg13 nick.
    /// </summary>
    [DataField]
    public LocId Nick = "vg-janicart-nick";

    [DataField]
    public bool Upgraded;

    [DataField]
    public VgJanicleanMode CleanMode = VgJanicleanMode.All;

    [DataField]
    public LocId UpgradedName = "vg-janicart-upgraded-name";

    /// <summary>
    ///     vg13 set_keys(): a new janicart leaves its key on its tile.
    /// </summary>
    [DataField]
    public EntProtoId? Key = "VgKeyJanicart";
}

/// <summary>
///     vg13 /obj/item/mecha_parts/janicart_upgrade.
/// </summary>
[RegisterComponent]
public sealed partial class VgJanicartUpgradeComponent : Component;
