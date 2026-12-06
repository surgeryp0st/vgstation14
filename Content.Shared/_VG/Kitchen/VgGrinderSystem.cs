using System.Linq;
using Content.Shared.Botany.Components;
using Content.Shared.Botany.Items.Components;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.FixedPoint;
using Content.Shared.Item;
using Content.Shared.Kitchen;
using Content.Shared.Kitchen.Components;
using Content.Shared.Nutrition.Components;
using Content.Shared.Popups;
using Content.Shared.Stacks;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;

namespace Content.Shared._VG.Kitchen;

/// <summary>
///     vg13 reagentgrinder.dm rules for grinders with <see cref="VgGrinderComponent"/>: what goes in (anything vg13
///     can refine, up to a combined w_class of 20) and what comes out (<see cref="VgGrindPrototype"/>). Grinding and
///     juicing themselves run on the server, when SS14's grinder finishes its program.
/// </summary>
public sealed class VgGrinderSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private SharedStackSystem _stack = default!;

    /// <summary>vg13 add_reagent() puts new reagents in at T0C+20.</summary>
    private const float ReagentTemperature = 293.15f;

    private static readonly ProtoId<ReagentPrototype> NutrimentId = "Nutriment";

    /// <summary>vg13 w_class by SS14 item size.</summary>
    private static readonly Dictionary<string, int> WClasses = new()
    {
        ["Tiny"] = 1,
        ["Small"] = 2,
        ["Normal"] = 3,
        ["Large"] = 4,
        ["Huge"] = 5,
        ["Ginormous"] = 6,
    };

    /// <summary>
    ///     SS14's chemistry glassware, which it builds as drinks: vg13's <c>/obj/item/weapon/reagent_containers/glass</c>,
    ///     not food.
    /// </summary>
    private static readonly HashSet<string> GlasswareParents = new()
    {
        "BaseBeaker",
        "BaseBeakerMetallic",
        "BaseChemistryEmptyBottle",
        "BaseChemistryVial",
        "Jug",
    };

    private readonly Dictionary<string, VgGrindPrototype?> _cache = new();
    private readonly Dictionary<string, bool> _glassware = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(_ =>
        {
            _cache.Clear();
            _glassware.Clear();
        });
    }

    /// <summary>The item's vg13 grinder entry, through its prototype's parents.</summary>
    public VgGrindPrototype? Get(EntityUid uid)
    {
        if (MetaData(uid).EntityPrototype is not { } proto)
            return null;

        if (_cache.TryGetValue(proto.ID, out var cached))
            return cached;

        VgGrindPrototype? found = null;
        foreach (var (id, _) in _proto.EnumerateAllParents<EntityPrototype>(proto.ID, includeSelf: true))
        {
            if (_proto.TryIndex<VgGrindPrototype>(id, out found))
                break;
        }

        _cache[proto.ID] = found;
        return found;
    }

    /// <summary>vg13 is_type_in_list(blend_items or juice_items): an entry, or food, drink or a pill.</summary>
    public bool CanRefine(EntityUid item)
    {
        return Get(item) != null || IsFood(item);
    }

    /// <summary>vg13 <c>/obj/item/weapon/reagent_containers/food</c> and pills: edible, and not glassware.</summary>
    public bool IsFood(EntityUid item)
    {
        return HasComp<EdibleComponent>(item) && !IsGlassware(item);
    }

    /// <summary>Beakers, bottles, vials and jugs: vg13's <c>reagent_containers/glass</c>.</summary>
    public bool IsGlassware(EntityUid item)
    {
        if (MetaData(item).EntityPrototype is not { } proto)
            return false;

        if (_glassware.TryGetValue(proto.ID, out var cached))
            return cached;

        var found = false;
        foreach (var (id, _) in _proto.EnumerateAllParents<EntityPrototype>(proto.ID, includeSelf: true))
        {
            if (GlasswareParents.Contains(id))
            {
                found = true;
                break;
            }
        }

        _glassware[proto.ID] = found;
        return found;
    }

    public int WClass(EntityUid item)
    {
        if (!TryComp<ItemComponent>(item, out var comp))
            return 0;
        return WClasses.GetValueOrDefault(comp.Size.Id, 3);
    }

    public int Load(Entity<ReagentGrinderComponent> grinder)
    {
        return grinder.Comp.InputContainer.ContainedEntities.Sum(WClass);
    }

    /// <summary>
    ///     vg13 attackby(): refused if vg13 can't refine it ("Cannot refine into a reagent."), or if it would bring the
    ///     load to the limit.
    /// </summary>
    public bool TryInsert(Entity<ReagentGrinderComponent> grinder, EntityUid item, EntityUid? user, bool fromBag = false)
    {
        if (!TryComp<VgGrinderComponent>(grinder, out var vg) || !CanRefine(item))
        {
            if (user != null && !fromBag)
                _popup.PopupClient(Loc.GetString("vg-grinder-cannot-refine"), grinder, user.Value);
            return false;
        }

        // A bag fills up to the brim (>); a single item has to leave room (>=).
        var load = Load(grinder) + WClass(item);
        if (fromBag ? load > vg.MaxCombinedWClass : load >= vg.MaxCombinedWClass)
        {
            if (user != null && !fromBag)
                _popup.PopupClient(Loc.GetString("vg-grinder-too-full", ("machine", grinder.Owner), ("item", item)), grinder, user.Value);
            return false;
        }

        return _container.Insert(item, grinder.Comp.InputContainer);
    }

    /// <summary>
    ///     vg13 reagentgrinder attackby() with a plant or chemistry bag: everything that fits goes in at once, in the
    ///     bag's order, until the next item would overfill it. Server-side (it moves things).
    /// </summary>
    public void FillFromBag(Entity<ReagentGrinderComponent> grinder, Entity<Content.Shared.Storage.StorageComponent> bag, EntityUid user)
    {
        if (!TryComp<VgGrinderComponent>(grinder, out var vg))
            return;

        var transferred = 0;
        foreach (var item in bag.Comp.Container.ContainedEntities.ToList())
        {
            if (Load(grinder) + WClass(item) > vg.MaxCombinedWClass)
            {
                _popup.PopupEntity(transferred > 0
                    ? Loc.GetString("vg-grinder-bag-brim", ("machine", grinder.Owner))
                    : Loc.GetString("vg-grinder-too-full", ("machine", grinder.Owner), ("item", item)), grinder, user);
                break;
            }
            if (!_container.Insert(item, grinder.Comp.InputContainer))
                continue;
            transferred++;
        }

        if (bag.Comp.Container.ContainedEntities.Count == 0)
            _popup.PopupEntity(Loc.GetString("vg-grinder-bag-empty", ("bag", bag.Owner), ("machine", grinder.Owner)), grinder, user);
    }

    private static bool Full(Solution beaker)
    {
        return beaker.AvailableVolume <= 0;
    }

    /// <summary>Adds a reagent at vg13's 20 C, its heat mixed in by amount.</summary>
    public FixedPoint2 Add(Entity<SolutionComponent> beaker, ProtoId<ReagentPrototype> reagent, FixedPoint2 amount)
    {
        var solution = beaker.Comp.Solution;
        amount = FixedPoint2.Min(amount, solution.AvailableVolume);
        if (amount <= 0)
            return 0;

        var oldCapacity = solution.GetHeatCapacity(_proto);
        var oldTemperature = solution.Temperature;
        _solutions.TryAddReagent(beaker, reagent, amount, out var added);
        var newCapacity = solution.GetHeatCapacity(_proto);
        _solutions.SetTemperature(beaker, newCapacity > 0
            ? (oldTemperature * oldCapacity + ReagentTemperature * (newCapacity - oldCapacity)) / newCapacity
            : ReagentTemperature);
        return added;
    }

    public Entity<SolutionComponent>? Contents(EntityUid item)
    {
        var name = CompOrNull<EdibleComponent>(item)?.Solution ?? CompOrNull<ProduceComponent>(item)?.TargetSolution ?? "food";
        return _solutions.TryGetSolution(item, name, out var soln, out _) ? soln : null;
    }

    /// <summary>
    ///     vg13 grind(), in its order: food turns its nutriment into what its entry says; stacks give their entry per
    ///     sheet until the beaker is full; food, drinks and pills pour their reagents in and go once empty; anything else
    ///     gives its entry once and goes.
    /// </summary>
    public void Grind(Entity<ReagentGrinderComponent> grinder, Entity<SolutionComponent> beaker)
    {
        var solution = beaker.Comp.Solution;
        var items = grinder.Comp.InputContainer.ContainedEntities.ToList();

        // Snacks and plants.
        foreach (var item in items)
        {
            if (Full(solution))
                break;
            if (!HasComp<EdibleComponent>(item) || Get(item) is not { Nutriment.Count: > 0 } entry || Contents(item) is not { } food)
                continue;

            foreach (var (reagent, factor) in entry.Nutriment)
            {
                var nutriment = food.Comp.Solution.GetTotalPrototypeQuantity(NutrimentId);
                if (nutriment <= 0)
                    break;

                // vg13: amount 0 is the nutriment as is; below 0, round(nutriment * |amount|).
                var made = factor == 1 ? nutriment : FixedPoint2.New(MathF.Round(nutriment.Float() * factor));
                var space = solution.AvailableVolume;
                Add(beaker, reagent, made);
                _solutions.RemoveReagent(food, NutrimentId, FixedPoint2.Min(nutriment, space));
                if (Full(solution))
                    break;
            }
        }

        // Sheets.
        foreach (var item in items)
        {
            if (Deleted(item) || !TryComp<StackComponent>(item, out var stack) || Get(item) is not { PerSheet: true } entry)
                continue;

            var count = stack.Count;
            while (!Full(solution) && count > 0)
            {
                count--;
                foreach (var (reagent, amount) in entry.Grind)
                {
                    if (Full(solution))
                        break;
                    Add(beaker, reagent, FixedPoint2.New(amount));
                }
            }

            _stack.SetCount((item, stack), count);
        }

        // Food, drinks and pills: everything in them.
        foreach (var item in items)
        {
            if (Full(solution))
                break;
            if (TerminatingOrDeleted(item) || !HasComp<EdibleComponent>(item) || Contents(item) is not { } contents)
                continue;

            var from = contents.Comp.Solution;
            beaker.Comp.Solution.AddSolution(from.SplitSolution(FixedPoint2.Min(from.Volume, solution.AvailableVolume)), _proto);
            _solutions.UpdateChemicals(contents);
            _solutions.UpdateChemicals(beaker);
            if (from.Volume <= 0)
                QueueDel(item);
        }

        // Everything else.
        foreach (var item in items)
        {
            if (Full(solution))
                break;
            if (TerminatingOrDeleted(item) || HasComp<EdibleComponent>(item) || Get(item) is not { PerSheet: false } entry)
                continue;

            foreach (var (reagent, amount) in entry.Grind)
            {
                Add(beaker, reagent, FixedPoint2.New(amount));
                if (Full(solution))
                    break;
            }

            QueueDel(item);
        }
    }

    /// <summary>
    ///     vg13 juice(): item by item, its juice (a fixed amount, or 5 * sqrt(potency)) until the beaker is full. The
    ///     first thing that can't be juiced stops it, and the item that fills the beaker stays.
    /// </summary>
    public void Juice(Entity<ReagentGrinderComponent> grinder, Entity<SolutionComponent> beaker)
    {
        var solution = beaker.Comp.Solution;
        foreach (var item in grinder.Comp.InputContainer.ContainedEntities.ToList())
        {
            if (Full(solution))
                break;
            if (Get(item) is not { Juice: { } juice } entry)
                break;

            var amount = entry.JuiceAmount > 0 ? entry.JuiceAmount : JuiceAmount(item);
            Add(beaker, juice, FixedPoint2.New(amount));
            if (Full(solution))
                break;

            QueueDel(item);
        }
    }

    /// <summary>vg13 get_juice_amount(): round(5 * sqrt(potency)) for produce, else 5.</summary>
    public float JuiceAmount(EntityUid item)
    {
        if (!TryComp<ProduceComponent>(item, out var produce) || !TryComp<PlantComponent>(produce.PlantData, out var plant) || plant.Potency < 0)
            return 5;
        return MathF.Round(5 * MathF.Sqrt(plant.Potency));
    }

    /// <summary>vg13 grind()/juice() won't start with the beaker full.</summary>
    public TimeSpan WorkTime(Entity<VgGrinderComponent> grinder, GrinderProgram program)
    {
        return program == GrinderProgram.Juice ? grinder.Comp.JuiceTime : grinder.Comp.GrindTime;
    }
}
