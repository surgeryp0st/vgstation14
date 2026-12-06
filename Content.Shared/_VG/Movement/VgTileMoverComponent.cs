using Robust.Shared.GameStates;
using Robust.Shared.Maths;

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
    ///     The predicting client's own <see cref="NextMove"/> (own-step prediction, <c>vg.step_prediction</c>): the
    ///     networked one is a round trip old. Not networked.
    /// </summary>
    [ViewVariables]
    public TimeSpan PredictedNextMove;

    /// <summary>
    ///     vg13 keypresses: the movement keys held last tick, to tell which was pressed most recently.
    /// </summary>
    [ViewVariables]
    public Content.Shared.Movement.Systems.MoveButtons HeldKeys;

    /// <summary>
    ///     Input buffering: movement keys pressed while the mob couldn't step yet, taken as the next step when it can,
    ///     even if they were let go of by then (a tap during the move delay isn't lost). Not networked.
    /// </summary>
    [ViewVariables]
    public Content.Shared.Movement.Systems.MoveButtons BufferedKeys;

    /// <summary>
    ///     When <see cref="BufferedKeys"/> were pressed. Not networked.
    /// </summary>
    [ViewVariables]
    public TimeSpan BufferedAt;

    /// <summary>
    ///     Of up and down (+1/-1), and right and left, the one pressed last: it wins while both are held.
    /// </summary>
    [ViewVariables]
    public int LastVertical;

    [ViewVariables]
    public int LastHorizontal;

    /// <summary>
    ///     The movement keys held, in the order they were pressed: the last one is the way the mob walks. Not
    ///     networked.
    /// </summary>
    [ViewVariables]
    public List<Content.Shared.Movement.Systems.MoveButtons> KeyOrder = new();

    /// <summary>
    ///     vg13 last_swap_time: when it last swapped places with someone.
    /// </summary>
    [DataField, AutoNetworkedField]
    public TimeSpan LastSwap;

    /// <summary>
    ///     vg13 last_movement: when this mob last stepped on its own (for the stumble preference).
    /// </summary>
    [ViewVariables]
    public TimeSpan LastMovement;

    /// <summary>
    ///     vg13 now_pushing: a bump is being dealt with, so another doesn't start inside it.
    /// </summary>
    [ViewVariables]
    public bool Pushing;

    /// <summary>
    ///     vg13 last_move: the way it last stepped.
    /// </summary>
    [DataField, AutoNetworkedField]
    public Direction LastMove = Direction.Invalid;

    /// <summary>
    ///     vg13 inertia_dir: the way it's drifting without gravity, or Invalid.
    /// </summary>
    [DataField, AutoNetworkedField]
    public Direction DriftDir = Direction.Invalid;

    /// <summary>
    ///     When the next drift step is due.
    /// </summary>
    [DataField, AutoNetworkedField]
    public TimeSpan NextDrift;

    /// <summary>
    ///     The step being taken is a running one (vg13 m_intent "run"), for gun mode's rules.
    /// </summary>
    [ViewVariables]
    public bool Running;

    /// <summary>
    ///     vg13 crawlcounter: crawls since it was last reset (every other Life() tick); the sixth tires you out.
    /// </summary>
    [ViewVariables]
    public int CrawlCounter = 1;

    /// <summary>
    ///     The grid it last stepped on. Open space continues that grid's tiles (same rotation and alignment), and the
    ///     view and movement keys stay lined up with it.
    /// </summary>
    [DataField, AutoNetworkedField]
    public EntityUid? SpaceGrid;

    /// <summary>
    ///     A step from open space just landed on a grid turned this much from the old frame; the step's direction is
    ///     turned to match.
    /// </summary>
    [ViewVariables]
    public Angle LandedTurn;
}

/// <summary>
///     Raised on the client's own mob, on the client, when the server will try a step this tick (own-step prediction):
///     the direction and the step's glide. Whether the step is clear is for the client's VgStepPredictionSystem.
/// </summary>
[ByRefEvent]
public readonly record struct VgStepPredictedEvent(Direction Dir, TimeSpan Glide);
