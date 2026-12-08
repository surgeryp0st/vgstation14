// SPDX-License-Identifier: AGPL-3.0-or-later
using Content.Shared._VG.Combat;
using Content.Shared._VG.Popups;
using Content.Shared.Bed.Sleep;
using Content.Shared.Buckle.Components;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Placeable;
using Content.Shared.Standing;
using Content.Shared.Storage.Components;
using Content.Shared.Stunnable;
using Robust.Shared.Containers;
using Robust.Shared.Network;
using Robust.Shared.Timing;

namespace Content.Shared._VG.Movement;

/// <summary>
///     vg13 lay_down() and update_canmove() for vg mobs: the rest button (SS14's lie-down key) lies you down or gets
///     you up at once, with a message; a resting mob stays down until it gets up, whatever stood it up before. Lying
///     down for any reason (resting, knocked down, asleep) drops what's in your hands and lets go of what you pull,
///     and a lying mob can't walk, only crawl (<see cref="VgTileMovementSystem.LyingDown"/>). In a crate there's no
///     room to get up. Server-side, like everything that moves things.
/// </summary>
public sealed class VgRestSystem : EntitySystem
{
    [Dependency] private INetManager _net = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private PullingSystem _pulling = default!;
    [Dependency] private StandingStateSystem _standing = default!;
    [Dependency] private VgPopupSystem _vgPopup = default!;

    /// <summary>vg13 rest_action(): delayNextMove(1).</summary>
    private static readonly TimeSpan RestMoveDelay = TimeSpan.FromSeconds(0.1);

    public override void Initialize()
    {
        SubscribeLocalEvent<VgRestingComponent, StandAttemptEvent>(OnStandAttempt);
        SubscribeLocalEvent<VgIntentComponent, DownedEvent>(OnDowned);
    }

    /// <summary>Whether <paramref name="uid"/> rests the vg13 way, so SS14's lie-down key is this instead.</summary>
    public bool Handles(EntityUid uid) => HasComp<VgIntentComponent>(uid) && HasComp<StandingStateComponent>(uid);

    public bool Resting(EntityUid uid) => HasComp<VgRestingComponent>(uid);

    private void OnStandAttempt(Entity<VgRestingComponent> ent, ref StandAttemptEvent args)
    {
        args.Cancel();
    }

    /// <summary>vg13 update_canmove(): lying, you stop pulling and drop what you hold (not strapped into something,
    /// which decides itself whether you lie).</summary>
    private void OnDowned(Entity<VgIntentComponent> ent, ref DownedEvent args)
    {
        if (_net.IsClient || TryComp<BuckleComponent>(ent, out var buckle) && buckle.Buckled)
            return;
        if (TryComp<PullerComponent>(ent, out var puller) && puller.Pulling is { } pulled
            && TryComp<PullableComponent>(pulled, out var pullable))
            _pulling.TryStopPull(pulled, pullable, ent);
        if (!TryComp<HandsComponent>(ent, out var hands))
            return;
        foreach (var held in System.Linq.Enumerable.ToList(_hands.EnumerateHeld((ent, hands))))
        {
            _hands.TryDrop((ent, hands), held, checkActionBlocker: false);
        }
    }

    /// <summary>vg13 lay_down(): rest, or get up.</summary>
    public void ToggleRest(EntityUid uid)
    {
        if (_net.IsClient || !Handles(uid) || _mobState.IsDead(uid))
            return;
        var mover = CompOrNull<VgTileMoverComponent>(uid);
        if (mover != null && _timing.CurTime < mover.NextMove)
            return;

        var resting = Resting(uid);
        // vg13: "There isn't enough room to get up. Open the crate first!"
        if (resting && _containers.TryGetContainingContainer(uid, out var container)
            && HasComp<EntityStorageComponent>(container.Owner) && HasComp<PlaceableSurfaceComponent>(container.Owner))
        {
            _vgPopup.Self(uid, Loc.GetString("vg-rest-crate", ("crate", container.Owner)), null);
            return;
        }

        if (mover != null)
        {
            mover.NextMove = _timing.CurTime + RestMoveDelay;
            Dirty(uid, mover);
        }

        if (resting)
        {
            RemComp<VgRestingComponent>(uid);
            // Up at once, unless something else keeps you down.
            if (!HasComp<KnockedDownComponent>(uid) && !HasComp<SleepingComponent>(uid))
                _standing.Stand(uid);
        }
        else
        {
            AddComp<VgRestingComponent>(uid);
            _standing.Down(uid);
        }
        _vgPopup.Self(uid, Loc.GetString(resting ? "vg-rest-getting-up" : "vg-rest-resting"), null);
    }
}
