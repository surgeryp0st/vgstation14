using System.Linq;
using Content.Server.Atmos.Components;
using Content.Shared._VG.Body;
using Content.Shared._VG.Cleaning;
using Content.Shared._VG.Clothing;
using Content.Shared._VG.Disease;
using Content.Shared.Body.Components;
using Content.Shared.Body.Systems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Chemistry.Components;
using Content.Shared.Fluids;
using Content.Shared.Fluids.Components;
using Content.Shared.Hands;
using Content.Shared.Inventory;
using Content.Shared.Weapons.Melee.Events;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server._VG.Disease;

/// <summary>
///     vg13 disease spread (living_diseases.dm, helpers.dm, pathogen_cloud.dm): contact between mobs, what they touch
///     and stand in, and the air they breathe.
/// </summary>
public sealed partial class VgDiseaseSystem
{
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedInternalsSystem _internals = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedPuddleSystem _puddle = default!;
    [Dependency] private Content.Server._VG.Cleaning.VgFloorSystem _floor = default!;
    [Dependency] private VgClothingSystem _vgClothing = default!;
    [Dependency] private VgSterility _sterility = default!;
    [Dependency] private Content.Shared.Maps.TurfSystem _turf = default!;

    public const string CloudPrototype = "VgPathogenCloud";

    /// <summary>
    ///     vg13 pathogen cloud lifetime.
    /// </summary>
    private static readonly TimeSpan CloudLifetime = TimeSpan.FromSeconds(10);

    private static readonly TimeSpan CloudStep = TimeSpan.FromSeconds(1);

    private readonly HashSet<EntityUid> _tileEntities = new();

    private TimeSpan _nextItemSweep;

    private void InitializeSpread()
    {
        SubscribeLocalEvent<VgDiseaseCarrierComponent, VgContactEvent>(OnContact);
        SubscribeLocalEvent<VgDiseaseCarrierComponent, VgVomitedEvent>(OnVomited);
        SubscribeLocalEvent<VgDiseaseCarrierComponent, DidEquipHandEvent>(OnPickedUp);
        SubscribeLocalEvent<VgDiseaseCarrierComponent, AttackedEvent>(OnAttacked);
    }

    private void OnInfected(EntityUid uid, VgDisease disease)
    {
    }

    #region Contact

    /// <summary>
    ///     vg13 share_contact_diseases(): one side's protective clothing is enough to stop contact spread; both have to
    ///     be bleeding for blood spread (a bite counts as both).
    /// </summary>
    private void OnContact(Entity<VgDiseaseCarrierComponent> ent, ref VgContactEvent args)
    {
        if (!HasComp<VgDiseaseCarrierComponent>(args.Other))
            return;

        // vg13 handle_symptom_on_touch(), for both sides.
        TouchSymptoms(ent, ent, args.Other, args.Bump);
        TouchSymptoms(args.Other, ent, args.Other, args.Bump);

        var block = ContactSterile(ent, args.OwnPart) || ContactSterile(args.Other, args.OtherPart);
        var bleeding = (args.Bite || Bleeding(ent, args.OwnPart)) && (args.Bite || Bleeding(args.Other, args.OtherPart));
        ShareContactDiseases(ent, args.Other, block, bleeding);
    }

    private void TouchSymptoms(EntityUid mob, EntityUid toucher, EntityUid touched, bool bump)
    {
        foreach (var d in Diseases(mob).Values.ToList())
        {
            foreach (var e in d.Effects.ToList())
            {
                e.OnTouch(new VgEffectArgs(mob, d, e, this), toucher, touched, bump);
            }
        }
    }

    public void ShareContactDiseases(EntityUid a, EntityUid b, bool block, bool bleeding)
    {
        var fromA = Diseases(a).Values.ToList();
        var fromB = Diseases(b).Values.ToList();
        AssumeContactDiseases(b, fromA, a, block, bleeding);
        AssumeContactDiseases(a, fromB, b, block, bleeding);
    }

