using System.Linq;
using Content.Server.Power.EntitySystems;
using Content.Shared._VG.Combat;
using Content.Shared._VG.Kitchen;
using Content.Shared._VG.Popups;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Examine;
using Content.Shared.Gibbing;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Storage.Components;
using Robust.Server.Audio;
using Robust.Shared.Audio;
using Robust.Shared.Containers;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._VG.Kitchen;

/// <summary>
///     vg13 processor.dm: what's put in (by hand, from a plant bag or held in a grab) is processed one thing at a time
///     when it's turned on, by the first /datum/food_processor_process its type matches.
/// </summary>
public sealed class VgProcessorSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private GibbingSystem _gibbing = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private PowerReceiverSystem _power = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private Content.Server.Stack.StackSystem _stack = default!;
    [Dependency] private VgGrabSystem _grab = default!;
    [Dependency] private VgPopupSystem _vgPopup = default!;

    private static readonly SoundSpecifier Blender = new SoundPathSpecifier("/Audio/Machines/blender.ogg", AudioParams.Default.WithVariation(0.05f));
    private static readonly SoundSpecifier Cluck = new SoundPathSpecifier("/Audio/_VG/Machines/ya_dun_clucked.ogg", AudioParams.Default.WithVariation(0.05f));

    private enum Kind
    {
        /// <summary>Food in, its processed form out, with the reagents.</summary>
        Food,
        /// <summary>vg13 /poison: the gland comes out, the meat stays as it is without the toxins.</summary>
        Poison,
        Monkey,
        Chicken,
        Human,
        /// <summary>vg13 /beeswax: a honeycomb becomes WAX_PER_HONEYCOMB wax cakes.</summary>
        Wax,
    }

    /// <summary>vg13 typesof(/datum/food_processor_process), in order: the first whose input it's a kind of.</summary>
    private static readonly (string Input, Kind Kind, string? Output)[] Processes =
    {
        ("VgFoodMeatSpiderleg", Kind.Poison, null),
        ("VgFoodMeatSpidermeat", Kind.Poison, null),
        ("VgFoodMeatCarpmeat", Kind.Poison, null),
        ("VgFoodMeat", Kind.Food, "VgFoodFaggotProcessed"),
        ("VgProducePotato", Kind.Food, "VgFoodFriesProcessed"),
        ("VgProduceCarrotDiamond", Kind.Food, "VgFoodDiamondfriesProcessed"),
        ("VgProduceCarrot", Kind.Food, "VgFoodCarrotfriesProcessed"),
        ("VgProduceSoybeans", Kind.Food, "VgFoodSoydopeProcessed"),
        ("VgFoodHoneycomb", Kind.Wax, "VgSheetWax1"),
        ("MobMonkey", Kind.Monkey, null),
        ("MobChicken", Kind.Chicken, "VgFoodChickenNuggets"),
        ("MobHuman", Kind.Human, "VgFoodChickenNuggets"),
    };

    private const string Food = "food";

    /// <summary>vg13 WAX_PER_HONEYCOMB.</summary>
    private const int WaxPerHoneycomb = 4;
    private const string ChickenSuit = "ClothingOuterSuitChicken";
    private const string ChickenHead = "ClothingHeadHatChickenhead";

    private readonly Dictionary<string, (Kind Kind, string? Output)?> _cache = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgProcessorComponent, ComponentInit>((uid, comp, _) => _container.EnsureContainer<Container>(uid, comp.Container));
        SubscribeLocalEvent<VgProcessorComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<VgProcessorComponent, Content.Shared._VG.Movement.VgConveyorActEvent>(OnConveyorAct);
        SubscribeLocalEvent<VgProcessorComponent, InteractHandEvent>(OnInteractHand);
        SubscribeLocalEvent<VgProcessorComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<VgProcessorComponent, GetDumpableVerbEvent>((uid, _, args) => args.Verb = Loc.GetString("vg-processor-dump-verb", ("machine", uid)));
        SubscribeLocalEvent<VgProcessorComponent, DumpEvent>(OnDump);
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(_ => _cache.Clear());
    }

    private Container Contents(Entity<VgProcessorComponent> ent) => _container.EnsureContainer<Container>(ent, ent.Comp.Container);

    /// <summary>vg13 select_recipe(): the first process whose input <paramref name="uid"/> is a kind of.</summary>
    private (Kind Kind, string? Output)? Select(EntityUid uid)
    {
        var id = MetaData(uid).EntityPrototype?.ID;
        if (id == null)
            return null;
        if (_cache.TryGetValue(id, out var cached))
            return cached;

        var types = new HashSet<string> { id };
        foreach (var parent in _proto.EnumerateAllParents<EntityPrototype>(id))
            types.Add(parent.id);

        (Kind, string?)? found = null;
        foreach (var (input, kind, output) in Processes)
        {
            if (!types.Contains(input))
                continue;
            found = (kind, output);
            break;
        }

        _cache[id] = found;
        return found;
    }

    public bool CanProcess(EntityUid uid) => Select(uid) != null;

    private void OnExamined(Entity<VgProcessorComponent> ent, ref ExaminedEvent args)
    {
        args.PushMarkup(Loc.GetString("vg-processor-examine", ("limit", ent.Comp.ContentLimit)));
    }

    private void OnInteractUsing(Entity<VgProcessorComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        // vg13 add_to(): a grab puts in who's held.
        var target = args.Used;
        if (TryComp<VgGrabItemComponent>(args.Used, out var grab))
            target = grab.Victim;
        else if (!CanProcess(args.Used))
            return;

        args.Handled = true;
        AddTo(ent, target, args.User, grab != null ? (args.Used, grab) : null);
    }

    /// <summary>vg13 add_to().</summary>
    public bool AddTo(Entity<VgProcessorComponent> ent, EntityUid target, EntityUid user, Entity<VgGrabItemComponent>? grab = null)
    {
        if (ent.Comp.Processing)
        {
            _vgPopup.Self(user, Loc.GetString("vg-processor-already", ("machine", ent.Owner)), null);
            return false;
        }

        var contents = Contents(ent);
        if (contents.Count >= ent.Comp.ContentLimit)
        {
            _vgPopup.Self(user, Loc.GetString("vg-processor-full", ("machine", ent.Owner)), null);
            return false;
        }

        if (!CanProcess(target))
        {
            _vgPopup.Self(user, Loc.GetString("vg-processor-cant"), null);
            return false;
        }

        if (grab != null)
            _grab.Release(grab.Value.Comp.Grabber);
        _vgPopup.Visible(user, Loc.GetString("vg-processor-put-others", ("user", user), ("item", target), ("machine", ent.Owner)),
            Loc.GetString("vg-processor-put-self", ("item", target), ("machine", ent.Owner)), null);
        return _container.Insert(target, contents);
    }

    /// <summary>
    ///     vg13 conveyor_act(): a plant bag gives up what it can process; anything else it can process goes in, but a
    ///     human only lying down.
    /// </summary>
    private void OnConveyorAct(Entity<VgProcessorComponent> ent, ref Content.Shared._VG.Movement.VgConveyorActEvent args)
    {
        var contents = Contents(ent);
        if (ent.Comp.Processing || contents.Count >= ent.Comp.ContentLimit)
            return;

        if (TryComp<Content.Shared.Storage.StorageComponent>(args.Item, out var bag))
        {
            foreach (var item in bag.Container.ContainedEntities.ToList())
            {
                if (contents.Count >= ent.Comp.ContentLimit)
                    break;
                if (CanProcess(item))
                    _container.Insert(item, contents);
            }
            return;
        }

        if (HasComp<Content.Shared.Mobs.Components.MobStateComponent>(args.Item) &&
            !EntityManager.System<Content.Shared.Standing.StandingStateSystem>().IsDown(args.Item))
        {
            return;
        }
        if (!CanProcess(args.Item))
            return;
        args.Handled = _container.Insert(args.Item, contents);
    }

    /// <summary>vg13 fill(): what in the plant bag it can process, until it's full.</summary>
    private void OnDump(Entity<VgProcessorComponent> ent, ref DumpEvent args)
    {
        if (args.Handled)
            return;
        args.Handled = true;
        if (ent.Comp.Processing)
        {
            _vgPopup.Self(args.User, Loc.GetString("vg-processor-already", ("machine", ent.Owner)), null);
            return;
        }

        var contents = Contents(ent);
        var transferred = 0;
        foreach (var item in args.DumpQueue)
        {
            if (contents.Count >= ent.Comp.ContentLimit)
            {
                _vgPopup.Self(args.User, Loc.GetString(transferred > 0 ? "vg-processor-brim" : "vg-processor-full", ("machine", ent.Owner)), null);
                break;
            }

            if (!CanProcess(item))
                continue;
            _container.Insert(item, contents);
            args.PlaySound = true;
            transferred++;
        }

        if (transferred == 0 && contents.Count < ent.Comp.ContentLimit)
            _vgPopup.Self(args.User, Loc.GetString("vg-processor-nothing", ("machine", ent.Owner)), null);
    }

    /// <summary>vg13 attack_hand(): turns it on.</summary>
    private void OnInteractHand(Entity<VgProcessorComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled)
            return;
        args.Handled = true;
        TurnOn(ent, args.User);
    }

    public void TurnOn(Entity<VgProcessorComponent> ent, EntityUid user)
    {
        if (!_power.IsPowered(ent.Owner))
            return;
        if (!Transform(ent).Anchored)
        {
            _vgPopup.Self(user, Loc.GetString("vg-processor-anchor", ("machine", ent.Owner)), null);
            return;
        }

        if (ent.Comp.Processing)
        {
            _vgPopup.Self(user, Loc.GetString("vg-processor-already", ("machine", ent.Owner)), null);
            return;
        }

        if (Contents(ent).Count == 0)
        {
            _vgPopup.Self(user, Loc.GetString("vg-processor-empty", ("machine", ent.Owner)), null);
            return;
        }

        _vgPopup.Visible(user, Loc.GetString("vg-processor-on-others", ("user", user), ("machine", ent.Owner)),
            Loc.GetString("vg-processor-on-self", ("machine", ent.Owner)), null);
        ent.Comp.Processing = true;
        Next(ent);
    }

    /// <summary>Starts the next item, or stops.</summary>
    private void Next(Entity<VgProcessorComponent> ent)
    {
        if (Contents(ent).Count == 0)
        {
            ent.Comp.Processing = false;
            _vgPopup.Visible(ent, Loc.GetString("vg-processor-done", ("machine", ent.Owner)), null, null);
            return;
        }

        _audio.PlayPvs(Blender, ent);
        ent.Comp.NextDone = _timing.CurTime + TimeSpan.FromSeconds(ent.Comp.Time * ent.Comp.TimeCoeff);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<VgProcessorComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (!comp.Processing || now < comp.NextDone)
                continue;
            var ent = (uid, comp);
            if (Contents(ent).ContainedEntities.FirstOrDefault() is { Valid: true } item)
                Process(ent, item);
            Next(ent);
        }
    }

    /// <summary>vg13 food_processor_process/process().</summary>
    private void Process(Entity<VgProcessorComponent> ent, EntityUid what)
    {
        var coords = _transform.GetMoverCoordinates(ent);
        _container.TryRemoveFromContainer(what);
        if (Select(what) is not { } process)
            return;

        switch (process.Kind)
        {
            case Kind.Food:
            {
                var processed = Spawn(process.Output!, coords);
                if (_solutions.TryGetSolution(what, Food, out _, out var from) &&
                    _solutions.TryGetSolution(processed, Food, out var to, out _))
                {
                    _solutions.TryAddSolution(to.Value, from.Clone());
                }

                QueueDel(what);
                break;
            }
            case Kind.Wax:
                _stack.SpawnMultipleAtPosition(new Robust.Shared.Prototypes.EntProtoId(process.Output!), WaxPerHoneycomb, coords);
                QueueDel(what);
                break;
            case Kind.Poison:
                if (TryComp<VgPoisonSacsComponent>(what, out var sacs))
                {
                    Spawn(sacs.Gland, coords);
                    RemComp<VgPoisonSacsComponent>(what);
                    _meta.SetEntityDescription(what, Loc.GetString("vg-processor-excellent", ("name", Name(what))));
                    if (_solutions.TryGetSolution(what, Food, out var soln, out _))
                    {
                        _solutions.RemoveReagent(soln.Value, "Toxin", 1000);
                        _solutions.RemoveReagent(soln.Value, "CarpoToxin", 1000);
                    }
                }

                break;
            case Kind.Monkey:
                // Grief-proofing: a player jumps out.
                if (HasComp<ActorComponent>(what))
                {
                    _vgPopup.Visible(what, Loc.GetString("vg-processor-jumps-out", ("mob", what), ("machine", ent.Owner)),
                        Loc.GetString("vg-processor-jump-out"), null);
                    return;
                }

                var bucket = Spawn("Bucket", coords);
                if (_solutions.TryGetRefillableSolution(bucket, out var bucketSoln, out _))
                    _solutions.TryAddReagent(bucketSoln.Value, "Blood", 70);
                QueueDel(what);
                break;
            case Kind.Chicken:
                _audio.PlayPvs(Cluck, ent);
                Spawn(process.Output!, coords);
                QueueDel(what);
                break;
            case Kind.Human:
                if (_inventory.TryGetSlotEntity(what, "outerClothing", out var suit) && IsA(suit.Value, ChickenSuit) &&
                    _inventory.TryGetSlotEntity(what, "head", out var head) && IsA(head.Value, ChickenHead))
                {
                    _vgPopup.Visible(what, Loc.GetString("vg-processor-bwak"), null, null);
                    _audio.PlayPvs(Cluck, ent);
                    _gibbing.Gib(what);
                    for (var i = 0; i < 6; i++)
                        Spawn(process.Output!, coords);
                }
                else
                {
                    _vgPopup.Visible(what, Loc.GetString("vg-processor-safety", ("machine", ent.Owner)), null, null);
                }

                break;
        }
    }

    private bool IsA(EntityUid uid, string type)
    {
        var id = MetaData(uid).EntityPrototype?.ID;
        return id == type || id != null && _proto.EnumerateAllParents<EntityPrototype>(id).Any(p => p.id == type);
    }
}
