namespace Content.Server._VG.NPC;

/// <summary>
///     vg13 simple_animal wandering: an idle mob without a player takes one step in a random cardinal direction every
///     <see cref="TurnsPerMove"/> Life() ticks (2 s each), with <see cref="Chance"/> (vg13 monkeys: prob(33) a tick).
///     SS14's idle wander (walk somewhere up to 7 tiles off, wait, repeat) is skipped for these mobs.
/// </summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class VgWanderComponent : Component
{
    /// <summary>vg13 turns_per_move.</summary>
    [DataField]
    public int TurnsPerMove = 1;

    /// <summary>The chance of stepping when it's time (vg13 monkeys step on prob(33) each tick).</summary>
    [DataField]
    public float Chance = 1f;

    /// <summary>vg13 stop_automated_movement_when_pulled.</summary>
    [DataField]
    public bool StopWhenPulled = true;

    /// <summary>How long the step's glide takes (vg13 wander_move: 0.5 s).</summary>
    [DataField]
    public TimeSpan Glide = TimeSpan.FromSeconds(0.5);

    [DataField]
    public int TurnsSinceMove;

    [DataField(customTypeSerializer: typeof(Robust.Shared.Serialization.TypeSerializers.Implementations.Custom.TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextTurn;
}
