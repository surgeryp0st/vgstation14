using Content.Shared.Database;
using Content.Shared.EntityEffects;
using Robust.Shared.Prototypes;

namespace Content.Shared._VG.Chemistry;

/// <summary>
///     vg13 <c>/datum/effect/system/reagents_explosion</c> from a reaction: <c>set_up(round(created_volume / x))</c>.
///     Two or less only sparks and may knock down who's next to it; more blows up, the range growing a tile every
///     three.
/// </summary>
public sealed partial class VgReagentExplosion : EntityEffectBase<VgReagentExplosion>
{
    /// <summary>
    ///     TNT equivalent per unit of reaction (nitroglycerin: its 2 units of product, halved, so 1).
    /// </summary>
    [DataField]
    public float PerUnit = 1;

    public override string EntityEffectGuidebookText(IPrototypeManager prototype, IEntitySystemManager entSys)
        => Loc.GetString("entity-effect-guidebook-explosion", ("chance", Probability));

    public override LogImpact? Impact => LogImpact.High;
}
