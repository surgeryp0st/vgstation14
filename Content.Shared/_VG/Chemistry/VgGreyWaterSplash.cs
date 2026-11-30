using Content.Shared.EntityEffects;
using Robust.Shared.Prototypes;

namespace Content.Shared._VG.Chemistry;

/// <summary>
///     vg13's water on a Grey (touch only; the Reactive entry sets the method). See VgGreyWaterSplashSystem (server).
/// </summary>
public sealed partial class VgGreyWaterSplash : EntityEffectBase<VgGreyWaterSplash>
{
    public override string? EntityEffectGuidebookText(IPrototypeManager prototype, IEntitySystemManager entSys) => null;
}
