using Content.Shared.Roles;
using Robust.Shared.Prototypes;

namespace Content.Shared._VG.Species;

/// <summary>
///     Raised on a freshly spawned player mob after its job's starting gear, so the species can put on its own job
///     outfit (VgSpeciesGearSystem, server).
/// </summary>
[ByRefEvent]
public readonly record struct VgSpeciesGearEvent(ProtoId<JobPrototype>? Job);
