using Content.Server._VG.Botany.Hydroponics;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Body.Components;
using Content.Server.Body.Systems;
using Content.Shared.Atmos;
using Content.Shared.Body.Systems;
using Content.Server.Nutrition.EntitySystems;
using Content.Shared._VG.Botany.Hydroponics;
using Content.Shared._VG.Damage;
using Content.Shared._VG.Nutrition;
using Content.Shared.Body.Components;
using Content.Shared.Chemistry;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Nutrition.Components;
using Content.Shared.Paper;
using Content.Shared.Popups;
using Content.Shared.Stacks;
using Content.Shared.Tag;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server._VG.Nutrition;

/// <summary>
///     vg13 ambrosia blunts (cigs_lighters.dm, grown.dm attackby()): paper used on any grown produce rolls it into a
///     blunt holding what it held, which burns for vg13's smoketime (<see cref="VgSmokeTimeComponent"/>, vg13
///     cigarette process()). SS14's smoking system lights them and puts them out.
/// </summary>
public sealed partial class VgBluntSystem : EntitySystem
{
    [Dependency] private AtmosphereSystem _atmos = default!;
    [Dependency] private BloodstreamSystem _bloodstream = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private ReactiveSystem _reactive = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private SharedStackSystem _stack = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private TagSystem _tags = default!;
    [Dependency] private Content.Server._VG.Smoking.VgLighterSystem _lighter = default!;
    [Dependency] private SmokingSystem _smoking = default!;

    private static readonly ProtoId<TagPrototype> RollingPaper = "RollingPaper";
    private static readonly ProtoId<DamageTypePrototype> Burn = "Burn";

    /// <summary>vg13's machinery/object process() rate.</summary>
    private static readonly TimeSpan Tick = TimeSpan.FromSeconds(2);

    /// <summary>vg13 REAGENTS_METABOLISM: what burns away each tick when nobody is smoking it.</summary>
    private static readonly FixedPoint2 Metabolism = FixedPoint2.New(0.2f);

    /// <summary>vg13: molar_density(GAS_OXYGEN) under 5 / CELL_VOLUME, which is 5 mol on a tile.</summary>
    private const float MinOxygen = 5f;

    private static readonly RespiratorComponent StandInRespirator = new();

