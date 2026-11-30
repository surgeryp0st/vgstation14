using Robust.Shared.GameStates;

namespace Content.Shared._VG.Movement;

/// <summary>
///     Moves the vg13 way, a tile per step (vg13 client/Move()). See <see cref="VgTileMovementSystem"/>. Given to every
///     mob mover on map init.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class VgTileMoverComponent : Component
{
    /// <summary>
    ///     vg13 move_delayer.next_allowed: no step before this.
    /// </summary>
    [DataField, AutoNetworkedField]
    public TimeSpan NextMove;

    /// <summary>
    ///     vg13 last_swap_time: when it last swapped places with someone.
    /// </summary>
    [DataField, AutoNetworkedField]
    public TimeSpan LastSwap;

    /// <summary>
    ///     vg13 now_pushing: a bump is being dealt with, so another doesn't start inside it.
    /// </summary>
    [ViewVariables]
    public bool Pushing;
}
