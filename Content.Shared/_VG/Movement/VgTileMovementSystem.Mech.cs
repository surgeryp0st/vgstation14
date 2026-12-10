using Content.Shared._VG.Robotics;

namespace Content.Shared._VG.Movement;

/// <summary>
///     vg13 /obj/mecha relaymove(): a pilot's step keys drive the exosuit, which the server's <c>VgMechSystem</c> turns
///     or steps (<see cref="VgMechMoveEvent"/>); it then waits out step_in.
/// </summary>
public sealed partial class VgTileMovementSystem
{
    private void MechMove(EntityUid mech, VgTileMoverComponent tile, Direction dir, bool weightless)
    {
        // vg13 check_for_support(): in space it needs something next to it to push off.
        if (weightless && !CanPushOff(mech))
            return;

        var ev = new VgMechMoveEvent(dir);
        RaiseLocalEvent(mech, ref ev);
        if (ev.Delay is not { } delay)
            return;

        tile.NextMove = _timing.CurTime + delay;
        tile.LastMovement = _timing.CurTime;
        Dirty(mech, tile);
    }

    /// <summary>
    ///     A delay in vg13 deciseconds as the step timer takes it (rounded up to world ticks, then server ticks).
    /// </summary>
    public TimeSpan Deciseconds(float deciseconds)
    {
        return Quantize(TimeSpan.FromSeconds(deciseconds / 10));
    }

    /// <summary>BYOND dir = d: turns it to face that way.</summary>
    public void FaceTo(EntityUid uid, Direction dir)
    {
        Face(uid, Transform(uid), dir);
    }
}

/// <summary>
///     A pilot's step key for an exosuit. The handler turns or steps it and sets <see cref="Delay"/> when it did.
/// </summary>
[ByRefEvent]
public record struct VgMechMoveEvent(Direction Dir)
{
    public TimeSpan? Delay;
}
