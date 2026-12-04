using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._VG.Botany.SeedStorage;

/// <summary>
/// /vg/station13 seed extractor storage (code/modules/hydroponics/seed_extractor.dm): extracted seeds are kept
/// inside the machine, stacked by strain, and dispensed from a sortable table.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class VgSeedStorageComponent : Component
{
    [DataField]
    public string Container = "vg_seed_storage";

    /// <summary>
    /// One entry per stack of identical seeds (same plant, stats and traits).
    /// </summary>
    [DataField, AutoNetworkedField]
    public List<VgSeedPile> Piles = new();

    /// <summary>vg13 min_seeds and max_seeds: packets a piece of produce makes.</summary>
    [DataField]
    public int MinSeeds = 1;

    [DataField]
    public int MaxSeeds = 4;

    /// <summary>vg13 MAX_N_OF_ITEMS.</summary>
    [DataField]
    public int Capacity = 999;

    [DataField]
    public SoundSpecifier? InsertSound = new SoundCollectionSpecifier("MachineInsert");

    [DataField]
    public SoundSpecifier DispenseSound = new SoundCollectionSpecifier("VendingDispense")
    {
        Params = AudioParams.Default.WithVolume(-4f).WithVariation(0.15f),
    };
}

/// <summary>
/// A stack of identical seeds as shown in the seed storage table.
/// </summary>
[Serializable, NetSerializable, DataDefinition]
public sealed partial class VgSeedPile
{
    /// <summary>Identifies the strain; dispensing matches seeds by this key.</summary>
    [DataField] public string Key = string.Empty;
    [DataField] public string Name = string.Empty;
    [DataField] public float Lifespan;
    [DataField] public float Endurance;
    [DataField] public float Maturation;
    [DataField] public float Production;
    [DataField] public float Yield;
    [DataField] public float Potency;
    [DataField] public int Count;

    /// <summary>vg13's notes (LUM, VINE, THORN...), for the notes column.</summary>
    [DataField] public List<string> Traits = new();

    /// <summary>What each note means, shown on mouseover.</summary>
    [DataField] public string Tooltip = string.Empty;

    [DataField] public List<NetEntity> Seeds = new();
}

[Serializable, NetSerializable]
public enum VgSeedStorageUiKey : byte
{
    Key,
}

/// <summary>
/// Dispense <see cref="Amount"/> seeds from the pile with <see cref="Key"/>. 0 dispenses the whole pile.
/// </summary>
[Serializable, NetSerializable]
public sealed class VgSeedStorageDispenseMessage(string key, int amount) : BoundUserInterfaceMessage
{
    public readonly string Key = key;
    public readonly int Amount = amount;
}
