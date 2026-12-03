using Content.Shared.DoAfter;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._VG.Security;

/// <summary>
///     vg13 /obj/item/taperoll (policetape.dm): used in hand once to place the first end, again to run tape in a straight
///     line to where you stand; used on an airlock it tapes the door shut. See <see cref="VgTapeSystem"/>.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(raiseAfterAutoHandleState: true)]
public sealed partial class VgTapeRollComponent : Component
{
    [DataField(required: true)]
    public EntProtoId Tape;

    /// <summary>vg13 icon_base: police, engineering, atmos or viro.</summary>
    [DataField(required: true)]
    public string IconBase = "";

    /// <summary>The first end is placed (vg13 icon_state "[icon_base]_stop").</summary>
    [DataField, AutoNetworkedField]
    public bool Placing;

    /// <summary>vg13 start: the tile the first end went on.</summary>
    [ViewVariables]
    public (EntityUid Grid, Robust.Shared.Maths.Vector2i Tile)? Start;

    [DataField]
    public TimeSpan DoorDelay = TimeSpan.FromSeconds(3);
}

/// <summary>
///     vg13 /obj/item/tape: a length of tape across a tile (h or v) or a door. Only those with its access (or anything
///     thrown) pass while it's down; they can lift it on help intent. Anyone else breaks it, and with it the whole run.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(raiseAfterAutoHandleState: true)]
public sealed partial class VgTapeComponent : Component
{
    [DataField(required: true)]
    public string IconBase = "";

    /// <summary>vg13 icon_state: "[icon_base]_h", "_v" or "_door".</summary>
    [DataField, AutoNetworkedField]
    public string IconState = "";

    /// <summary>vg13 density 0: lifted, letting anyone pass.</summary>
    [DataField, AutoNetworkedField]
    public bool Lifted;
}

/// <summary>On an airlock taped shut (vg13 blocks_doors()): it won't open or close.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class VgTapedDoorComponent : Component;

[Serializable, NetSerializable]
public sealed partial class VgTapeDoorDoAfterEvent : SimpleDoAfterEvent;
