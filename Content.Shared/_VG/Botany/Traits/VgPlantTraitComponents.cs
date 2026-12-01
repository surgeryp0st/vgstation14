using Content.Shared.Botany.Traits.Components;
using Robust.Shared.GameStates;

namespace Content.Shared._VG.Botany.Traits;

// /vg/station13 plant traits (ported from code/modules/hydroponics/seed_datums.dm and grown.dm).
// They live on the plant entity like upstream's traits, so they are cloned into seed snapshots, produce
// snapshots and pollination by the "PlantClone" cloning settings.

/// <summary>
/// Thorns: harvesting the plant or picking up its produce without gloves pricks you, and the produce is dropped.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class VgPlantTraitThornyComponent : PlantTraitsComponent
{
    /// <summary>
    /// Brute (piercing) damage dealt by the thorns. /vg/: 5 (+ voracious bonus, not ported yet).
    /// </summary>
    [DataField, AutoNetworkedField]
    public float Damage = 5f;

    public override LocId? TraitState { get; set; } = "vg-plant-trait-thorny-state";
    public override LocId? TraitName { get; set; } = "vg-plant-trait-thorny-name";
}

/// <summary>
/// Stingers: harvesting the plant or picking up its produce without gloves injects the plant's chemicals.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class VgPlantTraitStingingComponent : PlantTraitsComponent
{
    public override LocId? TraitState { get; set; } = "vg-plant-trait-stinging-state";
    public override LocId? TraitName { get; set; } = "vg-plant-trait-stinging-name";
}

/// <summary>
/// Juicy produce: either splatters when thrown, or is slippery (and splatters when thrown).
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class VgPlantTraitJuicyComponent : PlantTraitsComponent
{
    [DataField, AutoNetworkedField]
    public VgJuicyMode Mode = VgJuicyMode.Splatter;

    public override LocId? TraitState { get; set; } = "vg-plant-trait-juicy-state";
    public override LocId? TraitName { get; set; } = "vg-plant-trait-juicy-name";
}

public enum VgJuicyMode : byte
{
    /// <summary>/vg/ juicy = 1: splatters when thrown.</summary>
    Splatter,

    /// <summary>/vg/ juicy = 2: slippery, and splatters when thrown.</summary>
    Slippery,
}

/// <summary>
/// Spatially unstable produce: when it splatters it teleports whoever is on the tile it hit, or the thrower.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class VgPlantTraitTeleportingComponent : PlantTraitsComponent
{
    public override LocId? TraitState { get; set; } = "vg-plant-trait-teleporting-state";
    public override LocId? TraitName { get; set; } = "vg-plant-trait-teleporting-name";
}

/// <summary>
/// Bioluminescence: the growing plant lights up its tray and the produce glows.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class VgPlantTraitBioluminescentComponent : PlantTraitsComponent
{
    [DataField, AutoNetworkedField]
    public Color Color = Color.FromHex("#00ff00");

    public override LocId? TraitState { get; set; } = "vg-plant-trait-bioluminescent-state";
    public override LocId? TraitName { get; set; } = "vg-plant-trait-bioluminescent-name";
}

/// <summary>
/// The chemicals in this plant's produce never react with each other.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class VgPlantTraitNoReactComponent : PlantTraitsComponent
{
    public override LocId? TraitState { get; set; } = "vg-plant-trait-noreact-state";
    public override LocId? TraitName { get; set; } = "vg-plant-trait-noreact-name";
}
