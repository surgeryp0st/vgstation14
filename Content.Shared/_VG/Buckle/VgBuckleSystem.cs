using Content.Shared._VG.Chat;
using Content.Shared._VG.Movement;
using Content.Shared._VG.Popups;
using Content.Shared.ActionBlocker;
using Content.Shared.Buckle;
using Content.Shared.Buckle.Components;
using Content.Shared.Cuffs;
using Content.Shared.Cuffs.Components;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Popups;
using Content.Shared.Stunnable;
using Content.Shared.Verbs;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map.Components;
using Robust.Shared.Network;

namespace Content.Shared._VG.Buckle;

/// <summary>
///     vg13 buckling (code/game/objects/structures/stool_bed_chair_nest/bed.dm, chairs.dm) on SS14's buckle and strap
///     components: someone is buckled into a chair or bed they're already on (buckle_mob(): M.loc == src.loc), by
///     alt-clicking it or dragging them onto it; a click on it with an empty hand lets whoever's in it out
///     (manual_unbuckle()). vg13's messages and sounds. The rules run on the server; the client only knows that vg13
///     handles the click.
/// </summary>
public sealed partial class VgBuckleSystem : EntitySystem
{
    [Dependency] private INetManager _net = default!;
    [Dependency] private SharedBuckleSystem _buckle = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private VgTileMovementSystem _tile = default!;
    [Dependency] private VgPopupSystem _popup = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedCuffableSystem _cuffable = default!;
    [Dependency] private PullingSystem _pulling = default!;
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private Content.Shared._VG.Status.VgStatusSystem _status = default!;
    [Dependency] private Robust.Shared.Timing.IGameTiming _timing = default!;

    /// <summary>vg13: an anaemic collapses getting up at most once in 30 SECONDS.</summary>
    private static readonly TimeSpan AnemiaCooldown = TimeSpan.FromSeconds(30);

    /// <summary>vg13 sound/misc/buckle_click.ogg and buckle_unclick.ogg, at volume 50.</summary>
    private static readonly SoundSpecifier ClickSound = new SoundPathSpecifier("/Audio/_VG/Effects/buckle_click.ogg",
        AudioParams.Default.WithVolume(SharedAudioSystem.GainToVolume(0.5f)).WithVariation(0.1f));

