using Robust.Shared.Prototypes;

namespace Content.Shared._VG.Nutrition;

/// <summary>
///     vg13 /obj/item/clothing/mask/cigarette process(): a smokable that burns for a set number of vg13 ticks (2 s),
///     giving its wearer a unit of what it holds each tick, rather than SS14's burn-until-empty.
/// </summary>
[RegisterComponent]
public sealed partial class VgSmokeTimeComponent : Component
{
    /// <summary>vg13 smoketime: ticks left to burn.</summary>
    [DataField]
    public int Time = 300;

    /// <summary>vg13 burn_on_end: it singes the lips or fingers holding it as it goes out.</summary>
    [DataField]
    public bool BurnOnEnd;

    /// <summary>vg13 type_butt, left on the floor when it burns out.</summary>
    [DataField]
    public EntProtoId? Butt;

    /// <summary>vg13 requires_oxygen: it goes out where there's too little oxygen (bidis don't).</summary>
    [DataField]
    public bool RequiresOxygen = true;
}

/// <summary>vg13 /blunt/rolled: a blunt rolled from produce (VgBluntSystem).</summary>
[RegisterComponent]
public sealed partial class VgBluntComponent : Component
{
    /// <summary>vg13 /blunt/rolled add_from_grown(): named for the produce it was rolled from ("[held.name] blunt").</summary>
    [DataField]
    public bool NameFromFilling = true;

    [DataField]
    public LocId RollMessage = "vg-blunt-roll";
}
