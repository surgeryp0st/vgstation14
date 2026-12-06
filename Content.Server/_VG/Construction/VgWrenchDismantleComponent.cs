using Content.Shared.Stacks;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

namespace Content.Server._VG.Construction;

/// <summary>
///     vg13 attackby() with a wrench on a simple structure (easel and the like): it's taken apart at once into its
///     materials' sheets (vg13 materials.makeSheets()).
/// </summary>
[RegisterComponent]
public sealed partial class VgWrenchDismantleComponent : Component
{
    [DataField(required: true)]
    public ProtoId<StackPrototype> Stack;

    [DataField]
    public int Amount = 1;

    [DataField]
    public SoundSpecifier? Sound;
}
