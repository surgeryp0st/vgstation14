using Content.Shared.Roles;
using Robust.Shared.Prototypes;

namespace Content.Shared._VG.Species;

/// <summary>
///     Raised on a freshly spawned player mob once its job gear is on, so the server can equip the species' own
///     outfit for that job (VgSpeciesGearSystem).
/// </summary>
[ByRefEvent]
public readonly record struct VgSpeciesGearEvent(ProtoId<JobPrototype>? Job);
