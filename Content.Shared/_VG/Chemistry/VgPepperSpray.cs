using Content.Shared.EntityEffects;
using Robust.Shared.Prototypes;

namespace Content.Shared._VG.Chemistry;

/// <summary>
///     vg13 condensed capsaicin touching someone. See VgPepperSpraySystem (server).
/// </summary>
public sealed partial class VgPepperSpray : EntityEffectBase<VgPepperSpray>
{
    public override string? EntityEffectGuidebookText(IPrototypeManager prototype, IEntitySystemManager entSys) => null;
}
