using Content.Shared.Chemistry;
using Robust.Shared.Serialization;

namespace Content.Shared._VG.Chemistry.Machines;

[Serializable, NetSerializable]
public enum VgChemDispenserUiKey
{
    Key,
}

/// <summary>
///     vg13 chem_dispenser ui_interact() data: the loaded container, the dispensable reagents, energy and the amount.
/// </summary>
[Serializable, NetSerializable]
public sealed class VgChemDispenserState(
    ContainerInfo? container,
    NetEntity? containerEntity,
    List<string> reagents,
    float energy,
    float maxEnergy,
    int amount,
    bool custom) : BoundUserInterfaceState
{
    public readonly ContainerInfo? Container = container;
    public readonly NetEntity? ContainerEntity = containerEntity;

    /// <summary>
    ///     Reagent prototype ids, in vg13's order (sorted by id, as vg13 sortList()s them).
    /// </summary>
    public readonly List<string> Reagents = reagents;

    public readonly float Energy = energy;
    public readonly float MaxEnergy = maxEnergy;
    public readonly int Amount = amount;
    public readonly bool Custom = custom;
}

/// <summary>
///     vg13 Topic("dispense"): dispense the current amount of a reagent into the container.
/// </summary>
[Serializable, NetSerializable]
public sealed class VgChemDispenserDispenseMessage(string reagent) : BoundUserInterfaceMessage
{
    public readonly string Reagent = reagent;
}

/// <summary>
///     vg13 Topic("amount"): one of the preset amounts, or a custom one.
/// </summary>
[Serializable, NetSerializable]
public sealed class VgChemDispenserAmountMessage(int amount, bool custom) : BoundUserInterfaceMessage
{
    public readonly int Amount = amount;
    public readonly bool Custom = custom;
}
