using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._VG.Botany.Hydroponics;

/// <summary>
///     vg13 /obj/item/weapon/reagent_containers/food/snacks/grown/clover: picked with three leaves, or (more often the
///     more potent the line) anywhere from zero to seven, each with its own name, description and sprite.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class VgCloverComponent : Component
{
    /// <summary>vg13 leaves. Below zero: not rolled yet (a set count in YAML is kept, as vg13's zeroleaf..sevenleaf).</summary>
    [DataField]
    public int Leaves = -1;
}

[Serializable, NetSerializable]
public enum VgCloverVisuals : byte
{
    Leaves,
}

/// <summary>Raised on produce <c>VgGrownSystem.SpawnProduct</c> made, once the line's genes are on it.</summary>
[ByRefEvent]
public readonly record struct VgProductSpawnedEvent(VgSeedData Seed);
