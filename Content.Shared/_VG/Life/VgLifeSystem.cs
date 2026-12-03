using Content.Shared._VG.Medical;
using Robust.Shared.Containers;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Shared._VG.Life;

public sealed partial class VgLifeSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private ISharedPlayerManager _player = default!;
    [Dependency] private SharedContainerSystem _containers = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<VgLifeComponent, MapInitEvent>(OnMapInit);
    }

    private void OnMapInit(Entity<VgLifeComponent> ent, ref MapInitEvent args)
    {
        ent.Comp.NextTick = _timing.CurTime + ent.Comp.Interval;
        Dirty(ent);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<VgLifeComponent>();
        while (query.MoveNext(out var uid, out var life))
        {
            if (now < life.NextTick)
                continue;

            // The client only predicts its own mob; everything else waits for the server.
            if (_net.IsClient && _player.LocalEntity != uid)
                continue;

            life.NextTick += life.Interval;
            RunTick((uid, life));
        }
    }

    /// <summary>
    ///     vg13 in_stasis: inside a closed stasis bag (its contents are only inside while it's closed).
    /// </summary>
    public bool InStasis(EntityUid uid)
    {
        return _containers.TryGetContainingContainer(uid, out var container) &&
               HasComp<VgStasisBagComponent>(container.Owner);
    }

    /// <summary>
    ///     Runs one Life() tick now, without moving the schedule (the debug verbs use this).
    /// </summary>
    public void RunTick(Entity<VgLifeComponent> ent)
    {
        ent.Comp.LifeTick++;
        Dirty(ent);

        var ev = new VgLifeTickEvent(ent.Comp.LifeTick, InStasis(ent));
        try
        {
            RaiseLocalEvent(ent, ref ev);
        }
        catch (Exception e)
        {
            // One mob's broken tick shouldn't take the server down; log it whole so it can be fixed.
            Log.Error($"Life() tick {ent.Comp.LifeTick} of {ToPrettyString(ent)} threw: {e}");
        }
    }
}
