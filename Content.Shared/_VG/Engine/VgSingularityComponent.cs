// SPDX-License-Identifier: AGPL-3.0-or-later
using Robust.Shared.GameStates;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._VG.Engine;

/// <summary>
///     vg13 /obj/machinery/singularity (singularity.dm): grows and shrinks with its energy, pulls in and eats what's
///     around it, and wanders unless containment fields are in the way. Server-side; the client only draws its size.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class VgSingularityComponent : Component
{
    [DataField]
    public float Energy = 50;

    /// <summary>vg13 current_size: 1, 3, 5, 7, 9 (11 and 13 only from supermatter, not ported).</summary>
    [DataField, AutoNetworkedField]
    public int CurrentSize = 1;

    /// <summary>vg13 chained: held by an admin's singularity chain (not ported); drawn with the chain overlay.</summary>
    [DataField, AutoNetworkedField]
    public bool Chained;

    /// <summary>vg13 move_self.</summary>
    [DataField]
    public bool MoveSelf = true;

    /// <summary>vg13 dissipate_track: process ticks since it last lost energy.</summary>
    [ViewVariables]
    public int DissipateTrack;

    /// <summary>vg13 last_movement_dir and last_failed_movement (null for none).</summary>
    [ViewVariables]
    public Direction? LastMove, LastFailed;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer))]
    public TimeSpan NextProcess;

    /// <summary>
    ///     The grid its tiles are counted on: the last one it was on, so it stays in the station's lattice out over
    ///     the space it ate.
    /// </summary>
    [ViewVariables]
    public EntityUid? Grid;

    /// <summary>A big one's second step, half a process later.</summary>
    [ViewVariables]
    public TimeSpan? SecondStep;
}

public enum VgSingularityLayers : byte
{
    Body,
    Chain,
}
