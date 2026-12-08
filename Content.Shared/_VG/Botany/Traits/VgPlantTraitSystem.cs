using System.Numerics;
using Content.Shared.Body.Components;
using Content.Shared.Body.Systems;
using Content.Shared.Botany.Components;
using Content.Shared.Botany.Events;
using Content.Shared.Botany.Items.Components;
using Content.Shared.Botany.Systems;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.EntityEffects;
using Content.Shared.EntityEffects.Effects;
using Content.Shared.Examine;
using Content.Shared.FixedPoint;
using Content.Shared.Fluids;
using Content.Shared.Hands;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Maps;
using Content.Shared.Mobs.Components;
using Content.Shared.Physics;
using Content.Shared.Popups;
using Content.Shared.Random.Helpers;
using Content.Shared.Throwing;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Shared._VG.Botany.Traits;

/// <summary>
/// Behaviour of the /vg/station13 plant traits, ported from grown.dm and seed_datums.dm.
/// </summary>
public sealed partial class VgPlantTraitSystem : EntitySystem
{
    [Dependency] private BloodstreamSystem _bloodstream = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedEntityEffectsSystem _entityEffects = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedPointLightSystem _light = default!;
    [Dependency] private Content.Shared._VG.Popups.VgPopupSystem _vgPopup = default!;
    [Dependency] private SharedPuddleSystem _puddle = default!;
    [Dependency] private SharedSolutionContainerSystem _solution = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private TurfSystem _turf = default!;

    private static readonly ProtoId<DamageTypePrototype> ThornDamageType = "Piercing";
    private const string GlovesSlot = "gloves";
    private const string ProduceSolution = "food";

    // ------------------------------------------------------------------ helpers

    /// <summary>
    /// /vg/ checks hand coverage; in SS14 that is "wearing gloves".
    /// </summary>
    public bool HasHandProtection(EntityUid user)
    {
        return _inventory.TryGetSlotEntity(user, GlovesSlot, out _);
    }

    private float PlantPotency(EntityUid plant)
    {
        return TryComp<PlantComponent>(plant, out var comp) ? comp.Potency : 1f;
    }

    private void DealThornDamage(EntityUid user, float damage, EntityUid source)
    {
        var spec = new DamageSpecifier(_proto.Index(ThornDamageType), FixedPoint2.New(damage));
        _damageable.TryChangeDamage(user, spec, origin: source);
    }

    // ------------------------------------------------------------------ harvesting the plant

    [SubscribeLocalEvent(before: [typeof(PlantHarvestSystem)])]
    private void OnThornyHarvestAttempt(Entity<VgPlantTraitThornyComponent> ent, ref PlantHarvestAttemptEvent args)
    {
        if (args.Cancelled || HasHandProtection(args.User))
            return;

        // /vg/: the thorns prick you and you fail to harvest it without hand protection.
        DealThornDamage(args.User, ent.Comp.Damage, ent.Owner);
        _vgPopup.Self(args.User, Loc.GetString("vg-plant-trait-thorny-harvest", ("plant", ent.Owner)), null, PopupType.SmallCaution);
        args.Cancelled = true;
    }

    [SubscribeLocalEvent]
    private void OnStingingHarvested(Entity<VgPlantTraitStingingComponent> ent, ref PlantHarvestedEvent args)
    {
        if (HasHandProtection(args.User))
            return;

        if (!TryComp<PlantChemicalsComponent>(ent.Owner, out var chems) || chems.Chemicals.Count == 0)
            return;

        // /vg/: each of the plant's own chemicals, clamp(potency / 10, 1, 5) units.
        var amount = FixedPoint2.New(Math.Clamp(PlantPotency(ent.Owner) / 10f, 1f, 5f));
        var sting = new Solution();
        foreach (var chem in chems.Chemicals.Keys)
            sting.AddReagent(chem.Id, amount);

        if (TryComp<BloodstreamComponent>(args.User, out var blood) && _bloodstream.TryAddToBloodstream((args.User, blood), sting))
            _vgPopup.Self(args.User, Loc.GetString("vg-plant-trait-stinging-stung", ("plant", ent.Owner)), null, PopupType.SmallCaution);
    }

