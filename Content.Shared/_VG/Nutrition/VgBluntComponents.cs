using Content.Shared.DoAfter;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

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

    /// <summary>
    ///     vg13 /cigarette/pipe: gives the smoker nothing, goes out leaving ash rather than a butt, and is put out or
    ///     refilled in hand instead of taking drags.
    /// </summary>
    [DataField]
    public bool Pipe;

    /// <summary>vg13 initial(smoketime), what a refill brings a pipe back to; taken from <see cref="Time"/>.</summary>
    [ViewVariables]
    public int MaxTime;

    /// <summary>
    ///     vg13 dragon: who is taking a drag from it in hand right now. While set, process() gives them a unit a tick
    ///     as if it were in their mouth.
    /// </summary>
    [ViewVariables]
    public EntityUid? Dragger;

    /// <summary>The current drag has given its unit (vg13's 2 s drag spans one 2 s process() tick).</summary>
    [ViewVariables]
    public bool DragGiven;
}

/// <summary>vg13 cigarette attack_self(): the 2 s do_after of taking a drag.</summary>
[Serializable, NetSerializable]
public sealed partial class VgSmokeDragDoAfterEvent : SimpleDoAfterEvent;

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
