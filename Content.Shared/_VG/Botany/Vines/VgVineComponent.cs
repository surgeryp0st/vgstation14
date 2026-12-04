using Content.Shared._VG.Botany.Hydroponics;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._VG.Botany.Vines;

/// <summary>
///     vg13 /obj/effect/plantsegment (hydroponics/spreading): a vine of a plant line that grows out of its tray (spread
///     gene) or from the space-vine event, spreads to free tiles around it, fruits, and snares, pricks and stings
///     whoever walks into it. Server-side; the client only draws its appearance.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class VgVineComponent : Component
{
    /// <summary>The line it grows. Null until set up; a vine spawned bare grows vg13's DEFAULT_SEED, glowshrooms.</summary>
    [ViewVariables]
    public VgSeedData? Seed;

    [DataField]
    public ProtoId<VgSeedPrototype>? Line;

    [DataField]
    public ProtoId<VgSeedPrototype> DefaultSeed = "VgSeedGlowshroom";

    /// <summary>vg13 epicenter: the tile the patch started on (a creeper only grows so far from it).</summary>
    [ViewVariables]
    public Vector2i Epicenter;

    [ViewVariables]
    public bool HasEpicenter;

    [DataField]
    public float Health = 10;

    [DataField]
    public float MaxHealth = 100;

    [DataField]
    public bool Sampled;

    [DataField]
    public float SpreadChance;

    /// <summary>vg13 spread_distance_limit: 0 for no limit.</summary>
    [DataField]
    public int SpreadDistanceLimit;

    [DataField]
    public int MatureTime;

    [DataField]
    public int Age;

    [DataField]
    public bool Harvest;

    /// <summary>vg13 limited_growth: a creeper (spread 1), which stays near where it started and never blocks sight.</summary>
    [DataField]
    public bool LimitedGrowth;

    [ViewVariables]
    public TimeSpan LastSpecial;

    /// <summary>Set by the event: it starts fully grown.</summary>
    [DataField]
    public bool StartMature;

    /// <summary>vg13 update_icon()'s Light/Med/Hvy/Hvst variant (1-3), picked again each update.</summary>
    [ViewVariables]
    public int Variant = 1;

    /// <summary>Set while the vine lets someone go after a won manual_unbuckle() roll.</summary>
    [ViewVariables]
    public bool Freeing;

    [ViewVariables]
    public Robust.Shared.Timing.GameTick LastTug;
}

[Serializable, NetSerializable]
public enum VgVineVisuals : byte
{
    State,
    Color,
}
