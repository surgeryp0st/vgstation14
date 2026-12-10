using Robust.Shared.GameStates;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._VG.Engine;

/// <summary>
///     vg13 /turf/unsimulated/wall/supermatter, the supermatter sea of a cascade: every 5 s it tries a direction it has
///     not tried and, a second later, turns that tile to sea, deleting everything on it.
/// </summary>
[RegisterComponent]
public sealed partial class VgSupermatterSeaComponent : Component
{
    /// <summary>vg13 avail_dirs; the no_spread kind starts with none.</summary>
    [DataField]
    public List<Direction> AvailableDirections = new() { Direction.North, Direction.South, Direction.East, Direction.West };

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer))]
    public TimeSpan NextCheck;
}

/// <summary>vg13 /obj/machinery/singularity/narsie/large/exit: the bluespace rift out of a cascade.</summary>
[RegisterComponent]
public sealed partial class VgBluespaceRiftComponent : Component
{
    /// <summary>vg13 consume_range: who is this close is sent to the rift beach; walls this close stop blocking.</summary>
    [DataField]
    public int ConsumeRange = 12;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer))]
    public TimeSpan NextProcess;
}

/// <summary>vg13's "bluespacerift" landmark (endgame_exits): where a cascade's rift may open.</summary>
[RegisterComponent]
public sealed partial class VgCascadeExitComponent : Component;

/// <summary>vg13's "endgame_exit" landmark on the rift beach (endgame_safespawns): where the rift sends people.</summary>
[RegisterComponent]
public sealed partial class VgCascadeSafespawnComponent : Component;
