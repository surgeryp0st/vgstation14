using System.Numerics;
using Content.Shared._VG.Popups;
using Content.Shared._VG.Random;
using Content.Shared._VG.Status;
using Content.Shared.Administration.Logs;
using Content.Shared.Buckle;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Damage;
using Content.Shared.Database;
using Content.Shared.Fluids.Components;
using Content.Shared.IdentityManagement;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Slippery;
using Content.Shared.Standing;
using Content.Shared.Throwing;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Timing;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;

namespace Content.Shared._VG.Slip;

/// <summary>
///     vg13 slipping (carbon ApplySlip(), CheckSlip() and Slip()) for vg mobs, called from a // VG hook at the top of
///     SS14's SlipperySystem.TrySlip. Server-only, as everything that moves a vg13 mob is (docs/_VG/port-decisions.md):
///     the slide after a slip is vg13's, tile steps (<see cref="VgSlideComponent"/>), and everyone, the one who slipped
///     included, gets the message and sound from the server.
/// </summary>
public sealed partial class VgSlipSystem : EntitySystem
{
    [Dependency] private ISharedAdminLogManager _adminLog = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedBuckleSystem _buckle = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private PullingSystem _pulling = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private StandingStateSystem _standing = default!;
    [Dependency] private ThrowingSystem _throwing = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private VgPopupSystem _popup = default!;
    [Dependency] private VgStatusSystem _status = default!;
    [Dependency] private Content.Shared._VG.Movement.VgTileMovementSystem _tile = default!;
    [Dependency] private Robust.Shared.Network.INetManager _net = default!;

    private const string Lube = "SpaceLube";
    private const int SaltSlip = 50;

    /// <summary>
    ///     vg13 lube: four more steps after the first, a decisecond apart (spawn(i) for i = 1 to 4).
    /// </summary>
    private static readonly TimeSpan LubeStepInterval = TimeSpan.FromSeconds(0.1);

    private const int LubeExtraSteps = 4;

    /// <summary>
    ///     Handles a slip for vg mobs. Returns false to leave everything else to SS14's slipping.
    /// </summary>
    public bool TrySlip(EntityUid source, SlipperyComponent slippery, EntityUid victim)
    {
        if (!HasComp<VgStatusComponent>(victim))
        {
            // vg13 CheckSlip() is FALSE for simple animals and borgs: only carbons (people, monkeys, aliens) slip.
            // SS14 mobs without hands stand in for simple animals; monkeys and xenos keep SS14's slipping.
            return HasComp<Content.Shared.Mobs.Components.MobStateComponent>(victim) &&
                   (!HasComp<Content.Shared.Hands.Components.HandsComponent>(victim) ||
                    HasComp<Content.Shared.Silicons.Borgs.Components.BorgChassisComponent>(victim));
        }

        // The server slips vg13 mobs; their clients don't move them.
        if (!_net.IsServer)
            return true;

        var (kind, stun, knockdown, what) = Describe(source);

        // vg13 CheckSlip(): on your feet, not strapped in, and running unless it slips walkers too.
        if (_standing.IsDown(victim) || _buckle.IsBuckled(victim))
            return true;

        var slipsWalkers = kind is VgSlipKind.Lube or VgSlipKind.Item;
        if (!slipsWalkers && TryComp<InputMoverComponent>(victim, out var mover) && !mover.Sprinting)
            return true;

        // A thrown banana peel doesn't slip anyone.
        var causing = new SlipCausingAttemptEvent();
        RaiseLocalEvent(source, ref causing);
        if (causing.Cancelled)
            return true;

        // Shoes that don't slip (and magboots) help with everything but lube.
        if (kind != VgSlipKind.Lube)
        {
            var attempt = new SlipAttemptEvent(source);
            RaiseLocalEvent(victim, attempt);
            if (attempt.NoSlip)
                return true;
        }

        var random = VgPredictedRandom.Create(_timing.CurTick, GetNetEntity(victim).Id, SaltSlip);
        if (kind == VgSlipKind.Ice && (HasComp<ThrownItemComponent>(victim) || HasComp<VgSlideComponent>(victim) || !random.Prob(15)))
            return true;

        Slip(victim, source, kind, stun, knockdown, what, slippery);
        return true;
    }

