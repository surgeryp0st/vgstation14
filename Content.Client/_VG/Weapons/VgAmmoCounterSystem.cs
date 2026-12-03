using Content.Client.Weapons.Ranged.Systems;
using Content.Shared.Hands.EntitySystems;
using Content.Client.Weapons.Ranged.Components;
using Robust.Client.Player;
using Robust.Shared.Timing;

namespace Content.Client._VG.Weapons;

/// <summary>
///     Keeps the ammo counters of the guns in the local player's hands up to date. Shots, reloads and cycling run on
///     the server only (no combat prediction), and SS14 refreshed most counters from the client's own predicted shot,
///     so they'd stay stuck on the old count. Each gun's counter is redrawn when its state, or that of what's inside
///     it (a magazine, a chambered round), changed since it was last drawn.
/// </summary>
public sealed class VgAmmoCounterSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private GunSystem _gun = default!;
    [Dependency] private SharedHandsSystem _hands = default!;

    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(0.1);

    private TimeSpan _next;
    private readonly Dictionary<EntityUid, GameTick> _drawn = new();
    private readonly HashSet<EntityUid> _held = new();

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        if (_timing.RealTime < _next)
            return;

        _next = _timing.RealTime + Interval;
        _held.Clear();
        if (_player.LocalEntity is not { } local)
        {
            _drawn.Clear();
            return;
        }

        foreach (var held in _hands.EnumerateHeld(local))
        {
            if (!HasComp<AmmoCounterComponent>(held))
                continue;

            _held.Add(held);
            var changed = LastChange(held);
            if (_drawn.TryGetValue(held, out var drawn) && drawn == changed)
                continue;

            _drawn[held] = changed;
            _gun.VgRefreshAmmoCount(held);
        }

        foreach (var uid in new List<EntityUid>(_drawn.Keys))
        {
            if (!_held.Contains(uid))
                _drawn.Remove(uid);
        }
    }

    /// <summary>
    ///     The last tick the gun or anything in it changed.
    /// </summary>
    private GameTick LastChange(EntityUid uid)
    {
        var tick = MetaData(uid).EntityLastModifiedTick;
        if (!TryComp<Robust.Shared.Containers.ContainerManagerComponent>(uid, out var containers))
            return tick;

        foreach (var container in containers.Containers.Values)
        {
            foreach (var inside in container.ContainedEntities)
            {
                var insideTick = LastChange(inside);
                if (insideTick > tick)
                    tick = insideTick;
            }
        }

        return tick;
    }
}
