using Content.Shared.Stacks;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._VG.Construction;

/// <summary>
///     vg13 /obj/structure/girder (girders.dm): <see cref="State"/> 0 is a plain girder, 1 has support struts in, 2 has
///     them secured (a reinforced girder). Built on by VgStructureSystem; drawn by the client from appearance.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class VgGirderComponent : Component
{
    [DataField]
    public int State;

    /// <summary>vg13 sheet_type and sheet_amt: what taking it apart gives.</summary>
    [DataField]
    public ProtoId<StackPrototype> Sheet = "Steel";

    [DataField]
    public int SheetAmount = 2;

    /// <summary>vg13 construction_length, in seconds.</summary>
    [DataField]
    public float Time = 4f;

    /// <summary>The wall two sheets make (vg13 ChangeTurf(/turf/simulated/wall)); none for a wooden girder.</summary>
    [DataField]
    public EntProtoId? Wall = "VgWall";

    /// <summary>The reinforced wall plasteel makes of a reinforced girder.</summary>
    [DataField]
    public EntProtoId? ReinforcedWall = "VgWallReinforced";

    /// <summary>Sprite state per vg13 update_icon(): anchored and reinforced, anchored, loose and reinforced, loose.</summary>
    [DataField]
    public string StateGirder = "girder";

    [DataField]
    public string StateReinforced = "reinforced";

    [DataField]
    public string StateDisplaced = "displaced";

    [DataField]
    public string StateReinforcedDisplaced = "r_displaced";
}

/// <summary>
///     vg13 /turf/simulated/wall: a welder slices a plain wall down to its girder; a reinforced wall
///     (<see cref="Reinforced"/>) comes apart in vg13's d_state steps 0-6 and goes back together the same way.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class VgWallComponent : Component
{
    [DataField]
    public bool Reinforced;

    /// <summary>vg13 d_state (WALLCOMPLETED .. WALLRODSCUT).</summary>
    [DataField]
    public int DState;

    /// <summary>vg13 get_sheet_type(): two of these for a plain wall, one for a reinforced one.</summary>
    [DataField]
    public ProtoId<StackPrototype> Sheet = "Steel";

    /// <summary>vg13 girder_type.</summary>
    [DataField]
    public EntProtoId Girder = "VgGirder";

    /// <summary>vg13 icon_state = "r_wall-[d_state]", drawn over the wall while it is open.</summary>
    [DataField]
    public string DStatePrefix = "r_wall-";
}

[Serializable, NetSerializable]
public enum VgStructureVisuals : byte
{
    /// <summary>The state to draw (girder), or the overlay over the smoothed wall ("" for none).</summary>
    State,
}
