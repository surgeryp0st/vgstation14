namespace Content.Shared._VG.Movement;

/// <summary>
///     vg13 /atom/var/slowdown_modifier: multiplies the movement delay of mobs on its turf (adjust_slowdown()).
/// </summary>
[RegisterComponent, Robust.Shared.GameStates.NetworkedComponent]
public sealed partial class VgSlowdownModifierComponent : Component
{
    [DataField]
    public float Modifier = 1f;
}

/// <summary>
///     vg13 /mob/living's pinned list: pointed things stuck in the mob that hold it against a wall. While there is one
///     the mob is anchored: it can't move, be pulled or be pushed past. Server-only.
/// </summary>
[RegisterComponent]
public sealed partial class VgPinnedComponent : Component
{
    [ViewVariables]
    public List<EntityUid> Items = new();
}

/// <summary>
///     vg13 relayface(user, direction): raised on what a mob is buckled to when it uses a face key. Handled when the
///     thing took it (the mob then doesn't turn by itself).
/// </summary>
[ByRefEvent]
public record struct VgRelayFaceEvent(EntityUid User, Direction Dir)
{
    public bool Handled;
}

/// <summary>
///     Raised on something a construction graph is taking apart, before it's deleted (vg13 attackby() with a wrench).
/// </summary>
[ByRefEvent]
public readonly record struct VgDeconstructedEvent(EntityUid? User);

/// <summary>
///     Raised on a mob when something stuck in it is ripped out (vg13 yank_out_object()).
/// </summary>
[ByRefEvent]
public readonly record struct VgYankedOutEvent(EntityUid Item);
