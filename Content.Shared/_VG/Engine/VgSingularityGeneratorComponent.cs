// SPDX-License-Identifier: AGPL-3.0-or-later
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._VG.Engine;

/// <summary>
///     vg13 /obj/machinery/the_singularitygen (generator.dm): particles from the particle accelerator build up energy
///     in it, and at 200 it becomes a singularity.
/// </summary>
[RegisterComponent]
public sealed partial class VgSingularityGeneratorComponent : Component
{
    [DataField]
    public float Energy;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer))]
    public TimeSpan NextProcess;
}
