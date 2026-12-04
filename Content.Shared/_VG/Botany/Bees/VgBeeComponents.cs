using Content.Shared.Chemistry.Reagent;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._VG.Botany.Bees;

/// <summary>vg13 /datum/bee_species (bees_species.dm): honey bees, Vox chill bugs and hornets.</summary>
[Prototype("vgBeeSpecies")]
public sealed partial class VgBeeSpeciesPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>vg13 common_name ("bee", "chill bug", "hornet"): a locale key.</summary>
    [DataField(required: true)]
    public LocId CommonName;

    [DataField(required: true)]
    public LocId CommonNamePlural;

    /// <summary>vg13 prefix on every icon state ("chill_", "hornet_").</summary>
    [DataField]
    public string Prefix = string.Empty;

    [DataField]
    public ProtoId<ReagentPrototype>? WorkerProduct = "honey";

    [DataField]
    public ProtoId<ReagentPrototype>? QueenProduct = "royaljelly";

    /// <summary>Reagents that poison the hive, and how much per unit.</summary>
    [DataField]
    public Dictionary<ProtoId<ReagentPrototype>, float> ToxicReagents = new();

    /// <summary>vg13 angery: whether they ever get mad.</summary>
    [DataField]
    public bool Angery = true;

    [DataField]
    public int MaxQueenInside = 1;

    [DataField]
    public bool QueenWanders = true;

    /// <summary>Hive toxicity (percent) past which bees that leave it feel like killing.</summary>
    [DataField]
    public float ToxicThresholdAnger = 33;

    /// <summary>Swarm toxicity (percent) past which bees outside start dying of it.</summary>
    [DataField]
    public float ToxicThresholdDeath = 50;

    [DataField]
    public float MinOxygen = 5;

    [DataField]
    public float MaxOxygen;

    [DataField]
    public float MinNitrogen;

    [DataField]
    public float MaxPlasma = 1;

    [DataField]
    public float MaxCarbonDioxide = 5;

    [DataField]
    public float MaxBodyTemp = 360;

    [DataField]
    public EntProtoId Corpse = "VgBeeCorpse";

    [DataField]
    public EntProtoId QueenCorpse = "VgBeeCorpseQueen";

    /// <summary>Slow bugs take one step a Life(); fast ones (hornets) chase without stopping.</summary>
    [DataField]
    public bool Slow = true;

    [DataField]
    public float DamageCoef = 1;

    [DataField]
    public float ToxicCoef = 1;

    /// <summary>Percent chance a sting goes through protection, and how much of it lands then.</summary>
    [DataField]
    public float PierceChance;

    [DataField]
    public float PierceDamage;

    /// <summary>Wild bugs stay angry and never tire.</summary>
    [DataField]
    public bool Wild;

    /// <summary>vg13 chill bugs' after_sting(): a reagent put into whoever they sting.</summary>
    [DataField]
    public ProtoId<ReagentPrototype>? StingReagent;

    /// <summary>Honeycombs harvested from its hives.</summary>
    [DataField]
    public EntProtoId Honeycomb = "VgFoodHoneycomb";

    /// <summary>A wild hive these bugs build.</summary>
    [DataField]
    public EntProtoId WildHive = "VgApiaryWild";

    [DataField]
    public EntProtoId WildHiveInProgress = "VgApiaryWildInProgress";
}

/// <summary>vg13 bee intents (BEE_*).</summary>
public enum VgBeeIntent : byte
{
    None,
    Roaming,
    OutForPlants,
    OutForEnemies,
    HeadingHome,
    Swarm,
    Building,
}

[Serializable, NetSerializable]
public enum VgBeeVisuals : byte
{
    /// <summary>The swarm's icon state.</summary>
    State,

    /// <summary>The queen overlay's icon state, or "" for none.</summary>
    Queen,
}

[Serializable, NetSerializable]
public enum VgApiaryVisuals : byte
{
    /// <summary>The body's icon state.</summary>
    State,

    /// <summary>The honey overlay's icon state, or "".</summary>
    Honey,

    HoneyColor,
}

/// <summary>Marks a vg13 swarm (/mob/living/simple_animal/bee) for the client's visualizer.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class VgBeeSwarmVisualsComponent : Component;

/// <summary>Marks a vg13 apiary for the client's visualizer.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class VgApiaryVisualsComponent : Component;

/// <summary>Harvesting an apiary's honeycombs by hand.</summary>
[Serializable, NetSerializable]
public sealed partial class VgApiaryHarvestDoAfterEvent : Content.Shared.DoAfter.SimpleDoAfterEvent;

/// <summary>Taking an apiary apart with a hatchet or crowbar.</summary>
[Serializable, NetSerializable]
public sealed partial class VgApiaryDismantleDoAfterEvent : Content.Shared.DoAfter.SimpleDoAfterEvent;

/// <summary>Building an apiary kit on the floor.</summary>
[Serializable, NetSerializable]
public sealed partial class VgApiaryBuildDoAfterEvent : Content.Shared.DoAfter.SimpleDoAfterEvent;
