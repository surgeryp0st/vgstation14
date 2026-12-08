using Content.Server.Fluids.EntitySystems;
using Content.Shared._VG.Chemistry;
using Content.Shared._VG.Nutrition;
using Content.Shared._VG.Popups;
using Content.Shared._VG.Species;
using Content.Shared._VG.Status;
using Content.Shared.Body.Components;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.IdentityManagement;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.Popups;
using Content.Shared.Toilet.Components;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._VG.Status;

/// <summary>
///     vg13 vomit() (human.dm): a warning, 15 seconds later a second warning, 10 seconds after that you are stunned and
///     throw up, into an open toilet on your tile, or a beaker or bucket there or in your hands, or onto the floor,
///     taking a tenth of what's in your blood with it (costing 40 nutrition and healing 3 toxin damage), and you can't
///     be made to vomit again for 35 seconds after. A hairball is only the retching.
/// </summary>
/// <remarks>
///     The vomit on the floor is an SS14 puddle of its Vomit reagent, as vg13's other liquid decals are here; SS14's
///     toilet with its seat up stands for vg13's open one.
/// </remarks>
public sealed partial class VgVomitSystem : EntitySystem
{
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private OpenableSystem _openable = default!;
    [Dependency] private PuddleSystem _puddle = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private Content.Shared._VG.Kitchen.VgGrinderSystem _grinder = default!;
    [Dependency] private VgNutritionSystem _nutrition = default!;
    [Dependency] private VgPopupSystem _popup = default!;
    [Dependency] private VgSpeciesSystem _species = default!;
    [Dependency] private VgStatusSystem _status = default!;

    private static readonly TimeSpan SecondWarning = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan Throw = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan Cooldown = TimeSpan.FromSeconds(35);

    private static readonly ProtoId<ReagentPrototype> Vomit = "Vomit";
    private static readonly SoundSpecifier Splat = new SoundPathSpecifier("/Audio/_VG/Effects/splat.ogg", AudioParams.Default.WithVariation(0.1f));

    /// <summary>vg13 vomitvolume and trans_removable_to()'s flat unit: a tenth of each reagent and one unit more.</summary>
    private const float VomitFraction = 0.1f;
    private const float VomitFlat = 1;