    private static readonly SoundSpecifier UnclickSound = new SoundPathSpecifier("/Audio/_VG/Misc/buckle_unclick.ogg",
        AudioParams.Default.WithVolume(SharedAudioSystem.GainToVolume(0.5f)).WithVariation(0.1f));

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<VgBedComponent, GetVerbsEvent<AlternativeVerb>>(OnAltVerbs);
        SubscribeLocalEvent<VgBedComponent, VgRelayFaceEvent>(OnRelayFace);
        SubscribeLocalEvent<VgBedComponent, VgDeconstructedEvent>(OnDeconstructed);
    }

    /// <summary>
    ///     Whether vg13's rules decide what <paramref name="user"/> does with this strap: a vg13 mob at a vg13 bed or
    ///     chair. Vehicles, tables and the rest keep SS14's.
    /// </summary>
    public bool Handles(EntityUid strap, EntityUid user)
    {
        return HasComp<VgBedComponent>(strap) && HasComp<VgTileMoverComponent>(user);
    }

    /// <summary>
    ///     Whether SS14's ways of unbuckling someone by clicking on them (rather than on what they're buckled to) are
    ///     off: vg13 has none.
    /// </summary>
    public bool HandlesBuckled(Entity<BuckleComponent> buckled, EntityUid user)
    {
        return buckled.Comp.BuckledTo is { } strap && Handles(strap, user);
    }

    /// <summary>
    ///     The sound of buckling or unbuckling at a vg13 bed, to everyone. Returns false for other straps (SS14 plays
    ///     its own).
    /// </summary>
    public bool PlaySound(EntityUid strap, bool buckle)
    {
        if (!HasComp<VgBedComponent>(strap))
            return false;

        if (_net.IsServer)
            _audio.PlayPvs(buckle ? ClickSound : UnclickSound, strap);
        return true;
    }

    /// <summary>
    ///     vg13 /obj/structure/bed/attack_hand(): manual_unbuckle(). Returns whether there was anyone to unbuckle (the
    ///     click is used up).
    /// </summary>
    public bool AttackHand(Entity<StrapComponent> strap, EntityUid user)
    {
        if (strap.Comp.BuckledEntities.Count == 0)
            return false;

        if (_net.IsServer)
            ManualUnbuckle(strap, user);
        return true;
    }

    /// <summary>
    ///     vg13 manual_unbuckle(user): lets the first one buckled in out.
    /// </summary>
    public bool ManualUnbuckle(Entity<StrapComponent> strap, EntityUid user, bool resisting = false)
    {
        if (HasComp<StunnedComponent>(user))
            return false;

        if (!resisting && TryComp<CuffableComponent>(user, out var cuffs) && _cuffable.IsCuffed((user, cuffs)))
        {
            _popup.Self(user, Loc.GetString("vg-buckle-uncuff-first"), null, PopupType.SmallCaution);
            return false;
        }

        if (_tile.Tiny(user))
        {
            _popup.Self(user, Loc.GetString("vg-buckle-too-small"), null, PopupType.SmallCaution);
            return false;
        }

        EntityUid? first = null;
        foreach (var buckled in strap.Comp.BuckledEntities)
        {
            first = buckled;
            break;
        }

        if (first is not { } mob || !TryComp<BuckleComponent>(mob, out var buckle))
            return false;

        _buckle.Unbuckle((mob, buckle), user);
        if (buckle.BuckledTo != null)
        {
            // vg13: unlock_atom() failed (glue): delayNextAttack(8) and a struggle in vain.
            if (_net.IsServer && HasComp<Content.Shared._VG.Glue.VgGluedComponent>(strap))
            {
                EntityManager.System<Content.Shared._VG.Combat.VgCombatSystem>().DelayNextAttack(user, TimeSpan.FromSeconds(0.8));
                var struggle = mob != user
                    ? Loc.GetString("vg-glue-struggle-other", ("user", Identity.Entity(user, EntityManager)),
                        ("target", Identity.Entity(mob, EntityManager)), ("strap", strap.Owner))
                    : Loc.GetString("vg-glue-struggle", ("user", Identity.Entity(user, EntityManager)), ("strap", strap.Owner));
                _popup.Visible(mob, struggle, struggle, null, PopupType.SmallCaution);
            }

            return false;
        }

        if (mob != user)
        {
            _popup.Visible(mob,
                VgChatFormat.Wrap("vg-buckle-unbuckled-by", ("target", Identity.Entity(mob, EntityManager)), ("user", Identity.Entity(user, EntityManager))),
                Loc.GetString("vg-buckle-unbuckled-by-self", ("strap", strap.Owner), ("user", Identity.Entity(user, EntityManager))),
                null, PopupType.Small);
        }
        else
        {
            _popup.Visible(mob,
                VgChatFormat.Wrap("vg-buckle-unbuckled", ("target", Identity.Entity(mob, EntityManager))),
                Loc.GetString("vg-buckle-unbuckled-self", ("strap", strap.Owner)),
                null, PopupType.Small);

            // vg13: an anaemic human who gets themselves up falls asleep on the spot.
            if (HasComp<Content.Shared._VG.Body.VgBodyComponent>(mob) &&
                TryComp<Content.Shared._VG.Preferences.VgHandicapsComponent>(mob, out var handicaps) &&
                handicaps.Has(Content.Shared._VG.Preferences.VgDisability.Anemia) &&
                _timing.CurTime - handicaps.LastAnemia > AnemiaCooldown)
            {
                _status.AddSleeping(mob, 2);
                _popup.Visible(mob,
                    VgChatFormat.Wrap("vg-buckle-anemia", ("target", Identity.Entity(mob, EntityManager))),
                    Loc.GetString("vg-buckle-anemia-self"), null, PopupType.MediumCaution);
                handicaps.LastAnemia = _timing.CurTime;
            }
        }

        return true;
    }

    /// <summary>
    ///     vg13 /obj/structure/bed/chair/relayface(): a chair that turns while fastened down (all but pews) turns the
    ///     way whoever sits in it faces, unless they're incapacitated.
    /// </summary>
    private void OnRelayFace(Entity<VgBedComponent> ent, ref VgRelayFaceEvent args)
    {
        if (!ent.Comp.Chair || !ent.Comp.RotatesAnchored || _mobState.IsIncapacitated(args.User) ||
            HasComp<StunnedComponent>(args.User) || HasComp<KnockedDownComponent>(args.User) ||
            TryComp<CuffableComponent>(args.User, out var cuffs) && _cuffable.IsCuffed((args.User, cuffs)))
        {
            return;
        }

        _transform.SetLocalRotation(ent, args.Dir.ToAngle());
        args.Handled = true;
    }

    /// <summary>
    ///     vg13 /obj/structure/bed/chair/attackby() with a wrench: everyone in the chair slips out of it, stunned.
    /// </summary>
    private void OnDeconstructed(Entity<VgBedComponent> ent, ref VgDeconstructedEvent args)
    {
        if (!ent.Comp.Chair || !TryComp<StrapComponent>(ent, out var strap))
            return;

        var buckled = strap.BuckledEntities;
        foreach (var mob in new List<EntityUid>(buckled))
        {
            if (!HasComp<MobStateComponent>(mob) || !TryComp<BuckleComponent>(mob, out var buckle))
                continue;

            var message = VgChatFormat.Wrap("vg-buckle-slips", ("target", Identity.Entity(mob, EntityManager)));
            _popup.Visible(ent, message, message, null, PopupType.MediumCaution);
            _buckle.Unbuckle((mob, buckle), null);
            _status.Stun(mob, 2);
        }
    }

    /// <summary>
    ///     vg13 MouseDropTo(): buckle_mob() for a bed, buckle_chair() for a chair. Server-side.
    /// </summary>
    public void MouseDrop(Entity<StrapComponent> strap, EntityUid dragged, EntityUid user)
    {
        if (_net.IsClient || !TryComp<VgBedComponent>(strap, out var bed))
            return;

        if (bed.Chair)
            BuckleChair((strap, strap.Comp, bed), dragged, user, bed.BuckleRange);
        else
            BuckleMob((strap, strap.Comp, bed), dragged, user);
    }

    /// <summary>
    ///     vg13 AltClick(): yourself, into the bed you're on; into a chair only standing on it.
    /// </summary>
    public void AltClick(Entity<StrapComponent> strap, EntityUid user)
    {
        if (_net.IsClient || !TryComp<VgBedComponent>(strap, out var bed))
            return;

        if (bed.Chair)
            BuckleChair((strap, strap.Comp, bed), user, user, 0);
        else
            BuckleMob((strap, strap.Comp, bed), user, user);
    }

    /// <summary>
    ///     vg13's Buckle In/Out verb: out if you're in it; in if you're within its buckle_range.
    /// </summary>
    public void BuckleInOut(Entity<StrapComponent> strap, EntityUid user)
    {
        if (_net.IsClient || !TryComp<VgBedComponent>(strap, out var bed))
            return;

        // Read-only access to the component: copy the set out before calling into it (RA0002).
        var inIt = strap.Comp.BuckledEntities;
        if (inIt.Contains(user))
        {
            ManualUnbuckle(strap, user);
            return;
        }

        if (TileDistance(strap, user) > bed.BuckleRange)
        {
            _popup.Self(user, Loc.GetString("vg-buckle-too-far"), null, PopupType.SmallCaution);
            return;
        }

        BuckleMob((strap, strap.Comp, bed), user, user);
    }

    /// <summary>
    ///     vg13 buckle_chair(M, user, override_buckle_range).
    /// </summary>
    private void BuckleChair(Entity<StrapComponent, VgBedComponent> strap, EntityUid mob, EntityUid user, int range)
    {
        if (!HasComp<MobStateComponent>(mob))
            return;

        if (user != mob && (!_interaction.InRangeUnobstructed(user, mob) || !_interaction.InRangeUnobstructed(user, strap.Owner)))
            return;

        if (TileDistance(strap, user) > range)
            return;

        BuckleMob(strap, mob, user);
    }

    /// <summary>
    ///     vg13 buckle_mob(M, user).
    /// </summary>
    private void BuckleMob(Entity<StrapComponent, VgBedComponent> strap, EntityUid mob, EntityUid user)
    {
        if (!_interaction.InRangeUnobstructed(user, strap.Owner) || _mobState.IsIncapacitated(user) || !_blocker.CanInteract(user, strap))
            return;

        // The one buckled in is already on it.
        if (!HasComp<MobStateComponent>(mob) || !TryComp<BuckleComponent>(mob, out var buckle) || buckle.Buckled ||
            TileDistance(strap, mob) != 0)
        {
            return;
        }

        if (user != mob && !_interaction.InRangeUnobstructed(user, mob))
            return;

        if (strap.Comp1.BuckledEntities.Count > 0)
        {
            _popup.Self(user, Loc.GetString("vg-buckle-occupied", ("strap", strap.Owner)), null, PopupType.SmallCaution);
            return;
        }

        if (_tile.Tiny(user))
        {
            _popup.Self(user, Loc.GetString("vg-buckle-too-small"), null, PopupType.SmallCaution);
            return;
        }

        if (_tile.Tiny(mob))
        {
            _popup.Self(user, Loc.GetString("vg-buckle-target-too-small", ("target", mob)), null, PopupType.SmallCaution);
            return;
        }

        var puller = CompOrNull<PullableComponent>(mob)?.Puller;
        if (!_buckle.TryBuckle(mob, user, strap, buckle, popup: false))
            return;

        if (mob == user)
        {
            _popup.Visible(mob,
                VgChatFormat.Wrap("vg-buckle-buckles-in", ("target", Identity.Entity(mob, EntityManager))),
                Loc.GetString("vg-buckle-buckles-in-self", ("strap", strap.Owner)),
                null, PopupType.Small);
        }
        else
        {
            _popup.Visible(mob,
                VgChatFormat.Wrap("vg-buckle-buckled-by", ("target", Identity.Entity(mob, EntityManager)), ("strap", strap.Owner), ("user", Identity.Entity(user, EntityManager))),
                Loc.GetString("vg-buckle-buckled-by-self", ("strap", strap.Owner), ("user", Identity.Entity(user, EntityManager))),
                null, PopupType.Small);
        }

        // vg13: if(M.pulledby) M.pulledby.start_pulling(src): whoever was pulling them now pulls what they're in.
        if (puller is { } pulling && !Transform(strap).Anchored && HasComp<PullableComponent>(strap))
            _pulling.TryStartPull(pulling, strap);
    }

    /// <summary>
    ///     BYOND get_dist() between the tiles two things are on; a lot if they aren't on one grid.
    /// </summary>
    private int TileDistance(EntityUid a, EntityUid b)
    {
        var xformA = Transform(a);
        var xformB = Transform(b);
        if (xformA.GridUid is not { } grid || xformB.GridUid != grid || !TryComp<MapGridComponent>(grid, out var gridComp))
            return int.MaxValue;

        var tileA = _map.WorldToTile(grid, gridComp, _transform.GetWorldPosition(xformA));
        var tileB = _map.WorldToTile(grid, gridComp, _transform.GetWorldPosition(xformB));
        return Math.Max(Math.Abs(tileA.X - tileB.X), Math.Abs(tileA.Y - tileB.Y));
    }

    private void OnAltVerbs(Entity<VgBedComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || !TryComp<StrapComponent>(ent, out var strap) || !Handles(ent, args.User))
            return;

        var user = args.User;
        // Alt-click runs the alternative verb with the highest priority: vg13's AltClick() is buckling in.
        args.Verbs.Add(new AlternativeVerb
        {
            Text = Loc.GetString("vg-buckle-verb-in-out"),
            Priority = 10,
            Act = () =>
            {
                var inIt = strap.BuckledEntities;
                if (inIt.Contains(user))
                    BuckleInOut((ent.Owner, strap), user);
                else
                    AltClick((ent.Owner, strap), user);
            },
        });
    }
}

/// <summary>
///     A vg13 /obj/structure/bed (beds, chairs and their kin): buckled into the vg13 way (<see cref="VgBuckleSystem"/>).
/// </summary>
[RegisterComponent]
public sealed partial class VgBedComponent : Component
{
    /// <summary>vg13 /obj/structure/bed/chair: buckle_chair()'s rules.</summary>
    [DataField] public bool Chair;

    /// <summary>vg13 buckle_range.</summary>
    [DataField] public int BuckleRange = 1;

    /// <summary>vg13 rotates_anchored: a chair turns with whoever sits in it (pews don't).</summary>
    [DataField] public bool RotatesAnchored = true;
}
