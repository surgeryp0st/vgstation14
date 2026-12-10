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

/// <summary>
///     vg13 /obj/item/weapon/table_parts and rack_parts: used in hand or on a floor they make <see cref="Table"/>; a
///     wrench gives back <see cref="SheetAmount"/> sheets and <see cref="ExtraAmount"/> of <see cref="Extra"/>.
/// </summary>
[RegisterComponent]
public sealed partial class VgTablePartsComponent : Component
{
    [DataField(required: true)]
    public EntProtoId Table;

    [DataField]
    public ProtoId<StackPrototype> Sheet = "Steel";

    [DataField]
    public int SheetAmount = 2;

    /// <summary>What else a wrench gives back (the rods of reinforced parts, the frame of glass ones).</summary>
    [DataField]
    public ProtoId<StackPrototype>? Extra;

    [DataField]
    public int ExtraAmount = 1;

    /// <summary>The parts four rods make of these.</summary>
    [DataField]
    public EntProtoId? Reinforce;

    /// <summary>The parts a glass sheet makes of these.</summary>
    [DataField]
    public EntProtoId? Glass;

    /// <summary>The parts a grass tile makes of these.</summary>
    [DataField]
    public EntProtoId? Grass;

    /// <summary>vg13 rack_parts: made in hand only, onto any tile, and no table check.</summary>
    [DataField]
    public bool Rack;
}

/// <summary>
///     vg13 /obj/structure/table and rack: a wrench takes it apart into <see cref="Parts"/> (a table in 5 s, a rack at
///     once). A reinforced table (<see cref="Reinforced"/>) must be weakened with a welder first (vg13 status).
/// </summary>
[RegisterComponent]
public sealed partial class VgTableComponent : Component
{
    [DataField(required: true)]
    public EntProtoId Parts;

    [DataField]
    public bool Reinforced;

    /// <summary>vg13 status: 2 strong, 1 weakened.</summary>
    [DataField]
    public bool Weakened;

    [DataField]
    public bool Rack;
}

/// <summary>
///     vg13 /obj/structure/window (window.dm): a plain window is fastened or unfastened with a screwdriver; a
///     reinforced one goes secure (3) - screwdriver - unsecured frame (2) - crowbar - loose frame (1) - screwdriver -
///     loose (0). A loose window is welded apart into <see cref="SheetAmount"/> sheets.
/// </summary>
[RegisterComponent]
public sealed partial class VgWindowComponent : Component
{
    [DataField]
    public bool Reinforced;

    /// <summary>vg13 d_state; set from whether it is anchored when it spawns.</summary>
    [DataField]
    public int DState = -1;

    [DataField]
    public ProtoId<StackPrototype> Sheet = "Glass";

    [DataField]
    public int SheetAmount = 1;
}

/// <summary>vg13 /obj/structure/grille: wirecutters cut it into two rods; a screwdriver fastens or unfastens it.</summary>
[RegisterComponent]
public sealed partial class VgGrilleComponent : Component
{
    [DataField]
    public ProtoId<StackPrototype> Rods = "MetalRod";
}

/// <summary>vg13 /obj/item/stack/rods: in hand they make a grille; a lit welder turns two into a metal sheet.</summary>
[RegisterComponent]
public sealed partial class VgRodsComponent : Component;

/// <summary>
///     vg13 /obj/machinery/constructable_frame/machine_frame: <see cref="State"/> 1 is the bare frame, 2 wired, 3 with
///     a machine board, which then takes the board's parts (its container holds them) and a screwdriver finishes it.
/// </summary>
[RegisterComponent]
public sealed partial class VgMachineFrameComponent : Component
{
    /// <summary>vg13 build_state.</summary>
    [DataField]
    public int State = 1;

    [DataField]
    public ProtoId<StackPrototype> Sheet = "Steel";

    [DataField]
    public int SheetAmount = 5;

    /// <summary>vg13 cables_needed.</summary>
    [DataField]
    public int Cables = 5;
}

/// <summary>
///     vg13 /obj/structure/computerframe: <see cref="State"/> 0 loose, 1 anchored (a board goes in), 2 board screwed in,
///     3 wired, 4 with its glass; a screwdriver then connects the monitor.
/// </summary>
[RegisterComponent]
public sealed partial class VgComputerFrameComponent : Component
{
    [DataField]
    public int State;

    /// <summary>vg13 empproof: its glass panel is plasma glass.</summary>
    [DataField]
    public bool PlasmaGlass;

    [DataField]
    public ProtoId<StackPrototype> Sheet = "Steel";

    [DataField]
    public int SheetAmount = 5;
}

/// <summary>A machine's maintenance hatch (vg13 panel_open), for machines without SS14's wires panel.</summary>
[RegisterComponent]
public sealed partial class VgMachinePanelComponent : Component
{
    [DataField]
    public bool Open;
}

/// <summary>
///     vg13 /obj/structure/door_assembly (door_assembly.dm): anchored, wired, access electronics, a screwdriver; reinforced
///     glass makes a window airlock and two mineral sheets a mineral one. Built by <c>VgAirlockAssemblySystem</c>.
/// </summary>
[RegisterComponent]
public sealed partial class VgAirlockAssemblyComponent : Component
{
    /// <summary>vg13 state: 0 bare, 1 wired, 2 electronics in.</summary>
    [DataField]
    public int State;

    /// <summary>vg13 base_icon_state: door_as_[icon][state].</summary>
    [DataField]
    public string Icon = "";

    /// <summary>vg13 base_name.</summary>
    [DataField]
    public string BaseName = "Airlock";

    /// <summary>vg13 airlock_type: the airlock it makes.</summary>
    [DataField(required: true)]
    public EntProtoId Airlock;

    /// <summary>vg13 glass_type: the airlock reinforced glass makes, or none when it takes no glass (vg13 glass = -1).</summary>
    [DataField]
    public EntProtoId? GlassAirlock;

    /// <summary>vg13 glass: "glass" for a reinforced glass panel, a mineral's stack id for its plating, or none.</summary>
    [DataField]
    public string? Plating;

    /// <summary>Mineral platings: stack id, its icon and the airlock it makes (vg13 /obj/machinery/door/airlock/[sheettype]).</summary>
    [DataField]
    public Dictionary<string, VgAirlockMineral> Minerals = new();

    /// <summary>vg13 created_name: the name the finished airlock gets.</summary>
    [DataField]
    public string? CreatedName;
}

[DataDefinition]
public sealed partial class VgAirlockMineral
{
    /// <summary>vg13 sheettype, for the icon (door_as_[icon][state]) and messages.</summary>
    [DataField(required: true)]
    public string Icon = "";

    [DataField(required: true)]
    public EntProtoId Airlock;
}