    // ------------------------------------------------------------------ the growing plant

    [SubscribeLocalEvent]
    private void OnBioluminescentMapInit(Entity<VgPlantTraitBioluminescentComponent> ent, ref MapInitEvent args)
    {
        // Snapshots are never map-initialised, so this only lights up planted plants.
        if (!HasComp<PlantHolderComponent>(ent.Owner))
            return;

        // /vg/ get_biolum(): 1 + ceil(potency / 10)
        var light = _light.EnsureLight(ent.Owner);
        _light.SetRadius(ent.Owner, 1f + MathF.Ceiling(PlantPotency(ent.Owner) / 10f), light);
        _light.SetColor(ent.Owner, ent.Comp.Color, light);
        _light.SetCastShadows(ent.Owner, false, light);
    }

    // ------------------------------------------------------------------ spawning produce

    /// <summary>
    ///     vg13 grown initialize() for produce of a vg13 hydroponics line: its thorns (5 + voracious * 3), stingers,
    ///     juice and bluespace, from the line's genes rather than an SS14 plant's trait components.
    /// </summary>
    public void ApplyVgSeedTraits(EntityUid produce, bool thorny, int voracious, bool stinging, int juicy, bool teleporting, bool noReact, float potency)
    {
        if (thorny || stinging || juicy > 0 || teleporting)
        {
            var comp = EnsureComp<VgProduceTraitsComponent>(produce);
            comp.Potency = potency;
            comp.Thorny = thorny;
            comp.ThornDamage = 5f + voracious * 3f;
            comp.Stinging = stinging;
            comp.Juicy = juicy switch { 1 => VgJuicyMode.Splatter, >= 2 => VgJuicyMode.Slippery, _ => null };
            comp.Teleporting = teleporting;
            Dirty(produce, comp);
            if (juicy >= 2)
                _entityEffects.TryApplyEffect(produce, new Slipify());
        }

        if (noReact && _solution.TryGetSolution(produce, ProduceSolution, out var soln, out _))
        {
            soln.Value.Comp.Solution.CanReact = false;
            Dirty(soln.Value);
        }
    }

    private Entity<VgProduceTraitsComponent> EnsureProduceTraits(EntityUid plant, EntityUid produce)
    {
        var comp = EnsureComp<VgProduceTraitsComponent>(produce);
        comp.Potency = PlantPotency(plant);
        return (produce, comp);
    }

    [SubscribeLocalEvent]
    private void OnThornyProduce(Entity<VgPlantTraitThornyComponent> ent, ref PlantProduceSpawnedEvent args)
    {
        var produce = EnsureProduceTraits(ent.Owner, args.Produce);
        produce.Comp.Thorny = true;
        produce.Comp.ThornDamage = ent.Comp.Damage;
        Dirty(produce);
    }

    [SubscribeLocalEvent]
    private void OnStingingProduce(Entity<VgPlantTraitStingingComponent> ent, ref PlantProduceSpawnedEvent args)
    {
        var produce = EnsureProduceTraits(ent.Owner, args.Produce);
        produce.Comp.Stinging = true;
        Dirty(produce);
    }

    [SubscribeLocalEvent]
    private void OnJuicyProduce(Entity<VgPlantTraitJuicyComponent> ent, ref PlantProduceSpawnedEvent args)
    {
        var produce = EnsureProduceTraits(ent.Owner, args.Produce);
        produce.Comp.Juicy = ent.Comp.Mode;
        Dirty(produce);

        if (ent.Comp.Mode == VgJuicyMode.Slippery)
            _entityEffects.TryApplyEffect(args.Produce, new Slipify());
    }

    [SubscribeLocalEvent]
    private void OnTeleportingProduce(Entity<VgPlantTraitTeleportingComponent> ent, ref PlantProduceSpawnedEvent args)
    {
        var produce = EnsureProduceTraits(ent.Owner, args.Produce);
        produce.Comp.Teleporting = true;
        Dirty(produce);
    }

