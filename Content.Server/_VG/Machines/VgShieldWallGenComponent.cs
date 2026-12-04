using Robust.Shared.Maths;

namespace Content.Server._VG.Machines;

/// <summary>
///     vg13 /obj/machinery/shieldwallgen (shieldgen.dm): wrenched onto a cable, it charges from the station's power and,
///     switched on, raises a shield wall to any other active generator up to eight tiles away in a straight line.
///     The walls drain the generators; when one runs dry it shuts down and its walls fall. See
///     <see cref="VgShieldWallGenSystem"/>.
/// </summary>
[RegisterComponent]
public sealed partial class VgShieldWallGenComponent : Component
{
    /// <summary>vg13 active: switched on.</summary>
    [DataField]
    public bool Active;

    /// <summary>vg13 active == 2: the walls have been put up since it was switched on.</summary>
    [ViewVariables]
    public bool FieldUp;

    /// <summary>vg13 power: enough stored power to run this tick.</summary>
    [ViewVariables]
    public bool Powered;

    /// <summary>vg13 locked: the controls need an ID with the generator's access to unlock.</summary>
    [DataField]
    public bool Locked = true;

    [DataField]
    public float StoredPower;

    [DataField]
    public float MaxStoredPower = 500f;

    /// <summary>vg13 storedpower_consumption: what the generator itself burns each tick.</summary>
    [DataField]
    public float Consumption = 50f;

    /// <summary>vg13 shieldload: what it asked the cable for last tick.</summary>
    [ViewVariables]
    public float ShieldLoad;

    [DataField]
    public float MaxShieldLoad = 200f;

    /// <summary>vg13 damage_multiplier: stored power lost per point of damage its walls absorb.</summary>
    [DataField]
    public float DamageMultiplier = 1f;

    [DataField]
    public string WallPrototype = "VgShieldWall";

    /// <summary>The walls this generator put up, by the direction they run in.</summary>
    [ViewVariables]
    public Dictionary<Direction, List<EntityUid>> Shields = new();
}

/// <summary>vg13 /obj/machinery/shieldwall: one tile of a shield wall between two generators.</summary>
[RegisterComponent]
public sealed partial class VgShieldWallComponent : Component
{
    [ViewVariables]
    public EntityUid? Primary;

    [ViewVariables]
    public EntityUid? Secondary;

    /// <summary>vg13 Cross(): each projectile gets one 10% roll to pass through.</summary>
    [DataField]
    public float ProjectilePassChance = 0.1f;
}
