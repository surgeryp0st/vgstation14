using Robust.Shared.Containers;
using Robust.Shared.Prototypes;

namespace Content.Server._VG.Chemistry.Tools;

/// <summary>
///     vg13 <c>/obj/item/weapon/electrolyzer</c>: a wired grenade casing holding two small containers, one with a single
///     reagent and one empty. Hitting it with a power cell undoes the reaction that makes that reagent, 30 charge a
///     reaction.
/// </summary>
[RegisterComponent]
public sealed partial class VgElectrolyzerComponent : Component
{
    public const string ContainerId = "vg_electrolyzer";

    [DataField]
    public int MaxContainers = 2;

    /// <summary>vg13 C.charge -= 30 * total_reactions.</summary>
    [DataField]
    public float ChargePerReaction = 30;

    [DataField]
    public string CutQuality = "Cutting";

    /// <summary>What wirecutters take it apart into (vg13: two lengths of cable and a grenade casing).</summary>
    [DataField]
    public List<EntProtoId> Parts = new() { "ModularGrenade", "CableApcStack1", "CableApcStack1" };

    [ViewVariables]
    public Container Containers = default!;
}