    /// <summary>
    ///     vg13 assume_contact_diseases(): contact pathogens get in unless blocked; colonizing ones on anyone in a
    ///     pressure suit; blood ones if bleeding and not blocked.
    /// </summary>
    public void AssumeContactDiseases(EntityUid mob, IEnumerable<VgDisease> diseases, EntityUid source, bool block, bool bleeding)
    {
        foreach (var d in diseases.ToList())
        {
            if (!block && (d.Spread & VgSpread.Contact) != 0)
                Infect(mob, d, notes: $"(Contact, from {ToPrettyString(source)})");
            else if ((d.Spread & VgSpread.Colony) != 0 && SuitableColony(mob))
                Infect(mob, d, notes: $"(Colonized, from {ToPrettyString(source)})");
            else if (!block && bleeding && (d.Spread & VgSpread.Blood) != 0)
                Infect(mob, d, notes: $"(Blood, from {ToPrettyString(source)})");
        }
    }

    /// <summary>
    ///     vg13 check_contact_sterility(): a worn item covering that part, rolling under its sterility.
    /// </summary>
    public bool ContactSterile(EntityUid mob, VgBodyParts part)
    {
        if (!_inventory.TryGetContainerSlotEnumerator(mob, out var slots))
            return false;

        while (slots.NextItem(out var item, out var slot))
        {
            if ((Coverage(item, slot.SlotFlags) & part) == 0)
                continue;
            if (_random.Prob(Math.Clamp(_sterility.Get(item) / 100f, 0, 1)))
                return true;
        }

        return false;
    }

