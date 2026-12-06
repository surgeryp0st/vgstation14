using Content.Shared._VG.Body;
using Content.Shared._VG.Combat;
using Content.Shared._VG.Life;
using Content.Shared._VG.Random;
using Content.Shared._VG.Slip;
using Content.Shared._VG.Status;
using Content.Shared.Bed.Sleep;
using Content.Shared.Buckle.Components;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Popups;
using Content.Shared.Slippery;
using Content.Shared.Stunnable;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Shared._VG.Movement;

/// <summary>
///     vg13 lying down: a mob on the floor can't walk (update_canmove()), it crawls. A human crawls by clicking a floor
///     tile next to it (human attempt_crawling(), checked first thing in ClickOn()): a step onto that tile gliding over
///     2 deciseconds, with the next move held back as long. The sixth crawl in a row (the count resets every other
///     Life() tick) tires it out: that crawl takes round(1 + base_movement_tally / 10) * 3 seconds. Crawling needs a
///     usable arm or leg, and not being unconscious, stunned, paralysed, pulled, grabbed or buckled. Puddles make
///     hands slip: 20% on water, 75% on lube. Tables and everything else dense hold a crawler back as they would anyone
///     (SS14 lets lying mobs slide under tables; <see cref="MoverMask"/>).
/// </summary>
public sealed partial class VgTileMovementSystem
{
    [Dependency] private VgSlipSystem _vgSlip = default!;
    [Dependency] private VgStatusSystem _vgStatus = default!;

    private static readonly TimeSpan CrawlDelay = TimeSpan.FromSeconds(0.2);
    private const int MaxCrawlsBeforeFatigue = 6;
    private const int SaltCrawl = 61;

    private void InitializeCrawl()
    {
        SubscribeLocalEvent<VgTileMoverComponent, VgLifeTickEvent>(OnCrawlLifeTick);
    }

    /// <summary>
    ///     vg13 Life(): if (life_tick % 2) crawlcounter = 1.
    /// </summary>
    private void OnCrawlLifeTick(Entity<VgTileMoverComponent> ent, ref VgLifeTickEvent args)
    {
        if (args.LifeTick % 2 != 0)
            ent.Comp.CrawlCounter = 1;
    }

    /// <summary>
    ///     vg13 update_canmove(): lying on the floor (and not strapped into something), a mob can't walk.
    /// </summary>
    public bool LyingDown(EntityUid uid)
    {
        return _standing.IsDown(uid) && !(TryComp<BuckleComponent>(uid, out var buckle) && buckle.Buckled);
    }