    /// <summary>
    ///     What kind of slip a slippery thing makes (water, lube, ice or a thing you step on).
    /// </summary>
    public VgSlipKind KindOf(EntityUid source)
    {
        return Describe(source).Kind;
    }

    /// <summary>
    ///     vg13 CheckSlip() with its defaults (a wet floor): on your feet, running, not strapped in, no grippy shoes.
    /// </summary>
    public bool CouldSlip(EntityUid victim)
    {
        if (_standing.IsDown(victim) || _buckle.IsBuckled(victim))
            return false;

        if (TryComp<InputMoverComponent>(victim, out var mover) && !mover.Sprinting)
            return false;

        var attempt = new SlipAttemptEvent(null);
        RaiseLocalEvent(victim, attempt);
        return !attempt.NoSlip;
    }

    /// <summary>
    ///     What kind of slip a slippery thing is, with vg13's stun and knockdown and what you slipped on.
    /// </summary>
    private (VgSlipKind Kind, float Stun, float Knockdown, string What) Describe(EntityUid source)
    {
        if (TryComp<VgSlipComponent>(source, out var slip))
        {
            return slip.Kind switch
            {
                VgSlipKind.Ice => (VgSlipKind.Ice, 4, 3, Loc.GetString("vg-slip-icy-floor")),
                VgSlipKind.Lube => (VgSlipKind.Lube, 5, 3, Loc.GetString("vg-slip-floor")),
                VgSlipKind.Water => (VgSlipKind.Water, 5, 3, Loc.GetString("vg-slip-wet-floor")),
                _ => (VgSlipKind.Item, slip.Stun, slip.Knockdown, Loc.GetString("vg-slip-thing", ("thing", source))),
            };
        }

        if (TryComp<PuddleComponent>(source, out var puddle))
        {
            var lube = _solutions.TryGetSolution(source, puddle.SolutionName, out _, out var solution)
                       && solution.GetTotalPrototypeQuantity(Lube) > 0;
            return lube
                ? (VgSlipKind.Lube, 5, 3, Loc.GetString("vg-slip-floor"))
                : (VgSlipKind.Water, 5, 3, Loc.GetString("vg-slip-wet-floor"));
        }

        // Anything else slippery slips like vg13's banana peel.
        return (VgSlipKind.Item, 2, 2, Loc.GetString("vg-slip-thing", ("thing", source)));
    }