    private TimeSpan _accumulated;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgGrownComponent, InteractUsingEvent>(OnGrownInteractUsing);
        InitializeDrag();
        SubscribeLocalEvent<VgSmokeTimeComponent, ComponentInit>((_, comp, _) => comp.MaxTime = comp.Time);
    }

    /// <summary>vg13 grown attackby(): rolling paper (any paper) round the produce makes a blunt in its place.</summary>
    private void OnGrownInteractUsing(Entity<VgGrownComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !(HasComp<PaperComponent>(args.Used) || _tags.HasTag(args.Used, RollingPaper)))
            return;
        args.Handled = true;

        // The paper goes first: vg13 filled the blunt, then could still refuse a paper stuck to the hand, losing the
        // produce's chemicals with the deleted blunt.
        if (TryComp<StackComponent>(args.Used, out var stack))
        {
            if (!_stack.TryUse((args.Used, stack), 1))
                return;
        }
        else
        {
            QueueDel(args.Used);
        }

        var produce = ent.Owner;
        var inHand = _hands.IsHolding(args.User, produce, out var hand);
        var blunt = Spawn(ent.Comp.Blunt, _transform.GetMapCoordinates(produce));
        var comp = EnsureComp<VgBluntComponent>(blunt);

        // vg13 add_from_grown(): everything the produce held, up to the blunt's 100 units.
        if (_solutions.TryGetSolution(produce, VgGrownSystem.Solution, out var from, out _)
            && TryComp<SmokableComponent>(blunt, out var smokable)
            && _solutions.TryGetSolution(blunt, smokable.Solution, out var to, out var toSolution))
        {
            var moved = _solutions.SplitSolution(from.Value, toSolution.AvailableVolume);
            _solutions.TryAddSolution(to.Value, moved);
        }

        var produceName = Name(produce);
        if (comp.NameFromFilling)
            _meta.SetEntityName(blunt, Loc.GetString("vg-blunt-name", ("filling", produceName)));

        _popup.PopupEntity(Loc.GetString(comp.RollMessage, ("produce", produce)), args.User, args.User);

        // vg13 create_in_hands(): into the hand the produce was in.
        if (inHand)
        {
            _container.TryRemoveFromContainer(produce, force: true);
            _hands.TryPickup(args.User, blunt, hand);
        }
        QueueDel(produce);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        _accumulated += TimeSpan.FromSeconds(frameTime);
        if (_accumulated < Tick)
            return;
        _accumulated -= Tick;

        var query = EntityQueryEnumerator<VgSmokeTimeComponent, SmokableComponent>();
        while (query.MoveNext(out var uid, out var time, out var smokable))
        {
            if (smokable.State == Shared.Smoking.SmokableState.Lit)
                Process((uid, time, smokable));
        }
    }

    /// <summary>vg13 cigarette process().</summary>
    private void Process(Entity<VgSmokeTimeComponent, SmokableComponent> ent)
    {
        var (uid, time, smokable) = ent;
        _container.TryGetContainingContainer(uid, out var container);
        var holder = container?.Owner;

        time.Time--;
        if (time.Time == 5 && holder != null && HasComp<HandsComponent>(holder))
            _popup.PopupEntity(Loc.GetString("vg-smoke-about-to-go-out", ("item", uid)), holder.Value, holder.Value);

        // vg13 /pipe/process(): no oxygen check and nothing for the smoker; out of tobacco it goes out, leaving ash.
        if (time.Pipe)
        {
            if (time.Time <= 0)
            {
                time.Time = 0;
                PipeGoesOut(ent, holder);
                return;
            }
            _lighter.Expose(uid);
            return;
        }

        // vg13: it goes out with under 5 mol of oxygen on its tile, unless the smoker's internals hold some.
        var starved = time.RequiresOxygen && !HasOxygen(uid, holder);
        if (time.Time <= 0 || starved)
        {
            BurnOut(ent, holder, starved && time.Time > 0);
            return;
        }

        // vg13: if(location && lit == 1) try_hotspot_expose(source_temperature, SMALL_FLAME).
        _lighter.Expose(uid);

        if (!_solutions.TryGetSolution(uid, smokable.Solution, out var soln, out var solution) || solution.Volume <= 0)
            return;

        // In the mouth, a unit a tick goes into the smoker (a drag in hand gives one); anywhere else some just burns away.
        var dragging = holder != null && time.Dragger == holder && !time.DragGiven;
        if (holder != null && (dragging || _inventory.TryGetSlotEntity(holder.Value, "mask", out var mask) && mask == uid)
            && Inhale(soln.Value, holder.Value))
        {
            if (dragging)
                time.DragGiven = true;
        }
        else
        {
            _solutions.SplitSolution(soln.Value, Metabolism);
        }
    }

    /// <summary>vg13 process(): reagents.trans_to(M, 1), with a 25% chance of it touching the mouth too.</summary>
    private bool Inhale(Entity<SolutionComponent> soln, EntityUid smoker)
    {
        if (!TryComp<BloodstreamComponent>(smoker, out var bloodstream))
            return false;

        var inhaled = _solutions.SplitSolution(soln, FixedPoint2.New(1));
        // "So it's not an instarape in case of acid".
        if (_random.Prob(0.25f))
            _reactive.DoEntityReaction(smoker, inhaled, ReactionMethod.Ingestion);
        _bloodstream.TryAddToBloodstream((smoker, bloodstream), inhaled);
        return true;
    }

    /// <summary>vg13 /pipe/process(): "Your pipe goes out, and you empty the ash."</summary>
    private void PipeGoesOut(Entity<VgSmokeTimeComponent, SmokableComponent> ent, EntityUid? holder)
    {
        Spawn("Ash", _transform.GetMapCoordinates(ent));
        _smoking.SetSmokableState(ent, Shared.Smoking.SmokableState.Unlit, ent.Comp2);
        if (holder != null && HasComp<HandsComponent>(holder))
        {
            _vgPopup.Visible(holder.Value, Loc.GetString("vg-pipe-goes-out-others", ("user", holder.Value), ("item", ent.Owner)),
                Loc.GetString("vg-pipe-goes-out-self", ("item", ent.Owner)), null);
        }
    }

    /// <summary>vg13: a butt on the floor; a blunt singes the lips or fingers holding it as it goes out.</summary>
    private bool HasOxygen(EntityUid uid, EntityUid? holder)
    {
        if (_atmos.GetContainingMixture(uid) is { } air && air.GetMoles(Gas.Oxygen) >= MinOxygen)
            return true;

        // "if there's oxygen in the tank, let my cig live freely"
        if (holder == null)
            return false;
        var inhale = new InhaleLocationEvent(null, CompOrNull<RespiratorComponent>(holder) ?? StandInRespirator);
        RaiseLocalEvent(holder.Value, ref inhale);
        return inhale.Gas != null && inhale.Gas.GetMoles(Gas.Oxygen) > 0;
    }

    private void BurnOut(Entity<VgSmokeTimeComponent, SmokableComponent> ent, EntityUid? holder, bool starved = false)
    {
        var (uid, time, _) = ent;
        if (time.Butt is { } butt)
            Spawn(butt, _transform.GetMapCoordinates(uid));

        if (holder != null && HasComp<HandsComponent>(holder))
        {
            var user = holder.Value;
            string? zone = null;
            var message = starved ? "vg-smoke-goes-out-weakly" : "vg-smoke-goes-out";
            if (time.BurnOnEnd)
            {
                if (_inventory.TryGetSlotEntity(user, "mask", out var mask) && mask == uid)
                {
                    zone = "head";
                    message = "vg-smoke-burns-lips";
                }
                else if (_hands.IsHolding(user, uid, out var handId) && _hands.TryGetHand(user, handId, out var hand))
                {
                    zone = hand.Value.Location == HandLocation.Left ? "l_hand" : "r_hand";
                    message = "vg-smoke-burns-fingers";
                }
            }

            if (zone != null)
                _damageable.TryChangeDamage(user, new DamageSpecifier(_proto.Index(Burn), FixedPoint2.New(1)).WithVgZone(zone), origin: uid);
            _popup.PopupEntity(Loc.GetString(message, ("item", uid)), user, user, zone != null ? PopupType.SmallCaution : PopupType.Small);
        }

        QueueDel(uid);
    }
}