    /// <summary>
    ///     vg13 human attempt_crawling(): a click on a floor tile next to a lying human crawls it there. Returns whether
    ///     the click was a crawl (then nothing else happens with it). The client only says whether it would be; the
    ///     server crawls.
    /// </summary>
    public bool TryCrawl(EntityUid user, EntityCoordinates clicked)
    {
        if (!TryComp<VgTileMoverComponent>(user, out var tile) || !TryComp<VgBodyComponent>(user, out var body) ||
            !LyingDown(user))
        {
            return false;
        }

        var xform = Transform(user);
        if (xform.GridUid is not { } gridUid || xform.ParentUid != gridUid || !TryComp<MapGridComponent>(gridUid, out var grid))
            return false;

        // isfloor(target), isfloor(get_turf(src)) and Adjacent(target).
        var here = _map.LocalToTile(gridUid, grid, xform.Coordinates);
        var to = _map.LocalToTile(gridUid, grid, _transform.WithEntityId(clicked, gridUid));
        var reach = to - here;
        if (reach == Vector2i.Zero || Math.Abs(reach.X) > 1 || Math.Abs(reach.Y) > 1 ||
            !_map.TryGetTileRef(gridUid, grid, to, out var toTile) || toTile.Tile.IsEmpty)
        {
            return false;
        }

        if (_mobState.IsIncapacitated(user) || HasComp<SleepingComponent>(user) || HasComp<StunnedComponent>(user) ||
            _vgStatus.IsParalysed(user) || !CanCrawl(body) ||
            TryComp<PullableComponent>(user, out var pullable) && pullable.BeingPulled ||
            HasComp<VgGrabbedComponent>(user) || _timing.CurTime < tile.NextMove)
        {
            return false;
        }

        // The rest is the server's: the client just keeps the click from doing anything else.
        if (_net.IsClient)
            return true;

        var delay = CrawlDelay;
        if (tile.CrawlCounter >= MaxCrawlsBeforeFatigue)
        {
            var tired = VgPredictedRandom.Create(_timing.CurTick, GetNetEntity(user).Id, SaltCrawl);
            if (tired.Prob(10))
                _vgPopup.Self(user, Loc.GetString("vg-crawl-tired"), null, PopupType.SmallCaution);
            delay = TimeSpan.FromSeconds(MathF.Floor(1 + BaseMovementTally(user) / 10) * 3);
            tile.CrawlCounter = 1;
        }
        else
        {
            tile.CrawlCounter++;
        }

        // Hands slip on what's spilt there.
        _candidates.Clear();
        _lookup.GetLocalEntitiesIntersecting(gridUid, to, _candidates, gridComp: grid);
        foreach (var ent in _candidates)
        {
            if (!HasComp<SlipperyComponent>(ent))
                continue;

            var kind = _vgSlip.KindOf(ent);
            var chance = kind switch
            {
                VgSlipKind.Water => 20f,
                VgSlipKind.Lube => 75f,
                _ => 0f,
            };
            if (chance <= 0)
                continue;

            var random = VgPredictedRandom.Create(_timing.CurTick, GetNetEntity(user).Id, GetNetEntity(ent).Id, SaltCrawl);
            if (!random.Prob(chance))
                continue;

            _vgPopup.Self(user, Loc.GetString(kind == VgSlipKind.Lube ? "vg-crawl-slip-lube" : "vg-crawl-slip-water"),
                null, PopupType.SmallCaution);
            return true;
        }

        var dir = new System.Numerics.Vector2(reach.X, reach.Y).GetDir();
        Step(user, dir, delay);

        // delayNextMove(crawldelay, additive = 1).
        tile.NextMove = (tile.NextMove > _timing.CurTime ? tile.NextMove : _timing.CurTime) + delay;
        Dirty(user, tile);
        return true;
    }

    /// <summary>
    ///     vg13 check_crawl_ability(): an arm or a leg that works.
    /// </summary>
    private static bool CanCrawl(VgBodyComponent body)
    {
        foreach (var limb in body.Limbs.Values)
        {
            if ((limb.BodyPart & (VgBodyParts.Arms | VgBodyParts.Legs)) != 0 && limb.IsUsable)
                return true;
        }

        return false;
    }

    /// <summary>
    ///     vg13 base_movement_tally(): the walk or run tally (a drowsy runner's worse), and 7 more holding a grab.
    /// </summary>
    private float BaseMovementTally(EntityUid uid)
    {
        var running = TryComp<InputMoverComponent>(uid, out var mover) && mover.Sprinting;
        var tally = running ? 1f : 4f;
        if (running && TryComp<VgStatusComponent>(uid, out var status) && status.Drowsiness > 0)
            tally += 6;
        if (HasComp<VgGrabberComponent>(uid))
            tally += 7;
        return tally;
    }

    /// <summary>
    ///     The mover's collision mask for vg13 density: SS14 takes the table layer out of a lying mob's fixtures so it
    ///     slides under tables, but in vg13 a mob on the floor is held back by tables like anyone.
    /// </summary>
    private int MoverMask(EntityUid mover, int mask)
    {
        if (TryComp<Content.Shared.Standing.StandingStateComponent>(mover, out var standing) &&
            standing.ChangedFixtures.Count > 0 && HasComp<VgTileMoverComponent>(mover))
        {
            mask |= Content.Shared.Standing.StandingStateSystem.StandingCollisionLayer;
        }

        return mask;
    }

    private int MoverMask(EntityUid mover, string fixtureId, int mask)
    {
        // Read-only access to the component: copy the list out before calling into it (RA0002).
        if (TryComp<Content.Shared.Standing.StandingStateComponent>(mover, out var standing) &&
            standing.ChangedFixtures is var changed && changed.Contains(fixtureId) && HasComp<VgTileMoverComponent>(mover))
        {
            mask |= Content.Shared.Standing.StandingStateSystem.StandingCollisionLayer;
        }

        return mask;
    }
}
