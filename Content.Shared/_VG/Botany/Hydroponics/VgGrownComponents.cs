using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._VG.Botany.Hydroponics;

/// <summary>
///     vg13 grown produce (snacks/grown, and the inedible /obj/item/weapon/grown): filled with its plant line's
///     chemicals by potency when it spawns.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class VgGrownComponent : Component
{
    /// <summary>vg13 plantname: the roundstart line this produce comes from when nothing else is given.</summary>
    [DataField]
    public ProtoId<VgSeedPrototype>? Seed;

    /// <summary>vg13 fragrance: the incense reagent this blends into an incense oil container.</summary>
    [DataField]
    public string? Fragrance;

    /// <summary>The line it was harvested from, when that isn't <see cref="Seed"/> as it was at roundstart.</summary>
    [ViewVariables]
    public VgSeedData? Data;

    [DataField]
    public float Potency = -1;

    /// <summary>vg13's least amount of each chemical: 0.1 in food, 1 in inedible produce.</summary>
    [DataField]
    public float MinReagent = 0.1f;

    /// <summary>Set once the chemicals are in, so a harvest that fills it itself isn't filled twice.</summary>
    [ViewVariables]
    public bool Filled;

    /// <summary>vg13 blunttype: what paper rolls this into.</summary>
    [DataField]
    public EntProtoId Blunt = "VgBlunt";
}

/// <summary>
///     vg13 /obj/item/seeds: a packet of a plant line, planted in a tray.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class VgSeedPacketComponent : Component
{
    [DataField]
    public ProtoId<VgSeedPrototype>? Seed;

    /// <summary>The packet's line when it isn't <see cref="Seed"/> as it was at roundstart (a sample of a mutant).</summary>
    [ViewVariables]
    public VgSeedData? Data;

    /// <summary>vg13 modified: the percent chance the next bioballistic delivery fails (101 once one has).</summary>
    [ViewVariables]
    public int Modified;

    /// <summary>The plant RSI drawn (its "seed" state), for packets of lines that aren't prototypes.</summary>
    [DataField, AutoNetworkedField]
    public string? Rsi;

    /// <summary>The state drawn from <see cref="Rsi"/>: vg13 avocadoseed/whole draws its plant's "pit".</summary>
    [DataField, AutoNetworkedField]
    public string State = "seed";

    /// <summary>vg13 avocadoseed/whole: keeps its own name ("avocado seed") rather than "packet of ... seeds".</summary>
    [DataField]
    public bool KeepName;
}