    /// <summary>
    ///     vg13 check_airborne_sterility(): a mask or a helmet over the mouth, rolling under its sterility.
    /// </summary>
    public bool AirborneSterile(EntityUid mob)
    {
        foreach (var slot in new[] { "mask", "head" })
        {
            if (!_inventory.TryGetSlotEntity(mob, slot, out var item))
                continue;
            var flags = slot == "mask" ? SlotFlags.MASK : SlotFlags.HEAD;
            if ((Coverage(item.Value, flags) & VgBodyParts.Mouth) != 0 &&
                _random.Prob(Math.Clamp(_sterility.Get(item.Value) / 100f, 0, 1)))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    ///     The parts an item covers: its vg13 coverage if it has one, else what its slot covers.
    /// </summary>
    private VgBodyParts Coverage(EntityUid item, SlotFlags slot)
    {
        if (_vgClothing.Get(item) is { } vg)
            return vg.CoverageFlags;

        return slot switch
        {
            SlotFlags.GLOVES => VgBodyParts.Hands,
            SlotFlags.FEET => VgBodyParts.Feet,
            SlotFlags.MASK => VgBodyParts.Mouth,
            SlotFlags.EYES => VgBodyParts.Eyes,
            SlotFlags.EARS => VgBodyParts.Ears,
            SlotFlags.HEAD => VgBodyParts.Head,
            SlotFlags.INNERCLOTHING or SlotFlags.OUTERCLOTHING => VgBodyParts.FullTorso | VgBodyParts.Arms | VgBodyParts.Legs,
            _ => VgBodyParts.None,
        };
    }

    /// <summary>
    ///     vg13 check_bodypart_bleeding(): a bleeding limb on that part.
    /// </summary>
    public bool Bleeding(EntityUid mob, VgBodyParts part)
    {
        if (!TryComp<VgBodyComponent>(mob, out var body))
            return false;

        foreach (var limb in body.Limbs.Values)
        {
            if ((limb.BodyPart & part) != 0 && (limb.Status & VgLimbStatus.Bleeding) != 0)
                return true;
        }

        return false;
    }

    /// <summary>
    ///     vg13 suitable_colony(): a suit that holds pressure.
    /// </summary>
    public bool SuitableColony(EntityUid mob)
    {
        return _inventory.TryGetSlotEntity(mob, "outerClothing", out var suit) &&
               TryComp<PressureProtectionComponent>(suit, out var pressure) && (pressure.LowPressureMultiplier > 1 || pressure.LowPressureModifier > 0);
    }

    #endregion

    #region Things

    /// <summary>
    ///     vg13 item infect_disease2(): a copy of the pathogen on a thing, if it gets past its sterility and the
    ///     infection chance. On items it dies off after infection chance / 10 minutes.
    /// </summary>
    public bool Contaminate(EntityUid thing, VgDisease disease, bool forced = false, bool decay = true)
    {
        if (disease.Spread == VgSpread.None)
            return false;
        if (_random.Prob(Math.Clamp(_sterility.Get(thing) / 100f, 0, 1)))
            return false;

        var comp = EnsureComp<VgPathogenContaminatedComponent>(thing);
        if (comp.Diseases.ContainsKey(disease.Key))
            return false;
        if (!forced && !_random.Prob(Math.Clamp(disease.InfectionChance / 100f, 0, 1)))
            return false;

        var copy = disease.Copy();
        comp.Diseases[copy.Key] = copy;
        if (decay)
            comp.Expires[copy.Key] = _timing.CurTime + TimeSpan.FromMinutes(disease.InfectionChance / 10f);
        return true;
    }

    /// <summary>
    ///     vg13 <c>virus2 |= virus_copylist(mob.virus2)</c>: everything the mob carries onto a thing.
    /// </summary>
    public void ContaminateWithAll(EntityUid thing, EntityUid carrier)
    {
        foreach (var d in Diseases(carrier).Values.ToList())
        {
            if (d.Spread == VgSpread.None)
                continue;
            var comp = EnsureComp<VgPathogenContaminatedComponent>(thing);
            comp.Diseases.TryAdd(d.Key, d.Copy());
        }
    }

    /// <summary>
    ///     vg13 blood_splatter() from a mob: its blood-borne pathogens onto the blood it left.
    /// </summary>
    public void BloodMess(EntityUid mess, EntityUid mob)
    {
        foreach (var d in Diseases(mob).Values.ToList())
        {
            if ((d.Spread & VgSpread.Blood) == 0)
                continue;
            var comp = EnsureComp<VgPathogenContaminatedComponent>(mess);
            comp.Diseases.TryAdd(d.Key, d.Copy());
        }
    }

    /// <summary>
    ///     vg13 blood_splatter() from spilled blood: the pathogens in its data["virus2"] onto the splatter.
    /// </summary>
    public void BloodMess(EntityUid mess, IEnumerable<ReagentData>? data)
    {
        if (data?.OfType<VgPathogenData>().FirstOrDefault() is not { Strains.Count: > 0 } tag)
            return;

        foreach (var key in tag.Strains)
        {
            if (Strain(key) is not { } d)
                continue;
            var comp = EnsureComp<VgPathogenContaminatedComponent>(mess);
            comp.Diseases.TryAdd(d.Key, d);
        }
    }

    public IReadOnlyDictionary<string, VgDisease> Contamination(EntityUid thing)
    {
        return TryComp<VgPathogenContaminatedComponent>(thing, out var comp) ? comp.Diseases : new Dictionary<string, VgDisease>();
    }

    public void Decontaminate(EntityUid thing)
    {
        RemComp<VgPathogenContaminatedComponent>(thing);
    }

    /// <summary>
    ///     vg13 disease_contact(): touching a thing may catch what's on it, and leaves the toucher's contact pathogens
    ///     on it unless that part is protected.
    /// </summary>
    public void ThingContact(EntityUid thing, EntityUid mob, VgBodyParts part)
    {
        foreach (var d in Contamination(thing).Values.ToList())
        {
            if ((d.Spread & VgSpread.Colony) != 0 && SuitableColony(mob))
            {
                Infect(mob, d, notes: $"(Colonized, from touching {ToPrettyString(thing)})");
                continue;
            }

            if (ContactSterile(mob, part))
                continue;
            if ((d.Spread & VgSpread.Contact) != 0)
                Infect(mob, d, notes: $"(Contact, from touching {ToPrettyString(thing)})");
            else if ((d.Spread & VgSpread.Blood) != 0 && Bleeding(mob, part))
                Infect(mob, d, notes: $"(Blood, from touching {ToPrettyString(thing)})");
        }

        var block = ContactSterile(mob, part);
        foreach (var d in Diseases(mob).Values.ToList())
        {
            if ((d.Spread & VgSpread.Colony) != 0 || !block && (d.Spread & VgSpread.Contact) != 0)
                Contaminate(thing, d);
        }
    }

    private void OnPickedUp(Entity<VgDiseaseCarrierComponent> ent, ref DidEquipHandEvent args)
    {
        ThingContact(args.Equipped, ent, VgBodyParts.Hands);
    }

    /// <summary>
    ///     vg13 human_defense: an item that hits a mob touches the part it hit.
    /// </summary>
    private void OnAttacked(Entity<VgDiseaseCarrierComponent> ent, ref AttackedEvent args)
    {
        if (args.Used == args.User)
            return;

        var zone = CompOrNull<Content.Shared._VG.Combat.VgIntentComponent>(args.User)?.Zone;
        ThingContact(args.Used, ent, VgLimbs.PartOf(zone));
    }

    private void OnVomited(Entity<VgDiseaseCarrierComponent> ent, ref VgVomitedEvent args)
    {
        ContaminateFloor(ent);
    }

    /// <summary>
    ///     Puts everything the mob carries into the mess on its tile (vomit, blood, mucus).
    /// </summary>
    public void ContaminateFloor(EntityUid mob)
    {
        if (Diseases(mob).Count == 0)
            return;

        foreach (var mess in TileEntities(mob))
        {
            if (HasComp<VgCleanableComponent>(mess))
                ContaminateWithAll(mess, mob);
        }
    }

    /// <summary>
    ///     A mess under the mob carrying what it has (vg13 mucus and viral sputum decals, with the mob's virus2).
    /// </summary>
    public void MessInfected(EntityUid mob, EntProtoId mess)
    {
        if (_floor.TryFloor(Transform(mob).Coordinates, out var tile))
            ContaminateWithAll(_floor.MakeMess(mess, tile.Value), mob);
    }

    /// <summary>
    ///     vg13 sneeze: infected mucus under the mob.
    /// </summary>
    public void Mucus(EntityUid mob)
    {
        MessInfected(mob, "VgMucus");
    }

    /// <summary>
    ///     vg13 drip(): a drop of the mob's own blood, carrying what it has.
    /// </summary>
    public void Drip(EntityUid mob, float amount = 1)
    {
        if (!TryComp<BloodstreamComponent>(mob, out var bloodstream) || bloodstream.BloodReferenceSolution.Contents.Count == 0)
            return;

        var reagent = bloodstream.BloodReferenceSolution.Contents[0];

        EntityManager.System<BloodstreamSystem>().TryModifyBloodLevel((mob, bloodstream), Content.Shared.FixedPoint.FixedPoint2.New(-amount));
        var dna = TryComp<Content.Shared.Forensics.Components.DnaComponent>(mob, out var mobDna) && mobDna.DNA is { } strand ? new[] { strand } : null;
        var color = _proto.TryIndex<Content.Shared.Chemistry.Reagent.ReagentPrototype>(reagent.Reagent.Prototype, out var blood)
            ? blood.SubstanceColor
            : Color.FromHex("#A10808");
        if (_floor.BloodSplatter(Transform(mob).Coordinates, color, dna, large: false) is { } drop)
            ContaminateWithAll(drop, mob);
    }

    private HashSet<EntityUid> TileEntities(EntityUid mob)
    {
        _tileEntities.Clear();
        var xform = Transform(mob);
        if (xform.GridUid is not { } grid || !TryComp<MapGridComponent>(grid, out var gridComp))
            return _tileEntities;

        var tile = _map.TileIndicesFor(grid, gridComp, xform.Coordinates);
        _lookup.GetLocalEntitiesIntersecting(grid, tile, _tileEntities, gridComp: gridComp);
        _tileEntities.Remove(mob);
        return _tileEntities;
    }

    /// <summary>
    ///     vg13 find_nearby_disease(): pathogens on the floor under the mob (its feet, or its body lying down).
    /// </summary>
    private void FindNearbyDisease(Entity<VgDiseaseCarrierComponent> ent)
    {
        var lying = _standing.IsDown(ent.Owner);
        var part = lying ? VgBodyParts.FullTorso : VgBodyParts.Feet;
        bool? block = null;
        bool? bleeding = null;

        foreach (var thing in TileEntities(ent).ToList())
        {
            if (!TryComp<VgPathogenContaminatedComponent>(thing, out var comp) || !HasComp<VgCleanableComponent>(thing))
                continue;

            block ??= ContactSterile(ent, part);
            bleeding ??= Bleeding(ent, part);
            AssumeContactDiseases(ent, comp.Diseases.Values, thing, block.Value, bleeding.Value);
        }
    }

    #endregion

    #region Air

    /// <summary>
    ///     vg13 breath_airborne_diseases(): breathing without a mask or internals, a mob catches pathogens from clouds
    ///     next to it and airborne ones in puddles under it; then breathes out its own airborne pathogens.
    /// </summary>
    public void BreatheAirborneDiseases(EntityUid mob)
    {
        if (_mobState.IsDead(mob) || _internals.AreInternalsWorking(mob) || AirborneSterile(mob))
            return;

        var xform = Transform(mob);
        if (xform.GridUid is not { } grid || xform.ParentUid != grid || !TryComp<MapGridComponent>(grid, out var gridComp))
            return;

        var here = _map.TileIndicesFor(grid, gridComp, xform.Coordinates);
        var clouds = EntityQueryEnumerator<VgPathogenCloudComponent, TransformComponent>();
        while (clouds.MoveNext(out var cloudUid, out var cloud, out var cloudXform))
        {
            if (cloudXform.GridUid != grid)
                continue;
            if (cloud.SourceIsCarrier && cloud.Source == mob && !cloud.Modified)
                continue;

            var at = _map.TileIndicesFor(grid, gridComp, cloudXform.Coordinates);
            if (Math.Abs(at.X - here.X) > 1 || Math.Abs(at.Y - here.Y) > 1)
                continue;

            // vg13: Anima Syndrome lets clouds carry pathogens that aren't airborne.
            foreach (var d in cloud.Diseases.Values.ToList())
            {
                Infect(mob, d, notes: $"(Airborne, from a pathogenic cloud{(cloud.Source is { } s ? $" created by {ToPrettyString(s)}" : "")})");
            }
        }

        foreach (var thing in TileEntities(mob).ToList())
        {
            if (!TryComp<VgPathogenContaminatedComponent>(thing, out var comp) || !HasComp<VgCleanableComponent>(thing))
                continue;

            foreach (var d in comp.Diseases.Values.ToList())
            {
                if ((d.Spread & VgSpread.Airborne) != 0)
                    Infect(mob, d, notes: $"(Airborne, from {ToPrettyString(thing)})");
            }
        }

        SpreadAirborneDiseases(mob);
    }

    /// <summary>
    ///     vg13 spread_airborne_diseases(): a core cloud per 40 average infection chance of the airborne pathogens.
    /// </summary>
    public void SpreadAirborneDiseases(EntityUid mob)
    {
        var airborne = Diseases(mob).Values.Where(d => (d.Spread & VgSpread.Airborne) != 0).ToList();
        if (airborne.Count == 0)
            return;

        var strength = MathF.Round(airborne.Sum(d => d.InfectionChance) / airborne.Count);
        while (strength > 0)
        {
            SpawnCloud(Transform(mob).Coordinates, mob, airborne);
            strength -= 40;
        }
    }

    /// <summary>
    ///     vg13 pathogen_cloud/core/New(): heads for a random tile within (average infection chance / 20 - 1).
    /// </summary>
    public EntityUid? SpawnCloud(EntityCoordinates coords, EntityUid? source, IEnumerable<VgDisease> diseases, bool sourceIsCarrier = true)
    {
        var list = diseases.ToList();
        if (list.Count == 0)
            return null;

        var uid = Spawn(CloudPrototype, coords);
        var cloud = EnsureComp<VgPathogenCloudComponent>(uid);
        foreach (var d in list)
        {
            cloud.Diseases.TryAdd(d.Key, d.Copy());
        }

        cloud.Source = source;
        cloud.SourceIsCarrier = sourceIsCarrier;
        cloud.Expires = _timing.CurTime + CloudLifetime;
        cloud.NextMove = _timing.CurTime + CloudStep;

        var xform = Transform(uid);
        if (xform.GridUid is { } grid && TryComp<MapGridComponent>(grid, out var gridComp))
        {
            var strength = MathF.Round(list.Sum(d => d.InfectionChance) / list.Count);
            var range = (int) Math.Max(0, strength / 20 - 1);
            var here = _map.TileIndicesFor(grid, gridComp, xform.Coordinates);
            cloud.Target = here + new Vector2i(_random.Next(-range, range + 1), _random.Next(-range, range + 1));
        }
        else
        {
            cloud.Moving = false;
        }

        return uid;
    }

    private void UpdateClouds()
    {
        var now = _timing.CurTime;
        var clouds = EntityQueryEnumerator<VgPathogenCloudComponent, TransformComponent>();
        var expired = new List<EntityUid>();
        var moving = new List<(EntityUid, VgPathogenCloudComponent)>();
        while (clouds.MoveNext(out var uid, out var cloud, out var xform))
        {
            if (now >= cloud.Expires)
            {
                expired.Add(uid);
                continue;
            }

            if (cloud.Core && cloud.Moving && now >= cloud.NextMove)
                moving.Add((uid, cloud));
        }

        foreach (var uid in expired)
        {
            QueueDel(uid);
        }

        foreach (var (uid, cloud) in moving)
        {
            if (TerminatingOrDeleted(uid))
                continue;
            StepCloud(uid, cloud);
        }
    }

    /// <summary>
    ///     vg13 core cloud movement: absorb the still clouds here, leave one behind, step on (75% towards the target).
    ///     At the target it absorbs the other cores that stopped there and stops.
    /// </summary>
    private void StepCloud(EntityUid uid, VgPathogenCloudComponent cloud)
    {
        cloud.NextMove = _timing.CurTime + CloudStep;
        var xform = Transform(uid);
        if (xform.GridUid is not { } grid || !TryComp<MapGridComponent>(grid, out var gridComp))
        {
            cloud.Moving = false;
            return;
        }

        var here = _map.TileIndicesFor(grid, gridComp, xform.Coordinates);
        _tileEntities.Clear();
        _lookup.GetLocalEntitiesIntersecting(grid, here, _tileEntities, gridComp: gridComp);

        if (here != cloud.Target)
        {
            foreach (var other in _tileEntities)
            {
                if (other == uid || !TryComp<VgPathogenCloudComponent>(other, out var o) || o.Core)
                    continue;
                Absorb(cloud, o);
                QueueDel(other);
            }

            var trail = Spawn(CloudPrototype, xform.Coordinates);
            var still = EnsureComp<VgPathogenCloudComponent>(trail);
            foreach (var (key, d) in cloud.Diseases)
            {
                still.Diseases[key] = d.Copy();
            }

            still.Source = cloud.Source;
            still.SourceIsCarrier = cloud.SourceIsCarrier;
            still.Modified = cloud.Modified;
            still.Core = false;
            still.Moving = false;
            still.Expires = _timing.CurTime + CloudLifetime;

            Vector2i step;
            if (_random.Prob(0.75f))
                step = new Vector2i(Math.Sign(cloud.Target.X - here.X), Math.Sign(cloud.Target.Y - here.Y));
            else
                step = new Vector2i(_random.Next(-1, 2), _random.Next(-1, 2));

            var to = here + step;
            if (step == Vector2i.Zero)
                return;
            if (!_map.TryGetTileRef(grid, gridComp, to, out var toTile) || toTile.Tile.IsEmpty ||
                _turf.IsTileBlocked(toTile, Content.Shared.Physics.CollisionGroup.Impassable))
            {
                return;
            }

            _transformSystem.SetCoordinates(uid, new EntityCoordinates(grid, _map.TileCenterToVector((grid, gridComp), to)));
            return;
        }

        foreach (var other in _tileEntities)
        {
            if (other == uid || !TryComp<VgPathogenCloudComponent>(other, out var o) || !o.Core || o.Moving)
                continue;
            Absorb(cloud, o);
            QueueDel(other);
        }

        cloud.Moving = false;
    }

    private static void Absorb(VgPathogenCloudComponent cloud, VgPathogenCloudComponent other)
    {
        foreach (var (key, d) in other.Diseases)
        {
            if (cloud.Diseases.ContainsKey(key))
                continue;
            cloud.Diseases[key] = d.Copy();
            cloud.Modified = true;
        }
    }

    /// <summary>
    ///     Pathogens die off items in time (vg13 remove_disease2() after infection chance / 10 minutes).
    /// </summary>
    private void SweepContaminatedItems()
    {
        var now = _timing.CurTime;
        if (now < _nextItemSweep)
            return;
        _nextItemSweep = now + TimeSpan.FromSeconds(5);

        var query = EntityQueryEnumerator<VgPathogenContaminatedComponent>();
        var empty = new List<EntityUid>();
        while (query.MoveNext(out var uid, out var comp))
        {
            foreach (var (key, at) in comp.Expires.ToList())
            {
                if (at > now)
                    continue;
                comp.Expires.Remove(key);
                comp.Diseases.Remove(key);
            }

            if (comp.Diseases.Count == 0)
                empty.Add(uid);
        }

        foreach (var uid in empty)
        {
            RemComp<VgPathogenContaminatedComponent>(uid);
        }
    }

    #endregion
}
