using Robust.Shared.Containers;
using Robust.Shared.Prototypes;

namespace Content.Server._VG.Chemistry.Tools;

/// <summary>
///     vg13 <c>/obj/item/weapon/reagent_containers/glass/mortar</c>: a 50u bowl that holds one thing to crush (a single
///     sheet off a stack), crushed by using it in hand.
/// </summary>
[RegisterComponent]
public sealed partial class VgMortarComponent : Component
{
    public const string ContainerId = "vg_mortar";

    [DataField]
    public string Solution = "mortar";

    [DataField]
    public string CrushState = "mortar_crush";

    /// <summary>A screwdriver takes it apart into these (vg13: a metal sheet and a bowl).</summary>
    [DataField]
    public List<EntProtoId> Parts = new() { "SheetSteel1", "FoodBowlBigTrash" };

    [DataField]
    public string DisassembleQuality = "Screwing";

    [ViewVariables]
    public ContainerSlot Crushable = default!;
}
