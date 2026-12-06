using Robust.Shared.GameStates;

namespace Content.Shared._VG.Movement;

/// <summary>
///     vg13 /obj/structure/bed/chair/vehicle numbers on an SS14 vehicle: it steps a tile every
///     <see cref="MovementDelay"/> deciseconds whatever the rider's speed, and a wheelchair is pushed by hand.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class VgVehicleComponent : Component
{
    /// <summary>
    ///     vg13 movement_delay, in deciseconds (1 for most vehicles, 6 for a wheelchair).
    /// </summary>
    [DataField, AutoNetworkedField]
    public float MovementDelay = 1;

    /// <summary>
    ///     vg13 wheelchair getMovementDelay(): the delay is multiplied by 4 over the rider's hand score (2 for an
    ///     empty hand, 1 for a full one, at most 4), and without a hand it doesn't move.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool Wheelchair;

    /// <summary>
    ///     vg13 can_warn(): the last "you can't drive this" message, at most one a second.
    /// </summary>
    [ViewVariables]
    public TimeSpan LastWarn;
}
