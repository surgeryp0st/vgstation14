using Robust.Shared.Containers;
using Robust.Shared.Prototypes;

namespace Content.Server._VG.Chemistry.Tools;

/// <summary>
///     vg13 <c>/obj/structure/centrifuge</c>, the "suspicious toilet": empty open containers go in as passive ones and
///     one filled container as the active one. Flushing splits the active container's reagents into the passive ones,
///     one reagent each.
/// </summary>
[RegisterComponent]
public sealed partial class VgCentrifugeComponent : Component
{
    public const string CansId = "vg_centrifuge_cans";
    public const string ActiveId = "vg_centrifuge_active";

    [DataField]
    public string PryQuality = "Prying";

    /// <summary>What a crowbar leaves (vg13: the toilet, open, and two rods).</summary>
    [DataField]
    public List<EntProtoId> Parts = new() { "ToiletEmpty", "PartRodMetal1", "PartRodMetal1" };

    [ViewVariables]
    public Container Cans = default!;

    [ViewVariables]
    public ContainerSlot Active = default!;
}
