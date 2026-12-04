using System.Linq;
using Content.Shared._VG.Botany.Bees;
using Content.Shared._VG.Botany.Hydroponics;
using Content.Shared._VG.Kitchen;
using Content.Shared._VG.Popups;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.FixedPoint;
using Content.Shared.Interaction;
using Content.Shared.Maps;
using Content.Shared.Physics;
using Content.Shared.Tag;
using Content.Shared.Tools.Systems;
using Content.Shared.Weapons.Melee.Events;
using Robust.Server.Audio;
using Robust.Server.GameObjects;
using Robust.Shared.Audio;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._VG.Botany.Bees;

/// <summary>
///     vg13 /obj/machinery/apiary (bees_apiary.dm): a hive that raises bees on nutrients, sends them out to pollinate,
///     turns their pollen into honey and royal jelly, gets poisoned by toxic plants, and is harvested for honeycombs.
///     Wild hives are broken open instead; angry hives only send out killers.
/// </summary>
public sealed class VgApiarySystem : EntitySystem
{
    [Dependency] private AppearanceSystem _appearance = default!;
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private MapSystem _map = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private SharedToolSystem _tool = default!;
    [Dependency] private TagSystem _tag = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private VgBeeSystem _bees = default!;
    [Dependency] private VgPopupSystem _vgPopup = default!;

    /// <summary>vg13 EXILE_RESTRICTION: a new hive is kept for homeless queens for 20 s.</summary>
    private static readonly TimeSpan ExileRestriction = TimeSpan.FromSeconds(20);

    /// <summary>vg13 reserve_apiary(): a swarm has 30 s to reach the hive it claimed.</summary>
    private static readonly TimeSpan ReserveTime = TimeSpan.FromSeconds(30);

    private static readonly SoundSpecifier BeeSound = new SoundPathSpecifier("/Audio/_VG/Effects/bees.ogg");
    private static readonly SoundSpecifier Deconstruct = new SoundPathSpecifier("/Audio/_VG/Items/Deconstruct.ogg");
    private static readonly SoundSpecifier Sand = new SoundCollectionSpecifier("VgFootstepSand");

