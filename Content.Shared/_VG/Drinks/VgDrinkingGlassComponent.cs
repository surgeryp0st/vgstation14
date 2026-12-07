// SPDX-License-Identifier: AGPL-3.0-or-later
using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._VG.Drinks;

/// <summary>
///     vg13's /obj/item/weapon/reagent_containers/food/drinks/drinkingglass and /mug: the name, description and sprite
///     follow the main reagent inside (<see cref="VgGlassPrototype"/>).
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class VgDrinkingGlassComponent : Component
{
    /// <summary>A mug: uses the reagents' mug_* looks and names.</summary>
    [DataField]
    public bool Mug;

    [DataField]
    public string Solution = "drink";

    /// <summary>The empty sprite, and the in-hand one.</summary>
    [DataField]
    public string EmptyState = "glass_empty";

    /// <summary>The sprite for a drink without a look of its own; the fill layer is drawn over it in the drink's colour.</summary>
    [DataField]
    public string PlainState = "glass_colour";

    /// <summary>The reagent it is showing now.</summary>
    [ViewVariables]
    public string? Current;

    /// <summary>The name it has while there is a drink in it.</summary>
    [ViewVariables]
    public string? CurrentName;
}

[Serializable, NetSerializable]
public enum VgGlassLayers : byte
{
    Base,
    Fill,
}
