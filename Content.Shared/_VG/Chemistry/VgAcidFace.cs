using Content.Shared.EntityEffects;
using Robust.Shared.Prototypes;

namespace Content.Shared._VG.Chemistry;

/// <summary>
///     vg13 sacid/pacid reaction_mob() on a human's face: acid splashed on someone with nothing on their head or face
///     burns the head and melts the face. See VgAcidFaceSystem (server).
/// </summary>
public sealed partial class VgAcidFace : EntityEffectBase<VgAcidFace>
{
    /// <summary>vg13 pacid: every splash hits the head (volume × 4, up to 15) and melts the face.</summary>
    [DataField]
    public bool Polytrinic;

    public override string? EntityEffectGuidebookText(IPrototypeManager prototype, IEntitySystemManager entSys) => null;
}