    private static readonly ProtoId<TagPrototype> Hatchet = "BotanyHatchet";
    private static readonly ProtoId<ReagentPrototype> Nutriment = "Nutriment";
    private static readonly ProtoId<ReagentPrototype> Sugar = "Sugar";
    private static readonly ProtoId<ReagentPrototype> Mutagen = "UnstableMutagen";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgApiaryComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<VgApiaryComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<VgApiaryComponent, InteractHandEvent>(OnInteractHand);
        SubscribeLocalEvent<VgApiaryComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<VgApiaryComponent, AttackedEvent>(OnAttacked);
        SubscribeLocalEvent<VgApiaryComponent, DamageChangedEvent>(OnDamaged);
        SubscribeLocalEvent<VgApiaryComponent, AnchorStateChangedEvent>(OnAnchor);
        SubscribeLocalEvent<VgApiaryComponent, VgApiaryHarvestDoAfterEvent>(OnHarvestDoAfter);
        SubscribeLocalEvent<VgApiaryComponent, VgApiaryDismantleDoAfterEvent>(OnDismantleDoAfter);
        SubscribeLocalEvent<VgApiaryComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<VgWildApiaryBuildComponent, MapInitEvent>(OnBuildInit);
        SubscribeLocalEvent<VgWildApiaryBuildComponent, InteractHandEvent>(OnBuildInteractHand);
        SubscribeLocalEvent<VgWildApiaryBuildComponent, DamageChangedEvent>(OnBuildDamaged);
    }

    private void Self(EntityUid user, string key, params (string, object)[] args)
    {
        _vgPopup.Self(user, Loc.GetString(key, args), null);
    }

    private VgBeeSpeciesPrototype SpeciesOf(VgApiaryComponent comp) => _bees.SpeciesOf(comp.Species);

    private string SpeciesName(VgApiaryComponent comp, bool plural = true)
    {
        var species = SpeciesOf(comp);
        return Loc.GetString(plural ? species.CommonNamePlural : species.CommonName);
    }

    private static readonly EntProtoId BeezeezProto = "VgFoodBeezeez";

    /// <summary>vg13 /obj/item/weapon/reagent_containers/food/snacks/beezeez and its subtypes.</summary>
    private bool IsBeezeez(EntityUid uid)
    {
        if (MetaData(uid).EntityPrototype is not { } proto)
            return false;
        foreach (var (id, _) in _proto.EnumerateAllParents<EntityPrototype>(proto.ID, includeSelf: true))
        {
            if (id == BeezeezProto)
                return true;
        }

        return false;
    }

    private bool Occupied(VgApiaryComponent comp) => comp.QueensInside > 0 || comp.WorkersInside > 0;

    #region Setup

    private void OnMapInit(Entity<VgApiaryComponent> ent, ref MapInitEvent args)
    {
        ent.Comp.OpenForExile = _timing.CurTime + ExileRestriction;
        ent.Comp.NextCycle = _timing.CurTime + ent.Comp.CycleDelay;
        UpdateIcon(ent);
    }

    private void OnShutdown(Entity<VgApiaryComponent> ent, ref ComponentShutdown args)
    {
        // vg13 Destroy(): the bugs out there become homeless.
        foreach (var bee in ent.Comp.BeesOutside)
        {
            bee.Home = null;
            if (bee.Swarm is { } swarm && TryComp<VgBeeSwarmComponent>(swarm, out var comp))
                comp.Home = null;
        }
    }

    private Solution? Honey(EntityUid uid, VgApiaryComponent comp)
    {
        return _solutions.TryGetSolution(uid, comp.Solution, out _, out var solution) ? solution : null;
    }

    private void SetHoney(EntityUid uid, VgApiaryComponent comp)
    {
        if (_solutions.TryGetSolution(uid, comp.Solution, out var soln, out _))
            _solutions.UpdateChemicals(soln.Value);
    }

    /// <summary>vg13 update_icon(): the body (anchored or not) and a honey overlay in the honey's colour.</summary>
    public void UpdateIcon(Entity<VgApiaryComponent> ent)
    {
        var comp = ent.Comp;
        var regular = comp.Wild == 0;
        var state = comp.Icon + (regular && Transform(ent).Anchored ? "-anchored" : "");
        _appearance.SetData(ent, VgApiaryVisuals.State, state);

        var honey = "";
        if (regular && Honey(ent, comp) is { } solution)
        {
            var volume = solution.Volume.Float();
            var level = volume switch
            {
                >= 90 => 3,
                >= 60 => 2,
                >= 30 => 1,
                _ => 0,
            };
            if (level > 0)
            {
                honey = $"{comp.Icon}_honey_{level}";
                _appearance.SetData(ent, VgApiaryVisuals.HoneyColor, solution.GetColor(_proto));
            }
        }

        _appearance.SetData(ent, VgApiaryVisuals.Honey, honey);
    }

    private void OnAnchor(Entity<VgApiaryComponent> ent, ref AnchorStateChangedEvent args)
    {
        UpdateIcon(ent);
    }

    private void OnExamined(Entity<VgApiaryComponent> ent, ref ExaminedEvent args)
    {
        var comp = ent.Comp;
        var name = SpeciesName(comp);
        if (!Occupied(comp))
            args.PushMarkup(Loc.GetString("vg-apiary-examine-empty", ("bees", name)));
        else
        {
            if (comp.WorkersInside < 10)
                args.PushMarkup(Loc.GetString("vg-apiary-examine-few", ("bees", name)));
            else if (comp.WorkersInside > 35)
                args.PushMarkup(Loc.GetString("vg-apiary-examine-crowded", ("bees", name)));
            else
                args.PushMarkup(Loc.GetString("vg-apiary-examine-buzzing"));

            if (comp.NutriLevel < 0)
                args.PushMarkup(Loc.GetString("vg-apiary-examine-starving", ("bees", name)));
            else if (comp.NutriLevel < 10)
                args.PushMarkup(Loc.GetString("vg-apiary-examine-hungry", ("bees", name)));
            if (comp.Beezeez > 0)
                args.PushMarkup(Loc.GetString("vg-apiary-examine-beezeez", ("bees", name)));
            if (comp.Toxic > 5)
            {
                var key = comp.Toxic < 33 ? "vg-apiary-examine-toxic-1" : comp.Toxic < 50 ? "vg-apiary-examine-toxic-2" : "vg-apiary-examine-toxic-3";
                args.PushMarkup(Loc.GetString(key, ("bees", name)));
            }
        }

        if (SpeciesOf(comp).WorkerProduct is { } product && Honey(ent, comp) is { } solution && solution.Volume >= 30)
        {
            var reagent = _proto.Index(product).LocalizedName;
            var volume = solution.Volume.Float();
            var key = volume >= 90 ? "vg-apiary-examine-honey-3" : volume >= 60 ? "vg-apiary-examine-honey-2" : "vg-apiary-examine-honey-1";
            args.PushMarkup(Loc.GetString(key, ("reagent", reagent)));
        }
    }

    #endregion

    #region Interaction

    /// <summary>vg13 attack_hand(): harvesting the honeycombs, which angers the bees.</summary>
    private void OnInteractHand(Entity<VgApiaryComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled)
            return;
        args.Handled = true;
        var comp = ent.Comp;
        if (comp.Wild != 0)
        {
            Self(args.User, "vg-apiary-wild-hand");
            return;
        }

        if (Honey(ent, comp) is not { } honey || honey.Volume <= 0)
        {
            Self(args.User, "vg-apiary-no-honey");
            return;
        }

        _vgPopup.Visible(args.User, Loc.GetString("vg-apiary-harvest-start-others", ("user", args.User)),
            Loc.GetString("vg-apiary-harvest-start-self"), null);
        if (Occupied(comp) && SpeciesOf(comp).Angery)
        {
            _vgPopup.Visible(ent, Loc.GetString("vg-apiary-angry", ("bees", SpeciesName(comp))), null, null);
            AngrySwarm(ent, args.User);
        }

        _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, args.User, TimeSpan.FromSeconds(5),
            new VgApiaryHarvestDoAfterEvent(), ent, ent) { BreakOnMove = true, NeedHand = true });
    }

    private void OnHarvestDoAfter(Entity<VgApiaryComponent> ent, ref VgApiaryHarvestDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled)
            return;
        args.Handled = true;
        Self(args.User, HarvestHoneycombs(ent) ? "vg-apiary-harvested" : "vg-apiary-harvested-none");
    }

    private void OnInteractUsing(Entity<VgApiaryComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;
        var comp = ent.Comp;
        var used = args.Used;
        var user = args.User;

        if (HasComp<VgPlantAnalyzerComponent>(used))
        {
            args.Handled = true;
            Self(user, "vg-apiary-analyzer", ("apiary", ent.Owner));
            return;
        }

        if (comp.Wild != 0)
        {
            if (HasComp<VgQueenBeePacketComponent>(used))
            {
                args.Handled = true;
                Self(user, "vg-apiary-wild-queen");
            }
            else if (IsBeezeez(used))
            {
                args.Handled = true;
                Self(user, "vg-apiary-wild-beezeez");
            }

            return;
        }

        if (TryComp<VgQueenBeePacketComponent>(used, out var packet))
        {
            args.Handled = true;
            if (packet.BefriendUser)
                comp.Friend = user;
            comp.NutriLevel = Math.Max(15, comp.NutriLevel + 15);
            if (comp.Species == null || !Occupied(comp))
                comp.Species = packet.Species;
            comp.QueensInside++;
            QueueDel(used);
            Self(user, "vg-apiary-queen", ("apiary", ent.Owner));
            return;
        }

        if (IsBeezeez(used))
        {
            args.Handled = true;
            PourBeezeez(ent, used, user);
            return;
        }

        if (_tag.HasTag(used, Hatchet) || _tool.HasQuality(used, "Prying"))
        {
            args.Handled = true;
            _vgPopup.Visible(user, Loc.GetString("vg-apiary-dismantle-start-others", ("user", user)),
                Loc.GetString("vg-apiary-dismantle-start-self"), null);
            if (Occupied(comp) && SpeciesOf(comp).Angery)
            {
                _vgPopup.Visible(ent, Loc.GetString("vg-apiary-angry", ("bees", SpeciesName(comp))), null, null);
                AngrySwarm(ent, user);
            }

            _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user, TimeSpan.FromSeconds(5),
                new VgApiaryDismantleDoAfterEvent(), ent, ent, used) { BreakOnMove = true, NeedHand = true });
            return;
        }

        if (TryComp<VgBeeNetComponent>(used, out var net))
        {
            args.Handled = true;
            EmptyNet(ent, (used, net), user);
        }
    }

    /// <summary>vg13: BeezEez pellets, ten a unit of nutriment, and an empty packet back in hand.</summary>
    private void PourBeezeez(Entity<VgApiaryComponent> ent, EntityUid packet, EntityUid user)
    {
        var amount = 0f;
        if (_solutions.TryGetSolution(packet, "food", out var soln, out var solution))
        {
            amount = _solutions.RemoveReagent(soln.Value, Nutriment, FixedPoint2.New(3)).Float();
        }

        if (amount <= 0)
        {
            Self(user, "vg-apiary-beezeez-empty", ("packet", packet));
            return;
        }

        ent.Comp.Beezeez += amount * 10;
        Self(user, Occupied(ent.Comp) ? "vg-apiary-beezeez" : "vg-apiary-beezeez-nobees", ("apiary", ent.Owner));
        _audio.PlayPvs(Sand, ent, AudioParams.Default.WithVariation(0.05f));
        var coords = Transform(user).Coordinates;
        QueueDel(packet);
        var trash = Spawn("VgTrashBeezeez", coords);
        EntityManager.System<Content.Shared.Hands.EntitySystems.SharedHandsSystem>().PickupOrDrop(user, trash);
    }

    private void OnDismantleDoAfter(Entity<VgApiaryComponent> ent, ref VgApiaryDismantleDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled)
            return;
        args.Handled = true;
        var coords = Transform(ent).Coordinates;
        if (ent.Comp.Kit is { } kit)
            Spawn(kit, coords);
        Self(args.User, HarvestHoneycombs(ent) ? "vg-apiary-dismantled-honey" : "vg-apiary-dismantled");
        _audio.PlayPvs(Deconstruct, coords, AudioParams.Default.WithVariation(0.05f));
        EmptyHive(ent);
        QueueDel(ent);
    }

    /// <summary>vg13: whatever hits a hive angers it; wild hives break.</summary>
    private void OnAttacked(Entity<VgApiaryComponent> ent, ref AttackedEvent args)
    {
        if (Occupied(ent.Comp) || ent.Comp.BeesOutside.Count > 0)
            AngrySwarm(ent, args.User);
    }

    private void OnDamaged(Entity<VgApiaryComponent> ent, ref DamageChangedEvent args)
    {
        if (!args.DamageIncreased || args.DamageDelta is not { } delta)
            return;
        var amount = delta.GetTotal().Float();
        _damageable.ClearAllDamage(ent.Owner);
        if (args.Origin is { } origin && !HasComp<VgBeeSwarmComponent>(origin))
            AngrySwarm(ent, origin);
        if (ent.Comp.Wild == 0)
            return;

        ent.Comp.Health -= amount;
        if (ent.Comp.Health > 0)
            return;
        _vgPopup.Visible(ent, Loc.GetString("vg-apiary-falls-apart", ("apiary", ent.Owner)), null, null);
        EmptyHive(ent);
        HarvestHoneycombs(ent);
        QueueDel(ent);
    }

    #endregion

    #region Hive

    /// <summary>vg13 enterHive(): a bug comes home with its pollen, which becomes honey, jelly and the plants' chems.</summary>
    public void EnterHive(Entity<VgApiaryComponent> ent, VgBee bee)
    {
        var comp = ent.Comp;
        comp.BeesOutside.Remove(bee);
        if (bee.Queen)
        {
            comp.QueensInside++;
            if (bee.Colonizing)
            {
                comp.ReservedBy = null;
                comp.NutriLevel = Math.Max(15, comp.NutriLevel + 15);
            }
        }
        else
        {
            comp.WorkersInside++;
        }

        comp.Species ??= bee.Species;
        var species = SpeciesOf(comp);
        bee.Home = ent;
        bee.Swarm = null;
        bee.Health = bee.MaxHealth;

        if (_solutions.TryGetSolution(ent.Owner, comp.Solution, out var soln, out var honey))
        {
            foreach (var seed in bee.Pollens)
            {
                AddPollen(soln.Value, honey, seed, comp.YieldMod);
                if (!comp.Pollen.Contains(seed))
                    comp.Pollen.Add(seed);
                var product = bee.Queen ? species.QueenProduct : species.WorkerProduct;
                if (product is { } p)
                    _solutions.TryAddReagent(soln.Value, p, FixedPoint2.New(0.75f * comp.YieldMod), out _);
                _solutions.TryAddReagent(soln.Value, Sugar, FixedPoint2.New(0.1f * comp.YieldMod), out _);
            }
        }

        if (bee.Toxins > comp.Toxic)
            comp.Toxic += bee.Toxins * 0.1f;
        UpdateIcon(ent);
    }

    /// <summary>
    ///     vg13: a quarter to one unit of each of a pollinated plant's chems (nutriment only as the juice of juicy
    ///     produce), making room in a full hive.
    /// </summary>
    private void AddPollen(Entity<SolutionComponent> soln, Solution honey, VgSeedData seed, float yieldMod)
    {
        var potency = MathF.Round(seed.Potency);
        var adds = new List<(ProtoId<ReagentPrototype>, float)>();
        foreach (var chem in seed.Chems)
        {
            ProtoId<ReagentPrototype> reagent = chem.Reagent;
            if (chem.Reagent == Nutriment)
            {
                if (seed.Products.Count == 0 || Juice(seed.Products[0]) is not { } juice)
                    continue;
                reagent = juice;
            }

            var total = chem.Amount;
            if (chem.Divisor > 0 && potency > 0)
                total += MathF.Round(potency / chem.Divisor);
            adds.Add((reagent, total));
        }

        if (adds.Sum(a => a.Item2) <= 0)
            return;
        foreach (var (reagent, total) in adds)
        {
            var amount = Math.Min(1, Math.Max(0.25f, total / 4));
            var overflow = amount + 0.25f + honey.Volume.Float() - honey.MaxVolume.Float();
            if (overflow > 0)
                _solutions.SplitSolution(soln, FixedPoint2.New(overflow)); // room for new reagents in a full hive
            _solutions.TryAddReagent(soln, reagent, FixedPoint2.New(amount * yieldMod), out _);
        }
    }

    private ProtoId<ReagentPrototype>? Juice(Robust.Shared.Prototypes.EntProtoId product)
    {
        foreach (var (id, _) in _proto.EnumerateAllParents<EntityPrototype>(product, includeSelf: true))
        {
            if (_proto.TryIndex<VgGrindPrototype>(id, out var grind))
                return grind.Juice;
        }

        return null;
    }

    /// <summary>vg13 harvest_honeycombs(): up to 8 combs sharing the hive's reagents.</summary>
    public bool HarvestHoneycombs(Entity<VgApiaryComponent> ent)
    {
        if (!_solutions.TryGetSolution(ent.Owner, ent.Comp.Solution, out var soln, out var honey) || honey.Volume < 1)
            return false;
        var species = SpeciesOf(ent.Comp);
        var count = Math.Min((int) MathF.Round(honey.Volume.Float() / 12.5f, MidpointRounding.ToZero) + 1, 8);
        var each = honey.Volume / count;
        var coords = Transform(ent).Coordinates;
        for (var i = 0; i < count; i++)
        {
            var comb = Spawn(species.Honeycomb, coords);
            if (!_solutions.TryGetSolution(comb, "food", out var combSoln, out _))
                continue;
            _solutions.RemoveAllSolution(combSoln.Value);
            _solutions.TryAddReagent(combSoln.Value, Nutriment, FixedPoint2.New(0.5f), out _);
            var part = _solutions.SplitSolution(soln.Value, each);
            _solutions.TryAddSolution(combSoln.Value, part);
            var authentic = EnsureComp<VgHoneycombComponent>(comb);
            authentic.Authentic = combSoln.Value.Comp.Solution.Contents.ToDictionary(r => r.Reagent.Prototype.Id, r => r.Quantity.Float());
        }

        UpdateIcon(ent);
        return true;
    }

    /// <summary>vg13 empty_beehive(): every bug inside comes out as one swarm.</summary>
    public void EmptyHive(Entity<VgApiaryComponent> ent)
    {
        var comp = ent.Comp;
        if (!Occupied(comp))
            return;
        var swarm = _bees.SpawnSwarm(Transform(ent).Coordinates);
        var species = comp.Species ?? VgBeeSystem.NormalBees;
        for (; comp.WorkersInside > 0; comp.WorkersInside--)
            _bees.AddBee(swarm, VgBee.Make(species, false), false);
        for (; comp.QueensInside > 0; comp.QueensInside--)
            _bees.AddBee(swarm, VgBee.Make(species, true), false);
        _bees.UpdateDamage(swarm);
    }

    /// <summary>vg13 angry_swarm(): the bugs out there go after the culprit, and every worker inside comes out.</summary>
    public void AngrySwarm(Entity<VgApiaryComponent> ent, EntityUid? culprit)
    {
        var comp = ent.Comp;
        if (!SpeciesOf(comp).Angery)
            return;
        foreach (var bee in comp.BeesOutside.ToList())
            _bees.AngerAt(bee, culprit);
        if (comp.WorkersInside <= 0)
            return;

        var swarm = _bees.SpawnSwarm(Transform(ent).Coordinates, ent);
        var species = comp.Species ?? VgBeeSystem.NormalBees;
        for (; comp.WorkersInside > 0; comp.WorkersInside--)
        {
            var bee = VgBee.Make(species, false, ent, comp);
            comp.BeesOutside.Add(bee);
            _bees.AddBee(swarm, bee, false);
        }

        _bees.MoodChange(swarm, VgBeeIntent.OutForEnemies, culprit);
        _bees.UpdateDamage(swarm);
    }

    /// <summary>vg13 reserve_apiary(): a homeless queen's swarm claims a hive for 30 s.</summary>
    public void Reserve(Entity<VgApiaryComponent> hive, EntityUid swarm)
    {
        hive.Comp.ReservedBy = swarm;
        hive.Comp.ReservedUntil = _timing.CurTime + ReserveTime;
    }

    /// <summary>vg13 apiary exile_swarm(): a second queen leaves with ten workers to settle an empty hive nearby.</summary>
    private bool ExileSwarm(Entity<VgApiaryComponent> ent, Entity<VgApiaryComponent> target)
    {
        var other = target.Comp;
        if (target.Owner == ent.Owner || other.Wild != 0 || _timing.CurTime < other.OpenForExile ||
            other.ReservedBy != null && _timing.CurTime < other.ReservedUntil ||
            other.QueensInside > 0 || other.BeesOutside.Any(b => b.Queen))
            return false;

        var comp = ent.Comp;
        var species = comp.Species ?? VgBeeSystem.NormalBees;
        var swarm = _bees.SpawnSwarm(Transform(ent).Coordinates, ent);
        var queen = VgBee.Make(species, true, ent, comp);
        comp.QueensInside--;
        _bees.AddBee(swarm, queen, false);
        for (var i = 0; i < 10; i++)
        {
            _bees.AddBee(swarm, VgBee.Make(species, false, ent, comp), false);
            comp.WorkersInside--;
        }

        _bees.UpdateDamage(swarm);
        // vg13 setHome(): the queen takes them to their new hive.
        queen.Colonizing = true;
        swarm.Comp.Destination = target;
        _bees.MoodChange(swarm, VgBeeIntent.Swarm, home: target);
        Reserve(target, swarm);
        return true;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<VgApiaryComponent>();
        var due = new List<Entity<VgApiaryComponent>>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (comp.ReservedBy is { } reserver && now >= comp.ReservedUntil)
            {
                comp.ReservedBy = null;
                // The swarm couldn't reach it: it's homeless now.
                if (TryComp<VgBeeSwarmComponent>(reserver, out var swarm) && swarm.Destination == uid)
                {
                    _vgPopup.Visible(reserver, Loc.GetString("vg-bee-lost"), null, null);
                    swarm.Destination = null;
                    _bees.MoodChange((reserver, swarm), VgBeeIntent.Roaming);
                }
            }

            if (now < comp.NextCycle)
                continue;
            comp.NextCycle = now + comp.CycleDelay;
            due.Add((uid, comp));
        }

        foreach (var hive in due)
        {
            if (TerminatingOrDeleted(hive))
                continue;
            if (hive.Comp.AngryProcess)
                ProcessAngry(hive);
            else
                Process(hive);
        }
    }

    /// <summary>vg13 apiary process(), every 10 s.</summary>
    public void Process(Entity<VgApiaryComponent> ent)
    {
        var comp = ent.Comp;
        if (!Occupied(comp))
            return;
        comp.Species ??= VgBeeSystem.NormalBees;
        var species = SpeciesOf(comp);
        if (!_solutions.TryGetSolution(ent.Owner, comp.Solution, out var soln, out var honey))
            return;

        if (comp.Beezeez > 0)
        {
            comp.Beezeez--;
            comp.NutriLevel++;
            if (comp.Toxic > 0)
                comp.Toxic--;
        }

        // Bees doing work need more nutrients; they eat a hundredth of the hive's reagents.
        comp.NutriLevel -= comp.WorkersInside / 20f + comp.QueensInside / 5f + comp.BeesOutside.Count / 10f;
        var eaten = _solutions.SplitSolution(soln.Value, honey.Volume / 100);
        comp.NutriLevel += 5 * eaten.Volume.Float();
        comp.NutriLevel = Math.Clamp(comp.NutriLevel, -10, 100);

        // Queens from royal jelly.
        if (species.QueenProduct is { } jelly && honey.GetTotalPrototypeQuantity(jelly) >= 0.5f && comp.NutriLevel > 10 &&
            comp.QueensInside < species.MaxQueenInside && comp.WorkersInside > 1)
        {
            comp.QueensInside++;
            _solutions.RemoveReagent(soln.Value, jelly, FixedPoint2.New(0.5f));
            comp.WorkersInside--;
        }

        if (comp.NutriLevel > 10 && comp.QueensInside > 0 && comp.WorkersInside < VgApiaryComponent.MaxBeesPerHive / 2)
        {
            comp.WorkersInside += comp.QueensInside;
        }
        else if (comp.NutriLevel < -5 && comp.WorkersInside >= 10)
        {
            // Starving: some die so the others can live.
            comp.NutriLevel += 3;
            comp.WorkersInside--;
            Spawn(species.Corpse, Transform(ent).Coordinates);
        }
        else if (comp.NutriLevel <= 0 && comp.BeesOutside.Count > 1)
        {
            // Low on food: call some bees back.
            var outside = comp.BeesOutside.ToList();
            for (var i = 0; i < Math.Max(1, (int) MathF.Round(outside.Count / 3f)) && i < outside.Count; i++)
                _bees.HomeCall(outside[i]);
        }

        // What they ate poisons them; mutagen mutates their stings.
        foreach (var reagent in eaten.Contents)
        {
            if (species.ToxicReagents.TryGetValue(reagent.Reagent.Prototype, out var factor))
                comp.Toxic += reagent.Quantity.Float() * factor;
            if (reagent.Reagent.Prototype == Mutagen)
                comp.Damage = MathF.Round(_random.NextFloat(0, 3));
        }

        if (comp.Toxic > 0)
            comp.Toxic -= 0.1f;
        comp.Toxic = Math.Clamp(comp.Toxic, 0, 100);

        if (_random.Prob(0.02f))
            PlayBuzz(ent, honey);
        UpdateIcon(ent);

        // Sending out bees.
        if (comp.WorkersInside >= 10 && comp.BeesOutside.Count < 11)
        {
            VgBee bee;
            if (species.QueenWanders && comp.QueensInside > 0 && comp.NutriLevel > 0 && comp.WorkersInside > 15 &&
                _random.Prob(Math.Clamp(comp.NutriLevel / 3 / 100, 0, 1)))
            {
                bee = VgBee.Make(comp.Species.Value, true, ent, comp);
                comp.QueensInside--;
            }
            else
            {
                bee = VgBee.Make(comp.Species.Value, false, ent, comp);
                comp.WorkersInside--;
            }

            SendOut(ent, bee, comp.Wild == 2 || species.Wild);
        }

        // A spare queen leaves to settle an empty hive nearby.
        if (comp.QueensInside > 1 && comp.WorkersInside >= 10)
        {
            foreach (var other in _lookup.GetEntitiesInRange<VgApiaryComponent>(Transform(ent).Coordinates, 5.5f))
            {
                if (ExileSwarm(ent, other))
                    break;
            }
        }
    }

    private void SendOut(Entity<VgApiaryComponent> ent, VgBee bee, bool wild)
    {
        var comp = ent.Comp;
        comp.BeesOutside.Add(bee);
        bee.Wild = wild;
        var swarm = _bees.SpawnSwarm(Transform(ent).Coordinates, ent);
        swarm.Comp.Friend = comp.Friend;
        _bees.AddBee(swarm, bee);
        var species = SpeciesOf(comp);
        var angry = bee.Wild || comp.Toxic > species.ToxicThresholdAnger && _random.Prob(Math.Clamp(comp.Toxic / 1.5f / 100, 0, 1));
        _bees.MoodChange(swarm, angry ? VgBeeIntent.OutForEnemies : VgBeeIntent.OutForPlants);
    }

    /// <summary>vg13 angry hive process(): back up to 20 workers on its own, and only killers go out.</summary>
    private void ProcessAngry(Entity<VgApiaryComponent> ent)
    {
        var comp = ent.Comp;
        if (!Occupied(comp))
            return;
        comp.Species ??= VgBeeSystem.NormalBees;
        if (comp.WorkersInside < 20)
            comp.WorkersInside += comp.QueensInside;
        if (_random.Prob(0.1f) && Honey(ent, comp) is { } honey)
            PlayBuzz(ent, honey);
        if (comp.WorkersInside >= 10 && comp.BeesOutside.Count < 15)
        {
            comp.WorkersInside--;
            SendOut(ent, VgBee.Make(comp.Species.Value, false, ent, comp), true);
        }
    }

    private void PlayBuzz(EntityUid uid, Solution honey)
    {
        var volume = Math.Min(20 + honey.Volume.Float(), 100) / 100;
        _audio.PlayPvs(BeeSound, uid, AudioParams.Default.WithVolume(Robust.Shared.Audio.Systems.SharedAudioSystem.GainToVolume(volume)).WithVariation(0.05f));
    }

    #endregion

    #region Nets

    /// <summary>vg13: emptying a bug net into a hive, up to 40 bugs a hive.</summary>
    private void EmptyNet(Entity<VgApiaryComponent> ent, Entity<VgBeeNetComponent> net, EntityUid user)
    {
        var comp = ent.Comp;
        if (net.Comp.Caught.Count == 0)
        {
            Self(user, "vg-net-empty-already");
            return;
        }

        var allowed = VgApiaryComponent.MaxBeesPerHive - (comp.WorkersInside + comp.QueensInside + comp.BeesOutside.Count);
        if (allowed <= 0)
        {
            Self(user, "vg-apiary-net-full", ("bees", SpeciesName(comp)));
            return;
        }

        var moved = 0;
        foreach (var bee in net.Comp.Caught.ToList())
        {
            if (moved >= allowed)
                break;
            if (comp.Species == null || !Occupied(comp))
                comp.Species = bee.Species;
            if (comp.Species != bee.Species)
                continue;
            EnterHive(ent, bee);
            net.Comp.Caught.Remove(bee);
            moved++;
        }

        if (net.Comp.Caught.Count == 0)
            net.Comp.Species = null;
        Self(user, "vg-apiary-net", ("count", moved), ("bees", SpeciesName(comp)));
    }

    #endregion

    #region Wild hives

    /// <summary>A tile a hive can go on: floor, nothing dense, no hive being built.</summary>
    public bool FreeFloor(EntityCoordinates coords)
    {
        if (_turf.GetTileRef(coords) is not { } tile || _turf.IsSpace(tile) || _turf.IsTileBlocked(tile, CollisionGroup.Impassable))
            return false;
        foreach (var _ in _lookup.GetEntitiesInRange<VgWildApiaryBuildComponent>(coords, 0.3f))
            return false;
        return true;
    }

    private void OnBuildInit(Entity<VgWildApiaryBuildComponent> ent, ref MapInitEvent args)
    {
        _appearance.SetData(ent, VgApiaryVisuals.State, $"{ent.Comp.Prefix}apiary-wild-inprogress0");
    }

    private void OnBuildInteractHand(Entity<VgWildApiaryBuildComponent> ent, ref InteractHandEvent args)
    {
        args.Handled = true;
        Self(args.User, "vg-apiary-wild-hand");
    }

    private void OnBuildDamaged(Entity<VgWildApiaryBuildComponent> ent, ref DamageChangedEvent args)
    {
        if (!args.DamageIncreased || args.DamageDelta is not { } delta)
            return;
        ent.Comp.Health -= delta.GetTotal().Float();
        _damageable.ClearAllDamage(ent.Owner);
        if (ent.Comp.Health > 0)
            return;
        _vgPopup.Visible(ent, Loc.GetString("vg-apiary-falls-apart", ("apiary", ent.Owner)), null, null);
        QueueDel(ent);
    }

    /// <summary>vg13 wild_apiary work(): ten Life()s of work and the swarm's new hive stands; they move in.</summary>
    public void WorkOnWildHive(Entity<VgBeeSwarmComponent> swarm, VgBeeSpeciesPrototype species)
    {
        var coords = Transform(swarm).Coordinates;
        Entity<VgWildApiaryBuildComponent>? site = null;
        foreach (var build in _lookup.GetEntitiesInRange<VgWildApiaryBuildComponent>(coords, 0.3f))
        {
            site = build;
            break;
        }

        if (site is not { } work)
        {
            var spawned = Spawn(species.WildHiveInProgress, coords);
            if (TryComp<VgWildApiaryBuildComponent>(spawned, out var buildComp))
            {
                buildComp.Prefix = species.Prefix;
                buildComp.Hive = species.WildHive;
                _appearance.SetData(spawned, VgApiaryVisuals.State, $"{species.Prefix}apiary-wild-inprogress0");
            }

            return;
        }

        var comp = work.Comp;
        comp.RemainingWork--;
        var stage = comp.RemainingWork switch
        {
            <= 3 => 2,
            <= 6 => 1,
            _ => 0,
        };
        _appearance.SetData(work, VgApiaryVisuals.State, $"{comp.Prefix}apiary-wild-inprogress{stage}");
        if (comp.RemainingWork > 0)
            return;

        var hiveUid = Spawn(comp.Hive, Transform(work).Coordinates);
        var hive = (hiveUid, Comp<VgApiaryComponent>(hiveUid));
        foreach (var other in _lookup.GetEntitiesInRange<VgBeeSwarmComponent>(Transform(work).Coordinates, 0.4f).ToList())
        {
            // The builders become its first population, and nearby homeless bugs of its kind are invited in.
            var builders = other.Comp.Intent == VgBeeIntent.Building;
            var invited = hive.Item2.Species is { } kind && kind == other.Comp.Species &&
                          other.Comp.Bees.Count + hive.Item2.WorkersInside + hive.Item2.QueensInside <= VgApiaryComponent.MaxBeesPerHive;
            if (!builders && !invited)
                continue;
            foreach (var bee in other.Comp.Bees.ToList())
                EnterHive(hive, bee);
            other.Comp.Bees.Clear();
            QueueDel(other);
        }

        QueueDel(work);
    }

    #endregion
}