    [SubscribeLocalEvent]
    private void OnBioluminescentProduce(Entity<VgPlantTraitBioluminescentComponent> ent, ref PlantProduceSpawnedEvent args)
    {
        _entityEffects.TryApplyEffect(args.Produce, new Glow { Color = ent.Comp.Color, Radius = 1.5f });
    }

    [SubscribeLocalEvent]
    private void OnNoReactProduce(Entity<VgPlantTraitNoReactComponent> ent, ref PlantProduceSpawnedEvent args)
    {
        if (!_solution.TryGetSolution(args.Produce, ProduceSolution, out var soln, out _))
            return;

        soln.Value.Comp.Solution.CanReact = false;
        Dirty(soln.Value);
    }

    // ------------------------------------------------------------------ handling produce

    [SubscribeLocalEvent]
    private void OnProduceExamined(Entity<VgProduceTraitsComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange)
            return;

        using (args.PushGroup(nameof(VgProduceTraitsComponent)))
        {
            if (ent.Comp.Stinging)
                args.PushMarkup(Loc.GetString("vg-produce-examine-stinging"));
            if (ent.Comp.Thorny)
                args.PushMarkup(Loc.GetString("vg-produce-examine-thorny"));
            if (ent.Comp.Juicy == VgJuicyMode.Slippery)
                args.PushMarkup(Loc.GetString("vg-produce-examine-juicy"));
            if (ent.Comp.Teleporting)
                args.PushMarkup(Loc.GetString("vg-produce-examine-teleporting"));
        }
    }

    [SubscribeLocalEvent]
    private void OnProducePickedUp(Entity<VgProduceTraitsComponent> ent, ref GotEquippedHandEvent args)
    {
        if (!ent.Comp.Thorny && !ent.Comp.Stinging)
            return;

        if (HasHandProtection(args.User))
            return;

        if (ent.Comp.Stinging && TryStingFromProduce(ent, args.User))
        {
            _vgPopup.Self(args.User, Loc.GetString("vg-plant-trait-stinging-stung", ("plant", ent.Owner)), null, PopupType.SmallCaution);
            BreakStingers(ent);
        }

        if (ent.Comp.Thorny)
        {
            DealThornDamage(args.User, ent.Comp.ThornDamage, ent.Owner);
            _vgPopup.Self(args.User, Loc.GetString("vg-plant-trait-thorny-pickup", ("plant", ent.Owner)), null, PopupType.SmallCaution);
            // /vg/ drops it a moment later; dropping inside the equip event is not allowed.
            ent.Comp.PendingDrop = args.User;
        }
    }

    /// <summary>
    /// /vg/ stinging_apply_reagents(): transfers clamp(potency / 10, 1, 3) units of each chemical
    /// the produce contains into the victim.
    /// </summary>
    private bool TryStingFromProduce(Entity<VgProduceTraitsComponent> ent, EntityUid victim)
    {
        if (!_solution.TryGetSolution(ent.Owner, ProduceSolution, out var soln, out var solution) || solution.Volume <= 0)
            return false;

        if (!TryComp<BloodstreamComponent>(victim, out var blood))
            return false;

        var amount = FixedPoint2.New(Math.Clamp(ent.Comp.Potency / 10f, 1f, 3f));
        var sting = new Solution();
        foreach (var reagent in solution.Contents.ToArray())
        {
            var removed = _solution.RemoveReagent(soln.Value, reagent.Reagent, amount);
            if (removed > 0)
                sting.AddReagent(reagent.Reagent, removed);
        }

        return sting.Volume > 0 && _bloodstream.TryAddToBloodstream((victim, blood), sting);
    }

    private void BreakStingers(Entity<VgProduceTraitsComponent> ent)
    {
        // /vg/: potency -= rand(1, potency / 3 + 1)
        var random = SharedRandomExtensions.PredictedRandom(_timing, GetNetEntity(ent));
        ent.Comp.Potency = MathF.Max(0f, ent.Comp.Potency - random.Next(1, (int) (ent.Comp.Potency / 3f) + 2));
        Dirty(ent);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var query = EntityQueryEnumerator<VgProduceTraitsComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (comp.PendingDrop is not { } user)
                continue;

            comp.PendingDrop = null;
            if (_hands.IsHolding(user, uid))
                _hands.TryDrop(user, uid, checkActionBlocker: false);
        }
    }

    [SubscribeLocalEvent]
    private void OnProduceLand(Entity<VgProduceTraitsComponent> ent, ref LandEvent args)
    {
        if (ent.Comp.Juicy == null && !ent.Comp.Teleporting)
            return;

        var coords = Transform(ent).Coordinates;

        if (ent.Comp.Teleporting)
        {
            if (TryFruitTeleport(ent, coords, args.User))
                _vgPopup.Visible(ent.Owner, Loc.GetString("vg-produce-teleport-splat", ("produce", ent.Owner)), null, null, PopupType.MediumCaution);
            else
                _vgPopup.Visible(ent.Owner, Loc.GetString("vg-produce-splat", ("produce", ent.Owner)), null, null);
        }
        else
        {
            _vgPopup.Visible(ent.Owner, Loc.GetString("vg-produce-splat", ("produce", ent.Owner)), null, null);
        }

        Splat(ent, coords);
    }

    private void Splat(EntityUid produce, EntityCoordinates coords)
    {
        // vg13 splat_decal(): the mess it leaves, before its reagents hit the floor.
        var splat = new VgProduceSplatEvent(coords);
        RaiseLocalEvent(produce, ref splat);

        if (_solution.TryGetSolution(produce, ProduceSolution, out var soln, out var solution) && solution.Volume > 0)
        {
            var spill = _solution.SplitSolution(soln.Value, solution.Volume);
            _puddle.TrySpillAt(coords, spill, out _);
        }

        QueueDel(produce);
    }

    /// <summary>
    /// /vg/ do_fruit_teleport(): picks a tile between potency/15 and potency/10 tiles away and sends
    /// everyone on the hit tile there (50%), otherwise the thrower.
    /// </summary>
    private bool TryFruitTeleport(Entity<VgProduceTraitsComponent> ent, EntityCoordinates hit, EntityUid? thrower)
    {
        var outer = ent.Comp.Potency / 10f;
        var inner = ent.Comp.Potency / 15f;
        if (outer < 1f)
            return false;

        var random = SharedRandomExtensions.PredictedRandom(_timing, GetNetEntity(ent));
        EntityCoordinates? destination = null;
        for (var attempt = 0; attempt < 10 && destination == null; attempt++)
        {
            var distance = inner + random.NextFloat() * (outer - inner);
            var angle = random.NextFloat() * MathF.Tau;
            var candidate = hit.Offset(new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * distance);

            if (!_turf.TryGetTileRef(candidate, out var tile) || tile.Value.Tile.IsEmpty)
                continue;
            if (_turf.IsTileBlocked(tile.Value, CollisionGroup.Impassable))
                continue;

            destination = candidate;
        }

        if (destination is not { } dest)
            return false;

        var onTile = new HashSet<EntityUid>();
        _turf.GetEntitiesInTile(hit, onTile, LookupFlags.Dynamic | LookupFlags.Sundries);
        var victims = new List<EntityUid>();
        foreach (var mob in onTile)
        {
            if (mob != ent.Owner && HasComp<MobStateComponent>(mob))
                victims.Add(mob);
        }

        if (victims.Count > 0 && (thrower == null || random.Prob(0.5f)))
        {
            foreach (var victim in victims)
                _transform.SetCoordinates(victim, dest);
            return true;
        }

        if (thrower is not { } user)
            return false;

        _transform.SetCoordinates(user, dest);
        return true;
    }
}

/// <summary>
///     Raised on produce splattering at <see cref="Coords"/> (vg13 splat_decal()), before its reagents splash there.
/// </summary>
[ByRefEvent]
public readonly record struct VgProduceSplatEvent(EntityCoordinates Coords);
