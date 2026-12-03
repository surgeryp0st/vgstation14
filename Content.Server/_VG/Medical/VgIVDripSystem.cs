using System.Numerics;
using Content.Shared._VG.Body;
using Content.Shared._VG.Chat;
using Content.Shared._VG.Chemistry;
using Content.Shared._VG.Life;
using Content.Shared._VG.Medical;
using Content.Shared._VG.Popups;
using Content.Shared.ActionBlocker;
using Content.Shared.Body.Components;
using Content.Shared.Body.Systems;
using Content.Shared.Buckle.Components;
using Content.Shared.Chat;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Coordinates.Helpers;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Nutrition.Components;
using Content.Shared.Stacks;
using Content.Shared.Storage.Components;
using Robust.Server.GameObjects;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._VG.Medical;

/// <summary>
///     vg13 IV drip (iv_drip.dm), roller bed (rollerbed.dm) and stasis bag (bodybag.dm, handle_statis_bag.dm).
/// </summary>
public sealed class VgIVDripSystem : SharedVgIVDripSystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private ActionBlockerSystem _actionBlocker = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private BloodstreamSystem _bloodstream = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private PullingSystem _pulling = default!;
    [Dependency] private SharedStackSystem _stacks = default!;
    [Dependency] private TransformSystem _transform = default!;
    [Dependency] private SharedVgBodySystem _body = default!;
    [Dependency] private SharedVgChatLineSystem _chatLines = default!;
    [Dependency] private VgPopupSystem _vgPopup = default!;

    /// <summary>
    ///     vg13 BLOOD_VOLUME_SAFE and a full vessel, in vg13 units.
    /// </summary>
    private const float BloodVolumeSafe = 501;
    private const float VgBloodVolumeMax = 560;

    /// <summary>
    ///     vg13 locks the IV drip 2 px left and 2 px up on the bed.
    /// </summary>
    private static readonly Vector2 BedOffset = new(-2 / 32f, 2 / 32f);

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<VgIVDripComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<VgIVDripComponent, EntInsertedIntoContainerMessage>(OnBeakerChanged);
        SubscribeLocalEvent<VgIVDripComponent, EntRemovedFromContainerMessage>(OnBeakerChanged);
        SubscribeLocalEvent<VgIVDripComponent, EntityTerminatingEvent>(OnDripTerminating);
        SubscribeLocalEvent<VgRollerBedComponent, EntityTerminatingEvent>(OnBedTerminating);

        SubscribeLocalEvent<VgLifeComponent, VgLifeTickEvent>(OnLifeTick);
        SubscribeLocalEvent<VgStasisBagComponent, StorageAfterOpenEvent>(OnStasisBagOpened);
    }

    private void OnMapInit(Entity<VgIVDripComponent> ent, ref MapInitEvent args)
    {
        ent.Comp.NextProcess = _timing.CurTime + ent.Comp.ProcessInterval;
        UpdateIcon(ent);
    }

    private void OnBeakerChanged(Entity<VgIVDripComponent> ent, ref EntInsertedIntoContainerMessage args)
    {
        if (args.Container.ID == VgIVDripComponent.ContainerId)
            UpdateIcon(ent);
    }

    private void OnBeakerChanged(Entity<VgIVDripComponent> ent, ref EntRemovedFromContainerMessage args)
    {
        if (args.Container.ID == VgIVDripComponent.ContainerId)
            UpdateIcon(ent);
    }

    private void OnDripTerminating(Entity<VgIVDripComponent> ent, ref EntityTerminatingEvent args)
    {
        if (ent.Comp.Bed is { } bed && TryComp<VgRollerBedComponent>(bed, out var roller) && roller.IV == ent.Owner)
        {
            roller.IV = null;
            Dirty(bed, roller);
        }
    }

    /// <summary>
    ///     The IV drip rides on the bed as a child; it mustn't go down with it.
    /// </summary>
    private void OnBedTerminating(Entity<VgRollerBedComponent> ent, ref EntityTerminatingEvent args)
    {
        Unlock(ent);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<VgIVDripComponent>();
        while (query.MoveNext(out var uid, out var drip))
        {
            if (now < drip.NextProcess)
                continue;

            drip.NextProcess = now + drip.ProcessInterval;
            Process((uid, drip));
        }
    }

    /// <summary>
    ///     vg13 iv_drip process().
    /// </summary>
    public void Process(Entity<VgIVDripComponent> ent)
    {
        if (ent.Comp.Attached is not { } attached)
            return;

        if (!Exists(attached))
        {
            Detach(ent);
            return;
        }

        // Out of reach, or into something: the needle comes out.
        if (TileDistance(ent, attached) > 1 || Containers.IsEntityInContainer(attached))
        {
            Visible(ent, Loc.GetString("vg-iv-drip-ripped", ("target", Who(attached)), ("drip", Name(ent))));
            var damage = new DamageSpecifier();
            damage.DamageDict["Brute"] = 3;
            _damageable.TryChangeDamage(attached,
                damage.WithVgZone(_random.Prob(0.5f) ? VgLimbs.RightArm : VgLimbs.LeftArm), true, false);
            Detach(ent);
            return;
        }

        if (Beaker(ent) is not { } beaker || !TryComp<BloodstreamComponent>(attached, out var bloodstream))
            return;

        if (ent.Comp.Injecting)
            Inject(ent, beaker, (attached, bloodstream));
        else
            Draw(ent, beaker, (attached, bloodstream));
    }

    /// <summary>
    ///     A container of nothing but blood goes in 12 units at a time; anything else, each reagent at its own
    ///     metabolism rate (0.2 units for most), since a set amount split ten ways is too little of each.
    /// </summary>
    private void Inject(Entity<VgIVDripComponent> ent, EntityUid beaker, Entity<BloodstreamComponent> patient)
    {
        if (!TryGetDripSolution(beaker, out var solutionEnt, out var solution) || solutionEnt is not { } soln)
            return;

        if (solution!.Volume > 0)
        {
            if (solution.Contents.Count == 1 && IsBlood(patient.Comp, solution.Contents[0].Reagent.Prototype))
            {
                var blood = Solutions.SplitSolution(soln, FixedPoint2.New(ent.Comp.BloodRate * BloodScale(patient.Comp)));
                _bloodstream.TryAddToBloodstream(patient.AsNullable(), blood);
            }
            else
            {
                var drip = new Solution();
                foreach (var reagent in solution.Contents.ToArray())
                {
                    var rate = _proto.TryIndex<VgReagentPrototype>(reagent.Reagent.Prototype, out var vg)
                        ? vg.Metabolism
                        : VgReagentPrototype.DefaultMetabolism;
                    var removed = Solutions.RemoveReagent(soln, reagent.Reagent, FixedPoint2.New(rate));
                    if (removed > 0)
                        drip.AddReagent(reagent.Reagent, removed);
                }

                if (drip.Volume > 0)
                    _bloodstream.TryAddToBloodstream(patient.AsNullable(), drip);
            }

            UpdateIcon(ent);
        }

        // vg13 should_qdel_if_empty(): pills and food are used up.
        if (solution.Volume <= 0 && ShouldDeleteIfEmpty(beaker))
        {
            QueueDel(beaker);
            Detach(ent);
        }
    }

    /// <summary>
    ///     Up to 12 units of blood into the container. Full, it pings now and then; a patient below the safe blood
    ///     level makes it beep loudly.
    /// </summary>
    private void Draw(Entity<VgIVDripComponent> ent, EntityUid beaker, Entity<BloodstreamComponent> patient)
    {
        if (!TryGetDripSolution(beaker, out var solutionEnt, out var solution) || solutionEnt is not { } soln)
            return;

        var scale = BloodScale(patient.Comp);
        var amount = FixedPoint2.Min(solution!.AvailableVolume, FixedPoint2.New(ent.Comp.BloodRate * scale));
        if (amount <= 0)
        {
            if (_random.Prob(0.05f))
            {
                Visible(ent, Loc.GetString("vg-iv-drip-pings", ("drip", Name(ent))));
                _audio.PlayPvs(ent.Comp.PingSound, ent);
            }

            return;
        }

        if (!TryComp<VgBodyComponent>(patient, out var body) || !body.HasBlood)
            return;

        var bloodLevel = _bloodstream.GetBloodLevel(patient.AsNullable()) * VgBloodVolumeMax;
        if (bloodLevel < BloodVolumeSafe && _random.Prob(0.05f))
        {
            Visible(ent, Loc.GetString("vg-iv-drip-beeps", ("drip", Name(ent))));
            _audio.PlayPvs(ent.Comp.BeepSound, ent);
        }

        // vg13 take_blood(): nothing if there isn't that much blood left.
        if (bloodLevel * scale < amount.Float() ||
            !Solutions.ResolveSolution(patient.Owner, patient.Comp.BloodSolutionName, ref patient.Comp.BloodSolution,
                out var vessel))
        {
            return;
        }

        // Only the blood itself; the chemicals stay in the patient.
        var bloodTotal = FixedPoint2.Zero;
        foreach (var reagent in vessel.Contents)
        {
            if (IsBlood(patient.Comp, reagent.Reagent.Prototype))
                bloodTotal += reagent.Quantity;
        }

        if (bloodTotal <= 0)
            return;

        var taken = new Solution();
        foreach (var reagent in vessel.Contents.ToArray())
        {
            if (!IsBlood(patient.Comp, reagent.Reagent.Prototype))
                continue;

            var part = amount * reagent.Quantity / bloodTotal;
            var removed = Solutions.RemoveReagent(patient.Comp.BloodSolution!.Value, reagent.Reagent, part);
            if (removed > 0)
                taken.AddReagent(reagent.Reagent, removed);
        }

        Solutions.TryAddSolution(soln, taken);
        UpdateIcon(ent);
    }

    private static bool IsBlood(BloodstreamComponent bloodstream, string reagent)
    {
        foreach (var blood in bloodstream.BloodReferenceSolution.Contents)
        {
            if (blood.Reagent.Prototype == reagent)
                return true;
        }

        return reagent == "Blood";
    }

    /// <summary>
    ///     SS14 units per vg13 unit of blood (a vg13 body holds 560).
    /// </summary>
    private static float BloodScale(BloodstreamComponent bloodstream)
    {
        return (bloodstream.BloodReferenceSolution.Volume * bloodstream.MaxVolumeModifier).Float() / VgBloodVolumeMax;
    }

    private bool ShouldDeleteIfEmpty(EntityUid uid)
    {
        return HasComp<PillComponent>(uid) || TryComp<EdibleComponent>(uid, out var edible) && edible.DestroyOnEmpty &&
            !HasComp<FitsInDispenserComponent>(uid);
    }

    /// <summary>
    ///     BYOND get_dist() in tiles.
    /// </summary>
    private int TileDistance(EntityUid a, EntityUid b)
    {
        var posA = _transform.GetMapCoordinates(a);
        var posB = _transform.GetMapCoordinates(b);
        if (posA.MapId != posB.MapId)
            return int.MaxValue;

        var dx = Math.Abs((int) MathF.Floor(posA.Position.X) - (int) MathF.Floor(posB.Position.X));
        var dy = Math.Abs((int) MathF.Floor(posA.Position.Y) - (int) MathF.Floor(posB.Position.Y));
        return Math.Max(dx, dy);
    }

    protected override void MouseDropFrom(Entity<VgIVDripComponent> ent, EntityUid user, EntityUid target)
    {
        if (!_actionBlocker.CanInteract(user, ent) || !_interaction.InRangeUnobstructed(user, ent.Owner))
            return;

        if (ent.Comp.Attached != null)
        {
            Visible(ent, Loc.GetString("vg-iv-drip-detached", ("target", Who(ent.Comp.Attached.Value)), ("drip", Name(ent))));
            Detach(ent);
        }
        else if (HasComp<VgBodyComponent>(target) && TileDistance(ent, target) <= 1)
        {
            Visible(ent, Loc.GetString("vg-iv-drip-attaches", ("user", Who(user)), ("drip", Name(ent)), ("target", Who(target))));
            ent.Comp.Attached = target;
            Dirty(ent);
            UpdateIcon(ent);
            return;
        }

        // vg13 roller bed MouseDropTo(): the drip locks onto a bed on its tile.
        if (TryComp<VgRollerBedComponent>(target, out var bed))
            AttachToBed((target, bed), ent, user);
    }

    /// <summary>
    ///     vg13 attach_iv().
    /// </summary>
    public void AttachToBed(Entity<VgRollerBedComponent> bed, Entity<VgIVDripComponent> drip, EntityUid user)
    {
        if (!_interaction.InRangeUnobstructed(user, bed.Owner) || !_actionBlocker.CanInteract(user, bed))
            return;

        if (drip.Comp.Bed != null || TileDistance(drip, bed) != 0)
            return;

        if (bed.Comp.IV != null)
        {
            Self(user, Loc.GetString("vg-iv-drip-bed-occupied", ("drip", Name(drip)), ("bed", Name(bed))));
            return;
        }

        var puller = CompOrNull<PullableComponent>(drip)?.Puller;
        if (puller != null && TryComp<PullableComponent>(drip, out var pullable))
            _pulling.TryStopPull(drip, pullable);

        bed.Comp.IV = drip;
        drip.Comp.Bed = bed;
        Dirty(bed);
        Dirty(drip);
        _transform.SetCoordinates(drip, new EntityCoordinates(bed, BedOffset));
        _transform.SetLocalRotation(drip, Angle.Zero);

        _audio.PlayPvs(bed.Comp.LatchSound, bed);
        _vgPopup.Visible(user,
            VgHtml.ToMarkup(Loc.GetString("vg-iv-drip-bed-attach", ("user", Who(user)), ("drip", Name(drip)), ("bed", Name(bed)))),
            VgHtml.ToMarkup(Loc.GetString("vg-iv-drip-bed-attach-self", ("drip", Name(drip)), ("bed", Name(bed)))),
            null);
        UpdateIcon(drip);

        // vg13: whoever pulled the drip now pulls the bed.
        if (puller != null)
            _pulling.TryStartPull(puller.Value, bed);
    }

    protected override void DetachFromBed(Entity<VgRollerBedComponent> ent, EntityUid user)
    {
        if (ent.Comp.IV is not { } iv)
            return;

        Unlock(ent);
        _audio.PlayPvs(ent.Comp.LatchSound, ent);
        _vgPopup.Visible(user,
            VgHtml.ToMarkup(Loc.GetString("vg-iv-drip-bed-detach", ("user", Who(user)), ("drip", Name(iv)), ("bed", Name(ent)))),
            VgHtml.ToMarkup(Loc.GetString("vg-iv-drip-bed-detach-self", ("drip", Name(iv)), ("bed", Name(ent)))),
            null);
    }

    private void Unlock(Entity<VgRollerBedComponent> bed)
    {
        if (bed.Comp.IV is not { } iv)
            return;

        bed.Comp.IV = null;
        Dirty(bed);

        if (!TryComp<VgIVDripComponent>(iv, out var drip) || TerminatingOrDeleted(iv))
            return;

        drip.Bed = null;
        Dirty(iv, drip);
        _transform.SetCoordinates(iv, _transform.GetMoverCoordinates(bed).SnapToGrid(EntityManager));
        _transform.AttachToGridOrMap(iv);
    }

    protected override void AttackBy(Entity<VgIVDripComponent> ent, EntityUid user, EntityUid used)
    {
        if (!_actionBlocker.CanInteract(user, ent))
            return;

        if (Tool.HasQuality(used, WrenchQuality))
        {
            Dismantle(ent, user);
            return;
        }

        if (DripSolution(used) == null)
        {
            Self(user, Loc.GetString("vg-iv-drip-doesnt-fit", ("beaker", Name(used)), ("drip", Name(ent))));
            return;
        }

        if (!_hands.TryDrop(user, used))
            return;

        var old = Beaker(ent);
        if (old != null)
        {
            Containers.Remove(old.Value, Slot(ent));
            _hands.PickupOrDrop(user, old.Value);
        }

        Containers.Insert(used, Slot(ent));
        Self(user, Loc.GetString("vg-iv-drip-attach-beaker", ("beaker", Name(used)), ("drip", Name(ent))));
        UpdateIcon(ent);
    }

    /// <summary>
    ///     vg13: a wrench takes it apart into two metal sheets.
    /// </summary>
    private void Dismantle(Entity<VgIVDripComponent> ent, EntityUid user)
    {
        _audio.PlayPvs(ent.Comp.DismantleSound, ent);
        var coords = _transform.GetMoverCoordinates(ent);
        var sheets = Spawn(ent.Comp.DismantleSpawn, coords);
        if (TryComp<StackComponent>(sheets, out var stack))
            _stacks.SetCount((sheets, stack), ent.Comp.DismantleAmount);

        if (Beaker(ent) is { } beaker)
            RemoveContainer(ent, beaker);

        Self(user, Loc.GetString("vg-iv-drip-dismantle", ("drip", Name(ent))));
        QueueDel(ent);
    }

    protected override void AttackHand(Entity<VgIVDripComponent> ent, EntityUid user)
    {
        if (!_actionBlocker.CanInteract(user, ent))
            return;

        if (ent.Comp.Attached is { } attached)
        {
            Visible(ent, Loc.GetString("vg-iv-drip-detached", ("target", Who(attached)), ("drip", Name(ent))));
            Detach(ent);
        }
        else if (Beaker(ent) is { } beaker)
        {
            RemoveContainer(ent, beaker);
        }
    }

    /// <summary>
    ///     vg13 remove_container(): onto the floor.
    /// </summary>
    private void RemoveContainer(Entity<VgIVDripComponent> ent, EntityUid beaker)
    {
        Containers.Remove(beaker, Slot(ent), destination: _transform.GetMoverCoordinates(ent));
        UpdateIcon(ent);
    }

    public void Detach(Entity<VgIVDripComponent> ent)
    {
        if (ent.Comp.Attached == null)
            return;

        ent.Comp.Attached = null;
        Dirty(ent);
        UpdateIcon(ent);
    }

    /// <summary>
    ///     Hooks the drip up to someone, as dragging it onto them does.
    /// </summary>
    public void Attach(Entity<VgIVDripComponent> ent, EntityUid target)
    {
        ent.Comp.Attached = target;
        Dirty(ent);
        UpdateIcon(ent);
    }

    protected override void ToggleMode(Entity<VgIVDripComponent> ent, EntityUid user)
    {
        if (!_actionBlocker.CanInteract(user, ent))
            return;

        ent.Comp.Injecting = !ent.Comp.Injecting;
        Dirty(ent);
        Self(user, Loc.GetString(ent.Comp.Injecting ? "vg-iv-drip-now-injecting" : "vg-iv-drip-now-drawing",
            ("drip", Name(ent))));
        UpdateIcon(ent);
    }

    /// <summary>
    ///     vg13 update_icon(): hooked or not, injecting or drawing, and the container's filling in its colour.
    /// </summary>
    private void UpdateIcon(Entity<VgIVDripComponent> ent)
    {
        var state = (ent.Comp.Attached != null ? "hooked" : "unhooked") + (ent.Comp.Injecting ? "_inject" : "_draw");
        _appearance.SetData(ent, VgIVDripVisuals.State, state);

        var filling = string.Empty;
        var color = Color.White;
        if (Beaker(ent) is { } beaker && TryGetDripSolution(beaker, out _, out var solution) && solution!.Volume > 0 &&
            solution.MaxVolume > 0)
        {
            var percent = (int) MathF.Round(solution.Volume.Float() / solution.MaxVolume.Float() * 100);
            filling = percent switch
            {
                < 10 => "reagent0",
                < 25 => "reagent10",
                < 50 => "reagent25",
                < 75 => "reagent50",
                < 80 => "reagent75",
                <= 90 => "reagent80",
                _ => "reagent100",
            };

            // vg13 adds the reagent colour onto a dark grey mask (icon += colour); the sprite is baked so a tint of
            // the colour brightened by the mask's grey matches it.
            var mix = solution.GetColor(_proto);
            const float grey = 79 / 255f;
            color = new Color(MathF.Min(1, mix.R + grey), MathF.Min(1, mix.G + grey), MathF.Min(1, mix.B + grey));
        }

        _appearance.SetData(ent, VgIVDripVisuals.Filling, filling);
        _appearance.SetData(ent, VgIVDripVisuals.FillingColor, color);
    }

    protected override void Collapse(Entity<VgRollerBedComponent> ent, EntityUid user)
    {
        if (!_actionBlocker.CanInteract(user, ent) || !_interaction.InRangeUnobstructed(user, ent.Owner))
            return;

        if (TryComp<StrapComponent>(ent, out var strap) && strap.BuckledEntities.Count > 0)
            return;

        Visible(ent, Loc.GetString("vg-roller-collapse", ("user", Who(user)), ("bed", Name(ent))));
        Unlock(ent);
        Spawn(ent.Comp.Folded, _transform.GetMoverCoordinates(ent));
        QueueDel(ent);
    }

    protected override void Deploy(Entity<VgDeployOnUseComponent> ent, EntityUid user)
    {
        Spawn(ent.Comp.Spawn, _transform.GetMoverCoordinates(user).SnapToGrid(EntityManager));
        QueueDel(ent);
    }

    /// <summary>
    ///     vg13 handle_stasis_bag(): the bag counts its use, and the occupant takes brain and genetic damage.
    /// </summary>
    private void OnLifeTick(Entity<VgLifeComponent> ent, ref VgLifeTickEvent args)
    {
        if (!args.InStasis || !Containers.TryGetContainingContainer(ent.Owner, out var container) ||
            !TryComp<VgStasisBagComponent>(container.Owner, out var bag))
        {
            return;
        }

        bag.Used++;
        Dirty(container.Owner, bag);

        if (TryComp<VgBodyComponent>(ent, out var body))
            _body.AdjustBrainLoss((ent, body), bag.BrainLoss);

        var clone = new DamageSpecifier();
        clone.DamageDict["Clone"] = bag.CloneLoss;
        _damageable.TryChangeDamage(ent.Owner, clone, true, false);
    }

    /// <summary>
    ///     vg13 cryobag open(): a bag that's been used is ruined when it opens.
    /// </summary>
    private void OnStasisBagOpened(Entity<VgStasisBagComponent> ent, ref StorageAfterOpenEvent args)
    {
        if (ent.Comp.Used <= 0)
            return;

        Spawn(ent.Comp.UsedSpawn, _transform.GetMoverCoordinates(ent));
        QueueDel(ent);
    }

    private void Visible(EntityUid uid, string html)
    {
        _vgPopup.Visible(uid, VgHtml.ToMarkup(html), null, null);
    }

    private void Self(EntityUid user, string html)
    {
        _chatLines.ToOne(user, VgHtml.ToMarkup(html), ChatChannel.Visual);
    }

    private string Who(EntityUid uid)
    {
        return VgHtml.Escape(Content.Shared.IdentityManagement.Identity.Name(uid, EntityManager));
    }

    private new string Name(EntityUid uid)
    {
        return VgHtml.Escape(base.Name(uid));
    }
}
