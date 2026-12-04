using Content.Server.Atmos.EntitySystems;
using Content.Shared._VG.Combat;
using Content.Shared._VG.Input;
using Content.Shared._VG.Popups;
using Content.Shared._VG.Status;
using Content.Shared.Atmos.Components;
using Content.Shared.Buckle;
using Content.Shared.Buckle.Components;
using Content.Shared.Cuffs;
using Content.Shared.Cuffs.Components;
using Content.Shared.DoAfter;
using Content.Shared.IdentityManagement;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Events;
using Content.Shared.Standing;
using Content.Shared.Stunnable;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Input.Binding;
using Robust.Shared.Player;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._VG.Combat;

/// <summary>
///     vg13 resist() (code/modules/mob/living/living.dm): the Resist hotkey and HUD button. In vg13's order: struggle
///     against a grab, get out of a chair (a minute's work if you're cuffed), break out of a locked or welded locker,
///     stop, drop and roll if you're on fire, otherwise work off your cuffs. Server only, like the rest of combat.
/// </summary>
public sealed class VgResistSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedBuckleSystem _buckle = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedCuffableSystem _cuffable = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private FlammableSystem _flammable = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private StandingStateSystem _standing = default!;
    [Dependency] private VgGrabSystem _grab = default!;
    [Dependency] private VgPopupSystem _popup = default!;
    [Dependency] private VgStatusSystem _status = default!;

    /// <summary>vg13 delayNextSpecial(10): a second between resists.</summary>
    private static readonly TimeSpan ResistDelay = TimeSpan.FromSeconds(1);

    /// <summary>vg13 resist() on a chair while restrained: do_after(1 MINUTES).</summary>
    private static readonly TimeSpan CuffedUnbuckleTime = TimeSpan.FromMinutes(1);

    private static readonly SoundSpecifier BodyFall = new SoundCollectionSpecifier("BodyFall");

    private readonly Dictionary<EntityUid, TimeSpan> _nextResist = new();

    /// <summary>Who is a minute into getting out of a chair while cuffed.</summary>
    private readonly HashSet<EntityUid> _unbuckling = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<BuckleComponent, VgResistUnbuckleDoAfterEvent>(OnUnbuckleDoAfter);

        CommandBinds.Builder
            .Bind(VgKeyFunctions.VgResist, InputCmdHandler.FromDelegate(OnResistKey, handle: false, outsidePrediction: false))
            .Register<VgResistSystem>();
    }

    public override void Shutdown()
    {
        base.Shutdown();
        CommandBinds.Unregister<VgResistSystem>();
    }

    private void OnResistKey(ICommonSession? session)
    {
        if (session?.AttachedEntity is { } uid)
            Resist(uid);
    }

    /// <summary>vg13 resist().</summary>
    public void Resist(EntityUid uid)
    {
        if (!_mobState.IsAlive(uid))
            return;

        var now = _timing.CurTime;
        if (_nextResist.TryGetValue(uid, out var next) && now < next)
            return;
        _nextResist[uid] = now + ResistDelay;

        var restrained = _cuffable.IsCuffed(uid);
        var canMove = !HasComp<StunnedComponent>(uid) && !_standing.IsDown(uid);

        // Grabs (and SS14's pulls, which a passive grab is), while you can move and aren't cuffed.
        if (canMove && !restrained && _grab.Resist(uid))
            _popup.Visible(uid, Loc.GetString("vg-resist-resists", ("user", Identity.Entity(uid, EntityManager))), null, null);

        // Out of a chair.
        if (TryComp<BuckleComponent>(uid, out var buckle) && buckle.BuckledTo != null && !HasComp<Content.Shared.Bed.Sleep.SleepingComponent>(uid))
        {
            if (!restrained)
            {
                _buckle.TryUnbuckle(uid, uid, buckle);
            }
            else if (!_unbuckling.Contains(uid))
            {
                _popup.Visible(uid,
                    Loc.GetString("vg-resist-unbuckle-start", ("user", Identity.Entity(uid, EntityManager))),
                    Loc.GetString("vg-resist-unbuckle-start-self"), null, Content.Shared.Popups.PopupType.Medium);
                _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, uid, CuffedUnbuckleTime,
                    new VgResistUnbuckleDoAfterEvent(), uid, uid)
                {
                    BreakOnMove = true,
                    BreakOnDamage = false,
                    NeedHand = false,
                    RequireCanInteract = false,
                }, out _);
                _unbuckling.Add(uid);
            }
        }

        // Out of a locked or welded locker: SS14's breaking out, as moving inside does.
        if (_container.TryGetContainingContainer((uid, null), out var container))
        {
            var ev = new ContainerRelayMovementEntityEvent(uid);
            RaiseLocalEvent(container.Owner, ref ev);
        }

        // Stop, drop and roll.
        if (TryComp<FlammableComponent>(uid, out var flammable) && flammable.OnFire && canMove)
        {
            _status.Knockdown(uid, 5);
            _status.Stun(uid, 5);
            _audio.PlayPvs(BodyFall, uid);
            _popup.Visible(uid,
                Loc.GetString("vg-resist-roll", ("user", Identity.Entity(uid, EntityManager))),
                Loc.GetString("vg-resist-roll-self"), null);
            var roll = EnsureComp<VgFireRollComponent>(uid);
            roll.End = now + TimeSpan.FromSeconds(flammable.FireStacks + 7);
            roll.NextTurn = now + TimeSpan.FromSeconds(1);
            return;
        }

        // Work the cuffs off.
        if (restrained)
            _cuffable.TryUncuff(uid, uid);
    }

    private void OnUnbuckleDoAfter(Entity<BuckleComponent> ent, ref VgResistUnbuckleDoAfterEvent args)
    {
        _unbuckling.Remove(ent);
        if (args.Cancelled)
        {
            _popup.Visible(ent, null, Loc.GetString("vg-resist-unbuckle-interrupted"), null);
            return;
        }

        if (args.Handled || ent.Comp.BuckledTo == null)
            return;

        args.Handled = true;
        _popup.Visible(ent,
            Loc.GetString("vg-resist-unbuckle-done", ("user", Identity.Entity(ent, EntityManager))),
            Loc.GetString("vg-resist-unbuckle-done-self"), null);
        _buckle.Unbuckle((ent.Owner, ent.Comp), ent.Owner);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<VgFireRollComponent>();
        while (query.MoveNext(out var uid, out var roll))
        {
            if (now >= roll.End)
            {
                RemCompDeferred<VgFireRollComponent>(uid);
                if (TryComp<FlammableComponent>(uid, out var flammable) && flammable.OnFire)
                {
                    flammable.FireStacks = 0;
                    _flammable.Extinguish(uid, flammable);
                    _popup.Visible(uid,
                        Loc.GetString("vg-resist-roll-done", ("user", Identity.Entity(uid, EntityManager))),
                        Loc.GetString("vg-resist-roll-done-self"), null, Content.Shared.Popups.PopupType.Medium);
                }
                continue;
            }

            // Rolling: a quarter turn either way every second.
            if (now < roll.NextTurn)
                continue;
            roll.NextTurn = now + TimeSpan.FromSeconds(1);
            var xform = Transform(uid);
            _transform.SetLocalRotation(uid, xform.LocalRotation + Angle.FromDegrees(_random.Prob(0.5f) ? 90 : -90), xform);
        }
    }

}

/// <summary>vg13 stop, drop and roll in progress: put out when it ends.</summary>
[RegisterComponent]
public sealed partial class VgFireRollComponent : Component
{
    public TimeSpan End;
    public TimeSpan NextTurn;
}
