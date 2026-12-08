using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._VG.Religion;

/// <summary>
///     vg13 incense fragrance (code/game/objects/items/incense.dm): what an incense stick of it smells like and its
///     colour. The id is the incense reagent the stick breathes into the people around it.
/// </summary>
[Prototype("vgFragrance")]
public sealed partial class VgFragrancePrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>vg13 adjective: "This one smells holy." None is unscented.</summary>
    [DataField]
    public LocId? Adjective;

    [DataField]
    public Color Color = Color.White;
}

/// <summary>
///     vg13 /obj/item/incense_stick: burns for 1200 (5 a 5 s tick, 3 in a thurible), breathing half a unit of its
///     fragrance into everyone in the same air within 7 tiles each tick. VgIncenseSystem (server).
/// </summary>
[RegisterComponent]
public sealed partial class VgIncenseStickComponent : Component
{
    [DataField]
    public ProtoId<VgFragrancePrototype>? Fragrance;

    [DataField]
    public bool Lit;

    [DataField]
    public float Combustible = 1200;

    [DataField]
    public float MaxCombustible = 1200;

    /// <summary>The next 5 s burn tick (vg13's sleep(50)).</summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer))]
    public TimeSpan NextBurn;

    /// <summary>vg13 can_be_lit: a stick put out waits for its burn loop to end before it lights again.</summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer))]
    public TimeSpan RelightAt;

    /// <summary>vg13 breathed_at_least_once: who has already been told "A holy fragrance fills the air."</summary>
    [ViewVariables]
    public HashSet<EntityUid> Breathed = new();
}

/// <summary>vg13 /obj/item/weapon/storage/fancy/incensebox: 14 sticks, drawn by how full it is.</summary>
[RegisterComponent]
public sealed partial class VgIncenseBoxComponent : Component
{
    /// <summary>The fragrance of the sticks it spawns with.</summary>
    [DataField]
    public ProtoId<VgFragrancePrototype>? Fragrance;
}

/// <summary>
///     vg13 /obj/item/incense_oilbox: a produce with a fragrance blended into it sets that fragrance; a stick dipped
///     into it takes it.
/// </summary>
[RegisterComponent]
public sealed partial class VgIncenseOilboxComponent : Component
{
    [DataField]
    public ProtoId<VgFragrancePrototype>? Fragrance;
}

/// <summary>vg13 /obj/item/weapon/thurible: holds one stick and lights it with a built-in lighter.</summary>
[RegisterComponent]
public sealed partial class VgThuribleComponent : Component
{
    public const string Slot = "incense";
}

/// <summary>vg13 BLOCK_GAS_SMOKE_EFFECT: worn on the face or head, keeps smoke and incense out.</summary>
[RegisterComponent]
public sealed partial class VgBlocksGasSmokeComponent : Component;

[Serializable, NetSerializable]
public enum VgIncenseVisuals : byte
{
    /// <summary>The stick's or thurible's icon state.</summary>
    State,
    /// <summary>The stick's fragrance id, for its colour.</summary>
    Fragrance,
}

[Serializable, NetSerializable]
public enum VgIncenseLayers : byte
{
    Base,
}