    private readonly HashSet<EntityUid> _tileEntities = new();

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<VgNutritionComponent, VgVomitEvent>(OnVomit);
    }

    private void OnVomit(Entity<VgNutritionComponent> ent, ref VgVomitEvent args)
    {
        // vg13: a species without a mouth doesn't.
        if (_species.Get(ent)?.NoMouth == true)
            return;

        var vomit = EnsureComp<VgVomitingComponent>(ent);
        if (vomit.Stage != VgVomitStage.None)
            return;

        _popup.Self(ent, Loc.GetString("vg-vomit-nauseous"), null);
        vomit.Stage = VgVomitStage.Nauseous;
        vomit.Instant = args.Instant;
        vomit.Hairball = args.Hairball;
        vomit.Next = _timing.CurTime + (args.Instant ? TimeSpan.Zero : SecondWarning);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<VgVomitingComponent>();
        while (query.MoveNext(out var uid, out var vomit))
        {
            if (vomit.Stage == VgVomitStage.None || now < vomit.Next)
                continue;

            switch (vomit.Stage)
            {
                case VgVomitStage.Nauseous:
                    _popup.Self(uid, Loc.GetString("vg-vomit-about-to"), null);
                    vomit.Stage = VgVomitStage.About;
                    vomit.Next = now + (vomit.Instant ? TimeSpan.Zero : Throw);
                    break;
                case VgVomitStage.About:
                    ThrowUp(uid, vomit.Hairball);
                    vomit.Stage = VgVomitStage.Cooldown;
                    vomit.Next = now + (vomit.Instant ? TimeSpan.Zero : Cooldown);
                    break;
                default:
                    vomit.Stage = VgVomitStage.None;
                    break;
            }
        }
    }

    private void ThrowUp(EntityUid uid, bool hairball)
    {
        _status.Stun(uid, 5);

        var onFloor = false;
        var name = Identity.Entity(uid, EntityManager);
        if (hairball)
        {
            _popup.Visible(uid,
                Loc.GetString("vg-vomit-hairball-others", ("target", name)),
                Loc.GetString("vg-vomit-hairball-self"),
                null,
                PopupType.MediumCaution);
        }
        else
        {
            var skipMessage = false;
            var tile = TileEntities(uid);

            if (FindToilet(tile) is { } toilet)
            {
                _popup.Visible(uid,
                    Loc.GetString("vg-vomit-into-others", ("target", name), ("container", toilet)),
                    Loc.GetString("vg-vomit-into-self", ("container", toilet)),
                    null,
                    PopupType.MediumCaution);
                skipMessage = true;
                // Flushed away.
                TakeRemovable(uid);
            }
            else if (FindContainer(uid, tile) is { } found)
            {
                var (container, soln) = found;
                _popup.Visible(uid,
                    Loc.GetString("vg-vomit-into-others", ("target", name), ("container", container)),
                    Loc.GetString("vg-vomit-into-self", ("container", container)),
                    null,
                    PopupType.MediumCaution);

                var solution = soln.Comp.Solution;
                if (solution.Volume <= solution.MaxVolume - 7)
                {
                    // It fits: vomit, and what came up with it.
                    _solutions.TryAddReagent(soln, Vomit, FixedPoint2.New(_random.Next(3, 11)), out _);
                    var taken = TakeRemovable(uid);
                    taken.RemoveSolution(FixedPoint2.Max(FixedPoint2.Zero, taken.Volume - solution.AvailableVolume));
                    _solutions.TryAddSolution(soln, taken);
                }
                else
                {
                    // Nearly full: filled to the brim, and the rest goes on the floor.
                    _solutions.TryAddReagent(soln, Vomit, FixedPoint2.New(10), out _);
                    onFloor = true;
                    _popup.Self(uid, Loc.GetString("vg-vomit-overflows", ("container", container)), null, PopupType.MediumCaution);
                }

                skipMessage = true;
            }

            if (!skipMessage)
            {
                _popup.Visible(uid,
                    Loc.GetString("vg-vomit-others", ("target", name)),
                    Loc.GetString("vg-vomit-self"),
                    null,
                    PopupType.MediumCaution);
                onFloor = true;
            }
        }

        _audio.PlayPvs(Splat, uid);

        if (onFloor)
        {
            // vg13 /obj/effect/decal/cleanable/vomit/active: 2 to 5 units of vomit, and what came up with it (its
            // reagents hold 10 units in all).
            var spilled = new Solution(Vomit, FixedPoint2.New(_random.Next(2, 6)));
            var taken = TakeRemovable(uid);
            taken.RemoveSolution(FixedPoint2.Max(FixedPoint2.Zero, taken.Volume - (10 - spilled.Volume)));
            spilled.AddSolution(taken, _proto);
            _puddle.TrySpillAt(uid, spilled, out _, sound: false);

            // The puddle carries what the mob does (vg13 copies its viruses onto the decal).
            var vomited = new Content.Shared._VG.Disease.VgVomitedEvent();
            RaiseLocalEvent(uid, ref vomited);
        }

        if (hairball)
            return;

        _nutrition.AddNutrition(uid, -40);
        var heal = new DamageSpecifier();
        heal.DamageDict["Toxin"] = -3;
        _damageable.TryChangeDamage(uid, heal, true, false);
    }

    /// <summary>
    ///     vg13 reagents.trans_removable_to(target, 0.1, 1): a tenth of each reagent in the body and a unit more, bar
    ///     the ones that can't be removed. Its blood isn't one of them (vg13 keeps that in the vessel).
    /// </summary>
    private Solution TakeRemovable(EntityUid uid)
    {
        var taken = new Solution();
        if (!TryComp<BloodstreamComponent>(uid, out var bloodstream) ||
            !_solutions.ResolveSolution(uid, bloodstream.BloodSolutionName, ref bloodstream.BloodSolution, out var chemicals))
        {
            return taken;
        }

        var blood = bloodstream.BloodReferenceSolution;
        foreach (var (reagent, quantity) in chemicals.Contents.ToArray())
        {
            if (blood.ContainsPrototype(reagent.Prototype) ||
                VgChemistry.NotRemovable(_proto, reagent.Prototype))
            {
                continue;
            }

            var amount = quantity * VomitFraction + VomitFlat;
            var removed = _solutions.RemoveReagent(bloodstream.BloodSolution.Value, reagent, amount);
            taken.AddReagent(reagent, removed);
        }

        return taken;
    }

    private HashSet<EntityUid> TileEntities(EntityUid uid)
    {
        _tileEntities.Clear();
        var xform = Transform(uid);
        if (xform.GridUid is not { } grid || !TryComp<MapGridComponent>(grid, out var gridComp))
            return _tileEntities;

        var tile = _map.TileIndicesFor(grid, gridComp, xform.Coordinates);
        _lookup.GetLocalEntitiesIntersecting(grid, tile, _tileEntities, gridComp: gridComp);
        _tileEntities.Remove(uid);
        return _tileEntities;
    }

    private EntityUid? FindToilet(HashSet<EntityUid> tile)
    {
        foreach (var thing in tile)
        {
            if (TryComp<ToiletComponent>(thing, out var toilet) && toilet.ToggleSeat)
                return thing;
        }

        return null;
    }

    /// <summary>
    ///     vg13: the first open /obj/item/weapon/reagent_containers/glass (beakers, buckets) on the tile or in the
    ///     hands, the active one first.
    /// </summary>
    private (EntityUid, Entity<SolutionComponent>)? FindContainer(EntityUid uid, HashSet<EntityUid> tile)
    {
        foreach (var thing in tile)
        {
            if (OpenContainer(thing) is { } soln)
                return (thing, soln);
        }

        if (_hands.GetActiveItem(uid) is { } active && OpenContainer(active) is { } activeSoln)
            return (active, activeSoln);

        foreach (var held in _hands.EnumerateHeld(uid))
        {
            if (OpenContainer(held) is { } soln)
                return (held, soln);
        }

        return null;
    }

    private Entity<SolutionComponent>? OpenContainer(EntityUid uid)
    {
        // Drinks and food aren't vg13's glass containers (SS14 builds its beakers as drinks, though).
        if (!HasComp<RefillableSolutionComponent>(uid) || _grinder.IsFood(uid) || _openable.IsClosed(uid))
            return null;

        return _solutions.TryGetRefillableSolution(uid, out var soln, out _) ? soln : null;
    }
}

public enum VgVomitStage : byte
{
    None,
    Nauseous,
    About,
    Cooldown,
}

[RegisterComponent]
public sealed partial class VgVomitingComponent : Component
{
    [ViewVariables]
    public VgVomitStage Stage;

    [ViewVariables]
    public bool Instant;

    [ViewVariables]
    public bool Hairball;

    [ViewVariables]
    public TimeSpan Next;
}