    /// <summary>
    ///     vg13 Slip() and what each kind of slip does after.
    /// </summary>
    private void Slip(EntityUid victim, EntityUid source, VgSlipKind kind, float stun, float knockdown, string what, SlipperyComponent slippery)
    {
        // vg13 slide_dir = dir: the way the mob faces (its last step's).
        var direction = Transform(victim).LocalRotation.GetCardinalDir();

        // vg13 lube: step(src, slide_dir) comes before the slip.
        if (kind == VgSlipKind.Lube)
            _tile.Step(victim, direction, StepGlide(victim));

        // What SS14's slipping tells the slippery thing, for whatever listens.
        var slipped = new SlipEvent(victim);
        RaiseLocalEvent(source, ref slipped);

        if (TryComp<PullerComponent>(victim, out var puller) && puller.Pulling is { } pulled && TryComp<PullableComponent>(pulled, out var pullable))
            _pulling.TryStopPull(pulled, pullable, victim);

        _status.Stun(victim, stun);
        _status.Knockdown(victim, knockdown);

        _popup.Visible(victim,
            Loc.GetString("vg-slip-others", ("target", Identity.Entity(victim, EntityManager)), ("what", what)),
            Loc.GetString("vg-slip-self", ("what", what)),
            null);
        _audio.PlayPvs(slippery.SlipSound, victim);

        switch (kind)
        {
            // vg13 water: step(src, slide_dir) after the slip.
            case VgSlipKind.Water:
                _tile.Step(victim, direction, StepGlide(victim));
                break;
            // vg13 lube: four more steps a decisecond apart, and a bruise (take_organ_damage(2)).
            case VgSlipKind.Lube:
                StartSlide(victim, direction, LubeExtraSteps, LubeStepInterval, LubeStepInterval, ice: false);
                var bruise = new DamageSpecifier();
                bruise.DamageDict["Blunt"] = 2;
                _damageable.TryChangeDamage(victim, bruise, origin: source);
                break;
            // vg13 ice: once the step onto the ice is done (movement_delay()), slide on at movement_delay() * 4 a
            // step, each 10% slower, until a step lands off the ice.
            case VgSlipKind.Ice:
                var delay = StepGlide(victim);
                StartSlide(victim, direction, -1, delay, delay * 4, ice: true);
                break;
        }

        _adminLog.Add(LogType.Slip, LogImpact.Low, $"{ToPrettyString(victim):mob} slipped on {ToPrettyString(source):entity} ({kind})");
    }

    /// <summary>
    ///     vg13 movement_delay(): how long one of the mob's steps takes.
    /// </summary>
    private TimeSpan StepGlide(EntityUid uid)
    {
        var running = TryComp<InputMoverComponent>(uid, out var mover) && mover.Sprinting;
        return _tile.Delay(uid, running) ?? Content.Shared._VG.Movement.VgTileMovementSystem.TickLag;
    }

    private void StartSlide(EntityUid uid, Direction dir, int steps, TimeSpan first, TimeSpan interval, bool ice)
    {
        var slide = EnsureComp<VgSlideComponent>(uid);
        slide.Direction = dir;
        slide.Remaining = steps;
        slide.Interval = interval;
        slide.NextStep = _timing.CurTime + first;
        slide.Ice = ice;
        slide.Expected = Tile(uid);
    }

    private Vector2i? Tile(EntityUid uid)
    {
        var xform = Transform(uid);
        if (xform.GridUid is not { } grid || !TryComp<MapGridComponent>(grid, out var gridComp))
            return null;
        return _map.LocalToTile(grid, gridComp, xform.Coordinates);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (!_net.IsServer)
            return;

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<VgSlideComponent>();
        while (query.MoveNext(out var uid, out var slide))
        {
            if (now < slide.NextStep)
                continue;

            // Moved some other way (pulled, thrown) or strapped in (locked_to): the slide's over.
            if (Tile(uid) != slide.Expected || _buckle.IsBuckled(uid))
            {
                RemCompDeferred<VgSlideComponent>(uid);
                continue;
            }

            var moved = _tile.Step(uid, slide.Direction, slide.Interval);
            slide.Expected = Tile(uid);
            slide.NextStep = now + slide.Interval;

            if (slide.Ice)
            {
                // slide_speed *= 1.1, on until the tile slid onto has no ice.
                slide.Interval *= 1.1;
                if (!moved || !OnIce(uid))
                    RemCompDeferred<VgSlideComponent>(uid);
            }
            else if (!moved || --slide.Remaining <= 0)
            {
                RemCompDeferred<VgSlideComponent>(uid);
            }
        }
    }

    private bool OnIce(EntityUid uid)
    {
        var xform = Transform(uid);
        if (xform.GridUid is not { } grid || !TryComp<MapGridComponent>(grid, out var gridComp))
            return false;

        foreach (var ent in _map.GetAnchoredEntities(grid, gridComp, _map.LocalToTile(grid, gridComp, xform.Coordinates)))
        {
            if (TryComp<VgSlipComponent>(ent, out var slip) && slip.Kind == VgSlipKind.Ice)
                return true;
        }

        return false;
    }
}
