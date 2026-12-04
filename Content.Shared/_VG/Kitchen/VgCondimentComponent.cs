using System.Numerics;
using Content.Shared.Chemistry.Reagent;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._VG.Kitchen;

/// <summary>
///     vg13 /obj/item/weapon/reagent_containers/food/condiment (condiment.dm): a bottle, jar, sack or packet that takes
///     its name, description and sprite from its main reagent (<see cref="VgCondimentPrototype"/>), pours onto food,
///     leaving the condiment drawn where you clicked, and onto the floor when the lid is open more than 1 unit. A packet
///     (<see cref="Packet"/>) can't be refilled and leaves its trash in your hand when used up. Server-side; the client
///     draws <see cref="State"/> and the coloured layers.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class VgCondimentComponent : Component
{
    [DataField]
    public string Solution = "food";

    /// <summary>vg13 condiment/small.</summary>
    [DataField]
    public bool Packet;

    /// <summary>vg13 trash_type: what an emptied packet leaves.</summary>
    [DataField]
    public EntProtoId? Trash = "VgTrashPacket";

    /// <summary>The icon state for its main reagent.</summary>
    [DataField, AutoNetworkedField]
    public string State = "emptycondiment";

    /// <summary>vg13 extra_condiment_overlay: a layer drawn in <see cref="Color"/> (honey, royal jelly, a packet's colour).</summary>
    [DataField, AutoNetworkedField]
    public string? ColorState;

    /// <summary>vg13 honey-light, drawn over the colour.</summary>
    [DataField, AutoNetworkedField]
    public string? LightState;

    [DataField, AutoNetworkedField]
    public Color Color = Color.White;

    /// <summary>vg13 condiment_overlay: what it leaves on food.</summary>
    [DataField]
    public string? Overlay;

    /// <summary>vg13 overlay_colored: the overlay on food takes the condiment's colour.</summary>
    [DataField]
    public bool OverlayColored;

    /// <summary>Set once it has held something, so an emptied packet turns to trash but a new empty one doesn't.</summary>
    [DataField]
    public bool Filled;
}

/// <summary>vg13 condiment/exotic: filled with 50 units of a random condiment.</summary>
[RegisterComponent]
public sealed partial class VgCondimentRandomFillComponent : Component
{
    [DataField(required: true)]
    public Dictionary<ProtoId<ReagentPrototype>, float> Reagents = new();

    [DataField]
    public float Amount = 50;
}

/// <summary>vg13 extra_food_overlay: the condiments poured on a snack, drawn where they landed.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class VgCondimentOverlaysComponent : Component
{
    [DataField, AutoNetworkedField]
    public List<VgCondimentOverlay> Overlays = new();
}

[Serializable, NetSerializable, DataDefinition]
public sealed partial class VgCondimentOverlay
{
    [DataField]
    public string State = string.Empty;

    [DataField]
    public Color Color = Color.White;

    /// <summary>In pixels.</summary>
    [DataField]
    public Vector2 Offset;
}

/// <summary>
///     A row of vg13 condiment on_reagent_change()'s "special types", for the reagent with this id. Bottles use
///     <see cref="Name"/>, <see cref="Description"/> and <see cref="State"/>; packets use <see cref="PacketName"/> and
///     <see cref="PacketDescription"/> with the "packet_" + <see cref="Overlay"/> sprite, when they're set.
/// </summary>
[Prototype("vgCondiment")]
public sealed partial class VgCondimentPrototype : IPrototype
{
    /// <summary>The reagent id.</summary>
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField]
    public LocId? Name;

    /// <summary>Given $n, a random number below <see cref="Descriptions"/>.</summary>
    [DataField]
    public LocId? Description;

    [DataField]
    public int Descriptions = 1;

    [DataField]
    public string? State;

    /// <summary>vg13 picks one of State_1 … State_n.</summary>
    [DataField]
    public int States = 1;

    /// <summary>vg13 item_state: the in-hand sprite, where vg13 has one.</summary>
    [DataField]
    public string? Held;

    [DataField]
    public string? Overlay;

    [DataField]
    public string? ColorState;

    [DataField]
    public string? LightState;

    [DataField]
    public LocId? PacketName;

    [DataField]
    public LocId? PacketDescription;
}
